using UnityEngine;

/// <summary>
/// Manos flotantes (Rayman). Péndulo desde la altura del CameraPivot (hombro).
/// Frecuencia ligada a la velocidad horizontal (sprint ≈ ciclo x2).
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(80)]
public class PlayerHands : MonoBehaviour
{
    [SerializeField] Transform handsRoot;
    [SerializeField] Transform leftHand;
    [SerializeField] Transform rightHand;
    [SerializeField] Transform cameraPivot;

    [Header("Gait")]
    [SerializeField]
    [Tooltip("Ciclos completos por metro recorrido. Walk 3 m/s y sprint 6 m/s → frecuencia x2.")]
    float cyclesPerMeter = 0.7f;

    [SerializeField]
    [Tooltip("Velocidad horizontal bajo la cual se considera idle.")]
    float idleSpeed = 0.15f;

    [SerializeField]
    [Tooltip("Ángulo máximo del péndulo a cada lado (casi 180° en total con 90).")]
    float maxSwingDegrees = 85f;

    [SerializeField]
    [Tooltip("Ángulo al andar; al sprint se acerca a maxSwingDegrees.")]
    float walkSwingDegrees = 55f;

    [SerializeField]
    [Tooltip("Suavizado al entrar/salir del balanceo.")]
    float blendSpeed = 10f;

    [SerializeField]
    [Tooltip("Suavizado de la velocidad medida (útil con NetworkTransform).")]
    float speedSmooth = 14f;

    CharacterController controller;
    PlayerStance stance;
    Vector3 lastPosition;
    Vector3 leftRestPlayer;
    Vector3 rightRestPlayer;
    Vector3 leftShoulderPlayer;
    Vector3 rightShoulderPlayer;
    Vector3 leftHangPlayer;
    Vector3 rightHangPlayer;
    float gaitPhase;
    float swingWeight;
    float smoothedSpeed;
    bool restCached;

    void Awake()
    {
        TryGetComponent(out controller);
        TryGetComponent(out stance);
        ResolveRefs();
        CacheRestPose();
        lastPosition = transform.position;
    }

    void OnEnable()
    {
        lastPosition = transform.position;
        smoothedSpeed = 0f;
        ResolveRefs();
        if (!restCached)
            CacheRestPose();
    }

    void LateUpdate()
    {
        if (!restCached)
            CacheRestPose();
        if (leftHand == null || rightHand == null)
            return;

        float dt = Time.deltaTime;
        if (dt <= 0f)
            return;

        if (stance == null)
            TryGetComponent(out stance);

        float yOffset = stance != null ? stance.BodyCenterLocalY : 0f;
        Vector3 leftRest = leftRestPlayer;
        Vector3 rightRest = rightRestPlayer;
        Vector3 leftShoulder = leftShoulderPlayer;
        Vector3 rightShoulder = rightShoulderPlayer;
        leftRest.y += yOffset;
        rightRest.y += yOffset;
        leftShoulder.y += yOffset;
        rightShoulder.y += yOffset;

        float rawSpeed = MeasureHorizontalSpeed(dt);
        float smoothT = 1f - Mathf.Exp(-speedSmooth * dt);
        smoothedSpeed = Mathf.Lerp(smoothedSpeed, rawSpeed, smoothT);

        float targetWeight = smoothedSpeed > idleSpeed ? 1f : 0f;
        swingWeight = Mathf.MoveTowards(swingWeight, targetWeight, blendSpeed * dt);

        if (smoothedSpeed > idleSpeed)
            gaitPhase += smoothedSpeed * cyclesPerMeter * Mathf.PI * 2f * dt;

        float walkRef = 3f;
        float sprintRef = 6f;
        float speedT = Mathf.InverseLerp(walkRef, sprintRef, smoothedSpeed);
        float swingDeg = Mathf.Lerp(walkSwingDegrees, maxSwingDegrees, speedT) * swingWeight;

        float leftAngle = Mathf.Sin(gaitPhase) * swingDeg;
        float rightAngle = Mathf.Sin(gaitPhase + Mathf.PI) * swingDeg;

        ApplyPendulum(leftHand, leftShoulder, leftHangPlayer, leftAngle);
        ApplyPendulum(rightHand, rightShoulder, rightHangPlayer, rightAngle);

        if (swingWeight <= 0.001f && targetWeight <= 0f)
        {
            leftHand.position = transform.TransformPoint(leftRest);
            rightHand.position = transform.TransformPoint(rightRest);
        }
    }

    void ApplyPendulum(Transform hand, Vector3 shoulderPlayer, Vector3 hangPlayer, float angleDegrees)
    {
        Vector3 swungPlayer = shoulderPlayer + Quaternion.Euler(angleDegrees, 0f, 0f) * hangPlayer;
        hand.position = transform.TransformPoint(swungPlayer);
    }

    float MeasureHorizontalSpeed(float dt)
    {
        // Remotos online: CharacterController desactivado → solo delta de transform.
        // Owner/local: preferir CC si da velocidad útil; si no, delta (NT / interpolación).
        float speed = 0f;

        if (controller != null && controller.enabled)
        {
            Vector3 v = controller.velocity;
            v.y = 0f;
            speed = v.magnitude;
        }

        Vector3 delta = transform.position - lastPosition;
        lastPosition = transform.position;
        delta.y = 0f;
        float deltaSpeed = delta.magnitude / dt;

        if (speed < idleSpeed)
            speed = deltaSpeed;

        return speed;
    }

    void ResolveRefs()
    {
        if (cameraPivot == null)
        {
            Transform found = transform.Find("CameraPivot");
            if (found != null)
                cameraPivot = found;
        }

        if (handsRoot == null)
        {
            Transform body = transform.Find("Body");
            if (body != null)
                handsRoot = body.Find("HandsRoot");
            if (handsRoot == null)
                handsRoot = transform.Find("HandsRoot");
        }

        if (handsRoot == null)
            return;

        if (leftHand == null)
            leftHand = handsRoot.Find("LeftHand");
        if (rightHand == null)
            rightHand = handsRoot.Find("RightHand");
    }

    void CacheRestPose()
    {
        ResolveRefs();
        if (leftHand == null || rightHand == null)
        {
            restCached = false;
            return;
        }

        leftRestPlayer = transform.InverseTransformPoint(leftHand.position);
        rightRestPlayer = transform.InverseTransformPoint(rightHand.position);

        float pivotY = cameraPivot != null
            ? transform.InverseTransformPoint(cameraPivot.position).y
            : PlayerBodyMetrics.CameraPivotLocalPosition.y;

        leftShoulderPlayer = new Vector3(leftRestPlayer.x, pivotY, leftRestPlayer.z);
        rightShoulderPlayer = new Vector3(rightRestPlayer.x, pivotY, rightRestPlayer.z);
        leftHangPlayer = leftRestPlayer - leftShoulderPlayer;
        rightHangPlayer = rightRestPlayer - rightShoulderPlayer;

        // Si la mano quedó a la misma altura que el pivote, fuerza un brazo hacia abajo.
        if (leftHangPlayer.sqrMagnitude < 0.0001f)
            leftHangPlayer = new Vector3(0f, -0.3f, 0f);
        if (rightHangPlayer.sqrMagnitude < 0.0001f)
            rightHangPlayer = new Vector3(0f, -0.3f, 0f);

        restCached = true;
    }
}

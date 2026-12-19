using UnityEngine;

/// <summary>
/// Manos flotantes (Rayman). Balanceo procedural según distancia recorrida:
/// al sprint (velocidad x2) el ciclo también va al doble.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(80)]
public class PlayerHands : MonoBehaviour
{
    [SerializeField] Transform handsRoot;
    [SerializeField] Transform leftHand;
    [SerializeField] Transform rightHand;

    [Header("Gait")]
    [SerializeField]
    [Tooltip("Ciclos completos por metro recorrido. Walk 3 m/s y sprint 6 m/s → frecuencia x2.")]
    float cyclesPerMeter = 0.7f;

    [SerializeField]
    [Tooltip("Velocidad horizontal bajo la cual se considera idle (sin bob).")]
    float idleSpeed = 0.15f;

    [SerializeField]
    [Tooltip("Amplitud vertical en espacio local de HandsRoot a velocidad de walk.")]
    float walkBobAmplitude = 0.08f;

    [SerializeField]
    [Tooltip("Amplitud de swing adelante/atrás a velocidad de walk.")]
    float walkSwingAmplitude = 0.06f;

    [SerializeField]
    [Tooltip("Tope de amplitud (sprint).")]
    float maxAmplitudeScale = 1.35f;

    [SerializeField]
    [Tooltip("Suavizado al entrar/salir del bob.")]
    float blendSpeed = 10f;

    CharacterController controller;
    Vector3 lastPosition;
    Vector3 leftRestLocal;
    Vector3 rightRestLocal;
    float gaitPhase;
    float bobWeight;
    bool restCached;

    void Awake()
    {
        TryGetComponent(out controller);
        ResolveHands();
        CacheRestPose();
        lastPosition = transform.position;
    }

    void OnEnable()
    {
        lastPosition = transform.position;
        ResolveHands();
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

        float speed = MeasureHorizontalSpeed(dt);
        float targetWeight = speed > idleSpeed ? 1f : 0f;
        bobWeight = Mathf.MoveTowards(bobWeight, targetWeight, blendSpeed * dt);

        if (speed > idleSpeed)
            gaitPhase += speed * cyclesPerMeter * Mathf.PI * 2f * dt;

        float ampScale = 0f;
        if (speed > idleSpeed)
        {
            // Walk ≈ 3 → 1; sprint ≈ 6 → ~1.35 (tope). Frecuencia ya escala con speed.
            float walkRef = 3f;
            ampScale = Mathf.Clamp(speed / walkRef, 0f, maxAmplitudeScale);
        }

        float bob = walkBobAmplitude * ampScale * bobWeight;
        float swing = walkSwingAmplitude * ampScale * bobWeight;

        // Manos en oposición (como brazos al andar).
        float leftSin = Mathf.Sin(gaitPhase);
        float rightSin = Mathf.Sin(gaitPhase + Mathf.PI);

        leftHand.localPosition = leftRestLocal + new Vector3(0f, leftSin * bob, leftSin * swing);
        rightHand.localPosition = rightRestLocal + new Vector3(0f, rightSin * bob, rightSin * swing);

        if (bobWeight <= 0.001f && targetWeight <= 0f)
        {
            leftHand.localPosition = leftRestLocal;
            rightHand.localPosition = rightRestLocal;
        }
    }

    float MeasureHorizontalSpeed(float dt)
    {
        if (controller != null && controller.enabled)
        {
            Vector3 v = controller.velocity;
            v.y = 0f;
            float ccSpeed = v.magnitude;
            if (ccSpeed > 0.01f)
            {
                lastPosition = transform.position;
                return ccSpeed;
            }
        }

        Vector3 delta = transform.position - lastPosition;
        lastPosition = transform.position;
        delta.y = 0f;
        return delta.magnitude / dt;
    }

    void ResolveHands()
    {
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
        ResolveHands();
        if (leftHand == null || rightHand == null)
        {
            restCached = false;
            return;
        }

        leftRestLocal = leftHand.localPosition;
        rightRestLocal = rightHand.localPosition;
        restCached = true;
    }
}

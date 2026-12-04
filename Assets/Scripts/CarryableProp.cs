using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Agarre cooperativo local: latch siempre (hasta maxHolders);
/// lift cuando mass &lt;= suma de maxGrabMass de los holders.
/// Lift multi: springs. Lift solo (1 holder y ya cubre masa): kinematic al hold point.
/// </summary>
[DefaultExecutionOrder(50)]
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody))]
public class CarryableProp : MonoBehaviour
{
    struct Sample
    {
        public PlayerGrab grab;
        public Vector3 position;
        public Quaternion rotation;
        public int frame;
    }

    [SerializeField] int maxHolders = 4;
    [SerializeField] float springStrength = 40f;
    [SerializeField] float springDamping = 8f;
    [SerializeField] float maxSpringForce = 120f;

    [Header("Multi Yaw (input)")]
    [SerializeField]
    [Tooltip("Grados/segundo a trigger o eje a fondo.")]
    float multiYawSpeed = 90f;
    [SerializeField]
    [Tooltip("Deadzone del eje gradual (triggers).")]
    float multiYawDeadzone = 0.08f;
    [SerializeField]
    [Tooltip("Grados por unidad de scroll (rueda).")]
    float multiYawScrollDegrees = 10f;
    [SerializeField]
    [Tooltip("Congela pitch/roll en multi para girar solo en Y.")]
    bool freezePitchRollWhileMulti = true;

    [Header("Heavy Release")]
    [SerializeField]
    [Tooltip("Cuánta velocidad horizontal del spring se conserva al soltar.")]
    [Range(0f, 1f)]
    float releaseHorizontalKeep = 0.08f;

    [SerializeField]
    [Tooltip("Cuánta velocidad hacia arriba se conserva al soltar.")]
    [Range(0f, 1f)]
    float releaseUpwardKeep = 0.05f;

    [SerializeField]
    [Tooltip("Cuánta velocidad hacia abajo se conserva al soltar.")]
    [Range(0f, 1f)]
    float releaseDownwardKeep = 1f;

    [SerializeField]
    [Tooltip("Tope de velocidad residual tras soltar (antes del throw).")]
    float maxReleaseSpeed = 1.75f;

    [SerializeField]
    [Tooltip("Escala del impulso de lanzar respecto al throw del player (lanzar ≈ dejar).")]
    [Range(0f, 1f)]
    float throwImpulseScale = 0.18f;

    [SerializeField]
    [Tooltip("Tope del impulso de lanzamiento tras escalar.")]
    float maxThrowImpulse = 6f;

    Rigidbody body;
    readonly Dictionary<PlayerGrab, float> holderCapacity = new();
    readonly List<PlayerGrab> holdersOrdered = new();
    readonly Dictionary<PlayerGrab, float> rotateAxisByHolder = new();
    readonly Dictionary<PlayerGrab, float> rotateImpulseByHolder = new();
    readonly List<Sample> samples = new();
    bool lifting;
    bool soloKinematic;
    RigidbodyConstraints constraintsBeforeMulti;
    bool multiConstraintsApplied;

    public int HolderCount => holderCapacity.Count;
    public float Mass => body != null ? body.mass : 0f;
    public bool IsLifting => lifting;

    /// <summary>
    /// Aplica tuning compartido (p.ej. copiado desde NetworkCarryableProp al instanciar offline).
    /// </summary>
    public void ApplySharedTuning(
        int holders,
        float strength,
        float damping,
        float maxForce,
        float yawSpeed,
        float yawDeadzone,
        float yawScrollDegrees,
        bool freezePitchRoll,
        float releaseHoriz,
        float releaseUp,
        float releaseDown,
        float releaseMaxSpeed,
        float throwScale,
        float throwMax)
    {
        maxHolders = holders;
        springStrength = strength;
        springDamping = damping;
        maxSpringForce = maxForce;
        multiYawSpeed = yawSpeed;
        multiYawDeadzone = yawDeadzone;
        multiYawScrollDegrees = yawScrollDegrees;
        freezePitchRollWhileMulti = freezePitchRoll;
        releaseHorizontalKeep = releaseHoriz;
        releaseUpwardKeep = releaseUp;
        releaseDownwardKeep = releaseDown;
        maxReleaseSpeed = releaseMaxSpeed;
        throwImpulseScale = throwScale;
        maxThrowImpulse = throwMax;
    }

    void Awake()
    {
        TryGetComponent(out body);
    }

    public static int RequiredHolders(float mass, float maxGrabMassPerPlayer)
    {
        if (maxGrabMassPerPlayer <= 0.01f)
            return 99;
        return Mathf.Max(1, Mathf.CeilToInt(mass / maxGrabMassPerPlayer));
    }

    public bool CanLatch(float maxGrabMassPerPlayer)
    {
        if (body == null && !TryGetComponent(out body))
            return false;
        if (holderCapacity.Count >= maxHolders)
            return false;
        // Cabe en el cupo teórico de este player (no latch a un sofá de 10 si maxGrabMass es ridículo).
        return RequiredHolders(body.mass, maxGrabMassPerPlayer) <= maxHolders;
    }

    public bool CanAcceptGrab(float maxGrabMassPerPlayer) => CanLatch(maxGrabMassPerPlayer);

    public static bool CanAcceptGrab(Rigidbody rb, float maxGrabMassPerPlayer, int currentHolders)
    {
        if (rb == null || maxGrabMassPerPlayer <= 0f)
            return false;
        // Compat: “¿con un holder más se podría levantar?” — ya no bloquea el latch.
        return currentHolders < 4;
    }

    float TotalCapacity()
    {
        float sum = 0f;
        foreach (float c in holderCapacity.Values)
            sum += c;
        return sum;
    }

    bool ComputeLiftable() => body != null && body.mass <= TotalCapacity();

    public bool TryRegister(PlayerGrab grab, float maxGrabMassPerPlayer)
    {
        if (grab == null || !CanLatch(maxGrabMassPerPlayer))
            return false;

        if (!holderCapacity.ContainsKey(grab))
            holdersOrdered.Add(grab);

        holderCapacity[grab] = maxGrabMassPerPlayer;
        rotateAxisByHolder[grab] = 0f;
        rotateImpulseByHolder[grab] = 0f;
        RefreshLiftState();
        return true;
    }

    public void Unregister(PlayerGrab grab, Vector3 throwImpulse)
    {
        if (grab == null)
            return;

        holderCapacity.Remove(grab);
        holdersOrdered.Remove(grab);
        rotateAxisByHolder.Remove(grab);
        rotateImpulseByHolder.Remove(grab);
        for (int i = samples.Count - 1; i >= 0; i--)
        {
            if (samples[i].grab == grab)
                samples.RemoveAt(i);
        }

        if (holderCapacity.Count == 0)
        {
            EndLift(throwImpulse);
            return;
        }

        RefreshLiftState();
    }

    /// <summary>
    /// Eje gradual (-1..1, LT/RT) + impulso de scroll en grados (se consume en FixedUpdate).
    /// Preferencia: el primer holder con input gana; si no mueve, el siguiente puede.
    /// </summary>
    public void SubmitRotateInput(PlayerGrab grab, float axis, float scrollUnits = 0f)
    {
        if (grab == null || !holderCapacity.ContainsKey(grab) || !lifting)
            return;

        rotateAxisByHolder[grab] = Mathf.Clamp(axis, -1f, 1f);
        if (Mathf.Abs(scrollUnits) > 0.0001f)
        {
            rotateImpulseByHolder.TryGetValue(grab, out float pending);
            rotateImpulseByHolder[grab] = pending + scrollUnits * multiYawScrollDegrees;
        }
    }

    public void SubmitHoldPose(PlayerGrab grab, Vector3 position, Quaternion rotation)
    {
        if (grab == null || !holderCapacity.ContainsKey(grab) || !lifting)
            return;

        int frame = Time.frameCount;
        for (int i = 0; i < samples.Count; i++)
        {
            if (samples[i].grab != grab)
                continue;
            samples[i] = new Sample
            {
                grab = grab,
                position = position,
                rotation = rotation,
                frame = frame
            };
            return;
        }

        samples.Add(new Sample
        {
            grab = grab,
            position = position,
            rotation = rotation,
            frame = frame
        });
    }

    void RefreshLiftState()
    {
        bool wantLift = ComputeLiftable();
        if (wantLift && !lifting)
            BeginLift();
        else if (!wantLift && lifting)
            EndLift(Vector3.zero);
        else if (lifting)
            UpdateSoloKinematicMode();
    }

    void UpdateSoloKinematicMode()
    {
        bool wantSolo = holderCapacity.Count == 1;
        if (wantSolo == soloKinematic || body == null)
            return;

        if (wantSolo)
        {
            RestoreMultiRotationConstraints();
            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }

            body.isKinematic = true;
            body.useGravity = false;
            soloKinematic = true;
        }
        else
        {
            body.isKinematic = false;
            body.useGravity = true;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            soloKinematic = false;
            ApplyMultiYawConstraints();
        }
    }

    void BeginLift()
    {
        if (body == null || lifting)
            return;

        lifting = true;
        soloKinematic = holderCapacity.Count == 1;
        if (!body.isKinematic)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }

        if (soloKinematic)
        {
            body.useGravity = false;
            body.isKinematic = true;
        }
        else
        {
            body.useGravity = true;
            body.isKinematic = false;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            ApplyMultiYawConstraints();
        }
    }

    void EndLift(Vector3 throwImpulse)
    {
        if (body == null)
        {
            lifting = false;
            soloKinematic = false;
            samples.Clear();
            rotateAxisByHolder.Clear();
            rotateImpulseByHolder.Clear();
            return;
        }

        RestoreMultiRotationConstraints();

        bool revivedPlayer = TryGetComponent(out PlayerHealth health) && !health.IsDead;
        if (revivedPlayer)
        {
            body.isKinematic = true;
            body.useGravity = false;
        }
        else
        {
            body.isKinematic = false;
            body.useGravity = true;
            ApplyHeavyRelease(
                body,
                throwImpulse,
                applyThrow: holderCapacity.Count == 0 && throwImpulse.sqrMagnitude > 0.0001f,
                releaseHorizontalKeep,
                releaseUpwardKeep,
                releaseDownwardKeep,
                maxReleaseSpeed,
                throwImpulseScale,
                maxThrowImpulse);
        }

        lifting = false;
        soloKinematic = false;
        samples.Clear();
        rotateAxisByHolder.Clear();
        rotateImpulseByHolder.Clear();
    }

    void ApplyMultiYawConstraints()
    {
        if (body == null || !freezePitchRollWhileMulti || multiConstraintsApplied)
            return;

        constraintsBeforeMulti = body.constraints;
        body.constraints = constraintsBeforeMulti
                           | RigidbodyConstraints.FreezeRotationX
                           | RigidbodyConstraints.FreezeRotationZ;
        multiConstraintsApplied = true;
    }

    void RestoreMultiRotationConstraints()
    {
        if (body == null || !multiConstraintsApplied)
            return;

        body.constraints = constraintsBeforeMulti;
        multiConstraintsApplied = false;
    }

    float ResolveRotateDegrees(float deltaTime)
    {
        float degrees = 0f;
        for (int i = 0; i < holdersOrdered.Count; i++)
        {
            PlayerGrab grab = holdersOrdered[i];
            if (grab == null)
                continue;

            rotateAxisByHolder.TryGetValue(grab, out float axis);
            rotateImpulseByHolder.TryGetValue(grab, out float impulse);
            bool hasAxis = Mathf.Abs(axis) > multiYawDeadzone;
            bool hasImpulse = Mathf.Abs(impulse) > 0.0001f;
            if (!hasAxis && !hasImpulse)
                continue;

            if (hasAxis)
                degrees += axis * multiYawSpeed * deltaTime;
            if (hasImpulse)
            {
                degrees += impulse;
                rotateImpulseByHolder[grab] = 0f;
            }

            // Primer holder con input manda; el resto se ignora este tick.
            return degrees;
        }

        return 0f;
    }

    void ApplyResolvedYaw(float deltaTime)
    {
        if (body == null || body.isKinematic)
            return;

        float degrees = ResolveRotateDegrees(deltaTime);
        if (Mathf.Abs(degrees) < 0.0001f)
            return;

        Quaternion delta = Quaternion.Euler(0f, degrees, 0f);
        body.MoveRotation(delta * body.rotation);
    }

    /// <summary>
    /// Amortigua la velocidad residual del spring (peso) y aplica un throw suave opcional.
    /// </summary>
    public static void ApplyHeavyRelease(
        Rigidbody body,
        Vector3 throwImpulse,
        bool applyThrow,
        float horizontalKeep,
        float upwardKeep,
        float downwardKeep,
        float maxSpeed,
        float throwScale,
        float maxThrow)
    {
        if (body == null || body.isKinematic)
            return;

        body.angularVelocity = Vector3.zero;

        Vector3 v = ScaleReleaseVelocity(
            body.linearVelocity,
            horizontalKeep,
            upwardKeep,
            downwardKeep);

        float cap = Mathf.Max(0f, maxSpeed);
        if (cap > 0f && v.sqrMagnitude > cap * cap)
            v = v.normalized * cap;

        body.linearVelocity = v;

        if (!applyThrow)
            return;

        Vector3 impulse = ScaleReleaseVelocity(
            throwImpulse * Mathf.Clamp01(throwScale),
            horizontalKeep,
            upwardKeep,
            downwardKeep);

        float maxImp = Mathf.Max(0f, maxThrow);
        if (maxImp > 0f && impulse.sqrMagnitude > maxImp * maxImp)
            impulse = impulse.normalized * maxImp;

        if (impulse.sqrMagnitude > 0.0001f)
            body.AddForce(impulse, ForceMode.Impulse);
    }

    static Vector3 ScaleReleaseVelocity(
        Vector3 value,
        float horizontalKeep,
        float upwardKeep,
        float downwardKeep)
    {
        value.x *= Mathf.Clamp01(horizontalKeep);
        value.z *= Mathf.Clamp01(horizontalKeep);
        if (value.y > 0f)
            value.y *= Mathf.Clamp01(upwardKeep);
        else
            value.y *= Mathf.Clamp01(downwardKeep);
        return value;
    }

    void LateUpdate()
    {
        if (!lifting || !soloKinematic || body == null || holderCapacity.Count != 1)
            return;

        int frame = Time.frameCount;
        for (int i = 0; i < samples.Count; i++)
        {
            Sample s = samples[i];
            if (s.frame != frame || s.grab == null || !holderCapacity.ContainsKey(s.grab))
                continue;

            body.MovePosition(s.position);
            body.MoveRotation(s.rotation);
            body.transform.SetPositionAndRotation(s.position, s.rotation);
            return;
        }
    }

    void FixedUpdate()
    {
        if (!lifting || soloKinematic || body == null || body.isKinematic)
            return;

        int frame = Time.frameCount;
        Vector3 forceSum = Vector3.zero;
        int count = 0;

        for (int i = 0; i < samples.Count; i++)
        {
            Sample s = samples[i];
            // LateUpdate escribe samples; FixedUpdate del frame siguiente los consume.
            if (s.grab == null || !holderCapacity.ContainsKey(s.grab))
                continue;
            if (frame - s.frame > 1)
                continue;

            Vector3 delta = s.position - body.worldCenterOfMass;
            Vector3 spring = delta * springStrength - body.linearVelocity * springDamping;
            if (spring.sqrMagnitude > maxSpringForce * maxSpringForce)
                spring = spring.normalized * maxSpringForce;
            forceSum += spring;
            count++;
        }

        if (count > 0)
            body.AddForce(forceSum, ForceMode.Acceleration);

        ApplyResolvedYaw(Time.fixedDeltaTime);
    }

    void OnDisable()
    {
        holderCapacity.Clear();
        holdersOrdered.Clear();
        rotateAxisByHolder.Clear();
        rotateImpulseByHolder.Clear();
        samples.Clear();
        if (lifting)
            EndLift(Vector3.zero);
    }
}

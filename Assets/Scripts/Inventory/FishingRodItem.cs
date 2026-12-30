using FishNet;
using FishNet.Object;
using UnityEngine;

/// <summary>
/// Caña: pose diagonal procedural, anzuelo con caída y tirón.
/// Grip/Tip quedan listos para parentar a una animación más adelante.
/// </summary>
[DefaultExecutionOrder(110)]
public class FishingRodItem : InventoryItem
{
    public enum RodState : byte
    {
        Idle = 0,
        Flying = 1,
        Pulling = 2
    }

    public enum PullKind : byte
    {
        None = 0,
        Attract = 1,
        Spider = 2
    }

    [Header("Cast")]
    [SerializeField] float castSpeed = 16f;
    [SerializeField] float hookGravity = -22f;
    [SerializeField] float maxDistance = 18f;
    [SerializeField] float hookRadius = 0.08f;
    [SerializeField] float maxFlightTime = 2.4f;

    [Header("Pull")]
    [SerializeField] float pullSpeed = 12f;
    [SerializeField] float arriveDistance = 0.7f;
    [SerializeField]
    [Tooltip("Si mass > esto, un solo jugador no puede atraerlo: cuenta como pared.")]
    float maxPullMass = 25f;
    [SerializeField] float ceilingSkin = 0.55f;
    [SerializeField]
    [Range(0.05f, 1f)]
    [Tooltip("Velocidad del pescador mientras atrae un objeto o jugador (1 = walk).")]
    float attractMoveMultiplier = 0.5f;
    [SerializeField]
    [Range(0f, 1.5f)]
    [Tooltip("Al cancelar el Spider-Man, fracción de la velocidad del tirón que se conserva.")]
    float cancelInertia = 1f;
    [SerializeField]
    [Min(0.1f)]
    [Tooltip("Frenado de la inercia al cancelar el desplazamiento hacia el ancla.")]
    float cancelInertiaDecay = 8f;

    [Header("Pose")]
    [SerializeField] float rodLength = 1.4f;
    [SerializeField] float castPitchDegrees = 42f;

    [Header("Line")]
    [SerializeField] int linePoints = 8;
    [SerializeField] float lineWidth = 0.02f;
    [SerializeField] float lineSag = 0.18f;

    Transform wielder;
    Transform aimSource;
    Vector3 holdBase;
    bool hasHoldBase;
    bool castPose;

    RodState state;
    PullKind pullKind;
    Vector3 hookPos;
    Vector3 hookVel;
    Vector3 castOrigin;
    Vector3 anchorPoint;
    Vector3 anchorNormal;
    float flightTime;
    Transform attractTarget;
    Rigidbody attractBody;
    PlayerMovement attractMotor;
    PlayerMovement spiderMotor;
    bool endingWithCancel;

    Transform hookVisual;
    LineRenderer line;
    static readonly RaycastHit[] CastHits = new RaycastHit[16];

    public bool IsBusy => state != RodState.Idle || castPose;
    public RodState State => state;
    public PullKind CurrentPullKind => pullKind;
    public Vector3 HookPosition => hookPos;
    public Transform Tip { get; private set; }
    public Transform Grip { get; private set; }

    public override void Use()
    {
        TryCast(CaptureAim(), CanSimulate());
    }

    public void BindWielder(Transform player, Transform aim = null)
    {
        wielder = player;
        if (aim != null)
            aimSource = aim;
    }

    public Vector3 CaptureAim()
    {
        if (aimSource != null)
            return aimSource.forward.normalized;
        if (wielder != null)
            return wielder.forward.normalized;
        return Vector3.forward;
    }

    public void SetHoldBase(Vector3 baseHoldPoint)
    {
        holdBase = baseHoldPoint;
        hasHoldBase = true;
    }

    public bool TryCancel()
    {
        if (!IsBusy)
            return false;

        endingWithCancel = true;
        FinishCast();
        endingWithCancel = false;
        return true;
    }

    public bool TryCast(Vector3 aim, bool simulate)
    {
        if (!IsHeld || IsBusy)
            return false;

        castPose = true;
        EnsureVisuals();
        if (!simulate)
            return true;

        Vector3 dir = aim.sqrMagnitude > 0.0001f ? aim.normalized : Vector3.forward;
        castOrigin = GetTipPosition();
        hookPos = castOrigin;
        hookVel = dir * castSpeed;
        flightTime = 0f;
        state = RodState.Flying;
        pullKind = PullKind.None;
        SetHookVisible(true);
        SetLineVisible(true);
        return true;
    }

    public void ApplyNetworkState(RodState next, PullKind kind, Vector3 syncedHook)
    {
        state = next;
        pullKind = kind;
        hookPos = syncedHook;
        castPose = next != RodState.Idle;
        bool show = next != RodState.Idle;
        SetHookVisible(show);
        SetLineVisible(show);
        if (hookVisual != null)
            hookVisual.position = hookPos;
    }

    public void GetHeldPose(Transform player, Vector3 baseHoldPoint, out Vector3 position, out Quaternion rotation)
    {
        Transform basis = player != null ? player : wielder;
        float yaw = basis != null ? basis.eulerAngles.y : transform.eulerAngles.y;
        Vector3 forward = basis != null ? basis.forward : Vector3.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f)
            forward = Vector3.forward;
        forward.Normalize();

        float half = Mathf.Max(0.2f, transform.lossyScale.y);
        if (!castPose)
        {
            position = baseHoldPoint;
            rotation = Quaternion.Euler(0f, yaw, 0f);
            return;
        }

        Vector3 rodDir = (forward + Vector3.up * Mathf.Tan(castPitchDegrees * Mathf.Deg2Rad)).normalized;
        position = baseHoldPoint + rodDir * half;
        rotation = Quaternion.FromToRotation(Vector3.up, rodDir);
    }

    public override void NotifyDropped()
    {
        AbortCast();
        wielder = null;
        aimSource = null;
        hasHoldBase = false;
        castPose = false;
    }

    void Awake()
    {
        base.Awake();
        EnsureVisuals();
        SetHookVisible(false);
        SetLineVisible(false);
    }

    void Update()
    {
        if (!IsHeld || !CanSimulate())
            return;

        if (state == RodState.Flying)
            TickFlight(Time.deltaTime);
        else if (state == RodState.Pulling)
            TickPull(Time.deltaTime);
    }

    void LateUpdate()
    {
        if (IsHeld && wielder != null && hasHoldBase)
        {
            GetHeldPose(wielder, holdBase, out Vector3 pos, out Quaternion rot);
            transform.SetPositionAndRotation(pos, rot);
            if (TryGetComponent(out Rigidbody body))
            {
                body.position = pos;
                body.rotation = rot;
            }
        }

        if (state != RodState.Idle || castPose)
            UpdateVisuals();

        if (CanSimulate())
            PushNetworkState();
    }

    void TickFlight(float dt)
    {
        flightTime += dt;
        hookVel += Vector3.up * hookGravity * dt;
        Vector3 next = hookPos + hookVel * dt;
        Vector3 delta = next - hookPos;
        float dist = delta.magnitude;
        if (dist > 0.0001f
            && SphereCastHook(hookPos, delta / dist, dist, out RaycastHit hit))
        {
            hookPos = hit.point;
            ResolveHit(hit);
            return;
        }

        hookPos = next;
        if (flightTime >= maxFlightTime
            || (hookPos - castOrigin).sqrMagnitude >= maxDistance * maxDistance)
            FinishCast();
    }

    bool SphereCastHook(Vector3 origin, Vector3 dir, float dist, out RaycastHit best)
    {
        best = default;
        int count = Physics.SphereCastNonAlloc(
            origin,
            hookRadius,
            dir,
            CastHits,
            dist,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Collide);

        float bestDist = float.MaxValue;
        bool found = false;
        Transform ownerRoot = wielder != null ? wielder : transform;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = CastHits[i];
            if (hit.collider == null)
                continue;
            if (hit.collider.transform == transform || hit.collider.transform.IsChildOf(transform))
                continue;
            if (ownerRoot != null
                && (hit.collider.transform == ownerRoot || hit.collider.transform.IsChildOf(ownerRoot)))
                continue;
            if (hit.distance < bestDist)
            {
                bestDist = hit.distance;
                best = hit;
                found = true;
            }
        }

        return found;
    }

    void ResolveHit(RaycastHit hit)
    {
        Collider col = hit.collider;
        anchorPoint = hit.point;
        anchorNormal = hit.normal.sqrMagnitude > 0.0001f ? hit.normal.normalized : Vector3.up;

        if (col.GetComponentInParent<CelebrityBrain>() != null)
        {
            FinishCast();
            return;
        }

        PlayerHealth playerHealth = col.GetComponentInParent<PlayerHealth>();
        if (playerHealth != null)
        {
            BeginAttractPlayer(playerHealth);
            return;
        }

        Rigidbody body = col.attachedRigidbody;
        if (body != null && !HoldItemInfo.IsInventoryTool(body) && body.mass > maxPullMass)
        {
            BeginSpider();
            return;
        }

        if (body != null && HoldItemInfo.IsInventoryTool(body))
        {
            if (TryGetHolderHealth(body, out PlayerHealth inventoryHolder))
            {
                BeginAttractPlayer(inventoryHolder);
                return;
            }

            BeginAttractBody(body, body.transform);
            return;
        }

        if (body != null && !body.isKinematic)
        {
            if (TryGetHolderHealth(body, out PlayerHealth propHolder))
            {
                BeginAttractPlayer(propHolder);
                return;
            }

            BeginAttractBody(body, body.transform);
            return;
        }

        if (body != null && TryGetHolderHealth(body, out PlayerHealth kinematicHolder))
        {
            BeginAttractPlayer(kinematicHolder);
            return;
        }

        BeginSpider();
    }

    static bool TryGetHolderHealth(Rigidbody body, out PlayerHealth health)
    {
        health = null;
        if (body == null)
            return false;

        if (PlayerGrab.TryGetHolder(body, out PlayerGrab localHolder)
            && localHolder != null
            && localHolder.TryGetComponent(out health))
            return true;

        NetworkPlayerGrab[] netHolders = FindObjectsByType<NetworkPlayerGrab>(FindObjectsSortMode.None);
        for (int i = 0; i < netHolders.Length; i++)
        {
            NetworkPlayerGrab netGrab = netHolders[i];
            if (netGrab == null || netGrab.HeldObject == null)
                continue;
            if (netGrab.HeldObject.TryGetComponent(out Rigidbody held) && held == body)
                return netGrab.TryGetComponent(out health);
        }

        return false;
    }

    void BeginAttractPlayer(PlayerHealth targetHealth)
    {
        if (targetHealth == null || (wielder != null && targetHealth.transform == wielder))
        {
            FinishCast();
            return;
        }

        pullKind = PullKind.Attract;
        state = RodState.Pulling;
        attractTarget = targetHealth.transform;
        attractBody = null;
        attractMotor = null;
        targetHealth.TryGetComponent(out attractMotor);

        if (targetHealth.IsDead)
        {
            attractMotor = null;
            targetHealth.TryGetComponent(out attractBody);
            return;
        }

        Vector3 dest = GetAttractDestination();
        ApplyPlayerPull(targetHealth, dest, attractTarget);
        SetCasterAttractSlow(true);
    }

    void BeginAttractBody(Rigidbody body, Transform target)
    {
        pullKind = PullKind.Attract;
        state = RodState.Pulling;
        attractBody = body;
        attractTarget = target;
        attractMotor = null;
        if (body != null)
        {
            body.isKinematic = true;
            body.useGravity = false;
        }

        SetCasterAttractSlow(true);
    }

    void BeginSpider()
    {
        if (wielder == null || !wielder.TryGetComponent(out PlayerMovement motor))
        {
            FinishCast();
            return;
        }

        pullKind = PullKind.Spider;
        state = RodState.Pulling;
        spiderMotor = motor;
        Vector3 dest = GetSpiderDestination();
        ApplyPlayerPull(wielder.GetComponent<PlayerHealth>(), dest, null);
    }

    void TickPull(float dt)
    {
        if (pullKind == PullKind.Attract)
        {
            Vector3 dest = GetAttractDestination();
            if (attractMotor != null)
            {
                hookPos = attractTarget != null ? attractTarget.position : hookPos;
                ApplyPlayerPull(attractMotor.GetComponent<PlayerHealth>(), dest, attractTarget);
                if ((attractMotor.transform.position - dest).sqrMagnitude <= arriveDistance * arriveDistance)
                    FinishCast();
                return;
            }

            if (attractBody != null)
            {
                Vector3 next = Vector3.MoveTowards(attractBody.position, dest, pullSpeed * dt);
                attractBody.MovePosition(next);
                hookPos = next;
                if ((next - dest).sqrMagnitude <= arriveDistance * arriveDistance)
                {
                    attractBody.isKinematic = false;
                    attractBody.useGravity = true;
                    FinishCast();
                }

                return;
            }

            if (attractTarget != null)
            {
                hookPos = attractTarget.position;
                if ((attractTarget.position - dest).sqrMagnitude <= arriveDistance * arriveDistance)
                    FinishCast();
                return;
            }

            FinishCast();
            return;
        }

        if (pullKind == PullKind.Spider && spiderMotor != null)
        {
            Vector3 dest = GetSpiderDestination();
            ApplyPlayerPull(spiderMotor.GetComponent<PlayerHealth>(), dest, null);
            hookPos = anchorPoint;
            if ((spiderMotor.transform.position - dest).sqrMagnitude <= arriveDistance * arriveDistance)
                FinishCast();
            return;
        }

        FinishCast();
    }

    Vector3 GetAttractDestination()
    {
        Transform basis = wielder != null ? wielder : transform;
        Vector3 dest = basis.position + basis.forward * 1.1f;
        dest.y = basis.position.y;
        return dest;
    }

    Vector3 GetSpiderDestination()
    {
        Vector3 dest = anchorPoint + anchorNormal * ceilingSkin;
        if (anchorNormal.y > 0.55f)
            dest.y = anchorPoint.y + 0.5f;
        return dest;
    }

    void ApplyPlayerPull(PlayerHealth health, Vector3 dest, Transform follow)
    {
        if (health == null)
            return;

        if (health.TryGetComponent(out NetworkPlayerController net) && net.IsSpawned)
        {
            net.ServerApplyRodPull(dest, null, pullSpeed, arriveDistance);
            return;
        }

        if (health.TryGetComponent(out PlayerMovement motor))
        {
            motor.ClearRodPullBlock();
            motor.BeginRodPull(dest, null, pullSpeed, arriveDistance);
        }
    }

    void SetCasterAttractSlow(bool enabled)
    {
        if (wielder == null)
            return;

        if (wielder.TryGetComponent(out NetworkPlayerController net) && net.IsSpawned)
        {
            net.ServerSetRodAttractSlow(enabled, attractMoveMultiplier);
            return;
        }

        if (wielder.TryGetComponent(out PlayerMovement motor))
            motor.SetRodAttractSlow(enabled, attractMoveMultiplier);
    }

    void FinishCast()
    {
        EndPullMotors();
        SetCasterAttractSlow(false);
        state = RodState.Idle;
        pullKind = PullKind.None;
        castPose = false;
        attractTarget = null;
        attractBody = null;
        attractMotor = null;
        spiderMotor = null;
        SetHookVisible(false);
        SetLineVisible(false);
        PushNetworkState();
    }

    void AbortCast()
    {
        FinishCast();
    }

    void EndPullMotors()
    {
        bool keepInertia = endingWithCancel && pullKind == PullKind.Spider;
        float inertia = cancelInertia;
        float decay = cancelInertiaDecay;

        if (attractMotor != null)
            attractMotor.EndRodPull(false, inertia, decay);
        if (spiderMotor != null)
            spiderMotor.EndRodPull(keepInertia, inertia, decay);

        if (wielder != null && wielder.TryGetComponent(out PlayerMovement selfMotor))
            selfMotor.EndRodPull(keepInertia, inertia, decay);

        if (attractTarget != null
            && attractTarget.TryGetComponent(out NetworkPlayerController net)
            && net.IsSpawned)
            net.ServerEndRodPull(false, inertia, decay);

        if (wielder != null
            && wielder.TryGetComponent(out NetworkPlayerController selfNet)
            && selfNet.IsSpawned)
            selfNet.ServerEndRodPull(keepInertia, inertia, decay);
    }

    bool CanSimulate()
    {
        if (!TryGetComponent(out NetworkObject nob) || !nob.IsSpawned)
            return true;

        return InstanceFinder.IsServerStarted;
    }

    void PushNetworkState()
    {
        if (TryGetComponent(out NetworkFishingRodItem net) && net.IsSpawned)
            net.ServerPublish(state, pullKind, hookPos);
    }

    Vector3 GetTipPosition()
    {
        if (Tip != null)
            return Tip.position;
        return transform.position + transform.up * transform.lossyScale.y;
    }

    Vector3 GetGripPosition()
    {
        if (Grip != null)
            return Grip.position;
        return transform.position - transform.up * transform.lossyScale.y;
    }

    void EnsureVisuals()
    {
        if (Grip == null)
        {
            Transform existing = transform.Find("Grip");
            Grip = existing != null ? existing : CreatePoint("Grip", -1f);
        }

        if (Tip == null)
        {
            Transform existing = transform.Find("Tip");
            Tip = existing != null ? existing : CreatePoint("Tip", 1f);
        }

        if (hookVisual == null)
        {
            Transform existing = transform.Find("Hook");
            if (existing == null)
            {
                GameObject hook = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                hook.name = "Hook";
                hook.transform.SetParent(transform, true);
                hook.transform.localScale = Vector3.one * 0.12f;
                Collider hookCol = hook.GetComponent<Collider>();
                if (hookCol != null)
                    Destroy(hookCol);
                existing = hook.transform;
            }

            hookVisual = existing;
        }

        if (line == null)
        {
            if (!TryGetComponent(out line))
                line = gameObject.AddComponent<LineRenderer>();
            line.positionCount = Mathf.Max(2, linePoints);
            line.startWidth = lineWidth;
            line.endWidth = lineWidth * 0.6f;
            line.useWorldSpace = true;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Shader shader = Shader.Find("Sprites/Default");
            if (shader != null)
                line.material = new Material(shader);
            line.startColor = new Color(0.85f, 0.85f, 0.8f, 1f);
            line.endColor = new Color(0.75f, 0.75f, 0.7f, 1f);
        }
    }

    Transform CreatePoint(string name, float localY)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(0f, localY, 0f);
        return go.transform;
    }

    void SetHookVisible(bool visible)
    {
        EnsureVisuals();
        if (hookVisual != null)
            hookVisual.gameObject.SetActive(visible);
    }

    void SetLineVisible(bool visible)
    {
        EnsureVisuals();
        if (line != null)
            line.enabled = visible;
    }

    void UpdateVisuals()
    {
        EnsureVisuals();
        if (state == RodState.Idle)
            return;

        if (hookVisual != null)
            hookVisual.position = hookPos;

        if (line == null)
            return;

        Vector3 start = GetTipPosition();
        Vector3 end = hookPos;
        int count = line.positionCount;
        for (int i = 0; i < count; i++)
        {
            float t = count == 1 ? 0f : i / (float)(count - 1);
            Vector3 p = Vector3.Lerp(start, end, t);
            p.y -= Mathf.Sin(t * Mathf.PI) * lineSag;
            line.SetPosition(i, p);
        }
    }
}

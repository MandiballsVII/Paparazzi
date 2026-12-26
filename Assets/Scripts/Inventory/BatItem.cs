using System.Collections.Generic;
using FishNet;
using FishNet.Object;
using UnityEngine;

/// <summary>
/// Bate: hold vertical, swing horizontal atrás→delante y golpe por overlap.
/// Sin collider en mano.
/// </summary>
[DefaultExecutionOrder(100)]
public class BatItem : InventoryItem
{
    [Header("Swing")]
    [SerializeField] float swingDuration = 0.42f;
    [SerializeField]
    [Tooltip("Ángulo de inicio detrás del jugador (grados, respecto al forward).")]
    float swingArcStartDegrees = 155f;
    [SerializeField]
    [Tooltip("Ángulo de fin hacia delante del jugador (grados).")]
    float swingArcEndDegrees = 8f;
    [SerializeField]
    [Tooltip("Distancia del mango al centro del jugador durante el arco.")]
    float swingHandleDistance = 0.42f;
    [SerializeField] [Range(0.05f, 0.4f)] float swingWindUp = 0.2f;
    [SerializeField] [Range(0.05f, 0.4f)] float swingRecover = 0.22f;
    [SerializeField] [Range(0f, 1f)] float hitWindowStart = 0.28f;
    [SerializeField] [Range(0f, 1f)] float hitWindowEnd = 0.76f;

    [Header("Hit")]
    [SerializeField] float hitForce = 11f;
    [SerializeField]
    [Tooltip("Masa a la que hitForce se aplica tal cual. Más masa = menos velocidad.")]
    float hitReferenceMass = 2f;
    [SerializeField]
    [Tooltip("Velocidad mínima al golpear props muy pesados.")]
    float hitMinSpeed = 0.45f;
    [SerializeField]
    [Tooltip("Velocidad máxima al golpear props muy ligeros.")]
    float hitMaxSpeed = 18f;
    [SerializeField] [Range(0f, 0.5f)] float hitForceRandom = 0.12f;
    [SerializeField]
    [Tooltip("Componente vertical del lanzamiento (0 = horizontal, 1 = 45° aprox.).")]
    float launchUp = 0.32f;
    [SerializeField] [Range(0f, 0.5f)] float launchUpRandom = 0.1f;
    [SerializeField] float playerKnockback = 7.5f;
    [SerializeField] float playerDamage = 10f;
    [SerializeField] float hitRadius = 0.12f;

    readonly HashSet<int> hitIds = new();
    static readonly Collider[] HitBuffer = new Collider[24];

    Transform wielder;
    bool swinging;
    bool swingFromRight;
    float swingTime;
    float swingT;
    Vector3 holdBase;
    bool hasHoldBase;

    public bool IsSwinging => swinging;

    public override void Use()
    {
        TryStartSwing();
    }

    public void BindWielder(Transform player)
    {
        wielder = player;
    }

    public bool TryStartSwing()
    {
        if (!IsHeld || swinging)
            return false;

        swinging = true;
        swingTime = 0f;
        hitIds.Clear();
        swingFromRight = !swingFromRight;
        return true;
    }

    public void PlayRemoteSwing()
    {
        if (swinging)
            return;

        swinging = true;
        swingTime = 0f;
        hitIds.Clear();
        swingFromRight = !swingFromRight;
    }

    public void SetHoldBase(Vector3 baseHoldPoint)
    {
        holdBase = baseHoldPoint;
        hasHoldBase = true;
    }

    public void GetHeldPose(Transform player, Vector3 baseHoldPoint, out Vector3 position, out Quaternion rotation)
    {
        Transform basis = player != null ? player : wielder;
        float yaw = basis != null ? basis.eulerAngles.y : transform.eulerAngles.y;
        GetRestPose(baseHoldPoint, yaw, out Vector3 restPos, out Quaternion restRot);

        if (!swinging)
        {
            position = restPos;
            rotation = restRot;
            return;
        }

        float windUp = Mathf.Clamp(swingWindUp, 0.05f, 0.4f);
        float recover = Mathf.Clamp(swingRecover, 0.05f, 0.4f);
        float strikeEnd = Mathf.Max(windUp + 0.05f, 1f - recover);

        GetSwingPose(basis, baseHoldPoint, yaw, 0f, out Vector3 startPos, out Quaternion startRot);
        GetSwingPose(basis, baseHoldPoint, yaw, 1f, out Vector3 endPos, out Quaternion endRot);

        if (swingT < windUp)
        {
            float b = Mathf.SmoothStep(0f, 1f, swingT / windUp);
            position = Vector3.Lerp(restPos, startPos, b);
            rotation = Quaternion.Slerp(restRot, startRot, b);
            return;
        }

        if (swingT < strikeEnd)
        {
            float arcT = Mathf.SmoothStep(0f, 1f, (swingT - windUp) / (strikeEnd - windUp));
            GetSwingPose(basis, baseHoldPoint, yaw, arcT, out position, out rotation);
            return;
        }

        float recoverT = Mathf.SmoothStep(0f, 1f, (swingT - strikeEnd) / Mathf.Max(0.0001f, 1f - strikeEnd));
        position = Vector3.Lerp(endPos, restPos, recoverT);
        rotation = Quaternion.Slerp(endRot, restRot, recoverT);
    }

    public override void NotifyDropped()
    {
        swinging = false;
        swingTime = 0f;
        swingT = 0f;
        wielder = null;
        hasHoldBase = false;
        hitIds.Clear();
    }

    void Update()
    {
        if (!swinging)
        {
            swingT = 0f;
            return;
        }

        swingTime += Time.deltaTime;
        swingT = swingDuration > 0.0001f ? Mathf.Clamp01(swingTime / swingDuration) : 1f;
        if (swingT >= 1f)
        {
            swinging = false;
            swingT = 0f;
        }
    }

    void LateUpdate()
    {
        if (!IsHeld || wielder == null || !hasHoldBase)
            return;

        GetHeldPose(wielder, holdBase, out Vector3 pos, out Quaternion rot);
        transform.SetPositionAndRotation(pos, rot);
        if (TryGetComponent(out Rigidbody body))
        {
            body.position = pos;
            body.rotation = rot;
        }

        if (swinging && swingT >= hitWindowStart && swingT <= hitWindowEnd && CanResolveHits())
            ResolveHits();
    }

    void GetRestPose(Vector3 baseHoldPoint, float yaw, out Vector3 position, out Quaternion rotation)
    {
        position = baseHoldPoint;
        rotation = Quaternion.Euler(0f, yaw, 0f);
    }

    void GetSwingPose(
        Transform basis,
        Vector3 baseHoldPoint,
        float yaw,
        float arcT,
        out Vector3 position,
        out Quaternion rotation)
    {
        Vector3 barrelDir = GetBarrelDirection(yaw, arcT);
        Vector3 pivot = basis != null ? basis.position : transform.position;
        pivot.y = baseHoldPoint.y;

        float half = GetBatHalfLength();
        position = pivot + barrelDir * (swingHandleDistance + half);
        rotation = Quaternion.FromToRotation(Vector3.up, barrelDir);
    }

    Vector3 GetBarrelDirection(float yaw, float arcT)
    {
        float side = swingFromRight ? 1f : -1f;
        float angle = Mathf.Lerp(side * swingArcStartDegrees, side * swingArcEndDegrees, arcT);
        Vector3 dir = Quaternion.Euler(0f, yaw + angle, 0f) * Vector3.forward;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f)
            return Vector3.forward;
        return dir.normalized;
    }

    float GetBatHalfLength()
    {
        if (TryGetComponent(out CapsuleCollider capsule))
            return Mathf.Max(0.1f, capsule.height * 0.5f * transform.lossyScale.y);

        return Mathf.Max(0.1f, transform.lossyScale.y);
    }

    bool CanResolveHits()
    {
        if (!TryGetComponent(out NetworkObject nob) || !nob.IsSpawned)
            return true;

        return InstanceFinder.IsServerStarted;
    }

    void ResolveHits()
    {
        GetBatCapsule(out Vector3 tip, out Vector3 handle);
        int count = Physics.OverlapCapsuleNonAlloc(
            handle,
            tip,
            hitRadius,
            HitBuffer,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore);

        Transform ownerRoot = wielder != null ? wielder : transform;
        for (int i = 0; i < count; i++)
        {
            Collider col = HitBuffer[i];
            if (col == null)
                continue;
            if (col.transform == transform || col.transform.IsChildOf(transform))
                continue;
            if (ownerRoot != null && (col.transform == ownerRoot || col.transform.IsChildOf(ownerRoot)))
                continue;

            TryHitCollider(col);
        }
    }

    void TryHitCollider(Collider col)
    {
        if (col.GetComponentInParent<CelebrityBrain>() != null)
            return;

        PlayerHealth playerHealth = col.GetComponentInParent<PlayerHealth>();
        if (playerHealth != null)
        {
            TryHitPlayer(playerHealth);
            return;
        }

        Rigidbody body = col.attachedRigidbody;
        if (body == null || body.isKinematic)
            return;
        if (HoldItemInfo.IsInventoryTool(body))
            return;
        if (body.GetComponentInParent<CharacterController>() != null)
            return;

        int id = body.GetInstanceID();
        if (!hitIds.Add(id))
            return;

        body.AddForce(BuildLaunchVelocity(ResolvePropHitSpeed(body.mass)), ForceMode.VelocityChange);
    }

    void TryHitPlayer(PlayerHealth targetHealth)
    {
        if (targetHealth == null || targetHealth.IsDead)
            return;
        if (wielder != null && targetHealth.transform == wielder)
            return;

        int id = targetHealth.GetInstanceID();
        if (!hitIds.Add(id))
            return;

        targetHealth.TakeDamage(playerDamage);

        Vector3 knock = BuildLaunchVelocity(playerKnockback);
        if (targetHealth.TryGetComponent(out NetworkPlayerController net)
            && net.IsSpawned)
        {
            net.ServerApplyBatKnockback(knock);
            return;
        }

        if (targetHealth.TryGetComponent(out PlayerMovement motor))
            motor.ApplyKnockback(knock);
    }

    float ResolvePropHitSpeed(float mass)
    {
        float safeMass = Mathf.Max(0.01f, mass);
        float reference = Mathf.Max(0.01f, hitReferenceMass);
        float speed = hitForce * (reference / safeMass);
        float minSpeed = Mathf.Max(0f, hitMinSpeed);
        float maxSpeed = Mathf.Max(minSpeed, hitMaxSpeed);
        return Mathf.Clamp(speed, minSpeed, maxSpeed);
    }

    Vector3 BuildLaunchVelocity(float baseForce)
    {
        float force = baseForce * (1f + Random.Range(-hitForceRandom, hitForceRandom));
        float up = Mathf.Max(0f, launchUp * (1f + Random.Range(-launchUpRandom, launchUpRandom)));
        Vector3 flat = GetSwingDirection();
        Vector3 dir = (flat + Vector3.up * up).normalized;
        return dir * force;
    }

    Vector3 GetSwingDirection()
    {
        Transform basis = wielder != null ? wielder : transform;
        float yaw = basis.eulerAngles.y;
        float arcT = 0.5f;
        float windUp = Mathf.Clamp(swingWindUp, 0.05f, 0.4f);
        float recover = Mathf.Clamp(swingRecover, 0.05f, 0.4f);
        float strikeEnd = Mathf.Max(windUp + 0.05f, 1f - recover);
        if (swinging && swingT >= windUp && swingT <= strikeEnd)
            arcT = Mathf.InverseLerp(windUp, strikeEnd, swingT);

        Vector3 barrelDir = GetBarrelDirection(yaw, arcT);
        Vector3 tangent = Vector3.Cross(Vector3.up, barrelDir);
        if (swingFromRight)
            tangent = -tangent;

        Vector3 forward = basis.forward;
        forward.y = 0f;
        Vector3 dir = (tangent.normalized * 0.35f + forward.normalized * 0.85f);
        if (dir.sqrMagnitude < 0.0001f)
            dir = basis.forward;
        dir.y = 0f;
        return dir.normalized;
    }

    void GetBatCapsule(out Vector3 tip, out Vector3 handle)
    {
        float half = GetBatHalfLength();
        Vector3 up = transform.up;
        tip = transform.position + up * half;
        handle = transform.position - up * half;
    }
}

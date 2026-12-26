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
    [SerializeField] float playerKnockback = 7.5f;
    [SerializeField] float playerDamage = 10f;
    [SerializeField] float hitRadius = 0.12f;

    readonly HashSet<int> hitIds = new();
    static readonly Collider[] HitBuffer = new Collider[24];

    Transform wielder;
    Transform aimSource;
    bool swinging;
    bool swingFromRight;
    float swingTime;
    float swingT;
    Vector3 holdBase;
    Vector3 swingAim = Vector3.forward;
    bool hasHoldBase;

    public bool IsSwinging => swinging;

    public override void Use()
    {
        TryStartSwing();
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

    public void SetSwingAim(Vector3 aim)
    {
        swingAim = aim.sqrMagnitude > 0.0001f ? aim.normalized : Vector3.forward;
    }

    public bool TryStartSwing()
    {
        return TryStartSwing(CaptureAim());
    }

    public bool TryStartSwing(Vector3 aim)
    {
        if (!IsHeld || swinging)
            return false;

        SetSwingAim(aim);
        swinging = true;
        swingTime = 0f;
        hitIds.Clear();
        swingFromRight = !swingFromRight;
        return true;
    }

    public void PlayRemoteSwing()
    {
        PlayRemoteSwing(CaptureAim());
    }

    public void PlayRemoteSwing(Vector3 aim)
    {
        if (swinging)
            return;

        SetSwingAim(aim);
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
        aimSource = null;
        hasHoldBase = false;
        swingAim = Vector3.forward;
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
        if (!IsHeld || wielder == null)
            return;

        if (hasHoldBase)
        {
            GetHeldPose(wielder, holdBase, out Vector3 pos, out Quaternion rot);
            transform.SetPositionAndRotation(pos, rot);
            if (TryGetComponent(out Rigidbody body))
            {
                body.position = pos;
                body.rotation = rot;
            }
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
            dir = Vector3.forward;
        dir.Normalize();

        Vector3 aimFlat = swingAim;
        aimFlat.y = 0f;
        if (aimFlat.sqrMagnitude < 0.0001f)
            aimFlat = Vector3.forward;
        aimFlat.Normalize();

        float pitchDeg = -Mathf.Asin(Mathf.Clamp(swingAim.y, -1f, 1f)) * Mathf.Rad2Deg;
        Vector3 pitchAxis = Vector3.Cross(Vector3.up, aimFlat);
        if (pitchAxis.sqrMagnitude < 0.0001f)
            pitchAxis = Vector3.right;
        return (Quaternion.AngleAxis(pitchDeg, pitchAxis.normalized) * dir).normalized;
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
            QueryTriggerInteraction.Collide);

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

        if (col.isTrigger)
            return;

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
        return GetSwingDirection() * force;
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
        Vector3 aimFlat = swingAim;
        aimFlat.y = 0f;
        if (aimFlat.sqrMagnitude < 0.0001f)
            aimFlat = basis.forward;
        aimFlat.y = 0f;
        if (aimFlat.sqrMagnitude < 0.0001f)
            aimFlat = Vector3.forward;
        aimFlat.Normalize();

        Vector3 tangent = Vector3.Cross(Vector3.up, barrelDir);
        tangent.y = 0f;
        if (tangent.sqrMagnitude < 0.0001f)
            tangent = Vector3.Cross(Vector3.up, aimFlat);
        if (swingFromRight)
            tangent = -tangent;
        tangent.Normalize();

        Vector3 flat = tangent * 0.35f + aimFlat * 0.85f;
        if (flat.sqrMagnitude < 0.0001f)
            flat = aimFlat;
        flat.y = 0f;
        flat.Normalize();

        float pitch = Mathf.Asin(Mathf.Clamp(swingAim.y, -1f, 1f));
        Vector3 dir = flat * Mathf.Cos(pitch) + Vector3.up * Mathf.Sin(pitch);
        if (dir.sqrMagnitude < 0.0001f)
            dir = swingAim;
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

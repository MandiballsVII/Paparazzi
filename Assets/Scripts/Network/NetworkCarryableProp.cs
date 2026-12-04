using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;

/// <summary>
/// Agarre cooperativo en red: latch libre; lift cuando mass &lt;= suma capacidades.
/// Multi-lift: springs en server. Solo-lift: kinematic al hold del único holder.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
[DisallowMultipleComponent]
public class NetworkCarryableProp : NetworkBehaviour
{
    struct HoldSample
    {
        public Vector3 position;
        public Quaternion rotation;
        public bool valid;
    }

    [SerializeField] int maxHolders = 4;
    [SerializeField] float springStrength = 40f;
    [SerializeField] float springDamping = 8f;
    [SerializeField] float maxSpringForce = 120f;

    [Header("Multi Yaw (input)")]
    [SerializeField] float multiYawSpeed = 90f;
    [SerializeField] float multiYawDeadzone = 0.08f;
    [SerializeField] float multiYawScrollDegrees = 10f;
    [SerializeField] bool freezePitchRollWhileMulti = true;

    [Header("Heavy Release")]
    [SerializeField] [Range(0f, 1f)] float releaseHorizontalKeep = 0.08f;
    [SerializeField] [Range(0f, 1f)] float releaseUpwardKeep = 0.05f;
    [SerializeField] [Range(0f, 1f)] float releaseDownwardKeep = 1f;
    [SerializeField] float maxReleaseSpeed = 1.75f;
    [SerializeField] [Range(0f, 1f)] float throwImpulseScale = 0.18f;
    [SerializeField] float maxThrowImpulse = 6f;

    readonly SyncVar<int> holderCount = new();
    readonly SyncVar<bool> isLifting = new();

    Rigidbody body;
    readonly Dictionary<int, float> holderCapacity = new(); // ObjectId -> maxGrabMass
    readonly List<NetworkObject> holders = new();
    readonly Dictionary<int, HoldSample> samples = new();
    readonly Dictionary<int, float> rotateAxisByHolder = new();
    readonly Dictionary<int, float> rotateImpulseByHolder = new();
    bool soloKinematic;
    RigidbodyConstraints constraintsBeforeMulti;
    bool multiConstraintsApplied;

    public int HolderCount => IsSpawned ? holderCount.Value : holders.Count;
    public bool IsLifting => IsSpawned ? isLifting.Value : false;

    /// <summary>
    /// Copia springs/yaw/release al CarryableProp local (instancia offline del mismo prefab).
    /// </summary>
    public void CopyTuningTo(CarryableProp local)
    {
        if (local == null)
            return;

        local.ApplySharedTuning(
            maxHolders,
            springStrength,
            springDamping,
            maxSpringForce,
            multiYawSpeed,
            multiYawDeadzone,
            multiYawScrollDegrees,
            freezePitchRollWhileMulti,
            releaseHorizontalKeep,
            releaseUpwardKeep,
            releaseDownwardKeep,
            maxReleaseSpeed,
            throwImpulseScale,
            maxThrowImpulse);
    }

    void Awake()
    {
        TryGetComponent(out body);
    }

    public bool CanLatch(float maxGrabMassPerPlayer)
    {
        if (body == null && !TryGetComponent(out body))
            return false;
        int current = IsServerInitialized ? holders.Count : holderCount.Value;
        if (current >= maxHolders)
            return false;
        return CarryableProp.RequiredHolders(body.mass, maxGrabMassPerPlayer) <= maxHolders;
    }

    public bool CanAcceptGrab(float maxGrabMassPerPlayer) => CanLatch(maxGrabMassPerPlayer);

    float TotalCapacity()
    {
        float sum = 0f;
        foreach (float c in holderCapacity.Values)
            sum += c;
        return sum;
    }

    bool ComputeLiftable() => body != null && body.mass <= TotalCapacity();

    public bool ServerTryAddHolder(NetworkObject holder, float maxGrabMassPerPlayer)
    {
        if (!IsServerInitialized || holder == null || body == null)
            return false;
        if (!CanLatch(maxGrabMassPerPlayer))
            return false;
        if (holders.Contains(holder))
            return true;

        holders.Add(holder);
        holderCapacity[holder.ObjectId] = maxGrabMassPerPlayer;
        rotateAxisByHolder[holder.ObjectId] = 0f;
        rotateImpulseByHolder[holder.ObjectId] = 0f;
        holderCount.Value = holders.Count;
        RefreshLiftState();
        return true;
    }

    public void ServerRemoveHolder(NetworkObject holder, Vector3 throwImpulse)
    {
        if (!IsServerInitialized || holder == null)
            return;

        int id = holder.ObjectId;
        holders.Remove(holder);
        holderCapacity.Remove(id);
        samples.Remove(id);
        rotateAxisByHolder.Remove(id);
        rotateImpulseByHolder.Remove(id);
        holderCount.Value = holders.Count;

        if (holders.Count == 0)
        {
            EndLift(throwImpulse);
            isLifting.Value = false;
            return;
        }

        RefreshLiftState();
    }

    public void ServerSubmitHold(NetworkObject holder, Vector3 position, Quaternion rotation)
    {
        if (!IsServerInitialized || holder == null || !holders.Contains(holder))
            return;
        if (!isLifting.Value)
            return;

        samples[holder.ObjectId] = new HoldSample
        {
            position = position,
            rotation = rotation,
            valid = true
        };
    }

    public void ServerSubmitRotate(NetworkObject holder, float axis, float scrollUnits)
    {
        if (!IsServerInitialized || holder == null || !holders.Contains(holder))
            return;
        if (!isLifting.Value || holders.Count < 2)
            return;

        int id = holder.ObjectId;
        rotateAxisByHolder[id] = Mathf.Clamp(axis, -1f, 1f);
        if (Mathf.Abs(scrollUnits) > 0.0001f)
        {
            rotateImpulseByHolder.TryGetValue(id, out float pending);
            rotateImpulseByHolder[id] = pending + scrollUnits * multiYawScrollDegrees;
        }
    }

    public bool ServerIsHolding(NetworkObject holder)
    {
        return IsServerInitialized && holder != null && holders.Contains(holder);
    }

    void RefreshLiftState()
    {
        bool wantLift = ComputeLiftable() && holders.Count > 0;
        if (wantLift && !isLifting.Value)
        {
            BeginLift();
            isLifting.Value = true;
        }
        else if (!wantLift && isLifting.Value)
        {
            EndLift(Vector3.zero);
            isLifting.Value = false;
        }
        else if (wantLift)
            UpdateSoloKinematicMode();
    }

    void UpdateSoloKinematicMode()
    {
        bool wantSolo = holders.Count == 1;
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
        if (body == null)
            return;

        soloKinematic = holders.Count == 1;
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
            CarryableProp.ApplyHeavyRelease(
                body,
                throwImpulse,
                applyThrow: holders.Count == 0 && throwImpulse.sqrMagnitude > 0.0001f,
                releaseHorizontalKeep,
                releaseUpwardKeep,
                releaseDownwardKeep,
                maxReleaseSpeed,
                throwImpulseScale,
                maxThrowImpulse);
        }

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
        for (int i = 0; i < holders.Count; i++)
        {
            NetworkObject holder = holders[i];
            if (holder == null)
                continue;

            int id = holder.ObjectId;
            rotateAxisByHolder.TryGetValue(id, out float axis);
            rotateImpulseByHolder.TryGetValue(id, out float impulse);
            bool hasAxis = Mathf.Abs(axis) > multiYawDeadzone;
            bool hasImpulse = Mathf.Abs(impulse) > 0.0001f;
            if (!hasAxis && !hasImpulse)
                continue;

            if (hasAxis)
                degrees += axis * multiYawSpeed * deltaTime;
            if (hasImpulse)
            {
                degrees += impulse;
                rotateImpulseByHolder[id] = 0f;
            }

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

        body.MoveRotation(Quaternion.Euler(0f, degrees, 0f) * body.rotation);
    }

    void FixedUpdate()
    {
        if (!IsServerInitialized || !isLifting.Value || body == null || holders.Count == 0)
            return;

        if (soloKinematic || body.isKinematic)
        {
            if (!soloKinematic || holders.Count != 1)
                return;

            NetworkObject only = holders[0];
            if (only == null || !samples.TryGetValue(only.ObjectId, out HoldSample sample) || !sample.valid)
                return;

            body.MovePosition(sample.position);
            body.MoveRotation(sample.rotation);
            body.transform.SetPositionAndRotation(sample.position, sample.rotation);
            return;
        }

        Vector3 forceSum = Vector3.zero;
        int count = 0;
        for (int i = 0; i < holders.Count; i++)
        {
            NetworkObject holder = holders[i];
            if (holder == null)
                continue;
            if (!samples.TryGetValue(holder.ObjectId, out HoldSample sample) || !sample.valid)
                continue;

            Vector3 delta = sample.position - body.worldCenterOfMass;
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

    public override void OnStopServer()
    {
        base.OnStopServer();
        holders.Clear();
        holderCapacity.Clear();
        samples.Clear();
        rotateAxisByHolder.Clear();
        rotateImpulseByHolder.Clear();
        holderCount.Value = 0;
        if (isLifting.Value)
            EndLift(Vector3.zero);
        isLifting.Value = false;
    }
}

using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;

/// <summary>
/// Agarre cooperativo en red. mass &lt;= maxGrabMass * holders.
/// El server promedia las poses de hold de cada jugador.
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

    readonly SyncVar<int> holderCount = new();

    Rigidbody body;
    readonly List<NetworkObject> holders = new();
    readonly Dictionary<int, HoldSample> samples = new();
    bool wasKinematic;
    bool usedGravity;
    bool carrying;

    public int HolderCount => IsSpawned ? holderCount.Value : holders.Count;

    void Awake()
    {
        TryGetComponent(out body);
    }

    public bool CanAcceptGrab(float maxGrabMassPerPlayer)
    {
        if (body == null && !TryGetComponent(out body))
            return false;
        int current = IsServerInitialized ? holders.Count : holderCount.Value;
        return CarryableProp.CanAcceptGrab(body, maxGrabMassPerPlayer, current);
    }

    public bool ServerTryAddHolder(NetworkObject holder, float maxGrabMassPerPlayer)
    {
        if (!IsServerInitialized || holder == null || body == null)
            return false;
        if (!CanAcceptGrab(maxGrabMassPerPlayer))
            return false;
        if (holders.Contains(holder))
            return true;

        holders.Add(holder);
        holderCount.Value = holders.Count;
        if (holders.Count == 1)
            BeginCarry();
        return true;
    }

    public void ServerRemoveHolder(NetworkObject holder, Vector3 throwImpulse)
    {
        if (!IsServerInitialized || holder == null)
            return;

        int id = holder.ObjectId;
        holders.Remove(holder);
        samples.Remove(id);
        holderCount.Value = holders.Count;

        if (holders.Count == 0)
            EndCarry(throwImpulse);
    }

    public void ServerSubmitHold(NetworkObject holder, Vector3 position, Quaternion rotation)
    {
        if (!IsServerInitialized || holder == null || !holders.Contains(holder))
            return;

        samples[holder.ObjectId] = new HoldSample
        {
            position = position,
            rotation = rotation,
            valid = true
        };
    }

    public bool ServerIsHolding(NetworkObject holder)
    {
        return IsServerInitialized && holder != null && holders.Contains(holder);
    }

    void FixedUpdate()
    {
        if (!IsServerInitialized || !carrying || holders.Count == 0 || body == null)
            return;

        Vector3 sumPos = Vector3.zero;
        Vector3 sumFwd = Vector3.zero;
        Vector3 sumUp = Vector3.zero;
        int count = 0;

        for (int i = 0; i < holders.Count; i++)
        {
            NetworkObject holder = holders[i];
            if (holder == null)
                continue;
            if (!samples.TryGetValue(holder.ObjectId, out HoldSample sample) || !sample.valid)
                continue;

            sumPos += sample.position;
            sumFwd += sample.rotation * Vector3.forward;
            sumUp += sample.rotation * Vector3.up;
            count++;
        }

        if (count == 0)
            return;

        Vector3 pos = sumPos / count;
        if (sumFwd.sqrMagnitude < 0.0001f)
            sumFwd = transform.forward;
        if (sumUp.sqrMagnitude < 0.0001f)
            sumUp = Vector3.up;
        Quaternion rot = Quaternion.LookRotation(sumFwd.normalized, sumUp.normalized);

        body.MovePosition(pos);
        body.MoveRotation(rot);
        body.transform.SetPositionAndRotation(pos, rot);
    }

    void BeginCarry()
    {
        if (body == null || carrying)
            return;

        wasKinematic = body.isKinematic;
        usedGravity = body.useGravity;
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.useGravity = false;
        body.isKinematic = true;
        carrying = true;
    }

    void EndCarry(Vector3 throwImpulse)
    {
        if (body == null)
        {
            carrying = false;
            samples.Clear();
            return;
        }

        bool revivedPlayer = TryGetComponent(out PlayerHealth health) && !health.IsDead;
        if (revivedPlayer)
        {
            body.isKinematic = true;
            body.useGravity = false;
        }
        else
        {
            body.isKinematic = wasKinematic;
            body.useGravity = usedGravity;
            if (!body.isKinematic && throwImpulse.sqrMagnitude > 0f)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.AddForce(throwImpulse, ForceMode.Impulse);
            }
        }

        carrying = false;
        samples.Clear();
    }

    public override void OnStopServer()
    {
        base.OnStopServer();
        holders.Clear();
        samples.Clear();
        holderCount.Value = 0;
        if (carrying)
            EndCarry(Vector3.zero);
    }
}

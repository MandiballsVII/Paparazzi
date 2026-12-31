using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Capa de red del agarre. Multi-hold vía <see cref="NetworkCarryableProp"/>.
/// </summary>
[RequireComponent(typeof(PlayerInput))]
[RequireComponent(typeof(PlayerGrab))]
public class NetworkPlayerGrab : NetworkBehaviour
{
    readonly SyncVar<bool> isHolding = new();
    readonly SyncVar<NetworkObject> heldSync = new();

    PlayerGrab grab;
    NetworkObject heldObject;
    bool wasKinematic;
    bool usedGravity;
    bool hooksWired;
    bool usingSharedCarry;

    public bool IsHolding => isHolding.Value;
    public NetworkObject HeldObject => heldObject;

    void Awake()
    {
        EnsureGrab();
        grab.GrabActive = false;
        grab.ClearNetworkHandlers();

        isHolding.OnChange += OnIsHoldingChanged;
        heldSync.OnChange += OnHeldSyncChanged;
    }

    void OnDestroy()
    {
        isHolding.OnChange -= OnIsHoldingChanged;
        heldSync.OnChange -= OnHeldSyncChanged;
    }

    void EnsureGrab()
    {
        if (!TryGetComponent(out grab))
            grab = gameObject.AddComponent<PlayerGrab>();
    }

    public override void OnStartClient()
    {
        base.OnStartClient();
        if (IsOwner)
            WireOwnerHooks();
        else
        {
            grab.GrabActive = false;
            grab.ClearNetworkHandlers();
        }

        SyncLocalHoldFromVars();
    }

    public override void OnStopClient()
    {
        base.OnStopClient();
        UnwireOwnerHooks();
        grab.ReleaseHold(Vector3.zero, restorePhysics: false);
        if (IsServerInitialized)
            ForceDrop(Vector3.zero);
    }

    void WireOwnerHooks()
    {
        if (hooksWired || grab == null)
            return;

        grab.NetworkGrabHandler = TryNetworkGrab;
        grab.NetworkDropHandler = impulse => DropServerRpc(impulse);
        grab.NetworkHoldSyncHandler = (pos, rot) => UpdateHoldServerRpc(pos, rot);
        grab.NetworkRotateSyncHandler = (axis, scrollUnits) => RotateHoldServerRpc(axis, scrollUnits);
        grab.SoftPushDynamicHandler = SoftPushDynamicFromMotor;
        grab.NetworkUseHandler = aim => UseHeldServerRpc(aim);
        grab.NetworkRodCancelHandler = () => CancelRodServerRpc();
        grab.GrabActive = true;
        grab.RebindActionsForPrivateAsset();
        hooksWired = true;
    }

    void UnwireOwnerHooks()
    {
        if (!hooksWired || grab == null)
            return;

        grab.ClearNetworkHandlers();
        grab.GrabActive = false;
        hooksWired = false;
    }

    bool TryNetworkGrab(RaycastHit hit)
    {
        if (hit.rigidbody == null)
            return true;

        bool isDeadPlayer = hit.rigidbody.TryGetComponent(out PlayerHealth targetHealth) && targetHealth.IsDead;
        if (PlayerChiliEffect.IsActiveOn(this) && !HoldItemInfo.IsInventoryTool(hit.rigidbody))
            return true;

        if (!isDeadPlayer)
        {
            if (hit.rigidbody.TryGetComponent(out NetworkCarryableProp shared))
            {
                if (!shared.CanLatch(grab.MaxGrabMass))
                    return true;
            }
            else if (hit.rigidbody.mass > grab.MaxGrabMass)
                return true;
        }

        NetworkObject nob = hit.rigidbody.GetComponentInParent<NetworkObject>();
        if (nob == null || !nob.IsSpawned)
            return true;

        if (nob == NetworkObject)
            return true;

        GrabServerRpc(nob);
        return true;
    }

    void SoftPushDynamicFromMotor(Rigidbody body, Vector3 fromPoint)
    {
        if (body == null)
            return;

        NetworkObject nob = body.GetComponentInParent<NetworkObject>();
        if (nob == null || !nob.IsSpawned)
            return;

        SoftPushDynamicServerRpc(nob, fromPoint);
    }

    void OnIsHoldingChanged(bool prev, bool next, bool asServer)
    {
        if (asServer)
            return;
        SyncLocalHoldFromVars();
    }

    void OnHeldSyncChanged(NetworkObject prev, NetworkObject next, bool asServer)
    {
        if (asServer)
            return;
        SyncLocalHoldFromVars();
    }

    void SyncLocalHoldFromVars()
    {
        if (grab == null)
            return;

        if (!isHolding.Value || heldSync.Value == null)
        {
            if (grab.IsHolding)
                grab.ReleaseHold(Vector3.zero, restorePhysics: false);
            return;
        }

        if (!heldSync.Value.TryGetComponent(out Rigidbody body))
            return;

        Collider col = HeldObjectHoldQuery.ResolvePrimaryCollider(body, null);
        grab.AttachHold(body, col, configurePhysics: false);
    }

    [ServerRpc]
    void GrabServerRpc(NetworkObject target, NetworkConnection caller = null)
    {
        if (target == null || !target.IsSpawned)
            return;

        if (!target.TryGetComponent(out Rigidbody body))
            return;

        bool isDeadPlayer = target.TryGetComponent(out PlayerHealth targetHealth) && targetHealth.IsDead;
        usingSharedCarry = target.TryGetComponent(out NetworkCarryableProp shared);

        if (PlayerChiliEffect.IsActiveOn(this) && !HoldItemInfo.IsInventoryTool(body))
            return;

        if (!isDeadPlayer)
        {
            if (usingSharedCarry)
            {
                if (!shared.ServerTryAddHolder(NetworkObject, grab.MaxGrabMass))
                    return;
            }
            else if (body.mass > grab.MaxGrabMass)
                return;
        }
        // Latch permitido aunque aún no haya lift (mass > maxGrabMass * 1).

        if (heldObject != null)
            ForceDrop(Vector3.zero);

        heldObject = target;
        heldSync.Value = target;

        if (!usingSharedCarry)
        {
            wasKinematic = body.isKinematic;
            usedGravity = body.useGravity;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.useGravity = false;
            body.isKinematic = true;
        }

        SetInventoryHeld(target, true);
        if (target.TryGetComponent(out BatItem bat))
            bat.BindWielder(transform);
        if (target.TryGetComponent(out FishingRodItem fishingRod))
            fishingRod.BindWielder(transform);
        isHolding.Value = true;

        if (IsOwner && grab != null)
        {
            Collider col = HeldObjectHoldQuery.ResolvePrimaryCollider(body, null);
            grab.AttachHold(body, col, configurePhysics: false);
        }
    }

    [ServerRpc]
    void DropServerRpc(Vector3 impulse)
    {
        ForceDrop(impulse);
    }

    [ServerRpc]
    void UseHeldServerRpc(Vector3 aim)
    {
        if (heldObject == null)
            return;
        if (heldObject.TryGetComponent(out NetworkUmbrellaItem umbrella))
        {
            umbrella.ServerToggle();
            return;
        }

        if (heldObject.TryGetComponent(out NetworkBatItem bat))
            bat.ServerSwing(aim);

        if (heldObject.TryGetComponent(out NetworkFishingRodItem fishingRod))
            fishingRod.ServerCast(aim);

        if (heldObject.TryGetComponent(out NetworkChiliItem chili))
        {
            ServerConsumeChili(chili);
            return;
        }
    }

    void ServerConsumeChili(NetworkChiliItem chili)
    {
        if (chili == null || heldObject == null)
            return;
        if (!heldObject.TryGetComponent(out ChiliItem item))
            return;

        if (!TryGetComponent(out PlayerChiliEffect effect))
            effect = gameObject.AddComponent<PlayerChiliEffect>();
        effect.Apply(item.DurationSeconds, item.EndDamage);

        heldObject = null;
        usingSharedCarry = false;
        if (IsServerInitialized)
        {
            heldSync.Value = default;
            isHolding.Value = false;
        }

        if (grab != null && grab.IsHolding)
            grab.ReleaseHold(Vector3.zero, restorePhysics: false);

        chili.ServerDespawnConsumed();
    }

    [ServerRpc]
    void CancelRodServerRpc()
    {
        if (heldObject == null)
            return;
        if (heldObject.TryGetComponent(out NetworkFishingRodItem fishingRod))
            fishingRod.ServerCancel();
    }

    [ServerRpc]
    void UpdateHoldServerRpc(Vector3 position, Quaternion rotation)
    {
        if (heldObject == null)
            return;

        if (heldObject.TryGetComponent(out NetworkCarryableProp shared))
        {
            shared.ServerSubmitHold(NetworkObject, position, rotation);
            return;
        }

        if (!heldObject.TryGetComponent(out Rigidbody body))
            return;

        body.MovePosition(position);
        body.MoveRotation(rotation);
        body.transform.SetPositionAndRotation(position, rotation);
    }

    [ServerRpc]
    void RotateHoldServerRpc(float axis, float scrollUnits)
    {
        if (heldObject == null)
            return;
        if (!heldObject.TryGetComponent(out NetworkCarryableProp shared))
            return;

        shared.ServerSubmitRotate(NetworkObject, axis, scrollUnits);
    }

    [ServerRpc]
    void SoftPushDynamicServerRpc(NetworkObject target, Vector3 fromPoint)
    {
        if (target == null || !target.TryGetComponent(out Rigidbody body) || body.isKinematic)
            return;

        float force = grab != null ? grab.PushForce : 80f;
        float maxSpeed = grab != null ? grab.MaxSoftPushSpeed : 3f;
        float maxMass = grab != null ? grab.MaxPushMass : 8f;
        PlayerSoftPush.SoftPushDynamicBody(body, fromPoint, force, maxSpeed, maxMass);
    }

    void ForceDrop(Vector3 impulse)
    {
        if (heldObject != null
            && heldObject.TryGetComponent(out FishingRodItem busyRod)
            && busyRod.IsBusy)
            return;

        if (heldObject != null)
        {
            if (heldObject.TryGetComponent(out NetworkUmbrellaItem umbrella))
                umbrella.ServerClose();
            SetInventoryHeld(heldObject, false);

            if (heldObject.TryGetComponent(out NetworkCarryableProp shared)
                && shared.ServerIsHolding(NetworkObject))
            {
                shared.ServerRemoveHolder(NetworkObject, impulse);
            }
            else if (heldObject.TryGetComponent(out Rigidbody body))
            {
                bool revivedPlayer = heldObject.TryGetComponent(out PlayerHealth heldHealth) && !heldHealth.IsDead;
                if (revivedPlayer)
                {
                    body.isKinematic = true;
                    body.useGravity = false;
                }
                else
                {
                    body.isKinematic = wasKinematic;
                    body.useGravity = usedGravity;

                    if (!body.isKinematic && impulse.sqrMagnitude > 0f)
                    {
                        body.linearVelocity = Vector3.zero;
                        body.angularVelocity = Vector3.zero;
                        body.AddForce(impulse, ForceMode.Impulse);
                    }
                }
            }
        }

        heldObject = null;
        usingSharedCarry = false;
        if (IsServerInitialized)
        {
            heldSync.Value = default;
            isHolding.Value = false;
        }

        if (grab != null && grab.IsHolding)
            grab.ReleaseHold(Vector3.zero, restorePhysics: false);
    }

    static void SetInventoryHeld(NetworkObject target, bool held)
    {
        if (target != null && target.TryGetComponent(out InventoryItem item))
            item.SetHeld(held);
    }
}

using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;

/// <summary>
/// Estado de la caña en red: el servidor simula; los clientes ven pose, anzuelo e hilo.
/// </summary>
[RequireComponent(typeof(FishingRodItem))]
public class NetworkFishingRodItem : NetworkBehaviour
{
    readonly SyncVar<byte> state = new();
    readonly SyncVar<byte> pullKind = new();
    readonly SyncVar<Vector3> hookPos = new();

    FishingRodItem rod;

    void Awake()
    {
        TryGetComponent(out rod);
    }

    public override void OnStartNetwork()
    {
        base.OnStartNetwork();
        state.OnChange += OnStateChanged;
        hookPos.OnChange += OnHookChanged;
    }

    public override void OnStopNetwork()
    {
        base.OnStopNetwork();
        state.OnChange -= OnStateChanged;
        hookPos.OnChange -= OnHookChanged;
    }

    public override void OnStartClient()
    {
        base.OnStartClient();
        ApplyRemote();
    }

    public void ServerCast(Vector3 aim)
    {
        if (!IsServerInitialized || rod == null)
            return;

        // El host ya lanzó en local sobre la misma instancia: no tratar IsBusy como cancel.
        if (!rod.IsBusy)
            rod.TryCast(aim, simulate: true);

        ServerPublish(rod.State, rod.CurrentPullKind, rod.HookPosition);
    }

    public void ServerCancel()
    {
        if (!IsServerInitialized || rod == null)
            return;

        if (rod.IsBusy)
            rod.TryCancel();

        ServerPublish(rod.State, rod.CurrentPullKind, rod.HookPosition);
    }

    public void ServerPublish(FishingRodItem.RodState next, FishingRodItem.PullKind kind, Vector3 hook)
    {
        if (!IsServerInitialized)
            return;

        state.Value = (byte)next;
        pullKind.Value = (byte)kind;
        hookPos.Value = hook;
    }

    void OnStateChanged(byte prev, byte next, bool asServer)
    {
        ApplyRemote();
    }

    void OnHookChanged(Vector3 prev, Vector3 next, bool asServer)
    {
        ApplyRemote();
    }

    void ApplyRemote()
    {
        if (rod == null)
            TryGetComponent(out rod);
        if (rod == null)
            return;
        if (IsServerInitialized)
            return;

        rod.ApplyNetworkState(
            (FishingRodItem.RodState)state.Value,
            (FishingRodItem.PullKind)pullKind.Value,
            hookPos.Value);
    }
}

using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;

/// <summary>
/// Estado abierto/cerrado del paraguas en red.
/// </summary>
[RequireComponent(typeof(UmbrellaItem))]
public class NetworkUmbrellaItem : NetworkBehaviour
{
    readonly SyncVar<bool> isOpen = new();

    UmbrellaItem umbrella;

    void Awake()
    {
        TryGetComponent(out umbrella);
    }

    public override void OnStartNetwork()
    {
        base.OnStartNetwork();
        isOpen.OnChange += OnOpenChanged;
    }

    public override void OnStopNetwork()
    {
        base.OnStopNetwork();
        isOpen.OnChange -= OnOpenChanged;
    }

    public override void OnStartClient()
    {
        base.OnStartClient();
        ApplyOpen(isOpen.Value);
    }

    public void ServerToggle()
    {
        if (!IsServerInitialized)
            return;

        isOpen.Value = !isOpen.Value;
    }

    public void ServerClose()
    {
        if (!IsServerInitialized || !isOpen.Value)
            return;

        isOpen.Value = false;
    }

    void OnOpenChanged(bool prev, bool next, bool asServer)
    {
        ApplyOpen(next);
    }

    void ApplyOpen(bool open)
    {
        if (umbrella == null)
            TryGetComponent(out umbrella);
        if (umbrella != null)
            umbrella.SetOpen(open);
    }
}

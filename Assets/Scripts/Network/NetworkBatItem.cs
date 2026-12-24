using FishNet.Object;
using UnityEngine;

/// <summary>
/// Swing del bate en red: el servidor valida el golpe; los observers ven el arco.
/// </summary>
[RequireComponent(typeof(BatItem))]
public class NetworkBatItem : NetworkBehaviour
{
    BatItem bat;

    void Awake()
    {
        TryGetComponent(out bat);
    }

    public void ServerSwing()
    {
        if (!IsServerInitialized || bat == null)
            return;
        // El owner ya predijo el swing en local; no reiniciar en host.
        if (!bat.IsSwinging && !bat.TryStartSwing())
            return;

        PlaySwingObserversRpc();
    }

    [ObserversRpc]
    void PlaySwingObserversRpc()
    {
        if (bat == null)
            TryGetComponent(out bat);
        if (bat != null)
            bat.PlayRemoteSwing();
    }
}

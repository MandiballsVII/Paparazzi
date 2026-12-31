using FishNet.Object;
using UnityEngine;

/// <summary>
/// Despawn de red del chili al consumirse.
/// </summary>
[RequireComponent(typeof(ChiliItem))]
public class NetworkChiliItem : NetworkBehaviour
{
    public void ServerDespawnConsumed()
    {
        if (!IsServerInitialized || !IsSpawned)
            return;

        Despawn();
    }
}

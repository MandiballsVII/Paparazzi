using FishNet;
using FishNet.Managing;
using FishNet.Object;
using FishNet.Transporting;
using UnityEngine;

public class OnlineArenaSpawner : MonoBehaviour
{
    [SerializeField]
    NetworkObject physicsBoxPrefab;

    [SerializeField]
    NetworkObject physicsSpherePrefab;

    [SerializeField]
    NetworkObject carryProp2Prefab;

    [SerializeField]
    NetworkObject carryProp3Prefab;

    [SerializeField]
    NetworkObject furnitureChairPrefab;

    [SerializeField]
    NetworkObject furnitureVasePrefab;

    [SerializeField]
    NetworkObject furniturePaintingPrefab;

    [SerializeField]
    NetworkObject furnitureNightstandPrefab;

    [SerializeField]
    NetworkObject furnitureCoatRackPrefab;

    [SerializeField]
    NetworkObject umbrellaPrefab;

    [SerializeField]
    NetworkObject batPrefab;

    [SerializeField]
    NetworkObject fishingRodPrefab;

    [SerializeField]
    NetworkObject chiliPrefab;

    bool spawned;
    NetworkManager networkManager;

    void OnEnable()
    {
        networkManager = InstanceFinder.NetworkManager;
        if (networkManager == null)
            networkManager = FindAnyObjectByType<NetworkManager>();

        if (networkManager != null)
            networkManager.ServerManager.OnServerConnectionState += OnServerConnectionState;
    }

    void OnDisable()
    {
        if (networkManager != null)
            networkManager.ServerManager.OnServerConnectionState -= OnServerConnectionState;
    }

    void OnServerConnectionState(ServerConnectionStateArgs args)
    {
        if (args.ConnectionState == LocalConnectionState.Started)
            SpawnNetworkPropsIfServer();
    }

    public void SpawnNetworkPropsIfServer()
    {
        if (spawned)
            return;

        NetworkManager nm = InstanceFinder.NetworkManager;
        if (nm == null || !nm.IsServerStarted)
            return;

        ResolvePrefabs();

        if (physicsBoxPrefab == null || physicsSpherePrefab == null)
        {
            Debug.LogError(
                "Faltan prefabs de físicas de red. Ejecuta Tools > Paparazzi > Setup Carry Mass Prefabs."
            );
            return;
        }

        for (int i = 0; i < ArenaPhysicsProps.LightBoxes.Length; i++)
            SpawnBox(physicsBoxPrefab, ArenaPhysicsProps.LightBoxes[i]);

        for (int i = 0; i < ArenaPhysicsProps.LightSpheres.Length; i++)
            SpawnSphere(ArenaPhysicsProps.LightSpheres[i]);

        if (carryProp2Prefab != null)
            SpawnBox(carryProp2Prefab, ArenaPhysicsProps.Carry2);

        if (carryProp3Prefab != null)
            SpawnBox(carryProp3Prefab, ArenaPhysicsProps.Carry3);

        SpawnFurniture(furnitureChairPrefab, ArenaPhysicsProps.Chair);
        SpawnFurniture(furnitureVasePrefab, ArenaPhysicsProps.Vase);
        SpawnFurniture(furniturePaintingPrefab, ArenaPhysicsProps.Painting);
        SpawnFurniture(furnitureNightstandPrefab, ArenaPhysicsProps.Nightstand);
        SpawnFurniture(furnitureCoatRackPrefab, ArenaPhysicsProps.CoatRack);
        SpawnUmbrella();
        SpawnBat();
        SpawnFishingRod();
        SpawnChili();

        spawned = true;
    }

    void ResolvePrefabs()
    {
        ArenaPhysicsProps.PrefabSet set = ArenaPhysicsProps.ResolvePrefabs(
            physicsBoxPrefab != null ? physicsBoxPrefab.gameObject : null,
            physicsSpherePrefab != null ? physicsSpherePrefab.gameObject : null,
            carryProp2Prefab != null ? carryProp2Prefab.gameObject : null,
            carryProp3Prefab != null ? carryProp3Prefab.gameObject : null,
            furnitureChairPrefab != null ? furnitureChairPrefab.gameObject : null,
            furnitureVasePrefab != null ? furnitureVasePrefab.gameObject : null,
            furniturePaintingPrefab != null ? furniturePaintingPrefab.gameObject : null,
            furnitureNightstandPrefab != null ? furnitureNightstandPrefab.gameObject : null,
            furnitureCoatRackPrefab != null ? furnitureCoatRackPrefab.gameObject : null);

        if (physicsBoxPrefab == null && set.Box != null)
            physicsBoxPrefab = set.Box.GetComponent<NetworkObject>();
        if (physicsSpherePrefab == null && set.Sphere != null)
            physicsSpherePrefab = set.Sphere.GetComponent<NetworkObject>();
        if (carryProp2Prefab == null && set.Carry2 != null)
            carryProp2Prefab = set.Carry2.GetComponent<NetworkObject>();
        if (carryProp3Prefab == null && set.Carry3 != null)
            carryProp3Prefab = set.Carry3.GetComponent<NetworkObject>();
        if (furnitureChairPrefab == null && set.Chair != null)
            furnitureChairPrefab = set.Chair.GetComponent<NetworkObject>();
        if (furnitureVasePrefab == null && set.Vase != null)
            furnitureVasePrefab = set.Vase.GetComponent<NetworkObject>();
        if (furniturePaintingPrefab == null && set.Painting != null)
            furniturePaintingPrefab = set.Painting.GetComponent<NetworkObject>();
        if (furnitureNightstandPrefab == null && set.Nightstand != null)
            furnitureNightstandPrefab = set.Nightstand.GetComponent<NetworkObject>();
        if (furnitureCoatRackPrefab == null && set.CoatRack != null)
            furnitureCoatRackPrefab = set.CoatRack.GetComponent<NetworkObject>();
        if (umbrellaPrefab == null && set.Umbrella != null)
            umbrellaPrefab = set.Umbrella.GetComponent<NetworkObject>();
        if (batPrefab == null && set.Bat != null)
            batPrefab = set.Bat.GetComponent<NetworkObject>();
        if (fishingRodPrefab == null && set.FishingRod != null)
            fishingRodPrefab = set.FishingRod.GetComponent<NetworkObject>();
        if (chiliPrefab == null && set.Chili != null)
            chiliPrefab = set.Chili.GetComponent<NetworkObject>();
    }

    void SpawnUmbrella()
    {
        if (umbrellaPrefab == null)
            return;

        ArenaPhysicsProps.FurnitureSpec spec = ArenaPhysicsProps.Umbrella;
        NetworkManager nm = InstanceFinder.NetworkManager;
        NetworkObject nob = nm.GetPooledInstantiated(umbrellaPrefab, spec.Position, Quaternion.identity, true);
        nob.name = spec.Name;
        nob.transform.SetPositionAndRotation(spec.Position, Quaternion.identity);
        if (nob.TryGetComponent(out Rigidbody body))
            body.mass = spec.Mass;
        ArenaPhysicsProps.WriteRigidbodyPose(nob.gameObject, spec.Position, Quaternion.identity);
        Physics.SyncTransforms();
        nm.ServerManager.Spawn(nob);
        if (nob.TryGetComponent(out NetworkPhysicsProp prop))
            prop.SetColor(spec.Color);
        else
            ArenaBuilder.ApplyColor(nob.gameObject, spec.Color);
    }

    void SpawnBat()
    {
        if (batPrefab == null)
            return;

        ArenaPhysicsProps.FurnitureSpec spec = ArenaPhysicsProps.Bat;
        NetworkManager nm = InstanceFinder.NetworkManager;
        NetworkObject nob = nm.GetPooledInstantiated(batPrefab, spec.Position, Quaternion.identity, true);
        nob.name = spec.Name;
        nob.transform.SetPositionAndRotation(spec.Position, Quaternion.identity);
        if (nob.TryGetComponent(out Rigidbody body))
            body.mass = spec.Mass;
        ArenaPhysicsProps.WriteRigidbodyPose(nob.gameObject, spec.Position, Quaternion.identity);
        Physics.SyncTransforms();
        nm.ServerManager.Spawn(nob);
        if (nob.TryGetComponent(out NetworkPhysicsProp prop))
            prop.SetColor(spec.Color);
        else
            ArenaBuilder.ApplyColor(nob.gameObject, spec.Color);
    }

    void SpawnFishingRod()
    {
        if (fishingRodPrefab == null)
            return;

        ArenaPhysicsProps.FurnitureSpec spec = ArenaPhysicsProps.FishingRod;
        NetworkManager nm = InstanceFinder.NetworkManager;
        NetworkObject nob = nm.GetPooledInstantiated(fishingRodPrefab, spec.Position, Quaternion.identity, true);
        nob.name = spec.Name;
        nob.transform.SetPositionAndRotation(spec.Position, Quaternion.identity);
        if (nob.TryGetComponent(out Rigidbody body))
            body.mass = spec.Mass;
        ArenaPhysicsProps.WriteRigidbodyPose(nob.gameObject, spec.Position, Quaternion.identity);
        Physics.SyncTransforms();
        nm.ServerManager.Spawn(nob);
        if (nob.TryGetComponent(out NetworkPhysicsProp prop))
            prop.SetColor(spec.Color);
        else
            ArenaBuilder.ApplyColor(nob.gameObject, spec.Color);
    }

    void SpawnChili()
    {
        if (chiliPrefab == null)
            return;

        ArenaPhysicsProps.FurnitureSpec spec = ArenaPhysicsProps.Chili;
        NetworkManager nm = InstanceFinder.NetworkManager;
        NetworkObject nob = nm.GetPooledInstantiated(chiliPrefab, spec.Position, Quaternion.identity, true);
        nob.name = spec.Name;
        nob.transform.SetPositionAndRotation(spec.Position, Quaternion.identity);
        if (nob.TryGetComponent(out Rigidbody body))
            body.mass = spec.Mass;
        ArenaPhysicsProps.WriteRigidbodyPose(nob.gameObject, spec.Position, Quaternion.identity);
        Physics.SyncTransforms();
        nm.ServerManager.Spawn(nob);
        if (nob.TryGetComponent(out NetworkPhysicsProp prop))
            prop.SetColor(spec.Color);
        else
            ArenaBuilder.ApplyColor(nob.gameObject, spec.Color);
    }

    void SpawnBox(NetworkObject prefab, ArenaPhysicsProps.BoxSpec spec)
    {
        if (prefab == null)
            return;

        NetworkManager nm = InstanceFinder.NetworkManager;
        NetworkObject nob = nm.GetPooledInstantiated(prefab, spec.Position, Quaternion.identity, true);
        nob.name = spec.Name;
        nob.transform.localScale = spec.Scale;
        if (nob.TryGetComponent(out Rigidbody body))
            body.mass = spec.Mass;
        nm.ServerManager.Spawn(nob);
        if (nob.TryGetComponent(out NetworkPhysicsProp prop))
            prop.SetColor(spec.Color);
        else
            ArenaBuilder.ApplyColor(nob.gameObject, spec.Color);
    }

    void SpawnSphere(ArenaPhysicsProps.SphereSpec spec)
    {
        if (physicsSpherePrefab == null)
            return;

        NetworkManager nm = InstanceFinder.NetworkManager;
        NetworkObject nob = nm.GetPooledInstantiated(
            physicsSpherePrefab,
            spec.Position,
            Quaternion.identity,
            true
        );
        nob.transform.localScale = Vector3.one * (spec.Radius * 2f);
        if (nob.TryGetComponent(out Rigidbody body))
            body.mass = spec.Mass;
        nm.ServerManager.Spawn(nob);
        if (nob.TryGetComponent(out NetworkPhysicsProp prop))
            prop.SetColor(spec.Color);
        else
            ArenaBuilder.ApplyColor(nob.gameObject, spec.Color);
    }

    void SpawnFurniture(NetworkObject prefab, ArenaPhysicsProps.FurnitureSpec spec)
    {
        if (prefab == null)
            return;

        Vector3 position = spec.Position;
        position.y = FurniturePlaceholderFactory.FloorRestY(prefab.gameObject);

        NetworkManager nm = InstanceFinder.NetworkManager;
        NetworkObject nob = nm.GetPooledInstantiated(prefab, position, Quaternion.identity, true);
        nob.name = spec.Name;
        nob.transform.SetPositionAndRotation(position, Quaternion.identity);
        if (nob.TryGetComponent(out Rigidbody body))
            body.mass = spec.Mass;
        ArenaPhysicsProps.WriteRigidbodyPose(nob.gameObject, position, Quaternion.identity);
        Physics.SyncTransforms();
        nm.ServerManager.Spawn(nob);
        if (nob.TryGetComponent(out NetworkPhysicsProp prop))
            prop.SetColor(spec.Color);
        else
            ArenaBuilder.ApplyColor(nob.gameObject, spec.Color);
    }
}

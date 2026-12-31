using FishNet.Object;
using UnityEngine;

/// <summary>
/// Layout y spawn de props de arena compartido entre local (Gym/split-screen) y online.
/// Local instancia los mismos prefabs Network* y desactiva FishNet en la instancia.
/// </summary>
public static class ArenaPhysicsProps
{
    public const string BoxPrefabPath = "Assets/Prefabs/NetworkPhysicsBox.prefab";
    public const string SpherePrefabPath = "Assets/Prefabs/NetworkPhysicsSphere.prefab";
    public const string Carry2PrefabPath = "Assets/Prefabs/NetworkCarryProp2.prefab";
    public const string Carry3PrefabPath = "Assets/Prefabs/NetworkCarryProp3.prefab";
    public const string ChairPrefabPath = "Assets/Prefabs/NetworkFurnitureChair.prefab";
    public const string VasePrefabPath = "Assets/Prefabs/NetworkFurnitureVase.prefab";
    public const string PaintingPrefabPath = "Assets/Prefabs/NetworkFurniturePainting.prefab";
    public const string NightstandPrefabPath = "Assets/Prefabs/NetworkFurnitureNightstand.prefab";
    public const string CoatRackPrefabPath = "Assets/Prefabs/NetworkFurnitureCoatRack.prefab";
    public const string UmbrellaPrefabPath = "Assets/Prefabs/NetworkUmbrella.prefab";
    public const string BatPrefabPath = "Assets/Prefabs/NetworkBat.prefab";
    public const string FishingRodPrefabPath = "Assets/Prefabs/NetworkFishingRod.prefab";
    public const string ChiliPrefabPath = "Assets/Prefabs/NetworkChili.prefab";

    public readonly struct BoxSpec
    {
        public readonly Vector3 Position;
        public readonly Vector3 Scale;
        public readonly float Mass;
        public readonly Color Color;
        public readonly string Name;

        public BoxSpec(Vector3 position, Vector3 scale, float mass, Color color, string name = "PhysicsBox")
        {
            Position = position;
            Scale = scale;
            Mass = mass;
            Color = color;
            Name = name;
        }
    }

    public readonly struct SphereSpec
    {
        public readonly Vector3 Position;
        public readonly float Radius;
        public readonly float Mass;
        public readonly Color Color;

        public SphereSpec(Vector3 position, float radius, float mass, Color color)
        {
            Position = position;
            Radius = radius;
            Mass = mass;
            Color = color;
        }
    }

    public readonly struct FurnitureSpec
    {
        public readonly Vector3 Position;
        public readonly float Mass;
        public readonly Color Color;
        public readonly string Name;

        public FurnitureSpec(Vector3 position, float mass, Color color, string name)
        {
            Position = position;
            Mass = mass;
            Color = color;
            Name = name;
        }
    }

    public static readonly BoxSpec[] LightBoxes =
    {
        new(new Vector3(-2f, 0.6f, 0f), Vector3.one, 2.5f, new Color(0.85f, 0.45f, 0.15f)),
        new(new Vector3(0f, 0.6f, -1.5f), new Vector3(1.2f, 1.2f, 1.2f), 4f, new Color(0.2f, 0.6f, 0.8f)),
        new(new Vector3(2.2f, 0.4f, 0.4f), new Vector3(0.8f, 0.8f, 0.8f), 1.5f, new Color(0.75f, 0.2f, 0.45f)),
        new(new Vector3(-1.2f, 1.7f, 0f), new Vector3(0.7f, 0.7f, 0.7f), 1.2f, new Color(0.9f, 0.85f, 0.2f)),
        new(new Vector3(4f, 0.5f, -3f), Vector3.one, 3f, new Color(0.4f, 0.8f, 0.35f)),
    };

    public static readonly SphereSpec[] LightSpheres =
    {
        new(new Vector3(1.4f, 0.5f, 2f), 0.45f, 1.4f, new Color(0.95f, 0.55f, 0.2f)),
        new(new Vector3(-4f, 0.5f, -2f), 0.6f, 2.2f, new Color(0.55f, 0.3f, 0.8f)),
    };

    public static readonly BoxSpec Carry2 = new(
        new Vector3(0f, 0.75f, 4f),
        new Vector3(2.2f, 1.2f, 1.1f),
        45f,
        new Color(0.45f, 0.28f, 0.18f),
        "CarryProp_2Players");

    public static readonly BoxSpec Carry3 = new(
        new Vector3(-5f, 0.85f, 3f),
        new Vector3(2.6f, 1.4f, 1.3f),
        70f,
        new Color(0.25f, 0.25f, 0.3f),
        "CarryProp_3Players");

    // Fila a la derecha, lejos de cajas/carry. Y se recalcula al spawn (apoyo en suelo).
    public static readonly FurnitureSpec Chair = new(
        new Vector3(7f, 0f, -2.2f), 6f, new Color(0.55f, 0.32f, 0.18f), "FurnitureChair");
    public static readonly FurnitureSpec Vase = new(
        new Vector3(7f, 0f, -0.6f), 3f, new Color(0.35f, 0.55f, 0.72f), "FurnitureVase");
    public static readonly FurnitureSpec Painting = new(
        new Vector3(7f, 0f, 1.1f), 2.5f, new Color(0.72f, 0.58f, 0.28f), "FurniturePainting");
    public static readonly FurnitureSpec Nightstand = new(
        new Vector3(7f, 0f, 2.8f), 8f, new Color(0.42f, 0.28f, 0.2f), "FurnitureNightstand");
    public static readonly FurnitureSpec CoatRack = new(
        new Vector3(7f, 0f, 4.6f), 5f, new Color(0.28f, 0.28f, 0.3f), "FurnitureCoatRack");

    public static readonly FurnitureSpec Umbrella = new(
        new Vector3(5.2f, 0.4f, -3.6f), 1f, new Color(0.15f, 0.15f, 0.18f), "Umbrella");
    public static readonly FurnitureSpec Bat = new(
        new Vector3(5.2f, 0.5f, -4.5f), 1.4f, new Color(0.55f, 0.35f, 0.18f), "Bat");
    public static readonly FurnitureSpec FishingRod = new(
        new Vector3(5.2f, 0.7f, -5.5f), 1.2f, new Color(0.2f, 0.45f, 0.55f), "FishingRod");
    public static readonly FurnitureSpec Chili = new(
        new Vector3(5.2f, 0.15f, -6.4f), 0.4f, new Color(0.85f, 0.12f, 0.1f), "Chili");

    public struct PrefabSet
    {
        public GameObject Box;
        public GameObject Sphere;
        public GameObject Carry2;
        public GameObject Carry3;
        public GameObject Chair;
        public GameObject Vase;
        public GameObject Painting;
        public GameObject Nightstand;
        public GameObject CoatRack;
        public GameObject Umbrella;
        public GameObject Bat;
        public GameObject FishingRod;
        public GameObject Chili;
    }

    public static PrefabSet ResolvePrefabs(
        GameObject box,
        GameObject sphere,
        GameObject carry2,
        GameObject carry3)
    {
        return ResolvePrefabs(box, sphere, carry2, carry3, null, null, null, null, null);
    }

    public static PrefabSet ResolvePrefabs(
        GameObject box,
        GameObject sphere,
        GameObject carry2,
        GameObject carry3,
        GameObject chair,
        GameObject vase,
        GameObject painting,
        GameObject nightstand,
        GameObject coatRack)
    {
#if UNITY_EDITOR
        if (box == null)
            box = LoadGo(BoxPrefabPath);
        if (sphere == null)
            sphere = LoadGo(SpherePrefabPath);
        if (carry2 == null)
            carry2 = LoadGo(Carry2PrefabPath);
        if (carry3 == null)
            carry3 = LoadGo(Carry3PrefabPath);
        if (chair == null)
            chair = LoadGo(ChairPrefabPath);
        if (vase == null)
            vase = LoadGo(VasePrefabPath);
        if (painting == null)
            painting = LoadGo(PaintingPrefabPath);
        if (nightstand == null)
            nightstand = LoadGo(NightstandPrefabPath);
        if (coatRack == null)
            coatRack = LoadGo(CoatRackPrefabPath);
#endif
        GameObject umbrella = null;
        GameObject bat = null;
        GameObject fishingRod = null;
        GameObject chili = null;
#if UNITY_EDITOR
        umbrella = LoadGo(UmbrellaPrefabPath);
        bat = LoadGo(BatPrefabPath);
        fishingRod = LoadGo(FishingRodPrefabPath);
        chili = LoadGo(ChiliPrefabPath);
#endif
        return new PrefabSet
        {
            Box = box,
            Sphere = sphere,
            Carry2 = carry2,
            Carry3 = carry3,
            Chair = chair,
            Vase = vase,
            Painting = painting,
            Nightstand = nightstand,
            CoatRack = coatRack,
            Umbrella = umbrella,
            Bat = bat,
            FishingRod = fishingRod,
            Chili = chili
        };
    }

#if UNITY_EDITOR
    static GameObject LoadGo(string path) =>
        UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
#endif

    /// <summary>
    /// Gym / split-screen: mismos prefabs que online, sin spawn FishNet.
    /// </summary>
    public static void BuildLocal(Transform parent, PrefabSet prefabs)
    {
        if (parent == null)
            return;

        if (prefabs.Box != null)
        {
            for (int i = 0; i < LightBoxes.Length; i++)
                SpawnLocalBox(parent, prefabs.Box, LightBoxes[i]);
        }
        else
        {
            Debug.LogWarning(
                "[ArenaPhysicsProps] Falta NetworkPhysicsBox.prefab; se omiten cajas ligeras.");
        }

        if (prefabs.Sphere != null)
        {
            for (int i = 0; i < LightSpheres.Length; i++)
                SpawnLocalSphere(parent, prefabs.Sphere, LightSpheres[i]);
        }
        else
        {
            Debug.LogWarning(
                "[ArenaPhysicsProps] Falta NetworkPhysicsSphere.prefab; se omiten esferas.");
        }

        if (prefabs.Carry2 != null)
            SpawnLocalBox(parent, prefabs.Carry2, Carry2);
        else
            Debug.LogWarning("[ArenaPhysicsProps] Falta NetworkCarryProp2.prefab.");

        if (prefabs.Carry3 != null)
            SpawnLocalBox(parent, prefabs.Carry3, Carry3);
        else
            Debug.LogWarning("[ArenaPhysicsProps] Falta NetworkCarryProp3.prefab.");

        SpawnLocalFurniture(parent, prefabs.Chair, Chair);
        SpawnLocalFurniture(parent, prefabs.Vase, Vase);
        SpawnLocalFurniture(parent, prefabs.Painting, Painting);
        SpawnLocalFurniture(parent, prefabs.Nightstand, Nightstand);
        SpawnLocalFurniture(parent, prefabs.CoatRack, CoatRack);
        SpawnLocalUmbrella(parent, prefabs.Umbrella);
        SpawnLocalBat(parent, prefabs.Bat);
        SpawnLocalFishingRod(parent, prefabs.FishingRod);
        SpawnLocalChili(parent, prefabs.Chili);
    }

    static void SpawnLocalChili(Transform parent, GameObject prefab)
    {
        if (prefab == null)
        {
            Debug.LogWarning("[ArenaPhysicsProps] Falta prefab de Chili.");
            return;
        }

        Vector3 position = Chili.Position;
        GameObject go = InstantiateOffline(prefab, parent, position, Quaternion.identity);
        if (go == null)
            return;

        FinalizeLocalProp(
            go,
            Chili.Name,
            position,
            Quaternion.identity,
            prefab.transform.localScale,
            Chili.Mass,
            Chili.Color);
    }

    static void SpawnLocalFishingRod(Transform parent, GameObject prefab)
    {
        if (prefab == null)
        {
            Debug.LogWarning("[ArenaPhysicsProps] Falta prefab de FishingRod.");
            return;
        }

        Vector3 position = FishingRod.Position;
        GameObject go = InstantiateOffline(prefab, parent, position, Quaternion.identity);
        if (go == null)
            return;

        FinalizeLocalProp(
            go,
            FishingRod.Name,
            position,
            Quaternion.identity,
            prefab.transform.localScale,
            FishingRod.Mass,
            FishingRod.Color);
    }

    static void SpawnLocalBat(Transform parent, GameObject prefab)
    {
        if (prefab == null)
        {
            Debug.LogWarning("[ArenaPhysicsProps] Falta prefab de Bat.");
            return;
        }

        Vector3 position = Bat.Position;
        GameObject go = InstantiateOffline(prefab, parent, position, Quaternion.identity);
        if (go == null)
            return;

        FinalizeLocalProp(
            go,
            Bat.Name,
            position,
            Quaternion.identity,
            prefab.transform.localScale,
            Bat.Mass,
            Bat.Color);
    }

    static void SpawnLocalUmbrella(Transform parent, GameObject prefab)
    {
        if (prefab == null)
        {
            Debug.LogWarning("[ArenaPhysicsProps] Falta prefab de Umbrella.");
            return;
        }

        Vector3 position = Umbrella.Position;
        GameObject go = InstantiateOffline(prefab, parent, position, Quaternion.identity);
        if (go == null)
            return;

        FinalizeLocalProp(
            go,
            Umbrella.Name,
            position,
            Quaternion.identity,
            prefab.transform.localScale,
            Umbrella.Mass,
            Umbrella.Color);
    }

    static void SpawnLocalFurniture(Transform parent, GameObject prefab, FurnitureSpec spec)
    {
        if (prefab == null)
        {
            Debug.LogWarning($"[ArenaPhysicsProps] Falta prefab de {spec.Name}.");
            return;
        }

        Vector3 position = spec.Position;
        position.y = FurniturePlaceholderFactory.FloorRestY(prefab);
        GameObject go = InstantiateOffline(prefab, parent, position, Quaternion.identity);
        if (go == null)
            return;

        FinalizeLocalProp(
            go,
            spec.Name,
            position,
            Quaternion.identity,
            prefab.transform.localScale,
            spec.Mass,
            spec.Color);
    }

    static void SpawnLocalBox(Transform parent, GameObject prefab, BoxSpec spec)
    {
        GameObject go = InstantiateOffline(prefab, parent, spec.Position, Quaternion.identity);
        if (go == null)
            return;

        FinalizeLocalProp(go, spec.Name, spec.Position, Quaternion.identity, spec.Scale, spec.Mass, spec.Color);
    }

    static void SpawnLocalSphere(Transform parent, GameObject prefab, SphereSpec spec)
    {
        GameObject go = InstantiateOffline(prefab, parent, spec.Position, Quaternion.identity);
        if (go == null)
            return;

        FinalizeLocalProp(
            go,
            "PhysicsSphere",
            spec.Position,
            Quaternion.identity,
            Vector3.one * (spec.Radius * 2f),
            spec.Mass,
            spec.Color);
    }

    static GameObject InstantiateOffline(
        GameObject prefab,
        Transform parent,
        Vector3 position,
        Quaternion rotation)
    {
        if (prefab == null)
            return null;

        // Evita Awake de FishNet: instancia bajo padre inactivo, strip, luego reparent.
        var hide = new GameObject("OfflinePropHide");
        hide.SetActive(false);
        GameObject go = Object.Instantiate(prefab, hide.transform, false);
        SyncCarryTuningBeforeStrip(go);
        StripFishNetComponents(go);

        // Mantener inactivo: el RB del prefab nació en (0,0,0); no activar hasta sincronizar pose.
        go.SetActive(false);
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(position, rotation);
        WriteRigidbodyPose(go, position, rotation);
        Object.Destroy(hide);
        return go;
    }

    static void FinalizeLocalProp(
        GameObject go,
        string name,
        Vector3 position,
        Quaternion rotation,
        Vector3 scale,
        float mass,
        Color color)
    {
        go.name = name;
        go.transform.localScale = scale;
        go.transform.SetPositionAndRotation(position, rotation);

        if (go.TryGetComponent(out Rigidbody body))
        {
            bool wasKinematic = body.isKinematic;
            body.isKinematic = true;
            body.mass = mass;
            body.position = position;
            body.rotation = rotation;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.isKinematic = wasKinematic;
            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
        }

        ArenaBuilder.ApplyColor(go, color);
        Physics.SyncTransforms();
        go.SetActive(true);
        WriteRigidbodyPose(go, position, rotation);
        Physics.SyncTransforms();
    }

    public static void WriteRigidbodyPose(GameObject go, Vector3 position, Quaternion rotation)
    {
        if (go == null || !go.TryGetComponent(out Rigidbody body))
            return;

        body.position = position;
        body.rotation = rotation;
        if (!body.isKinematic)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }
    }

    static void StripFishNetComponents(GameObject go)
    {
        if (go == null)
            return;

        // Mismo orden que LobbyPlayerTransfer.StripFishNetFromClone.
        FishNet.Observing.NetworkObserver[] observers =
            go.GetComponentsInChildren<FishNet.Observing.NetworkObserver>(true);
        for (int i = 0; i < observers.Length; i++)
        {
            if (observers[i] != null)
                Object.DestroyImmediate(observers[i]);
        }

        NetworkBehaviour[] behaviours = go.GetComponentsInChildren<NetworkBehaviour>(true);
        for (int i = 0; i < behaviours.Length; i++)
        {
            if (behaviours[i] != null)
                Object.DestroyImmediate(behaviours[i]);
        }

        NetworkObject[] nobs = go.GetComponentsInChildren<NetworkObject>(true);
        for (int i = 0; i < nobs.Length; i++)
        {
            if (nobs[i] != null)
                Object.DestroyImmediate(nobs[i]);
        }
    }

    /// <summary>
    /// Antes de destruir NetworkCarryableProp, copia tuning al CarryableProp local
    /// (así el Inspector del prefab de red manda también en Gym/local).
    /// </summary>
    public static void SyncCarryTuningBeforeStrip(GameObject go)
    {
        if (go == null)
            return;
        if (!go.TryGetComponent(out NetworkCarryableProp net))
            return;
        if (!go.TryGetComponent(out CarryableProp local))
            return;

        net.CopyTuningTo(local);
    }
}

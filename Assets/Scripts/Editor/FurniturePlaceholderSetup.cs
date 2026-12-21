#if UNITY_EDITOR
using FishNet.Component.Transforming;
using FishNet.Object;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Crea prefabs placeholder de muebles (local + online) y los cablea al spawner.
/// </summary>
[InitializeOnLoad]
public static class FurniturePlaceholderSetup
{
    const string PrefabFolder = "Assets/Prefabs";
    const string GameplayPath = "Assets/Scenes/Gameplay.unity";

    static FurniturePlaceholderSetup()
    {
        EditorApplication.delayCall += TryAutoSetup;
    }

    static void TryAutoSetup()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            return;
        if (!PrefabsMissing() && PrefabsCentered())
            return;

        SetupQuiet();
    }

    static bool PrefabsMissing()
    {
        return AssetDatabase.LoadAssetAtPath<GameObject>(ArenaPhysicsProps.ChairPrefabPath) == null
               || AssetDatabase.LoadAssetAtPath<GameObject>(ArenaPhysicsProps.VasePrefabPath) == null
               || AssetDatabase.LoadAssetAtPath<GameObject>(ArenaPhysicsProps.PaintingPrefabPath) == null
               || AssetDatabase.LoadAssetAtPath<GameObject>(ArenaPhysicsProps.NightstandPrefabPath) == null
               || AssetDatabase.LoadAssetAtPath<GameObject>(ArenaPhysicsProps.CoatRackPrefabPath) == null;
    }

    static bool PrefabsCentered()
    {
        GameObject chair = AssetDatabase.LoadAssetAtPath<GameObject>(ArenaPhysicsProps.ChairPrefabPath);
        if (chair == null || chair.transform.childCount == 0)
            return false;

        // El primer setup dejó el pivot en los pies; el hold usa el origen del Rigidbody.
        Transform seat = chair.transform.Find("Seat");
        return seat != null && seat.localPosition.y < 0.2f;
    }

    [MenuItem("Tools/Paparazzi/Setup Furniture Placeholders")]
    public static void Setup()
    {
        SetupInternal(showDialog: true);
    }

    public static void SetupQuiet()
    {
        SetupInternal(showDialog: false);
    }

    static void SetupInternal(bool showDialog)
    {
        if (!AssetDatabase.IsValidFolder(PrefabFolder))
            AssetDatabase.CreateFolder("Assets", "Prefabs");

        NetworkObject chair = SavePrefab(
            FurniturePlaceholderFactory.BuildChair(),
            ArenaPhysicsProps.ChairPrefabPath,
            ArenaPhysicsProps.Chair.Mass,
            ArenaPhysicsProps.Chair.Color);
        NetworkObject vase = SavePrefab(
            FurniturePlaceholderFactory.BuildVase(),
            ArenaPhysicsProps.VasePrefabPath,
            ArenaPhysicsProps.Vase.Mass,
            ArenaPhysicsProps.Vase.Color);
        NetworkObject painting = SavePrefab(
            FurniturePlaceholderFactory.BuildPainting(),
            ArenaPhysicsProps.PaintingPrefabPath,
            ArenaPhysicsProps.Painting.Mass,
            ArenaPhysicsProps.Painting.Color);
        NetworkObject nightstand = SavePrefab(
            FurniturePlaceholderFactory.BuildNightstand(),
            ArenaPhysicsProps.NightstandPrefabPath,
            ArenaPhysicsProps.Nightstand.Mass,
            ArenaPhysicsProps.Nightstand.Color);
        NetworkObject coatRack = SavePrefab(
            FurniturePlaceholderFactory.BuildCoatRack(),
            ArenaPhysicsProps.CoatRackPrefabPath,
            ArenaPhysicsProps.CoatRack.Mass,
            ArenaPhysicsProps.CoatRack.Color);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorApplication.ExecuteMenuItem("Tools/Fish-Networking/Utility/Refresh Default Prefabs");
        FurnitureNetworkPrefabInit.InitAll(log: false);

        WireGameplaySpawner(chair, vase, painting, nightstand, coatRack);

        Debug.Log(
            "[FurniturePlaceholderSetup] Silla, jarrón, cuadro, mesilla y perchero listos. " +
            "Spawn en Gym/local/online vía ArenaPhysicsProps.");

        if (showDialog)
        {
            EditorUtility.DisplayDialog(
                "Furniture Placeholders",
                "Prefabs de muebles listos (escala celebrity).\n" +
                "Se spawnean en Gym y Gameplay junto a cubos y esferas.",
                "OK");
        }
    }

    static NetworkObject SavePrefab(GameObject go, string path, float mass, Color color)
    {
        go.name = System.IO.Path.GetFileNameWithoutExtension(path);

        Rigidbody body = go.AddComponent<Rigidbody>();
        body.mass = mass;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.Continuous;

        go.AddComponent<PropNavMeshObstacle>();
        go.AddComponent<ImpactNoiseEmitter>();
        go.AddComponent<HoldItemInfo>();
        if (!go.TryGetComponent(out NetworkObject _))
            go.AddComponent<NetworkObject>();
        go.AddComponent<NetworkPhysicsProp>();

        NetworkTransform nt = go.AddComponent<NetworkTransform>();
        var ntSo = new SerializedObject(nt);
        ntSo.FindProperty("_clientAuthoritative").boolValue = false;
        ntSo.FindProperty("_sendToOwner").boolValue = true;
        ntSo.FindProperty("_componentConfiguration").enumValueIndex =
            (int)NetworkTransform.ComponentConfigurationType.Rigidbody;
        ntSo.ApplyModifiedPropertiesWithoutUndo();

        ArenaBuilder.ApplyColor(go, color);

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
        Object.DestroyImmediate(go);
        return prefab != null ? prefab.GetComponent<NetworkObject>() : null;
    }

    static void WireGameplaySpawner(
        NetworkObject chair,
        NetworkObject vase,
        NetworkObject painting,
        NetworkObject nightstand,
        NetworkObject coatRack)
    {
        if (!System.IO.File.Exists(Application.dataPath + "/Scenes/Gameplay.unity"))
            return;

        Scene existing = SceneManager.GetSceneByPath(GameplayPath);
        bool alreadyOpen = existing.IsValid() && existing.isLoaded;
        Scene scene = alreadyOpen
            ? existing
            : EditorSceneManager.OpenScene(GameplayPath, OpenSceneMode.Additive);
        try
        {
            OnlineArenaSpawner spawner = Object.FindAnyObjectByType<OnlineArenaSpawner>();
            if (spawner == null)
                return;

            var so = new SerializedObject(spawner);
            Assign(so, "furnitureChairPrefab", chair);
            Assign(so, "furnitureVasePrefab", vase);
            Assign(so, "furniturePaintingPrefab", painting);
            Assign(so, "furnitureNightstandPrefab", nightstand);
            Assign(so, "furnitureCoatRackPrefab", coatRack);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
        finally
        {
            if (!alreadyOpen && scene.IsValid() && scene.isLoaded && SceneManager.sceneCount > 1)
                EditorSceneManager.CloseScene(scene, true);
        }
    }

    static void Assign(SerializedObject so, string property, NetworkObject value)
    {
        if (value == null)
            return;
        SerializedProperty prop = so.FindProperty(property);
        if (prop != null)
            prop.objectReferenceValue = value;
    }
}
#endif

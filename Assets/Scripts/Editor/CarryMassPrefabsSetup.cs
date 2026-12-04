#if UNITY_EDITOR
using FishNet.Component.Transforming;
using FishNet.Object;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Crea NetworkCarryProp2 (mass 45, 2 players) y NetworkCarryProp3 (mass 70, 3 players),
/// los registra en Default Prefabs y cablea OnlineArenaSpawner.
/// </summary>
public static class CarryMassPrefabsSetup
{
    const string PrefabFolder = "Assets/Prefabs";
    const string Carry2Path = PrefabFolder + "/NetworkCarryProp2.prefab";
    const string Carry3Path = PrefabFolder + "/NetworkCarryProp3.prefab";
    const string GameplayPath = "Assets/Scenes/Gameplay.unity";

    [MenuItem("Tools/Paparazzi/Setup Carry Mass Prefabs")]
    public static void Setup()
    {
        if (!AssetDatabase.IsValidFolder(PrefabFolder))
            AssetDatabase.CreateFolder("Assets", "Prefabs");

        NetworkObject carry2 = CreateCarryPrefab(
            "NetworkCarryProp2",
            Carry2Path,
            45f,
            new Vector3(2.2f, 1.2f, 1.1f),
            new Color(0.45f, 0.28f, 0.18f));

        NetworkObject carry3 = CreateCarryPrefab(
            "NetworkCarryProp3",
            Carry3Path,
            70f,
            new Vector3(2.6f, 1.4f, 1.3f),
            new Color(0.25f, 0.25f, 0.3f));

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorApplication.ExecuteMenuItem("Tools/Fish-Networking/Utility/Refresh Default Prefabs");

        WireGameplaySpawner(carry2, carry3);

        EditorUtility.DisplayDialog(
            "Carry Mass Prefabs",
            "NetworkCarryProp2 (mass 45, 2 players) y NetworkCarryProp3 (mass 70, 3 players) listos.\n" +
            "OnlineArenaSpawner cableado si hay escena Gameplay.\n" +
            "Gym/local instancian los mismos prefabs vía ArenaPhysicsProps.",
            "OK");
    }

    static NetworkObject CreateCarryPrefab(
        string name,
        string path,
        float mass,
        Vector3 scale,
        Color color)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.localScale = scale;

        Rigidbody body = go.AddComponent<Rigidbody>();
        body.mass = mass;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.Continuous;

        go.AddComponent<PropNavMeshObstacle>();
        go.AddComponent<ImpactNoiseEmitter>();
        go.AddComponent<HoldItemInfo>();
        go.AddComponent<CarryableProp>();
        go.AddComponent<NetworkPhysicsProp>();
        go.AddComponent<NetworkCarryableProp>();
        go.AddComponent<NetworkObject>();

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
        return prefab.GetComponent<NetworkObject>();
    }

    static void WireGameplaySpawner(NetworkObject carry2, NetworkObject carry3)
    {
        if (!System.IO.File.Exists(Application.dataPath + "/Scenes/Gameplay.unity"))
            return;

        Scene scene = EditorSceneManager.OpenScene(GameplayPath, OpenSceneMode.Additive);
        try
        {
            OnlineArenaSpawner spawner = Object.FindAnyObjectByType<OnlineArenaSpawner>();
            if (spawner == null)
                return;

            var so = new SerializedObject(spawner);
            if (carry2 != null)
                so.FindProperty("carryProp2Prefab").objectReferenceValue = carry2;
            if (carry3 != null)
                so.FindProperty("carryProp3Prefab").objectReferenceValue = carry3;

            NetworkObject box = AssetDatabase.LoadAssetAtPath<GameObject>(
                PrefabFolder + "/NetworkPhysicsBox.prefab")?.GetComponent<NetworkObject>();
            NetworkObject sphere = AssetDatabase.LoadAssetAtPath<GameObject>(
                PrefabFolder + "/NetworkPhysicsSphere.prefab")?.GetComponent<NetworkObject>();
            if (box != null && so.FindProperty("physicsBoxPrefab").objectReferenceValue == null)
                so.FindProperty("physicsBoxPrefab").objectReferenceValue = box;
            if (sphere != null && so.FindProperty("physicsSpherePrefab").objectReferenceValue == null)
                so.FindProperty("physicsSpherePrefab").objectReferenceValue = sphere;

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
        finally
        {
            if (scene.IsValid() && scene.isLoaded && SceneManager.sceneCount > 1)
                EditorSceneManager.CloseScene(scene, true);
        }
    }
}
#endif

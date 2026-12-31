#if UNITY_EDITOR
using FishNet.Component.Transforming;
using FishNet.Managing.Object;
using FishNet.Object;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Crea el prefab placeholder del chili y lo registra para spawn local/online.
/// </summary>
[InitializeOnLoad]
public static class ChiliPrefabSetup
{
    const string PrefabFolder = "Assets/Prefabs";
    const string GameplayPath = "Assets/Scenes/Gameplay.unity";

    static ChiliPrefabSetup()
    {
        EditorApplication.delayCall += TryAutoSetup;
    }

    static void TryAutoSetup()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            return;

        if (AssetDatabase.LoadAssetAtPath<GameObject>(ArenaPhysicsProps.ChiliPrefabPath) == null)
            SetupQuiet();
        else if (NeedsNetworkInit())
        {
            InitNetworkPrefab(log: false);
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ArenaPhysicsProps.ChiliPrefabPath);
            if (prefab != null)
                WireGameplaySpawner(prefab.GetComponent<NetworkObject>());
        }
    }

    static bool NeedsNetworkInit()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ArenaPhysicsProps.ChiliPrefabPath);
        if (prefab == null || !prefab.TryGetComponent(out NetworkObject nob))
            return true;
        if (nob.PrefabId == NetworkObject.UNSET_PREFABID_VALUE)
            return true;
        if (nob.NetworkBehaviours == null || nob.NetworkBehaviours.Count == 0)
            return true;
        return nob.NetworkBehaviours.Count != prefab.GetComponents<NetworkBehaviour>().Length;
    }

    [MenuItem("Tools/Paparazzi/Setup Chili Prefab")]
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

        NetworkObject chili = SavePrefab();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorApplication.ExecuteMenuItem("Tools/Fish-Networking/Utility/Refresh Default Prefabs");
        InitNetworkPrefab(log: false);
        WireGameplaySpawner(chili);

        Debug.Log("[ChiliPrefabSetup] Prefab NetworkChili listo.");
        if (showDialog)
        {
            EditorUtility.DisplayDialog(
                "Chili Prefab",
                "Chili placeholder listo.\nSe spawnea en Gym y Gameplay.",
                "OK");
        }
    }

    static NetworkObject SavePrefab()
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = "NetworkChili";
        go.transform.localScale = new Vector3(0.08f, 0.1f, 0.08f);

        Rigidbody body = go.AddComponent<Rigidbody>();
        body.mass = ArenaPhysicsProps.Chili.Mass;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.Continuous;

        HoldItemInfo info = go.AddComponent<HoldItemInfo>();
        var infoSo = new SerializedObject(info);
        infoSo.FindProperty("category").enumValueIndex = (int)HoldItemCategory.InventoryTool;
        infoSo.ApplyModifiedPropertiesWithoutUndo();

        go.AddComponent<ChiliItem>();
        go.AddComponent<NetworkObject>();
        go.AddComponent<NetworkPhysicsProp>();
        go.AddComponent<NetworkChiliItem>();

        NetworkTransform nt = go.AddComponent<NetworkTransform>();
        var ntSo = new SerializedObject(nt);
        ntSo.FindProperty("_clientAuthoritative").boolValue = false;
        ntSo.FindProperty("_sendToOwner").boolValue = true;
        ntSo.FindProperty("_componentConfiguration").enumValueIndex =
            (int)NetworkTransform.ComponentConfigurationType.Rigidbody;
        ntSo.ApplyModifiedPropertiesWithoutUndo();

        ArenaBuilder.ApplyColor(go, ArenaPhysicsProps.Chili.Color);

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(go, ArenaPhysicsProps.ChiliPrefabPath);
        Object.DestroyImmediate(go);
        return prefab != null ? prefab.GetComponent<NetworkObject>() : null;
    }

    static void InitNetworkPrefab(bool log)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ArenaPhysicsProps.ChiliPrefabPath);
        if (prefab == null || !prefab.TryGetComponent(out NetworkObject nob))
            return;

        DefaultPrefabObjects collection =
            AssetDatabase.LoadAssetAtPath<DefaultPrefabObjects>("Assets/DefaultPrefabObjects.asset");
        NetworkBehaviour[] behaviours = prefab.GetComponents<NetworkBehaviour>();
        var nobSo = new SerializedObject(nob);
        SerializedProperty behavioursProp = nobSo.FindProperty("NetworkBehaviours");
        SerializedProperty prefabIdProp = nobSo.FindProperty("<PrefabId>k__BackingField");
        SerializedProperty timestampProp = nobSo.FindProperty("_initializedTimestamp");
        SerializedProperty transformProp = nobSo.FindProperty("SerializedTransformProperties");

        if (behavioursProp != null)
        {
            behavioursProp.arraySize = behaviours.Length;
            for (int i = 0; i < behaviours.Length; i++)
                behavioursProp.GetArrayElementAtIndex(i).objectReferenceValue = behaviours[i];
        }

        ushort prefabId = ResolvePrefabId(nob, collection);
        if (prefabIdProp != null && prefabId != NetworkObject.UNSET_PREFABID_VALUE)
            prefabIdProp.intValue = prefabId;

        if (timestampProp != null && timestampProp.longValue == 0)
            timestampProp.longValue = System.DateTime.UtcNow.Ticks;

        if (transformProp != null)
        {
            transformProp.FindPropertyRelative("Position").vector3Value = prefab.transform.localPosition;
            transformProp.FindPropertyRelative("Rotation").quaternionValue = prefab.transform.localRotation;
            transformProp.FindPropertyRelative("Scale").vector3Value = prefab.transform.localScale;
            transformProp.FindPropertyRelative("IsValid").boolValue = true;
        }

        nobSo.ApplyModifiedPropertiesWithoutUndo();

        for (int i = 0; i < behaviours.Length; i++)
        {
            NetworkBehaviour nb = behaviours[i];
            if (nb == null)
                continue;

            var nbSo = new SerializedObject(nb);
            SerializedProperty indexProp = nbSo.FindProperty("_componentIndexCache");
            SerializedProperty addedProp = nbSo.FindProperty("_addedNetworkObject");
            SerializedProperty cacheProp = nbSo.FindProperty("_networkObjectCache");
            if (indexProp != null)
                indexProp.intValue = i;
            if (addedProp != null)
                addedProp.objectReferenceValue = nob;
            if (cacheProp != null)
                cacheProp.objectReferenceValue = nob;
            nbSo.ApplyModifiedPropertiesWithoutUndo();
        }

        EditorUtility.SetDirty(prefab);
        AssetDatabase.SaveAssets();
        if (log)
            Debug.Log("[ChiliPrefabSetup] NetworkObject del chili serializado.");
    }

    static ushort ResolvePrefabId(NetworkObject nob, DefaultPrefabObjects collection)
    {
        if (collection == null)
            return NetworkObject.UNSET_PREFABID_VALUE;

        for (int i = 0; i < collection.Prefabs.Count; i++)
        {
            if (collection.Prefabs[i] == nob)
                return (ushort)i;
        }

        return NetworkObject.UNSET_PREFABID_VALUE;
    }

    static void WireGameplaySpawner(NetworkObject chili)
    {
        if (chili == null || !System.IO.File.Exists(Application.dataPath + "/Scenes/Gameplay.unity"))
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
            SerializedProperty prop = so.FindProperty("chiliPrefab");
            if (prop != null)
                prop.objectReferenceValue = chili;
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
}
#endif

#if UNITY_EDITOR
using FishNet.Managing.Object;
using FishNet.Object;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Serializa NetworkObject de los prefabs de mueble como cubos/esferas (agarre exclusivo).
/// </summary>
[InitializeOnLoad]
public static class FurnitureNetworkPrefabInit
{
    static readonly string[] PrefabPaths =
    {
        ArenaPhysicsProps.ChairPrefabPath,
        ArenaPhysicsProps.VasePrefabPath,
        ArenaPhysicsProps.PaintingPrefabPath,
        ArenaPhysicsProps.NightstandPrefabPath,
        ArenaPhysicsProps.CoatRackPrefabPath
    };

    static FurnitureNetworkPrefabInit()
    {
        EditorApplication.delayCall += TryInit;
    }

    static void TryInit()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            return;
        if (!NeedsInit())
            return;

        InitAll(log: true);
    }

    [MenuItem("Tools/Paparazzi/Init Furniture Network Prefabs")]
    public static void InitMenu()
    {
        InitAll(log: true);
    }

    public static void InitAll(bool log)
    {
        DefaultPrefabObjects collection =
            AssetDatabase.LoadAssetAtPath<DefaultPrefabObjects>("Assets/DefaultPrefabObjects.asset");

        int initialized = 0;
        for (int i = 0; i < PrefabPaths.Length; i++)
        {
            if (InitPrefab(PrefabPaths[i], collection))
                initialized++;
        }

        if (initialized > 0)
        {
            AssetDatabase.SaveAssets();
            EditorApplication.ExecuteMenuItem("Tools/Fish-Networking/Utility/Refresh Default Prefabs");
        }

        if (log)
        {
            Debug.Log(
                $"[FurnitureNetworkPrefabInit] Prefabs de mueble serializados: {initialized}/{PrefabPaths.Length}.");
        }
    }

    static bool NeedsInit()
    {
        for (int i = 0; i < PrefabPaths.Length; i++)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPaths[i]);
            if (prefab == null)
                continue;
            if (!prefab.TryGetComponent(out NetworkObject nob))
                return true;
            if (nob.PrefabId == NetworkObject.UNSET_PREFABID_VALUE)
                return true;
            if (nob.NetworkBehaviours == null || nob.NetworkBehaviours.Count == 0)
                return true;
            if (prefab.GetComponent<CarryableProp>() != null
                || prefab.GetComponent<NetworkCarryableProp>() != null)
                return true;
            if (nob.NetworkBehaviours.Count != prefab.GetComponents<NetworkBehaviour>().Length)
                return true;
        }

        return false;
    }

    static bool StripSharedCarry(string path)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            bool changed = false;
            CarryableProp carry = root.GetComponent<CarryableProp>();
            if (carry != null)
            {
                Object.DestroyImmediate(carry);
                changed = true;
            }

            NetworkCarryableProp netCarry = root.GetComponent<NetworkCarryableProp>();
            if (netCarry != null)
            {
                Object.DestroyImmediate(netCarry);
                changed = true;
            }

            if (changed)
                PrefabUtility.SaveAsPrefabAsset(root, path);

            return changed;
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    static bool InitPrefab(string path, DefaultPrefabObjects collection)
    {
        bool stripped = StripSharedCarry(path);
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null || !prefab.TryGetComponent(out NetworkObject nob))
            return stripped;

        NetworkBehaviour[] behaviours = prefab.GetComponents<NetworkBehaviour>();
        var nobSo = new SerializedObject(nob);
        SerializedProperty behavioursProp = nobSo.FindProperty("NetworkBehaviours");
        SerializedProperty prefabIdProp = nobSo.FindProperty("<PrefabId>k__BackingField");
        SerializedProperty timestampProp = nobSo.FindProperty("_initializedTimestamp");
        SerializedProperty transformProp = nobSo.FindProperty("SerializedTransformProperties");

        bool dirty = false;
        if (behavioursProp != null)
        {
            behavioursProp.arraySize = behaviours.Length;
            for (int i = 0; i < behaviours.Length; i++)
                behavioursProp.GetArrayElementAtIndex(i).objectReferenceValue = behaviours[i];
            dirty = true;
        }

        ushort prefabId = ResolvePrefabId(nob, collection);
        if (prefabIdProp != null && prefabId != NetworkObject.UNSET_PREFABID_VALUE
            && prefabIdProp.intValue != prefabId)
        {
            prefabIdProp.intValue = prefabId;
            dirty = true;
        }

        if (timestampProp != null && timestampProp.longValue == 0)
        {
            timestampProp.longValue = System.DateTime.UtcNow.Ticks;
            dirty = true;
        }

        if (transformProp != null)
        {
            transformProp.FindPropertyRelative("Position").vector3Value = prefab.transform.localPosition;
            transformProp.FindPropertyRelative("Rotation").quaternionValue = prefab.transform.localRotation;
            transformProp.FindPropertyRelative("Scale").vector3Value = prefab.transform.localScale;
            transformProp.FindPropertyRelative("IsValid").boolValue = true;
            dirty = true;
        }

        if (dirty)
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
            bool nbDirty = false;
            if (indexProp != null && indexProp.intValue != i)
            {
                indexProp.intValue = i;
                nbDirty = true;
            }

            if (addedProp != null && addedProp.objectReferenceValue != nob)
            {
                addedProp.objectReferenceValue = nob;
                nbDirty = true;
            }

            if (cacheProp != null && cacheProp.objectReferenceValue != nob)
            {
                cacheProp.objectReferenceValue = nob;
                nbDirty = true;
            }

            if (nbDirty)
                nbSo.ApplyModifiedPropertiesWithoutUndo();
        }

        if (dirty)
            EditorUtility.SetDirty(prefab);

        return dirty || stripped;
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
}
#endif

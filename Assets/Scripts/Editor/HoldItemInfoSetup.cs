#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>
/// Asegura HoldItemInfo (WorldProp) en prefabs de físicas de casa.
/// </summary>
public static class HoldItemInfoSetup
{
    static readonly string[] PrefabPaths =
    {
        "Assets/Prefabs/NetworkPhysicsBox.prefab",
        "Assets/Prefabs/NetworkPhysicsSphere.prefab",
        "Assets/Prefabs/NetworkCarryProp2.prefab",
        "Assets/Prefabs/NetworkCarryProp3.prefab",
        "Assets/Prefabs/NetworkFurnitureChair.prefab",
        "Assets/Prefabs/NetworkFurnitureVase.prefab",
        "Assets/Prefabs/NetworkFurniturePainting.prefab",
        "Assets/Prefabs/NetworkFurnitureNightstand.prefab",
        "Assets/Prefabs/NetworkFurnitureCoatRack.prefab"
    };

    [MenuItem("Tools/Paparazzi/Setup HoldItemInfo On Physics Prefabs")]
    public static void Setup()
    {
        int added = 0;
        for (int i = 0; i < PrefabPaths.Length; i++)
        {
            string path = PrefabPaths[i];
            GameObject contents = PrefabUtility.LoadPrefabContents(path);
            if (contents == null)
                continue;

            try
            {
                if (!contents.TryGetComponent(out HoldItemInfo _))
                {
                    contents.AddComponent<HoldItemInfo>();
                    added++;
                }

                PrefabUtility.SaveAsPrefabAsset(contents, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }

        AssetDatabase.SaveAssets();
        EditorUtility.DisplayDialog(
            "HoldItemInfo",
            $"Prefabs de físicas revisados. Componentes añadidos: {added}.\n" +
            "Category = WorldProp (ralentiza al llevar).",
            "OK");
    }
}
#endif

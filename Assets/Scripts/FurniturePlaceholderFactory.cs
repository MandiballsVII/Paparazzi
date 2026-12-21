using UnityEngine;

/// <summary>
/// Placeholders de muebles a escala del celebrity (altura 3).
/// Pivot en el centro de bounds; el spawn apoya la base en y=0.
/// </summary>
public static class FurniturePlaceholderFactory
{
    public const float CelebrityHeight = 3f;

    public const string ChairName = "NetworkFurnitureChair";
    public const string VaseName = "NetworkFurnitureVase";
    public const string PaintingName = "NetworkFurniturePainting";
    public const string NightstandName = "NetworkFurnitureNightstand";
    public const string CoatRackName = "NetworkFurnitureCoatRack";

    public static GameObject BuildChair()
    {
        GameObject root = CreateRoot(ChairName);
        const float seatY = 0.78f;
        AddBox(root, "Seat", new Vector3(0f, seatY, 0f), new Vector3(0.78f, 0.08f, 0.78f));
        AddBox(root, "Back", new Vector3(0f, 1.18f, -0.35f), new Vector3(0.78f, 0.72f, 0.08f));

        const float leg = 0.07f;
        const float legH = 0.74f;
        float legY = legH * 0.5f;
        float xz = 0.32f;
        AddBox(root, "LegFL", new Vector3(-xz, legY, xz), new Vector3(leg, legH, leg));
        AddBox(root, "LegFR", new Vector3(xz, legY, xz), new Vector3(leg, legH, leg));
        AddBox(root, "LegBL", new Vector3(-xz, legY, -xz), new Vector3(leg, legH, leg));
        AddBox(root, "LegBR", new Vector3(xz, legY, -xz), new Vector3(leg, legH, leg));

        RecenterToColliders(root);
        return root;
    }

    public static GameObject BuildVase()
    {
        GameObject root = CreateRoot(VaseName);
        AddCylinder(root, "Body", new Vector3(0f, 0.24f, 0f), 0.16f, 0.48f);
        AddCylinder(root, "Neck", new Vector3(0f, 0.54f, 0f), 0.08f, 0.16f);
        AddCylinder(root, "Lip", new Vector3(0f, 0.64f, 0f), 0.11f, 0.05f);
        RecenterToColliders(root);
        return root;
    }

    public static GameObject BuildPainting()
    {
        GameObject root = CreateRoot(PaintingName);
        AddBox(root, "Frame", new Vector3(0f, 0.72f, 0f), new Vector3(1.15f, 1.44f, 0.07f));
        AddBox(root, "Canvas", new Vector3(0f, 0.72f, 0.02f), new Vector3(0.98f, 1.26f, 0.04f));
        RecenterToColliders(root);
        return root;
    }

    public static GameObject BuildNightstand()
    {
        GameObject root = CreateRoot(NightstandName);
        AddBox(root, "Body", new Vector3(0f, 0.42f, 0f), new Vector3(0.72f, 0.84f, 0.52f));
        AddBox(root, "Top", new Vector3(0f, 0.88f, 0f), new Vector3(0.80f, 0.08f, 0.58f));
        AddBox(root, "Drawer", new Vector3(0f, 0.58f, 0.27f), new Vector3(0.58f, 0.22f, 0.04f));
        RecenterToColliders(root);
        return root;
    }

    public static GameObject BuildCoatRack()
    {
        GameObject root = CreateRoot(CoatRackName);
        AddCylinder(root, "Base", new Vector3(0f, 0.04f, 0f), 0.32f, 0.08f);
        AddCylinder(root, "Pole", new Vector3(0f, 1.45f, 0f), 0.045f, 2.82f);
        AddBox(root, "HookF", new Vector3(0f, 2.72f, 0.16f), new Vector3(0.06f, 0.06f, 0.28f));
        AddBox(root, "HookB", new Vector3(0f, 2.72f, -0.16f), new Vector3(0.06f, 0.06f, 0.28f));
        AddBox(root, "HookL", new Vector3(-0.16f, 2.72f, 0f), new Vector3(0.28f, 0.06f, 0.06f));
        AddBox(root, "HookR", new Vector3(0.16f, 2.72f, 0f), new Vector3(0.28f, 0.06f, 0.06f));
        RecenterToColliders(root);
        return root;
    }

    public static float FloorRestY(GameObject prefab)
    {
        if (prefab == null)
            return 0.5f;

        // collider.bounds del prefab asset llega vacío (Unity); medir geometría serializada.
        if (!TryGetRootLocalColliderBounds(prefab.transform, out Bounds localBounds))
            return 0.5f;

        // Origen en el centro → extents; origen en los pies → ~0.
        return Mathf.Max(0.02f, -localBounds.min.y);
    }

    static GameObject CreateRoot(string name)
    {
        var root = new GameObject(name);
        root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        return root;
    }

    static void AddBox(GameObject root, string name, Vector3 localPos, Vector3 scale)
    {
        GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        part.name = name;
        part.transform.SetParent(root.transform, false);
        part.transform.localPosition = localPos;
        part.transform.localRotation = Quaternion.identity;
        part.transform.localScale = scale;
    }

    static void AddCylinder(GameObject root, string name, Vector3 localPos, float radius, float height)
    {
        GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        part.name = name;
        part.transform.SetParent(root.transform, false);
        part.transform.localPosition = localPos;
        part.transform.localRotation = Quaternion.identity;
        // Cilindro Unity: radio 0.5, altura 2.
        part.transform.localScale = new Vector3(radius / 0.5f, height / 2f, radius / 0.5f);
    }

    static void RecenterToColliders(GameObject root)
    {
        Physics.SyncTransforms();

        if (!TryGetRootLocalColliderBounds(root.transform, out Bounds localBounds))
            return;

        Vector3 delta = localBounds.center;
        Transform rootT = root.transform;
        for (int i = 0; i < rootT.childCount; i++)
            rootT.GetChild(i).localPosition -= delta;
    }

    static bool TryGetRootLocalColliderBounds(Transform root, out Bounds localBounds)
    {
        localBounds = default;
        if (root == null)
            return false;

        Collider[] cols = root.GetComponentsInChildren<Collider>(true);
        if (cols == null || cols.Length == 0)
            return false;

        bool hasBounds = false;
        for (int i = 0; i < cols.Length; i++)
        {
            Collider col = cols[i];
            if (col == null || col.isTrigger)
                continue;
            if (!TryGetRootLocalBounds(col, root, out Bounds piece))
                continue;

            if (!hasBounds)
            {
                localBounds = piece;
                hasBounds = true;
            }
            else
                localBounds.Encapsulate(piece);
        }

        return hasBounds;
    }

    static bool TryGetRootLocalBounds(Collider col, Transform root, out Bounds bounds)
    {
        bounds = default;
        if (col == null)
            return false;

        Vector3 localCenter;
        Vector3 localSize;
        if (col is BoxCollider box)
        {
            localCenter = box.center;
            localSize = box.size;
        }
        else if (col is CapsuleCollider capsule)
        {
            localCenter = capsule.center;
            float diameter = capsule.radius * 2f;
            localSize = new Vector3(diameter, Mathf.Max(capsule.height, diameter), diameter);
        }
        else if (col is SphereCollider sphere)
        {
            localCenter = sphere.center;
            float diameter = sphere.radius * 2f;
            localSize = Vector3.one * diameter;
        }
        else
            return false;

        Transform t = col.transform;
        Vector3 worldCenter = t.TransformPoint(localCenter);
        Vector3 lossy = t.lossyScale;
        Vector3 worldSize = new Vector3(
            Mathf.Abs(localSize.x * lossy.x),
            Mathf.Abs(localSize.y * lossy.y),
            Mathf.Abs(localSize.z * lossy.z));

        Vector3 rootCenter = root.InverseTransformPoint(worldCenter);
        Vector3 rootSize = root.InverseTransformVector(worldSize);
        rootSize = new Vector3(Mathf.Abs(rootSize.x), Mathf.Abs(rootSize.y), Mathf.Abs(rootSize.z));
        bounds = new Bounds(rootCenter, rootSize);
        return true;
    }
}

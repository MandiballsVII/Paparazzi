using UnityEngine;

/// <summary>
/// Colisión de hold: cast cámara→destino (anti-túnel) + despenetración.
/// </summary>
public static class HeldObjectHoldQuery
{
    static readonly Collider[] OverlapBuffer = new Collider[32];
    static readonly RaycastHit[] CastHits = new RaycastHit[32];

    public static float EstimateRadius(Collider col, float fallback = 0.25f)
    {
        if (col == null)
            return fallback;

        Vector3 e = col.bounds.extents;
        return Mathf.Max(0.05f, Mathf.Max(e.x, Mathf.Max(e.y, e.z)));
    }

    /// <summary>
    /// Punto de hold alcanzable: SphereCast desde la cámara hasta desired.
    /// Evita teletransportar el prop al otro lado de una pared.
    /// </summary>
    public static Vector3 CastHoldPoint(
        Vector3 origin,
        Vector3 desired,
        float radius,
        Transform playerRoot,
        Transform heldRoot,
        out bool hitObstacle,
        float skin = 0.02f,
        int layerMask = Physics.DefaultRaycastLayers)
    {
        hitObstacle = false;
        Vector3 delta = desired - origin;
        float distance = delta.magnitude;
        if (distance < 0.0001f)
            return desired;

        Vector3 direction = delta / distance;
        float castRadius = Mathf.Max(0.04f, radius);

        int count = Physics.SphereCastNonAlloc(
            origin,
            castRadius,
            direction,
            CastHits,
            distance,
            layerMask,
            QueryTriggerInteraction.Ignore);

        float nearest = distance;
        bool found = false;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = CastHits[i];
            if (hit.collider == null)
                continue;
            if (IsIgnoredCollider(hit.collider, playerRoot, heldRoot))
                continue;
            if (hit.distance < nearest)
            {
                nearest = hit.distance;
                found = true;
            }
        }

        if (!found)
            return desired;

        hitObstacle = true;
        float stop = Mathf.Max(0f, nearest - skin);
        return origin + direction * stop;
    }

    /// <summary>
    /// Cast + despenetración. correction solo por despenetración (empuje del portador).
    /// </summary>
    public static Vector3 ResolveHoldPoint(
        Collider heldCollider,
        Transform heldRoot,
        Transform playerRoot,
        Vector3 origin,
        Vector3 desiredPosition,
        Quaternion worldRotation,
        out Vector3 correction,
        float skin = 0.01f,
        int iterations = 4,
        int layerMask = Physics.DefaultRaycastLayers)
    {
        correction = Vector3.zero;
        if (heldCollider == null || heldRoot == null)
            return desiredPosition;

        float radius = EstimateRadius(heldCollider) * 0.85f;
        Vector3 castPoint = CastHoldPoint(
            origin,
            desiredPosition,
            radius,
            playerRoot,
            heldRoot,
            out _,
            skin: 0.02f,
            layerMask);

        return ResolvePose(
            heldCollider,
            heldRoot,
            playerRoot,
            castPoint,
            worldRotation,
            out correction,
            skin,
            iterations,
            layerMask);
    }

    public static bool IsPoseBlocked(
        Collider heldCollider,
        Transform heldRoot,
        Transform playerRoot,
        Vector3 worldPosition,
        Quaternion worldRotation,
        int layerMask = Physics.DefaultRaycastLayers)
    {
        if (heldCollider == null || heldRoot == null)
            return false;

        Transform t = heldRoot;
        Vector3 prevPos = t.position;
        Quaternion prevRot = t.rotation;

        t.SetPositionAndRotation(worldPosition, worldRotation);
        Physics.SyncTransforms();

        bool blocked = TryGetPenetration(heldCollider, heldRoot, playerRoot, layerMask, out _, out _);

        t.SetPositionAndRotation(prevPos, prevRot);
        Physics.SyncTransforms();
        return blocked;
    }

    /// <summary>
    /// Look bloqueado: el cast no alcanza el hold completo o la pose ideal penetra.
    /// </summary>
    public static bool IsHoldLookBlocked(
        Collider heldCollider,
        Transform heldRoot,
        Transform playerRoot,
        Vector3 origin,
        Vector3 desiredPosition,
        Quaternion worldRotation,
        float holdDistance,
        int layerMask = Physics.DefaultRaycastLayers)
    {
        if (heldCollider == null || heldRoot == null)
            return false;

        float radius = EstimateRadius(heldCollider) * 0.85f;
        Vector3 castPoint = CastHoldPoint(
            origin,
            desiredPosition,
            radius,
            playerRoot,
            heldRoot,
            out bool hitObstacle,
            skin: 0.02f,
            layerMask);

        float reachable = Vector3.Distance(origin, castPoint);
        if (hitObstacle && reachable < holdDistance * 0.92f)
            return true;

        return IsPoseBlocked(heldCollider, heldRoot, playerRoot, desiredPosition, worldRotation, layerMask);
    }

    /// <summary>
    /// Resuelve la pose para que el collider no penetre. correction = resolved - start
    /// </summary>
    public static Vector3 ResolvePose(
        Collider heldCollider,
        Transform heldRoot,
        Transform playerRoot,
        Vector3 desiredPosition,
        Quaternion worldRotation,
        out Vector3 correction,
        float skin = 0.01f,
        int iterations = 4,
        int layerMask = Physics.DefaultRaycastLayers)
    {
        correction = Vector3.zero;
        if (heldCollider == null || heldRoot == null)
            return desiredPosition;

        Transform t = heldRoot;
        Vector3 prevPos = t.position;
        Quaternion prevRot = t.rotation;

        Vector3 pos = desiredPosition;
        t.SetPositionAndRotation(pos, worldRotation);
        Physics.SyncTransforms();

        for (int i = 0; i < iterations; i++)
        {
            if (!TryGetPenetration(heldCollider, heldRoot, playerRoot, layerMask, out Vector3 dir, out float dist))
                break;

            Vector3 step = dir * (dist + skin);
            pos += step;
            correction += step;
            t.SetPositionAndRotation(pos, worldRotation);
            Physics.SyncTransforms();
        }

        t.SetPositionAndRotation(prevPos, prevRot);
        Physics.SyncTransforms();
        return pos;
    }

    static bool IsIgnoredCollider(Collider other, Transform playerRoot, Transform heldRoot)
    {
        if (other == null)
            return true;

        Transform ot = other.transform;
        if (heldRoot != null && (ot == heldRoot || ot.IsChildOf(heldRoot)))
            return true;
        if (playerRoot != null && (ot == playerRoot || ot.IsChildOf(playerRoot)))
            return true;
        if (other is CharacterController cc && playerRoot != null && cc.transform == playerRoot)
            return true;

        return false;
    }

    static bool TryGetPenetration(
        Collider heldCollider,
        Transform heldRoot,
        Transform playerRoot,
        int layerMask,
        out Vector3 direction,
        out float distance)
    {
        direction = Vector3.zero;
        distance = 0f;

        Bounds bounds = heldCollider.bounds;
        float probe = Mathf.Max(bounds.extents.x, Mathf.Max(bounds.extents.y, bounds.extents.z)) + 0.08f;

        int count = Physics.OverlapSphereNonAlloc(
            bounds.center,
            probe,
            OverlapBuffer,
            layerMask,
            QueryTriggerInteraction.Ignore);

        float best = 0f;
        Vector3 bestDir = Vector3.zero;
        bool found = false;

        for (int i = 0; i < count; i++)
        {
            Collider other = OverlapBuffer[i];
            if (other == null || other == heldCollider)
                continue;
            if (IsIgnoredCollider(other, playerRoot, heldRoot))
                continue;

            if (!Physics.ComputePenetration(
                    heldCollider,
                    heldCollider.transform.position,
                    heldCollider.transform.rotation,
                    other,
                    other.transform.position,
                    other.transform.rotation,
                    out Vector3 dir,
                    out float dist)
                || dist <= 0.001f)
                continue;

            if (dist > best)
            {
                best = dist;
                bestDir = dir;
                found = true;
            }
        }

        if (!found)
            return false;

        direction = bestDir;
        distance = best;
        return true;
    }
}

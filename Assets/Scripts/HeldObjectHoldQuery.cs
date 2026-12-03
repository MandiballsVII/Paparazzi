using UnityEngine;

/// <summary>
/// Colisión de hold: cast cámara→destino (anti-túnel) + despenetración.
/// Superficies con ángulo ≤ slopeLimit se tratan como suelo (no como pared).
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

    public static bool IsWalkableNormal(Vector3 normal, float slopeLimitDegrees)
    {
        if (normal.sqrMagnitude < 0.0001f)
            return false;
        return Vector3.Angle(normal, Vector3.up) <= slopeLimitDegrees;
    }

    /// <summary>
    /// Empuja un punto fuera de la cápsula del portador (+ radio del objeto).
    /// </summary>
    public static Vector3 PushOutsidePlayerCapsule(
        Vector3 point,
        CharacterController controller,
        float objectRadius,
        float skin = 0.06f)
    {
        if (controller == null)
            return point;

        Vector3 worldCenter = controller.transform.TransformPoint(controller.center);
        float standingHeight = Mathf.Max(controller.height, controller.radius * 2f);
        float capsuleRadius = controller.radius;
        float cylinderHalf = Mathf.Max(0f, standingHeight * 0.5f - capsuleRadius);
        Vector3 bottom = worldCenter + Vector3.down * cylinderHalf;
        Vector3 top = worldCenter + Vector3.up * cylinderHalf;

        Vector3 closest = ClosestPointOnSegment(point, bottom, top);
        float minDist = capsuleRadius + Mathf.Max(0.05f, objectRadius) + skin;
        Vector3 away = point - closest;
        float dist = away.magnitude;

        if (dist < 0.0001f)
        {
            away = controller.transform.forward;
            away.y = 0f;
            if (away.sqrMagnitude < 0.0001f)
                away = Vector3.forward;
            away.Normalize();
            return closest + away * minDist;
        }

        if (dist >= minDist)
            return point;

        return closest + away * (minDist / dist);
    }

    static Vector3 ClosestPointOnSegment(Vector3 point, Vector3 a, Vector3 b)
    {
        Vector3 ab = b - a;
        float lenSq = ab.sqrMagnitude;
        if (lenSq < 0.0001f)
            return a;
        float t = Mathf.Clamp01(Vector3.Dot(point - a, ab) / lenSq);
        return a + ab * t;
    }

    /// <summary>
    /// Punto de hold alcanzable: SphereCast desde la cámara hasta desired.
    /// Suelo/rampas caminables y paredes acortan el hold; la diferencia está en la despenetración.
    /// </summary>
    public static Vector3 CastHoldPoint(
        Vector3 origin,
        Vector3 desired,
        float radius,
        Transform playerRoot,
        Transform heldRoot,
        out bool hitObstacle,
        out bool hitWalkableGround,
        float skin = 0.02f,
        float slopeLimitDegrees = 45f,
        int layerMask = Physics.DefaultRaycastLayers)
    {
        hitObstacle = false;
        hitWalkableGround = false;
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
        Vector3 nearestNormal = Vector3.up;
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
                nearestNormal = hit.normal;
                found = true;
            }
        }

        if (!found)
            return desired;

        hitWalkableGround = IsWalkableNormal(nearestNormal, slopeLimitDegrees);
        // Pared = obstáculo duro; suelo/rampa caminable = apoyo (también acorta, como el floor).
        hitObstacle = !hitWalkableGround;
        float stop = Mathf.Max(0f, nearest - skin);
        return origin + direction * stop;
    }

    /// <summary>
    /// Cast + despenetración. correction solo por paredes (no por suelo/rampas caminables).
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
        float slopeLimitDegrees = 45f,
        int layerMask = Physics.DefaultRaycastLayers)
    {
        return ResolveHoldPoint(
            heldCollider,
            heldRoot,
            playerRoot,
            origin,
            desiredPosition,
            worldRotation,
            out correction,
            out _,
            out _,
            skin,
            iterations,
            slopeLimitDegrees,
            layerMask);
    }

    /// <summary>
    /// Igual que ResolveHoldPoint, con flags de cast: pared vs suelo caminable.
    /// </summary>
    public static Vector3 ResolveHoldPoint(
        Collider heldCollider,
        Transform heldRoot,
        Transform playerRoot,
        Vector3 origin,
        Vector3 desiredPosition,
        Quaternion worldRotation,
        out Vector3 correction,
        out bool hitWall,
        out bool hitWalkableGround,
        float skin = 0.01f,
        int iterations = 4,
        float slopeLimitDegrees = 45f,
        int layerMask = Physics.DefaultRaycastLayers)
    {
        correction = Vector3.zero;
        hitWall = false;
        hitWalkableGround = false;
        if (heldCollider == null || heldRoot == null)
            return desiredPosition;

        float radius = EstimateRadius(heldCollider) * 0.85f;
        Vector3 castPoint = CastHoldPoint(
            origin,
            desiredPosition,
            radius,
            playerRoot,
            heldRoot,
            out bool hitObstacle,
            out hitWalkableGround,
            skin: 0.02f,
            slopeLimitDegrees,
            layerMask);

        hitWall = hitObstacle;

        return ResolvePose(
            heldCollider,
            heldRoot,
            playerRoot,
            castPoint,
            worldRotation,
            out correction,
            skin,
            iterations,
            slopeLimitDegrees,
            layerMask);
    }

    public static bool IsPoseBlocked(
        Collider heldCollider,
        Transform heldRoot,
        Transform playerRoot,
        Vector3 worldPosition,
        Quaternion worldRotation,
        float slopeLimitDegrees = 45f,
        int layerMask = Physics.DefaultRaycastLayers)
    {
        if (heldCollider == null || heldRoot == null)
            return false;

        Transform t = heldRoot;
        Vector3 prevPos = t.position;
        Quaternion prevRot = t.rotation;

        t.SetPositionAndRotation(worldPosition, worldRotation);
        Physics.SyncTransforms();

        // Solo paredes: suelo/rampa caminable no bloquea.
        bool blocked = TryGetWallPenetration(
            heldCollider,
            heldRoot,
            playerRoot,
            slopeLimitDegrees,
            layerMask,
            out _,
            out _);

        t.SetPositionAndRotation(prevPos, prevRot);
        Physics.SyncTransforms();
        return blocked;
    }

    public static bool IsHoldLookBlocked(
        Collider heldCollider,
        Transform heldRoot,
        Transform playerRoot,
        Vector3 origin,
        Vector3 desiredPosition,
        Quaternion worldRotation,
        float holdDistance,
        float slopeLimitDegrees = 45f,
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
            out _,
            skin: 0.02f,
            slopeLimitDegrees,
            layerMask);

        float reachable = Vector3.Distance(origin, castPoint);
        if (hitObstacle && reachable < holdDistance * 0.92f)
            return true;

        return IsPoseBlocked(
            heldCollider,
            heldRoot,
            playerRoot,
            desiredPosition,
            worldRotation,
            slopeLimitDegrees,
            layerMask);
    }

    /// <summary>
    /// Despenetración solo contra paredes (ángulo de normal &gt; slopeLimit).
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
        float slopeLimitDegrees = 45f,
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
            if (!TryGetWallPenetration(
                    heldCollider,
                    heldRoot,
                    playerRoot,
                    slopeLimitDegrees,
                    layerMask,
                    out Vector3 dir,
                    out float dist))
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

    static bool TryGetWallPenetration(
        Collider heldCollider,
        Transform heldRoot,
        Transform playerRoot,
        float slopeLimitDegrees,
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

            // Suelo / rampa caminable: no despenetrar como pared.
            if (IsWalkableNormal(dir, slopeLimitDegrees))
                continue;

            // Cresta (dos rampas): ComputePenetration puede dar dir casi horizontal
            // aunque ambas caras sean caminables. Verificar normal real con raycast.
            if (IsRidgeFalseWall(
                    bounds.center,
                    dir,
                    other,
                    playerRoot,
                    heldRoot,
                    slopeLimitDegrees,
                    layerMask))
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

    /// <summary>
    /// True si la "pared" es en realidad apoyo caminable (p.ej. pico entre dos cuestas).
    /// </summary>
    static bool IsRidgeFalseWall(
        Vector3 fromCenter,
        Vector3 separationDir,
        Collider expectedOther,
        Transform playerRoot,
        Transform heldRoot,
        float slopeLimitDegrees,
        int layerMask)
    {
        if (separationDir.sqrMagnitude < 0.0001f)
            return false;

        Vector3 intoSurface = -separationDir.normalized;
        const float rayLength = 0.75f;

        // Un poco hacia fuera para no empezar dentro del collider.
        Vector3 origin = fromCenter - intoSurface * 0.05f;
        int count = Physics.RaycastNonAlloc(
            origin,
            intoSurface,
            CastHits,
            rayLength,
            layerMask,
            QueryTriggerInteraction.Ignore);

        float nearest = rayLength;
        Vector3 nearestNormal = Vector3.zero;
        bool found = false;
        bool foundExpected = false;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = CastHits[i];
            if (hit.collider == null)
                continue;
            if (IsIgnoredCollider(hit.collider, playerRoot, heldRoot))
                continue;

            bool isExpected = hit.collider == expectedOther;
            if (foundExpected && !isExpected)
                continue;

            if (isExpected && !foundExpected)
            {
                foundExpected = true;
                nearest = hit.distance;
                nearestNormal = hit.normal;
                found = true;
                continue;
            }

            if (hit.distance < nearest)
            {
                nearest = hit.distance;
                nearestNormal = hit.normal;
                found = true;
            }
        }

        if (!found)
            return false;

        return IsWalkableNormal(nearestNormal, slopeLimitDegrees);
    }
}

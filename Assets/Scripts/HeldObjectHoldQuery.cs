using UnityEngine;

/// <summary>
/// Colisión de hold: cast cámara→destino (anti-túnel) + despenetración.
/// Superficies con ángulo ≤ slopeLimit se tratan como suelo (no como pared).
/// Props compound (muebles) usan todos los colliders hijos.
/// El query no mueve el transform de red: poses hipotéticas en espacio mundo.
/// </summary>
public static class HeldObjectHoldQuery
{
    static readonly Collider[] OverlapBuffer = new Collider[32];
    static readonly RaycastHit[] CastHits = new RaycastHit[32];
    static readonly Collider[] HeldColliderBuffer = new Collider[16];

    static Transform cachedHeldRoot;
    static int cachedHeldCount;
    static int cachedHeldFrame = -1;

    public static float EstimateRadius(Collider col, float fallback = 0.25f)
    {
        if (col == null)
            return fallback;

        Vector3 e = col.bounds.extents;
        return Mathf.Max(0.05f, Mathf.Max(e.x, Mathf.Max(e.y, e.z)));
    }

    public static float EstimateRadius(Rigidbody body, Collider fallbackCol, float fallback = 0.25f)
    {
        if (body == null)
            return EstimateRadius(fallbackCol, fallback);

        if (!TryGetCompoundBounds(body.transform, out Bounds bounds))
            return EstimateRadius(fallbackCol, fallback);

        Vector3 e = bounds.extents;
        return Mathf.Max(0.05f, Mathf.Max(e.x, Mathf.Max(e.y, e.z)));
    }

    public static Collider ResolvePrimaryCollider(Rigidbody body, Collider hint)
    {
        if (hint != null)
            return hint;
        if (body == null)
            return null;
        if (body.TryGetComponent(out Collider root))
            return root;

        Collider[] cols = body.GetComponentsInChildren<Collider>();
        Collider best = null;
        float bestVolume = -1f;
        for (int i = 0; i < cols.Length; i++)
        {
            Collider col = cols[i];
            if (col == null || col.isTrigger)
                continue;
            Vector3 size = col.bounds.size;
            float volume = size.x * size.y * size.z;
            if (volume > bestVolume)
            {
                bestVolume = volume;
                best = col;
            }
        }

        return best;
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
        hitObstacle = !hitWalkableGround;
        float stop = Mathf.Max(0f, nearest - skin);
        return origin + direction * stop;
    }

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
        if (heldRoot == null || !HasSolidCollider(heldRoot, heldCollider))
            return desiredPosition;

        float compoundRadius = EstimateCompoundRadius(heldRoot, heldCollider);
        float pathRadius = compoundRadius * 0.85f;
        float maxPathRadius = Mathf.Max(0.04f, origin.y - 0.08f);
        pathRadius = Mathf.Min(pathRadius, maxPathRadius);

        Vector3 castPoint = CastHoldPoint(
            origin,
            desiredPosition,
            pathRadius,
            playerRoot,
            heldRoot,
            out bool hitObstacle,
            out hitWalkableGround,
            skin: 0.02f,
            slopeLimitDegrees,
            layerMask);

        hitWall = hitObstacle;

        Vector3 resolved = ResolvePose(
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

        Vector3 beforeFloor = resolved;
        resolved = ClampHoldToWalkableFloor(
            heldRoot,
            playerRoot,
            resolved,
            worldRotation,
            skin: 0.02f,
            slopeLimitDegrees,
            layerMask);
        correction += resolved - beforeFloor;
        if ((resolved - beforeFloor).sqrMagnitude > 0.000001f)
            hitWalkableGround = true;

        return resolved;
    }

    /// <summary>
    /// Sube el hold para que el punto más bajo del compound quede sobre suelo/rampa.
    /// </summary>
    public static Vector3 ClampHoldToWalkableFloor(
        Transform heldRoot,
        Transform playerRoot,
        Vector3 holdPoint,
        Quaternion worldRotation,
        float skin = 0.02f,
        float slopeLimitDegrees = 45f,
        int layerMask = Physics.DefaultRaycastLayers)
    {
        if (heldRoot == null)
            return holdPoint;

        if (!TryGetCompoundBoundsAtPose(heldRoot, holdPoint, worldRotation, out Bounds bounds)
            || !TryGetWalkableFloorY(
                bounds,
                playerRoot,
                heldRoot,
                slopeLimitDegrees,
                layerMask,
                out float floorY))
            return holdPoint;

        float targetLowest = floorY + skin;
        if (bounds.min.y >= targetLowest)
            return holdPoint;

        holdPoint.y += targetLowest - bounds.min.y;
        return holdPoint;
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
        if (heldRoot == null || !HasSolidCollider(heldRoot, heldCollider))
            return false;

        return TryGetWallPenetration(
            heldRoot,
            playerRoot,
            worldPosition,
            worldRotation,
            slopeLimitDegrees,
            layerMask,
            out _,
            out _);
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
        if (heldRoot == null || !HasSolidCollider(heldRoot, heldCollider))
            return false;

        float compoundRadius = EstimateCompoundRadius(heldRoot, heldCollider);
        float pathRadius = compoundRadius * 0.85f;
        float maxPathRadius = Mathf.Max(0.04f, origin.y - 0.08f);
        pathRadius = Mathf.Min(pathRadius, maxPathRadius);

        Vector3 castPoint = CastHoldPoint(
            origin,
            desiredPosition,
            pathRadius,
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
        if (heldRoot == null || !HasSolidCollider(heldRoot, heldCollider))
            return desiredPosition;

        Vector3 pos = desiredPosition;
        for (int i = 0; i < iterations; i++)
        {
            if (!TryGetWallPenetration(
                    heldRoot,
                    playerRoot,
                    pos,
                    worldRotation,
                    slopeLimitDegrees,
                    layerMask,
                    out Vector3 dir,
                    out float dist))
                break;

            Vector3 step = dir * (dist + skin);
            pos += step;
            correction += step;
        }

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

    static bool HasSolidCollider(Transform heldRoot, Collider fallback)
    {
        if (fallback != null && !fallback.isTrigger)
            return true;
        return FillHeldColliders(heldRoot) > 0;
    }

    static float EstimateCompoundRadius(Transform heldRoot, Collider fallback)
    {
        if (heldRoot != null && heldRoot.TryGetComponent(out Rigidbody body))
            return EstimateRadius(body, fallback);
        if (TryGetCompoundBounds(heldRoot, out Bounds bounds))
        {
            Vector3 e = bounds.extents;
            return Mathf.Max(0.05f, Mathf.Max(e.x, Mathf.Max(e.y, e.z)));
        }

        return EstimateRadius(fallback);
    }

    static bool TryGetCompoundBounds(Transform heldRoot, out Bounds bounds)
    {
        bounds = default;
        if (heldRoot == null)
            return false;
        return TryGetCompoundBoundsAtPose(
            heldRoot,
            heldRoot.position,
            heldRoot.rotation,
            out bounds);
    }

    static bool TryGetCompoundBoundsAtPose(
        Transform heldRoot,
        Vector3 rootPos,
        Quaternion rootRot,
        out Bounds bounds)
    {
        bounds = default;
        int count = FillHeldColliders(heldRoot);
        if (count == 0)
            return false;

        bool hasBounds = false;
        for (int i = 0; i < count; i++)
        {
            Collider col = HeldColliderBuffer[i];
            if (col == null)
                continue;
            if (!TryGetColliderWorldBoundsAtPose(col, heldRoot, rootPos, rootRot, out Bounds piece))
                continue;

            if (!hasBounds)
            {
                bounds = piece;
                hasBounds = true;
            }
            else
                bounds.Encapsulate(piece);
        }

        return hasBounds;
    }

    static bool TryGetColliderWorldBoundsAtPose(
        Collider col,
        Transform heldRoot,
        Vector3 rootPos,
        Quaternion rootRot,
        out Bounds bounds)
    {
        bounds = default;
        if (col == null)
            return false;

        GetColliderPoseAtHold(col, heldRoot, rootPos, rootRot, out Vector3 colPos, out Quaternion colRot);
        Vector3 lossy = col.transform.lossyScale;

        if (col is BoxCollider box)
        {
            Vector3 center = colPos + colRot * Vector3.Scale(box.center, lossy);
            Vector3 extents = Vector3.Scale(box.size * 0.5f, AbsVec(lossy));
            bounds = OrientedBoxBounds(center, colRot, extents);
            return true;
        }

        if (col is SphereCollider sphere)
        {
            float radius = sphere.radius * MaxAbs(lossy);
            Vector3 center = colPos + colRot * Vector3.Scale(sphere.center, lossy);
            bounds = new Bounds(center, Vector3.one * (radius * 2f));
            return true;
        }

        if (col is CapsuleCollider capsule)
        {
            Vector3 center = colPos + colRot * Vector3.Scale(capsule.center, lossy);
            float radius = capsule.radius * CapsuleRadiusScale(lossy, capsule.direction);
            float height = Mathf.Max(capsule.height * AbsAxis(lossy, capsule.direction), radius * 2f);
            Vector3 axis = CapsuleAxis(colRot, capsule.direction);
            Vector3 half = axis * Mathf.Max(0f, height * 0.5f - radius);
            bounds = new Bounds(center + half, Vector3.one * (radius * 2f));
            bounds.Encapsulate(center - half + Vector3.one * radius);
            bounds.Encapsulate(center - half - Vector3.one * radius);
            bounds.Encapsulate(center + half + Vector3.one * radius);
            bounds.Encapsulate(center + half - Vector3.one * radius);
            return true;
        }

        bounds = col.bounds;
        Vector3 delta = rootPos - heldRoot.position;
        bounds.center += delta;
        return true;
    }

    static Bounds OrientedBoxBounds(Vector3 center, Quaternion rot, Vector3 extents)
    {
        Vector3 axisX = rot * new Vector3(extents.x, 0f, 0f);
        Vector3 axisY = rot * new Vector3(0f, extents.y, 0f);
        Vector3 axisZ = rot * new Vector3(0f, 0f, extents.z);
        Vector3 worldExtents = AbsVec(axisX) + AbsVec(axisY) + AbsVec(axisZ);
        return new Bounds(center, worldExtents * 2f);
    }

    static void GetColliderPoseAtHold(
        Collider col,
        Transform heldRoot,
        Vector3 rootPos,
        Quaternion rootRot,
        out Vector3 colPos,
        out Quaternion colRot)
    {
        Transform ct = col.transform;
        if (ct == heldRoot)
        {
            colPos = rootPos;
            colRot = rootRot;
            return;
        }

        Matrix4x4 currentRoot = Matrix4x4.TRS(heldRoot.position, heldRoot.rotation, heldRoot.lossyScale);
        Matrix4x4 childLocalToRoot = currentRoot.inverse * ct.localToWorldMatrix;
        Matrix4x4 newRoot = Matrix4x4.TRS(rootPos, rootRot, heldRoot.lossyScale);
        Matrix4x4 newChild = newRoot * childLocalToRoot;
        colPos = newChild.GetColumn(3);
        colRot = newChild.rotation;
    }

    static int FillHeldColliders(Transform heldRoot)
    {
        if (heldRoot == null)
            return 0;

        int frame = Time.frameCount;
        if (cachedHeldRoot == heldRoot && cachedHeldFrame == frame)
            return cachedHeldCount;

        Collider[] cols = heldRoot.GetComponentsInChildren<Collider>();
        int count = 0;
        for (int i = 0; i < cols.Length && count < HeldColliderBuffer.Length; i++)
        {
            Collider col = cols[i];
            if (col == null || col.isTrigger || !col.enabled)
                continue;
            HeldColliderBuffer[count++] = col;
        }

        cachedHeldRoot = heldRoot;
        cachedHeldCount = count;
        cachedHeldFrame = frame;
        return count;
    }

    static bool TryGetWalkableFloorY(
        Bounds bounds,
        Transform playerRoot,
        Transform heldRoot,
        float slopeLimitDegrees,
        int layerMask,
        out float floorY)
    {
        floorY = 0f;
        float originY = bounds.max.y + Mathf.Max(1.25f, bounds.size.y + 0.5f);
        Vector3 origin = new Vector3(bounds.center.x, originY, bounds.center.z);
        float rayLength = originY - (bounds.min.y - 1.25f);

        int count = Physics.RaycastNonAlloc(
            origin,
            Vector3.down,
            CastHits,
            rayLength,
            layerMask,
            QueryTriggerInteraction.Ignore);

        float nearest = rayLength;
        bool found = false;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = CastHits[i];
            if (hit.collider == null)
                continue;
            if (IsIgnoredCollider(hit.collider, playerRoot, heldRoot))
                continue;
            if (!IsWalkableNormal(hit.normal, slopeLimitDegrees))
                continue;
            if (hit.distance < nearest)
            {
                nearest = hit.distance;
                floorY = hit.point.y;
                found = true;
            }
        }

        return found;
    }

    static bool TryGetWallPenetration(
        Transform heldRoot,
        Transform playerRoot,
        Vector3 rootPos,
        Quaternion rootRot,
        float slopeLimitDegrees,
        int layerMask,
        out Vector3 direction,
        out float distance)
    {
        direction = Vector3.zero;
        distance = 0f;

        int heldCount = FillHeldColliders(heldRoot);
        if (heldCount == 0)
            return false;

        if (!TryGetCompoundBoundsAtPose(heldRoot, rootPos, rootRot, out Bounds compound))
            return false;

        float best = 0f;
        Vector3 bestDir = Vector3.zero;
        bool found = false;

        for (int h = 0; h < heldCount; h++)
        {
            Collider heldCollider = HeldColliderBuffer[h];
            if (heldCollider == null)
                continue;

            if (!TryGetColliderWorldBoundsAtPose(
                    heldCollider,
                    heldRoot,
                    rootPos,
                    rootRot,
                    out Bounds bounds))
                continue;

            GetColliderPoseAtHold(
                heldCollider,
                heldRoot,
                rootPos,
                rootRot,
                out Vector3 heldPos,
                out Quaternion heldRot);

            float probe = Mathf.Max(bounds.extents.x, Mathf.Max(bounds.extents.y, bounds.extents.z)) + 0.08f;
            int count = Physics.OverlapSphereNonAlloc(
                bounds.center,
                probe,
                OverlapBuffer,
                layerMask,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count; i++)
            {
                Collider other = OverlapBuffer[i];
                if (other == null || other == heldCollider)
                    continue;
                if (IsIgnoredCollider(other, playerRoot, heldRoot))
                    continue;

                if (!Physics.ComputePenetration(
                        heldCollider,
                        heldPos,
                        heldRot,
                        other,
                        other.transform.position,
                        other.transform.rotation,
                        out Vector3 dir,
                        out float dist)
                    || dist <= 0.001f)
                    continue;

                if (IsWalkableNormal(dir, slopeLimitDegrees))
                    continue;

                if (IsRidgeFalseWall(
                        compound.center,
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
        }

        if (!found)
            return false;

        direction = bestDir;
        distance = best;
        return true;
    }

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

    static Vector3 AbsVec(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

    static float MaxAbs(Vector3 v) => Mathf.Max(Mathf.Abs(v.x), Mathf.Max(Mathf.Abs(v.y), Mathf.Abs(v.z)));

    static float AbsAxis(Vector3 v, int axis)
    {
        if (axis == 0)
            return Mathf.Abs(v.x);
        if (axis == 2)
            return Mathf.Abs(v.z);
        return Mathf.Abs(v.y);
    }

    static float CapsuleRadiusScale(Vector3 lossy, int direction)
    {
        if (direction == 0)
            return Mathf.Max(Mathf.Abs(lossy.y), Mathf.Abs(lossy.z));
        if (direction == 2)
            return Mathf.Max(Mathf.Abs(lossy.x), Mathf.Abs(lossy.y));
        return Mathf.Max(Mathf.Abs(lossy.x), Mathf.Abs(lossy.z));
    }

    static Vector3 CapsuleAxis(Quaternion rot, int direction)
    {
        if (direction == 0)
            return rot * Vector3.right;
        if (direction == 2)
            return rot * Vector3.forward;
        return rot * Vector3.up;
    }
}

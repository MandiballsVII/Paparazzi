using UnityEngine;

/// <summary>
/// Stance de pie / agachado: CharacterController, cámara y mesh visual.
/// Los pies se mantienen anclados (solo baja altura y centro).
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class PlayerStance : MonoBehaviour
{
    [SerializeField]
    float standHeight = 1f;

    [SerializeField]
    float crouchHeight = 0.5f;

    [SerializeField]
    float standCameraY = 0.3f;

    [SerializeField]
    float crouchCameraY = 0.15f;

    [SerializeField]
    float crouchMoveMultiplier = 0.5f;

    [SerializeField]
    Transform cameraPivot;

    [SerializeField]
    Transform bodyVisual;

    [SerializeField]
    LayerMask ceilingMask = ~0;

    CharacterController controller;
    bool isCrouching;

    public bool IsCrouching => isCrouching;
    public float CrouchMoveMultiplier => crouchMoveMultiplier;
    public float MoveMultiplier => isCrouching ? crouchMoveMultiplier : 1f;

    /// <summary>
    /// Centro local del cuerpo. De pie 0; agachado baja para mantener los pies.
    /// </summary>
    public float BodyCenterLocalY
    {
        get
        {
            float height = isCrouching ? crouchHeight : standHeight;
            return -0.5f * (standHeight - height);
        }
    }

    public void Initialize(Transform pivot)
    {
        if (controller == null)
            controller = GetComponent<CharacterController>();
        cameraPivot = pivot;
        EnsureBodyVisual();
        ApplyStance(false, force: true);
    }

    void Awake()
    {
        controller = GetComponent<CharacterController>();
        if (!TryGetComponent(out PlayerHitbox _))
            gameObject.AddComponent<PlayerHitbox>();
        EnsureBodyVisual();

        if (cameraPivot == null)
        {
            Transform found = transform.Find("CameraPivot");
            if (found != null)
                cameraPivot = found;
        }
    }

    void Start()
    {
        // Por si Initialize no se llamó (prefab de red).
        if (bodyVisual == null)
            EnsureBodyVisual();
        ApplyStance(isCrouching, force: true);
    }

    /// <param name="ignoreCeiling">True al replicar por red (otros clientes / SyncVar).</param>
    public void SetCrouching(bool crouch, bool ignoreCeiling = false)
    {
        if (crouch == isCrouching)
            return;

        if (!crouch && !ignoreCeiling && !CanStandUp())
            return;

        ApplyStance(crouch, force: false);
    }

    void ApplyStance(bool crouch, bool force)
    {
        if (controller == null)
            return;
        if (!force && crouch == isCrouching)
            return;

        isCrouching = crouch;

        float height = isCrouching ? crouchHeight : standHeight;
        // Mantener la base del collider en los pies (y local = -standHeight/2).
        float centerY = -0.5f * (standHeight - height);

        controller.height = height;
        controller.center = new Vector3(0f, centerY, 0f);
        controller.radius = 0.25f;

        if (cameraPivot != null)
        {
            Vector3 camPos = cameraPivot.localPosition;
            camPos.y = isCrouching ? crouchCameraY : standCameraY;
            cameraPivot.localPosition = camPos;
        }

        if (bodyVisual != null)
        {
            // Mesh cápsula Unity ≈ 2 m de alto con scale 1.
            const float unityCapsuleMeshHeight = 2f;
            float standScale = standHeight / unityCapsuleMeshHeight; // 1/2 = 0.5
            float stanceFactor = height / standHeight; // 1 de pie, 0.5 agachado

            bodyVisual.localScale = new Vector3(standScale, standScale * stanceFactor, standScale);
            // Compensa el escalado desde el centro para que los pies no floten.
            bodyVisual.localPosition = new Vector3(0f, centerY, 0f);
        }

        if (TryGetComponent(out PlayerHitbox hitbox))
            hitbox.SyncSize();
    }

    /// <summary>
    /// Chili: levantarse aunque haya techo; si no cabe, busca el hueco más cercano.
    /// </summary>
    public bool TryForceStand(float searchRadius, float searchStep)
    {
        if (!isCrouching)
            return true;

        if (CanStandUp())
        {
            ApplyStance(false, force: false);
            return true;
        }

        if (!TryFindStandPosition(searchRadius, searchStep, out Vector3 dest))
            return false;

        bool hadController = controller != null && controller.enabled;
        if (hadController)
            controller.enabled = false;
        transform.position = dest;
        if (hadController)
            controller.enabled = true;

        ApplyStance(false, force: true);
        return true;
    }

    bool TryFindStandPosition(float searchRadius, float searchStep, out Vector3 dest)
    {
        dest = transform.position;
        float step = Mathf.Max(0.05f, searchStep);
        float maxRadius = Mathf.Max(step, searchRadius);
        Vector3 origin = transform.position;

        for (float radius = step; radius <= maxRadius + 0.001f; radius += step)
        {
            int samples = Mathf.Max(8, Mathf.RoundToInt(radius * 16f));
            for (int i = 0; i < samples; i++)
            {
                float angle = (Mathf.PI * 2f * i) / samples;
                Vector3 candidate = origin + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                if (!TrySnapStandPose(candidate, out Vector3 snapped))
                    continue;
                if (Mathf.Abs(snapped.y - origin.y) > 0.55f)
                    continue;
                if (!CanStandCapsuleAt(snapped))
                    continue;

                dest = snapped;
                return true;
            }
        }

        return false;
    }

    bool TrySnapStandPose(Vector3 candidate, out Vector3 snapped)
    {
        snapped = candidate;
        Vector3 rayOrigin = candidate + Vector3.up * (standHeight + 0.4f);
        if (!Physics.Raycast(
                rayOrigin,
                Vector3.down,
                out RaycastHit hit,
                standHeight + 1.2f,
                ceilingMask,
                QueryTriggerInteraction.Ignore))
            return false;

        if (IsOwnCollider(hit.collider))
            return false;

        snapped.y = hit.point.y + standHeight * 0.5f;
        return true;
    }

    bool CanStandCapsuleAt(Vector3 center)
    {
        float radius = Mathf.Max(0.05f, 0.25f * 0.9f);
        if (controller != null)
            radius = Mathf.Max(0.05f, controller.radius * 0.9f);

        float half = standHeight * 0.5f;
        Vector3 point1 = center + Vector3.up * (half - radius);
        Vector3 point2 = center - Vector3.up * (half - radius);
        int count = Physics.OverlapCapsuleNonAlloc(
            point1,
            point2,
            radius,
            standOverlapBuffer,
            ceilingMask,
            QueryTriggerInteraction.Ignore);

        float feetY = center.y - standHeight * 0.5f;
        for (int i = 0; i < count; i++)
        {
            Collider col = standOverlapBuffer[i];
            if (col == null || IsOwnCollider(col))
                continue;
            if (col.bounds.max.y <= feetY + 0.08f)
                continue;
            return false;
        }

        return true;
    }

    bool IsOwnCollider(Collider col)
    {
        return col != null && (col.transform == transform || col.transform.IsChildOf(transform));
    }

    static readonly Collider[] standOverlapBuffer = new Collider[24];

    bool CanStandUp()
    {
        if (controller == null)
            return true;

        float radius = Mathf.Max(0.05f, controller.radius * 0.9f);
        float standTop = standHeight * 0.5f;
        float crouchTop = transform.position.y + controller.center.y + controller.height * 0.5f;
        float originY = crouchTop - radius;
        float castDistance = Mathf.Max(0.01f, standTop - (originY - transform.position.y) - radius);

        Vector3 origin = new Vector3(transform.position.x, originY, transform.position.z);
        return !Physics.SphereCast(
            origin,
            radius,
            Vector3.up,
            out _,
            castDistance,
            ceilingMask,
            QueryTriggerInteraction.Ignore
        );
    }

    void EnsureBodyVisual()
    {
        if (bodyVisual == null)
        {
            Transform existing = transform.Find("Body");
            if (existing != null)
                bodyVisual = existing;
        }

        if (bodyVisual == null)
        {
            if (
                !TryGetComponent(out MeshFilter rootFilter)
                || !TryGetComponent(out MeshRenderer rootRenderer)
            )
                return;

            var bodyGo = new GameObject("Body");
            bodyVisual = bodyGo.transform;
            bodyVisual.SetParent(transform, false);
            bodyVisual.localPosition = Vector3.zero;
            bodyVisual.localRotation = Quaternion.identity;
            bodyVisual.localScale = Vector3.one;

            MeshFilter bodyFilter = bodyGo.AddComponent<MeshFilter>();
            bodyFilter.sharedMesh = rootFilter.sharedMesh;

            MeshRenderer bodyRenderer = bodyGo.AddComponent<MeshRenderer>();
            bodyRenderer.sharedMaterials = rootRenderer.sharedMaterials;
        }

        // Quitar mesh del root de inmediato (Destroy diferido dejaba la cápsula gris encima).
        StripRootMesh();
    }

    void StripRootMesh()
    {
        if (TryGetComponent(out MeshRenderer rootRenderer))
        {
            rootRenderer.enabled = false;
            DestroyImmediate(rootRenderer);
        }

        if (TryGetComponent(out MeshFilter rootFilter))
            DestroyImmediate(rootFilter);
    }
}

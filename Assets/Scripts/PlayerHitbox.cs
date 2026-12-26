using UnityEngine;

/// <summary>
/// Hitbox de combate siempre activa. Independiente del CharacterController
/// (el CC remoto se desactiva online). Trigger: no empuja ni bloquea el motor.
/// </summary>
[DisallowMultipleComponent]
public class PlayerHitbox : MonoBehaviour
{
    const string HitboxName = "Hitbox";

    CapsuleCollider capsule;
    PlayerStance stance;

    public CapsuleCollider Capsule => capsule;

    void Awake()
    {
        TryGetComponent(out stance);
        EnsureCapsule();
        SyncSize();
    }

    void OnEnable()
    {
        EnsureCapsule();
        SyncSize();
    }

    void LateUpdate()
    {
        SyncSize();
    }

    public void EnsureCapsule()
    {
        if (capsule != null)
            return;

        Transform child = transform.Find(HitboxName);
        GameObject hitboxGo;
        if (child == null)
        {
            hitboxGo = new GameObject(HitboxName);
            hitboxGo.transform.SetParent(transform, false);
            hitboxGo.transform.localPosition = Vector3.zero;
            hitboxGo.transform.localRotation = Quaternion.identity;
            hitboxGo.layer = gameObject.layer;
        }
        else
        {
            hitboxGo = child.gameObject;
        }

        if (!hitboxGo.TryGetComponent(out capsule))
            capsule = hitboxGo.AddComponent<CapsuleCollider>();

        capsule.isTrigger = true;
        capsule.direction = 1;
        capsule.enabled = true;
    }

    public void SyncSize()
    {
        if (capsule == null)
            EnsureCapsule();
        if (capsule == null)
            return;

        float height = PlayerBodyMetrics.CapsuleHeight;
        float radius = PlayerBodyMetrics.CapsuleRadius;
        Vector3 center = PlayerBodyMetrics.CapsuleCenter;

        if (stance == null)
            TryGetComponent(out stance);

        if (stance != null && TryGetComponent(out CharacterController controller))
        {
            height = controller.height;
            radius = controller.radius;
            center = controller.center;
        }

        capsule.height = Mathf.Max(height, radius * 2f);
        capsule.radius = radius;
        capsule.center = center;
        capsule.enabled = true;
    }
}

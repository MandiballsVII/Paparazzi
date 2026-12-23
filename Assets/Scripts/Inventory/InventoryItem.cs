using UnityEngine;

/// <summary>
/// Objeto de inventario: mismo agarre que un prop de mundo, usable y sin colisión en mano.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(HoldItemInfo))]
public class InventoryItem : MonoBehaviour
{
    Collider[] colliders;
    bool held;

    public bool IsHeld => held;

    protected virtual void Awake()
    {
        CacheColliders();
    }

    public virtual void Use()
    {
    }

    public virtual void NotifyDropped()
    {
    }

    public void SetHeld(bool value)
    {
        if (held == value)
            return;

        held = value;
        SetCollidersEnabled(!held);
        if (!held)
            NotifyDropped();
    }

    void CacheColliders()
    {
        colliders = GetComponentsInChildren<Collider>(true);
    }

    void SetCollidersEnabled(bool enabled)
    {
        if (colliders == null || colliders.Length == 0)
            CacheColliders();

        for (int i = 0; i < colliders.Length; i++)
        {
            if (colliders[i] != null)
                colliders[i].enabled = enabled;
        }
    }
}

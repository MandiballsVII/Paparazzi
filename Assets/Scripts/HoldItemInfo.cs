using UnityEngine;

public enum HoldItemCategory
{
    /// <summary>Props de casa / mundo: masa, multi-carry, ralentizan.</summary>
    WorldProp = 0,

    /// <summary>Herramientas de inventario en mano: sin peso ni multi-carry.</summary>
    InventoryTool = 1
}

/// <summary>
/// Clasifica lo que se puede llevar en las manos (casa vs inventario futuro).
/// </summary>
[DisallowMultipleComponent]
public class HoldItemInfo : MonoBehaviour
{
    [SerializeField]
    HoldItemCategory category = HoldItemCategory.WorldProp;

    public HoldItemCategory Category => category;

    public bool AppliesCarrySlowdown => category == HoldItemCategory.WorldProp;

    public bool AllowsMultiCarry => category == HoldItemCategory.WorldProp;

    public bool CanStoreInInventory => category == HoldItemCategory.InventoryTool;

    public static bool AppliesCarrySlowdownFor(Rigidbody body)
    {
        if (body == null)
            return false;
        if (body.TryGetComponent(out HoldItemInfo info))
            return info.AppliesCarrySlowdown;
        // Sin componente: asumir prop de mundo (prefabs viejos).
        return true;
    }

    public static bool IsInventoryTool(Rigidbody body)
    {
        return body != null
               && body.TryGetComponent(out HoldItemInfo info)
               && info.CanStoreInInventory;
    }

    /// <summary>
    /// Props de mundo (o sin info): soltar al pausar. InventoryTool: mantener en mano.
    /// </summary>
    public static bool ShouldDropOnPause(Rigidbody body)
    {
        if (body == null)
            return false;
        if (body.TryGetComponent(out HoldItemInfo info))
            return info.Category != HoldItemCategory.InventoryTool;
        return true;
    }
}

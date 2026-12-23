using UnityEngine;

/// <summary>
/// Paraguas: cerrado/abierto. Abierto en mano limita la velocidad de caída.
/// </summary>
public class UmbrellaItem : InventoryItem
{
    [SerializeField]
    [Min(0.1f)]
    [Tooltip("Velocidad máxima de bajada con el paraguas abierto (m/s).")]
    float openFallSpeed = 2.5f;

    bool isOpen;

    public bool IsOpen => isOpen;
    public float OpenFallSpeed => openFallSpeed;

    public override void Use()
    {
        SetOpen(!isOpen);
    }

    public void SetOpen(bool open)
    {
        if (isOpen == open)
            return;

        isOpen = open;
        Debug.Log(isOpen ? "Paraguas abierto" : "Paraguas cerrado");
    }

    public override void NotifyDropped()
    {
        SetOpen(false);
    }
}

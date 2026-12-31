using UnityEngine;

/// <summary>
/// Chili picante: consumible de un uso. Duración y daño se serializan aquí.
/// </summary>
public class ChiliItem : InventoryItem
{
    [SerializeField]
    [Min(0.1f)]
    [Tooltip("Segundos de sprint forzado tras comerlo.")]
    float durationSeconds = 10f;

    [SerializeField]
    [Min(0f)]
    [Tooltip("Daño al terminar el efecto de este chili.")]
    float endDamage = 10f;

    bool consumed;

    public float DurationSeconds => durationSeconds;
    public float EndDamage => endDamage;
    public bool IsConsumed => consumed;

    public bool TryEat(GameObject eater)
    {
        if (consumed || eater == null)
            return false;

        if (eater.TryGetComponent(out PlayerHealth health) && health.IsDead)
            return false;

        if (!eater.TryGetComponent(out PlayerChiliEffect effect))
            effect = eater.AddComponent<PlayerChiliEffect>();

        consumed = true;
        effect.Apply(durationSeconds, endDamage);
        return true;
    }

    public override void Use()
    {
        // El consumo real lo dispara PlayerGrab con el portador.
    }
}

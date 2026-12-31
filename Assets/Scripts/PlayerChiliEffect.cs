using FishNet;
using FishNet.Object;
using UnityEngine;

/// <summary>
/// Efecto del chili: sprint forzado, sin stamina, inmune a slows/stops.
/// El temporizador corre también en pausa. Otro chili reinicia y sustituye el daño.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(-50)]
public class PlayerChiliEffect : MonoBehaviour
{
    [SerializeField]
    [Min(0.2f)]
    [Tooltip("Radio máximo para buscar un hueco donde levantarse.")]
    float standSearchRadius = 2.5f;

    [SerializeField]
    [Min(0.05f)]
    float standSearchStep = 0.2f;

    PlayerHealth health;
    PlayerStance stance;
    PlayerMovement movement;
    PlayerGrab grab;
    float remaining;
    float pendingDamage;
    bool active;

    public bool IsActive => active;
    public float Remaining => remaining;
    public float PendingDamage => pendingDamage;

    public static bool IsActiveOn(Component component)
    {
        return component != null
               && component.TryGetComponent(out PlayerChiliEffect effect)
               && effect.active;
    }

    void Awake()
    {
        CacheRefs();
    }

    void OnEnable()
    {
        CacheRefs();
        if (health != null)
            health.Died += OnDied;
    }

    void OnDisable()
    {
        if (health != null)
            health.Died -= OnDied;
    }

    void Update()
    {
        if (!active)
            return;

        CacheRefs();
        if (health != null && health.IsDead)
        {
            CancelWithoutDamage();
            return;
        }

        remaining -= Time.deltaTime;
        TryForceStand();

        if (remaining > 0f)
            return;

        float damage = pendingDamage;
        CancelWithoutDamage();
        ApplyEndDamage(damage);
    }

    public void Apply(float durationSeconds, float endDamage)
    {
        CacheRefs();
        if (health != null && health.IsDead)
            return;

        pendingDamage = Mathf.Max(0f, endDamage);
        remaining = Mathf.Max(0.1f, durationSeconds);
        active = true;

        if (grab == null)
            TryGetComponent(out grab);
        if (grab != null)
            grab.DropWorldPropIfHolding();

        TryForceStand();
    }

    public void CancelWithoutDamage()
    {
        active = false;
        remaining = 0f;
        pendingDamage = 0f;
    }

    void TryForceStand()
    {
        if (stance == null)
            TryGetComponent(out stance);
        if (stance == null || !stance.IsCrouching)
            return;

        if (movement == null)
            TryGetComponent(out movement);
        // Solo el motor local/dueño reubica; remotos replican stance/posición.
        if (movement != null && (!movement.enabled || !movement.MotorActive))
            return;

        bool stood = stance.TryForceStand(standSearchRadius, standSearchStep);
        if (!stood)
            return;

        if (movement == null)
            TryGetComponent(out movement);
        movement?.NotifyCrouchChanged(false);
    }

    void ApplyEndDamage(float damage)
    {
        if (damage <= 0f || health == null || health.IsDead)
            return;

        if (TryGetComponent(out NetworkObject nob) && nob != null && nob.IsSpawned)
        {
            // Daño autoritativo en servidor/host. El dueño cliente espera el SyncVar.
            if (InstanceFinder.IsServerStarted)
                health.TakeDamage(damage);
            return;
        }

        health.TakeDamage(damage);
    }

    void OnDied()
    {
        CancelWithoutDamage();
    }

    void CacheRefs()
    {
        if (health == null)
            TryGetComponent(out health);
        if (stance == null)
            TryGetComponent(out stance);
        if (movement == null)
            TryGetComponent(out movement);
        if (grab == null)
            TryGetComponent(out grab);
    }
}

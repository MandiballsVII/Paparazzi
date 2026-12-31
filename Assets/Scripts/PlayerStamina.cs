using System;
using UnityEngine;

/// <summary>
/// Stamina 0–max. Se gasta al sprintar y se recarga al dejar de correr.
/// Al llegar a 0 entra en agotado: bloquea sprint, retrasa la recarga y exige un umbral.
/// </summary>
[DisallowMultipleComponent]
public class PlayerStamina : MonoBehaviour
{
    [SerializeField] float maxStamina = 100f;
    [SerializeField]
    [Min(0f)]
    [Tooltip("Stamina gastada por segundo mientras se corre.")]
    float sprintDrainPerSecond = 20f;
    [SerializeField]
    [Min(0f)]
    [Tooltip("Stamina recuperada por segundo al no correr.")]
    float regenPerSecond = 15f;
    [SerializeField]
    [Min(0f)]
    [Tooltip("Segundos sin recargar tras llegar a 0.")]
    float exhaustedRegenDelay = 2f;
    [SerializeField]
    [Min(0f)]
    [Tooltip("Stamina mínima para volver a sprintar tras agotarse.")]
    float sprintResumeThreshold = 20f;

    PlayerHealth health;
    PlayerPauseMenu pauseMenu;
    float current;
    bool sprintingThisFrame;
    bool exhausted;
    float regenDelayRemaining;

    public float Current => current;
    public float Max => maxStamina;
    public bool CanSprint => !exhausted && current > 0.01f;
    public bool IsExhausted => exhausted;

    public event Action<float, float> StaminaChanged;

    void Awake()
    {
        TryGetComponent(out health);
        TryGetComponent(out pauseMenu);
        current = maxStamina;
    }

    void OnEnable()
    {
        if (health == null)
            TryGetComponent(out health);
        if (health != null)
            health.Died += OnDied;

        StaminaChanged?.Invoke(current, maxStamina);
    }

    void OnDisable()
    {
        if (health != null)
            health.Died -= OnDied;
    }

    void Start()
    {
        StaminaChanged?.Invoke(current, maxStamina);
    }

    void Update()
    {
        if (health == null)
            TryGetComponent(out health);

        if (health != null && health.IsDead)
        {
            Refill();
            sprintingThisFrame = false;
            return;
        }

        if (pauseMenu == null)
            TryGetComponent(out pauseMenu);

        if (pauseMenu != null && pauseMenu.IsOpen)
        {
            TickRegen(Time.deltaTime);
            sprintingThisFrame = false;
        }
    }

    void LateUpdate()
    {
        if (health != null && health.IsDead)
            return;
        if (pauseMenu != null && pauseMenu.IsOpen)
            return;

        if (sprintingThisFrame)
            Drain(Time.deltaTime);
        else
            TickRegen(Time.deltaTime);

        sprintingThisFrame = false;
    }

    public void SetSprinting(bool sprinting)
    {
        sprintingThisFrame = sprinting && CanSprint;
    }

    public void Refill()
    {
        exhausted = false;
        regenDelayRemaining = 0f;
        SetCurrent(maxStamina);
    }

    void Drain(float dt)
    {
        SetCurrent(current - sprintDrainPerSecond * dt);
        if (current <= 0.01f)
            EnterExhausted();
    }

    void TickRegen(float dt)
    {
        if (exhausted && regenDelayRemaining > 0f)
        {
            regenDelayRemaining = Mathf.Max(0f, regenDelayRemaining - dt);
            return;
        }

        SetCurrent(current + regenPerSecond * dt);
        if (exhausted && current >= sprintResumeThreshold)
            exhausted = false;
    }

    void EnterExhausted()
    {
        exhausted = true;
        regenDelayRemaining = exhaustedRegenDelay;
        SetCurrent(0f);
    }

    void SetCurrent(float value)
    {
        float next = Mathf.Clamp(value, 0f, maxStamina);
        if (Mathf.Approximately(next, current))
            return;

        current = next;
        StaminaChanged?.Invoke(current, maxStamina);
    }

    void OnDied()
    {
        Refill();
    }
}

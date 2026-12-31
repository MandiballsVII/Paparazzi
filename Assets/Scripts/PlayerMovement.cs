using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Motor de movimiento compartido (local, Gym y online).
/// Online: NetworkPlayerController activa/desactiva y engancha soft-push / crouch sync.
/// </summary>
[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(PlayerInput))]
[DisallowMultipleComponent]
public class PlayerMovement : MonoBehaviour
{
    [SerializeField] float walkSpeed = 3f;
    [SerializeField] float sprintSpeed = 6f;
    [SerializeField] float jumpHeight = 1.2f;
    [SerializeField] float gravity = -50f;
    [SerializeField] float mouseSensitivity = 0.12f;
    [SerializeField] float stickSensitivity = 120f;
    [SerializeField] float pushForce = 80f;
    [SerializeField] float maxPushMass = 8f;
    [SerializeField] float maxSoftPushSpeed = 3f;
    [SerializeField] float playerSeparateSpeed = 3.5f;

    [Header("Steep Slope Slide")]
    [SerializeField] float slideAcceleration = 25f;
    [SerializeField] float maxSlideSpeed = 10f;
    [SerializeField] float slideFriction = 8f;
    [SerializeField]
    [Min(0.05f)]
    [Tooltip("Longitud del Raycast de suelo (desde el origen elevado). Ajústalo con los gizmos.")]
    float groundProbeDistance = 0.55f;
    [SerializeField]
    [Min(0.05f)]
    [Tooltip("Separación horizontal de los probes laterales respecto al centro (cápsula).")]
    float groundProbeSpread = 0.2f;
    [SerializeField]
    [Tooltip("Excluye risers/paredes (normal.y≈0). Solo rampas reales resbalan.")]
    float minSlideNormalY = 0.25f;
    [SerializeField]
    [Tooltip("Probes de suelo steep mínimos para activar slide.")]
    int minSteepProbes = 1;
    [SerializeField]
    [Tooltip("Frames seguidos en steep antes de activar el slide.")]
    int steepEnterFrames = 5;
    [SerializeField]
    [Tooltip("Frames seguidos sin steep antes de soltar el slide (evita cortes por miss de ray).")]
    int steepExitFrames = 4;
    [SerializeField]
    [Min(0.05f)]
    [Tooltip("Alcance horizontal del chequeo stair-vs-ramp (desde el borde de la cápsula).")]
    float stairProbeDistance = 0.35f;
    [SerializeField]
    [Min(0f)]
    [Tooltip("Tras dejar un peldaño, bloquea steep este tiempo (anti-atasco en la cresta).")]
    float stairCrestGrace = 0.2f;
    [SerializeField]
    [Min(0f)]
    [Tooltip("Velocidad de assist vertical al subir peldaños (0 = solo stepOffset del CC).")]
    float stairAssistSpeed = 7f;
    [SerializeField]
    [Tooltip("Dibuja probes de suelo y stair en la Scene view (Gizmos ON).")]
    bool drawGroundProbeGizmos = true;

    [SerializeField] Transform cameraPivot;

    CharacterController controller;
    PlayerInput playerInput;
    PlayerPauseMenu pauseMenu;
    PlayerStance stance;
    PlayerHealth health;
    PlayerStamina stamina;
    PlayerGrab grab;
    PlayerChiliEffect chili;
    InputAction moveAction;
    InputAction lookAction;
    InputAction jumpAction;
    InputAction sprintAction;
    InputAction crouchAction;
    InputAction crouchToggleAction;

    Vector3 velocity;
    Vector3 slideVelocity;
    Vector3 lastGroundNormal = Vector3.up;
    Vector3 confirmedSteepNormal = Vector3.up;
    int steepEnterStreak;
    int steepExitStreak;
    bool slideActive;
    bool climbableStepAhead;
    float steepSuppressUntil;
    Vector3 stairProbeOrigin;
    Vector3 stairProbeEnd;
    Vector3 stairTopProbeOrigin;
    Vector3 stairTopHitPoint;
    bool stairProbeHit;
    bool stairTopHit;
    readonly Vector3[] groundProbeOrigins = new Vector3[5];
    float yaw;
    float pitch;
    bool jumpQueued;
    bool crouchToggleLatched;
    bool motorActive = true;
    bool moveLocked;
    bool rodPulling;
    bool rodPullBeginBlocked;
    Vector3 rodPullTarget;
    Transform rodPullFollow;
    float rodPullSpeed = 12f;
    float rodPullArrive = 0.7f;
    Vector3 lastRodPullVelocity;
    bool rodAttractSlow;
    float rodAttractMultiplier = 0.5f;
    Vector3 knockbackVelocity;
    [SerializeField] float knockbackDecay = 8f;
    float knockbackDecayOverride = -1f;

    public Camera PlayerCamera { get; private set; }

    /// <summary>Si está asignado, el soft-push de props lo gestiona la capa de red.</summary>
    public Action<Rigidbody, Vector3> SoftPushHandler { get; set; }

    public event Action<bool> CrouchChanged;

    public void NotifyCrouchChanged(bool crouching)
    {
        CrouchChanged?.Invoke(crouching);
    }

    public bool MotorActive
    {
        get => motorActive;
        set => motorActive = value;
    }

    /// <summary>Latch sin lift: bloquea WASD/salto; la mirada sigue libre.</summary>
    public bool MoveLocked
    {
        get => moveLocked;
        set => moveLocked = value;
    }

    public bool IsRodPulling => rodPulling;

    public void BeginRodPull(Vector3 target, Transform follow, float speed, float arriveDistance)
    {
        if (rodPullBeginBlocked)
            return;

        rodPulling = true;
        rodPullTarget = target;
        rodPullFollow = follow;
        rodPullSpeed = Mathf.Max(0.1f, speed);
        rodPullArrive = Mathf.Max(0.15f, arriveDistance);
        jumpQueued = false;
    }

    public void ClearRodPullBlock()
    {
        rodPullBeginBlocked = false;
    }

    public void EndRodPull()
    {
        EndRodPull(false, 0f, knockbackDecay);
    }

    public void EndRodPull(bool keepInertia, float inertiaScale, float inertiaDecay)
    {
        if (keepInertia && rodPulling && lastRodPullVelocity.sqrMagnitude > 0.0001f)
        {
            // XZ e Y van al knockback: la Y se mueve y frena igual que el horizontal.
            knockbackVelocity += lastRodPullVelocity * Mathf.Max(0f, inertiaScale);
            knockbackDecayOverride = Mathf.Max(0.1f, inertiaDecay);
            velocity.y = 0f;
        }

        rodPulling = false;
        rodPullFollow = null;
        lastRodPullVelocity = Vector3.zero;
        // Evita que un TargetRodPull tardío reactive el tirón y duplique la inercia.
        rodPullBeginBlocked = true;
    }

    public void SetRodAttractSlow(bool enabled, float multiplier)
    {
        rodAttractSlow = enabled;
        rodAttractMultiplier = Mathf.Clamp(multiplier, 0.05f, 1f);
    }

    public void ApplyKnockback(Vector3 velocity)
    {
        knockbackVelocity += velocity;
        if (velocity.y > 0f)
            this.velocity.y = Mathf.Max(this.velocity.y, velocity.y);
        else if (velocity.y < 0f)
            this.velocity.y = Mathf.Min(this.velocity.y, velocity.y);
    }

    public void Initialize(Transform pivot, Camera camera)
    {
        cameraPivot = pivot;
        PlayerCamera = camera;
        yaw = transform.eulerAngles.y;

        if (!TryGetComponent(out stance))
            stance = gameObject.AddComponent<PlayerStance>();
        stance.Initialize(pivot);

        RebindActions();
    }

    /// <summary>Tras cambiar el InputActionAsset del PlayerInput.</summary>
    public void RebindActions()
    {
        if (playerInput == null)
            playerInput = GetComponent<PlayerInput>();
        UnbindJump();
        BindActionsFromPlayerInput();
    }

    void Awake()
    {
        controller = GetComponent<CharacterController>();
        playerInput = GetComponent<PlayerInput>();
        TryGetComponent(out pauseMenu);
        TryGetComponent(out stance);
        TryGetComponent(out health);
        TryGetComponent(out stamina);
        TryGetComponent(out grab);

        if (cameraPivot == null)
        {
            Transform found = transform.Find("CameraPivot");
            if (found != null)
                cameraPivot = found;
        }
    }

    void OnEnable()
    {
        BindActionsFromPlayerInput();
    }

    void OnDisable()
    {
        UnbindJump();
    }

    void BindActionsFromPlayerInput()
    {
        if (playerInput == null)
            playerInput = GetComponent<PlayerInput>();
        if (playerInput == null || playerInput.actions == null)
            return;

        var actions = playerInput.actions;
        moveAction = actions["Move"];
        lookAction = actions["Look"];
        jumpAction = actions["Jump"];
        sprintAction = actions["Sprint"];
        crouchAction = actions["Crouch"];
        crouchToggleAction = actions.FindAction("CrouchToggle", false);
        if (jumpAction != null)
            jumpAction.performed += OnJump;
    }

    void UnbindJump()
    {
        if (jumpAction != null)
            jumpAction.performed -= OnJump;
    }

    void OnJump(InputAction.CallbackContext context)
    {
        jumpQueued = true;
    }

    void Update()
    {
        if (!motorActive)
            return;

        if (pauseMenu == null)
            TryGetComponent(out pauseMenu);
        if (health == null)
            TryGetComponent(out health);
        if (stamina == null)
            TryGetComponent(out stamina);

        if (health != null && health.IsDead)
        {
            crouchToggleLatched = false;
            return;
        }

        if (pauseMenu != null && pauseMenu.IsOpen)
        {
            jumpQueued = false;
            if (rodPulling)
                ApplyRodPullMove();
            else
                ApplyPausedKnockback();
            return;
        }

        Look();
        if (rodPulling)
        {
            jumpQueued = false;
            ApplyRodPullMove();
            return;
        }

        UpdateCrouch();
        if (moveLocked)
        {
            jumpQueued = false;
            // Latch: sin input, pero sí resbalar en cuestas imposibles.
            Move(allowInput: false);
            return;
        }

        Move(allowInput: true);
        SeparateFromPlayers();
    }

    void UpdateCrouch()
    {
        if (stance == null)
            TryGetComponent(out stance);
        if (stance == null)
            return;

        if (chili == null)
            TryGetComponent(out chili);
        bool chiliActive = chili != null && chili.IsActive;

        if (crouchToggleAction != null && crouchToggleAction.WasPressedThisFrame())
            crouchToggleLatched = !crouchToggleLatched;

        bool holdCrouch = crouchAction != null && crouchAction.IsPressed();
        bool wantCrouch = !chiliActive && (holdCrouch || crouchToggleLatched);
        if (chiliActive)
            crouchToggleLatched = false;
        bool before = stance.IsCrouching;
        stance.SetCrouching(wantCrouch);

        // Techo: no pudo levantarse → mantener latch de toggle.
        if (!chiliActive && !wantCrouch && stance.IsCrouching)
            crouchToggleLatched = true;

        if (stance.IsCrouching != before)
            CrouchChanged?.Invoke(stance.IsCrouching);
    }

    void Look()
    {
        if (cameraPivot == null || lookAction == null)
            return;

        Vector2 look = lookAction.ReadValue<Vector2>();
        bool usingMouse = playerInput != null
                          && (playerInput.currentControlScheme == "Keyboard&Mouse"
                              || playerInput.currentControlScheme == null);
        float scale = usingMouse ? mouseSensitivity : stickSensitivity * Time.deltaTime;

        yaw += look.x * scale;
        pitch -= look.y * scale;
        pitch = Mathf.Clamp(pitch, -85f, 85f);

        transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        cameraPivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
    }

    void ApplyRodPullMove()
    {
        if (controller == null || !controller.enabled)
            return;

        Vector3 target = rodPullFollow != null
            ? rodPullFollow.position + rodPullFollow.forward * 1.1f
            : rodPullTarget;
        if (rodPullFollow != null)
            target.y = rodPullFollow.position.y;

        Vector3 toTarget = target - transform.position;
        float dist = toTarget.magnitude;
        if (dist <= rodPullArrive)
            return;

        float dt = Time.deltaTime;
        Vector3 step = toTarget.normalized * Mathf.Min(rodPullSpeed * dt, dist - rodPullArrive);
        lastRodPullVelocity = dt > 0.0001f ? step / dt : toTarget.normalized * rodPullSpeed;
        controller.Move(step);
    }

    void ApplyPausedKnockback()
    {
        if (controller == null || !controller.enabled)
            return;

        float dt = Time.deltaTime;
        bool grounded = controller.isGrounded;
        bool rodVerticalCoast = IsRodCancelVerticalCoast();
        Vector3 knock = knockbackVelocity;
        if (!rodVerticalCoast)
            knock.y = 0f;
        if (knock.sqrMagnitude > 0.0001f)
            controller.Move(knock * dt);

        DecayKnockback(dt);

        if (rodVerticalCoast)
        {
            velocity.y = 0f;
            return;
        }

        if (grounded && velocity.y < 0f)
            velocity.y = -2f;

        velocity.y += gravity * dt;
        controller.Move(velocity * dt);
    }

    void Move(bool allowInput)
    {
        if (controller == null)
            return;
        if (allowInput && (moveAction == null || sprintAction == null))
            return;

        float dt = Time.deltaTime;
        bool grounded = controller.isGrounded;

        Vector3 wish = Vector3.zero;
        float speed = 0f;
        bool crouching = stance != null && stance.IsCrouching;

        if (allowInput)
        {
            Vector2 input = moveAction.ReadValue<Vector2>();
            wish = transform.right * input.x + transform.forward * input.y;
            if (wish.sqrMagnitude > 1f)
                wish.Normalize();

            if (grab == null)
                TryGetComponent(out grab);

            if (chili == null)
                TryGetComponent(out chili);
            bool chiliActive = chili != null && chili.IsActive;

            bool encumbered = grab != null && grab.IsEncumbered;
            bool umbrellaGliding = IsUmbrellaGliding(grounded);
            bool penalized = !chiliActive && (crouching || encumbered || rodAttractSlow);
            bool canSprint = !penalized && !umbrellaGliding;
            if (!chiliActive && stamina != null && !stamina.CanSprint)
                canSprint = false;

            bool moving = wish.sqrMagnitude > 0.0001f;
            bool sprinting = chiliActive
                ? moving
                : canSprint && sprintAction.IsPressed() && moving;
            speed = sprinting ? sprintSpeed : walkSpeed;
            if (stamina != null)
                stamina.SetSprinting(!chiliActive && sprinting);
            if (!chiliActive && (crouching || encumbered))
            {
                float mult = stance != null ? stance.CrouchMoveMultiplier : 0.5f;
                speed *= mult;
            }
            else if (!chiliActive && rodAttractSlow)
                speed *= rodAttractMultiplier;
        }

        // Stair check usa wish (o forward). Debe ir antes de anular el movimiento.
        bool onSteep = UpdateSteepSlideState(wish, out Vector3 groundNormal);

        if (grounded && velocity.y < 0f && !onSteep && !climbableStepAhead)
            velocity.y = -2f;

        // Rampa imposible: no trepar. Escalón trepable / gracia de cresta no llegan aquí como onSteep.
        if (onSteep)
            wish = Vector3.zero;

        UpdateSlideVelocity(onSteep, groundNormal, dt);

        // Assist vertical: subida de peldaño más continua que el snap del stepOffset.
        float stairUp = 0f;
        if (climbableStepAhead && wish.sqrMagnitude > 0.0001f && stairAssistSpeed > 0f && stairTopHit)
            stairUp = ComputeStairAssistUp(dt);

        bool rodVerticalCoast = IsRodCancelVerticalCoast();
        Vector3 knockHorizontal = new Vector3(knockbackVelocity.x, 0f, knockbackVelocity.z);
        Vector3 horizontal = wish * speed + slideVelocity + knockHorizontal;
        float knockUp = rodVerticalCoast ? knockbackVelocity.y * dt : 0f;
        if (horizontal.sqrMagnitude > 0.0001f || stairUp > 0f || Mathf.Abs(knockUp) > 0.0001f)
            controller.Move((horizontal * dt) + Vector3.up * (stairUp + knockUp));

        DecayKnockback(dt);

        if (rodVerticalCoast)
        {
            jumpQueued = false;
            velocity.y = 0f;
            return;
        }

        if (jumpQueued && grounded && !crouching && !onSteep && allowInput)
            velocity.y = Mathf.Sqrt(jumpHeight * -2f * gravity);

        jumpQueued = false;
        if (stairUp > 0f && velocity.y < 0f)
            velocity.y = 0f;
        velocity.y += gravity * dt;
        ApplyUmbrellaFallSlow(grounded);
        controller.Move(velocity * dt);
    }

    bool IsRodCancelVerticalCoast()
    {
        return knockbackDecayOverride > 0f && Mathf.Abs(knockbackVelocity.y) > 0.01f;
    }

    void DecayKnockback(float dt)
    {
        float decay = knockbackDecayOverride > 0f ? knockbackDecayOverride : knockbackDecay;
        knockbackVelocity = Vector3.MoveTowards(
            knockbackVelocity,
            Vector3.zero,
            decay * dt);
        if (knockbackVelocity.sqrMagnitude <= 0.0001f)
            knockbackDecayOverride = -1f;
    }

    void ApplyUmbrellaFallSlow(bool grounded)
    {
        if (grounded || velocity.y >= 0f)
            return;
        if (!TryGetOpenHeldUmbrella(out UmbrellaItem umbrella))
            return;

        velocity.y = Mathf.Max(velocity.y, -umbrella.OpenFallSpeed);
    }

    bool IsUmbrellaGliding(bool grounded)
    {
        return !grounded && TryGetOpenHeldUmbrella(out _);
    }

    bool TryGetOpenHeldUmbrella(out UmbrellaItem umbrella)
    {
        umbrella = null;
        if (grab == null)
            TryGetComponent(out grab);
        return grab != null
               && grab.TryGetHeldUmbrella(out umbrella)
               && umbrella.IsOpen;
    }

    float ComputeStairAssistUp(float dt)
    {
        Vector3 worldCenter = transform.TransformPoint(controller.center);
        float feetY = worldCenter.y - controller.height * 0.5f;
        float targetY = stairTopHitPoint.y;
        float delta = targetY - feetY;
        if (delta <= 0.01f)
            return 0f;

        return Mathf.Min(delta, stairAssistSpeed * dt);
    }

    void UpdateSlideVelocity(bool onSteep, Vector3 groundNormal, float dt)
    {
        if (onSteep)
        {
            Vector3 slideDir = Vector3.ProjectOnPlane(Vector3.down, groundNormal);
            if (slideDir.sqrMagnitude < 0.0001f)
            {
                slideVelocity = Vector3.zero;
                return;
            }

            slideDir.Normalize();
            slideVelocity += slideDir * slideAcceleration * dt;
            float mag = slideVelocity.magnitude;
            if (mag > maxSlideSpeed)
                slideVelocity *= maxSlideSpeed / mag;
            return;
        }

        // Cortar al instante: el Lerp pelea con Step Offset en escaleras.
        slideVelocity = Vector3.zero;
    }

    /// <summary>
    /// Suelo steep + veto stair-vs-ramp + gracia de cresta + histéresis asimétrica.
    /// </summary>
    bool UpdateSteepSlideState(Vector3 moveDir, out Vector3 groundNormal)
    {
        groundNormal = confirmedSteepNormal;
        climbableStepAhead = TryHasClimbableStepAhead(moveDir);

        // Peldaño trepable: cortar slide y renovar gracia (anti-atasco al llegar arriba).
        if (climbableStepAhead)
        {
            if (stairCrestGrace > 0f)
                steepSuppressUntil = Time.time + stairCrestGrace;
            ClearSlideState();
            return false;
        }

        // Tras el último peldaño: no dejar que un borde active steep / anule wish.
        if (Time.time < steepSuppressUntil)
        {
            ClearSlideState();
            return false;
        }

        bool rawSteep = TrySampleGroundSteep(out Vector3 sampledNormal);

        if (rawSteep)
        {
            steepEnterStreak++;
            steepExitStreak = 0;
            confirmedSteepNormal = sampledNormal;
            lastGroundNormal = sampledNormal;
            if (!slideActive && steepEnterStreak >= Mathf.Max(1, steepEnterFrames))
                slideActive = true;
        }
        else
        {
            steepEnterStreak = 0;
            if (slideActive)
            {
                steepExitStreak++;
                if (steepExitStreak >= Mathf.Max(1, steepExitFrames))
                    slideActive = false;
            }
            else
            {
                steepExitStreak = 0;
            }
        }

        if (slideActive)
            groundNormal = confirmedSteepNormal;

        return slideActive;
    }

    void ClearSlideState()
    {
        steepEnterStreak = 0;
        steepExitStreak = 0;
        slideActive = false;
        slideVelocity = Vector3.zero;
    }

    /// <summary>
    /// Riser delante + huella caminable a altura ≤ stepOffset → escalón, no cuesta.
    /// </summary>
    bool TryHasClimbableStepAhead(Vector3 moveDir)
    {
        stairProbeHit = false;
        stairTopHit = false;
        climbableStepAhead = false;

        if (controller == null && !TryGetComponent(out controller))
            return false;

        Vector3 dir = moveDir;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f)
            dir = transform.forward;
        dir.Normalize();

        Vector3 worldCenter = transform.TransformPoint(controller.center);
        float feetY = worldCenter.y - controller.height * 0.5f;
        float stepOffset = Mathf.Max(0.05f, controller.stepOffset);

        // Cast a media altura de peldaño: distingue riser de rampa continua.
        float probeY = feetY + Mathf.Clamp(stepOffset * 0.5f, 0.08f, stepOffset);
        float castRadius = Mathf.Max(0.04f, controller.radius * 0.35f);
        float castDist = controller.radius + Mathf.Max(0.05f, stairProbeDistance);
        stairProbeOrigin = new Vector3(worldCenter.x, probeY, worldCenter.z);
        stairProbeEnd = stairProbeOrigin + dir * castDist;

        if (!Physics.SphereCast(
                stairProbeOrigin,
                castRadius,
                dir,
                out RaycastHit wallHit,
                castDist,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore))
            return false;

        stairProbeHit = true;
        stairProbeEnd = wallHit.point;

        // Debe ser cara vertical (riser), no el plano de una cuesta.
        if (wallHit.normal.y >= minSlideNormalY)
            return false;

        // Punto sobre el peldaño: delante del riser y a stepOffset de altura.
        Vector3 topOrigin = wallHit.point - wallHit.normal * 0.06f;
        topOrigin.y = feetY + stepOffset + 0.05f;
        stairTopProbeOrigin = topOrigin;
        float topCast = stepOffset + 0.15f;

        if (!Physics.Raycast(
                topOrigin,
                Vector3.down,
                out RaycastHit topHit,
                topCast,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore))
            return false;

        stairTopHit = true;
        stairTopHitPoint = topHit.point;

        if (topHit.normal.y < minSlideNormalY)
            return false;
        if (IsSteepSlideSurface(topHit.normal))
            return false;

        float stepHeight = topHit.point.y - feetY;
        if (stepHeight <= 0.02f || stepHeight > stepOffset + 0.05f)
            return false;

        climbableStepAhead = true;
        return true;
    }

    bool TrySampleGroundSteep(out Vector3 groundNormal)
    {
        groundNormal = lastGroundNormal;
        if (!TryFillGroundProbeOrigins(out float castDistance))
            return false;

        bool anyHit = false;
        bool walkableContact = false;
        int steepProbeCount = 0;
        Vector3 walkableNormal = Vector3.up;
        Vector3 steepNormal = lastGroundNormal;
        float bestWalkableDist = float.MaxValue;
        float bestSteepDist = float.MaxValue;

        for (int i = 0; i < groundProbeOrigins.Length; i++)
        {
            if (!Physics.Raycast(
                    groundProbeOrigins[i],
                    Vector3.down,
                    out RaycastHit hit,
                    castDistance,
                    Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore))
                continue;

            anyHit = true;

            // Riser puro: lo ignora el slide; el Step Offset del CC se encarga.
            if (hit.normal.y < minSlideNormalY)
                continue;

            // Contacto esperado según la normal: el suelo plano al pie de la rampa queda fuera.
            if (hit.distance > GetContactMaxDistanceForNormal(hit.normal.y))
                continue;

            if (IsSteepSlideSurface(hit.normal))
            {
                steepProbeCount++;
                if (hit.distance < bestSteepDist)
                {
                    bestSteepDist = hit.distance;
                    steepNormal = hit.normal;
                }
            }
            else
            {
                walkableContact = true;
                if (hit.distance < bestWalkableDist)
                {
                    bestWalkableDist = hit.distance;
                    walkableNormal = hit.normal;
                }
            }
        }

        // Huella de escalón / suelo cerca veta el slide (aunque otro probe vea un borde steep).
        if (walkableContact)
        {
            groundNormal = walkableNormal;
            lastGroundNormal = walkableNormal;
            return false;
        }

        if (steepProbeCount >= Mathf.Max(1, minSteepProbes))
        {
            groundNormal = steepNormal;
            lastGroundNormal = steepNormal;
            return true;
        }

        // Todos miss y grounded (peldaño fino): no inventar steep con lastGroundNormal.
        if (!anyHit && controller.isGrounded)
            return false;

        // Bridge solo para no cortar un slide ya activo (1 frame de miss en rampa).
        if (slideActive && IsSteepSlideSurface(lastGroundNormal))
        {
            groundNormal = lastGroundNormal;
            return true;
        }

        return false;
    }

    bool TryFillGroundProbeOrigins(out float castDistance)
    {
        castDistance = Mathf.Max(0.05f, groundProbeDistance);
        if (controller == null && !TryGetComponent(out controller))
            return false;

        Vector3 worldCenter = transform.TransformPoint(controller.center);
        float half = Mathf.Max(0f, controller.height * 0.5f - controller.radius);
        Vector3 feet = worldCenter + Vector3.down * half;
        float probeOffset = Mathf.Max(0.05f, groundProbeSpread);
        Vector3 lift = Vector3.up * GroundProbeOriginLift;

        groundProbeOrigins[0] = feet + lift;
        groundProbeOrigins[1] = feet + transform.forward * probeOffset + lift;
        groundProbeOrigins[2] = feet - transform.forward * probeOffset + lift;
        groundProbeOrigins[3] = feet + transform.right * probeOffset + lift;
        groundProbeOrigins[4] = feet - transform.right * probeOffset + lift;
        return true;
    }

    const float GroundProbeOriginLift = 0.12f;

    /// <summary>
    /// Distancia máx. a la que un hit con esa normal.y cuenta como contacto bajo los pies.
    /// Planos (y≈1) exigen estar cerca; cuestas permiten más gap vertical.
    /// </summary>
    float GetContactMaxDistanceForNormal(float normalY)
    {
        float radius = controller != null ? controller.radius : 0.25f;
        float skin = controller != null ? controller.skinWidth : 0.08f;
        float gap = radius / Mathf.Max(0.2f, normalY);
        return GroundProbeOriginLift + gap + skin + 0.05f;
    }

    void OnDrawGizmos()
    {
        if (!drawGroundProbeGizmos)
            return;
        if (!TryFillGroundProbeOrigins(out float castDistance))
            return;

        for (int i = 0; i < groundProbeOrigins.Length; i++)
        {
            Vector3 origin = groundProbeOrigins[i];
            Vector3 end = origin + Vector3.down * castDistance;

            if (!Physics.Raycast(
                    origin,
                    Vector3.down,
                    out RaycastHit hitInfo,
                    castDistance,
                    Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore))
            {
                Gizmos.color = Color.red;
                Gizmos.DrawLine(origin, end);
                continue;
            }

            bool riser = hitInfo.normal.y < minSlideNormalY;
            bool inContact = !riser && hitInfo.distance <= GetContactMaxDistanceForNormal(hitInfo.normal.y);
            bool steep = !riser && IsSteepSlideSurface(hitInfo.normal);

            if (riser)
                Gizmos.color = new Color(0.6f, 0.6f, 0.6f, 0.7f);
            else if (inContact)
                Gizmos.color = steep ? Color.yellow : Color.green;
            else
                Gizmos.color = steep ? new Color(1f, 0.55f, 0f, 0.45f) : new Color(0.45f, 1f, 0.45f, 0.45f);

            Gizmos.DrawLine(origin, hitInfo.point);
            Gizmos.DrawSphere(hitInfo.point, inContact ? 0.035f : 0.02f);

            Gizmos.color = new Color(1f, 1f, 1f, 0.15f);
            Gizmos.DrawLine(hitInfo.point, end);
        }

        // Stair-vs-ramp: horizontal + top down.
        if (Application.isPlaying)
        {
            Gizmos.color = climbableStepAhead
                ? Color.cyan
                : (stairProbeHit ? new Color(1f, 0.3f, 1f, 0.9f) : new Color(0.4f, 0.4f, 0.4f, 0.5f));
            Gizmos.DrawLine(stairProbeOrigin, stairProbeEnd);
            if (stairProbeHit)
                Gizmos.DrawSphere(stairProbeEnd, 0.03f);

            if (stairTopHit)
            {
                Gizmos.color = Color.cyan;
                Gizmos.DrawLine(stairTopProbeOrigin, stairTopHitPoint);
                Gizmos.DrawSphere(stairTopHitPoint, 0.03f);
            }
            else if (stairProbeHit)
            {
                Gizmos.color = new Color(1f, 0.3f, 1f, 0.5f);
                Gizmos.DrawLine(stairTopProbeOrigin, stairTopProbeOrigin + Vector3.down * (controller != null ? controller.stepOffset + 0.15f : 0.5f));
            }
        }
    }

    bool IsSteepSlideSurface(Vector3 normal)
    {
        // Riser/pared: normal.y≈0 → no es cuesta, dejar Step Offset del CC.
        if (normal.y < minSlideNormalY)
            return false;

        float angle = Vector3.Angle(normal, Vector3.up);
        return angle > controller.slopeLimit + 0.01f;
    }

    void SeparateFromPlayers()
    {
        if (controller == null)
            return;

        float probe = controller.radius + 0.35f;
        PlayerSoftPush.SeparateFromNearbyPlayers(controller, probe, playerSeparateSpeed, Time.deltaTime);
    }

    void OnControllerColliderHit(ControllerColliderHit hit)
    {
        if (!motorActive)
            return;

        // Suelo / rampa (no riser puro). Guardar el contacto reciente para el fallback del slide.
        if (hit.normal.y >= minSlideNormalY)
            lastGroundNormal = hit.normal;

        Rigidbody body = hit.rigidbody;
        if (body == null)
            return;

        Vector3 pushDir = new Vector3(hit.moveDirection.x, 0f, hit.moveDirection.z);
        if (pushDir.sqrMagnitude < 0.0001f)
            return;

        // Online: el proxy del prop puede ser kinematic; SoftPushHandler manda ServerRpc.
        if (SoftPushHandler != null)
        {
            SoftPushHandler.Invoke(body, hit.point);
            return;
        }

        if (body.isKinematic)
            return;

        PlayerSoftPush.SoftPushDynamicBody(
            body,
            hit.point,
            pushForce,
            maxSoftPushSpeed,
            maxPushMass);
    }
}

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
    [SerializeField] Transform cameraPivot;

    CharacterController controller;
    PlayerInput playerInput;
    PlayerPauseMenu pauseMenu;
    PlayerStance stance;
    PlayerHealth health;
    PlayerGrab grab;
    InputAction moveAction;
    InputAction lookAction;
    InputAction jumpAction;
    InputAction sprintAction;
    InputAction crouchAction;
    InputAction crouchToggleAction;

    Vector3 velocity;
    float yaw;
    float pitch;
    bool jumpQueued;
    bool crouchToggleLatched;
    bool motorActive = true;
    bool moveLocked;

    public Camera PlayerCamera { get; private set; }

    /// <summary>Si está asignado, el soft-push de props lo gestiona la capa de red.</summary>
    public Action<Rigidbody, Vector3> SoftPushHandler { get; set; }

    public event Action<bool> CrouchChanged;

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

        if (health != null && health.IsDead)
        {
            crouchToggleLatched = false;
            return;
        }

        if (pauseMenu != null && pauseMenu.IsOpen)
            return;

        UpdateCrouch();
        Look();
        if (moveLocked)
        {
            jumpQueued = false;
            if (controller != null && controller.enabled && controller.isGrounded && velocity.y < 0f)
                velocity.y = -2f;
            return;
        }

        Move();
        SeparateFromPlayers();
    }

    void UpdateCrouch()
    {
        if (stance == null)
            TryGetComponent(out stance);
        if (stance == null)
            return;

        if (crouchToggleAction != null && crouchToggleAction.WasPressedThisFrame())
            crouchToggleLatched = !crouchToggleLatched;

        bool holdCrouch = crouchAction != null && crouchAction.IsPressed();
        bool wantCrouch = holdCrouch || crouchToggleLatched;
        bool before = stance.IsCrouching;
        stance.SetCrouching(wantCrouch);

        // Techo: no pudo levantarse → mantener latch de toggle.
        if (!wantCrouch && stance.IsCrouching)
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

    void Move()
    {
        if (controller == null || moveAction == null || sprintAction == null)
            return;

        bool grounded = controller.isGrounded;
        if (grounded && velocity.y < 0f)
            velocity.y = -2f;

        Vector2 input = moveAction.ReadValue<Vector2>();
        Vector3 wish = transform.right * input.x + transform.forward * input.y;
        if (wish.sqrMagnitude > 1f)
            wish.Normalize();

        if (grab == null)
            TryGetComponent(out grab);

        bool crouching = stance != null && stance.IsCrouching;
        bool encumbered = grab != null && grab.IsEncumbered;
        bool penalized = crouching || encumbered;
        float speed = (!penalized && sprintAction.IsPressed()) ? sprintSpeed : walkSpeed;
        if (penalized)
        {
            float mult = stance != null ? stance.CrouchMoveMultiplier : 0.5f;
            speed *= mult;
        }

        controller.Move(wish * speed * Time.deltaTime);

        if (jumpQueued && grounded && !crouching)
            velocity.y = Mathf.Sqrt(jumpHeight * -2f * gravity);

        jumpQueued = false;
        velocity.y += gravity * Time.deltaTime;
        controller.Move(velocity * Time.deltaTime);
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

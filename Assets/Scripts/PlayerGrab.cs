using System;
using System.Collections.Generic;
using FishNet.Object;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Agarre compartido (local, Gym y online).
/// Latch ≠ lift: puedes engancharte a un prop pesado; lift cuando haya capacidad suficiente.
/// </summary>
[RequireComponent(typeof(PlayerInput))]
[DisallowMultipleComponent]
public class PlayerGrab : MonoBehaviour
{
    [SerializeField] float grabDistance = 3f;
    [SerializeField] float holdDistance = 1.8f;
    [SerializeField]
    [Tooltip("Distancia de sujeción de herramientas de inventario (paraguas, bate, etc.).")]
    float inventoryHoldDistance = 1f;

    [Header("Mass Limits")]
    [SerializeField]
    [Tooltip("Capacidad de este player. Lift si mass <= suma de maxGrabMass de los holders.")]
    float maxGrabMass = 25f;

    [SerializeField]
    [Tooltip("No se puede empujar andando si mass > esto.")]
    float maxPushMass = 8f;

    [SerializeField]
    [Tooltip("Fuerza de empuje (ForceMode.Force). Objetos pesados aceleran menos.")]
    float pushForce = 80f;

    [SerializeField]
    [Tooltip("Impulso al lanzar (ForceMode.Impulse). Más masa = menos velocidad.")]
    float throwImpulse = 28f;

    [Header("Hold Collision")]
    [SerializeField] float maxSoftPushSpeed = 3f;

    [SerializeField]
    [Tooltip("Si el hold deseado se aleja del prop trabado más que esto, se suelta solo.")]
    float autoDropSeparation = 1f;

    [SerializeField]
    [Min(0.1f)]
    [Tooltip("Distancia máxima jugador↔prop para mantener el agarre (solo y multi). Más allá → suelta.")]
    float maxHoldReach = 2.2f;

    [Header("Multi Hold (2+ holders)")]
    [SerializeField]
    [Tooltip("Por cada holder extra, multiplica autoDropSeparation (solo multi). 0 = misma distancia que solo.")]
    float multiAutoDropSlack = 0f;

    [SerializeField]
    [Tooltip("Pitch máximo hacia abajo del hold en multi (grados). Evita desired contra el suelo.")]
    float multiHoldMaxPitchDown = 25f;

    [SerializeField]
    [Tooltip("En multi, no usar autoDropSeparation (desired↔holdPoint). Solo maxHoldReach.")]
    bool multiSkipSeparationDrop = true;

    [SerializeField]
    [Tooltip("En multi, maxHoldReach solo en horizontal (ignora dip al mirar abajo).")]
    bool multiHoldReachHorizontalOnly = true;

    [SerializeField]
    [Tooltip("Intervalo de sync de pose cuando hay NetworkHoldSyncHandler.")]
    float holdNetworkSyncInterval = 0.05f;

    [SerializeField]
    [Tooltip("Intervalo de sync del eje de rotación multi (triggers/rueda).")]
    float rotateNetworkSyncInterval = 0.05f;

    PlayerInput playerInput;
    PlayerPauseMenu pauseMenu;
    PlayerHealth health;
    Camera playerCamera;
    CharacterController controller;
    PlayerMovement movement;
    CarryableProp localCarry;
    NetworkCarryableProp networkCarry;
    InputAction grabAction;
    InputAction throwAction;
    InputAction zoomOrRotateAction;
    bool inputBound;

    Rigidbody heldBody;
    Collider heldCollider;
    bool wasKinematic;
    bool usedGravity;
    bool physicsConfiguredByUs;
    readonly List<Collider> ignoredColliders = new();
    static readonly Collider[] otherPlayerBuffer = new Collider[16];
    float nextIgnoreRefreshTime;
    float nextHoldNetworkSyncTime;
    float nextRotateNetworkSyncTime;
    bool grabActive = true;

    public float GrabDistance => grabDistance;
    public float MaxGrabMass => maxGrabMass;
    public float MaxPushMass => maxPushMass;
    public float PushForce => pushForce;
    public float SoftPushAcceleration => pushForce;
    public float MaxSoftPushSpeed => maxSoftPushSpeed;
    public bool IsHolding => heldBody != null;
    public Rigidbody HeldBody => heldBody;

    static readonly Dictionary<Rigidbody, PlayerGrab> holders = new();

    public static bool TryGetHolder(Rigidbody body, out PlayerGrab grab)
    {
        grab = null;
        return body != null && holders.TryGetValue(body, out grab) && grab != null;
    }

    /// <summary>
    /// Llevando un prop de casa (lift activo): aplica ralentización de movimiento.
    /// Inventario futuro: HoldItemInfo.InventoryTool → false.
    /// </summary>
    public bool IsEncumbered
    {
        get
        {
            if (PlayerChiliEffect.IsActiveOn(this))
                return false;
            if (heldBody == null || !IsCarryLifting())
                return false;
            return HoldItemInfo.AppliesCarrySlowdownFor(heldBody);
        }
    }

    public bool GrabActive
    {
        get => grabActive;
        set
        {
            grabActive = value;
            if (grabActive && isActiveAndEnabled)
                BindInput();
            else
                UnbindInput();
        }
    }

    public Func<RaycastHit, bool> NetworkGrabHandler { get; set; }
    public Action<Vector3> NetworkDropHandler { get; set; }
    public Action<Vector3, Quaternion> NetworkHoldSyncHandler { get; set; }
    public Action<float, float> NetworkRotateSyncHandler { get; set; }
    public Action<Rigidbody, Vector3> SoftPushDynamicHandler { get; set; }
    public Action<Vector3> NetworkUseHandler { get; set; }
    public Action NetworkRodCancelHandler { get; set; }

    public void ClearNetworkHandlers()
    {
        NetworkGrabHandler = null;
        NetworkDropHandler = null;
        NetworkHoldSyncHandler = null;
        NetworkRotateSyncHandler = null;
        SoftPushDynamicHandler = null;
        NetworkUseHandler = null;
        NetworkRodCancelHandler = null;
    }

    public void RebindActionsForPrivateAsset()
    {
        UnbindInput();
        if (grabActive && isActiveAndEnabled)
            BindInput();
    }

    public void Initialize(Camera camera)
    {
        playerCamera = camera;
        if (grabActive && isActiveAndEnabled)
            BindInput();
    }

    public Vector3 BuildThrowImpulse()
    {
        if (playerCamera == null)
            return Vector3.zero;
        return playerCamera.transform.forward * throwImpulse;
    }

    public void AttachHold(Rigidbody body, Collider col, bool configurePhysics)
    {
        if (body == null)
            return;

        if (heldBody != null && heldBody != body)
            ReleaseHold(Vector3.zero, restorePhysics: physicsConfiguredByUs);

        heldBody = body;
        RegisterHolder(body);
        heldCollider = HeldObjectHoldQuery.ResolvePrimaryCollider(body, col);
        localCarry = null;
        networkCarry = null;
        physicsConfiguredByUs = false;
        body.TryGetComponent(out networkCarry);

        if (configurePhysics && body.TryGetComponent(out CarryableProp carry))
        {
            if (!carry.TryRegister(this, maxGrabMass))
            {
                UnregisterHolder(heldBody);
                heldBody = null;
                heldCollider = null;
                networkCarry = null;
                ClearMoveLock();
                return;
            }

            localCarry = carry;
            RefreshIgnoredCollisions();
            RefreshMoveLock();
            return;
        }

        if (configurePhysics)
        {
            wasKinematic = body.isKinematic;
            usedGravity = body.useGravity;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.useGravity = false;
            body.isKinematic = true;
            physicsConfiguredByUs = true;
        }

        SetInventoryHeld(body, true);
        if (body.TryGetComponent(out BatItem bat))
            BindBat(bat);
        if (body.TryGetComponent(out FishingRodItem rod))
            BindRod(rod);
        RefreshIgnoredCollisions();
        RefreshMoveLock();
    }

    public void ReleaseHold(Vector3 impulse, bool restorePhysics)
    {
        UnregisterHolder(heldBody);
        ClearIgnoredCollisions();
        SetInventoryHeld(heldBody, false);

        if (localCarry != null)
        {
            localCarry.Unregister(this, impulse);
            localCarry = null;
            networkCarry = null;
            heldBody = null;
            heldCollider = null;
            physicsConfiguredByUs = false;
            ClearMoveLock();
            return;
        }

        networkCarry = null;

        if (heldBody != null && restorePhysics)
        {
            bool revivedPlayer = heldBody.TryGetComponent(out PlayerHealth heldHealth) && !heldHealth.IsDead;
            if (revivedPlayer)
            {
                heldBody.isKinematic = true;
                heldBody.useGravity = false;
            }
            else
            {
                heldBody.isKinematic = wasKinematic;
                heldBody.useGravity = usedGravity;

                if (!heldBody.isKinematic && impulse.sqrMagnitude > 0f)
                {
                    heldBody.linearVelocity = Vector3.zero;
                    heldBody.angularVelocity = Vector3.zero;
                    heldBody.AddForce(impulse, ForceMode.Impulse);
                }
            }
        }

        heldBody = null;
        heldCollider = null;
        physicsConfiguredByUs = false;
        ClearMoveLock();
    }

    void Awake()
    {
        playerInput = GetComponent<PlayerInput>();
        TryGetComponent(out controller);
        TryGetComponent(out movement);
        TryGetComponent(out pauseMenu);
        TryGetComponent(out health);

        if (playerCamera == null)
        {
            Transform pivot = transform.Find("CameraPivot");
            if (pivot != null)
                playerCamera = pivot.GetComponentInChildren<Camera>(true);
        }
    }

    void OnEnable()
    {
        if (grabActive)
            BindInput();
    }

    void OnDisable()
    {
        UnbindInput();
        ClearIgnoredCollisions();

        if (NetworkDropHandler == null && heldBody != null)
            ReleaseHold(Vector3.zero, restorePhysics: physicsConfiguredByUs || localCarry != null);
        else if (heldBody != null && NetworkDropHandler != null)
        {
            SetInventoryHeld(heldBody, false);
            localCarry = null;
            networkCarry = null;
            heldBody = null;
            heldCollider = null;
            physicsConfiguredByUs = false;
            ClearMoveLock();
        }
    }

    bool IsCarryLifting()
    {
        if (localCarry != null)
            return localCarry.IsLifting;
        if (networkCarry != null)
            return networkCarry.IsLifting;
        // Agarre exclusivo (sin CarryableProp): siempre "lift".
        return true;
    }

    int GetCarryHolderCount()
    {
        if (localCarry != null)
            return localCarry.HolderCount;
        if (networkCarry != null)
            return networkCarry.HolderCount;
        return 1;
    }

    bool IsBeyondHoldReach(Rigidbody body, Collider col, bool horizontalOnly)
    {
        Vector3 from = transform.position;
        if (controller != null)
            from = transform.TransformPoint(controller.center);

        Vector3 to;
        if (col != null)
            to = col.ClosestPoint(from);
        else if (body != null)
            to = body.worldCenterOfMass;
        else
            return false;

        Vector3 delta = to - from;
        if (horizontalOnly)
            delta.y = 0f;

        float reach = Mathf.Max(0.1f, maxHoldReach);
        return delta.sqrMagnitude > reach * reach;
    }

    /// <summary>
    /// Limita cuánto puede apuntar el hold hacia abajo (solo multi). La cámara sigue libre.
    /// </summary>
    static Vector3 ClampHoldAimPitch(Vector3 forward, float maxPitchDownDegrees)
    {
        if (forward.sqrMagnitude < 0.0001f)
            return Vector3.forward;

        float maxDown = Mathf.Max(0f, maxPitchDownDegrees);
        float minY = -Mathf.Sin(maxDown * Mathf.Deg2Rad);
        if (forward.y >= minY)
            return forward.normalized;

        Vector3 flat = new Vector3(forward.x, 0f, forward.z);
        if (flat.sqrMagnitude < 0.0001f)
            flat = Vector3.forward;
        flat.Normalize();

        float horizontal = Mathf.Cos(maxDown * Mathf.Deg2Rad);
        return (flat * horizontal + Vector3.up * minY).normalized;
    }

    void RefreshMoveLock()
    {
        if (movement == null)
            TryGetComponent(out movement);
        if (movement == null)
            return;

        bool waitingLatch = heldBody != null
                            && (localCarry != null || networkCarry != null)
                            && !IsCarryLifting();
        movement.MoveLocked = waitingLatch;
    }

    void ClearMoveLock()
    {
        if (movement == null)
            TryGetComponent(out movement);
        if (movement != null)
            movement.MoveLocked = false;
    }

    void BindInput()
    {
        if (inputBound || playerInput == null || playerInput.actions == null)
            return;

        grabAction = playerInput.actions["Interact"];
        grabAction.performed += OnGrabPressed;
        throwAction = playerInput.actions["Attack"];
        throwAction.performed += OnThrowPressed;
        zoomOrRotateAction = playerInput.actions.FindAction("ZoomOrRotate", throwIfNotFound: false);
        inputBound = true;
    }

    void UnbindInput()
    {
        if (!inputBound)
            return;

        if (grabAction != null)
            grabAction.performed -= OnGrabPressed;
        if (throwAction != null)
            throwAction.performed -= OnThrowPressed;
        zoomOrRotateAction = null;
        inputBound = false;
    }

    void ReadMultiRotateCommand(out float axis, out float scrollUnits)
    {
        axis = 0f;
        scrollUnits = 0f;

        bool usingMouse = playerInput != null
                          && (playerInput.currentControlScheme == "Keyboard&Mouse"
                              || (playerInput.currentControlScheme != null
                                  && playerInput.currentControlScheme.IndexOf("Mouse", StringComparison.Ordinal) >= 0));

        if (usingMouse)
        {
            if (Mouse.current == null)
                return;

            float scroll = Mouse.current.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) < 0.0001f)
                return;

            // Old/new Input System: a veces 120 por notch, a veces ~1.
            scrollUnits = Mathf.Abs(scroll) > 1.5f ? scroll / 120f : scroll;
            return;
        }

        if (zoomOrRotateAction != null)
            axis = Mathf.Clamp(zoomOrRotateAction.ReadValue<float>(), -1f, 1f);
    }

    void SubmitMultiRotateInput()
    {
        ReadMultiRotateCommand(out float axis, out float scrollUnits);

        if (localCarry != null)
            localCarry.SubmitRotateInput(this, axis, scrollUnits);

        if (NetworkRotateSyncHandler == null)
            return;

        // Scroll: inmediato. Eje (incl. 0): a intervalo para soltar prioridad en servidor.
        bool hasScroll = Mathf.Abs(scrollUnits) > 0.0001f;
        if (!hasScroll && Time.time < nextRotateNetworkSyncTime)
            return;

        nextRotateNetworkSyncTime = Time.time + rotateNetworkSyncInterval;
        NetworkRotateSyncHandler.Invoke(axis, scrollUnits);
    }

    bool IsMenuOpen()
    {
        if (pauseMenu == null)
            TryGetComponent(out pauseMenu);
        return pauseMenu != null && pauseMenu.IsOpen;
    }

    void OnGrabPressed(InputAction.CallbackContext context)
    {
        if (!grabActive || IsMenuOpen())
            return;

        if (health == null)
            TryGetComponent(out health);
        if (health != null && health.IsDead)
            return;

        if (heldBody == null
            && playerCamera != null
            && PlayerInteractUtility.TryGetInteractable(playerCamera, grabDistance, out IPlayerInteractable interactable, out _)
            && interactable.CanInteract(gameObject))
        {
            interactable.Interact(gameObject);
            return;
        }

        if (heldBody != null)
        {
            if (IsCasterRodBusy())
                return;

            DropHeld(Vector3.zero);
            return;
        }

        TryGrab();
    }

    void OnThrowPressed(InputAction.CallbackContext context)
    {
        if (!grabActive || IsMenuOpen() || heldBody == null)
            return;

        if (health == null)
            TryGetComponent(out health);
        if (health != null && health.IsDead)
            return;

        if (TryUseHeldInventoryItem())
            return;

        DropHeld(BuildThrowImpulse());
    }

    bool TryUseHeldInventoryItem()
    {
        if (heldBody == null || !HoldItemInfo.IsInventoryTool(heldBody))
            return false;

        Vector3 aim = ResolveAimDirection();
        if (heldBody.TryGetComponent(out FishingRodItem rod))
        {
            if (movement == null)
                TryGetComponent(out movement);

            BindRod(rod);
            bool networked = heldBody.TryGetComponent(out NetworkObject rodNob) && rodNob.IsSpawned;
            bool simulate = !networked || FishNet.InstanceFinder.IsServerStarted;
            if (rod.IsBusy)
            {
                // El cliente predice el corte. Host/server cancela en CancelRodServerRpc.
                if (!simulate || !networked)
                    rod.TryCancel();
                if (NetworkRodCancelHandler != null)
                    NetworkRodCancelHandler.Invoke();
                return true;
            }

            // Pescado por otro: no lanzar una segunda caña.
            if (movement != null && movement.IsRodPulling)
                return true;

            rod.TryCast(aim, simulate);
            if (NetworkUseHandler != null)
                NetworkUseHandler.Invoke(aim);
            return true;
        }

        if (heldBody.TryGetComponent(out BatItem bat))
        {
            BindBat(bat);
            bat.TryStartSwing(aim);
            if (NetworkUseHandler != null)
                NetworkUseHandler.Invoke(aim);
            return true;
        }

        if (heldBody.TryGetComponent(out ChiliItem chili))
        {
            bool eaten = chili.TryEat(gameObject);
            if (!eaten)
                return true;

            if (NetworkUseHandler != null)
            {
                NetworkUseHandler.Invoke(aim);
                return true;
            }

            GameObject consumed = heldBody.gameObject;
            ReleaseHold(Vector3.zero, restorePhysics: false);
            Destroy(consumed);
            return true;
        }

        if (NetworkUseHandler != null)
            NetworkUseHandler.Invoke(aim);
        else if (heldBody.TryGetComponent(out InventoryItem item))
            item.Use();

        return true;
    }

    void UpdateInventoryHold()
    {
        Transform cam = playerCamera.transform;
        Quaternion rot = cam.rotation;
        Vector3 holdPoint = cam.position + cam.forward * inventoryHoldDistance;
        holdPoint = HeldObjectHoldQuery.PushOutsidePlayerCapsule(
            holdPoint,
            controller,
            0.08f);

        if (heldBody.TryGetComponent(out BatItem bat))
        {
            BindBat(bat);
            bat.SetHoldBase(holdPoint);
            bat.GetHeldPose(transform, holdPoint, out holdPoint, out rot);
        }
        else if (heldBody.TryGetComponent(out FishingRodItem rod))
        {
            BindRod(rod);
            rod.SetHoldBase(holdPoint);
            rod.GetHeldPose(transform, holdPoint, out holdPoint, out rot);
        }

        if (networkCarry == null)
            ApplyHoldPose(heldBody, holdPoint, rot);

        if (NetworkHoldSyncHandler != null && Time.time >= nextHoldNetworkSyncTime)
        {
            nextHoldNetworkSyncTime = Time.time + holdNetworkSyncInterval;
            NetworkHoldSyncHandler.Invoke(holdPoint, rot);
        }
    }

    void BindRod(FishingRodItem rod)
    {
        if (rod == null)
            return;

        Transform aim = playerCamera != null ? playerCamera.transform : null;
        rod.BindWielder(transform, aim);
    }

    bool IsCasterRodBusy()
    {
        return heldBody != null
               && heldBody.TryGetComponent(out FishingRodItem rod)
               && rod.IsBusy;
    }

    void RegisterHolder(Rigidbody body)
    {
        if (body != null)
            holders[body] = this;
    }

    void UnregisterHolder(Rigidbody body)
    {
        if (body != null && holders.TryGetValue(body, out PlayerGrab grab) && grab == this)
            holders.Remove(body);
    }

    void BindBat(BatItem bat)
    {
        if (bat == null)
            return;

        Transform aim = playerCamera != null ? playerCamera.transform : null;
        bat.BindWielder(transform, aim);
    }

    Vector3 ResolveAimDirection()
    {
        if (playerCamera != null)
            return playerCamera.transform.forward;
        return transform.forward;
    }

    public bool TryGetHeldUmbrella(out UmbrellaItem umbrella)
    {
        umbrella = null;
        return heldBody != null && heldBody.TryGetComponent(out umbrella);
    }

    static void SetInventoryHeld(Rigidbody body, bool held)
    {
        if (body != null && body.TryGetComponent(out InventoryItem item))
            item.SetHeld(held);
    }

    /// <summary>
    /// Chili: suelta props de mundo. Los usables se quedan en mano.
    /// </summary>
    public void DropWorldPropIfHolding()
    {
        if (heldBody == null || HoldItemInfo.IsInventoryTool(heldBody))
            return;

        DropHeld(Vector3.zero);
    }

    void DropHeld(Vector3 impulse)
    {
        if (IsCasterRodBusy())
            return;

        if (NetworkDropHandler != null)
            NetworkDropHandler.Invoke(impulse);
        else
            ReleaseHold(impulse, restorePhysics: true);
    }

    /// <summary>
    /// Al abrir pausa: suelta props de mundo (solo/multi/latch). No suelta InventoryTool.
    /// </summary>
    public void DropWorldPropOnPause()
    {
        if (heldBody == null)
            return;
        if (!HoldItemInfo.ShouldDropOnPause(heldBody))
            return;

        DropHeld(Vector3.zero);
    }

    void LateUpdate()
    {
        if (!grabActive || IsMenuOpen())
            return;

        if (heldBody == null || playerCamera == null)
        {
            ClearMoveLock();
            return;
        }

        if (networkCarry == null)
            heldBody.TryGetComponent(out networkCarry);

        RefreshMoveLock();

        if (heldBody.TryGetComponent(out PlayerHealth heldHealth) && !heldHealth.IsDead)
        {
            if (NetworkDropHandler != null)
                NetworkDropHandler.Invoke(Vector3.zero);
            else
                ReleaseHold(Vector3.zero, restorePhysics: true);
            return;
        }

        // Latch sin lift: plantado, sin mover el prop.
        if (!IsCarryLifting())
            return;

        if (HoldItemInfo.IsInventoryTool(heldBody))
        {
            UpdateInventoryHold();
            return;
        }

        if (heldCollider == null)
            heldCollider = HeldObjectHoldQuery.ResolvePrimaryCollider(heldBody, null);

        int holders = GetCarryHolderCount();
        bool multiHold = holders > 1;

        // Alcance manos: lejos del prop real → soltar (solo y multi).
        if (maxHoldReach > 0f
            && IsBeyondHoldReach(heldBody, heldCollider, multiHold && multiHoldReachHorizontalOnly))
        {
            DropHeld(Vector3.zero);
            return;
        }

        if (Time.time >= nextIgnoreRefreshTime)
            RefreshIgnoredCollisions();

        Transform cam = playerCamera.transform;
        Quaternion rot = cam.rotation;
        float objectRadius = HeldObjectHoldQuery.EstimateRadius(heldBody, heldCollider);

        // Deseado: delante de la cámara. En multi, clamp de pitch para no clavar el target en el suelo.
        Vector3 holdAim = multiHold
            ? ClampHoldAimPitch(cam.forward, multiHoldMaxPitchDown)
            : cam.forward;
        Vector3 desired = cam.position + holdAim * holdDistance;
        desired = HeldObjectHoldQuery.PushOutsidePlayerCapsule(
            desired,
            controller,
            objectRadius);

        float slopeLimit = controller != null ? controller.slopeLimit : 45f;
        // Player libre: el prop se frena con cast/paredes; no empujamos al CharacterController.
        Vector3 holdPoint = HeldObjectHoldQuery.ResolveHoldPoint(
            heldCollider,
            heldBody.transform,
            transform,
            cam.position,
            desired,
            rot,
            out _,
            slopeLimitDegrees: slopeLimit);

        holdPoint = HeldObjectHoldQuery.PushOutsidePlayerCapsule(
            holdPoint,
            controller,
            objectRadius);

        // El empuje fuera de la cápsula puede volver a meter el compound en el suelo.
        holdPoint = HeldObjectHoldQuery.ClampHoldToWalkableFloor(
            heldBody.transform,
            transform,
            holdPoint,
            rot,
            slopeLimitDegrees: slopeLimit);

        // Separación desired↔holdPoint: solo en agarre individual.
        // Multi: el cast enorme pega en el compañero/suelo y falsos-positivos; rige maxHoldReach.
        if (!multiHold || !multiSkipSeparationDrop)
        {
            float dropSep = autoDropSeparation;
            if (multiHold && multiAutoDropSlack > 0f)
                dropSep *= 1f + (holders - 1) * multiAutoDropSlack;

            if (dropSep > 0f && (desired - holdPoint).sqrMagnitude > dropSep * dropSep)
            {
                DropHeld(Vector3.zero);
                return;
            }
        }

        if (localCarry != null)
            localCarry.SubmitHoldPose(this, holdPoint, rot);
        else if (networkCarry == null)
            ApplyHoldPose(heldBody, holdPoint, rot);

        if (NetworkHoldSyncHandler != null && Time.time >= nextHoldNetworkSyncTime)
        {
            nextHoldNetworkSyncTime = Time.time + holdNetworkSyncInterval;
            NetworkHoldSyncHandler.Invoke(holdPoint, rot);
        }

        if (multiHold)
            SubmitMultiRotateInput();

        SoftPushDynamicsAround(holdPoint, objectRadius);
        SoftPushOtherPlayers(holdPoint, objectRadius);
    }

    static void ApplyHoldPose(Rigidbody body, Vector3 position, Quaternion rotation)
    {
        if (body == null)
            return;
        body.MovePosition(position);
        body.MoveRotation(rotation);
        body.transform.SetPositionAndRotation(position, rotation);
    }

    void SoftPushDynamicsAround(Vector3 holdPos, float radius)
    {
        if (SoftPushDynamicHandler != null)
        {
            int count = Physics.OverlapSphereNonAlloc(
                holdPos,
                radius + 0.05f,
                otherPlayerBuffer,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count; i++)
            {
                Collider col = otherPlayerBuffer[i];
                if (col == null || col == heldCollider)
                    continue;

                Rigidbody rb = col.attachedRigidbody;
                if (rb == null || rb == heldBody)
                    continue;
                if (rb.GetComponentInParent<CharacterController>() != null)
                    continue;

                SoftPushDynamicHandler.Invoke(rb, holdPos);
            }

            return;
        }

        PlayerSoftPush.SoftPushDynamicsAround(
            holdPos,
            radius + 0.05f,
            pushForce,
            maxSoftPushSpeed,
            heldBody,
            maxPushMass);
    }

    void SoftPushOtherPlayers(Vector3 holdPos, float objectRadius)
    {
        int count = Physics.OverlapSphereNonAlloc(
            holdPos,
            objectRadius + 0.08f,
            otherPlayerBuffer,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore);

        float step = 4f * Time.deltaTime;
        for (int i = 0; i < count; i++)
        {
            Collider col = otherPlayerBuffer[i];
            if (col == null)
                continue;

            CharacterController other = col as CharacterController;
            if (other == null)
                other = col.GetComponentInParent<CharacterController>();
            if (other == null || other == controller)
                continue;

            Vector3 away = other.transform.position - holdPos;
            away.y = 0f;
            if (away.sqrMagnitude < 0.0001f)
                away = transform.forward;
            away.Normalize();
            other.Move(away * step);
        }
    }

    void TryGrab()
    {
        if (playerCamera == null)
            return;

        Ray ray = new Ray(playerCamera.transform.position, playerCamera.transform.forward);
        if (!Physics.Raycast(ray, out RaycastHit hit, grabDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            return;

        Rigidbody body = hit.rigidbody;
        if (body == null)
            return;

        bool isDeadPlayer = body.TryGetComponent(out PlayerHealth targetHealth) && targetHealth.IsDead;
        if (isDeadPlayer && body.gameObject == gameObject)
            return;

        if (PlayerChiliEffect.IsActiveOn(this) && !HoldItemInfo.IsInventoryTool(body))
            return;

        if (!isDeadPlayer)
        {
            if (body.TryGetComponent(out CarryableProp carry))
            {
                if (!carry.CanLatch(maxGrabMass))
                    return;
            }
            else if (body.TryGetComponent(out NetworkCarryableProp netCarry))
            {
                if (!netCarry.CanLatch(maxGrabMass))
                    return;
            }
            else if (body.mass > maxGrabMass)
                return;
        }

        if (NetworkGrabHandler != null)
        {
            NetworkGrabHandler.Invoke(hit);
            return;
        }

        AttachHold(body, hit.collider, configurePhysics: true);
    }

    void RefreshIgnoredCollisions()
    {
        nextIgnoreRefreshTime = Time.time + 0.5f;
        if (heldBody == null)
            return;

        ClearIgnoredCollisions();

        Collider[] heldCols = heldBody.GetComponentsInChildren<Collider>();
        if (heldCols.Length == 0 && heldCollider != null)
            heldCols = new[] { heldCollider };

        if (controller != null)
        {
            IgnoreHeldAgainst(heldCols, controller);
            ignoredColliders.Add(controller);
        }

        CharacterController[] controllers = FindObjectsByType<CharacterController>(FindObjectsSortMode.None);
        for (int i = 0; i < controllers.Length; i++)
        {
            CharacterController cc = controllers[i];
            if (cc == null || cc == controller)
                continue;
            IgnoreHeldAgainst(heldCols, cc);
            ignoredColliders.Add(cc);
        }

        Rigidbody[] bodies = FindObjectsByType<Rigidbody>(FindObjectsSortMode.None);
        for (int i = 0; i < bodies.Length; i++)
        {
            Rigidbody rb = bodies[i];
            if (rb == null || rb == heldBody || rb.isKinematic)
                continue;
            if (rb.GetComponentInParent<CharacterController>() != null)
                continue;

            Collider[] cols = rb.GetComponentsInChildren<Collider>();
            for (int c = 0; c < cols.Length; c++)
            {
                if (cols[c] == null || cols[c].isTrigger)
                    continue;
                IgnoreHeldAgainst(heldCols, cols[c]);
                ignoredColliders.Add(cols[c]);
            }
        }
    }

    static void IgnoreHeldAgainst(Collider[] heldCols, Collider other)
    {
        if (heldCols == null || other == null)
            return;

        for (int i = 0; i < heldCols.Length; i++)
        {
            Collider held = heldCols[i];
            if (held == null || held.isTrigger || held == other)
                continue;
            Physics.IgnoreCollision(held, other, true);
        }
    }

    void ClearIgnoredCollisions()
    {
        Collider[] heldCols = heldBody != null
            ? heldBody.GetComponentsInChildren<Collider>()
            : (heldCollider != null ? new[] { heldCollider } : null);

        if (heldCols != null)
        {
            for (int h = 0; h < heldCols.Length; h++)
            {
                Collider held = heldCols[h];
                if (held == null)
                    continue;

                for (int i = 0; i < ignoredColliders.Count; i++)
                {
                    Collider col = ignoredColliders[i];
                    if (col != null)
                        Physics.IgnoreCollision(held, col, false);
                }
            }
        }

        ignoredColliders.Clear();
    }

    void OnGUI()
    {
        if (!grabActive || playerCamera == null)
            return;

        Rect pixel = playerCamera.pixelRect;
        float x = pixel.x + pixel.width * 0.5f;
        float y = Screen.height - (pixel.y + pixel.height * 0.5f);
        GUI.color = heldBody != null ? Color.yellow : Color.white;
        GUI.Box(new Rect(x - 3f, y - 3f, 6f, 6f), GUIContent.none);
    }
}

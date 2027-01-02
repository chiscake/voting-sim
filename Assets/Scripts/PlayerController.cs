using UnityEngine;
using UnityEngine.InputSystem;
using TMPro;

[RequireComponent(typeof(CharacterController))]
public class PlayerController : MonoBehaviour
{
    [Header("Movement Stats")]
    // Matched to the ground speed built into the Quaternius locomotion clips so the feet do not slide:
    // Walk_Loop ≈ 1.0–1.1 m/s, Sprint_Loop ≈ 5.8–6.2 m/s (cycle length 1.333 s / 0.667 s at 30 fps).
    public float walkSpeed = 1.05f;
    public float runningSpeed = 6.0f;
    public float jumpForce = 5.0f;
    public float gravity = 20.0f;

    [Header("Headbobbing Stats")]
    public bool enableHeadBob = true;
    // Rad/s of the vertical bounce: 2π × steps per second. Walk_Loop has 2 steps per 1.333 s
    // (1.5 Hz) and Sprint_Loop 2 steps per 0.667 s (3 Hz). Amount is the half-amplitude in
    // metres, taken from the clips' head bob (Walk ≈ ±2.2 cm, Sprint ≈ ±6.4 cm).
    public float walkBobSpeed = 9.42f;
    public float walkBobAmount = 0.022f;
    public float sprintBobSpeed = 18.85f;
    public float sprintBobAmount = 0.064f;

    [Header("Camera & Look Stats")]
    public float lookSensitivity = 0.2f;
    public float maxLookAngle = 80f;

    [Header("Seated Look Limits")]
    [Tooltip("Max left/right head turn from the seat facing, in degrees, while sitting.")]
    public float seatedLookYawLimit = 60f;
    [Tooltip("Max upward head tilt while sitting, in degrees.")]
    public float seatedLookUpLimit = 35f;
    [Tooltip("Max downward head tilt while sitting, in degrees.")]
    public float seatedLookDownLimit = 45f;

    [Header("Sit Animation")]
    [Tooltip("Walking speed, in metres per second, while approaching the point in front of the seat before sitting down.")]
    [Min(0.1f)]
    public float seatApproachSpeed = 1.85f;
    [Tooltip("Playback speed multiplier of the Sitting Enter clip. 1 = authored speed, 2 = twice as fast, 0.5 = twice as slow. The body movement and camera follow the clip.")]
    [Min(0.1f)]
    public float sitEnterSpeed = 1f;
    [Tooltip("Playback speed multiplier of the Sitting Exit clip. 1 = authored speed, 2 = twice as fast, 0.5 = twice as slow. The body movement and camera follow the clip.")]
    [Min(0.1f)]
    public float sitExitSpeed = 1f;
    [Tooltip("Vertical offset, in metres, of the camera while sitting, added to the seated eye line (Head bone + 0.08 m). 0 = current height, positive raises the camera toward the eyes, negative lowers it. Works live in Play Mode.")]
    public float seatedCameraHeightOffset = 0f;

    [Header("Camera Collision")]
    [Tooltip("Near clip plane for the gameplay camera. Must stay below capsule clearance at eye height.")]
    public float cameraNearClipPlane = 0.05f;
    [Tooltip("Sphere radius kept clear of world colliders around the camera.")]
    public float cameraCollisionRadius = 0.15f;
    [Tooltip("Extra gap subtracted after a hit so the near plane does not kiss geometry.")]
    public float cameraCollisionSkin = 0.02f;
    [Tooltip("How far behind the eyes the collision cast starts (local Z).")]
    public float cameraCollisionPullBack = 0.25f;
    [Tooltip("Obstacles the camera must not enter. Self colliders are always ignored.")]
    public LayerMask cameraObstacleMask = ~0;

    [Header("Inventory & Hand Stats")]
    public Transform handSocket; // Точка (косточка) в руке персонажа для модели предмета
    public float pickUpRange = 4.0f;
    [HideInInspector] public int inventorySize = 3;
    public Transform itemDropPoint;

    [Header("UI & Phone References")]
    [SerializeField] private GameObject worldDimPanel;
    [SerializeField] private GameObject phoneView;
    [SerializeField] private PhoneUIController phoneUiController;
    [SerializeField] private InputActionReference pauseActionReference;
    [SerializeField] private InputActionReference openBrowserActionReference;
    public TextMeshProUGUI interactionPromptText;
    [SerializeField] private VsKeyHint interactionKeyHint;
    public VsKeyHint InteractionKeyHint => interactionKeyHint;
    public InputActionReference PauseActionReference => pauseActionReference;
    public InputActionReference OpenBrowserActionReference => openBrowserActionReference;

    [Header("Phone FOV Zoom")]
    [Tooltip("Gameplay camera FOV while the phone modal is open (default standing FOV is typically ~60).")]
    [SerializeField] private float phoneZoomedFov = 32f;
    [Tooltip("Unscaled-time lerp speed toward phoneZoomedFov. Set to 0 for an instant snap; non-zero also enables the phone slide-in/out animation.")]
    [SerializeField] private float phoneFovLerpSpeed = 10f;
    [Tooltip("Unscaled slide speed in full phone-slide lengths per second (6 = ~0.17s each way). Used only when phoneFovLerpSpeed is non-zero.")]
    [SerializeField] private float phoneSlideSpeed = 6f;
    public float PhoneZoomedFov => phoneZoomedFov;
    public float PhoneFovLerpSpeed => phoneFovLerpSpeed;
    public float PhoneSlideSpeed => phoneSlideSpeed;
    public bool PhoneSlideAnimationEnabled => phoneFovLerpSpeed > 0.0001f;
    public bool IsPhoneFovActive => phoneFovHandler != null && phoneFovHandler.IsActive;

    /// <summary>
    /// FOV zoom for inspecting a hand item (passport etc.) with its own target FOV and lerp speed.
    /// Shares the phone zoom handler, so sofa→TV zoom stays suppressed (PlayerSitHandler checks IsPhoneFovActive)
    /// until the zoom has returned to default.
    /// </summary>
    public void BeginInspectZoom(float targetFov, float lerpSpeed)
    {
        EnsureHandlersInitialized();
        sitHandler?.SuppressTvZoomForUi();
        phoneFovHandler?.Begin(targetFov, lerpSpeed);
    }

    /// <summary>Returns the FOV to default after a hand item inspect zoom.</summary>
    public void EndInspectZoom()
    {
        phoneFovHandler?.End();
    }

#if UNITY_EDITOR
    public void EditorSetInteractionKeyHint(VsKeyHint hint) => interactionKeyHint = hint;
#endif

    [Header("Input References")]
    public InputActionReference moveAction;
    public InputActionReference sprintAction;
    public InputActionReference jumpAction;
    public InputActionReference lookAction;
    public InputActionReference dropAction;        // G - выбросить из инвентаря
    public InputActionReference pickAction;        // F - второстепенное действие (например, открыть/закрыть паспорт)
    public InputActionReference interactAction;    // E - взаимодействие (двери, столы)
    public InputActionReference useAction;         // ЛКМ - использовать предмет в руке
    public InputActionReference freeHandsAction;   // Действие освободить руки

    [Header("Input References - UI")]
    public InputActionReference closeAction;       // Действие Close (например, ПКМ или Esc)

    [HideInInspector] public Camera mainCamera;
    [HideInInspector] public CharacterController characterController;
    [HideInInspector] public bool isPaused = false;
    [HideInInspector] public bool isDrawingMode = false;

    private PlayerMovementHandler movementHandler;
    private PlayerLookHandler lookHandler;
    private PlayerCameraCollisionHandler cameraCollisionHandler;
    private PlayerInteractionHandler interactionHandler;
    private PlayerInventoryHandler inventoryHandler;
    private PlayerSitHandler sitHandler;
    private PlayerPhoneFovHandler phoneFovHandler;
    private VsHudHotkeys hudHotkeys;
    private bool dialogueFocusActive;

    public PlayerInventoryHandler InventoryHandler => inventoryHandler;
    public PlayerLookHandler LookHandler => lookHandler;
    public PlayerSitHandler SitHandler => sitHandler;
    public PlayerInteractionHandler InteractionHandler => interactionHandler;

    /// <summary>
    /// Stops current player motion and blocks movement/look/interaction (same lock as drawing mode).
    /// Used by scripted interactions that reposition the player, e.g. the voting booth.
    /// </summary>
    public void BeginBodyControlLock()
    {
        EnsureHandlersInitialized();
        movementHandler?.StopMotion();
        isDrawingMode = true;
        RefreshHudHotkeys();
    }

    /// <summary>Returns movement/look/interaction to the player after <see cref="BeginBodyControlLock"/>.</summary>
    public void EndBodyControlLock()
    {
        movementHandler?.StopMotion();
        isDrawingMode = false;
        RefreshHudHotkeys();
    }

    /// <summary>
    /// Keeps the visible character model fixed on the player root (true) instead of following the
    /// camera's local X/Z offset. Used while a scripted camera leaves the head, so the body does not
    /// slide with the camera.
    /// </summary>
    public void SetBodyModelPinnedToRoot(bool pinned)
    {
        PlayerCharacterVisual visual = GetComponent<PlayerCharacterVisual>();
        if (visual != null)
            visual.PinModelToRoot = pinned;
    }

    private void Awake()
    {
        PlayerFocusGate.SetPlayer(this);
    }

    private void OnDestroy()
    {
        SettingsManager.ViewSettingsChanged -= HandleViewSettingsChanged;
        PlayerFocusGate.ClearPlayer(this);
        if (phoneUiController != null)
            phoneUiController.VisibilityChanged -= HandlePhoneVisibilityChanged;
    }

    /// <summary>Space or LMB pressed this frame; advances blocking dialogues.</summary>
    public bool IsDialogueAdvancePressedThisFrame()
    {
        return (jumpAction != null && jumpAction.action.WasPressedThisFrame()) ||
               (useAction != null && useAction.action.WasPressedThisFrame());
    }

    private void SyncDialogueFocus()
    {
        bool blocking = PlayerFocusGate.IsBlockingDialogue;
        if (blocking == dialogueFocusActive)
            return;

        dialogueFocusActive = blocking;
        if (blocking)
            interactionHandler?.ClearPrompts();
        inventoryHandler?.SetHudVisible(!blocking);
        SetCrosshairVisible(!blocking);
        RefreshHudHotkeys();
    }

    // The phone restores the crosshair after its slide-out finishes.
    private void HandlePhoneVisibilityChanged(bool visible)
    {
        if (!visible && dialogueFocusActive)
            SetCrosshairVisible(false);
    }

    private void Start()
    {
        mainCamera = GetComponentInChildren<Camera>();
        characterController = GetComponent<CharacterController>();

        if (phoneUiController == null)
            phoneUiController = GetComponent<PhoneUIController>();
        if (phoneUiController != null)
            phoneUiController.VisibilityChanged += HandlePhoneVisibilityChanged;

        // Editor can keep timeScale=0 after exiting Play while the phone pause was open.
        isPaused = false;
        Time.timeScale = 1f;

        LockCursor();
        HideFirstPersonBodyVisuals();

        EnsureHandlersInitialized();
        InitializeBaseFieldOfView();
        SettingsManager.ViewSettingsChanged -= HandleViewSettingsChanged;
        SettingsManager.ViewSettingsChanged += HandleViewSettingsChanged;

        if (worldDimPanel != null) worldDimPanel.SetActive(false);
        if (phoneView != null)
        {
            // Authored Phone mesh is real-world scale (~74.5×161×8 mm); FOV zoom frames it.
            phoneView.transform.localScale = Vector3.one;
            phoneView.SetActive(false);
        }
        phoneUiController?.Hide();
        if (interactionPromptText != null) interactionPromptText.text = "";
        if (interactionKeyHint != null) interactionKeyHint.Clear();

        ApplySceneSpawnPointIfAny();
        RefreshHudHotkeys();
    }

    // --- Base FOV and zoom coordination -------------------------------------
    // The FOV setting defines the base FOV. Zoom targets (phone, TV, inspected items) are authored
    // for the default base FOV and scaled proportionally, so zoom keeps the same magnification.

    private float authoredFieldOfView = SettingsManager.DefaultFieldOfView;
    private float baseFieldOfView = SettingsManager.DefaultFieldOfView;
    private bool baseFieldOfViewInitialized;

    /// <summary>Base (not zoomed) FOV of the gameplay camera: the FOV setting or the authored camera FOV.</summary>
    public float BaseFieldOfView
    {
        get
        {
            if (!baseFieldOfViewInitialized)
                InitializeBaseFieldOfView();
            return baseFieldOfView;
        }
    }

    /// <summary>Scales a zoom FOV authored for the default base FOV to the current base FOV.</summary>
    public float ScaleZoomedFov(float authoredZoomedFov)
    {
        return authoredZoomedFov * BaseFieldOfView / SettingsManager.DefaultFieldOfView;
    }

    private void InitializeBaseFieldOfView()
    {
        if (baseFieldOfViewInitialized)
            return;
        if (mainCamera == null)
            mainCamera = GetComponentInChildren<Camera>();
        if (mainCamera != null)
            authoredFieldOfView = mainCamera.fieldOfView;
        baseFieldOfViewInitialized = true;
        baseFieldOfView = SettingsManager.GetFieldOfView(authoredFieldOfView);
        if (mainCamera != null)
            mainCamera.fieldOfView = baseFieldOfView;
    }

    private void HandleViewSettingsChanged()
    {
        if (!baseFieldOfViewInitialized)
            return;

        baseFieldOfView = SettingsManager.GetFieldOfView(authoredFieldOfView);
        sitHandler?.OnBaseFieldOfViewChanged();
        phoneFovHandler?.OnBaseFieldOfViewChanged();

        // While the phone / inspect zoom or the sofa TV zoom owns the camera, only the stored
        // base changes; the zoom returns to the new base when it ends.
        bool phoneZoom = phoneFovHandler != null && phoneFovHandler.IsActive;
        bool tvZoom = sitHandler != null && sitHandler.IsTvZoomActive;
        if (!phoneZoom && !tvZoom && mainCamera != null)
            mainCamera.fieldOfView = baseFieldOfView;
    }

    /// <summary>Places the player at the SceneSpawnPoint chosen for this scene load, if any.</summary>
    private void ApplySceneSpawnPointIfAny()
    {
        SceneSpawnPoint spawn = SceneSpawnPoint.ResolveForCurrentScene();
        if (spawn == null)
            return;

        if (spawn.InitialSeat != null && sitHandler != null)
        {
            sitHandler.SitImmediately(spawn.InitialSeat, spawn.InitialLookUpDegrees);
            return;
        }

        bool controllerWasEnabled = characterController != null && characterController.enabled;
        if (characterController != null)
            characterController.enabled = false;

        transform.SetPositionAndRotation(
            spawn.transform.position,
            Quaternion.Euler(0f, spawn.transform.eulerAngles.y, 0f));
        lookHandler?.ResetPitch();

        if (characterController != null)
            characterController.enabled = controllerWasEnabled;
    }

    private void OnEnable()
    {
        moveAction?.action.Enable();
        sprintAction?.action.Enable();
        jumpAction?.action.Enable();
        lookAction?.action.Enable();
        dropAction?.action.Enable();
        pickAction?.action.Enable();
        interactAction?.action.Enable();
        useAction?.action.Enable();
        freeHandsAction?.action.Enable();
        closeAction?.action.Enable();
        pauseActionReference?.action.Enable();
        openBrowserActionReference?.action.Enable();
    }

    private void OnDisable()
    {
        moveAction?.action.Disable();
        sprintAction?.action.Disable();
        jumpAction?.action.Disable();
        lookAction?.action.Disable();
        dropAction?.action.Disable();
        pickAction?.action.Disable();
        interactAction?.action.Disable();
        useAction?.action.Disable();
        freeHandsAction?.action.Disable();
        closeAction?.action.Disable();
        pauseActionReference?.action.Disable();
        openBrowserActionReference?.action.Disable();
    }

    private void EnsureHandlersInitialized()
    {
        if (mainCamera == null)
            mainCamera = GetComponentInChildren<Camera>();
        if (characterController == null)
            characterController = GetComponent<CharacterController>();
        if (phoneUiController == null)
            phoneUiController = GetComponent<PhoneUIController>();

        if (movementHandler == null)
            movementHandler = new PlayerMovementHandler(this);
        if (lookHandler == null)
            lookHandler = new PlayerLookHandler(this);
        if (cameraCollisionHandler == null)
        {
            cameraCollisionHandler = new PlayerCameraCollisionHandler(this);
            cameraCollisionHandler.ApplyNearClip();
        }
        if (inventoryHandler == null)
            inventoryHandler = new PlayerInventoryHandler(this);
        if (interactionHandler == null)
            interactionHandler = new PlayerInteractionHandler(this);
        if (sitHandler == null)
            sitHandler = new PlayerSitHandler(this);
        if (phoneFovHandler == null)
            phoneFovHandler = new PlayerPhoneFovHandler(this);
    }

    private void Update()
    {
        EnsureHandlersInitialized();
        HandlePhoneInput();

        // Phone FOV zoom runs while paused (timeScale=0) via unscaled delta time.
        phoneFovHandler?.Update();

        if (isPaused || isDrawingMode) return;

        SyncDialogueFocus();
        sitHandler.Update();
        movementHandler.Update();
        if (PlayerFocusGate.BlocksInteractAndInventory) return;

        interactionHandler.Update();
        inventoryHandler.Update();
    }

    private void LateUpdate()
    {
        EnsureHandlersInitialized();
        if (isPaused || isDrawingMode) return;

        // Catches a dialogue started by E earlier in this frame.
        SyncDialogueFocus();
        if (!PlayerFocusGate.BlocksLook)
            lookHandler.LateUpdate();
        movementHandler.LateUpdate();
        sitHandler?.LateUpdate();
        // After look + head-bob (and sit camera) have placed the eye, clamp against world geometry.
        cameraCollisionHandler?.LateUpdate();
    }

    private void OnDrawGizmos()
    {
        // Sofa→TV look debug (ray / cone / screen bounds). Toggle Gizmos in Game view.
        sitHandler?.DrawGizmos();
    }

    private void HandlePhoneInput()
    {
        if (isDrawingMode)
            return;

        if (pauseActionReference != null && pauseActionReference.action.WasPressedThisFrame())
        {
            if (isPaused && phoneUiController != null && phoneUiController.ActiveScreen == PhoneScreenId.Pause)
                ClosePhoneModal();
            else
                OpenPhoneModal(PhoneScreenId.Pause);
            return;
        }

        if (openBrowserActionReference != null && openBrowserActionReference.action.WasPressedThisFrame())
        {
            if (isPaused && phoneUiController != null && phoneUiController.ActiveScreen == PhoneScreenId.BrowserFeed)
                ClosePhoneModal();
            else
                OpenPhoneModal(PhoneScreenId.BrowserFeed);
        }
    }

    public void OpenPhoneModal(PhoneScreenId screenId)
    {
        if (screenId == PhoneScreenId.BrowserFeed && PlayerFocusGate.BlocksPhoneBrowser)
            return;

        EnsureHandlersInitialized();
        isPaused = true;
        Time.timeScale = 0f;
        UnlockCursor();

        inventoryHandler?.SetHudVisible(false);
        RefreshHudHotkeys();

        // Prefer phone FOV zoom while the modal is open — do not fight sofa→TV FOV.
        sitHandler?.SuppressTvZoomForUi();
        phoneFovHandler?.Begin();

        if (interactionPromptText != null)
            interactionPromptText.text = "";
        if (interactionKeyHint != null)
            interactionKeyHint.Clear();

        interactionHandler?.ClearOutline();

        SetCrosshairVisible(false);

        if (phoneUiController != null)
            phoneUiController.Show(screenId, PhoneSlideAnimationEnabled, phoneSlideSpeed);
        else
        {
            if (phoneView != null) phoneView.SetActive(true);
            if (worldDimPanel != null) worldDimPanel.SetActive(true);
        }
    }

    public void ClosePhoneModal()
    {
        // Restore default FOV; sit TV zoom re-applies next Update if still looking at TV.
        phoneFovHandler?.End();

        isPaused = false;
        Time.timeScale = 1f;
        LockCursor();

        inventoryHandler?.SetHudVisible(!dialogueFocusActive);
        RefreshHudHotkeys();

        if (phoneUiController != null)
            phoneUiController.Hide(PhoneSlideAnimationEnabled, phoneSlideSpeed);
        else
        {
            if (phoneView != null) phoneView.SetActive(false);
            if (worldDimPanel != null) worldDimPanel.SetActive(false);
        }

        SetCrosshairVisible(!dialogueFocusActive);
    }

    public void SetCrosshairVisible(bool visible)
    {
        if (phoneUiController != null)
        {
            phoneUiController.SetCrosshairVisible(visible);
            return;
        }

        foreach (var t in GetComponentsInChildren<Transform>(true))
        {
            if (t.name == "Crosshair")
                t.gameObject.SetActive(visible);
        }
    }

    /// <summary>
    /// Hide first-person body meshes so they never draw into the gameplay camera.
    /// Collision (CharacterController / CapsuleCollider) stays enabled.
    /// </summary>
    private void HideFirstPersonBodyVisuals()
    {
        for (int i = 0; i < transform.childCount; i++)
        {
            Transform child = transform.GetChild(i);
            if (!IsHiddenFirstPersonVisual(child.name))
                continue;

            child.gameObject.SetActive(false);
        }
    }

    private static bool IsHiddenFirstPersonVisual(string name)
    {
        return name == "Body" || name == "Eyes" || name == "skeleton";
    }

    /// <summary>Legacy entry used by older pause UI hooks.</summary>
    public void TogglePause()
    {
        if (isPaused)
            ClosePhoneModal();
        else
            OpenPhoneModal(PhoneScreenId.Pause);
    }

    public void LockCursor()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    public void UnlockCursor()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    /// <summary>Context state of the bottom-right HUD hotkey list.</summary>
    public struct PlayerHudHotkeysSnapshot
    {
        public bool showPanel;
        public bool showStandUp;
        public bool showHandUse;
        public bool showDrop;
        public bool showFreeHands;
        public string handUseLabel;
    }

    /// <summary>Reads the current HUD hotkey visibility and labels without polling every frame.</summary>
    public PlayerHudHotkeysSnapshot GetHudHotkeysSnapshot()
    {
        var snapshot = new PlayerHudHotkeysSnapshot
        {
            handUseLabel = string.Empty
        };

        bool inspecting = IsHandItemInspecting();
        snapshot.showPanel = !isPaused && (!isDrawingMode || inspecting) && !PlayerFocusGate.IsBlockingDialogue;

        if (inspecting)
        {
            snapshot.showHandUse = true;
            snapshot.handUseLabel = "Закрыть";
            return snapshot;
        }

        snapshot.showStandUp = sitHandler != null && sitHandler.IsSitting && !sitHandler.IsTransitioning;

        bool occupied = HasSelectedOccupiedSlot();
        snapshot.showDrop = occupied;
        snapshot.showFreeHands = occupied;

        InspectableHandItem handItem = GetCurrentInspectableHandItem();
        snapshot.showHandUse = handItem != null;
        if (handItem != null)
            snapshot.handUseLabel = HudPromptLabels.LabelFromPrompt(handItem.GetUsePrompt());

        return snapshot;
    }

    /// <summary>Re-applies the HUD hotkey snapshot to the player's <see cref="VsHudHotkeys"/>.</summary>
    public void RefreshHudHotkeys()
    {
        if (hudHotkeys == null)
        {
            Transform hud = null;
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "PlayerHUD")
                {
                    hud = t;
                    break;
                }
            }

            if (hud != null)
                hudHotkeys = hud.GetComponentInChildren<VsHudHotkeys>(true);
            if (hudHotkeys == null)
                hudHotkeys = GetComponentInChildren<VsHudHotkeys>(true);
        }

        if (hudHotkeys != null)
            hudHotkeys.ApplySnapshot(GetHudHotkeysSnapshot());
    }

    public bool HasSelectedOccupiedSlot()
    {
        return InventoryHandler != null && InventoryHandler.HasSelectedOccupiedSlot();
    }

    public InspectableHandItem GetCurrentInspectableHandItem()
    {
        return InventoryHandler != null ? InventoryHandler.GetCurrentInspectableHandItem() : null;
    }

    public bool IsHandItemInspecting()
    {
        InspectableHandItem handItem = GetCurrentInspectableHandItem();
        return handItem != null && handItem.IsInspecting;
    }
}

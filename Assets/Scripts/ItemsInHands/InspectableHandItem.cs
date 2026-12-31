using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Hand item that can be inspected in 3D: LMB (Use) moves it from the hand to the centre in front of the
/// camera and turns it toward the player; LMB again, RMB (Close) or Esc returns it to the hand.
/// While inspecting, movement/look/inventory are blocked through PlayerController.isDrawingMode, the cursor is
/// freed and the crosshair hidden; time keeps running so item animations play. Optional FOV zoom goes through
/// PlayerController.BeginInspectZoom / EndInspectZoom (shared with the phone zoom, coordinated with sofa TV zoom).
/// Subclasses add item-specific behaviour through the virtual hooks.
/// </summary>
public abstract class InspectableHandItem : HandItemAction
{
    [Header("Hand Pose")]
    [Tooltip("Apply the hand pose below when the item appears in the hand (and return to it after inspecting). " +
             "Off = keep the pose the item was spawned with.")]
    [SerializeField] protected bool overrideHandPose = true;
    [Tooltip("Local position in the hand socket.")]
    [SerializeField] protected Vector3 handLocalPosition = Vector3.zero;
    [Tooltip("Local rotation in the hand socket, degrees.")]
    [SerializeField] protected Vector3 handLocalEuler = Vector3.zero;
    [Tooltip("Local scale in the hand socket.")]
    [SerializeField] protected Vector3 handLocalScale = Vector3.one;

    [Header("Inspect Pose (camera space)")]
    [SerializeField] protected CameraInspectSettings inspectSettings = CameraInspectSettings.CreateHandItemDefaults();

    [Header("Prompts")]
    [SerializeField] protected string closePrompt = "[ЛКМ] Закрыть";

    private PlayerController _player;
    private Vector3 _handLocalPosition;
    private Quaternion _handLocalRotation;
    private Vector3 _handLocalScale;
    private bool _handPoseCaptured;

    private bool _inspecting;      // wants to be inspected (target state)
    private bool _returning;       // animating back to the hand
    private float _progress;       // 0 = in hand, 1 = inspect pose
    private bool _ownsDrawingMode;
    private bool _ownsZoom;
    private int _openedFrame = -1;

    public bool IsInspecting => _inspecting;
    public float InspectProgress => _progress;
    protected PlayerController Player => _player;
    protected float InspectTransitionSpeed => inspectSettings.transitionSpeed;

    protected virtual void Awake()
    {
    }

    protected virtual void Start()
    {
        // Disabled on world prefabs (the item lying in the scene); the hand pose is applied only once the
        // inventory enables the component on the hand instance.
        if (!enabled)
            return;
        ApplyHandPoseForHand();
    }

    /// <summary>
    /// Puts the item into its hand pose (the configured one when overrideHandPose is on) and remembers it as
    /// the pose to return to after inspecting. Called from Start when the component is enabled in the hand.
    /// </summary>
    public void ApplyHandPoseForHand()
    {
        ApplyConfiguredHandPose();
        _handPoseCaptured = false;
        CaptureHandPose();
    }

    protected virtual void OnDisable()
    {
        // Slot change, drop, free hands or scene unload destroy the hand model: restore player state at once.
        EndInspectImmediate();
    }

    protected virtual void OnDestroy()
    {
        EndInspectImmediate();
    }

#if UNITY_EDITOR
    protected virtual void OnValidate()
    {
        // A disabled component means the world version of a shared prefab (lying on a table in a scene):
        // never move it. Only enabled hand items preview the hand pose.
        if (!enabled)
            return;
        if (!overrideHandPose || Application.isPlaying)
            return;
        // Never rewrite the prefab asset on disk, and do not touch prefab contents (Prefab Mode / LoadPrefabContents),
        // so saving a prefab cannot bake the hand pose into its root transform. Preview only on scene instances.
        if (UnityEditor.EditorUtility.IsPersistent(gameObject))
            return;
        if (!gameObject.scene.IsValid() || UnityEditor.SceneManagement.EditorSceneManager.IsPreviewScene(gameObject.scene))
            return;
        transform.localPosition = handLocalPosition;
        transform.localRotation = Quaternion.Euler(handLocalEuler);
        transform.localScale = handLocalScale;
    }
#endif

    public override string GetUsePrompt()
    {
        return _inspecting && !string.IsNullOrWhiteSpace(closePrompt) ? closePrompt : base.GetUsePrompt();
    }

    public override void Use(PlayerController player)
    {
        if (player != null)
            _player = player;

        if (_inspecting)
            StopInspect();
        else
            StartInspect();
    }

    protected virtual void Update()
    {
        if (!_inspecting)
            return;

        // The inventory ignores LMB while isDrawingMode is on, so the closing press is read here.
        bool usePressed = _player != null && _player.useAction != null && _player.useAction.action.WasPressedThisFrame();
        bool closePressed = _player != null && _player.closeAction != null && _player.closeAction.action.WasPressedThisFrame();
        bool escPressed = Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;

        if (Time.frameCount == _openedFrame)
            return;

        if (usePressed || closePressed || escPressed)
            StopInspect();
    }

    protected virtual void LateUpdate()
    {
        if (!_inspecting && !_returning)
            return;

        float target = _inspecting ? 1f : 0f;
        if (inspectSettings.transitionSpeed <= 0.0001f)
            _progress = target;
        else
            _progress = Mathf.MoveTowards(_progress, target, Time.deltaTime * inspectSettings.transitionSpeed);

        ApplyInspectPose(_progress);
        OnInspectProgressChanged(_progress, _inspecting);

        if (_returning && _progress <= 0f)
            FinishReturn();
    }

    public void StartInspect()
    {
        if (_inspecting)
            return;

        if (_player == null)
            _player = FindAnyObjectByType<PlayerController>();

        CaptureHandPose();

        _inspecting = true;
        _returning = false;
        _openedFrame = Time.frameCount;

        if (_player != null)
        {
            if (!_player.isDrawingMode)
            {
                _player.isDrawingMode = true;
                _ownsDrawingMode = true;
            }
            _player.UnlockCursor();
            _player.SetCrosshairVisible(false);
            if (_player.interactionPromptText != null)
                _player.interactionPromptText.text = "";
            if (_player.InteractionKeyHint != null)
                _player.InteractionKeyHint.Clear();

            if (inspectSettings.enableZoom)
            {
                _player.BeginInspectZoom(inspectSettings.zoomedFov, inspectSettings.fovLerpSpeed);
                _ownsZoom = true;
            }
        }

        OnInspectStart();
        _player?.RefreshHudHotkeys();
    }

    public void StopInspect()
    {
        if (!_inspecting)
            return;

        _inspecting = false;
        _returning = true;

        EndZoom();
        OnInspectStop();
        _player?.RefreshHudHotkeys();

        if (inspectSettings.transitionSpeed <= 0.0001f)
        {
            _progress = 0f;
            ApplyInspectPose(0f);
            FinishReturn();
        }
    }

    private void FinishReturn()
    {
        _returning = false;
        _progress = 0f;
        RestoreHandPose();
        OnInspectReturned();
        ReleasePlayer();
    }

    /// <summary>Immediately ends inspection and restores the player state (no return animation).</summary>
    public void EndInspectImmediate()
    {
        if (!_inspecting && !_returning && !_ownsDrawingMode && !_ownsZoom)
            return;

        _inspecting = false;
        _returning = false;
        _progress = 0f;
        OnInspectEndImmediate();
        ReleasePlayer();
    }

    private void EndZoom()
    {
        if (!_ownsZoom)
            return;
        _ownsZoom = false;
        if (_player != null)
            _player.EndInspectZoom();
    }

    private void ReleasePlayer()
    {
        EndZoom();

        if (_player == null)
            return;

        if (_ownsDrawingMode)
        {
            _player.isDrawingMode = false;
            _ownsDrawingMode = false;
        }

        // The phone modal keeps its own cursor/crosshair state.
        if (!_player.isPaused)
        {
            _player.LockCursor();
            _player.SetCrosshairVisible(true);
        }

        _player.RefreshHudHotkeys();
    }

    private void ApplyInspectPose(float progress)
    {
        Camera cam = _player != null ? _player.mainCamera : null;
        if (cam == null)
            cam = Camera.main;
        if (cam == null)
            return;

        float scaleMul = inspectSettings.scale > 0.0001f ? inspectSettings.scale : 1f;
        Vector3 targetScale = _handLocalScale * scaleMul;
        inspectSettings.ComputeCameraWorldPose(
            cam.transform,
            GetInspectPivotLocal(),
            GetInspectBaseRotation(),
            targetScale,
            out Vector3 targetPos,
            out Quaternion targetRot);

        Transform parent = transform.parent;
        Vector3 handPos = parent != null ? parent.TransformPoint(_handLocalPosition) : _handLocalPosition;
        Quaternion handRot = parent != null ? parent.rotation * _handLocalRotation : _handLocalRotation;

        float e = inspectSettings.EvaluateCurve(progress);
        transform.SetPositionAndRotation(
            Vector3.LerpUnclamped(handPos, targetPos, e),
            Quaternion.SlerpUnclamped(handRot, targetRot, e));
        transform.localScale = Vector3.LerpUnclamped(_handLocalScale, targetScale, e);
    }

    private void ApplyConfiguredHandPose()
    {
        if (!overrideHandPose)
            return;
        transform.localPosition = handLocalPosition;
        transform.localRotation = Quaternion.Euler(handLocalEuler);
        transform.localScale = handLocalScale;
    }

    private void CaptureHandPose()
    {
        if (_handPoseCaptured)
            return;
        _handLocalPosition = transform.localPosition;
        _handLocalRotation = transform.localRotation;
        _handLocalScale = transform.localScale;
        _handPoseCaptured = true;
    }

    private void RestoreHandPose()
    {
        if (!_handPoseCaptured)
            return;
        transform.localPosition = _handLocalPosition;
        transform.localRotation = _handLocalRotation;
        transform.localScale = _handLocalScale;
    }

    // ----- Hooks for subclasses -----

    /// <summary>Point of the item (root space) that should sit at inspectSettings.centerPosition while inspected.</summary>
    protected virtual Vector3 GetInspectPivotLocal() => Vector3.zero;

    /// <summary>Root rotation (camera space) that presents the item to the camera before inspectSettings.euler is applied.</summary>
    protected virtual Quaternion GetInspectBaseRotation() => Quaternion.identity;

    /// <summary>Called right after inspection starts.</summary>
    protected virtual void OnInspectStart() { }

    /// <summary>Called when the player closes the inspection, before the return animation.</summary>
    protected virtual void OnInspectStop() { }

    /// <summary>Called every frame while moving to/from the inspect pose. progress: 0 = in hand, 1 = inspect pose.</summary>
    protected virtual void OnInspectProgressChanged(float progress, bool inspecting) { }

    /// <summary>Called when the item has fully returned to the hand.</summary>
    protected virtual void OnInspectReturned() { }

    /// <summary>Called when inspection ends abruptly (item disabled/destroyed).</summary>
    protected virtual void OnInspectEndImmediate() { }
}

using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Passport in hand. LMB (Use) starts a 3D inspection modelled on the phone modal: the passport moves
/// from the hand to the centre in front of the camera, turns so the spread faces the player and opens
/// (PassportOpenable on PassportModel, the same opening as the world passport; PassportDataPage fills
/// the inner pages and shows them while open). LMB again, RMB (Close) or Esc returns it to the hand.
/// While inspecting, movement/look/inventory are blocked through PlayerController.isDrawingMode and the
/// cursor is freed, like the old inspection; time keeps running so the opening animation plays.
/// </summary>
public class PassportHandItem : HandItemAction
{
    [Header("Passport")]
    [Tooltip("Root of the 3D passport model (PassportModel). Found by name when empty.")]
    [SerializeField] private Transform passportModel;
    [Tooltip("Opens/closes the model. Found on PassportModel when empty.")]
    [SerializeField] private PassportOpenable openable;

    [Header("Inspect Pose (camera space)")]
    [Tooltip("Where the centre of the open spread sits, in camera space (x right, y up, z forward), metres.")]
    [SerializeField] private Vector3 inspectCenterPosition = new Vector3(0f, 0f, 0.36f);
    [Tooltip("Extra rotation of the open spread relative to the camera, degrees. Zero = spread faces the camera, text upright.")]
    [SerializeField] private Vector3 inspectEuler = Vector3.zero;
    [Tooltip("Uniform scale of the whole hand item while inspecting (1 = same size as in the hand).")]
    [SerializeField] [Min(0.01f)] private float inspectScale = 1f;
    [Tooltip("Cover opening angle, degrees (PassportOpenable uses 180 for the world passport).")]
    [SerializeField] [Range(0f, 180f)] private float openAngleDegrees = 180f;

    [Header("Animation")]
    [Tooltip("Move/turn speed in full inspect transitions per second (4 = ~0.25 s each way), like the phone slide speed.")]
    [SerializeField] [Min(0f)] private float inspectSpeed = 4f;
    [Tooltip("Easing of the move/turn between the hand and the inspect pose.")]
    [SerializeField] private AnimationCurve inspectCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    [Header("Prompts")]
    [SerializeField] private string closePrompt = "[ЛКМ] Закрыть паспорт";

    private PlayerController _player;
    private Transform _model;
    private Vector3 _handLocalPosition;
    private Quaternion _handLocalRotation;
    private Vector3 _handLocalScale;
    private bool _handPoseCaptured;

    private bool _inspecting;      // wants to be inspected (target state)
    private bool _returning;       // animating back to the hand
    private float _progress;       // 0 = in hand, 1 = inspect pose
    private bool _openStarted;
    private bool _ownsDrawingMode;
    private int _openedFrame = -1;

    // Direction from the PassportInHand root to the centre of the open spread, in root space
    // (measured on the prefab: model offset (-0.0478, -0.003, 0), rot (0, 180, 0), scale 1.12).
    private Vector3 _spreadCenterLocal;
    // Root rotation (camera space) that puts the open spread face-on to the camera with upright text.
    private Quaternion _spreadFacingLocal = Quaternion.identity;
    private bool _spreadMeasured;

    public bool IsInspecting => _inspecting;

    private void Awake()
    {
        ResolveModel();
    }

    private void OnDisable()
    {
        // Slot change, drop, free hands or scene unload destroy the hand model: restore player state at once.
        EndInspectImmediate();
    }

    private void OnDestroy()
    {
        EndInspectImmediate();
    }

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

    private void Update()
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

    private void LateUpdate()
    {
        if (!_inspecting && !_returning)
            return;

        float target = _inspecting ? 1f : 0f;
        if (inspectSpeed <= 0.0001f)
            _progress = target;
        else
            _progress = Mathf.MoveTowards(_progress, target, Time.deltaTime * inspectSpeed);

        ApplyInspectPose(_progress);
        UpdateOpening();

        if (_returning && _progress <= 0f)
            FinishReturn();
    }

    public void StartInspect()
    {
        if (_inspecting)
            return;

        if (_player == null)
            _player = FindAnyObjectByType<PlayerController>();

        ResolveModel();
        CaptureHandPose();
        MeasureSpread();
        ApplyOpenAngle();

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
        }
    }

    public void StopInspect()
    {
        if (!_inspecting)
            return;

        _inspecting = false;
        _returning = true;

        if (openable != null)
            openable.SetOpen(false, instant: false);
        _openStarted = false;

        if (inspectSpeed <= 0.0001f)
        {
            _progress = 0f;
            FinishReturn();
        }
    }

    private void FinishReturn()
    {
        _returning = false;
        _progress = 0f;
        RestoreHandPose();
        if (openable != null && (openable.IsOpen || openable.Progress > 0f))
            openable.SetOpen(false, instant: true);
        ReleasePlayer();
    }

    private void EndInspectImmediate()
    {
        if (!_inspecting && !_returning && !_ownsDrawingMode)
            return;

        _inspecting = false;
        _returning = false;
        _progress = 0f;
        ReleasePlayer();
    }

    private void ReleasePlayer()
    {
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
    }

    private void UpdateOpening()
    {
        if (openable == null)
            return;

        if (_inspecting)
        {
            // Start opening once the passport is mostly in front of the camera, or immediately if the move is instant.
            if (!_openStarted && (_progress >= 0.5f || inspectSpeed <= 0.0001f))
            {
                openable.SetOpen(true, instant: false);
                _openStarted = true;
            }
        }
    }

    private void ApplyInspectPose(float progress)
    {
        Camera cam = _player != null ? _player.mainCamera : null;
        if (cam == null)
            cam = Camera.main;
        if (cam == null)
            return;

        Transform camT = cam.transform;
        Quaternion targetRot = camT.rotation * Quaternion.Euler(inspectEuler) * _spreadFacingLocal;
        Vector3 targetScale = _handLocalScale * inspectScale;
        Vector3 centerOffset = targetRot * Vector3.Scale(_spreadCenterLocal, targetScale);
        Vector3 targetPos = camT.TransformPoint(inspectCenterPosition) - centerOffset;

        Transform parent = transform.parent;
        Vector3 handPos = parent != null ? parent.TransformPoint(_handLocalPosition) : _handLocalPosition;
        Quaternion handRot = parent != null ? parent.rotation * _handLocalRotation : _handLocalRotation;

        float e = inspectCurve != null && inspectCurve.length > 0 ? inspectCurve.Evaluate(Mathf.Clamp01(progress)) : progress;
        transform.SetPositionAndRotation(
            Vector3.LerpUnclamped(handPos, targetPos, e),
            Quaternion.SlerpUnclamped(handRot, targetRot, e));
        transform.localScale = Vector3.LerpUnclamped(_handLocalScale, targetScale, e);
    }

    private void ResolveModel()
    {
        if (_model == null)
            _model = passportModel != null ? passportModel : transform.Find("PassportModel");
        if (_model == null)
            _model = transform;

        if (openable == null)
            openable = _model.GetComponent<PassportOpenable>();
        if (openable == null)
            openable = GetComponentInChildren<PassportOpenable>(true);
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

    private void ApplyOpenAngle()
    {
        if (openable == null)
            return;
        var field = typeof(PassportOpenable).GetField("openAngleDegrees",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        if (field != null)
            field.SetValue(openable, openAngleDegrees);
    }

    /// <summary>
    /// Measures the open spread on the model: its centre in root space and the root rotation (camera space)
    /// that turns the page normal toward the camera and the text top toward screen up.
    /// </summary>
    private void MeasureSpread()
    {
        if (_spreadMeasured || _model == null)
            return;

        Transform pageRight = FindDeep(_model, "PageRight");
        Transform coverBack = FindDeep(_model, "CoverBack");

        // Fallback values measured on PassportInHand.prefab.
        _spreadCenterLocal = new Vector3(-0.0043f, -0.0009f, 0.0535f);
        _spreadFacingLocal = Quaternion.Euler(-90f, 0f, 0f);

        if (pageRight == null || coverBack == null || openable == null)
        {
            _spreadMeasured = true;
            return;
        }

        float saved = openable.Progress;
        openable.SetProgress(1f);

        Bounds b = new Bounds();
        bool has = false;
        foreach (var r in _model.GetComponentsInChildren<Renderer>())
        {
            if (!has) { b = r.bounds; has = true; }
            else b.Encapsulate(r.bounds);
        }
        if (has)
            _spreadCenterLocal = transform.InverseTransformPoint(b.center);

        // Printed side of the data page is PageRight's +Y; text top points along PageRight's +X
        // (see PassportDataPage.RightTextUp).
        Vector3 normalRoot = transform.InverseTransformDirection(pageRight.up).normalized;
        Vector3 textUpRoot = transform.InverseTransformDirection(pageRight.right).normalized;

        // Rotation that maps normalRoot -> camera back (0,0,-1) and textUpRoot -> camera up (0,1,0).
        Quaternion from = Quaternion.LookRotation(normalRoot, textUpRoot);
        Quaternion to = Quaternion.LookRotation(Vector3.back, Vector3.up);
        _spreadFacingLocal = to * Quaternion.Inverse(from);

        openable.SetProgress(saved);
        _spreadMeasured = true;
    }

    private static Transform FindDeep(Transform parent, string childName)
    {
        if (parent.name == childName)
            return parent;
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform found = FindDeep(parent.GetChild(i), childName);
            if (found != null)
                return found;
        }
        return null;
    }
}

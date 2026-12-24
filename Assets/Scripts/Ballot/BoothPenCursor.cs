using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Turns the booth's ballpoint pen into a temporary 3D cursor while the voter fills in the ballot
/// on the booth table. <see cref="BallotBoothInteractable"/> calls <see cref="Begin"/> when the
/// booth interaction starts and <see cref="End"/> when it finishes.
///
/// Sequence: the pen slides back out of its stand along its own axis, flies to the cursor point on
/// the ballot while turning into the writing pose (tip-to-cap direction = voter's right + up +
/// toward the voter, i.e. the (1, 1, 1) diagonal), follows the mouse cursor, and on finish flies
/// back above the stand and slides back in along its axis.
///
/// The pen root is its tip (prefab origin), and the tip-to-cap axis is local +Y.
/// Pen colliders are disabled while the pen is away from the stand so it never blocks the
/// checkbox raycasts; the system cursor is hidden while the pen acts as the cursor.
/// </summary>
[DisallowMultipleComponent]
public class BoothPenCursor : MonoBehaviour
{
    private enum PenState
    {
        Docked,
        PullingOut,
        MovingToCursor,
        FollowingCursor,
        ReturningAboveStand,
        Inserting
    }

    [Header("Pen Geometry")]
    [Tooltip("Local direction from the pen tip to the cap. The BallpointPen prefab tip is at the origin and the body runs along local +Y.")]
    [SerializeField] private Vector3 tipToCapLocalAxis = Vector3.up;
    [Tooltip("Distance (metres) the pen slides back along its axis to leave the stand. The stand hole is ~22 mm deep along the pen axis.")]
    [SerializeField] private float pullDistance = 0.06f;

    [Header("Phase Durations (seconds)")]
    [SerializeField] private float pullOutDuration = 0.16f;
    [SerializeField] private float moveToCursorDuration = 0.22f;
    [SerializeField] private float returnDuration = 0.22f;
    [SerializeField] private float insertDuration = 0.16f;

    [Header("Cursor Following")]
    [Tooltip("Gap (metres) between the pen tip and the ballot surface along the surface normal.")]
    [SerializeField] private float surfaceOffset = 0.0015f;
    [Tooltip("Exponential smoothing rate for following the cursor (higher = snappier, 0 = no smoothing).")]
    [SerializeField] private float followSharpness = 40f;
    [Tooltip("Half-size (metres, booth-local X and Z) of the area around the ballot centre the pen tip is kept inside.")]
    [SerializeField] private Vector2 cursorAreaHalfExtents = new Vector2(0.2f, 0.22f);

    private PenState _state = PenState.Docked;
    private bool _restCaptured;
    private Vector3 _restPosition;
    private Quaternion _restRotation;

    private bool _cursorHidden;
    private bool _ending;
    private float _extraElevation;
    private float _targetExtraElevation;
    private Collider[] _colliders;
    private bool[] _colliderWasEnabled;

    private Camera _camera;
    private Transform _booth;
    private Transform _surface;
    private Vector3 _areaCenterLocal;
    private Vector3 _lastCursorTarget;
    private bool _hasCursorTarget;

    private Vector3 _phaseStartTip;
    private Quaternion _phaseStartRotation;
    private float _phaseElapsed;
    private float _phaseDuration;

    /// <summary>True while the pen is out of its stand or moving.</summary>
    public bool IsActive => _state != PenState.Docked;

    private Vector3 TipToCapAxis => tipToCapLocalAxis.sqrMagnitude > 1e-8f ? tipToCapLocalAxis.normalized : Vector3.up;

    /// <summary>World tip position: the pen root is the tip.</summary>
    private Vector3 TipPosition => transform.position;

    private Vector3 PullAxis => (_restRotation * TipToCapAxis).normalized;

    private Vector3 PulledOutTip => _restPosition + PullAxis * Mathf.Max(0f, pullDistance);

    private void Awake()
    {
        CaptureRestPose();
    }

    private void CaptureRestPose()
    {
        if (_restCaptured)
            return;
        _restPosition = transform.position;
        _restRotation = transform.rotation;
        _restCaptured = true;
    }

    /// <summary>
    /// Starts (or resumes) using the pen as the cursor.
    /// </summary>
    /// <param name="camera">Camera whose screen point the cursor ray is cast from.</param>
    /// <param name="booth">Booth root; defines the voter's frame and the clamp area.</param>
    /// <param name="ballotSurface">Placed ballot; its position and up define the writing plane. Falls back to the booth table top.</param>
    /// <param name="areaCenterLocal">Centre of the clamp area in booth-local space (the ballot centre).</param>
    public void Begin(Camera camera, Transform booth, Transform ballotSurface, Vector3 areaCenterLocal)
    {
        if (camera == null || booth == null)
            return;

        CaptureRestPose();
        _camera = camera;
        _booth = booth;
        _surface = ballotSurface;
        _areaCenterLocal = areaCenterLocal;
        _ending = false;

        SetCollidersEnabled(false);
        HideSystemCursor();

        switch (_state)
        {
            case PenState.Docked:
                StartPhase(PenState.PullingOut, pullOutDuration);
                break;
            case PenState.Inserting:
                // Still sliding back into the stand: slide out again from where the pen is now.
                StartPhase(PenState.PullingOut, pullOutDuration * PullOutFraction());
                break;
            case PenState.ReturningAboveStand:
                // Still flying back: turn around toward the cursor from the current pose.
                StartPhase(PenState.MovingToCursor, moveToCursorDuration);
                break;
        }
    }

    /// <summary>Stops using the pen as the cursor and plays the return animation back into the stand.</summary>
    /// <summary>
    /// Extra lift (metres) of the pen tip along the ballot normal, e.g. while hovering the pen stand.
    /// The tip moves to it smoothly; it is reset when the pen returns to the stand.
    /// </summary>
    public void SetExtraElevation(float meters)
    {
        _targetExtraElevation = Mathf.Max(0f, meters);
    }

    /// <summary>Stops using the pen as the cursor and plays the return animation back into the stand.</summary>
    public void End()
    {
        // Voting is over: stop controlling the system cursor so the booth can lock it again.
        _ending = true;
        _cursorHidden = false;
        _targetExtraElevation = 0f;
        switch (_state)
        {
            case PenState.PullingOut:
                // Still on the stand axis: slide straight back in.
                StartPhase(PenState.Inserting, insertDuration * PullOutFraction());
                break;
            case PenState.MovingToCursor:
            case PenState.FollowingCursor:
                StartPhase(PenState.ReturningAboveStand, returnDuration);
                break;
        }
    }

    private float PullOutFraction()
    {
        float distance = Mathf.Max(0.001f, pullDistance);
        float along = Vector3.Dot(TipPosition - _restPosition, PullAxis);
        return Mathf.Clamp01(along / distance);
    }

    private void StartPhase(PenState state, float duration)
    {
        _state = state;
        _phaseStartTip = TipPosition;
        _phaseStartRotation = transform.rotation;
        _phaseElapsed = 0f;
        _phaseDuration = Mathf.Max(0f, duration);
    }

    private float AdvancePhase()
    {
        _phaseElapsed += Time.deltaTime;
        if (_phaseDuration <= 1e-5f)
            return 1f;
        float t = Mathf.Clamp01(_phaseElapsed / _phaseDuration);
        return t * t * (3f - 2f * t);
    }

    private void LateUpdate()
    {
        if (_state == PenState.Docked)
            return;

        if (_cursorHidden && !_ending)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = false;
        }

        float elevationBlend = followSharpness <= 0f ? 1f : 1f - Mathf.Exp(-followSharpness * Time.deltaTime);
        _extraElevation = Mathf.Lerp(_extraElevation, _targetExtraElevation, elevationBlend);
        if (Mathf.Abs(_extraElevation - _targetExtraElevation) < 1e-5f)
            _extraElevation = _targetExtraElevation;

        switch (_state)
        {
            case PenState.PullingOut:
            {
                float s = AdvancePhase();
                SetTipPose(Vector3.Lerp(_phaseStartTip, PulledOutTip, s), _restRotation);
                if (s >= 1f)
                    StartPhase(PenState.MovingToCursor, moveToCursorDuration);
                break;
            }
            case PenState.MovingToCursor:
            {
                float s = AdvancePhase();
                SetTipPose(
                    Vector3.Lerp(_phaseStartTip, ComputeCursorTarget(), s),
                    Quaternion.Slerp(_phaseStartRotation, ComputeWritingRotation(), s));
                if (s >= 1f)
                    _state = PenState.FollowingCursor;
                break;
            }
            case PenState.FollowingCursor:
            {
                float k = followSharpness <= 0f ? 1f : 1f - Mathf.Exp(-followSharpness * Time.deltaTime);
                SetTipPose(
                    Vector3.Lerp(TipPosition, ComputeCursorTarget(), k),
                    Quaternion.Slerp(transform.rotation, ComputeWritingRotation(), k));
                break;
            }
            case PenState.ReturningAboveStand:
            {
                float s = AdvancePhase();
                SetTipPose(
                    Vector3.Lerp(_phaseStartTip, PulledOutTip, s),
                    Quaternion.Slerp(_phaseStartRotation, _restRotation, s));
                if (s >= 1f)
                {
                    StartPhase(PenState.Inserting, insertDuration);
                }
                break;
            }
            case PenState.Inserting:
            {
                float s = AdvancePhase();
                SetTipPose(Vector3.Lerp(_phaseStartTip, _restPosition, s), _restRotation);
                if (s >= 1f)
                    Dock();
                break;
            }
        }
    }

    private void SetTipPose(Vector3 tip, Quaternion rotation)
    {
        transform.SetPositionAndRotation(tip, rotation);
    }

    private void Dock()
    {
        SetTipPose(_restPosition, _restRotation);
        _state = PenState.Docked;
        SetCollidersEnabled(true);
        // The system cursor is not restored here: the return animation can finish while the booth
        // camera is still flying back, and showing the cursor then would flash it on screen.
        // BallotBoothInteractable decides the cursor state (it locks and hides it when control
        // returns to the player, or shows it when the booth has no pen).
        _cursorHidden = false;
        _ending = false;
        _extraElevation = 0f;
        _targetExtraElevation = 0f;
        _surface = null;
    }

    /// <summary>
    /// Point under the mouse cursor on the ballot plane, clamped to the cursor area and lifted by
    /// <see cref="surfaceOffset"/> along the plane normal.
    /// </summary>
    private Vector3 ComputeCursorTarget()
    {
        if (_booth == null)
            return _hasCursorTarget ? _lastCursorTarget : PulledOutTip;

        Vector3 normal = _surface != null ? _surface.up : _booth.up;
        Vector3 planePoint = _surface != null ? _surface.position : _booth.TransformPoint(_areaCenterLocal);

        Mouse mouse = Mouse.current;
        if (_camera != null && mouse != null)
        {
            Ray ray = _camera.ScreenPointToRay(mouse.position.ReadValue());
            var plane = new Plane(normal, planePoint);
            if (plane.Raycast(ray, out float enter) && enter > 0f)
            {
                Vector3 hit = ray.GetPoint(enter);
                Vector3 local = _booth.InverseTransformPoint(hit);
                local.x = Mathf.Clamp(local.x, _areaCenterLocal.x - cursorAreaHalfExtents.x, _areaCenterLocal.x + cursorAreaHalfExtents.x);
                local.z = Mathf.Clamp(local.z, _areaCenterLocal.z - cursorAreaHalfExtents.y, _areaCenterLocal.z + cursorAreaHalfExtents.y);
                hit = _booth.TransformPoint(local);
                // Keep the clamped point on the plane.
                hit -= normal * Vector3.Dot(hit - planePoint, normal);
                _lastCursorTarget = hit + normal * (surfaceOffset + _extraElevation);
                _hasCursorTarget = true;
            }
        }

        if (!_hasCursorTarget)
            return planePoint + normal * (surfaceOffset + _extraElevation);
        // The cached point already includes the elevation of the frame it was computed in; refresh it.
        Vector3 cached = _lastCursorTarget - normal * Vector3.Dot(_lastCursorTarget - planePoint, normal);
        return cached + normal * (surfaceOffset + _extraElevation);
    }

    /// <summary>
    /// Writing pose: the tip-to-cap axis points along (right + up + toward voter) in the voter's frame,
    /// derived from the booth orientation so every booth looks the same regardless of its world rotation.
    /// </summary>
    private Quaternion ComputeWritingRotation()
    {
        Vector3 up = Vector3.up;
        Vector3 towardVoter;
        Vector3 right;
        if (_booth != null)
        {
            up = _booth.up;
            // The voter stands on the booth-local +Z side and looks toward -Z.
            towardVoter = Vector3.ProjectOnPlane(_booth.forward, up).normalized;
            right = Vector3.Cross(up, -towardVoter).normalized;
        }
        else if (_camera != null)
        {
            right = Vector3.ProjectOnPlane(_camera.transform.right, up).normalized;
            towardVoter = -Vector3.Cross(up, right).normalized;
        }
        else
        {
            return transform.rotation;
        }

        Vector3 direction = (right + up.normalized + towardVoter).normalized;
        if (direction.sqrMagnitude < 1e-6f)
            return transform.rotation;

        Vector3 currentAxis = transform.rotation * TipToCapAxis;
        return Quaternion.FromToRotation(currentAxis, direction) * transform.rotation;
    }

    private void SetCollidersEnabled(bool enabled)
    {
        if (!enabled)
        {
            if (_colliders == null)
            {
                _colliders = GetComponentsInChildren<Collider>(true);
                _colliderWasEnabled = new bool[_colliders.Length];
                for (int i = 0; i < _colliders.Length; i++)
                    _colliderWasEnabled[i] = _colliders[i] != null && _colliders[i].enabled;
            }

            for (int i = 0; i < _colliders.Length; i++)
            {
                if (_colliders[i] != null)
                    _colliders[i].enabled = false;
            }
            return;
        }

        if (_colliders == null)
            return;
        for (int i = 0; i < _colliders.Length; i++)
        {
            if (_colliders[i] != null)
                _colliders[i].enabled = _colliderWasEnabled[i];
        }
    }

    private void HideSystemCursor()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = false;
        _cursorHidden = true;
    }


    private void OnDisable()
    {
        if (_state != PenState.Docked && _restCaptured)
            SetTipPose(_restPosition, _restRotation);
        _state = PenState.Docked;
        SetCollidersEnabled(true);
        _cursorHidden = false;
        _ending = false;
        _extraElevation = 0f;
        _targetExtraElevation = 0f;
    }
}

using UnityEngine;

/// <summary>
/// Positions the handheld phone prop relative to the gameplay camera without parenting under
/// <see cref="Camera"/> — Unity's Scene view skips renderers under active camera transforms.
/// The shown pose comes from the shared <see cref="CameraInspectSettings"/> (centerPosition / euler / scale).
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(-100)]
public class PhoneViewCameraAnchor : MonoBehaviour, ISerializationCallbackReceiver
{
    [SerializeField] private Transform cameraTransform;
    [SerializeField] private CameraInspectSettings viewSettings = CameraInspectSettings.CreatePhoneViewDefaults();
    [Tooltip("How far the phone starts below its final pose, in camera-local metres, while hidden.")]
    [SerializeField] private float hiddenSlideDistance = 0.32f;

    // Legacy pose fields (before CameraInspectSettings). Kept hidden only to migrate already serialized prefabs/scenes.
    [SerializeField, HideInInspector] private Vector3 offsetLocalPosition = new Vector3(0f, 0f, 0.45f);
    [SerializeField, HideInInspector] private Vector3 offsetLocalEuler = new Vector3(90f, 180f, 0f);
    [SerializeField, HideInInspector] private float uniformScale = 1f;
    [SerializeField, HideInInspector] private bool viewSettingsMigrated;

    private float _slideProgress = 1f;
    private float _slideTarget = 1f;
    private float _slideSpeed;
    private bool _slideAnimating;

    public bool IsAnimating => _slideAnimating;
    public float SlideProgress => _slideProgress;
    public Transform CameraTransform => cameraTransform;
    public CameraInspectSettings ViewSettings => viewSettings;

    public void Configure(Transform gameplayCamera, Vector3 localPosition, Vector3 localEuler, float scale)
    {
        cameraTransform = gameplayCamera;
        viewSettings.centerPosition = localPosition;
        viewSettings.euler = localEuler;
        viewSettings.scale = scale;
        viewSettingsMigrated = true;
        ApplyPose();
    }

    public void OnBeforeSerialize()
    {
    }

    public void OnAfterDeserialize()
    {
        if (viewSettingsMigrated)
            return;

        // Data saved before CameraInspectSettings: carry the old pose over unchanged.
        // Plain data only (deserialization may run off the main thread): pose from the legacy fields,
        // the rest are defaults the phone anchor does not use (zoom/slide live on PlayerController).
        CameraInspectSettings migrated = default;
        migrated.transitionSpeed = 6f;
        migrated.curve = new AnimationCurve(
            new Keyframe(0f, 0f, 0f, 0f),
            new Keyframe(1f, 1f, 0f, 0f));
        migrated.enableZoom = true;
        migrated.zoomedFov = 21f;
        migrated.fovLerpSpeed = 12f;
        migrated.centerPosition = offsetLocalPosition;
        migrated.euler = offsetLocalEuler;
        migrated.scale = uniformScale;
        viewSettings = migrated;
        viewSettingsMigrated = true;
    }

    /// <summary>
    /// Jumps the phone straight to its shown/hidden pose (no animation).
    /// </summary>
    public void SnapVisible(bool visible)
    {
        _slideProgress = visible ? 1f : 0f;
        _slideTarget = _slideProgress;
        _slideAnimating = false;
        ApplyPose();
    }

    /// <summary>
    /// Starts sliding toward the shown (progress 1) or hidden (progress 0) pose.
    /// Reversing mid-slide continues from the current progress. Unscaled time so the
    /// open animation still runs while <c>timeScale</c> is 0.
    /// </summary>
    public void AnimateToVisible(bool visible, float speed)
    {
        _slideTarget = visible ? 1f : 0f;
        _slideSpeed = speed;

        if (_slideSpeed <= 0.0001f || Mathf.Approximately(_slideProgress, _slideTarget))
        {
            SnapVisible(visible);
            return;
        }

        _slideAnimating = true;
    }

    private void Awake()
    {
        if (cameraTransform == null)
        {
            var cam = GetComponentInParent<Camera>();
            if (cam != null)
                cameraTransform = cam.transform;
        }
    }

    private void Update()
    {
        if (!_slideAnimating)
            return;

        _slideProgress = Mathf.MoveTowards(
            _slideProgress,
            _slideTarget,
            Time.unscaledDeltaTime * _slideSpeed);

        if (Mathf.Approximately(_slideProgress, _slideTarget))
        {
            _slideProgress = _slideTarget;
            _slideAnimating = false;
        }
    }

    private void LateUpdate()
    {
        ApplyPose();
    }

    private void ApplyPose()
    {
        if (cameraTransform == null)
            return;

        Vector3 slideOffset = Vector3.down * (hiddenSlideDistance * (1f - _slideProgress));
        viewSettings.ComputeCameraWorldPose(
            cameraTransform,
            Vector3.zero,
            Quaternion.identity,
            Vector3.one,
            slideOffset,
            out Vector3 worldPosition,
            out Quaternion worldRotation);

        transform.SetPositionAndRotation(worldPosition, worldRotation);
        transform.localScale = Vector3.one * viewSettings.scale;
    }
}

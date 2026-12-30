using System;
using UnityEngine;
using UnityEngine.InputSystem;

public enum MenuView
{
    MainSheet,
    CreditsSheet,
    ExitSlip,
    SettingsPhone,
    PhotoCorner
}

/// <summary>
/// Flies the menu camera between named anchors, with an optional idle mouse parallax.
/// </summary>
[DisallowMultipleComponent]
public class MenuCameraRig : MonoBehaviour
{
    [Serializable]
    public struct Anchor
    {
        public MenuView view;
        public Transform point;
        public float fieldOfView;
        public bool parallax;
    }

    [SerializeField] private Camera menuCamera;
    [SerializeField] private Anchor[] anchors;

    [Header("Flight")]
    [SerializeField] private float duration = 0.65f;
    [SerializeField] private AnimationCurve curve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    [Header("Parallax")]
    [SerializeField] private bool parallaxEnabled = true;
    [SerializeField] private float parallaxDegrees = 0.6f;
    [SerializeField] private float parallaxSharpness = 6f;

    private Anchor _target;
    private Vector3 _fromPosition;
    private Quaternion _fromRotation;
    private float _fromFov;
    private float _progress = 1f;
    private Vector2 _parallax;
    private Action _onArrived;

    public bool IsMoving => _progress < 1f;

    public void SnapTo(MenuView view)
    {
        if (menuCamera == null || !TryGetAnchor(view, out _target))
            return;

        _progress = 1f;
        _onArrived = null;
        _parallax = Vector2.zero;
        menuCamera.transform.SetPositionAndRotation(_target.point.position, _target.point.rotation);
        menuCamera.fieldOfView = _target.fieldOfView;
    }

    /// <summary>Starts a flight from the current pose, so an ongoing flight can be redirected.</summary>
    public void MoveTo(MenuView view, Action onArrived = null)
    {
        if (menuCamera == null || !TryGetAnchor(view, out _target))
            return;

        _fromPosition = menuCamera.transform.position;
        _fromRotation = menuCamera.transform.rotation;
        _fromFov = menuCamera.fieldOfView;
        _progress = 0f;
        _parallax = Vector2.zero;
        _onArrived = onArrived;
    }

    private void LateUpdate()
    {
        if (menuCamera == null || _target.point == null)
            return;

        if (IsMoving)
        {
            float step = duration > 0.01f ? Time.unscaledDeltaTime / duration : 1f;
            _progress = Mathf.Clamp01(_progress + step);
            float k = curve.Evaluate(_progress);
            menuCamera.transform.SetPositionAndRotation(
                Vector3.LerpUnclamped(_fromPosition, _target.point.position, k),
                Quaternion.SlerpUnclamped(_fromRotation, _target.point.rotation, k));
            menuCamera.fieldOfView = Mathf.LerpUnclamped(_fromFov, _target.fieldOfView, k);

            if (_progress >= 1f)
            {
                Action arrived = _onArrived;
                _onArrived = null;
                arrived?.Invoke();
            }

            return;
        }

        ApplyParallax();
    }

    private void ApplyParallax()
    {
        Vector2 wanted = Vector2.zero;
        if (parallaxEnabled && _target.parallax && Mouse.current != null && Screen.width > 0 && Screen.height > 0)
        {
            Vector2 mouse = Mouse.current.position.ReadValue();
            wanted.x = Mathf.Clamp(mouse.x / Screen.width * 2f - 1f, -1f, 1f);
            wanted.y = Mathf.Clamp(mouse.y / Screen.height * 2f - 1f, -1f, 1f);
        }

        _parallax = Vector2.Lerp(_parallax, wanted, 1f - Mathf.Exp(-parallaxSharpness * Time.unscaledDeltaTime));
        menuCamera.transform.rotation = _target.point.rotation
            * Quaternion.Euler(-_parallax.y * parallaxDegrees, _parallax.x * parallaxDegrees, 0f);
    }

    private bool TryGetAnchor(MenuView view, out Anchor anchor)
    {
        for (int i = 0; anchors != null && i < anchors.Length; i++)
        {
            if (anchors[i].view == view && anchors[i].point != null)
            {
                anchor = anchors[i];
                return true;
            }
        }

        Debug.LogError("MenuCameraRig: no anchor for " + view, this);
        anchor = default;
        return false;
    }
}

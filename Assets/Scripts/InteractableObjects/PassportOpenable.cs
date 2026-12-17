using System.Collections;
using UnityEngine;

/// <summary>
/// Book-like open/close for the Shared Passport.
/// Rotates <see cref="hinge"/> (CoverFront mesh, pivot at spine) around
/// <see cref="hingeLocalAxis"/>. Implements <see cref="IInteractable"/> for E toggle.
/// </summary>
public class PassportOpenable : MonoBehaviour, IInteractable
{
    [SerializeField] private Transform hinge;
    [SerializeField] private float closedAngleDegrees;
    [SerializeField] [Range(-180f, 180f)] private float openAngleDegrees = -180f;
    [SerializeField] private Vector3 hingeLocalAxis = Vector3.forward;
    [SerializeField] private bool startOpen;
    [SerializeField] private string openPromptText = "[E] Open passport";
    [SerializeField] private string closePromptText = "[E] Close passport";
    [Tooltip("Spine fillet — hidden while open so it does not stick out as a bar.")]
    [SerializeField] private GameObject hideWhenOpen;
    [SerializeField] [Min(0.05f)] private float openCloseDuration = 0.45f;
    [SerializeField] private AnimationCurve openCloseCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    private Quaternion _closedLocalRotation = Quaternion.identity;
    private bool _closedCaptured;
    private bool _isOpen;
    private Coroutine _animateRoutine;

    public bool IsOpen => _isOpen;
    public Transform Hinge => hinge;

    private void Awake()
    {
        ResolveHinge();
        ResolveHideWhenOpen();
        CaptureClosed();
        SetOpen(startOpen, instant: true);
    }

    public string GetInteractPrompt()
    {
        return _isOpen ? closePromptText : openPromptText;
    }

    public void Interact(PlayerController player)
    {
        Toggle();
        if (player != null && player.interactionPromptText != null)
            player.interactionPromptText.text = GetInteractPrompt();
    }

    private void ResolveHinge()
    {
        if (hinge != null)
            return;

        // Prefer CoverFront (current FBX); fall back to legacy Empty named Hinge.
        hinge = FindDeep(transform, "CoverFront")
                ?? FindDeep(transform, "Hinge");
    }

    private void ResolveHideWhenOpen()
    {
        if (hideWhenOpen != null)
            return;

        Transform spine = FindDeep(transform, "Spine");
        if (spine != null)
            hideWhenOpen = spine.gameObject;
    }

    private static Transform FindDeep(Transform parent, string name)
    {
        if (parent.name == name)
            return parent;
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform found = FindDeep(parent.GetChild(i), name);
            if (found != null)
                return found;
        }

        return null;
    }

    private void CaptureClosed()
    {
        if (hinge == null || _closedCaptured)
            return;

        _closedLocalRotation = hinge.localRotation;
        _closedCaptured = true;
    }

    public void Toggle()
    {
        SetOpen(!_isOpen, instant: false);
    }

    public void SetOpen(bool open, bool instant = true)
    {
        ResolveHinge();
        ResolveHideWhenOpen();
        CaptureClosed();
        _isOpen = open;

        if (hinge == null)
        {
            if (hideWhenOpen != null)
                hideWhenOpen.SetActive(!open);
            return;
        }

        float angle = open ? openAngleDegrees : closedAngleDegrees;
        Quaternion target = _closedLocalRotation * Quaternion.AngleAxis(angle, hingeLocalAxis.normalized);

        if (_animateRoutine != null)
        {
            StopCoroutine(_animateRoutine);
            _animateRoutine = null;
        }

        if (instant || openCloseDuration <= 0.001f || !isActiveAndEnabled)
        {
            hinge.localRotation = target;
            if (hideWhenOpen != null)
                hideWhenOpen.SetActive(!open);
            return;
        }

        _animateRoutine = StartCoroutine(AnimateOpenClose(target, open));
    }

    private IEnumerator AnimateOpenClose(Quaternion targetLocalRotation, bool opening)
    {
        Quaternion start = hinge.localRotation;
        // Hide spine as soon as opening starts; show again only when fully closed.
        if (opening && hideWhenOpen != null)
            hideWhenOpen.SetActive(false);

        float duration = Mathf.Max(0.05f, openCloseDuration);
        float t = 0f;
        while (t < 1f)
        {
            t += Time.deltaTime / duration;
            float u = openCloseCurve != null ? openCloseCurve.Evaluate(Mathf.Clamp01(t)) : Mathf.SmoothStep(0f, 1f, t);
            hinge.localRotation = Quaternion.Slerp(start, targetLocalRotation, u);
            yield return null;
        }

        hinge.localRotation = targetLocalRotation;
        if (!opening && hideWhenOpen != null)
            hideWhenOpen.SetActive(true);
        _animateRoutine = null;
    }
}

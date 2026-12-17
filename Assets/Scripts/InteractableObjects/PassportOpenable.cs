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

    private Quaternion _closedLocalRotation = Quaternion.identity;
    private bool _closedCaptured;
    private bool _isOpen;

    public bool IsOpen => _isOpen;
    public Transform Hinge => hinge;

    private void Awake()
    {
        ResolveHinge();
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
        SetOpen(!_isOpen);
    }

    public void SetOpen(bool open, bool instant = true)
    {
        ResolveHinge();
        CaptureClosed();
        _isOpen = open;
        if (hinge == null)
            return;

        float angle = open ? openAngleDegrees : closedAngleDegrees;
        Quaternion target = _closedLocalRotation * Quaternion.AngleAxis(angle, hingeLocalAxis.normalized);
        if (instant)
            hinge.localRotation = target;
    }
}

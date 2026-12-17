using UnityEngine;

/// <summary>
/// Book-like open/close for the Shared Passport art hierarchy.
/// Expects a child named Hinge (CoverFront / pages parented under it).
/// Implements <see cref="IInteractable"/> so E toggles open/closed via the Body collider
/// (resolved with GetComponentInParent from the Visual+Colliders wrapper).
/// </summary>
public class PassportOpenable : MonoBehaviour, IInteractable
{
    [SerializeField] private Transform hinge;
    [SerializeField] private float closedAngleDegrees;
    [SerializeField] [Range(-180f, 180f)] private float openAngleDegrees = -165f;
    [SerializeField] private Vector3 hingeLocalAxis = Vector3.forward;
    [SerializeField] private bool startOpen;
    [SerializeField] private string openPromptText = "[E] Open passport";
    [SerializeField] private string closePromptText = "[E] Close passport";

    private Quaternion _closedLocalRotation = Quaternion.identity;
    private bool _closedCaptured;
    private bool _isOpen;

    public bool IsOpen => _isOpen;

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

        hinge = transform.Find("Visual/Passport/Hinge")
                ?? transform.Find("Passport/Hinge")
                ?? transform.Find("Hinge");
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

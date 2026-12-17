using UnityEngine;

/// <summary>
/// Seat the player can sit on via Interact (E). While seated, Jump (Space) stands up
/// instead of jumping — see <see cref="PlayerSitHandler"/>.
/// Place on the furniture wrapper root (Visual+Colliders) so raycasts on Body hit this via
/// <c>GetComponentInParent</c>.
/// </summary>
[DisallowMultipleComponent]
public class SitInteractable : MonoBehaviour, IInteractable
{
    [Header("Prompts")]
    [SerializeField] private string sitPromptText = "[E] Сесть";
    [SerializeField] private string occupiedPromptText = "";

    [Header("Anchors")]
    [Tooltip("Player root is placed here when sitting. If empty, a SitAnchor child is used or created at runtime.")]
    [SerializeField] private Transform sitAnchor;

    [Tooltip("World offset from sitAnchor used when standing (so the player clears the furniture).")]
    [SerializeField] private Vector3 standLocalOffset = new Vector3(0f, 0f, 0.65f);

    [Tooltip("Main Camera local Y while seated on this seat. Standing prefab cam ≈ 1.55. Sofa ≈ 1.18; chairs sit lower.")]
    [SerializeField] private float seatedCameraLocalY = 1.18f;

    [Header("Sofa TV zoom")]
    [Tooltip("When true and the player is seated here, looking at a TV applies camera FOV zoom.")]
    [SerializeField] private bool enableSofaTvZoom;

    [Tooltip("Optional explicit TV root. If empty, finds TvScreenPresenter in the scene.")]
    [SerializeField] private Transform tvTarget;

    public bool EnableSofaTvZoom => enableSofaTvZoom;
    public Transform TvTarget => tvTarget;
    public Transform SitAnchor => sitAnchor != null ? sitAnchor : transform;
    public float SeatedCameraLocalY => seatedCameraLocalY;

    public string GetInteractPrompt()
    {
        if (PlayerSitHandler.IsAnyPlayerSittingOn(this))
            return occupiedPromptText;
        return sitPromptText;
    }

    public void Interact(PlayerController player)
    {
        if (player == null)
            return;

        PlayerSitHandler sitHandler = player.SitHandler;
        if (sitHandler == null)
            return;

        if (sitHandler.IsSitting)
        {
            if (sitHandler.CurrentSeat == this)
                sitHandler.StandUp();
            return;
        }

        sitHandler.SitDown(this);
    }

    /// <summary>World pose for the player CharacterController root while seated.</summary>
    public void GetSitPose(out Vector3 position, out Quaternion rotation)
    {
        Transform anchor = SitAnchor;
        position = anchor.position;
        rotation = anchor.rotation;
    }

    /// <summary>World pose to restore when standing (in front of the seat).</summary>
    public void GetStandPose(out Vector3 position, out Quaternion rotation)
    {
        Transform anchor = SitAnchor;
        position = anchor.TransformPoint(standLocalOffset);
        position.y = anchor.position.y; // keep feet on floor-ish; caller may snap
        rotation = Quaternion.LookRotation(
            Vector3.ProjectOnPlane(anchor.forward, Vector3.up).normalized,
            Vector3.up);
        if (rotation == Quaternion.identity && standLocalOffset.sqrMagnitude > 0.001f)
        {
            Vector3 away = Vector3.ProjectOnPlane(standLocalOffset, Vector3.up);
            if (away.sqrMagnitude > 0.001f)
                rotation = Quaternion.LookRotation(away.normalized, Vector3.up);
        }
    }

#if UNITY_EDITOR
    public void EditorAssignAnchors(Transform sit, Transform tv, bool sofaZoom, Vector3 standOffset)
    {
        sitAnchor = sit;
        tvTarget = tv;
        enableSofaTvZoom = sofaZoom;
        standLocalOffset = standOffset;
    }
#endif

    private void OnDrawGizmosSelected()
    {
        Transform anchor = SitAnchor;
        if (anchor == null)
            return;

        Gizmos.color = new Color(0.2f, 0.85f, 1f, 0.9f);
        Gizmos.DrawWireSphere(anchor.position, 0.08f);
        Gizmos.DrawLine(anchor.position, anchor.position + anchor.forward * 0.45f);

        if (enableSofaTvZoom && tvTarget != null)
        {
            Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.8f);
            Gizmos.DrawLine(anchor.position + Vector3.up * 0.5f, tvTarget.position);
        }
    }
}

using UnityEngine;

/// <summary>
/// Which PoseTest bake a seat uses when the player sits.
/// </summary>
public enum BakedSitPoseId
{
    None = 0,
    Sofa = 1,
    OfficeChair = 2
}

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

    [Tooltip("Horizontal distance in meters from sitAnchor to the stand/approach point in front of the seat along the seated body's true facing. XZ magnitude is used; furniture scale is ignored.")]
    [SerializeField] private Vector3 standLocalOffset = new Vector3(0f, 0f, 0.65f);

    [Tooltip("Fallback Main Camera local Y while seated. Standing prefab cam ≈ 1.55. A baked sit pose raises the camera to the character eye line.")]
    [SerializeField] private float seatedCameraLocalY = 1.18f;

    [Tooltip("Pose baked from PoseTest. Sofa and office chair use their tuned sit poses.")]
    [SerializeField] private BakedSitPoseId bakedSitPose;

    [Header("Sofa TV zoom")]
    [Tooltip("When true and the player is seated here, looking at a TV applies camera FOV zoom.")]
    [SerializeField] private bool enableSofaTvZoom;

    [Tooltip("Optional explicit TV root. If empty, finds TvScreenPresenter in the scene.")]
    [SerializeField] private Transform tvTarget;

    public bool EnableSofaTvZoom => enableSofaTvZoom;
    public Transform TvTarget => tvTarget;
    public Transform SitAnchor => sitAnchor != null ? sitAnchor : transform;
    public float SeatedCameraLocalY => seatedCameraLocalY;
    public BakedSitPoseId BakedSitPose => bakedSitPose;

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

    /// <summary>
    /// Flat world forward direction of the character's actual seated body.
    /// Baked poses can face differently from SitAnchor (office-chair anchors look at the desk
    /// while the baked body faces the chair's own front), so approach/stand poses must use
    /// the baked body facing, not the anchor forward.
    /// </summary>
    public Vector3 GetSeatedBodyFacing()
    {
        Vector3 facing = Vector3.zero;

        if (bakedSitPose != BakedSitPoseId.None)
        {
            SitPoseLibrary library = SitPoseLibrary.Load();
            SitPoseBake bake = library != null ? library.Get(bakedSitPose, IsFemale()) : null;
            if (bake != null && bake.IsValid)
            {
                Quaternion seatedRotation = transform.rotation * bake.characterLocalRotation;
                facing = Vector3.ProjectOnPlane(seatedRotation * Vector3.forward, Vector3.up);
            }
        }

        if (facing.sqrMagnitude < 0.0001f)
            facing = Vector3.ProjectOnPlane(SitAnchor.forward, Vector3.up);
        if (facing.sqrMagnitude < 0.0001f)
            facing = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
        if (facing.sqrMagnitude < 0.0001f)
            facing = Vector3.forward;

        return facing.normalized;
    }

    /// <summary>World pose for the player CharacterController root while seated.</summary>
    public void GetSitPose(out Vector3 position, out Quaternion rotation)
    {
        Transform anchor = SitAnchor;
        position = anchor.position;
        rotation = Quaternion.LookRotation(GetSeatedBodyFacing(), Vector3.up);
    }

    /// <summary>
    /// World pose in front of the seat where the character approaches from and remains standing.
    /// The distance is measured in world meters along the seated body's true facing so
    /// scaled furniture does not push the point far away from the seat.
    /// </summary>
    public void GetStandPose(out Vector3 position, out Quaternion rotation)
    {
        Transform anchor = SitAnchor;
        Vector3 facing = GetSeatedBodyFacing();
        float distance = new Vector2(standLocalOffset.x, standLocalOffset.z).magnitude;
        if (distance < 0.05f)
            distance = 0.65f;

        position = anchor.position + facing * distance;
        position.y = anchor.position.y; // caller snaps to floor height
        rotation = Quaternion.LookRotation(facing, Vector3.up);
    }

    private static bool IsFemale()
    {
        string sex = PlayerData.Instance != null ? PlayerData.Instance.sex : "M";
        return !string.IsNullOrEmpty(sex) && sex.Trim().ToUpperInvariant().StartsWith("F");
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

        // Actual seated body facing and the stand/approach point in front of the seat.
        Vector3 facing = GetSeatedBodyFacing();
        float distance = Mathf.Max(0.05f, new Vector2(standLocalOffset.x, standLocalOffset.z).magnitude);
        Vector3 standPosition = anchor.position + facing * distance;
        Gizmos.color = new Color(0.3f, 1f, 0.4f, 0.9f);
        Gizmos.DrawLine(anchor.position, standPosition);
        Gizmos.DrawWireSphere(standPosition, 0.12f);

        if (enableSofaTvZoom && tvTarget != null)
        {
            Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.8f);
            Gizmos.DrawLine(anchor.position + Vector3.up * 0.5f, tvTarget.position);
        }
    }
}

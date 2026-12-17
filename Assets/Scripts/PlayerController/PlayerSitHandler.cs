using UnityEngine;

/// <summary>
/// Seated state for the FPS player.
/// Design: Jump action (Space) stands up while seated and does not jump.
/// Movement is suppressed while seated; look still works.
/// Optional sofa→TV FOV zoom when <see cref="SitInteractable.EnableSofaTvZoom"/> is set.
/// </summary>
public class PlayerSitHandler
{
    private readonly PlayerController owner;
    private SitInteractable currentSeat;
    private Vector3 resumePosition;
    private Quaternion resumeRotation;
    private float defaultFov = 60f;
    private bool fovCaptured;
    private bool tvZoomApplied;

    private const float ZoomedFov = 32f;
    private const float FovLerpSpeed = 8f;
    private const float TvLookDotThreshold = 0.82f;
    private const float TvRayLength = 8f;

    public PlayerSitHandler(PlayerController owner)
    {
        this.owner = owner;
    }

    public bool IsSitting => currentSeat != null;
    public SitInteractable CurrentSeat => currentSeat;

    public static bool IsAnyPlayerSittingOn(SitInteractable seat)
    {
        if (seat == null)
            return false;

        PlayerController[] players = Object.FindObjectsByType<PlayerController>(FindObjectsInactive.Exclude);
        for (int i = 0; i < players.Length; i++)
        {
            PlayerSitHandler handler = players[i].SitHandler;
            if (handler != null && handler.currentSeat == seat)
                return true;
        }

        return false;
    }

    public void SitDown(SitInteractable seat)
    {
        if (seat == null || owner == null || IsSitting)
            return;

        resumePosition = owner.transform.position;
        resumeRotation = owner.transform.rotation;

        currentSeat = seat;
        seat.GetSitPose(out Vector3 sitPos, out Quaternion sitRot);

        if (owner.characterController != null)
            owner.characterController.enabled = false;

        owner.transform.SetPositionAndRotation(sitPos, sitRot);

        if (owner.characterController != null)
            owner.characterController.enabled = true;

        CaptureDefaultFov();
        ClearTvZoomImmediate();

        if (owner.interactionPromptText != null)
            owner.interactionPromptText.text = "[Space] Встать";
    }

    public void StandUp()
    {
        if (!IsSitting)
            return;

        SitInteractable seat = currentSeat;
        currentSeat = null;

        ClearTvZoomImmediate();

        seat.GetStandPose(out Vector3 standPos, out Quaternion standRot);

        // Prefer the pre-sit position if it is still near the seat (avoids teleport surprises).
        Vector3 candidate = resumePosition;
        if (Vector3.Distance(candidate, seat.SitAnchor.position) > 2.5f)
            candidate = standPos;

        // Keep standing height from resume (CharacterController feet).
        candidate.y = resumePosition.y;

        if (owner.characterController != null)
            owner.characterController.enabled = false;

        owner.transform.SetPositionAndRotation(candidate, standRot);

        if (owner.characterController != null)
            owner.characterController.enabled = true;

        if (owner.interactionPromptText != null)
            owner.interactionPromptText.text = "";
    }

    public void Update()
    {
        if (!IsSitting)
            return;

        // Space / Jump stands up while seated (does not jump).
        if (owner.jumpAction != null && owner.jumpAction.action.WasPressedThisFrame())
        {
            StandUp();
            return;
        }

        // Keep rooted to the seat (prevents CharacterController drift).
        currentSeat.GetSitPose(out Vector3 sitPos, out _);
        if (owner.characterController != null)
            owner.characterController.enabled = false;
        owner.transform.position = sitPos;
        if (owner.characterController != null)
            owner.characterController.enabled = true;

        UpdateSofaTvZoom();
    }

    private void UpdateSofaTvZoom()
    {
        if (owner.mainCamera == null || currentSeat == null || !currentSeat.EnableSofaTvZoom)
        {
            ClearTvZoomLerp();
            return;
        }

        CaptureDefaultFov();

        bool lookingAtTv = IsLookingAtTv(out _);
        float targetFov = lookingAtTv ? ZoomedFov : defaultFov;
        owner.mainCamera.fieldOfView = Mathf.Lerp(
            owner.mainCamera.fieldOfView,
            targetFov,
            Time.deltaTime * FovLerpSpeed);

        tvZoomApplied = lookingAtTv;
    }

    private bool IsLookingAtTv(out Transform tvRoot)
    {
        tvRoot = currentSeat.TvTarget;
        if (tvRoot == null)
        {
            TvScreenPresenter presenter = Object.FindAnyObjectByType<TvScreenPresenter>();
            if (presenter != null)
                tvRoot = presenter.transform;
        }

        if (tvRoot == null || owner.mainCamera == null)
            return false;

        Transform aim = tvRoot;
        TvScreenPresenter onTv = tvRoot.GetComponent<TvScreenPresenter>();
        if (onTv != null && onTv.DisplayTransform != null)
            aim = onTv.DisplayTransform;

        Vector3 toTv = aim.position - owner.mainCamera.transform.position;
        if (toTv.sqrMagnitude < 0.01f)
            return false;

        float dot = Vector3.Dot(owner.mainCamera.transform.forward, toTv.normalized);
        if (dot < TvLookDotThreshold)
            return false;

        // Confirm the look ray actually hits the TV hierarchy (not something in front).
        Ray ray = new Ray(owner.mainCamera.transform.position, owner.mainCamera.transform.forward);
        if (!Physics.Raycast(ray, out RaycastHit hit, TvRayLength))
            return dot >= 0.95f; // loose fallback if TV has no collider along the ray

        return hit.collider.GetComponentInParent<TvScreenPresenter>() != null
               || hit.collider.transform.IsChildOf(tvRoot)
               || hit.collider.transform == tvRoot;
    }

    private void CaptureDefaultFov()
    {
        if (fovCaptured || owner.mainCamera == null)
            return;

        defaultFov = owner.mainCamera.fieldOfView;
        fovCaptured = true;
    }

    private void ClearTvZoomImmediate()
    {
        if (owner.mainCamera != null && fovCaptured)
            owner.mainCamera.fieldOfView = defaultFov;
        tvZoomApplied = false;
    }

    private void ClearTvZoomLerp()
    {
        if (!fovCaptured || owner.mainCamera == null)
            return;

        if (!tvZoomApplied && Mathf.Abs(owner.mainCamera.fieldOfView - defaultFov) < 0.05f)
            return;

        owner.mainCamera.fieldOfView = Mathf.Lerp(
            owner.mainCamera.fieldOfView,
            defaultFov,
            Time.deltaTime * FovLerpSpeed);

        if (Mathf.Abs(owner.mainCamera.fieldOfView - defaultFov) < 0.05f)
        {
            owner.mainCamera.fieldOfView = defaultFov;
            tvZoomApplied = false;
        }
    }
}

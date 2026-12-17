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
    private float defaultCameraLocalY = 0.875f;
    private bool cameraHeightCaptured;

    private const float ZoomedFov = 32f;
    private const float FovLerpSpeed = 10f;
    /// <summary>Cosine of max angle from camera forward to TV (~50°).</summary>
    private const float TvLookDotThreshold = 0.64f;
    private const float TvRayLength = 12f;
    /// <summary>Lower seated eye height (player camera local Y while sitting).</summary>
    private const float SeatedCameraLocalY = 0.52f;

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

        ApplySeatedCameraHeight();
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
        RestoreCameraHeight();

        seat.GetStandPose(out Vector3 standPos, out Quaternion standRot);

        Vector3 candidate = resumePosition;
        if (Vector3.Distance(candidate, seat.SitAnchor.position) > 2.5f)
            candidate = standPos;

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

    /// <summary>Called from PlayerController.LateUpdate after movement/look so height sticks.</summary>
    public void LateUpdate()
    {
        if (!IsSitting)
            return;
        ApplySeatedCameraHeight();
    }

    private void ApplySeatedCameraHeight()
    {
        if (owner.mainCamera == null)
            return;

        if (!cameraHeightCaptured)
        {
            defaultCameraLocalY = owner.mainCamera.transform.localPosition.y;
            cameraHeightCaptured = true;
        }

        Vector3 local = owner.mainCamera.transform.localPosition;
        local.y = SeatedCameraLocalY;
        owner.mainCamera.transform.localPosition = local;
    }

    private void RestoreCameraHeight()
    {
        if (owner.mainCamera == null || !cameraHeightCaptured)
            return;

        Vector3 local = owner.mainCamera.transform.localPosition;
        local.y = defaultCameraLocalY;
        owner.mainCamera.transform.localPosition = local;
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
        tvRoot = null;
        if (owner.mainCamera == null)
            return false;

        TvScreenPresenter presenter = null;
        if (currentSeat.TvTarget != null)
        {
            tvRoot = currentSeat.TvTarget;
            presenter = tvRoot.GetComponent<TvScreenPresenter>()
                        ?? tvRoot.GetComponentInChildren<TvScreenPresenter>()
                        ?? tvRoot.GetComponentInParent<TvScreenPresenter>();
        }

        if (presenter == null)
            presenter = Object.FindAnyObjectByType<TvScreenPresenter>();

        if (presenter != null)
            tvRoot = presenter.transform;

        if (tvRoot == null)
        {
            GameObject named = GameObject.Find("TV");
            if (named != null)
                tvRoot = named.transform;
        }

        if (tvRoot == null)
            return false;

        Vector3 aimPoint = ResolveTvAimPoint(presenter, tvRoot);
        Vector3 toTv = aimPoint - owner.mainCamera.transform.position;
        if (toTv.sqrMagnitude < 0.01f)
            return false;

        float dot = Vector3.Dot(owner.mainCamera.transform.forward, toTv.normalized);
        if (dot < TvLookDotThreshold)
            return false;

        // RaycastAll: zoom if the TV hierarchy is along the look ray (ignore props in front
        // only when they fully block — still accept when TV is among hits).
        Ray ray = new Ray(owner.mainCamera.transform.position, owner.mainCamera.transform.forward);
        RaycastHit[] hits = Physics.RaycastAll(ray, TvRayLength, ~0, QueryTriggerInteraction.Ignore);
        if (hits == null || hits.Length == 0)
        {
            // No collider along ray (TV mesh-only) — angle is enough.
            return true;
        }

        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i].collider;
            if (col == null)
                continue;

            // Skip the seat we are sitting on / player.
            if (currentSeat != null && col.transform.IsChildOf(currentSeat.transform))
                continue;
            if (col.transform.IsChildOf(owner.transform))
                continue;

            if (IsTvHit(col, presenter, tvRoot))
                return true;

            // First non-TV / non-seat solid roughly blocks the view — but if we are clearly
            // aimed at the TV (stronger dot), still allow zoom (coffee table edge cases).
            if (dot >= 0.85f)
                return true;

            return false;
        }

        return false;
    }

    private static bool IsTvHit(Collider col, TvScreenPresenter presenter, Transform tvRoot)
    {
        if (presenter != null)
        {
            if (col.GetComponentInParent<TvScreenPresenter>() == presenter)
                return true;
        }

        if (tvRoot != null &&
            (col.transform == tvRoot || col.transform.IsChildOf(tvRoot) ||
             col.GetComponentInParent<Transform>() == tvRoot))
            return true;

        // Name fallback for Screen / Body under TV wrappers.
        Transform t = col.transform;
        while (t != null)
        {
            if (t.name == "TV" || t.name == "Screen")
                return true;
            t = t.parent;
        }

        return false;
    }

    private static Vector3 ResolveTvAimPoint(TvScreenPresenter presenter, Transform tvRoot)
    {
        if (presenter != null)
        {
            if (presenter.DisplayTransform != null)
                return presenter.DisplayTransform.position;

            if (presenter.ScreenRoot != null)
            {
                Renderer r = presenter.ScreenRenderer;
                if (r != null)
                    return r.bounds.center;
                return presenter.ScreenRoot.position;
            }
        }

        // TV wrapper root is often at room origin while the mesh/collider is offset —
        // prefer renderer or collider bounds.
        Renderer[] renderers = tvRoot.GetComponentsInChildren<Renderer>();
        if (renderers != null && renderers.Length > 0)
        {
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
                b.Encapsulate(renderers[i].bounds);
            if (b.size.sqrMagnitude > 0.0001f)
                return b.center;
        }

        Collider[] cols = tvRoot.GetComponentsInChildren<Collider>();
        if (cols != null && cols.Length > 0)
        {
            Bounds b = cols[0].bounds;
            for (int i = 1; i < cols.Length; i++)
                b.Encapsulate(cols[i].bounds);
            if (b.size.sqrMagnitude > 0.0001f)
                return b.center;
        }

        return tvRoot.position;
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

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
    private PlayerSofaSitPose seatedPose;
    private Vector3 resumePosition;
    private Quaternion resumeRotation;
    private float defaultFov = 60f;
    private bool fovCaptured;
    private bool tvZoomApplied;
    private float defaultCameraLocalY = 1.55f;
    private bool cameraHeightCaptured;
    /// <summary>
    /// After standing with Jump, ignore jump until the button is released so the same
    /// Space press (or held Space) cannot stand and jump in one go.
    /// </summary>
    private bool suppressJumpUntilReleased;

    private const float ZoomedFov = 32f;
    private const float FovLerpSpeed = 10f;
    /// <summary>Cosine of max angle from camera forward to TV screen center (~55°).</summary>
    private const float TvLookDotThreshold = 0.57f;
    private const float TvRayLength = 14f;
    /// <summary>
    /// Fallback seated Main Camera local Y when a seat does not specify one.
    /// Standing prefab camera is ~1.55; per-seat values live on <see cref="SitInteractable"/>.
    /// </summary>
    private const float DefaultSeatedCameraLocalY = 1.18f;

    // Last TV-look evaluation (for Scene/Game gizmos).
    private bool debugHasTvLook;
    private bool debugLookingAtTv;
    private bool debugDotPass;
    private bool debugBoundsHit;
    private bool debugPhysicsHit;
    private float debugDot;
    private Vector3 debugCamPos;
    private Vector3 debugCamFwd;
    private Vector3 debugAimPoint;
    private Bounds debugDisplayBounds;
    private bool debugHasDisplayBounds;
    private Vector3 debugRayHitPoint;
    private bool debugHasRayHit;

    public PlayerSitHandler(PlayerController owner)
    {
        this.owner = owner;
    }

    public bool IsSitting => currentSeat != null;
    public SitInteractable CurrentSeat => currentSeat;

    /// <summary>
    /// Yaw the seated look limits are centered on. Prefers the seated body facing,
    /// then the flattened sit-anchor forward.
    /// </summary>
    public bool TryGetSeatedLookYaw(out float yaw)
    {
        yaw = 0f;
        if (currentSeat == null)
            return false;

        Vector3 flatForward;
        if (seatedPose != null && seatedPose.TryGetSeatedFacing(out flatForward))
        {
            yaw = Quaternion.LookRotation(flatForward, Vector3.up).eulerAngles.y;
            return true;
        }

        flatForward = Vector3.ProjectOnPlane(currentSeat.SitAnchor.forward, Vector3.up);
        if (flatForward.sqrMagnitude < 0.0001f)
            return false;

        yaw = Quaternion.LookRotation(flatForward.normalized, Vector3.up).eulerAngles.y;
        return true;
    }

    /// <summary>
    /// False for the remainder of the stand-up Jump press (and while still held).
    /// Movement must not jump until this returns true again.
    /// </summary>
    public bool CanJumpFromInput()
    {
        if (!suppressJumpUntilReleased)
            return true;

        if (owner.jumpAction != null && owner.jumpAction.action.IsPressed())
            return false;

        suppressJumpUntilReleased = false;
        return true;
    }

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
        BeginBakedPose(seat);
        FaceSeatedBody();
        ApplySeatedCameraHeight();

        if (owner.interactionPromptText != null)
            owner.interactionPromptText.text = "[Space] Встать";
    }

    /// <summary>
    /// Captured gameplay FOV (before sofa→TV zoom). Used by phone FOV zoom so a
    /// mid-TV-zoom value is never treated as the restore default.
    /// </summary>
    public bool TryGetDefaultFov(out float fov)
    {
        fov = defaultFov;
        return fovCaptured;
    }

    /// <summary>
    /// Stop sofa→TV zoom ownership without changing FOV so phone UI can take over
    /// smoothly (prefer phone zoom while the modal is open).
    /// </summary>
    public void SuppressTvZoomForUi()
    {
        tvZoomApplied = false;
        debugHasTvLook = false;
    }

    /// <summary>
    /// Instantly restore default FOV and clear TV zoom state (e.g. when UI does not
    /// apply its own zoom). Zoom resumes on unpause via Update when still looking at TV.
    /// </summary>
    public void ClearTvZoomForPause()
    {
        ClearTvZoomImmediate();
        debugHasTvLook = false;
    }

    public void StandUp()
    {
        if (!IsSitting)
            return;

        SitInteractable seat = currentSeat;
        currentSeat = null;
        seatedPose = null;
        debugHasTvLook = false;

        EndBakedPose();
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

        // Consume the stand Jump so movement cannot jump on the same press / while held.
        suppressJumpUntilReleased = true;

        if (owner.interactionPromptText != null)
            owner.interactionPromptText.text = "";
    }

    public void Update()
    {
        if (!IsSitting)
        {
            // Clear suppress once Jump is released (also covers stand-up outside this path).
            if (suppressJumpUntilReleased)
                CanJumpFromInput();
            return;
        }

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

    /// <summary>
    /// Scene + Game gizmos (enable Gizmos in the Game view). Shows look ray, aim cone,
    /// TV screen bounds, and hit/miss coloring while sofa TV zoom is active.
    /// </summary>
    public void DrawGizmos()
    {
        if (!debugHasTvLook || owner == null || owner.mainCamera == null)
            return;

        Color rayColor = debugLookingAtTv ? new Color(0.2f, 1f, 0.35f, 1f) : new Color(1f, 0.35f, 0.2f, 1f);
        Gizmos.color = rayColor;
        Vector3 rayEnd = debugCamPos + debugCamFwd * TvRayLength;
        Gizmos.DrawLine(debugCamPos, rayEnd);
        if (debugHasRayHit)
            Gizmos.DrawSphere(debugRayHitPoint, 0.04f);

        // Aim point + line from camera.
        Gizmos.color = Color.yellow;
        Gizmos.DrawLine(debugCamPos, debugAimPoint);
        Gizmos.DrawWireSphere(debugAimPoint, 0.06f);

        // Dot-threshold cone around the camera→aim axis (valid look directions).
        Vector3 toAim = debugAimPoint - debugCamPos;
        float aimDist = toAim.magnitude;
        if (aimDist > 0.05f)
        {
            float maxAngleRad = Mathf.Acos(Mathf.Clamp(TvLookDotThreshold, -1f, 1f));
            float radius = aimDist * Mathf.Tan(maxAngleRad);
            DrawLookCone(debugCamPos, debugAimPoint, toAim / aimDist, radius,
                debugDotPass ? Color.cyan : new Color(1f, 0.5f, 0f));
        }

        if (debugHasDisplayBounds)
        {
            Gizmos.color = debugBoundsHit
                ? new Color(0.15f, 0.95f, 0.4f, 1f)
                : new Color(1f, 0.85f, 0.1f, 1f);
            Gizmos.DrawWireCube(debugDisplayBounds.center, debugDisplayBounds.size);

            // Slightly thicker feel via a second inset box when zoom is on.
            if (debugLookingAtTv)
            {
                Gizmos.color = new Color(0.2f, 1f, 0.5f, 0.85f);
                Gizmos.DrawWireCube(debugDisplayBounds.center, debugDisplayBounds.size * 1.02f);
            }
        }

#if UNITY_EDITOR
        string label = debugLookingAtTv
            ? $"TV zoom ON  dot={debugDot:F2}  bounds={debugBoundsHit}  phys={debugPhysicsHit}"
            : $"TV zoom off  dot={debugDot:F2} (need≥{TvLookDotThreshold:F2})  bounds={debugBoundsHit}  phys={debugPhysicsHit}";
        UnityEditor.Handles.Label(debugCamPos + Vector3.up * 0.12f, label);
#endif
    }

    private static void DrawLookCone(Vector3 apex, Vector3 circleCenter, Vector3 normal, float radius, Color color)
    {
        Gizmos.color = color;
        Vector3 n = normal.sqrMagnitude > 0.0001f ? normal.normalized : Vector3.forward;
        Vector3 tangent = Vector3.Cross(n, Vector3.up);
        if (tangent.sqrMagnitude < 0.001f)
            tangent = Vector3.Cross(n, Vector3.right);
        tangent.Normalize();
        Vector3 bitangent = Vector3.Cross(n, tangent);

        const int segments = 48;
        Vector3 prev = circleCenter + tangent * radius;
        for (int i = 1; i <= segments; i++)
        {
            float a = (i / (float)segments) * Mathf.PI * 2f;
            Vector3 next = circleCenter + (tangent * Mathf.Cos(a) + bitangent * Mathf.Sin(a)) * radius;
            Gizmos.DrawLine(prev, next);
            prev = next;
        }

        for (int i = 0; i < 4; i++)
        {
            float a = (i / 4f) * Mathf.PI * 2f;
            Vector3 rim = circleCenter + (tangent * Mathf.Cos(a) + bitangent * Mathf.Sin(a)) * radius;
            Gizmos.DrawLine(apex, rim);
        }
    }

    private void FaceSeatedBody()
    {
        float yaw;
        if (!TryGetSeatedLookYaw(out yaw) || owner == null)
            return;

        owner.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
    }

    private void BeginBakedPose(SitInteractable seat)
    {
        if (owner == null || seat == null || seat.BakedSitPose == BakedSitPoseId.None)
            return;

        seatedPose = owner.GetComponent<PlayerSofaSitPose>();
        if (seatedPose == null)
            seatedPose = owner.gameObject.AddComponent<PlayerSofaSitPose>();
        seatedPose.Begin(seat);
    }

    private void EndBakedPose()
    {
        if (owner == null)
            return;

        PlayerSofaSitPose pose = owner.GetComponent<PlayerSofaSitPose>();
        if (pose != null)
            pose.End();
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

        float localY = currentSeat != null ? currentSeat.SeatedCameraLocalY : DefaultSeatedCameraLocalY;
        float eyeWorldY;
        if (seatedPose != null && seatedPose.TryGetSeatedEyeWorldY(out eyeWorldY))
            localY = eyeWorldY - owner.transform.position.y;

        Vector3 local = owner.mainCamera.transform.localPosition;
        local.y = localY;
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
        // Phone FOV zoom owns the camera while open and while zooming back out on close.
        if (owner.IsPhoneFovActive)
        {
            debugHasTvLook = false;
            return;
        }

        if (owner.mainCamera == null || currentSeat == null || !currentSeat.EnableSofaTvZoom
            || owner.isPaused || owner.isDrawingMode)
        {
            debugHasTvLook = false;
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
        debugHasTvLook = false;
        debugLookingAtTv = false;
        debugDotPass = false;
        debugBoundsHit = false;
        debugPhysicsHit = false;
        debugHasDisplayBounds = false;
        debugHasRayHit = false;
        debugDot = 0f;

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
        Vector3 camPos = owner.mainCamera.transform.position;
        Vector3 camFwd = owner.mainCamera.transform.forward;
        Vector3 toTv = aimPoint - camPos;
        if (toTv.sqrMagnitude < 0.01f)
            return false;

        float dot = Vector3.Dot(camFwd, toTv.normalized);
        bool dotPass = dot >= TvLookDotThreshold;

        Bounds displayBounds = default;
        bool hasBounds = TryGetDisplayBounds(presenter, tvRoot, out displayBounds);
        Ray ray = new Ray(camPos, camFwd);
        bool boundsHit = hasBounds && displayBounds.IntersectRay(ray);

        // Physics is secondary: Play Mode disables the authored Screen collider, so a
        // body/stand hit below the panel used to be the only way zoom registered.
        bool physicsHit = false;
        Vector3 physicsHitPoint = Vector3.zero;
        RaycastHit[] hits = Physics.RaycastAll(ray, TvRayLength, ~0, QueryTriggerInteraction.Ignore);
        if (hits != null && hits.Length > 0)
        {
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i].collider;
                if (col == null)
                    continue;
                if (currentSeat != null && col.transform.IsChildOf(currentSeat.transform))
                    continue;
                if (col.transform.IsChildOf(owner.transform))
                    continue;

                if (IsTvHit(col, presenter, tvRoot))
                {
                    physicsHit = true;
                    physicsHitPoint = hits[i].point;
                    break;
                }

                // Occluder closer than the screen blocks unless bounds already say we hit the panel.
                if (hasBounds)
                {
                    float boundsDist = Vector3.Distance(camPos, displayBounds.ClosestPoint(camPos));
                    // Approximate: if first solid is clearly in front of aim, block.
                    float aimDist = toTv.magnitude;
                    if (hits[i].distance + 0.05f < aimDist * 0.85f && !boundsHit)
                        break;
                }

                break;
            }
        }

        bool looking = dotPass && (boundsHit || physicsHit || (!hasBounds && dot >= 0.82f));

        // Debug snapshot for gizmos.
        debugHasTvLook = true;
        debugLookingAtTv = looking;
        debugDotPass = dotPass;
        debugBoundsHit = boundsHit;
        debugPhysicsHit = physicsHit;
        debugDot = dot;
        debugCamPos = camPos;
        debugCamFwd = camFwd;
        debugAimPoint = aimPoint;
        debugHasDisplayBounds = hasBounds;
        debugDisplayBounds = displayBounds;
        if (physicsHit)
        {
            debugHasRayHit = true;
            debugRayHitPoint = physicsHitPoint;
        }
        else if (boundsHit && hasBounds)
        {
            // Approximate entry point along the ray for the gizmo sphere.
            displayBounds.IntersectRay(ray, out float enter);
            debugHasRayHit = true;
            debugRayHitPoint = ray.GetPoint(Mathf.Max(0f, enter));
        }

        return looking;
    }

    private static bool TryGetDisplayBounds(TvScreenPresenter presenter, Transform tvRoot, out Bounds bounds)
    {
        if (presenter != null && presenter.TryGetWorldDisplayBounds(out bounds))
            return bounds.size.sqrMagnitude > 0.0001f;

        // Prefer a child named Screen over encapsulating the whole TV (stand pulls center down).
        Transform screen = FindNamedChild(tvRoot, "Screen");
        if (screen != null)
        {
            Renderer r = screen.GetComponent<Renderer>();
            if (r != null)
            {
                bounds = r.bounds;
                return true;
            }

            Collider c = screen.GetComponent<Collider>();
            if (c != null)
            {
                bounds = c.bounds;
                return true;
            }
        }

        bounds = default;
        return false;
    }

    private static Transform FindNamedChild(Transform root, string name)
    {
        if (root == null)
            return null;
        if (root.name == name)
            return root;
        for (int i = 0; i < root.childCount; i++)
        {
            Transform found = FindNamedChild(root.GetChild(i), name);
            if (found != null)
                return found;
        }

        return null;
    }

    private static bool IsTvHit(Collider col, TvScreenPresenter presenter, Transform tvRoot)
    {
        if (presenter != null)
        {
            if (col.GetComponentInParent<TvScreenPresenter>() == presenter)
                return true;
        }

        if (tvRoot != null &&
            (col.transform == tvRoot || col.transform.IsChildOf(tvRoot)))
            return true;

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
            return presenter.GetAimPoint();

        if (TryGetDisplayBounds(null, tvRoot, out Bounds b))
            return b.center;

        Renderer[] renderers = tvRoot.GetComponentsInChildren<Renderer>();
        if (renderers != null && renderers.Length > 0)
        {
            // Prefer Screen-named renderer only.
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null && renderers[i].gameObject.name.StartsWith("Screen"))
                    return renderers[i].bounds.center;
            }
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

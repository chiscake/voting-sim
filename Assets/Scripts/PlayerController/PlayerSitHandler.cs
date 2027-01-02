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
    private bool tvZoomReturning;
    private bool tvZoomApplied;
    private float defaultCameraLocalY = 1.55f;
    private bool cameraHeightCaptured;
    /// <summary>
    /// Seated lateral camera offset that this handler last wrote. Kept separately because
    /// PlayerMovementHandler resets local X to 0 every seated frame before this handler runs.
    /// </summary>
    private float seatedCameraLocalX;
    private bool seatedCameraLateralActive;
    private float transitionStartCameraLocalX;

    private enum TransitionKind { None, ApproachingSeat, SittingDown, StandingUp }
    private TransitionKind transitionKind;
    private string transitionStateName;
    private Vector3 transitionStartPosition;
    private Vector3 transitionTargetPosition;
    private Quaternion transitionStartRotation;
    private Quaternion transitionTargetRotation;
    private float transitionStartCameraWorldY;
    private float transitionTargetCameraWorldY;
    private float transitionElapsed;
    private float transitionDuration;
    /// <summary>
    /// Unscaled length (seconds at playback speed 1) of the current sit enter/exit transition.
    /// transitionElapsed accumulates scaled time, so changing the speed in Play Mode mid-transition
    /// keeps the fallback progress in sync with the clip.
    /// </summary>
    private float transitionBaseDuration;
    private float currentApproachAnimationSpeed;
    private Vector3 pendingStandPosition;
    private bool characterControllerWasEnabled;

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

    private const string SittingEnterStateName = "Sitting Enter";
    private const string SittingExitStateName = "Sitting Exit";
    private const string SittingIdleStateName = "Sitting Idle";
    private const float FallbackSittingEnterDuration = 1.35f;
    private const float FallbackSittingExitDuration = 1.1f;
    private const float SeatApproachSpeed = 1.85f;
    private const float MinimumSeatApproachDuration = 0.28f;
    private const float MaximumSeatApproachDuration = 2.0f;
    private const float SeatApproachMinDistance = 0.08f;
    private const float SeatApproachAnimationBlendSpeed = 6f;
    private const float SeatedEyeHeightSmoothSpeed = 10f;
    /// <summary>Safety clamp so a stray animation frame cannot throw the seated camera far sideways.</summary>
    private const float MaxSeatedCameraLateralOffset = 0.15f;
    private const float StandClearanceStep = 0.05f;
    private const int StandClearanceIterations = 8;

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
    public bool IsTransitioning => transitionKind != TransitionKind.None;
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
        CaptureDefaultCameraHeight();
        CaptureDefaultFov();
        ClearTvZoomImmediate();

        currentSeat = seat;
        seatedPose = GetOrCreateSeatedPose();
        currentApproachAnimationSpeed = 0f;

        // Approach point is in front of the seat along the seated body's true facing.
        seat.GetStandPose(out Vector3 approachPosition, out Quaternion approachRotation);
        approachPosition.y = ResolveGroundY(approachPosition);
        approachPosition = ResolveClearStandPosition(
            approachPosition, approachRotation * Vector3.forward, approachPosition.y);
        pendingStandPosition = approachPosition;
        transitionTargetPosition = approachPosition;
        transitionTargetRotation = approachRotation;
        transitionTargetCameraWorldY = SampleCameraWorldY();

        DisableCharacterControllerForTransition();

        Vector3 toApproach = Flat(approachPosition - owner.transform.position);
        float moveDistance = toApproach.magnitude;
        if (moveDistance > SeatApproachMinDistance)
        {
            // Walk to the front point facing the travel direction. The turn to the
            // seated orientation then happens during the sit animation itself.
            Quaternion travelRotation = Quaternion.LookRotation(toApproach / moveDistance, Vector3.up);
            float moveDuration = CalculateApproachDuration(moveDistance);
            transitionTargetPosition = approachPosition;
            transitionTargetRotation = travelRotation;
            seatedPose?.PlayLocomotion();

            if (!BeginTransition(TransitionKind.ApproachingSeat, null, moveDuration))
                BeginSittingDownTransition();
            return;
        }

        // Already at the front point: sit right away and turn toward the seat
        // while the sit animation plays, without a separate turn in place.
        BeginSittingDownTransition();
    }

    /// <summary>
    /// Places the player directly into the seated state without walking or playing the sit-down
    /// transition. Used when spawning already seated (e.g. on the sofa in Home).
    /// </summary>
    public void SitImmediately(SitInteractable seat, float initialLookUpDegrees = 0f)
    {
        if (seat == null || owner == null || IsSitting)
            return;

        // Ensure the character visual exists and captures standing camera rest offset
        // before seated camera height or seat reparenting changes anything.
        PlayerCharacterVisual visual = owner.GetComponent<PlayerCharacterVisual>();
        if (visual != null)
            visual.EnsureModelInitialized();

        CaptureDefaultCameraHeight();
        CaptureDefaultFov();
        ClearTvZoomImmediate();

        currentSeat = seat;
        transitionKind = TransitionKind.None;
        currentApproachAnimationSpeed = 0f;

        seat.GetSitPose(out Vector3 sitPos, out Quaternion sitRot);
        resumePosition = sitPos;
        resumeRotation = sitRot;

        bool controllerWasEnabled = owner.characterController != null && owner.characterController.enabled;
        if (controllerWasEnabled)
            owner.characterController.enabled = false;
        owner.transform.SetPositionAndRotation(sitPos, sitRot);
        if (controllerWasEnabled)
            owner.characterController.enabled = true;

        seatedPose = GetOrCreateSeatedPose();
        if (seatedPose != null)
        {
            seatedPose.SetAnimationPlaybackSpeed(1f);
            seatedPose.Begin(seat);
            if (!seatedPose.HasActiveBakedPose)
                seatedPose.TryPlayAnimation(SittingIdleStateName, out _);
        }

        FaceSeatedBody();
        ApplySeatedCameraHeight(immediate: true);
        AimAtSeatTvIfConfigured(initialLookUpDegrees);
        owner.RefreshHudHotkeys();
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

    /// <summary>True while the sofa TV zoom holds the camera or is still returning to the base FOV.</summary>
    public bool IsTvZoomActive => tvZoomApplied || tvZoomReturning;

    /// <summary>Re-reads the base FOV after the FOV setting changes; the camera itself is not touched here.</summary>
    public void OnBaseFieldOfViewChanged()
    {
        if (fovCaptured && owner != null)
            defaultFov = owner.BaseFieldOfView;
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
        if (!IsSitting || transitionKind != TransitionKind.None)
            return;

        SitInteractable seat = currentSeat;
        debugHasTvLook = false;
        currentApproachAnimationSpeed = 0f;

        // Always stand up in front of the seat instead of returning to the point
        // from which the player originally sat down.
        seat.GetStandPose(out Vector3 standPos, out Quaternion standRot);
        standPos.y = ResolveGroundY(standPos);
        standPos = ResolveClearStandPosition(standPos, standRot * Vector3.forward, standPos.y);

        transitionTargetPosition = standPos;
        transitionTargetRotation = standRot;
        transitionTargetCameraWorldY = standPos.y + defaultCameraLocalY;

        ClearTvZoomImmediate();
        EndBakedPose();
        DisableCharacterControllerForTransition();

        if (!BeginTransition(TransitionKind.StandingUp, SittingExitStateName, FallbackSittingExitDuration))
            CompleteStandUp();

        if (owner.interactionPromptText != null)
            owner.interactionPromptText.text = "";
        owner.RefreshHudHotkeys();
    }

    public void Update()
    {
        // Space that advances a dialogue must be released before it can jump.
        bool dialogueLocked = PlayerFocusGate.BlocksGameplayLocomotion;
        if (dialogueLocked)
            suppressJumpUntilReleased = true;

        if (!IsSitting)
        {
            if (suppressJumpUntilReleased && !dialogueLocked)
                CanJumpFromInput();
            return;
        }

        if (transitionKind != TransitionKind.None)
            return;

        if (!dialogueLocked && owner.jumpAction != null && owner.jumpAction.action.WasPressedThisFrame())
        {
            StandUp();
            return;
        }

        currentSeat.GetSitPose(out Vector3 sitPos, out _);
        bool controllerWasEnabled = owner.characterController != null && owner.characterController.enabled;
        if (controllerWasEnabled)
            owner.characterController.enabled = false;
        owner.transform.position = sitPos;
        if (controllerWasEnabled)
            owner.characterController.enabled = true;

        UpdateSofaTvZoom();
    }

    /// <summary>Called from PlayerController.LateUpdate after movement/look so height sticks.</summary>
    public void LateUpdate()
    {
        if (transitionKind != TransitionKind.None)
        {
            UpdateTransition();
            return;
        }

        if (IsSitting)
            ApplySeatedCameraHeight();
    }

    private float SeatedCameraHeightOffset => owner != null ? owner.seatedCameraHeightOffset : 0f;

    /// <summary>
    /// Floor height for a stand/approach point. <paramref name="point"/> still has the authored
    /// height from <see cref="SitInteractable.GetStandPose"/> (the seat anchor height, i.e. floor level).
    /// A ray is cast down from 1 m above that height and the hit closest to the authored height is
    /// used, so tables or seats near the point do not lift the result and ceilings/lamps above are
    /// ignored. The result does not depend on whether the player was jumping or falling.
    /// Falls back to the authored height when nothing is hit.
    /// </summary>
    private float ResolveGroundY(Vector3 point)
    {
        const float RayStartAbove = 1.0f;
        const float RayLength = 3.0f;
        float authoredY = point.y;
        RaycastHit[] hits = Physics.RaycastAll(
            new Vector3(point.x, authoredY + RayStartAbove, point.z),
            Vector3.down,
            RayLength,
            ~0,
            QueryTriggerInteraction.Ignore);

        float best = 0f;
        float bestDelta = float.PositiveInfinity;
        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i].collider;
            if (col == null || (owner != null && col.transform.IsChildOf(owner.transform)))
                continue;

            float delta = Mathf.Abs(hits[i].point.y - authoredY);
            if (delta < bestDelta)
            {
                bestDelta = delta;
                best = hits[i].point.y;
            }
        }

        return float.IsPositiveInfinity(bestDelta) ? authoredY : best;
    }

    private void CaptureDefaultCameraHeight()
    {
        if (cameraHeightCaptured || owner.mainCamera == null)
            return;

        defaultCameraLocalY = owner.mainCamera.transform.localPosition.y;
        cameraHeightCaptured = true;
    }

    private PlayerSofaSitPose GetOrCreateSeatedPose()
    {
        if (owner == null)
            return null;

        PlayerSofaSitPose pose = owner.GetComponent<PlayerSofaSitPose>();
        if (pose == null)
            pose = owner.gameObject.AddComponent<PlayerSofaSitPose>();
        return pose;
    }

    private static Vector3 Flat(Vector3 vector)
    {
        vector.y = 0f;
        return vector;
    }

    private float CalculateApproachDuration(float distance)
    {
        float approachSpeed = owner != null ? owner.seatApproachSpeed : SeatApproachSpeed;
        return Mathf.Clamp(
            distance / Mathf.Max(0.1f, approachSpeed),
            MinimumSeatApproachDuration,
            MaximumSeatApproachDuration);
    }

    private float SampleCameraWorldY()
    {
        if (owner == null)
            return 0f;
        if (owner.mainCamera != null)
            return owner.mainCamera.transform.position.y;
        return owner.transform.position.y + defaultCameraLocalY;
    }

    private void BeginSittingDownTransition()
    {
        if (owner == null || currentSeat == null)
            return;

        currentSeat.GetSitPose(out transitionTargetPosition, out transitionTargetRotation);
        // Predict the seated eye line in world space for the transition; once the baked
        // pose is applied, ApplySeatedCameraHeight smoothly settles on the exact head height.
        transitionTargetCameraWorldY = transitionTargetPosition.y + currentSeat.SeatedCameraLocalY + SeatedCameraHeightOffset;

        // Detach the visual model from the player root and move it toward the exact
        // baked furniture pose while the enter animation plays. This prevents a
        // late vertical/positional snap when the baked pose takes control.
        seatedPose = GetOrCreateSeatedPose();
        seatedPose?.BeginAnimatedSit(currentSeat);

        if (!BeginTransition(TransitionKind.SittingDown, SittingEnterStateName, FallbackSittingEnterDuration))
            CompleteSitDown();
    }

    private bool BeginTransition(TransitionKind kind, string stateName, float fallbackDuration)
    {
        if (owner == null)
            return false;

        transitionStartPosition = owner.transform.position;
        transitionStartRotation = owner.transform.rotation;
        transitionStartCameraWorldY = SampleCameraWorldY();
        transitionStartCameraLocalX = seatedCameraLateralActive ? seatedCameraLocalX : 0f;
        if (kind == TransitionKind.ApproachingSeat)
            transitionTargetCameraWorldY = transitionStartCameraWorldY;
        transitionElapsed = 0f;
        transitionStateName = stateName;

        if (seatedPose == null)
            seatedPose = GetOrCreateSeatedPose();

        float animationDuration = 0f;
        float playbackSpeed = GetTransitionPlaybackSpeed(kind);
        if (seatedPose != null)
            seatedPose.TryPlayAnimation(stateName, playbackSpeed, out animationDuration);

        // Always interpolate the player root, even if the animation controller is not ready yet.
        // The duration is the unscaled clip length; the playback speed is applied while elapsed
        // time accumulates in UpdateTransition, so speed 1 reproduces the previous timing exactly.
        transitionBaseDuration = animationDuration > 0.05f ? animationDuration : fallbackDuration;
        transitionDuration = transitionBaseDuration / playbackSpeed;
        transitionKind = kind;
        return true;
    }

    /// <summary>Playback multiplier for the current transition kind; 1 for the approach walk.</summary>
    private float GetTransitionPlaybackSpeed(TransitionKind kind)
    {
        if (owner == null)
            return 1f;
        if (kind == TransitionKind.SittingDown)
            return Mathf.Max(0.1f, owner.sitEnterSpeed);
        if (kind == TransitionKind.StandingUp)
            return Mathf.Max(0.1f, owner.sitExitSpeed);
        return 1f;
    }

    private void UpdateTransition()
    {
        if (owner == null)
            return;

        // Sit enter/exit advance in scaled time so the inspector speed (also when changed
        // mid-transition in Play Mode) drives both the clip and the root/camera interpolation.
        float playbackSpeed = GetTransitionPlaybackSpeed(transitionKind);
        if (transitionKind == TransitionKind.SittingDown || transitionKind == TransitionKind.StandingUp)
        {
            seatedPose?.SetAnimationPlaybackSpeed(playbackSpeed);
            transitionElapsed += Time.deltaTime * playbackSpeed;
        }
        else
        {
            transitionElapsed += Time.deltaTime;
        }

        float duration = transitionKind == TransitionKind.ApproachingSeat ? transitionDuration : transitionBaseDuration;
        float fallbackProgress = Mathf.Clamp01(transitionElapsed / Mathf.Max(0.01f, duration));
        float progress = fallbackProgress;

        if (!string.IsNullOrEmpty(transitionStateName) && seatedPose != null &&
            seatedPose.TryGetAnimationProgress(transitionStateName, out float animationProgress))
        {
            progress = Mathf.Max(progress, Mathf.Clamp01(animationProgress));
        }

        float eased = Mathf.SmoothStep(0f, 1f, progress);

        if (transitionKind == TransitionKind.ApproachingSeat)
            UpdateApproachAnimation(progress);

        // While sitting down the root also turns from the facing left after the approach
        // (possibly ~180 degrees away) to the seated facing, together with the enter animation.
        Quaternion rotation = transitionKind == TransitionKind.SittingDown
            ? PlayerSofaSitPose.LerpYaw(transitionStartRotation, transitionTargetRotation, eased)
            : Quaternion.Slerp(transitionStartRotation, transitionTargetRotation, eased);
        owner.transform.SetPositionAndRotation(
            Vector3.Lerp(transitionStartPosition, transitionTargetPosition, eased),
            rotation);

        if (transitionKind == TransitionKind.SittingDown && seatedPose != null)
            seatedPose.UpdateAnimatedSit(eased);

        ApplyTransitionCameraHeight(eased);

        if (progress < 0.999f)
            return;

        if (transitionKind == TransitionKind.ApproachingSeat)
            BeginSittingDownTransition();
        else if (transitionKind == TransitionKind.SittingDown)
            CompleteSitDown();
        else if (transitionKind == TransitionKind.StandingUp)
            CompleteStandUp();
    }

    private void UpdateApproachAnimation(float progress)
    {
        float targetSpeed = 0f;
        if (transitionKind == TransitionKind.ApproachingSeat)
        {
            float moveDistance = Flat(transitionTargetPosition - transitionStartPosition).magnitude;
            if (moveDistance > 0.001f && transitionDuration > 0.01f)
            {
                float smoothStepDerivative = 6f * progress * (1f - progress);
                float planarSpeed = moveDistance * smoothStepDerivative / transitionDuration;
                float walkReferenceSpeed = owner.walkSpeed > 0.1f ? owner.walkSpeed : 1.05f;
                targetSpeed = Mathf.Clamp01(planarSpeed / walkReferenceSpeed);
            }
        }

        currentApproachAnimationSpeed = Mathf.MoveTowards(
            currentApproachAnimationSpeed,
            targetSpeed,
            SeatApproachAnimationBlendSpeed * Time.deltaTime);
        seatedPose?.SetLocomotionSpeed(currentApproachAnimationSpeed);
    }

    private void ApplyTransitionCameraHeight(float eased)
    {
        if (owner.mainCamera == null)
            return;

        float worldY = Mathf.Lerp(transitionStartCameraWorldY, transitionTargetCameraWorldY, eased);
        Vector3 cameraLocal = owner.mainCamera.transform.localPosition;
        cameraLocal.y = worldY - owner.transform.position.y;

        // Lateral: while sitting down, ease toward the (animating) seated head X; while
        // approaching or standing up, ease back to the centered X = 0.
        float targetLocalX = transitionKind == TransitionKind.SittingDown ? GetSeatedEyeLocalXOrZero() : 0f;
        seatedCameraLocalX = Mathf.Lerp(transitionStartCameraLocalX, targetLocalX, eased);
        seatedCameraLateralActive = true;
        cameraLocal.x = seatedCameraLocalX;

        owner.mainCamera.transform.localPosition = cameraLocal;
    }

    private void CompleteSitDown()
    {
        if (owner == null || currentSeat == null)
            return;

        currentApproachAnimationSpeed = 0f;
        owner.transform.SetPositionAndRotation(transitionTargetPosition, transitionTargetRotation);
        transitionKind = TransitionKind.None;
        RestoreCharacterControllerAfterTransition();

        if (seatedPose != null)
        {
            // Sitting Idle (or the baked pose) must run at the normal speed again.
            seatedPose.SetAnimationPlaybackSpeed(1f);
            seatedPose.UpdateAnimatedSit(1f);
            bool bakedPoseApplied = seatedPose.CompleteAnimatedSit();
            if (!bakedPoseApplied)
                seatedPose.TryPlayAnimation(SittingIdleStateName, out _);
        }

        FaceSeatedBody();
        ApplySeatedCameraHeight();
        owner.RefreshHudHotkeys();
    }

    private void CompleteStandUp()
    {
        if (owner == null)
            return;

        currentApproachAnimationSpeed = 0f;
        owner.transform.SetPositionAndRotation(transitionTargetPosition, transitionTargetRotation);
        transitionKind = TransitionKind.None;
        RestoreCharacterControllerAfterTransition();
        RestoreCameraHeight();

        if (seatedPose != null)
        {
            // Walking, running and idle must not inherit the stand-up speed.
            seatedPose.SetAnimationPlaybackSpeed(1f);
            seatedPose.PlayLocomotion();
        }

        currentSeat = null;
        seatedPose = null;
        debugHasTvLook = false;
        suppressJumpUntilReleased = true;

        if (owner.interactionPromptText != null)
            owner.interactionPromptText.text = "";
        owner.RefreshHudHotkeys();
    }

    /// <summary>
    /// Pushes an authored stand/approach point outward along the seat facing until the
    /// player capsule overlaps no solid geometry. Scaled furniture can leave the authored
    /// point a couple of centimetres inside a collider; resolving it before the walk/stand
    /// transition prevents the CharacterController from popping the player on re-enable.
    /// </summary>
    private Vector3 ResolveClearStandPosition(Vector3 candidate, Vector3 facing, float groundY)
    {
        if (owner == null || owner.characterController == null)
            return candidate;

        CharacterController controller = owner.characterController;
        Vector3 flatFacing = Flat(facing);
        if (flatFacing.sqrMagnitude < 0.0001f)
            flatFacing = Vector3.forward;
        flatFacing.Normalize();
        Vector3 flatRight = new Vector3(flatFacing.z, 0f, -flatFacing.x);

        bool wasEnabled = controller.enabled;
        if (wasEnabled)
            controller.enabled = false;

        Vector3 resolved = candidate;
        bool foundClear = false;
        try
        {
            if (IsStandCapsuleClear(candidate, controller))
            {
                foundClear = true;
            }
            else
            {
                // Small lateral shifts first: a nearby desk or wall often grazes only one
                // edge of the capsule, and nudging sideways keeps the authored distance in
                // front of the seat instead of pushing the player far back along the aisle.
                for (int step = 1; step <= StandClearanceIterations && !foundClear; step++)
                {
                    float offset = StandClearanceStep * step;
                    Vector3 right = candidate + flatRight * offset;
                    if (IsStandCapsuleClear(right, controller))
                    {
                        resolved = right;
                        foundClear = true;
                        break;
                    }

                    Vector3 left = candidate - flatRight * offset;
                    if (IsStandCapsuleClear(left, controller))
                    {
                        resolved = left;
                        foundClear = true;
                    }
                }

                // If both sides are blocked, step outward along the seat facing.
                for (int step = 1; step <= StandClearanceIterations && !foundClear; step++)
                {
                    Vector3 outward = candidate + flatFacing * (StandClearanceStep * step);
                    if (IsStandCapsuleClear(outward, controller))
                    {
                        resolved = outward;
                        foundClear = true;
                    }
                }
            }
        }
        finally
        {
            if (wasEnabled)
                controller.enabled = true;
        }

        if (!foundClear)
            return candidate;

        resolved.y = groundY;
        return resolved;
    }

    private bool IsStandCapsuleClear(Vector3 rootPosition, CharacterController controller)
    {
        float radius = Mathf.Max(0.05f, controller.radius);
        float height = Mathf.Max(controller.height, radius * 2f);
        float halfHeight = Mathf.Max(0f, height * 0.5f - radius);
        Vector3 capsuleCenter = controller.center;

        // Keep the test capsule just above the floor so the ground collider is not
        // mistaken for an obstacle; furniture still intersects the remaining body volume.
        float floorLift = Mathf.Max(0.05f, controller.skinWidth + 0.01f);
        float bottomY = capsuleCenter.y - halfHeight + floorLift;
        float topY = capsuleCenter.y + halfHeight;
        if (bottomY > topY)
            bottomY = topY;

        Vector3 bottom = rootPosition + Vector3.up * bottomY;
        Vector3 top = rootPosition + Vector3.up * topY;
        Collider[] overlaps = Physics.OverlapCapsule(
            bottom, top, radius, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < overlaps.Length; i++)
        {
            Collider col = overlaps[i];
            if (col == null || col.transform.IsChildOf(owner.transform))
                continue;
            return false;
        }

        return true;
    }

    private void DisableCharacterControllerForTransition()
    {
        if (owner.characterController == null)
        {
            characterControllerWasEnabled = false;
            return;
        }

        characterControllerWasEnabled = owner.characterController.enabled;
        owner.characterController.enabled = false;
    }

    private void RestoreCharacterControllerAfterTransition()
    {
        if (owner.characterController != null)
            owner.characterController.enabled = characterControllerWasEnabled;
    }

    private void EndBakedPose()
    {
        if (owner == null)
            return;

        if (seatedPose == null)
            seatedPose = owner.GetComponent<PlayerSofaSitPose>();
        if (seatedPose != null)
            seatedPose.End();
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

    private void ApplySeatedCameraHeight(bool immediate = false)
    {
        if (owner.mainCamera == null)
            return;

        CaptureDefaultCameraHeight();

        float targetWorldY;
        float targetLocalX = 0f;
        if (seatedPose != null && seatedPose.TryGetSeatedEyeWorldPosition(out Vector3 eyeWorldPos))
        {
            targetWorldY = eyeWorldPos.y + SeatedCameraHeightOffset;
            // Baked poses can sit the head slightly off the seat anchor sideways; follow it.
            targetLocalX = ClampSeatedCameraLocalX(owner.transform.InverseTransformPoint(eyeWorldPos).x);
        }
        else if (currentSeat != null)
        {
            currentSeat.GetSitPose(out Vector3 sitPosition, out _);
            targetWorldY = sitPosition.y + currentSeat.SeatedCameraLocalY + SeatedCameraHeightOffset;
        }
        else
        {
            targetWorldY = owner.transform.position.y + DefaultSeatedCameraLocalY + SeatedCameraHeightOffset;
        }

        float worldY;
        if (immediate)
        {
            worldY = targetWorldY;
            seatedCameraLocalX = targetLocalX;
        }
        else
        {
            // Interpolate in world space so changes of the seated root height do not
            // produce a camera snap when the pose settles, and ease out any residual
            // difference between the predicted transition height and the baked eye line.
            float currentWorldY = owner.mainCamera.transform.position.y;
            float blend = 1f - Mathf.Exp(-SeatedEyeHeightSmoothSpeed * Time.deltaTime);
            worldY = Mathf.Lerp(currentWorldY, targetWorldY, blend);

            // Same smoothing for the lateral axis. Start from the offset this handler last wrote,
            // not from the transform (its X was just reset to 0 by PlayerMovementHandler).
            float currentLocalX = seatedCameraLateralActive ? seatedCameraLocalX : 0f;
            seatedCameraLocalX = Mathf.Lerp(currentLocalX, targetLocalX, blend);
        }
        seatedCameraLateralActive = true;

        Vector3 local = owner.mainCamera.transform.localPosition;
        local.y = worldY - owner.transform.position.y;
        local.x = seatedCameraLocalX;
        owner.mainCamera.transform.localPosition = local;
    }

    private void AimAtSeatTvIfConfigured(float lookUpDegrees)
    {
        if (owner == null || owner.mainCamera == null || currentSeat == null)
            return;

        if (!currentSeat.EnableSofaTvZoom && currentSeat.TvTarget == null)
        {
            owner.LookHandler?.ResetPitch();
            return;
        }

        if (!TryResolveTvTarget(out TvScreenPresenter presenter, out Transform tvRoot))
        {
            owner.LookHandler?.ResetPitch();
            return;
        }

        Vector3 aimPoint = ResolveTvAimPoint(presenter, tvRoot);
        Vector3 toTv = aimPoint - owner.mainCamera.transform.position;
        Vector3 flatToTv = Flat(toTv);
        float flatDist = flatToTv.magnitude;
        if (flatDist < 0.01f)
        {
            owner.LookHandler?.ResetPitch();
            return;
        }

        float desiredYaw = Quaternion.LookRotation(flatToTv / flatDist, Vector3.up).eulerAngles.y;
        if (TryGetSeatedLookYaw(out float seatYaw))
        {
            float yawLimit = Mathf.Max(0f, owner.seatedLookYawLimit);
            float yawOffset = Mathf.Clamp(Mathf.DeltaAngle(seatYaw, desiredYaw), -yawLimit, yawLimit);
            owner.transform.rotation = Quaternion.Euler(0f, seatYaw + yawOffset, 0f);
        }
        else
        {
            owner.transform.rotation = Quaternion.Euler(0f, desiredYaw, 0f);
        }

        float pitchDegrees = -Mathf.Atan2(toTv.y, flatDist) * Mathf.Rad2Deg - lookUpDegrees;
        owner.LookHandler?.SetPitch(pitchDegrees);
    }

    private float GetSeatedEyeLocalXOrZero()
    {
        if (seatedPose != null && seatedPose.TryGetSeatedEyeWorldPosition(out Vector3 eyeWorldPos))
            return ClampSeatedCameraLocalX(owner.transform.InverseTransformPoint(eyeWorldPos).x);
        return 0f;
    }

    private static float ClampSeatedCameraLocalX(float localX)
    {
        return Mathf.Clamp(localX, -MaxSeatedCameraLateralOffset, MaxSeatedCameraLateralOffset);
    }

    private void RestoreCameraHeight()
    {
        seatedCameraLocalX = 0f;
        seatedCameraLateralActive = false;
        if (owner.mainCamera == null)
            return;

        Vector3 local = owner.mainCamera.transform.localPosition;
        // Standing camera is centered on the body (prefab X = 0).
        local.x = 0f;
        if (cameraHeightCaptured)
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
        float targetFov = lookingAtTv ? owner.ScaleZoomedFov(ZoomedFov) : defaultFov;
        owner.mainCamera.fieldOfView = Mathf.Lerp(
            owner.mainCamera.fieldOfView,
            targetFov,
            Time.deltaTime * FovLerpSpeed);

        tvZoomApplied = lookingAtTv;
        tvZoomReturning = false;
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

        if (!TryResolveTvTarget(out TvScreenPresenter presenter, out tvRoot))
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

    private bool TryResolveTvTarget(out TvScreenPresenter presenter, out Transform tvRoot)
    {
        presenter = null;
        tvRoot = null;
        if (currentSeat != null && currentSeat.TvTarget != null)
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

        return tvRoot != null;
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

        defaultFov = owner.BaseFieldOfView;
        fovCaptured = true;
    }

    private void ClearTvZoomImmediate()
    {
        if (owner.mainCamera != null && fovCaptured)
            owner.mainCamera.fieldOfView = defaultFov;
        tvZoomApplied = false;
        tvZoomReturning = false;
    }

    private void ClearTvZoomLerp()
    {
        if (!fovCaptured || owner.mainCamera == null)
            return;

        if (!tvZoomApplied && Mathf.Abs(owner.mainCamera.fieldOfView - defaultFov) < 0.05f)
        {
            tvZoomReturning = false;
            return;
        }

        tvZoomReturning = true;

        owner.mainCamera.fieldOfView = Mathf.Lerp(
            owner.mainCamera.fieldOfView,
            defaultFov,
            Time.deltaTime * FovLerpSpeed);

        if (Mathf.Abs(owner.mainCamera.fieldOfView - defaultFov) < 0.05f)
        {
            owner.mainCamera.fieldOfView = defaultFov;
            tvZoomApplied = false;
            tvZoomReturning = false;
        }
    }
}

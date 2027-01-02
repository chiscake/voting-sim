using UnityEngine;

/// <summary>
/// FOV zoom toward the in-hand phone screen while the phone modal is open,
/// and toward an inspected hand item (passport etc.) via Begin(targetFov, lerpSpeed).
/// Uses unscaled time so the lerp still runs when <c>timeScale</c> is 0.
/// Coordinates with sofa→TV zoom: phone owns FOV while open; on close FOV returns
/// to default so <see cref="PlayerSitHandler"/> can re-apply TV zoom if still valid.
/// </summary>
public class PlayerPhoneFovHandler
{
    private readonly PlayerController owner;
    private bool active;
    private bool returning;
    private float defaultFov = 60f;
    private bool fovCaptured;
    private float activeTargetFov;
    private float activeLerpSpeed;
    private bool hasCustomZoom;

    public PlayerPhoneFovHandler(PlayerController owner)
    {
        this.owner = owner;
    }

    public bool IsActive => active;

    /// <summary>Re-reads the base FOV after the FOV setting changes; the camera itself is not touched here.</summary>
    public void OnBaseFieldOfViewChanged()
    {
        if (fovCaptured && owner != null)
            defaultFov = owner.BaseFieldOfView;
    }

    private float ZoomedFov => owner != null ? owner.ScaleZoomedFov(owner.PhoneZoomedFov) : 32f;
    private float FovLerpSpeed => owner != null ? owner.PhoneFovLerpSpeed : 10f;

    /// <summary>
    /// Take FOV ownership for the phone modal. Call after TV zoom is suppressed
    /// so both systems do not write <see cref="Camera.fieldOfView"/> at once.
    /// </summary>
    public void Begin()
    {
        hasCustomZoom = false;
        BeginInternal(ZoomedFov, FovLerpSpeed);
    }

    /// <summary>
    /// Take FOV ownership with an explicit target FOV and lerp speed (e.g. hand item inspect zoom).
    /// Same ownership rules as <see cref="Begin()"/>; End() returns to default with the same lerp speed.
    /// </summary>
    public void Begin(float targetFov, float lerpSpeed)
    {
        hasCustomZoom = true;
        activeTargetFov = targetFov;
        activeLerpSpeed = lerpSpeed;
        BeginInternal(targetFov, lerpSpeed);
    }

    private void BeginInternal(float targetFov, float lerpSpeed)
    {
        CaptureDefaultFov();
        active = true;
        returning = false;
        if (lerpSpeed <= 0.0001f && owner.mainCamera != null)
            owner.mainCamera.fieldOfView = hasCustomZoom ? owner.ScaleZoomedFov(targetFov) : targetFov;
    }

    private float CurrentTargetFov => hasCustomZoom ? owner.ScaleZoomedFov(activeTargetFov) : ZoomedFov;
    private float CurrentLerpSpeed => hasCustomZoom ? activeLerpSpeed : FovLerpSpeed;

    /// <summary>
    /// Release phone FOV back toward default using the same lerp speed as the zoom-in.
    /// TV zoom may resume once the return finishes.
    /// </summary>
    public void End()
    {
        if (!fovCaptured || owner.mainCamera == null || CurrentLerpSpeed <= 0.0001f || !active)
        {
            active = false;
            returning = false;
            hasCustomZoom = false;
            if (owner.mainCamera != null && fovCaptured)
                owner.mainCamera.fieldOfView = defaultFov;
            return;
        }

        returning = true;
        if (Mathf.Abs(owner.mainCamera.fieldOfView - defaultFov) < 0.05f)
        {
            owner.mainCamera.fieldOfView = defaultFov;
            active = false;
            returning = false;
            hasCustomZoom = false;
        }
    }

    public void Update()
    {
        if (!active || owner.mainCamera == null)
            return;

        CaptureDefaultFov();

        float targetFov = returning ? defaultFov : CurrentTargetFov;
        float lerpSpeed = CurrentLerpSpeed;
        // lerp speed 0 → snap immediately (no ease-in).
        if (lerpSpeed <= 0.0001f)
        {
            owner.mainCamera.fieldOfView = targetFov;
            if (returning)
            {
                active = false;
                returning = false;
                hasCustomZoom = false;
            }
            return;
        }

        float dt = Time.unscaledDeltaTime;
        owner.mainCamera.fieldOfView = Mathf.Lerp(
            owner.mainCamera.fieldOfView,
            targetFov,
            dt * lerpSpeed);

        if (Mathf.Abs(owner.mainCamera.fieldOfView - targetFov) < 0.05f)
        {
            owner.mainCamera.fieldOfView = targetFov;
            if (returning)
            {
                active = false;
                returning = false;
                hasCustomZoom = false;
            }
        }
    }

    private void CaptureDefaultFov()
    {
        if (fovCaptured || owner.mainCamera == null)
            return;

        // The restore target is the base FOV (FOV setting or authored camera FOV),
        // never a mid-zoom camera FOV.
        defaultFov = owner.BaseFieldOfView;
        fovCaptured = true;
    }
}

using UnityEngine;

/// <summary>
/// FOV zoom toward the in-hand phone screen while the phone modal is open.
/// Uses unscaled time so the lerp still runs when <c>timeScale</c> is 0.
/// Coordinates with sofa→TV zoom: phone owns FOV while open; on close FOV returns
/// to default so <see cref="PlayerSitHandler"/> can re-apply TV zoom if still valid.
/// </summary>
public class PlayerPhoneFovHandler
{
    private readonly PlayerController owner;
    private bool active;
    private float defaultFov = 60f;
    private bool fovCaptured;

    public PlayerPhoneFovHandler(PlayerController owner)
    {
        this.owner = owner;
    }

    public bool IsActive => active;

    private float ZoomedFov => owner != null ? owner.PhoneZoomedFov : 32f;
    private float FovLerpSpeed => owner != null ? owner.PhoneFovLerpSpeed : 10f;

    /// <summary>
    /// Take FOV ownership for the phone modal. Call after TV zoom is suppressed
    /// so both systems do not write <see cref="Camera.fieldOfView"/> at once.
    /// </summary>
    public void Begin()
    {
        CaptureDefaultFov();
        active = true;
        if (FovLerpSpeed <= 0.0001f && owner.mainCamera != null)
            owner.mainCamera.fieldOfView = ZoomedFov;
    }

    /// <summary>
    /// Release phone FOV and snap back to default. TV zoom may resume on the next
    /// unpaused sit update if the player is still looking at the TV.
    /// </summary>
    public void End()
    {
        active = false;
        if (owner.mainCamera != null && fovCaptured)
            owner.mainCamera.fieldOfView = defaultFov;
    }

    public void Update()
    {
        if (!active || owner.mainCamera == null)
            return;

        CaptureDefaultFov();

        float targetFov = ZoomedFov;
        float lerpSpeed = FovLerpSpeed;
        // lerp speed 0 → snap immediately (no ease-in).
        if (lerpSpeed <= 0.0001f)
        {
            owner.mainCamera.fieldOfView = targetFov;
            return;
        }

        float dt = Time.unscaledDeltaTime;
        owner.mainCamera.fieldOfView = Mathf.Lerp(
            owner.mainCamera.fieldOfView,
            targetFov,
            dt * lerpSpeed);

        if (Mathf.Abs(owner.mainCamera.fieldOfView - targetFov) < 0.05f)
            owner.mainCamera.fieldOfView = targetFov;
    }

    private void CaptureDefaultFov()
    {
        if (fovCaptured || owner.mainCamera == null)
            return;

        // Prefer sit handler's captured standing/seated default so a mid-TV-zoom
        // FOV is never stored as the restore target.
        PlayerSitHandler sit = owner.SitHandler;
        if (sit != null && sit.TryGetDefaultFov(out float sitDefault))
        {
            defaultFov = sitDefault;
            fovCaptured = true;
            return;
        }

        defaultFov = owner.mainCamera.fieldOfView;
        fovCaptured = true;
    }
}

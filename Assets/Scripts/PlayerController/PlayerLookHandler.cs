using UnityEngine;

public class PlayerLookHandler
{
    private PlayerController owner;
    private float verticalRotation = 0f;

    public PlayerLookHandler(PlayerController owner)
    {
        this.owner = owner;
    }

    /// <summary>Resets the camera pitch to the horizon (used when placing the player at a spawn point).</summary>
    public void ResetPitch()
    {
        verticalRotation = 0f;
        if (owner.mainCamera != null)
            owner.mainCamera.transform.localRotation = Quaternion.identity;
    }

    /// <summary>Sets the camera pitch in degrees (positive looks down), clamped to current look limits.</summary>
    public void SetPitch(float pitchDegrees)
    {
        bool sitting = owner.SitHandler != null && owner.SitHandler.IsSitting && owner.SitHandler.CurrentSeat != null;
        float upLimit = sitting ? Mathf.Max(0f, owner.seatedLookUpLimit) : owner.maxLookAngle;
        float downLimit = sitting ? Mathf.Max(0f, owner.seatedLookDownLimit) : owner.maxLookAngle;
        verticalRotation = Mathf.Clamp(pitchDegrees, -upLimit, downLimit);
        if (owner.mainCamera != null)
            owner.mainCamera.transform.localRotation = Quaternion.Euler(verticalRotation, 0f, 0f);
    }

    public void LateUpdate()
    {
        if (owner.lookAction == null || owner.mainCamera == null) return;

        // Lock look input while the character is automatically approaching, sitting,
        // or standing. The player can look freely again once the transition completes.
        if (owner.SitHandler != null && owner.SitHandler.IsTransitioning)
            return;

        Vector2 lookInput = owner.lookAction.action.ReadValue<Vector2>();

        float sensitivity = owner.lookSensitivity * SettingsManager.GetMouseSensitivityMultiplier();
        float mouseX = lookInput.x * sensitivity;
        float mouseY = lookInput.y * sensitivity;

        bool sitting = owner.SitHandler != null && owner.SitHandler.IsSitting && owner.SitHandler.CurrentSeat != null;
        if (sitting)
            ApplySeatedYaw(mouseX);
        else
            owner.transform.Rotate(Vector3.up * mouseX);

        verticalRotation -= mouseY;
        float upLimit = sitting ? Mathf.Max(0f, owner.seatedLookUpLimit) : owner.maxLookAngle;
        float downLimit = sitting ? Mathf.Max(0f, owner.seatedLookDownLimit) : owner.maxLookAngle;
        verticalRotation = Mathf.Clamp(verticalRotation, -upLimit, downLimit);
        owner.mainCamera.transform.localRotation = Quaternion.Euler(verticalRotation, 0f, 0f);
    }

    private void ApplySeatedYaw(float mouseX)
    {
        float seatYaw;
        if (!owner.SitHandler.TryGetSeatedLookYaw(out seatYaw))
            seatYaw = owner.transform.eulerAngles.y;

        float yawOffset = Mathf.DeltaAngle(seatYaw, owner.transform.eulerAngles.y) + mouseX;
        float yawLimit = Mathf.Max(0f, owner.seatedLookYawLimit);
        yawOffset = Mathf.Clamp(yawOffset, -yawLimit, yawLimit);
        owner.transform.rotation = Quaternion.Euler(0f, seatYaw + yawOffset, 0f);
    }
}

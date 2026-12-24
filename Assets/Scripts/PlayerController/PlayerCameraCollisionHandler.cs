using UnityEngine;

/// <summary>
/// Keeps the FPS camera out of world geometry after look / head-bob have placed it.
/// Sphere-casts from a point behind the eyes toward the desired eye position, then
/// depenetrates residual overlaps so the near clip plane cannot slice walls or corners.
/// </summary>
public class PlayerCameraCollisionHandler
{
    private static readonly Vector3[] ProbeDirections =
    {
        Vector3.forward, Vector3.back, Vector3.left, Vector3.right,
        (Vector3.forward + Vector3.left).normalized,
        (Vector3.forward + Vector3.right).normalized,
        (Vector3.back + Vector3.left).normalized,
        (Vector3.back + Vector3.right).normalized,
        Vector3.up, Vector3.down
    };

    private readonly PlayerController owner;
    private readonly RaycastHit[] hitBuffer = new RaycastHit[16];
    private readonly Collider[] overlapBuffer = new Collider[16];
    /// <summary>
    /// Authored camera local position (prefab). Nothing else writes local Z, so a push
    /// away from geometry would otherwise stay in localPosition forever.
    /// </summary>
    private Vector3 restCameraLocal;
    private bool restCaptured;

    public PlayerCameraCollisionHandler(PlayerController owner)
    {
        this.owner = owner;
        CaptureRestCameraLocal();
    }

    private void CaptureRestCameraLocal()
    {
        if (restCaptured || owner == null || owner.mainCamera == null)
            return;

        restCameraLocal = owner.mainCamera.transform.localPosition;
        restCaptured = true;
    }

    public void ApplyNearClip()
    {
        if (owner.mainCamera == null) return;
        owner.mainCamera.nearClipPlane = owner.cameraNearClipPlane;
    }

    public void LateUpdate()
    {
        if (owner.mainCamera == null) return;

        Transform camTransform = owner.mainCamera.transform;
        CaptureRestCameraLocal();
        Vector3 desiredLocal = camTransform.localPosition;
        // Local Z is not driven by look, head-bob or sitting. Start every frame from the
        // authored Z so a push (for example when a jump lifts the camera into the ceiling
        // lamp, where the push cannot go up because Y is kept) lasts only while the
        // obstruction is there instead of sticking until the scene is reloaded.
        if (restCaptured)
            desiredLocal.z = restCameraLocal.z;

        float radius = Mathf.Max(
            owner.cameraCollisionRadius,
            owner.cameraNearClipPlane + owner.cameraCollisionSkin);

        // Cast origin sits on the capsule axis, slightly behind the eyes so a forward
        // eye offset (or head-bob lateral drift) is pulled back before entering walls.
        Vector3 originLocal = new Vector3(0f, desiredLocal.y, -owner.cameraCollisionPullBack);
        Vector3 originWorld = owner.transform.TransformPoint(originLocal);
        Vector3 desiredWorld = owner.transform.TransformPoint(desiredLocal);

        Vector3 finalWorld = desiredWorld;
        Vector3 toDesired = desiredWorld - originWorld;
        float distance = toDesired.magnitude;

        if (distance > 1e-4f)
        {
            Vector3 direction = toDesired / distance;
            if (TrySphereCast(originWorld, radius, direction, distance, out RaycastHit hit))
            {
                float safeDistance = CameraCollisionMath.SafeCastDistance(
                    hit.distance,
                    owner.cameraCollisionSkin);
                finalWorld = originWorld + direction * safeDistance;
            }
        }

        finalWorld = ResolveOverlaps(finalWorld, originWorld, radius);

        Vector3 finalLocal = owner.transform.InverseTransformPoint(finalWorld);
        finalLocal.y = desiredLocal.y;
        camTransform.localPosition = finalLocal;
    }

    private bool TrySphereCast(
        Vector3 origin,
        float radius,
        Vector3 direction,
        float maxDistance,
        out RaycastHit closest)
    {
        closest = default;
        int count = Physics.SphereCastNonAlloc(
            origin,
            radius,
            direction,
            hitBuffer,
            maxDistance,
            owner.cameraObstacleMask,
            QueryTriggerInteraction.Ignore);

        float bestDistance = float.MaxValue;
        bool found = false;

        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = hitBuffer[i];
            if (IsSelfCollider(hit.collider)) continue;
            if (hit.distance >= bestDistance) continue;

            bestDistance = hit.distance;
            closest = hit;
            found = true;
        }

        return found;
    }

    private Vector3 ResolveOverlaps(Vector3 cameraWorld, Vector3 originWorld, float radius)
    {
        float keepClear = radius + owner.cameraCollisionSkin;
        Vector3 resolved = cameraWorld;

        // Directional probes catch near-plane corner cuts that a single overlap miss.
        for (int i = 0; i < ProbeDirections.Length; i++)
        {
            Vector3 dir = owner.transform.TransformDirection(ProbeDirections[i]);
            if (!TrySphereCast(resolved, radius * 0.35f, dir, keepClear, out RaycastHit hit))
                continue;

            float penetration = keepClear - hit.distance;
            if (penetration > 0f)
                resolved -= dir * penetration;
        }

        int overlapCount = Physics.OverlapSphereNonAlloc(
            resolved,
            keepClear,
            overlapBuffer,
            owner.cameraObstacleMask,
            QueryTriggerInteraction.Ignore);

        for (int i = 0; i < overlapCount; i++)
        {
            Collider other = overlapBuffer[i];
            if (IsSelfCollider(other)) continue;

            Vector3 closest = other.ClosestPoint(resolved);
            Vector3 push = resolved - closest;
            float pushMag = push.magnitude;

            if (pushMag < 1e-4f)
            {
                Vector3 towardOrigin = originWorld - resolved;
                if (towardOrigin.sqrMagnitude < 1e-6f)
                    towardOrigin = -owner.transform.forward;
                resolved += towardOrigin.normalized * keepClear;
            }
            else if (pushMag < keepClear)
            {
                resolved = closest + push / pushMag * keepClear;
            }
        }

        // If still overlapping, binary-search back toward the cast origin.
        if (IsOverlapping(resolved, keepClear))
        {
            Vector3 lo = originWorld;
            Vector3 hi = resolved;
            for (int i = 0; i < 6; i++)
            {
                Vector3 mid = (lo + hi) * 0.5f;
                if (IsOverlapping(mid, keepClear))
                    hi = mid;
                else
                    lo = mid;
            }

            resolved = lo;
        }

        return resolved;
    }

    private bool IsOverlapping(Vector3 worldPosition, float radius)
    {
        int overlapCount = Physics.OverlapSphereNonAlloc(
            worldPosition,
            radius,
            overlapBuffer,
            owner.cameraObstacleMask,
            QueryTriggerInteraction.Ignore);

        for (int i = 0; i < overlapCount; i++)
        {
            if (!IsSelfCollider(overlapBuffer[i]))
                return true;
        }

        return false;
    }

    private bool IsSelfCollider(Collider collider)
    {
        if (collider == null) return true;
        Transform t = collider.transform;
        return t == owner.transform || t.IsChildOf(owner.transform);
    }
}

/// <summary>Pure helpers for camera collision distance clamping.</summary>
public static class CameraCollisionMath
{
    public static float SafeCastDistance(float hitDistance, float skin, float minDistance = 0f)
    {
        return Mathf.Max(minDistance, hitDistance - Mathf.Max(0f, skin));
    }

    /// <summary>
    /// Minimum near-clip that still fits inside a capsule cross-section of the given radius
    /// after a forward eye offset (used to validate prefab tuning).
    /// </summary>
    public static float MaxSafeNearClip(float capsuleRadiusAtEye, float forwardEyeOffset, float margin)
    {
        return Mathf.Max(0.01f, capsuleRadiusAtEye - Mathf.Abs(forwardEyeOffset) - Mathf.Max(0f, margin));
    }
}

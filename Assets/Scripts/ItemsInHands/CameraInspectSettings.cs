using System;
using UnityEngine;

/// <summary>
/// Shared camera-space inspect pose and FOV zoom settings, used by the phone view
/// (<see cref="PhoneViewCameraAnchor"/>) and by inspectable hand items (<see cref="InspectableHandItem"/>).
/// Declare the owning field with an initializer (e.g. <c>= CameraInspectSettings.CreatePhoneViewDefaults()</c>):
/// Unity zero-initializes structs that are missing from serialized data, ignoring field initializers inside the struct.
/// </summary>
[Serializable]
public struct CameraInspectSettings
{
    [Tooltip("Where the inspected point (pivot) sits, in camera space (x right, y up, z forward), metres.")]
    public Vector3 centerPosition;

    [Tooltip("Extra rotation relative to the camera, degrees. For hand items zero = the item's inspect base rotation faces the camera.")]
    public Vector3 euler;

    [Tooltip("Uniform scale multiplier while inspecting (1 = same size as authored).")]
    [Min(0.01f)] public float scale;

    [Tooltip("Transition speed in full transitions per second (4 = ~0.25 s each way). 0 = instant.")]
    [Min(0f)] public float transitionSpeed;

    [Tooltip("Easing of the transition between the resting pose and the inspect pose.")]
    public AnimationCurve curve;

    [Tooltip("Zoom the gameplay camera FOV while inspecting.")]
    public bool enableZoom;

    [Tooltip("Gameplay camera FOV while inspecting (default standing FOV is ~60; the phone uses 21).")]
    [Range(5f, 120f)] public float zoomedFov;

    [Tooltip("Unscaled-time lerp speed toward zoomedFov and back. 0 = instant snap.")]
    [Min(0f)] public float fovLerpSpeed;

    /// <summary>Values matching the phone view defaults on Player.prefab.</summary>
    public static CameraInspectSettings CreatePhoneViewDefaults()
    {
        return new CameraInspectSettings
        {
            centerPosition = new Vector3(0f, 0f, 0.45f),
            // Screen faces +Y on the mesh. (90,180,0) points it at the camera with volume keys on the right.
            euler = new Vector3(90f, 180f, 0f),
            scale = 1f,
            transitionSpeed = 6f,
            curve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f),
            enableZoom = true,
            zoomedFov = 21f,
            fovLerpSpeed = 12f,
        };
    }

    /// <summary>Values matching the passport 3D inspect in hand.</summary>
    public static CameraInspectSettings CreateHandItemDefaults()
    {
        return new CameraInspectSettings
        {
            centerPosition = new Vector3(0f, 0f, 0.36f),
            euler = Vector3.zero,
            scale = 1f,
            transitionSpeed = 4f,
            curve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f),
            enableZoom = true,
            zoomedFov = 40f,
            fovLerpSpeed = 10f,
        };
    }

    /// <summary>Eased progress for a linear 0..1 transition.</summary>
    public float EvaluateCurve(float progress)
    {
        float p = Mathf.Clamp01(progress);
        return curve != null && curve.length > 0 ? curve.Evaluate(p) : p;
    }

    /// <summary>
    /// World pose in front of the camera such that <paramref name="pivotLocal"/> (object space, scaled by
    /// <paramref name="objectScale"/>) lands at <see cref="centerPosition"/> and the object rotation is
    /// camera * euler * <paramref name="baseRotationLocal"/>.
    /// <paramref name="extraCameraLocalOffset"/> shifts the result in camera space (e.g. the phone slide-in).
    /// </summary>
    public readonly void ComputeCameraWorldPose(
        Transform cameraTransform,
        Vector3 pivotLocal,
        Quaternion baseRotationLocal,
        Vector3 objectScale,
        Vector3 extraCameraLocalOffset,
        out Vector3 worldPosition,
        out Quaternion worldRotation)
    {
        worldRotation = cameraTransform.rotation * Quaternion.Euler(euler) * baseRotationLocal;
        Vector3 pivotOffset = worldRotation * Vector3.Scale(pivotLocal, objectScale);
        worldPosition = cameraTransform.TransformPoint(centerPosition + extraCameraLocalOffset) - pivotOffset;
    }

    public readonly void ComputeCameraWorldPose(
        Transform cameraTransform,
        Vector3 pivotLocal,
        Quaternion baseRotationLocal,
        Vector3 objectScale,
        out Vector3 worldPosition,
        out Quaternion worldRotation)
    {
        ComputeCameraWorldPose(cameraTransform, pivotLocal, baseRotationLocal, objectScale, Vector3.zero,
            out worldPosition, out worldRotation);
    }
}

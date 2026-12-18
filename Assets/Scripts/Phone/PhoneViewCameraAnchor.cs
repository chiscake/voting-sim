using UnityEngine;

/// <summary>
/// Positions the handheld phone prop relative to the gameplay camera without parenting under
/// <see cref="Camera"/> — Unity's Scene view skips renderers under active camera transforms.
/// </summary>
[DisallowMultipleComponent]
public class PhoneViewCameraAnchor : MonoBehaviour
{
    [SerializeField] private Transform cameraTransform;
    [SerializeField] private Vector3 offsetLocalPosition = new Vector3(0f, 0f, 0.45f);
    [SerializeField] private Vector3 offsetLocalEuler = new Vector3(-90f, 0f, 0f);
    [SerializeField] private float uniformScale = 2.4f;

    public void Configure(Transform gameplayCamera, Vector3 localPosition, Vector3 localEuler, float scale)
    {
        cameraTransform = gameplayCamera;
        offsetLocalPosition = localPosition;
        offsetLocalEuler = localEuler;
        uniformScale = scale;
        ApplyPose();
    }

    private void Awake()
    {
        if (cameraTransform == null)
        {
            var cam = GetComponentInParent<Camera>();
            if (cam != null)
                cameraTransform = cam.transform;
        }
    }

    private void LateUpdate()
    {
        ApplyPose();
    }

    private void ApplyPose()
    {
        if (cameraTransform == null)
            return;

        Quaternion offsetRot = Quaternion.Euler(offsetLocalEuler);
        transform.SetPositionAndRotation(
            cameraTransform.position + cameraTransform.rotation * offsetLocalPosition,
            cameraTransform.rotation * offsetRot);
        transform.localScale = Vector3.one * uniformScale;
    }
}
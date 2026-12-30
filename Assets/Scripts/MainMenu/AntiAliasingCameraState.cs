using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Original camera state remembered by <see cref="AntiAliasingApplier"/> so switching back
/// to Off/MSAA restores post-processing and volume masks instead of leaving FXAA/SMAA scaffolding.
/// Runtime-only component (added with <c>AddComponent</c>, never serialized).
/// </summary>
[DisallowMultipleComponent]
public sealed class AntiAliasingCameraState : MonoBehaviour
{
    public bool Initialized { get; set; }
    public AntialiasingMode OriginalAntialiasing { get; set; }
    public AntialiasingQuality OriginalAntialiasingQuality { get; set; }
    public bool OriginalRenderPostProcessing { get; set; }
    public int OriginalVolumeLayerMask { get; set; }
    public bool OriginalAllowMSAA { get; set; }
}

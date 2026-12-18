using UnityEngine;

/// <summary>
/// Marker on the off-screen <c>PhoneCanvas</c>. Kit text/button styles under this root
/// multiply typography by <see cref="VsUiTheme.phoneFontScale"/> so copy stays legible
/// on the in-world RT (CanvasScaler alone cannot enlarge text without camera cancel).
/// </summary>
[DisallowMultipleComponent]
public class PhoneUiRoot : MonoBehaviour
{
}

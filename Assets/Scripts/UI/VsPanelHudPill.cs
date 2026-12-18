using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Dark HUD pill chrome (bg-hud, radius pill).
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Image))]
public class VsPanelHudPill : MonoBehaviour
{
    [SerializeField] private VsUiTheme theme;
    [SerializeField] private Image background;

    private void Awake() => Apply();
    private void OnValidate() => Apply();

    public void Configure(VsUiTheme uiTheme)
    {
        theme = uiTheme;
        Apply();
    }

    public void Apply()
    {
        if (background == null)
            background = GetComponent<Image>();
        var t = theme != null ? theme : VsUiTheme.Active;
        if (t == null || background == null)
            return;

        background.color = t.bgHud;
        if (t.roundedSprite != null)
        {
            background.sprite = t.roundedSprite;
            background.type = Image.Type.Sliced;
            background.pixelsPerUnitMultiplier = 100f / Mathf.Max(8f, t.radiusPill > 100f ? 28f : t.radiusPill);
        }
    }
}

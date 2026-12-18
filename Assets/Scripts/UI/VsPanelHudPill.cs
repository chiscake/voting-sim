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
        Sprite pillSprite = t.pillSprite != null ? t.pillSprite : t.roundedSprite;
        if (pillSprite != null)
        {
            background.sprite = pillSprite;
            background.type = Image.Type.Sliced;
            float h = ((RectTransform)background.transform).rect.height;
            if (h < 1f)
                h = 40f;
            float borderPx = Mathf.Max(1f, pillSprite.border.x);
            background.pixelsPerUnitMultiplier = borderPx / (h * 0.5f);
        }
    }
}

using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Card surface: white, medium radius, soft card shadow.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Image))]
public class VsPanelCard : MonoBehaviour
{
    [SerializeField] private VsUiTheme theme;
    [SerializeField] private Image background;
    [SerializeField] private Shadow cardShadow;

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

        background.color = t.bgSurface;
        if (t.roundedSprite != null)
        {
            background.sprite = t.roundedSprite;
            background.type = Image.Type.Sliced;
            background.pixelsPerUnitMultiplier = 100f / Mathf.Max(1f, t.radiusMd);
        }

        if (cardShadow == null)
            cardShadow = GetComponent<Shadow>() ?? gameObject.AddComponent<Shadow>();
        cardShadow.effectColor = t.cardShadowColor;
        cardShadow.effectDistance = t.cardShadowDistance;
        cardShadow.useGraphicAlpha = true;
    }
}

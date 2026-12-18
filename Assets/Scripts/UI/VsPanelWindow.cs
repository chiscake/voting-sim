using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Large window chrome: paper surface, large radius, window shadow.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Image))]
public class VsPanelWindow : MonoBehaviour
{
    [SerializeField] private VsUiTheme theme;
    [SerializeField] private Image background;
    [SerializeField] private Shadow windowShadow;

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

        background.color = t.bgPaper;
        if (t.roundedSprite != null)
        {
            background.sprite = t.roundedSprite;
            background.type = Image.Type.Sliced;
            background.pixelsPerUnitMultiplier = 100f / Mathf.Max(1f, t.radiusXl);
        }

        if (windowShadow == null)
            windowShadow = GetComponent<Shadow>() ?? gameObject.AddComponent<Shadow>();
        windowShadow.effectColor = t.windowShadowColor;
        windowShadow.effectDistance = t.windowShadowDistance;
        windowShadow.useGraphicAlpha = true;
    }
}

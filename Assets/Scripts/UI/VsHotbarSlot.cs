using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// HUD hotbar slot: muted surface, rounded, selected accent border.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Image))]
public class VsHotbarSlot : MonoBehaviour
{
    [SerializeField] private VsUiTheme theme;
    [SerializeField] private Image background;
    [SerializeField] private UnityEngine.UI.Outline selectionOutline;
    [SerializeField] private bool selected;

    private void Awake() => Apply();
    private void OnValidate() => Apply();

    public void Configure(VsUiTheme uiTheme)
    {
        theme = uiTheme;
        Apply();
    }

    public void SetSelected(bool isSelected)
    {
        selected = isSelected;
        Apply();
    }

    public void Apply()
    {
        if (background == null)
            background = GetComponent<Image>();
        var t = theme != null ? theme : VsUiTheme.Active;
        if (t == null || background == null)
            return;

        background.color = selected ? t.bgSurface : t.bgMuted;
        if (t.roundedSprite != null)
        {
            background.sprite = t.roundedSprite;
            background.type = Image.Type.Sliced;
            background.pixelsPerUnitMultiplier = 100f / Mathf.Max(1f, t.radiusSm);
        }

        if (selectionOutline == null)
            selectionOutline = GetComponent<UnityEngine.UI.Outline>() ?? gameObject.AddComponent<UnityEngine.UI.Outline>();
        selectionOutline.enabled = selected;
        selectionOutline.effectColor = t.borderAccent;
        selectionOutline.effectDistance = new Vector2(2f, -2f);
    }
}

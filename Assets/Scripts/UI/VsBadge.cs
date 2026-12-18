using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Small pill badge (blue / amber / green).
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Image))]
public class VsBadge : MonoBehaviour
{
    [SerializeField] private VsUiTheme theme;
    [SerializeField] private VsBadgeTone tone = VsBadgeTone.Blue;
    [SerializeField] private Image background;
    [SerializeField] private TextMeshProUGUI label;

    private void Awake() => Apply();
    private void OnValidate() => Apply();

    public void Configure(VsUiTheme uiTheme, VsBadgeTone badgeTone, string text = null)
    {
        theme = uiTheme;
        tone = badgeTone;
        if (text != null && label != null)
            label.text = text;
        Apply();
    }

    public void Apply()
    {
        if (background == null)
            background = GetComponent<Image>();
        if (label == null)
            label = GetComponentInChildren<TextMeshProUGUI>(true);
        var t = theme != null ? theme : VsUiTheme.Active;
        if (t == null || background == null)
            return;

        background.color = tone switch
        {
            VsBadgeTone.Amber => t.bgBadgeAmber,
            VsBadgeTone.Green => t.bgBadgeGreen,
            _ => t.bgBadgeBlue
        };
        if (t.roundedSprite != null)
        {
            background.sprite = t.roundedSprite;
            background.type = Image.Type.Sliced;
        }

        if (label != null)
        {
            if (t.fontCaption != null)
            {
                label.font = t.fontCaption;
                label.fontSharedMaterial = t.fontCaption.material;
            }

            label.fontSize = t.captionSize;
            label.characterSpacing = t.captionTracking;
            label.color = tone switch
            {
                VsBadgeTone.Amber => t.textAccent,
                VsBadgeTone.Green => t.textSuccess,
                _ => t.textBrand
            };
            label.alignment = TextAlignmentOptions.Center;
        }
    }
}

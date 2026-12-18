using TMPro;
using UnityEngine;
using UnityEngine.UI;
using TextAlignmentOptions = TMPro.TextAlignmentOptions;

/// <summary>
/// Styles a TMP_InputField to kit InputField (surface, border, Nunito body).
/// </summary>
[DisallowMultipleComponent]
public class VsInputFieldStyle : MonoBehaviour
{
    private const TextAlignmentOptions InputTextAlignment = TextAlignmentOptions.MidlineLeft;
    [SerializeField] private VsUiTheme theme;
    [SerializeField] private TMP_InputField inputField;
    [SerializeField] private Image background;
    [SerializeField] private UnityEngine.UI.Outline border;

    private void Awake() => Apply();
    private void OnValidate() => Apply();

    public void Configure(VsUiTheme uiTheme)
    {
        theme = uiTheme;
        Apply();
    }

    public void Apply()
    {
        if (inputField == null)
            inputField = GetComponent<TMP_InputField>();
        if (background == null)
            background = GetComponent<Image>();
        var t = theme != null ? theme : VsUiTheme.Active;
        if (t == null)
            return;

        if (background != null)
        {
            background.color = t.bgSurface;
            if (t.roundedSprite != null)
            {
                background.sprite = t.roundedSprite;
                background.type = Image.Type.Sliced;
                background.pixelsPerUnitMultiplier = 100f / Mathf.Max(1f, t.radiusSm);
            }
        }

        if (border == null)
            border = GetComponent<UnityEngine.UI.Outline>() ?? gameObject.AddComponent<UnityEngine.UI.Outline>();
        border.effectColor = t.borderDefault;
        border.effectDistance = new Vector2(1.5f, -1.5f);
        border.useGraphicAlpha = true;

        if (inputField == null)
            return;

        if (inputField.textComponent != null)
        {
            var text = inputField.textComponent;
            if (t.fontBody != null)
            {
                text.font = t.fontBody;
                text.fontSharedMaterial = t.fontBody.material;
            }

            text.fontSize = t.bodySize;
            text.color = t.textPrimary;
            text.alignment = InputTextAlignment;
            text.horizontalAlignment = HorizontalAlignmentOptions.Left;
            text.verticalAlignment = VerticalAlignmentOptions.Geometry;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.extraPadding = false;
            text.margin = Vector4.zero;
            StretchToParent(text.rectTransform);
        }

        if (inputField.placeholder is TextMeshProUGUI placeholder)
        {
            if (t.fontBody != null)
            {
                placeholder.font = t.fontBody;
                placeholder.fontSharedMaterial = t.fontBody.material;
            }

            placeholder.fontSize = t.bodySize;
            placeholder.fontStyle = FontStyles.Italic;
            placeholder.color = t.textMuted;
            placeholder.alignment = InputTextAlignment;
            placeholder.horizontalAlignment = HorizontalAlignmentOptions.Left;
            placeholder.verticalAlignment = VerticalAlignmentOptions.Geometry;
            placeholder.textWrappingMode = TextWrappingModes.NoWrap;
            placeholder.extraPadding = false;
            placeholder.margin = Vector4.zero;
            StretchToParent(placeholder.rectTransform);
        }

        inputField.lineType = TMP_InputField.LineType.SingleLine;
        inputField.pointSize = t.bodySize;

        if (inputField.textViewport is RectTransform viewport)
        {
            float padX = Mathf.Max(t.spaceSm, 12f);
            viewport.anchorMin = Vector2.zero;
            viewport.anchorMax = Vector2.one;
            viewport.offsetMin = new Vector2(padX, 0f);
            viewport.offsetMax = new Vector2(-padX, 0f);
        }
    }

    private static void StretchToParent(RectTransform rt)
    {
        if (rt == null)
            return;

        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        rt.pivot = new Vector2(0.5f, 0.5f);
    }
}

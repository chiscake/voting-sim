using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Styles a TMP_InputField to kit InputField (surface, border, Nunito body).
/// </summary>
[DisallowMultipleComponent]
public class VsInputFieldStyle : MonoBehaviour
{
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
            if (t.fontBody != null)
            {
                inputField.textComponent.font = t.fontBody;
                inputField.textComponent.fontSharedMaterial = t.fontBody.material;
            }

            inputField.textComponent.fontSize = t.bodySize;
            inputField.textComponent.color = t.textPrimary;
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
        }
    }
}

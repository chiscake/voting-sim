using TMPro;
using UnityEngine;

/// <summary>
/// Applies Nunito typography roles from <see cref="VsUiTheme"/> to a TMP label.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(TextMeshProUGUI))]
public class VsUiTextStyle : MonoBehaviour
{
    [SerializeField] private VsUiTheme theme;
    [SerializeField] private VsTextRole role = VsTextRole.Body;
    [SerializeField] private bool useOnDarkColor;
    [SerializeField] private bool useSecondaryColor;
    [SerializeField, Min(0.1f), Tooltip("Extra multiplier on top of the role size / phoneFontScale (e.g. larger copy in the phone feed).")]
    private float extraFontScale = 1f;

    private TextMeshProUGUI _tmp;

    private void Awake()
    {
        Apply();
    }

    private void OnValidate()
    {
        Apply();
    }

    public void Configure(VsUiTheme uiTheme, VsTextRole textRole, bool onDark = false, bool secondary = false)
    {
        theme = uiTheme;
        role = textRole;
        useOnDarkColor = onDark;
        useSecondaryColor = secondary;
        Apply();
    }

    public void Apply()
    {
        if (_tmp == null)
            _tmp = GetComponent<TextMeshProUGUI>();
        if (_tmp == null)
            return;

        var t = theme != null ? theme : VsUiTheme.Active;
        if (t == null)
            return;

        TMP_FontAsset font = null;
        float size = t.bodySize;
        float line = t.bodyLine;
        float tracking = 0f;

        switch (role)
        {
            case VsTextRole.Display:
                font = t.fontDisplay;
                size = t.displaySize;
                line = t.displayLine;
                tracking = t.displayTracking;
                break;
            case VsTextRole.H1:
                font = t.fontH1;
                size = t.h1Size;
                line = t.h1Line;
                tracking = t.h1Tracking;
                break;
            case VsTextRole.H2:
                font = t.fontH2;
                size = t.h2Size;
                line = t.h2Line;
                break;
            case VsTextRole.Body:
                font = t.fontBody;
                size = t.bodySize;
                line = t.bodyLine;
                break;
            case VsTextRole.Button:
                font = t.fontButton;
                size = t.buttonSize;
                line = t.buttonLine;
                tracking = t.buttonTracking;
                break;
            case VsTextRole.Caption:
                font = t.fontCaption;
                size = t.captionSize;
                line = t.captionLine;
                tracking = t.captionTracking;
                break;
        }

        if (font != null)
        {
            _tmp.font = font;
            _tmp.fontSharedMaterial = font.material;
        }

        float phoneScale = ResolvePhoneFontScale(t);
        size *= phoneScale;
        if (extraFontScale > 0.01f)
            size *= extraFontScale;
        if (phoneScale > 1.01f)
            line = size * 1.12f;
        else
            line *= phoneScale;

        _tmp.fontSize = size;
        _tmp.lineSpacing = Mathf.Max(0f, (line - size) / size * 100f);
        _tmp.characterSpacing = tracking;
        _tmp.fontStyle = FontStyles.Normal;
        if (useOnDarkColor)
            _tmp.color = t.textOnDark;
        else if (useSecondaryColor || role == VsTextRole.Caption)
            _tmp.color = t.textSecondary;
        else
            _tmp.color = t.textPrimary;
    }

    private float ResolvePhoneFontScale(VsUiTheme t)
    {
        if (t == null || GetComponentInParent<PhoneUiRoot>() == null)
            return 1f;
        return t.phoneFontScale > 0.01f ? t.phoneFontScale : 1f;
    }
}

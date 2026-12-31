using UnityEngine;

/// <summary>
/// Voting Sim UI Kit tokens (Light theme). Source: approved Figma UI kit migration spec.
/// </summary>
[CreateAssetMenu(fileName = "VsUiThemeLight", menuName = "Voting Sim/UI Theme", order = 10)]
public class VsUiTheme : ScriptableObject
{
    public static VsUiTheme Active { get; private set; }

    [Header("Backgrounds")]
    public Color bgPaper = Hex("FFFDF7");
    public Color bgCanvas = Hex("F1F5F9");
    public Color bgSurface = Hex("FFFFFF");
    public Color bgMuted = Hex("E2E8F0");
    public Color bgHud = Hex("1E293B");
    public Color bgPrimary = Hex("2563EB");
    public Color bgPrimaryHover = Hex("3B82F6");
    public Color bgPrimaryPressed = Hex("1D4ED8");
    public Color bgSecondary = Hex("FFFDF7");
    public Color bgSecondaryHover = Hex("FEF3C7");
    public Color bgSecondaryPressed = Hex("FDE68A");
    public Color bgAccent = Hex("F59E0B");
    public Color bgSuccess = Hex("10B981");
    public Color bgSuccessHover = Hex("34D399");
    public Color bgSuccessPressed = Hex("059669");
    public Color bgDanger = Hex("EF4444");
    public Color bgDangerHover = Hex("F87171");
    public Color bgDangerPressed = Hex("DC2626");
    public Color bgBadgeBlue = Hex("DBEAFE");
    public Color bgBadgeAmber = Hex("FEF3C7");
    public Color bgBadgeGreen = Hex("D1FAE5");

    [Header("Text")]
    public Color textPrimary = Hex("1E293B");
    public Color textSecondary = Hex("475569");
    public Color textMuted = Hex("94A3B8");
    public Color textOnDark = Hex("FFFFFF");
    public Color textBrand = Hex("2563EB");
    public Color textSuccess = Hex("047857");
    public Color textAccent = Hex("B45309");

    [Header("Borders / lips")]
    public Color borderDefault = Hex("CBD5E1");
    public Color borderStrong = Hex("94A3B8");
    public Color borderPrimaryLip = Hex("1E40AF");
    public Color borderSecondaryLip = Hex("CBD5E1");
    public Color borderSuccessLip = Hex("047857");
    public Color borderDangerLip = Hex("B91C1C");
    public Color borderAccent = Hex("F59E0B");
    public Color lipPressed = new Color(30f / 255f, 41f / 255f, 59f / 255f, 0.28f);

    [Header("Spacing")]
    public float spaceXs = 6f;
    public float spaceSm = 10f;
    public float spaceMd = 16f;
    public float spaceLg = 24f;
    public float spaceXl = 32f;

    [Header("Radius")]
    public float radiusSm = 8f;
    public float radiusMd = 14f;
    public float radiusLg = 20f;
    public float radiusXl = 28f;
    public float radiusPill = 999f;

    [Header("Effects")]
    [Tooltip("Light halo behind icons in idle (dark) hotbar slots. 0 = off, 1 = default.")]
    [Range(0f, 4f)] public float hotbarGlowIntensity = 1f;
    [Tooltip("Dark halo behind the icon in the selected (light) hotbar slot. 0 = off, 1 = default.")]
    [Range(0f, 4f)] public float hotbarGlowIntensitySelected = 1f;
    public float lipOffsetNormal = 4f;
    public float lipOffsetPressed = 1f;
    public float buttonPressSink = 3f;
    public Vector2 cardShadowDistance = new Vector2(0f, -6f);
    public float cardShadowBlur = 16f;
    public Color cardShadowColor = new Color(30f / 255f, 41f / 255f, 59f / 255f, 0.09f);
    public Vector2 windowShadowDistance = new Vector2(0f, -16f);
    public float windowShadowBlur = 36f;
    public Color windowShadowColor = new Color(30f / 255f, 41f / 255f, 59f / 255f, 0.18f);

    [Header("Typography (Nunito TMP assets)")]
    public TMPro.TMP_FontAsset fontDisplay;
    public TMPro.TMP_FontAsset fontH1;
    public TMPro.TMP_FontAsset fontH2;
    public TMPro.TMP_FontAsset fontBody;
    public TMPro.TMP_FontAsset fontButton;
    public TMPro.TMP_FontAsset fontCaption;

    public float displaySize = 44f;
    public float displayLine = 52f;
    public float displayTracking = -0.5f;
    public float h1Size = 32f;
    public float h1Line = 40f;
    public float h1Tracking = -0.3f;
    public float h2Size = 22f;
    public float h2Line = 28f;
    public float bodySize = 16f;
    public float bodyLine = 24f;
    public float buttonSize = 18f;
    public float buttonLine = 22f;
    public float buttonTracking = 0.2f;
    public float captionSize = 13f;
    public float captionLine = 18f;
    public float captionTracking = 0.2f;

    [Header("Phone in-world RT")]
    [Tooltip("Deprecated no-op for apparent size (was cancelled by orthoSize). Kept at 1 for 1:1 RT mapping.")]
    public float phoneFeedCanvasScale = 1f;
    [Tooltip("Multiplies kit font sizes under PhoneUiRoot. Tuned for a 1080-wide RT seen through phone FOV zoom (~1.5 → H1 48 / H2 33).")]
    public float phoneFontScale = 1.5f;
    [Tooltip("Separate multiplier for VsButton labels on phone (pause etc.). Feed copy uses phoneFontScale; buttons need a larger face.")]
    public float phoneButtonFontScale = 2.25f;

    [Header("Shared sprites")]
    public Sprite roundedSprite;
    public Sprite keySquareSprite;
    [Tooltip("Full-circle 9-slice for radius/pill (999) HUD capsules like KeyHint.")]
    public Sprite pillSprite;

    [Header("Mouse button icons")]
    public Sprite mouseLeftIcon;
    public Sprite mouseRightIcon;
    public Sprite mouseWheelIcon;

    /// <summary>
    /// Theme for runtime-created HUD elements. <see cref="Active"/> is only assigned by the editor bootstrap,
    /// so at runtime fall back to the theme asset already loaded through serialized references (slots, panels).
    /// </summary>
    public static VsUiTheme Resolve(VsUiTheme preferred = null)
    {
        if (preferred != null)
            return preferred;
        if (Active != null)
            return Active;
        var loaded = Resources.FindObjectsOfTypeAll<VsUiTheme>();
        VsUiTheme fallback = null;
        for (int i = 0; i < loaded.Length; i++)
        {
            if (loaded[i] == null)
                continue;
            if (loaded[i].roundedSprite != null || loaded[i].pillSprite != null)
                return loaded[i];
            if (fallback == null)
                fallback = loaded[i];
        }
        return fallback;
    }

    /// <summary>
    /// Assigns a sliced 9-slice sprite and scales its borders so the drawn corner radius equals <paramref name="radius"/>.
    /// Rendered border = spriteBorder * referencePixelsPerUnit / (spritePixelsPerUnit * multiplier),
    /// which reduces to spriteBorder / multiplier when both PPU values are 100.
    /// </summary>
    public static void ApplyRoundedSprite(UnityEngine.UI.Image image, Sprite sprite, float radius)
    {
        if (image == null || sprite == null)
            return;
        image.sprite = sprite;
        image.type = UnityEngine.UI.Image.Type.Sliced;
        float borderPx = Mathf.Max(1f, sprite.border.x);
        float spritePpu = sprite.pixelsPerUnit > 0f ? sprite.pixelsPerUnit : 100f;
        float referencePpu = 100f;
        var canvas = image.canvas;
        if (canvas != null && canvas.rootCanvas != null && canvas.rootCanvas.referencePixelsPerUnit > 0f)
            referencePpu = canvas.rootCanvas.referencePixelsPerUnit;
        image.pixelsPerUnitMultiplier = borderPx * referencePpu / (spritePpu * Mathf.Max(1f, radius));
    }

    public void MakeActive()
    {
        Active = this;
    }

    public Color FaceColor(VsButtonVariant variant, VsButtonVisualState state)
    {
        switch (variant)
        {
            case VsButtonVariant.Primary:
                return state switch
                {
                    VsButtonVisualState.Hover => bgPrimaryHover,
                    VsButtonVisualState.Pressed => bgPrimaryPressed,
                    _ => bgPrimary
                };
            case VsButtonVariant.Secondary:
                return state switch
                {
                    VsButtonVisualState.Hover => bgSecondaryHover,
                    VsButtonVisualState.Pressed => bgSecondaryPressed,
                    _ => bgSecondary
                };
            case VsButtonVariant.Success:
                return state switch
                {
                    VsButtonVisualState.Hover => bgSuccessHover,
                    VsButtonVisualState.Pressed => bgSuccessPressed,
                    _ => bgSuccess
                };
            case VsButtonVariant.Danger:
                return state switch
                {
                    VsButtonVisualState.Hover => bgDangerHover,
                    VsButtonVisualState.Pressed => bgDangerPressed,
                    _ => bgDanger
                };
            default:
                return bgPrimary;
        }
    }

    public Color LipColor(VsButtonVariant variant, bool pressed)
    {
        if (pressed)
            return lipPressed;
        return variant switch
        {
            VsButtonVariant.Primary => borderPrimaryLip,
            VsButtonVariant.Secondary => borderSecondaryLip,
            VsButtonVariant.Success => borderSuccessLip,
            VsButtonVariant.Danger => borderDangerLip,
            _ => borderPrimaryLip
        };
    }

    public Color LabelColor(VsButtonVariant variant)
    {
        return variant == VsButtonVariant.Secondary ? textPrimary : textOnDark;
    }

    public static Color Hex(string hex)
    {
        if (!ColorUtility.TryParseHtmlString("#" + hex.TrimStart('#'), out var c))
            return Color.magenta;
        return c;
    }
}

public enum VsButtonVariant
{
    Primary,
    Secondary,
    Success,
    Danger
}

public enum VsButtonVisualState
{
    Normal,
    Hover,
    Pressed
}

public enum VsBadgeTone
{
    Blue,
    Amber,
    Green
}

public enum VsTextRole
{
    Display,
    H1,
    H2,
    Body,
    Button,
    Caption
}

using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Marks the current-task text field placed on the player's HUD canvas.
/// QuestGuideManager binds to it in every gameplay scene and hides it when there is no task text.
/// Also styles the panel as the Figma HUD hint: dark pill with an amber border, an amber dot
/// on the left and white text, top-right corner, width hugging the text.
/// </summary>
[DisallowMultipleComponent]
public sealed class QuestGuideTaskTextView : MonoBehaviour
{
    private const string Prefix = "Цель: ";
    private const string FillName = "HintFill";
    private const string DotName = "HintDot";

    private const float Height = 60f;
    private const float Border = 3f;
    private const float PadLeft = 22f;
    private const float PadRight = 26f;
    private const float DotSize = 12f;
    private const float DotGap = 14f;
    private const float FontSize = 22f;
    private const float MaxWidth = 760f;
    private const float Margin = 32f;

    [SerializeField] private TMP_Text taskText;
    [SerializeField] private VsUiTheme theme;

    private Image fill;
    private Image dot;
    private string lastText;
    private bool styled;

    public TMP_Text TaskText => taskText;
    public GameObject TaskPanel => gameObject;

    private void OnEnable()
    {
        // Runtime only: styling creates child objects, which must never be saved into prefabs or scenes.
        if (!Application.isPlaying)
            return;
        ApplyChrome();
        RefreshText(true);
    }

    private void LateUpdate()
    {
        if (!Application.isPlaying)
            return;
        RefreshText(false);
    }

    private void OnRectTransformDimensionsChange()
    {
        if (styled && fill != null)
            ApplyPill(fill, fill.rectTransform.rect.height);
    }

    /// <summary>Adds the "Цель: " prefix unless the text already starts with it.</summary>
    public static string FormatTaskText(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;
        string trimmed = text.Trim();
        if (trimmed.StartsWith("Цель", System.StringComparison.OrdinalIgnoreCase))
            return trimmed;
        return Prefix + trimmed;
    }

    private void RefreshText(bool force)
    {
        if (taskText == null)
            return;
        string current = taskText.text ?? string.Empty;
        if (!force && current == lastText)
            return;

        string formatted = FormatTaskText(current);
        if (formatted != current)
            taskText.text = formatted;
        lastText = formatted;
        ResizeToText();
    }

    public void ApplyChrome()
    {
        var rt = transform as RectTransform;
        if (rt == null)
            return;
        var t = VsUiTheme.Resolve(theme);

        rt.anchorMin = new Vector2(1f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(1f, 1f);
        rt.anchoredPosition = new Vector2(-Margin, -Margin);

        Color accent = t != null ? t.borderAccent : VsUiTheme.Hex("F59E0B");
        Color hud = t != null ? t.bgHud : VsUiTheme.Hex("1E293B");
        Sprite pill = t != null ? (t.pillSprite != null ? t.pillSprite : t.roundedSprite) : null;
        var borderImage = GetComponent<Image>();
        // The panel image keeps the pill sprite authored in the prefab; reuse it when the theme is unavailable.
        if (pill == null && borderImage != null)
            pill = borderImage.sprite;

        if (borderImage != null)
        {
            borderImage.color = accent;
            borderImage.raycastTarget = false;
            if (pill != null)
                borderImage.sprite = pill;
            ApplyPill(borderImage, Height);
        }

        if (fill == null)
        {
            Transform existing = transform.Find(FillName);
            if (existing != null)
                fill = existing.GetComponent<Image>();
        }
        if (fill == null)
        {
            var go = new GameObject(FillName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(transform, false);
            fill = go.GetComponent<Image>();
        }
        fill.transform.SetAsFirstSibling();
        fill.raycastTarget = false;
        fill.color = hud;
        if (pill != null)
            fill.sprite = pill;
        var frt = fill.rectTransform;
        frt.anchorMin = Vector2.zero;
        frt.anchorMax = Vector2.one;
        frt.pivot = new Vector2(0.5f, 0.5f);
        frt.offsetMin = new Vector2(Border, Border);
        frt.offsetMax = new Vector2(-Border, -Border);
        ApplyPill(fill, Height - Border * 2f);

        if (dot == null)
        {
            Transform existing = transform.Find(DotName);
            if (existing != null)
                dot = existing.GetComponent<Image>();
        }
        if (dot == null)
        {
            var go = new GameObject(DotName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(transform, false);
            dot = go.GetComponent<Image>();
        }
        dot.transform.SetSiblingIndex(1);
        dot.raycastTarget = false;
        dot.color = accent;
        Sprite circle = CircleSprite();
        dot.sprite = circle;
        dot.type = Image.Type.Simple;
        dot.preserveAspect = true;
        var drt = dot.rectTransform;
        drt.anchorMin = new Vector2(0f, 0.5f);
        drt.anchorMax = new Vector2(0f, 0.5f);
        drt.pivot = new Vector2(0f, 0.5f);
        drt.anchoredPosition = new Vector2(PadLeft, 0f);
        drt.sizeDelta = new Vector2(DotSize, DotSize);

        if (taskText != null)
        {
            TMP_FontAsset font = t != null ? t.fontBody : null;
            if (font != null)
                taskText.font = font;
            taskText.fontSize = FontSize;
            taskText.enableAutoSizing = false;
            taskText.color = t != null ? t.textOnDark : Color.white;
            taskText.alignment = TextAlignmentOptions.MidlineLeft;
            taskText.textWrappingMode = TextWrappingModes.NoWrap;
            taskText.overflowMode = TextOverflowModes.Ellipsis;
            taskText.raycastTarget = false;
            taskText.margin = Vector4.zero;

            var trt = taskText.rectTransform;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.pivot = new Vector2(0.5f, 0.5f);
            trt.offsetMin = new Vector2(PadLeft + DotSize + DotGap, 0f);
            trt.offsetMax = new Vector2(-PadRight, 0f);
        }

        styled = true;
        ResizeToText();
    }

    private void ResizeToText()
    {
        var rt = transform as RectTransform;
        if (rt == null || taskText == null)
            return;

        float textWidth = taskText.GetPreferredValues(taskText.text ?? string.Empty).x;
        float left = PadLeft + DotSize + DotGap;
        float width = Mathf.Min(MaxWidth, Mathf.Ceil(left + textWidth + PadRight));
        rt.sizeDelta = new Vector2(width, Height);

        var borderImage = GetComponent<Image>();
        if (borderImage != null)
            ApplyPill(borderImage, Height);
        if (fill != null)
            ApplyPill(fill, Height - Border * 2f);
    }

    private static Sprite circleSprite;

    /// <summary>Runtime-generated white circle (alpha edge antialiased) for the hint dot.</summary>
    private static Sprite CircleSprite()
    {
        if (circleSprite != null)
            return circleSprite;
        const int size = 64;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "HudHintDot",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.HideAndDontSave
        };
        var pixels = new Color32[size * size];
        float r = size * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x + 0.5f - r;
                float dy = y + 0.5f - r;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(r - 1f - d + 0.5f);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply(false, false);
        circleSprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        circleSprite.name = "HudHintDot";
        circleSprite.hideFlags = HideFlags.HideAndDontSave;
        return circleSprite;
    }

    private static void ApplyPill(Image image, float height)
    {
        if (image == null || image.sprite == null)
            return;
        image.type = Image.Type.Sliced;
        float borderPx = Mathf.Max(1f, image.sprite.border.x);
        image.pixelsPerUnitMultiplier = borderPx / Mathf.Max(1f, height * 0.5f);
    }
}

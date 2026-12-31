using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Runtime-built dialogue overlay (arc dim, speaker, body, "Далее" hint) on its own
/// canvas, scaled like <c>PlayerHUD</c> (1920×1080, match width). Display only;
/// logic lives in <see cref="DialoguePresenter"/>.
/// </summary>
public class DialogueOverlayView
{
    // Spec sizes were for a 1280×720 canvas; HUD uses 1920×1080, so these stay in HUD pixels.
    private const float SidePadding = 90f;
    private const float BottomPadding = 118f;
    private const float KeyFaceSize = 36f;
    private const float KeyLipPx = 4f;
    private const float KeyPadding = 10f;
    private const float HintFontSize = 24f;
    private const float MouseIconHeight = KeyFaceSize + KeyLipPx;
    // Sprite border 8px — same multiplier as VsHudHotkeys / VsKeyHint.
    private const float KeySlicePpuMultiplier = 1f;

    private static readonly Color SpeakerColor = new Color32(0xFC, 0xD3, 0x4D, 0xFF);

    public readonly CanvasGroup Group;
    public readonly TextMeshProUGUI Speaker;
    public readonly TextMeshProUGUI Body;
    private readonly GameObject _hint;
    private readonly Material _arcMaterial;

    public DialogueOverlayView(Transform parent, DialogueSettings settings)
    {
        var root = new GameObject("DialogueCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
        root.transform.SetParent(parent, false);

        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 50;

        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0f;

        Group = root.GetComponent<CanvasGroup>();
        Group.interactable = false;
        Group.blocksRaycasts = false;

        Shader arcShader = settings.arcShader != null ? settings.arcShader : Shader.Find("VotingSim/DialogueArcDim");
        if (arcShader != null)
        {
            _arcMaterial = new Material(arcShader);
            var arc = CreateImage(root.transform, "ArcDim", null, Color.white);
            arc.material = _arcMaterial;
            Stretch(arc.rectTransform);
        }

        var block = new GameObject("TextBlock", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        block.transform.SetParent(root.transform, false);
        var blockRect = (RectTransform)block.transform;
        blockRect.anchorMin = new Vector2(0f, 0f);
        blockRect.anchorMax = new Vector2(1f, 0f);
        blockRect.pivot = new Vector2(0.5f, 0f);
        blockRect.anchoredPosition = new Vector2(0f, BottomPadding);
        blockRect.sizeDelta = new Vector2(-SidePadding * 2f, 0f);

        var layout = block.GetComponent<VerticalLayoutGroup>();
        layout.spacing = 6f;
        layout.childAlignment = TextAnchor.LowerCenter;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        block.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        const float speakerSize = 28f;
        Speaker = CreateText(block.transform, "Speaker", settings.speakerFont, settings.speakerMaterial, speakerSize, SpeakerColor);
        // TMP character spacing is in 1/100 em: 0.3 px at 28 px.
        Speaker.characterSpacing = 0.3f / (speakerSize * 0.01f);

        Body = CreateText(block.transform, "Body", settings.bodyFont, settings.bodyMaterial, 42f, Color.white);
        Body.lineSpacing = 30f;

        _hint = BuildHint(root.transform, settings);
        _hint.SetActive(false);
        root.SetActive(false);
    }

    public bool Visible
    {
        get => Group.gameObject.activeSelf;
        set => Group.gameObject.SetActive(value);
    }

    public void SetHintVisible(bool visible)
    {
        if (_hint.activeSelf != visible)
            _hint.SetActive(visible);
    }

    public void Dispose()
    {
        if (_arcMaterial != null)
            Object.Destroy(_arcMaterial);
    }

    private static GameObject BuildHint(Transform parent, DialogueSettings settings)
    {
        var hint = new GameObject("AdvanceHint", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter));
        hint.transform.SetParent(parent, false);
        var rect = (RectTransform)hint.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, 0f);
        rect.anchoredPosition = new Vector2(-48f, 34f);

        var layout = hint.GetComponent<HorizontalLayoutGroup>();
        layout.spacing = 10f;
        layout.childAlignment = TextAnchor.MiddleRight;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;

        var fitter = hint.GetComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        CreateText(hint.transform, "Label", settings.bodyFont, settings.bodyMaterial, HintFontSize, Color.white).text = "Далее";
        BuildMouseIcon(hint.transform, settings);
        var slash = CreateText(hint.transform, "Slash", settings.bodyFont, settings.bodyMaterial, HintFontSize,
            new Color(1f, 1f, 1f, 0.85f));
        slash.text = "/";
        BuildKey(hint.transform, "Space", settings);
        return hint;
    }

    /// <summary>LMB uses the same mouse sprite as <see cref="VsHudHotkeys"/>; falls back to a key cap.</summary>
    private static void BuildMouseIcon(Transform parent, DialogueSettings settings)
    {
        VsUiTheme theme = VsUiTheme.Resolve(settings.uiTheme);
        Sprite icon = theme != null ? theme.mouseLeftIcon : null;
        if (icon == null)
        {
            BuildKey(parent, "ЛКМ", settings);
            return;
        }

        var container = new GameObject("MouseLeft", typeof(RectTransform), typeof(LayoutElement));
        container.transform.SetParent(parent, false);

        var image = CreateImage(container.transform, "MouseIcon", icon, Color.white);
        image.type = Image.Type.Simple;
        image.preserveAspect = true;

        float width = MouseIconHeight;
        if (icon.rect.height > 0f)
            width = MouseIconHeight * (icon.rect.width / icon.rect.height);

        var element = container.GetComponent<LayoutElement>();
        element.minWidth = element.preferredWidth = Mathf.Ceil(width);
        element.minHeight = element.preferredHeight = MouseIconHeight;

        var rect = image.rectTransform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(Mathf.Ceil(width), MouseIconHeight);
        rect.anchoredPosition = Vector2.zero;
    }

    private static void BuildKey(Transform parent, string caption, DialogueSettings settings)
    {
        VsUiTheme theme = VsUiTheme.Resolve(settings.uiTheme);
        Sprite sprite = null;
        if (theme != null)
            sprite = theme.keySquareSprite != null ? theme.keySquareSprite : theme.roundedSprite;

        var container = new GameObject("Key_" + caption, typeof(RectTransform), typeof(LayoutElement));
        container.transform.SetParent(parent, false);

        var lip = CreateImage(container.transform, "KeyLip", sprite, new Color32(0xB8, 0xC4, 0xD3, 0xFF));
        var face = CreateImage(container.transform, "KeyFace", sprite, Color.white);

        var label = CreateText(face.transform, "KeyLabel", settings.speakerFont, null, 20f, new Color32(0x1E, 0x29, 0x3B, 0xFF));
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.text = caption;
        Stretch(label.rectTransform);

        float width = Mathf.Max(KeyFaceSize, Mathf.Ceil(label.GetPreferredValues(caption).x + KeyPadding * 2f));
        var element = container.GetComponent<LayoutElement>();
        element.minWidth = element.preferredWidth = width;
        element.minHeight = element.preferredHeight = KeyFaceSize + KeyLipPx;

        PlaceKeyPart(lip.rectTransform, width, -KeyLipPx * 0.5f);
        PlaceKeyPart(face.rectTransform, width, KeyLipPx * 0.5f);
    }

    private static void PlaceKeyPart(RectTransform rect, float width, float y)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(width, KeyFaceSize);
        rect.anchoredPosition = new Vector2(0f, y);
    }

    private static TextMeshProUGUI CreateText(Transform parent, string name, TMP_FontAsset font, Material material,
        float size, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        var text = go.GetComponent<TextMeshProUGUI>();
        if (font != null)
            text.font = font;
        if (material != null)
            text.fontSharedMaterial = material;
        text.fontSize = size;
        text.color = color;
        text.alignment = TextAlignmentOptions.Center;
        text.textWrappingMode = TextWrappingModes.Normal;
        text.overflowMode = TextOverflowModes.Overflow;
        text.raycastTarget = false;
        return text;
    }

    private static Image CreateImage(Transform parent, string name, Sprite sprite, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var image = go.GetComponent<Image>();
        image.sprite = sprite;
        if (sprite != null && sprite.border.sqrMagnitude > 0f)
        {
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = KeySlicePpuMultiplier;
        }
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }
}

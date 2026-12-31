using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Runtime-built dialogue overlay (arc dim, speaker, body, skip / "Далее" hint) on its own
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
    private const float TimerRowHeight = 16f;
    private const float TimerLineHeight = 3f;
    private const float TimerMinFullWidth = 96f;
    private const float TimerFadeSeconds = 0.12f;

    private static readonly Color SpeakerColor = new Color32(0xFC, 0xD3, 0x4D, 0xFF);
    private static readonly Color TimerLineColor = new Color(1f, 1f, 1f, 0.88f);

    public readonly CanvasGroup Group;
    public readonly TextMeshProUGUI Speaker;
    public readonly TextMeshProUGUI Body;
    private readonly GameObject _hint;
    private readonly TextMeshProUGUI _hintLabel;
    private readonly Material _arcMaterial;
    private readonly GameObject _timerRow;
    private readonly CanvasGroup _timerGroup;
    private readonly RectTransform _timerLine;
    private bool _timerWanted;
    private bool _timerWidthLocked;
    private float _timerRemaining = 1f;
    private float _timerFullWidth = TimerMinFullWidth;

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

        BuildAdvanceTimer(block.transform, out _timerRow, out _timerGroup, out _timerLine);

        _hint = BuildHint(root.transform, settings, out _hintLabel);
        _hint.SetActive(false);
        root.SetActive(false);
    }

    public bool Visible
    {
        get => Group.gameObject.activeSelf;
        set => Group.gameObject.SetActive(value);
    }

    /// <summary>Shows the corner hint. While the typewriter runs the label is "Пропуск"; afterwards "Далее".</summary>
    public void SetHint(bool visible, bool skipReveal)
    {
        if (visible)
        {
            string label = skipReveal ? "Пропуск" : "Далее";
            if (_hintLabel.text != label)
                _hintLabel.text = label;
        }

        if (_hint.activeSelf != visible)
            _hint.SetActive(visible);
    }

    /// <summary>
    /// Timed auto-advance bar under the body. <paramref name="remaining01"/> is 1 at the start
    /// and 0 when the line would advance on its own. The bar shrinks toward the center.
    /// </summary>
    public void SetAdvanceTimer(bool active, float remaining01)
    {
        _timerWanted = active;
        if (active)
        {
            _timerRemaining = Mathf.Clamp01(remaining01);
            if (!_timerRow.activeSelf)
            {
                _timerWidthLocked = false;
                RefreshTimerFullWidth();
                _timerGroup.alpha = 0f;
                _timerRow.SetActive(true);
            }

            ApplyTimerWidth();
        }
    }

    public void HideAdvanceTimerImmediate()
    {
        _timerWanted = false;
        _timerRemaining = 1f;
        _timerGroup.alpha = 0f;
        if (_timerRow.activeSelf)
            _timerRow.SetActive(false);
    }

    public void TickAdvanceTimer(float deltaTime)
    {
        if (!_timerRow.activeSelf && !_timerWanted)
            return;

        float targetAlpha = _timerWanted ? 1f : 0f;
        float step = TimerFadeSeconds > 0f ? deltaTime / TimerFadeSeconds : 1f;
        _timerGroup.alpha = Mathf.MoveTowards(_timerGroup.alpha, targetAlpha, step);

        if (_timerWanted)
        {
            // Lock the full width after layout so the bar only shrinks with the countdown.
            if (!_timerWidthLocked)
            {
                RefreshTimerFullWidth();
                if (Body.rectTransform.rect.width > 1f)
                    _timerWidthLocked = true;
            }

            ApplyTimerWidth();
        }

        if (!_timerWanted && _timerGroup.alpha <= 0f && _timerRow.activeSelf)
            _timerRow.SetActive(false);
    }

    public void Dispose()
    {
        if (_arcMaterial != null)
            Object.Destroy(_arcMaterial);
    }

    private static void BuildAdvanceTimer(Transform parent, out GameObject row, out CanvasGroup group,
        out RectTransform line)
    {
        row = new GameObject("AdvanceTimer", typeof(RectTransform), typeof(CanvasGroup), typeof(LayoutElement));
        row.transform.SetParent(parent, false);

        group = row.GetComponent<CanvasGroup>();
        group.alpha = 0f;
        group.interactable = false;
        group.blocksRaycasts = false;

        var element = row.GetComponent<LayoutElement>();
        element.minHeight = element.preferredHeight = TimerRowHeight;
        element.flexibleWidth = 1f;

        var image = CreateImage(row.transform, "Line", null, TimerLineColor);
        line = image.rectTransform;
        line.anchorMin = line.anchorMax = line.pivot = new Vector2(0.5f, 0.5f);
        line.sizeDelta = new Vector2(TimerMinFullWidth, TimerLineHeight);
        line.anchoredPosition = Vector2.zero;
        row.SetActive(false);
    }

    private void RefreshTimerFullWidth()
    {
        Body.ForceMeshUpdate();
        float wrapWidth = Body.rectTransform.rect.width;
        float rendered = Body.textBounds.size.x;
        if (rendered < 1f)
        {
            rendered = wrapWidth > 1f
                ? Body.GetPreferredValues(Body.text, wrapWidth, 0f).x
                : Body.GetPreferredValues(Body.text).x;
        }

        float cap = wrapWidth > 1f ? wrapWidth : rendered;
        _timerFullWidth = Mathf.Clamp(rendered, TimerMinFullWidth, Mathf.Max(TimerMinFullWidth, cap));
    }

    private void ApplyTimerWidth()
    {
        _timerLine.sizeDelta = new Vector2(_timerFullWidth * _timerRemaining, TimerLineHeight);
    }

    private static GameObject BuildHint(Transform parent, DialogueSettings settings, out TextMeshProUGUI label)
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

        label = CreateText(hint.transform, "Label", settings.bodyFont, settings.bodyMaterial, HintFontSize, Color.white);
        label.text = "Далее";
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

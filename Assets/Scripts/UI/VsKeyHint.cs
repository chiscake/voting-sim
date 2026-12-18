using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// KeyHint Variant 1 (Figma): hud pill radius 999, height 53 Hug,
/// padding 18/18/6/6, gap 12, tactile square key with 4px lip.
/// </summary>
[DisallowMultipleComponent]
public class VsKeyHint : MonoBehaviour
{
    static readonly Regex KeyPrefix = new Regex(@"^\s*\[(?<key>[^\]]+)\]\s*(?<label>.*)$", RegexOptions.Compiled);

    private const float PillHeight = 53f;
    private const float KeyFaceSize = 36f;
    private const float KeyLipPx = 4f;
    private const float KeyRaiseY = 2f;
    // Sprite border 8px — keep multiplier ~1 so Figma-like soft square corners stay visible.
    private const float KeySlicePpuMultiplier = 1f;

    [SerializeField] private VsUiTheme theme;
    [SerializeField] private Image pillBackground;
    [SerializeField] private RectTransform keyContainer;
    [SerializeField] private Image keyFace;
    [SerializeField] private Image keyLip;
    [SerializeField] private TextMeshProUGUI keyLabel;
    [SerializeField] private TextMeshProUGUI actionLabel;
    [SerializeField] private string defaultKey = "E";

    private void Awake() => ApplyChrome();
    private void OnValidate() => ApplyChrome();

    public void Configure(VsUiTheme uiTheme)
    {
        theme = uiTheme;
        ApplyChrome();
    }

    /// <summary>
    /// Accepts either plain action text or "[E] Action" style prompts.
    /// </summary>
    public void SetPrompt(string prompt, string fallbackKey = null)
    {
        if (string.IsNullOrWhiteSpace(prompt))
        {
            gameObject.SetActive(false);
            return;
        }

        gameObject.SetActive(true);
        string key = string.IsNullOrEmpty(fallbackKey) ? defaultKey : fallbackKey;
        string label = prompt.Trim();
        var match = KeyPrefix.Match(prompt);
        if (match.Success)
        {
            key = match.Groups["key"].Value.Trim();
            label = match.Groups["label"].Value.Trim();
            if (string.IsNullOrEmpty(label))
                label = prompt.Trim();
        }

        if (keyLabel != null)
            keyLabel.text = key;
        if (actionLabel != null)
            actionLabel.text = label;
        ApplyChrome();
    }

    public void Clear()
    {
        if (keyLabel != null)
            keyLabel.text = string.Empty;
        if (actionLabel != null)
            actionLabel.text = string.Empty;
        gameObject.SetActive(false);
    }

    public void ApplyChrome()
    {
        var t = theme != null ? theme : VsUiTheme.Active;
        if (t == null)
            return;

        if (pillBackground == null)
            pillBackground = GetComponent<Image>();

        ApplyPillBackground(t);

        var rt = transform as RectTransform;
        if (rt != null)
            rt.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, PillHeight);

        var layout = GetComponent<HorizontalLayoutGroup>();
        if (layout != null)
        {
            // Figma Auto Layout: padding 18 / 18 / 6 / 6, gap 12.
            layout.padding = new RectOffset(18, 18, 6, 6);
            layout.spacing = 12f;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childForceExpandHeight = false;
            layout.childForceExpandWidth = false;
            layout.childControlHeight = true;
            layout.childControlWidth = true;
            layout.childScaleWidth = false;
            layout.childScaleHeight = false;
        }

        var fitter = GetComponent<ContentSizeFitter>();
        if (fitter != null)
        {
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.Unconstrained;
        }

        RemoveKeyStackLayout();
        ApplyKeyChrome(t);
        ApplyLabels(t);
    }

    void ApplyPillBackground(VsUiTheme t)
    {
        if (pillBackground == null)
            return;

        pillBackground.color = t.bgHud;
        Sprite pillSprite = t.pillSprite != null ? t.pillSprite : t.roundedSprite;
        if (pillSprite == null)
            return;

        pillBackground.sprite = pillSprite;
        pillBackground.type = Image.Type.Sliced;
        // Stadium: visual corner radius = half height. multiplier = borderPx / targetRadius.
        float borderPx = Mathf.Max(1f, pillSprite.border.x);
        float targetRadius = PillHeight * 0.5f;
        pillBackground.pixelsPerUnitMultiplier = borderPx / targetRadius;
    }

    void ApplyKeyChrome(VsUiTheme t)
    {
        float slotW = KeyFaceSize;
        float slotH = KeyFaceSize + KeyLipPx;

        if (keyContainer != null)
        {
            // Let HorizontalLayoutGroup own anchors/position — do not center-anchor the slot.
            var le = keyContainer.GetComponent<LayoutElement>() ?? keyContainer.gameObject.AddComponent<LayoutElement>();
            le.ignoreLayout = false;
            le.preferredWidth = slotW;
            le.preferredHeight = slotH;
            le.minWidth = slotW;
            le.minHeight = slotH;
            le.flexibleWidth = 0f;
            le.flexibleHeight = 0f;
        }

        Sprite keySprite = t.keySquareSprite != null ? t.keySquareSprite : t.roundedSprite;
        float lipOffset = t.lipOffsetNormal > 0f ? t.lipOffsetNormal : KeyLipPx;
        var facePos = new Vector2(0f, KeyRaiseY);

        if (keyLip != null)
        {
            keyLip.transform.SetAsFirstSibling();
            keyLip.raycastTarget = false;
            // Slightly stronger than secondary lip so the 4px step reads like Figma's keycap.
            keyLip.color = Color.Lerp(t.borderSecondaryLip, t.borderStrong, 0.35f);
            if (keySprite != null)
                keyLip.sprite = keySprite;
            keyLip.type = Image.Type.Sliced;
            keyLip.pixelsPerUnitMultiplier = KeySlicePpuMultiplier;
            PlaceKeyGraphic(keyLip.rectTransform, KeyFaceSize, facePos.x, facePos.y - lipOffset);
            IgnoreLayout(keyLip.gameObject);
        }

        if (keyFace != null)
        {
            keyFace.transform.SetAsLastSibling();
            keyFace.color = t.bgSurface;
            if (keySprite != null)
                keyFace.sprite = keySprite;
            keyFace.type = Image.Type.Sliced;
            keyFace.pixelsPerUnitMultiplier = KeySlicePpuMultiplier;
            PlaceKeyGraphic(keyFace.rectTransform, KeyFaceSize, facePos.x, facePos.y);
            IgnoreLayout(keyFace.gameObject);
        }
    }

    void ApplyLabels(VsUiTheme t)
    {
        if (keyLabel != null)
        {
            TMP_FontAsset keyFont = t.fontButton != null ? t.fontButton : t.fontCaption;
            if (keyFont != null)
            {
                keyLabel.font = keyFont;
                keyLabel.fontSharedMaterial = keyFont.material;
            }

            keyLabel.fontSize = 18f;
            keyLabel.fontStyle = FontStyles.Bold;
            keyLabel.color = t.textPrimary;
            keyLabel.alignment = TextAlignmentOptions.Center;
            keyLabel.textWrappingMode = TextWrappingModes.NoWrap;
            keyLabel.overflowMode = TextOverflowModes.Overflow;
            keyLabel.margin = Vector4.zero;
            keyLabel.raycastTarget = false;
        }

        if (actionLabel != null)
        {
            if (t.fontBody != null)
            {
                actionLabel.font = t.fontBody;
                actionLabel.fontSharedMaterial = t.fontBody.material;
            }

            actionLabel.fontSize = t.bodySize;
            actionLabel.color = t.textOnDark;
            actionLabel.alignment = TextAlignmentOptions.MidlineLeft;
            actionLabel.textWrappingMode = TextWrappingModes.NoWrap;
            actionLabel.overflowMode = TextOverflowModes.Overflow;
            actionLabel.margin = Vector4.zero;
            actionLabel.raycastTarget = false;

            var actionLe = actionLabel.GetComponent<LayoutElement>() ?? actionLabel.gameObject.AddComponent<LayoutElement>();
            actionLe.ignoreLayout = false;
            actionLe.preferredHeight = KeyFaceSize;
            actionLe.flexibleWidth = 0f;
            actionLe.minWidth = 0f;
        }
    }

    void RemoveKeyStackLayout()
    {
        if (keyContainer == null)
            return;

        var vertical = keyContainer.GetComponent<VerticalLayoutGroup>();
        if (vertical == null)
            return;

#if UNITY_EDITOR
        if (!Application.isPlaying)
            DestroyImmediate(vertical);
        else
#endif
            Destroy(vertical);
    }

    static void IgnoreLayout(GameObject go)
    {
        var le = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
        le.ignoreLayout = true;
    }

    static void PlaceKeyGraphic(RectTransform rt, float size, float x, float y)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(size, size);
        rt.anchoredPosition = new Vector2(x, y);
        rt.localScale = Vector3.one;
    }

#if UNITY_EDITOR
    public void EditorWire(
        VsUiTheme uiTheme,
        Image pill,
        RectTransform keyRoot,
        Image face,
        Image lip,
        TextMeshProUGUI keyTmp,
        TextMeshProUGUI actionTmp)
    {
        theme = uiTheme;
        pillBackground = pill;
        keyContainer = keyRoot;
        keyFace = face;
        keyLip = lip;
        keyLabel = keyTmp;
        actionLabel = actionTmp;
        ApplyChrome();
    }
#endif
}

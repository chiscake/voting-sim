using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// KeyHint Variant 1: dark pill, padding-left 14px before square key,
/// optical vertical fix via key container padding-bottom 4px (for 4px lip).
/// </summary>
[DisallowMultipleComponent]
public class VsKeyHint : MonoBehaviour
{
    static readonly Regex KeyPrefix = new Regex(@"^\s*\[(?<key>[^\]]+)\]\s*(?<label>.*)$", RegexOptions.Compiled);

    [SerializeField] private VsUiTheme theme;
    [SerializeField] private Image pillBackground;
    [SerializeField] private RectTransform keyContainer;
    [SerializeField] private Image keyFace;
    [SerializeField] private Image keyLip;
    [SerializeField] private TextMeshProUGUI keyLabel;
    [SerializeField] private TextMeshProUGUI actionLabel;
    [SerializeField] private string defaultKey = "E";

    private HorizontalLayoutGroup _layout;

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
        if (pillBackground != null)
        {
            pillBackground.color = t.bgHud;
            if (t.roundedSprite != null)
            {
                pillBackground.sprite = t.roundedSprite;
                pillBackground.type = Image.Type.Sliced;
                pillBackground.pixelsPerUnitMultiplier = 100f / 28f;
            }
        }

        var rt = transform as RectTransform;
        if (rt != null)
            rt.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 53f);

        _layout = GetComponent<HorizontalLayoutGroup>();
        if (_layout != null)
        {
            // Variant 1: padding-left 14px before square key.
            _layout.padding = new RectOffset(14, 16, 0, 0);
            _layout.spacing = 10f;
            _layout.childAlignment = TextAnchor.MiddleLeft;
            _layout.childForceExpandHeight = false;
            _layout.childForceExpandWidth = false;
            _layout.childControlHeight = true;
            _layout.childControlWidth = true;
        }

        if (keyContainer != null)
        {
            // Optical vertical: key container padding-bottom 4px for 4px lip.
            var le = keyContainer.GetComponent<LayoutElement>() ?? keyContainer.gameObject.AddComponent<LayoutElement>();
            le.preferredWidth = 36f;
            le.preferredHeight = 40f;
            le.minWidth = 36f;
            le.minHeight = 40f;

            var pad = keyContainer.GetComponent<VerticalLayoutGroup>();
            if (pad == null)
                pad = keyContainer.gameObject.AddComponent<VerticalLayoutGroup>();
            pad.padding = new RectOffset(0, 0, 0, 4);
            pad.childAlignment = TextAnchor.UpperCenter;
            pad.childForceExpandHeight = false;
            pad.childForceExpandWidth = false;
            pad.childControlHeight = true;
            pad.childControlWidth = true;
        }

        if (keyFace != null)
        {
            keyFace.color = t.bgSurface;
            if (t.keySquareSprite != null)
                keyFace.sprite = t.keySquareSprite;
            else if (t.roundedSprite != null)
                keyFace.sprite = t.roundedSprite;
            keyFace.type = Image.Type.Sliced;
            var faceRt = keyFace.rectTransform;
            faceRt.sizeDelta = new Vector2(32f, 32f);
        }

        if (keyLip != null)
        {
            keyLip.color = t.borderSecondaryLip;
            if (t.keySquareSprite != null)
                keyLip.sprite = t.keySquareSprite;
            else if (t.roundedSprite != null)
                keyLip.sprite = t.roundedSprite;
            keyLip.type = Image.Type.Sliced;
            var lipRt = keyLip.rectTransform;
            lipRt.sizeDelta = new Vector2(32f, 32f);
            lipRt.anchoredPosition = new Vector2(0f, -t.lipOffsetNormal);
        }

        if (keyLabel != null)
        {
            if (t.fontCaption != null)
            {
                keyLabel.font = t.fontCaption;
                keyLabel.fontSharedMaterial = t.fontCaption.material;
            }

            keyLabel.fontSize = t.captionSize;
            keyLabel.color = t.textPrimary;
            keyLabel.alignment = TextAlignmentOptions.Center;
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
        }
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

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
    private bool _keyStackLayoutRemoved;

    private void Awake()
    {
        EnsureKeyStackLayoutRemoved();
        ApplyChrome();
    }

    private void OnValidate()
    {
        EnsureKeyStackLayoutRemoved();
        ApplyChrome();
    }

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
                // Capsule ends: corner radius ~= half pill height (53px).
                const float pillHeight = 53f;
                pillBackground.pixelsPerUnitMultiplier = 100f / (pillHeight * 0.5f);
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

        EnsureKeyStackLayoutRemoved();

        const float keyFaceSize = 32f;
        const float keyRaiseY = 2f; // Variant 1: square key raised 2px in pill.
        var facePos = new Vector2(0f, keyRaiseY);

        if (keyContainer != null)
        {
            var le = keyContainer.GetComponent<LayoutElement>() ?? keyContainer.gameObject.AddComponent<LayoutElement>();
            le.preferredWidth = 36f;
            le.preferredHeight = 36f;
            le.minWidth = 36f;
            le.minHeight = 36f;
            keyContainer.sizeDelta = new Vector2(36f, 36f);
            keyContainer.anchorMin = keyContainer.anchorMax = new Vector2(0.5f, 0.5f);
            keyContainer.pivot = new Vector2(0.5f, 0.5f);
        }

        if (keyLip != null)
        {
            keyLip.transform.SetAsFirstSibling();
            keyLip.raycastTarget = false;
            keyLip.color = t.borderSecondaryLip;
            if (t.keySquareSprite != null)
                keyLip.sprite = t.keySquareSprite;
            else if (t.roundedSprite != null)
                keyLip.sprite = t.roundedSprite;
            keyLip.type = Image.Type.Sliced;
            keyLip.pixelsPerUnitMultiplier = 100f / 10f;
            AlignKeyGraphic(keyLip.rectTransform, keyFaceSize, facePos, t.lipOffsetNormal, true);
            IgnoreLayout(keyLip.gameObject);
        }

        if (keyFace != null)
        {
            keyFace.transform.SetAsLastSibling();
            keyFace.color = t.bgSurface;
            if (t.keySquareSprite != null)
                keyFace.sprite = t.keySquareSprite;
            else if (t.roundedSprite != null)
                keyFace.sprite = t.roundedSprite;
            keyFace.type = Image.Type.Sliced;
            keyFace.pixelsPerUnitMultiplier = 100f / 10f;
            AlignKeyGraphic(keyFace.rectTransform, keyFaceSize, facePos, 0f, false);
            IgnoreLayout(keyFace.gameObject);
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

    void EnsureKeyStackLayoutRemoved()
    {
        if (_keyStackLayoutRemoved || keyContainer == null)
            return;

        var vertical = keyContainer.GetComponent<VerticalLayoutGroup>();
        if (vertical != null)
        {
#if UNITY_EDITOR
            if (!Application.isPlaying)
                DestroyImmediate(vertical);
            else
#endif
                Destroy(vertical);
        }

        _keyStackLayoutRemoved = true;
    }

    static void IgnoreLayout(GameObject go)
    {
        var le = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
        le.ignoreLayout = true;
    }

    static void AlignKeyGraphic(RectTransform rt, float size, Vector2 facePos, float lipOffset, bool isLip)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(size, size);
        float y = isLip ? facePos.y - lipOffset : facePos.y;
        rt.anchoredPosition = new Vector2(facePos.x, y);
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

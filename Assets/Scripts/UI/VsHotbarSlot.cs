using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// HUD hotbar slot (Figma HUD): rounded square with a slot number in the top-left corner
/// and the item name at the bottom centre.
/// Idle: dark hud fill, thin slate border, muted number, white name.
/// Selected: warm paper fill, amber border, amber number, dark name.
/// The root Image draws the border; an inset "SlotFill" child draws the fill.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Image))]
public class VsHotbarSlot : MonoBehaviour
{
    public const float SlotSize = 104f;
    private const float BorderIdle = 2f;
    private const float BorderSelected = 3f;
    private const float CornerRadius = 18f;
    private const string FillName = "SlotFill";
    private const string NumberName = "SlotNumber";
    private const string LabelName = "SlotName";
    private const string EmptyLabel = "Пусто";

    private static readonly Color IdleFill = VsUiTheme.Hex("1B2536");
    private static readonly Color IdleBorder = VsUiTheme.Hex("64748B");

    [SerializeField] private VsUiTheme theme;
    [SerializeField] private Image background;
    [SerializeField] private Image fill;
    [SerializeField] private TMP_Text numberText;
    [SerializeField] private TMP_Text nameText;
    [SerializeField] private bool selected;

    private int slotNumber = -1;
    private string itemName;

    private void Awake()
    {
        if (IsPrefabAsset())
            return;
        if (slotNumber < 0 && transform.parent != null)
            slotNumber = transform.GetSiblingIndex() + 1;
        Apply();
    }

    private void OnValidate()
    {
        // Never build preview hierarchy here: OnValidate also runs on prefab assets and would
        // serialize generated children. Visuals are built in Awake (edit mode included for instances).
    }

    public void Configure(VsUiTheme uiTheme)
    {
        theme = uiTheme;
        Apply();
    }

    public void SetSelected(bool isSelected)
    {
        selected = isSelected;
        Apply();
    }

    /// <summary>Updates the slot number (1-based), the displayed item (null = empty) and selection.</summary>
    public void SetContent(int number, ItemData item, bool isSelected)
    {
        slotNumber = number;
        itemName = item != null ? LocalizeItemName(item.itemName) : null;
        selected = isSelected;
        Apply();
    }

    public static string LocalizeItemName(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return EmptyLabel;
        switch (raw.Trim().ToLowerInvariant())
        {
            case "passport": return "Паспорт";
            case "ballot": return "Бюллетень";
            case "pryanik": return "Пряник";
            case "phone": return "Телефон";
            case "sphere": return "Сфера";
            default: return raw.Trim();
        }
    }

    private bool IsPrefabAsset()
    {
#if UNITY_EDITOR
        return UnityEditor.EditorUtility.IsPersistent(this) || UnityEditor.EditorUtility.IsPersistent(gameObject) || !gameObject.scene.IsValid();
#else
        return !gameObject.scene.IsValid();
#endif
    }

    public void Apply()
    {
        if (IsPrefabAsset())
            return;
        if (background == null)
            background = GetComponent<Image>();
        var t = theme != null ? theme : VsUiTheme.Active;
        if (background == null)
            return;

        EnsureVisuals(t);

        var rt = transform as RectTransform;
        if (rt != null)
            rt.sizeDelta = new Vector2(SlotSize, SlotSize);

        var le = GetComponent<LayoutElement>() ?? gameObject.AddComponent<LayoutElement>();
        le.ignoreLayout = false;
        le.minWidth = le.preferredWidth = SlotSize;
        le.minHeight = le.preferredHeight = SlotSize;
        le.flexibleWidth = le.flexibleHeight = 0f;

        Color paper = t != null ? t.bgPaper : VsUiTheme.Hex("FFFDF7");
        Color accent = t != null ? t.borderAccent : VsUiTheme.Hex("F59E0B");
        Color dark = t != null ? t.textPrimary : VsUiTheme.Hex("1E293B");
        Color muted = t != null ? t.textMuted : VsUiTheme.Hex("94A3B8");
        Color onDark = t != null ? t.textOnDark : Color.white;

        Sprite rounded = t != null ? t.roundedSprite : null;
        float border = selected ? BorderSelected : BorderIdle;

        background.color = selected ? accent : IdleBorder;
        background.raycastTarget = false;
        ApplyRounded(background, rounded, CornerRadius);

        if (fill != null)
        {
            var frt = fill.rectTransform;
            frt.anchorMin = Vector2.zero;
            frt.anchorMax = Vector2.one;
            frt.pivot = new Vector2(0.5f, 0.5f);
            frt.offsetMin = new Vector2(border, border);
            frt.offsetMax = new Vector2(-border, -border);
            fill.color = selected ? paper : IdleFill;
            fill.raycastTarget = false;
            ApplyRounded(fill, rounded, CornerRadius - border);
            fill.transform.SetAsFirstSibling();
        }

        // The border is drawn by the root image now; legacy Outline effects would double it.
        foreach (var outline in GetComponents<Outline>())
            outline.enabled = false;

        if (numberText != null)
        {
            numberText.text = slotNumber > 0 ? slotNumber.ToString() : string.Empty;
            numberText.color = selected ? accent : muted;
        }

        if (nameText != null)
        {
            bool empty = string.IsNullOrEmpty(itemName);
            nameText.text = empty ? EmptyLabel : itemName;
            Color c = selected ? dark : onDark;
            if (empty)
                c.a = selected ? 0.55f : 0.6f;
            nameText.color = c;
        }

        // The design shows names, not icons; keep the icon object for compatibility but hide it.
        Transform icon = transform.Find("ItemIcon");
        if (icon != null && icon.gameObject.activeSelf)
            icon.gameObject.SetActive(false);
    }

    private void EnsureVisuals(VsUiTheme t)
    {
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

        if (numberText == null)
            numberText = FindText(NumberName);
        if (numberText == null)
        {
            numberText = CreateText(NumberName, t != null ? (t.fontCaption != null ? t.fontCaption : t.fontBody) : null);
            var nrt = numberText.rectTransform;
            nrt.anchorMin = new Vector2(0f, 1f);
            nrt.anchorMax = new Vector2(0f, 1f);
            nrt.pivot = new Vector2(0f, 1f);
            nrt.anchoredPosition = new Vector2(12f, -7f);
            nrt.sizeDelta = new Vector2(40f, 24f);
            numberText.fontSize = 16f;
            numberText.alignment = TextAlignmentOptions.TopLeft;
        }

        if (nameText == null)
            nameText = FindText(LabelName);
        if (nameText == null)
        {
            nameText = CreateText(LabelName, t != null ? t.fontBody : null);
            var lrt = nameText.rectTransform;
            lrt.anchorMin = new Vector2(0f, 0f);
            lrt.anchorMax = new Vector2(1f, 0f);
            lrt.pivot = new Vector2(0.5f, 0f);
            lrt.offsetMin = new Vector2(4f, 9f);
            lrt.offsetMax = new Vector2(-4f, 33f);
            nameText.fontSize = 16f;
            nameText.enableAutoSizing = true;
            nameText.fontSizeMin = 11f;
            nameText.fontSizeMax = 16f;
            nameText.alignment = TextAlignmentOptions.Bottom;
        }
    }

    private TMP_Text FindText(string childName)
    {
        Transform existing = transform.Find(childName);
        return existing != null ? existing.GetComponent<TMP_Text>() : null;
    }

    private TMP_Text CreateText(string childName, TMP_FontAsset font)
    {
        var go = new GameObject(childName, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        go.transform.SetParent(transform, false);
        var tmp = go.GetComponent<TextMeshProUGUI>();
        if (font != null)
            tmp.font = font;
        tmp.raycastTarget = false;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.overflowMode = TextOverflowModes.Ellipsis;
        return tmp;
    }

    private static void ApplyRounded(Image image, Sprite sprite, float radius)
    {
        VsUiTheme.ApplyRoundedSprite(image, sprite, radius);
    }
}

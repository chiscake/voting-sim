using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Bottom-right HUD list of hotkeys (Figma HUD). Each row is "white label + tactile key" like
/// <see cref="VsKeyHint"/> but without the dark pill background. Rows are right-aligned so the
/// key caps share the same right edge. Labels get a thin dark outline for readability.
/// Key captions are read from the actual Input System bindings; mouse buttons draw the mouse icon.
/// Visibility and labels are driven by <see cref="PlayerController.ApplySnapshot"/>.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(RectTransform))]
public class VsHudHotkeys : MonoBehaviour
{
    public enum HudHotkeyRowId
    {
        StandUp,
        HandUse,
        Drop,
        FreeHands
    }

    [Serializable]
    public class Entry
    {
        public HudHotkeyRowId rowId;
        public string label;
        public InputActionReference action;
        [Tooltip("Shown when the action has no keyboard/mouse binding.")]
        public string fallbackKey;

        public Entry() { }

        public Entry(HudHotkeyRowId rowId, string label, InputActionReference action, string fallbackKey)
        {
            this.rowId = rowId;
            this.label = label;
            this.action = action;
            this.fallbackKey = fallbackKey;
        }
    }

    private class RowView
    {
        public HudHotkeyRowId id;
        public Entry entry;
        public GameObject root;
        public TextMeshProUGUI label;
        public TextMeshProUGUI keyLabel;
        public LayoutElement keyLayout;
        public GameObject keyLip;
        public GameObject keyFace;
        public GameObject mouseIcon;
        public Image mouseIconImage;
    }

    private struct KeyVisual
    {
        public string caption;
        public Sprite mouseIcon;
    }

    private const float RightMargin = 32f;
    private const float BottomMargin = 28f;
    private const float RowSpacing = 10f;
    private const float LabelKeyGap = 12f;
    private const float KeyFaceSize = 36f;
    private const float KeyLipPx = 4f;
    private const float KeyRaiseY = 2f;
    private const float KeyMinWidth = 36f;
    private const float KeyTextPadding = 10f;
    private const float MouseIconHeight = KeyFaceSize + KeyLipPx;
    private const float LabelSize = 18f;
    private const float OutlineWidth = 0.18f;
    // Sprite border 8px — same multiplier as VsKeyHint so the soft square corners stay visible.
    private const float KeySlicePpuMultiplier = 1f;

    [SerializeField] private VsUiTheme theme;
    [SerializeField] private List<Entry> entries = new List<Entry>();

    private readonly List<RowView> rows = new List<RowView>();
    private readonly Dictionary<HudHotkeyRowId, RowView> rowsById = new Dictionary<HudHotkeyRowId, RowView>();
    private VsUiTheme resolvedTheme;
    private bool built;

    private void Awake()
    {
        Build();
    }

    private void OnEnable()
    {
        if (built)
            RefreshKeys();
    }

    /// <summary>Runtime setup used when the list is created from code.</summary>
    public void Configure(VsUiTheme uiTheme, IEnumerable<Entry> newEntries)
    {
        theme = uiTheme;
        entries = newEntries != null ? new List<Entry>(newEntries) : new List<Entry>();
        Build();
    }

    public void Build()
    {
        var rt = transform as RectTransform;
        if (rt == null)
            return;
        var t = VsUiTheme.Resolve(theme);
        resolvedTheme = t;

        rt.anchorMin = new Vector2(1f, 0f);
        rt.anchorMax = new Vector2(1f, 0f);
        rt.pivot = new Vector2(1f, 0f);
        rt.anchoredPosition = new Vector2(-RightMargin, BottomMargin);

        var layout = GetComponent<VerticalLayoutGroup>() ?? gameObject.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(0, 0, 0, 0);
        layout.spacing = RowSpacing;
        layout.childAlignment = TextAnchor.LowerRight;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;

        var fitter = GetComponent<ContentSizeFitter>() ?? gameObject.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        ClearRows();
        if (entries != null)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i] == null || string.IsNullOrWhiteSpace(entries[i].label))
                    continue;
                if (rowsById.ContainsKey(entries[i].rowId))
                    continue;
                var row = CreateRow(entries[i], t);
                rows.Add(row);
                rowsById[row.id] = row;
            }
        }

        built = true;
        RemoveDuplicateLabels();
        RefreshKeys();
        // Rows start hidden; the first ApplySnapshot decides what is visible.
        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i] != null && rows[i].root != null)
                rows[i].root.SetActive(false);
        }
        LayoutRebuilder.ForceRebuildLayoutImmediate(rt);
    }

    /// <summary>Applies visibility and labels computed by <see cref="PlayerController.GetHudHotkeysSnapshot"/>.</summary>
    public void ApplySnapshot(PlayerController.PlayerHudHotkeysSnapshot snap)
    {
        if (!built)
            Build();

        for (int i = 0; i < rows.Count; i++)
        {
            RowView row = rows[i];
            if (row == null || row.root == null)
                continue;

            bool show = IsRowVisible(row.id, snap);
            if (row.root.activeSelf != show)
                row.root.SetActive(show);

            if (row.id == HudHotkeyRowId.HandUse && row.label != null)
            {
                string text = !string.IsNullOrWhiteSpace(snap.handUseLabel)
                    ? snap.handUseLabel
                    : (row.entry != null ? row.entry.label : string.Empty);
                if (row.label.text != text)
                    row.label.text = text;
            }
        }

        if (gameObject.activeSelf != snap.showPanel)
            gameObject.SetActive(snap.showPanel);

        if (!snap.showPanel)
            return;

        RefreshKeys();
        var rt = transform as RectTransform;
        if (rt != null)
            LayoutRebuilder.ForceRebuildLayoutImmediate(rt);
    }

    private static bool IsRowVisible(HudHotkeyRowId id, PlayerController.PlayerHudHotkeysSnapshot snap)
    {
        switch (id)
        {
            case HudHotkeyRowId.StandUp: return snap.showStandUp;
            case HudHotkeyRowId.HandUse: return snap.showHandUse;
            case HudHotkeyRowId.Drop: return snap.showDrop;
            case HudHotkeyRowId.FreeHands: return snap.showFreeHands;
            default: return false;
        }
    }

    public void RefreshKeys()
    {
        if (entries == null || rows.Count == 0)
            return;

        for (int i = 0; i < rows.Count; i++)
        {
            RowView row = rows[i];
            if (row == null || row.entry == null)
                continue;
            ApplyKeyVisual(row, ResolveKeyVisual(row.entry, resolvedTheme));
        }
    }

    private void ApplyKeyVisual(RowView row, KeyVisual visual)
    {
        bool useMouseIcon = visual.mouseIcon != null;

        if (row.mouseIcon != null)
        {
            bool iconActive = row.mouseIcon.activeSelf;
            if (iconActive != useMouseIcon)
                row.mouseIcon.SetActive(useMouseIcon);
            if (useMouseIcon && row.mouseIconImage != null)
            {
                row.mouseIconImage.sprite = visual.mouseIcon;
                float iconWidth = MouseIconHeight;
                if (visual.mouseIcon.rect.height > 0f)
                    iconWidth = MouseIconHeight * (visual.mouseIcon.rect.width / visual.mouseIcon.rect.height);
                PlaceCentered(row.mouseIconImage.rectTransform, iconWidth, MouseIconHeight);
            }
        }

        if (row.keyLip != null && row.keyLip.activeSelf == useMouseIcon)
            row.keyLip.SetActive(!useMouseIcon);
        if (row.keyFace != null && row.keyFace.activeSelf == useMouseIcon)
            row.keyFace.SetActive(!useMouseIcon);

        float keyWidth;
        if (useMouseIcon)
        {
            keyWidth = MouseIconHeight;
            if (visual.mouseIcon.rect.height > 0f)
                keyWidth = MouseIconHeight * (visual.mouseIcon.rect.width / visual.mouseIcon.rect.height);
        }
        else
        {
            string caption = string.IsNullOrEmpty(visual.caption) ? "?" : visual.caption;
            if (row.keyLabel != null)
            {
                if (row.keyLabel.text != caption)
                    row.keyLabel.text = caption;
                float textWidth = row.keyLabel.GetPreferredValues(caption).x;
                keyWidth = Mathf.Max(KeyMinWidth, Mathf.Ceil(textWidth + KeyTextPadding * 2f));
            }
            else
            {
                keyWidth = KeyMinWidth;
            }
        }

        if (row.keyLayout != null)
        {
            float width = Mathf.Ceil(keyWidth);
            row.keyLayout.preferredWidth = width;
            row.keyLayout.minWidth = width;
        }
    }

    /// <summary>A row must hold exactly one Label; an extra Label child would draw the caption twice.</summary>
    private void RemoveDuplicateLabels()
    {
        for (int r = 0; r < rows.Count; r++)
        {
            if (rows[r] == null || rows[r].root == null)
                continue;
            bool kept = false;
            var row = rows[r].root.transform;
            for (int i = row.childCount - 1; i >= 0; i--)
            {
                var child = row.GetChild(i);
                if (child.name != "Label")
                    continue;
                if (!kept)
                {
                    kept = true;
                    continue;
                }
                DestroyImmediate(child.gameObject);
            }
        }
    }

    private void ClearRows()
    {
        rows.Clear();
        rowsById.Clear();
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            var child = transform.GetChild(i).gameObject;
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                DestroyImmediate(child);
                continue;
            }
#endif
            DestroyImmediate(child);
        }
    }

    private RowView CreateRow(Entry entry, VsUiTheme t)
    {
        var row = new GameObject("Hotkey_" + entry.label, typeof(RectTransform));
        row.transform.SetParent(transform, false);

        var rowLayout = row.AddComponent<HorizontalLayoutGroup>();
        rowLayout.spacing = LabelKeyGap;
        rowLayout.childAlignment = TextAnchor.MiddleRight;
        rowLayout.childControlWidth = true;
        rowLayout.childControlHeight = true;
        rowLayout.childForceExpandWidth = false;
        rowLayout.childForceExpandHeight = false;

        var rowLe = row.AddComponent<LayoutElement>();
        rowLe.preferredHeight = KeyFaceSize + KeyLipPx;

        var view = new RowView
        {
            id = entry.rowId,
            entry = entry,
            root = row
        };
        view.label = CreateLabel(row.transform, entry.label, t);
        CreateKey(row.transform, view, t);
        return view;
    }

    private TextMeshProUGUI CreateLabel(Transform parent, string text, VsUiTheme t)
    {
        var go = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        var tmp = go.GetComponent<TextMeshProUGUI>();
        TMP_FontAsset font = t != null ? (t.fontBody != null ? t.fontBody : t.fontCaption) : null;
        if (font != null)
            tmp.font = font;
        tmp.text = text;
        tmp.fontSize = LabelSize;
        tmp.fontStyle = FontStyles.Bold;
        tmp.color = t != null ? t.textOnDark : Color.white;
        tmp.alignment = TextAlignmentOptions.MidlineRight;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.overflowMode = TextOverflowModes.Overflow;
        tmp.raycastTarget = false;

        // Thin dark outline on an instanced material so the shared font material is untouched.
        tmp.outlineColor = new Color32(15, 23, 42, 230);
        tmp.outlineWidth = OutlineWidth;

        var le = go.AddComponent<LayoutElement>();
        le.preferredHeight = KeyFaceSize + KeyLipPx;
        return tmp;
    }

    private void CreateKey(Transform parent, RowView view, VsUiTheme t)
    {
        var container = new GameObject("Key", typeof(RectTransform));
        container.transform.SetParent(parent, false);

        Sprite keySprite = null;
        if (t != null)
            keySprite = t.keySquareSprite != null ? t.keySquareSprite : t.roundedSprite;

        var lip = CreateImage(container.transform, "KeyLip", keySprite);
        lip.color = t != null ? Color.Lerp(t.borderSecondaryLip, t.borderStrong, 0.35f) : VsUiTheme.Hex("B8C4D3");

        var face = CreateImage(container.transform, "KeyFace", keySprite);
        face.color = t != null ? t.bgSurface : Color.white;

        var labelGo = new GameObject("KeyLabel", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        labelGo.transform.SetParent(face.transform, false);
        var label = labelGo.GetComponent<TextMeshProUGUI>();
        var lrt = label.rectTransform;
        lrt.anchorMin = Vector2.zero;
        lrt.anchorMax = Vector2.one;
        lrt.offsetMin = Vector2.zero;
        lrt.offsetMax = Vector2.zero;
        TMP_FontAsset keyFont = t != null ? (t.fontButton != null ? t.fontButton : t.fontCaption) : null;
        if (keyFont != null)
            label.font = keyFont;
        label.text = ResolveKeyVisual(view.entry, t).caption;
        label.fontSize = 18f;
        label.fontStyle = FontStyles.Bold;
        label.color = t != null ? t.textPrimary : VsUiTheme.Hex("1E293B");
        label.alignment = TextAlignmentOptions.Center;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.overflowMode = TextOverflowModes.Overflow;
        label.raycastTarget = false;

        var mouseIcon = CreateMouseIcon(container.transform);
        mouseIcon.gameObject.SetActive(false);

        float lipOffset = t != null && t.lipOffsetNormal > 0f ? t.lipOffsetNormal : KeyLipPx;
        float keyWidth = KeyMinWidth;

        var le = container.AddComponent<LayoutElement>();
        le.preferredWidth = le.minWidth = keyWidth;
        le.preferredHeight = le.minHeight = KeyFaceSize + KeyLipPx;
        le.flexibleWidth = 0f;

        view.keyLabel = label;
        view.keyLayout = le;
        view.keyLip = lip.gameObject;
        view.keyFace = face.gameObject;
        view.mouseIcon = mouseIcon.gameObject;
        view.mouseIconImage = mouseIcon;

        var initial = ResolveKeyVisual(view.entry, t);
        float initialKeyWidth;
        if (initial.mouseIcon != null)
        {
            initialKeyWidth = initial.mouseIcon.rect.height > 0f
                ? MouseIconHeight * (initial.mouseIcon.rect.width / initial.mouseIcon.rect.height)
                : MouseIconHeight;
        }
        else
        {
            float textWidth = label.GetPreferredValues(label.text).x;
            initialKeyWidth = Mathf.Max(KeyMinWidth, Mathf.Ceil(textWidth + KeyTextPadding * 2f));
        }
        keyWidth = Mathf.Ceil(initialKeyWidth);
        le.preferredWidth = le.minWidth = keyWidth;

        PlaceKeyGraphic(lip.rectTransform, keyWidth, KeyRaiseY - lipOffset);
        PlaceKeyGraphic(face.rectTransform, keyWidth, KeyRaiseY);
        ApplyKeyVisual(view, initial);
    }

    private static Image CreateImage(Transform parent, string name, Sprite sprite)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.raycastTarget = false;
        if (sprite != null)
        {
            img.sprite = sprite;
            img.type = Image.Type.Sliced;
            // Same soft-square slice as the VsKeyHint key cap (sprite border 8px, multiplier 1).
            img.pixelsPerUnitMultiplier = KeySlicePpuMultiplier;
        }
        return img;
    }

    private static Image CreateMouseIcon(Transform parent)
    {
        var go = new GameObject("MouseIcon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.raycastTarget = false;
        img.type = Image.Type.Simple;
        img.preserveAspect = true;
        return img;
    }

    private static void PlaceKeyGraphic(RectTransform rt, float width, float y)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(width, KeyFaceSize);
        rt.anchoredPosition = new Vector2(0f, y);
        rt.localScale = Vector3.one;
    }

    private static void PlaceCentered(RectTransform rt, float width, float height)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(Mathf.Ceil(width), height);
        rt.anchoredPosition = Vector2.zero;
        rt.localScale = Vector3.one;
    }

    private static KeyVisual ResolveKeyVisual(Entry entry, VsUiTheme t)
    {
        string fallback = string.IsNullOrEmpty(entry.fallbackKey) ? "?" : entry.fallbackKey;
        var result = new KeyVisual { caption = fallback, mouseIcon = null };
        if (entry.action == null || entry.action.action == null)
            return result;

        var bindings = entry.action.action.bindings;
        for (int pass = 0; pass < 2; pass++)
        {
            for (int i = 0; i < bindings.Count; i++)
            {
                var b = bindings[i];
                if (b.isComposite || b.isPartOfComposite)
                    continue;
                string path = !string.IsNullOrEmpty(b.effectivePath) ? b.effectivePath : b.path;
                if (string.IsNullOrEmpty(path))
                    continue;
                bool keyboard = path.StartsWith("<Keyboard>", StringComparison.OrdinalIgnoreCase);
                bool mouse = path.StartsWith("<Mouse>", StringComparison.OrdinalIgnoreCase);
                if (pass == 0 && !keyboard)
                    continue;
                if (pass == 1 && !mouse)
                    continue;
                string caption = CaptionFromPath(path);
                if (string.IsNullOrEmpty(caption))
                    continue;
                result.caption = caption;
                if (mouse)
                    result.mouseIcon = MouseIconForPath(path, t);
                return result;
            }
        }
        return result;
    }

    private static Sprite MouseIconForPath(string path, VsUiTheme t)
    {
        if (t == null)
            return null;
        int slash = path.LastIndexOf('/');
        if (slash < 0 || slash == path.Length - 1)
            return null;
        string control = path.Substring(slash + 1);
        int usage = control.IndexOf('#');
        if (usage >= 0)
            control = control.Substring(0, usage);
        switch (control.ToLowerInvariant())
        {
            case "leftbutton": return t.mouseLeftIcon;
            case "rightbutton": return t.mouseRightIcon;
            case "middlebutton": return t.mouseWheelIcon;
            default: return null;
        }
    }

    private static string CaptionFromPath(string path)
    {
        int slash = path.LastIndexOf('/');
        if (slash < 0 || slash == path.Length - 1)
            return null;
        string control = path.Substring(slash + 1);
        int usage = control.IndexOf('#');
        if (usage >= 0)
            control = control.Substring(0, usage);
        switch (control.ToLowerInvariant())
        {
            case "escape": return "Esc";
            case "enter": return "Enter";
            case "numpadenter": return "Enter";
            case "space": return "Space";
            case "tab": return "Tab";
            case "backspace": return "Backspace";
            case "leftshift":
            case "rightshift": return "Shift";
            case "leftctrl":
            case "rightctrl": return "Ctrl";
            case "leftalt":
            case "rightalt": return "Alt";
            case "uparrow": return "Up";
            case "downarrow": return "Down";
            case "leftarrow": return "Left";
            case "rightarrow": return "Right";
            case "leftbutton": return "LMB";
            case "rightbutton": return "RMB";
            case "middlebutton": return "MMB";
        }
        if (control.StartsWith("digit", StringComparison.OrdinalIgnoreCase) && control.Length == 6)
            return control.Substring(5);
        if (control.StartsWith("numpad", StringComparison.OrdinalIgnoreCase))
            return "Num" + control.Substring(6);
        if (control.Length <= 3)
            return control.ToUpperInvariant();
        return char.ToUpperInvariant(control[0]) + control.Substring(1);
    }
}

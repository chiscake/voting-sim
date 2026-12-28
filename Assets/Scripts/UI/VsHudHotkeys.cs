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
/// Key captions are read from the actual Input System bindings.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(RectTransform))]
public class VsHudHotkeys : MonoBehaviour
{
    [Serializable]
    public class Entry
    {
        public string label;
        public InputActionReference action;
        [Tooltip("Shown when the action has no keyboard/mouse binding.")]
        public string fallbackKey;

        public Entry() { }

        public Entry(string label, InputActionReference action, string fallbackKey)
        {
            this.label = label;
            this.action = action;
            this.fallbackKey = fallbackKey;
        }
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
    private const float LabelSize = 18f;
    private const float OutlineWidth = 0.18f;
    // Sprite border 8px — same multiplier as VsKeyHint so the soft square corners stay visible.
    private const float KeySlicePpuMultiplier = 1f;

    [SerializeField] private VsUiTheme theme;
    [SerializeField] private List<Entry> entries = new List<Entry>();

    private readonly List<GameObject> rows = new List<GameObject>();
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
                rows.Add(CreateRow(entries[i], t));
            }
        }

        built = true;
        RemoveDuplicateLabels();
        LayoutRebuilder.ForceRebuildLayoutImmediate(rt);
    }

    public void RefreshKeys()
    {
        int rowIndex = 0;
        if (entries == null)
            return;
        for (int i = 0; i < entries.Count && rowIndex < rows.Count; i++)
        {
            if (entries[i] == null || string.IsNullOrWhiteSpace(entries[i].label))
                continue;
            var keyText = rows[rowIndex] != null ? rows[rowIndex].transform.Find("Key/KeyFace/KeyLabel") : null;
            var tmp = keyText != null ? keyText.GetComponent<TMP_Text>() : null;
            if (tmp != null)
                tmp.text = ResolveKey(entries[i]);
            rowIndex++;
        }
    }

    /// <summary>A row must hold exactly one Label; an extra Label child would draw the caption twice.</summary>
    private void RemoveDuplicateLabels()
    {
        for (int r = 0; r < rows.Count; r++)
        {
            if (rows[r] == null)
                continue;
            bool kept = false;
            var row = rows[r].transform;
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

    private GameObject CreateRow(Entry entry, VsUiTheme t)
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

        CreateLabel(row.transform, entry.label, t);
        CreateKey(row.transform, ResolveKey(entry), t);
        return row;
    }

    private void CreateLabel(Transform parent, string text, VsUiTheme t)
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
    }

    private void CreateKey(Transform parent, string key, VsUiTheme t)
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
        label.text = key;
        label.fontSize = 18f;
        label.fontStyle = FontStyles.Bold;
        label.color = t != null ? t.textPrimary : VsUiTheme.Hex("1E293B");
        label.alignment = TextAlignmentOptions.Center;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.overflowMode = TextOverflowModes.Overflow;
        label.raycastTarget = false;

        float textWidth = label.GetPreferredValues(key).x;
        float keyWidth = Mathf.Max(KeyMinWidth, Mathf.Ceil(textWidth + KeyTextPadding * 2f));
        float lipOffset = t != null && t.lipOffsetNormal > 0f ? t.lipOffsetNormal : KeyLipPx;

        PlaceKeyGraphic(lip.rectTransform, keyWidth, KeyRaiseY - lipOffset);
        PlaceKeyGraphic(face.rectTransform, keyWidth, KeyRaiseY);

        var le = container.AddComponent<LayoutElement>();
        le.preferredWidth = le.minWidth = keyWidth;
        le.preferredHeight = le.minHeight = KeyFaceSize + KeyLipPx;
        le.flexibleWidth = 0f;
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

    private static void PlaceKeyGraphic(RectTransform rt, float width, float y)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(width, KeyFaceSize);
        rt.anchoredPosition = new Vector2(0f, y);
        rt.localScale = Vector3.one;
    }

    /// <summary>
    /// English key caption taken from the binding path (&lt;Keyboard&gt;/q -&gt; Q), never from
    /// GetBindingDisplayString, which returns the character of the current Windows keyboard layout.
    /// </summary>
    private static string ResolveKey(Entry entry)
    {
        string fallback = string.IsNullOrEmpty(entry.fallbackKey) ? "?" : entry.fallbackKey;
        if (entry.action == null || entry.action.action == null)
            return fallback;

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
                if (!string.IsNullOrEmpty(caption))
                    return caption;
            }
        }
        return fallback;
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

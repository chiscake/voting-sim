using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Inventory hotbar container (Figma HUD): dark rounded panel at the bottom centre of the screen,
/// horizontal row of <see cref="VsHotbarSlot"/> slots.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(RectTransform))]
public class VsHudInventoryBar : MonoBehaviour
{
    private const float PaddingX = 14f;
    private const float PaddingY = 12f;
    private const float Spacing = 12f;
    private const float BottomMargin = 24f;
    private const float CornerRadius = 26f;

    [SerializeField] private VsUiTheme theme;

    private readonly List<RectTransform> slots = new List<RectTransform>();

    private void Awake()
    {
        if (Application.isPlaying)
            Apply();
    }

    private void OnEnable()
    {
        if (Application.isPlaying)
            Apply();
    }

    private void Start()
    {
        if (Application.isPlaying)
            Apply();
    }

    public void Apply()
    {
        if (!Application.isPlaying)
            return;
        var rt = transform as RectTransform;
        if (rt == null)
            return;
        var t = VsUiTheme.Resolve(theme);

        rt.anchorMin = new Vector2(0.5f, 0f);
        rt.anchorMax = new Vector2(0.5f, 0f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = new Vector2(0f, BottomMargin);
        rt.localScale = Vector3.one;

        // The old vertical pill chrome would fight the new layout.
        var pill = GetComponent<VsPanelHudPill>();
        if (pill != null)
            pill.enabled = false;

        // Destroy() is deferred to the end of the frame, and Unity refuses a second LayoutGroup on the
        // same GameObject while the old one still exists, so the vertical group must go immediately.
        var vertical = GetComponent<VerticalLayoutGroup>();
        if (vertical != null)
        {
            vertical.enabled = false;
            DestroyImmediate(vertical);
        }

        var grid = GetComponent<GridLayoutGroup>();
        if (grid != null)
        {
            grid.enabled = false;
            DestroyImmediate(grid);
        }

        var layout = GetComponent<HorizontalLayoutGroup>();
        if (layout == null)
            layout = gameObject.AddComponent<HorizontalLayoutGroup>();
        if (layout != null)
        {
            layout.enabled = true;
            layout.padding = new RectOffset(Mathf.RoundToInt(PaddingX), Mathf.RoundToInt(PaddingX), Mathf.RoundToInt(PaddingY), Mathf.RoundToInt(PaddingY));
            layout.spacing = Spacing;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            layout.childScaleWidth = false;
            layout.childScaleHeight = false;
        }

        var fitter = GetComponent<ContentSizeFitter>();
        if (fitter == null)
            fitter = gameObject.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        CollectSlots();
        int count = slots.Count;
        float width = PaddingX * 2f + count * VsHotbarSlot.SlotSize + Mathf.Max(0, count - 1) * Spacing;
        float height = PaddingY * 2f + VsHotbarSlot.SlotSize;
        rt.sizeDelta = new Vector2(width, height);

        // Place the slots explicitly as well: the prefab stores them stacked at the panel's bottom-left
        // (Home) or in the old vertical column (PollingStation overrides), so they must not depend on
        // the layout group running.
        float x = -width * 0.5f + PaddingX + VsHotbarSlot.SlotSize * 0.5f;
        for (int i = 0; i < count; i++)
        {
            var srt = slots[i];
            srt.anchorMin = new Vector2(0.5f, 0.5f);
            srt.anchorMax = new Vector2(0.5f, 0.5f);
            srt.pivot = new Vector2(0.5f, 0.5f);
            srt.sizeDelta = new Vector2(VsHotbarSlot.SlotSize, VsHotbarSlot.SlotSize);
            srt.anchoredPosition = new Vector2(x, 0f);
            srt.localScale = Vector3.one;
            x += VsHotbarSlot.SlotSize + Spacing;
        }

        var image = GetComponent<Image>();
        if (image != null)
        {
            image.color = t != null ? t.bgHud : VsUiTheme.Hex("1E293B");
            image.raycastTarget = false;
            Sprite rounded = t != null ? (t.roundedSprite != null ? t.roundedSprite : t.pillSprite) : image.sprite;
            VsUiTheme.ApplyRoundedSprite(image, rounded, CornerRadius);
        }

        if (layout != null)
            LayoutRebuilder.MarkLayoutForRebuild(rt);
    }

    private void CollectSlots()
    {
        slots.Clear();
        for (int i = 0; i < transform.childCount; i++)
        {
            var child = transform.GetChild(i);
            if (child.GetComponent<VsHotbarSlot>() == null)
                continue;
            if (child is RectTransform srt)
                slots.Add(srt);
        }
    }
}

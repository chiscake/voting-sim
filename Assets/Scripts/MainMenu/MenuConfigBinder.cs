using TMPro;
using UnityEngine;

/// <summary>
/// Prints <see cref="MenuConfig"/> texts onto the desk sheets and the wall poster.
/// </summary>
[DisallowMultipleComponent]
public class MenuConfigBinder : MonoBehaviour
{
    [SerializeField] private MenuConfig config;
    [SerializeField] private TMP_Text[] titles;
    [SerializeField] private GameObject[] creditRows;
    [SerializeField] private TMP_Text[] creditRoles;
    [SerializeField] private TMP_Text[] creditNames;
    [SerializeField] private MenuPaperLink[] creditLinks;
    [SerializeField] private GameObject[] attributionEntries;
    [SerializeField] private TMP_Text[] attributionPrefixes;
    [SerializeField] private TMP_Text[] attributionLinkTexts;
    [SerializeField] private TMP_Text[] attributionSuffixes;
    [SerializeField] private TMP_Text[] attributionDetails;
    [SerializeField] private MenuPaperLink[] attributionLinks;

    private void Awake()
    {
        Apply();
    }

    public void Apply()
    {
        if (config == null)
            return;

        for (int i = 0; titles != null && i < titles.Length; i++)
        {
            if (titles[i] != null)
                titles[i].text = config.gameTitle;
        }

        ApplyCredits();
        ApplyAttributions();
    }

    private void ApplyCredits()
    {
        int count = config.credits != null ? config.credits.Length : 0;
        for (int i = 0; creditRows != null && i < creditRows.Length; i++)
        {
            bool used = i < count;
            if (creditRows[i] != null)
                creditRows[i].SetActive(used);
            if (!used)
                continue;

            MenuConfig.CreditsRow row = config.credits[i];
            SetText(creditRoles, i, row.role);
            SetText(creditNames, i, row.name);
            if (creditLinks != null && i < creditLinks.Length && creditLinks[i] != null)
            {
                bool hasLink = !string.IsNullOrWhiteSpace(row.linkUrl);
                creditLinks[i].gameObject.SetActive(hasLink);
                SetUrl(creditLinks[i], row.linkUrl);
            }
        }
    }

    private void ApplyAttributions()
    {
        int count = config.attributions != null ? config.attributions.Length : 0;
        for (int i = 0; attributionEntries != null && i < attributionEntries.Length; i++)
        {
            bool used = i < count;
            if (attributionEntries[i] != null)
                attributionEntries[i].SetActive(used);
            if (!used)
                continue;

            MenuConfig.CreditsAttribution entry = config.attributions[i];
            SetText(attributionPrefixes, i, entry.prefix);
            SetText(attributionLinkTexts, i, entry.linkText);
            SetText(attributionSuffixes, i, entry.suffix);
            SetText(attributionDetails, i, entry.details);
            LayoutAttributionLine(i);
            if (attributionDetails != null && i < attributionDetails.Length && attributionDetails[i] != null)
                attributionDetails[i].gameObject.SetActive(!string.IsNullOrEmpty(entry.details));
            if (attributionLinks != null && i < attributionLinks.Length && attributionLinks[i] != null)
                SetUrl(attributionLinks[i], entry.url);
        }
    }

    // Centres "prefix + link + external-link icon + suffix" as one line and sizes the link highlight
    // to the underlined link text together with its icon.
    private void LayoutAttributionLine(int i)
    {
        TMP_Text prefix = Get(attributionPrefixes, i);
        TMP_Text link = Get(attributionLinkTexts, i);
        TMP_Text suffix = Get(attributionSuffixes, i);
        if (prefix == null || link == null || suffix == null)
            return;

        const float linkPadding = 12f;
        const float iconGap = 7f;
        const float iconSize = 24f;

        link.fontStyle |= FontStyles.Underline;

        float prefixWidth = MeasureWidth(prefix);
        float linkWidth = MeasureWidth(link);
        float suffixWidth = MeasureWidth(suffix);
        bool hasLink = !string.IsNullOrEmpty(link.text);
        float iconSpan = hasLink ? iconGap + iconSize : 0f;
        float x = -(prefixWidth + linkWidth + iconSpan + suffixWidth) * 0.5f;

        Place(prefix.rectTransform, x, prefixWidth);
        x += prefixWidth;
        Place(link.rectTransform, x, linkWidth);

        float contentLeft = x;
        float contentRight = x + linkWidth;
        RectTransform linkRect = null;
        if (attributionLinks != null && i < attributionLinks.Length && attributionLinks[i] != null)
            linkRect = (RectTransform)attributionLinks[i].transform;

        RectTransform icon = linkRect != null ? linkRect.Find("ExternalIcon") as RectTransform : null;
        if (icon != null)
        {
            icon.gameObject.SetActive(hasLink);
            icon.anchoredPosition = new Vector2(x + linkWidth + iconGap + iconSize * 0.5f - linkRect.anchoredPosition.x, icon.anchoredPosition.y);
            icon.sizeDelta = new Vector2(iconSize, iconSize);
            if (hasLink)
                contentRight = x + linkWidth + iconGap + iconSize;
        }

        if (linkRect != null)
        {
            float width = contentRight - contentLeft + linkPadding * 2f;
            linkRect.anchoredPosition = new Vector2((contentLeft + contentRight) * 0.5f, linkRect.anchoredPosition.y);
            linkRect.sizeDelta = new Vector2(width, linkRect.sizeDelta.y);
            var highlight = linkRect.Find("Highlight") as RectTransform;
            if (highlight != null)
                highlight.sizeDelta = linkRect.sizeDelta;
            var collider = linkRect.GetComponent<BoxCollider>();
            if (collider != null)
                collider.size = new Vector3(width, linkRect.sizeDelta.y, 8f);
            if (icon != null)
                icon.anchoredPosition = new Vector2(x + linkWidth + iconGap + iconSize * 0.5f - linkRect.anchoredPosition.x, icon.anchoredPosition.y);
        }

        x += linkWidth + iconSpan;
        Place(suffix.rectTransform, x, suffixWidth);
    }

    // Width of the rendered text including leading and trailing spaces, which GetPreferredValues drops.
    private static float MeasureWidth(TMP_Text text)
    {
        string value = text.text ?? string.Empty;
        if (value.Length == 0)
            return 0f;

        const string marker = "|";
        float withMarkers = text.GetPreferredValues(marker + value + marker).x;
        float markers = text.GetPreferredValues(marker + marker).x;
        return Mathf.Max(0f, withMarkers - markers);
    }

    private static void Place(RectTransform rect, float left, float width)
    {
        rect.anchoredPosition = new Vector2(left, rect.anchoredPosition.y);
        rect.sizeDelta = new Vector2(width + 2f, rect.sizeDelta.y);
    }

    private static TMP_Text Get(TMP_Text[] texts, int index)
    {
        return texts != null && index < texts.Length ? texts[index] : null;
    }

    private static void SetText(TMP_Text[] texts, int index, string value)
    {
        if (texts != null && index < texts.Length && texts[index] != null)
            texts[index].text = value ?? string.Empty;
    }

    private static void SetUrl(MenuPaperLink link, string url)
    {
        link.SetUrl(url);
    }
}

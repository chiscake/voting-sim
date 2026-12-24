using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class CandidateFeedCardView : MonoBehaviour
{
    [SerializeField] private Image portraitImage;
    [SerializeField] private TMP_Text nameText;
    [SerializeField, Tooltip("Optional. When set, the campaign slogan goes here and bioText shows only the description.")]
    private TMP_Text headlineText;
    [SerializeField] private TMP_Text bioText;

    private CandidateData _bound;

    private void OnEnable()
    {
        CandidatePortraitProvider.PortraitsChanged += RefreshPortrait;
        RefreshPortrait();
    }

    private void OnDisable()
    {
        CandidatePortraitProvider.PortraitsChanged -= RefreshPortrait;
    }

    public void Bind(CandidateData data)
    {
        _bound = data;
        if (data == null)
            return;
        RefreshPortrait();
        if (nameText != null)
            nameText.text = "<b>" + data.DisplayName + "</b>";

        if (headlineText != null)
        {
            string headline = data.FeedHeadline ?? string.Empty;
            headlineText.text = "<b>" + headline + "</b>";
            headlineText.gameObject.SetActive(!string.IsNullOrEmpty(headline));
            if (bioText != null)
                bioText.text = data.FeedDescription ?? string.Empty;
        }
        else if (bioText != null)
        {
            bioText.text = BuildFeedText(data);
        }
    }

    private void RefreshPortrait()
    {
        if (portraitImage != null && _bound != null)
            portraitImage.sprite = CandidatePortraitProvider.GetSprite(_bound);
    }

    /// <summary>Fallback for cards without a separate headline label: slogan (bold) + description.</summary>
    private static string BuildFeedText(CandidateData data)
    {
        string headline = data.FeedHeadline;
        string description = data.FeedDescription ?? string.Empty;
        if (string.IsNullOrEmpty(headline))
            return description;
        if (string.IsNullOrEmpty(description))
            return "<b>" + headline + "</b>";
        return "<b>" + headline + "</b>\n\n" + description;
    }

#if UNITY_EDITOR
    public void EditorAssign(Image portrait, TMP_Text name, TMP_Text bio)
    {
        portraitImage = portrait;
        nameText = name;
        bioText = bio;
    }

    public void EditorAssign(Image portrait, TMP_Text name, TMP_Text headline, TMP_Text bio)
    {
        EditorAssign(portrait, name, bio);
        headlineText = headline;
    }
#endif
}

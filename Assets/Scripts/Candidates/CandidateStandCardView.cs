using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// One candidate column on the street info stand: portrait, surname, given name + patronymic, ballot biography.
/// </summary>
public class CandidateStandCardView : MonoBehaviour
{
    [SerializeField] private Image portraitImage;
    [SerializeField] private TMP_Text portraitPlaceholderText;
    [SerializeField] private TMP_Text lastNameText;
    [SerializeField] private TMP_Text givenNameText;
    [SerializeField] private TMP_Text bioText;

    private CandidateData _bound;

    public CandidateData Bound => _bound;

    public void Bind(CandidateData data)
    {
        _bound = data;
        bool hasData = data != null;

        if (lastNameText != null)
            lastNameText.text = hasData ? Surname(data) : string.Empty;
        if (givenNameText != null)
            givenNameText.text = hasData ? GivenNames(data) : string.Empty;
        if (bioText != null)
            bioText.text = hasData ? Capitalize(data.BallotBio) : string.Empty;

        RefreshPortrait();
    }

    public void RefreshPortrait()
    {
        Sprite sprite = _bound != null ? CandidatePortraitProvider.GetSprite(_bound) : null;
        if (sprite == null && _bound != null)
            sprite = _bound.Portrait;

        if (portraitImage != null)
        {
            portraitImage.sprite = sprite;
            portraitImage.enabled = sprite != null;
        }

        if (portraitPlaceholderText != null)
            portraitPlaceholderText.gameObject.SetActive(sprite == null && _bound != null);
    }

    private static string Surname(CandidateData data)
    {
        if (!string.IsNullOrEmpty(data.LastName))
            return data.LastName.ToUpper(System.Globalization.CultureInfo.GetCultureInfo("ru-RU"));
        return data.BallotDisplayName;
    }

    private static string GivenNames(CandidateData data)
    {
        string given = (data.FirstName + " " + data.Patronymic).Trim();
        return given;
    }

    private static string Capitalize(string text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;
        return char.ToUpper(text[0], System.Globalization.CultureInfo.GetCultureInfo("ru-RU")) + text.Substring(1);
    }

#if UNITY_EDITOR
    public void EditorAssign(Image portrait, TMP_Text placeholder, TMP_Text lastName, TMP_Text givenName, TMP_Text bio)
    {
        portraitImage = portrait;
        portraitPlaceholderText = placeholder;
        lastNameText = lastName;
        givenNameText = givenName;
        bioText = bio;
    }
#endif
}

using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Shared binder from session <see cref="PlayerData"/> onto passport text/photo widgets.
/// </summary>
public static class PassportFields
{
    public static void Fill(
        TextMeshProUGUI typeText,
        TextMeshProUGUI codeText,
        TextMeshProUGUI passportNumberText,
        TextMeshProUGUI surnameText,
        TextMeshProUGUI givenNamesText,
        TextMeshProUGUI nationalityText,
        TextMeshProUGUI dobText,
        TextMeshProUGUI idNumberText,
        TextMeshProUGUI sexText,
        TextMeshProUGUI pobText,
        TextMeshProUGUI issueDateText,
        TextMeshProUGUI authorityText,
        TextMeshProUGUI expiryDateText,
        Image photoImage,
        TextMeshProUGUI mrzText,
        Sprite fallbackPhoto)
    {
        PlayerData player = PlayerData.EnsureExists();
        player.GeneratePassportDataIfNeeded();

        Set(typeText, PlayerData.DocumentType);
        Set(codeText, PlayerData.IssuingState);
        Set(passportNumberText, player.passportNumber);
        Set(surnameText, Upper(player.lastName));
        Set(givenNamesText, Upper(player.firstName));
        Set(nationalityText, PlayerData.Nationality);
        Set(dobText, player.dateOfBirth);
        Set(idNumberText, player.idNumber);
        Set(sexText, Upper(player.sex));
        Set(pobText, player.placeOfBirth);
        Set(issueDateText, player.issueDate);
        Set(authorityText, PlayerData.Authority);
        Set(expiryDateText, player.expiryDate);

        if (photoImage != null)
        {
            Sprite portrait = player.ResolvePortrait();
            if (portrait != null)
                photoImage.sprite = portrait;
            else if (fallbackPhoto != null)
                photoImage.sprite = fallbackPhoto;
            photoImage.preserveAspect = true;
            photoImage.color = Color.white;
        }

        if (mrzText != null)
            mrzText.text = player.BuildMrz();
    }

    private static void Set(TextMeshProUGUI label, string value)
    {
        if (label != null)
            label.text = value ?? string.Empty;
    }

    private static string Upper(string value)
    {
        return string.IsNullOrEmpty(value) ? string.Empty : value.ToUpperInvariant();
    }
}

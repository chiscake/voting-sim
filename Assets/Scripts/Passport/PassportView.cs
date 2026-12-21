using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class PassportView : MonoBehaviour
{
    [Header("UI References (TextMeshPro)")]
    [SerializeField] private TextMeshProUGUI typeText;
    [SerializeField] private TextMeshProUGUI codeText;
    [SerializeField] private TextMeshProUGUI passportNumberText;
    [SerializeField] private TextMeshProUGUI surnameText;
    [SerializeField] private TextMeshProUGUI givenNamesText;
    [SerializeField] private TextMeshProUGUI nationalityText;
    [SerializeField] private TextMeshProUGUI dobText;
    [SerializeField] private TextMeshProUGUI idNumberText;
    [SerializeField] private TextMeshProUGUI sexText;
    [SerializeField] private TextMeshProUGUI pobText;
    [SerializeField] private TextMeshProUGUI issueDateText;
    [SerializeField] private TextMeshProUGUI authorityText;
    [SerializeField] private TextMeshProUGUI expiryDateText;

    [Header("Photo & MRZ")]
    [SerializeField] private Image photoImage;
    [SerializeField] private TextMeshProUGUI mrzText;

    [Header("Settings")]
    [SerializeField] private Sprite defaultPlayerPhoto;

    private void Start()
    {
        FillPassportData();
    }

    public void FillPassportData()
    {
        PassportFields.Fill(
            typeText, codeText, passportNumberText, surnameText, givenNamesText,
            nationalityText, dobText, idNumberText, sexText, pobText,
            issueDateText, authorityText, expiryDateText, photoImage, mrzText,
            defaultPlayerPhoto);
    }
}

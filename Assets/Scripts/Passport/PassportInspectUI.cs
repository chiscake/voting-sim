using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class PassportInspectUI : MonoBehaviour
{
    [Header("UI Panel Container")]
    [SerializeField] private GameObject inspectPanel;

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

    private PlayerController playerController;
    private bool isOpen = false;

    private Canvas rootCanvas;
    private Transform originalParent;
    private Vector3 originalLocalPos;
    private Quaternion originalLocalRot;
    private Vector3 originalLocalScale;

    private void Awake()
    {
        rootCanvas = GetComponentInParent<Canvas>(true);
        if (rootCanvas != null)
        {
            originalParent = rootCanvas.transform.parent;
            originalLocalPos = rootCanvas.transform.localPosition;
            originalLocalRot = rootCanvas.transform.localRotation;
            originalLocalScale = rootCanvas.transform.localScale;
        }
    }

    private void Start()
    {
        playerController = FindFirstObjectByType<PlayerController>();
        if (inspectPanel != null)
        {
            inspectPanel.SetActive(false);
        }
    }

    private void Update()
    {
        if (!isOpen) return;

        if (playerController != null && playerController.closeAction != null)
        {
            if (playerController.closeAction.action.WasPressedThisFrame())
            {
                CloseInspection();
            }
        }
    }

    public void OpenInspection()
    {
        if (inspectPanel == null) return;

        // Временно выносим Canvas в корень сцены и выравниваем масштаб,
        // чтобы рука не искажала форму интерфейса
        if (rootCanvas != null)
        {
            rootCanvas.transform.SetParent(null, false);
            rootCanvas.transform.localPosition = Vector3.zero;
            rootCanvas.transform.localRotation = Quaternion.identity;
            rootCanvas.transform.localScale = Vector3.one;
        }

        FillPassportData();
        inspectPanel.SetActive(true);
        isOpen = true;

        if (playerController != null)
        {
            playerController.isDrawingMode = true;
            playerController.UnlockCursor();

            if (playerController.interactionPromptText != null)
            {
                playerController.interactionPromptText.text = "";
            }
        }
    }

    public void CloseInspection()
    {
        if (inspectPanel == null) return;

        inspectPanel.SetActive(false);
        isOpen = false;

        // Возвращаем Canvas обратно в иерархию префаба руки
        if (rootCanvas != null && originalParent != null)
        {
            rootCanvas.transform.SetParent(originalParent, false);
            rootCanvas.transform.localPosition = originalLocalPos;
            rootCanvas.transform.localRotation = originalLocalRot;
            rootCanvas.transform.localScale = originalLocalScale;
        }

        if (playerController != null)
        {
            playerController.isDrawingMode = false;
            playerController.LockCursor();
        }
    }

    private void OnDestroy()
    {
        // Если предмет в руке уничтожили (например, убрали слот или выбросили),
        // удаляем и отвязанный Canvas, чтобы не оставался в сцене
        if (rootCanvas != null && rootCanvas.transform.parent == null)
        {
            Destroy(rootCanvas.gameObject);
        }
    }

    private void FillPassportData()
    {
        if (PlayerData.Instance != null)
        {
            PlayerData.Instance.GeneratePassportDataIfNeeded();
        }

        PlayerData player = PlayerData.Instance;
        string fName = player != null ? player.firstName : "JOHN";
        string lName = player != null ? player.lastName : "CITIZEN";
        string sex = player != null ? player.sex : "M";
        string dob = player != null ? player.dateOfBirth : "01.01.1990";
        Sprite playerPortrait = player != null ? player.selectedPortrait : null;

        string passNum = player != null ? player.passportNumber : "AB0000000";
        string idNum = player != null ? player.idNumber : "0000000A000AA";
        string issueDate = player != null ? player.issueDate : "01.01.2005";
        string expiryDate = player != null ? player.expiryDate : "01.01.2015";

        if (typeText) typeText.text = "P";
        if (codeText) codeText.text = "BLR";
        if (passportNumberText) passportNumberText.text = passNum;
        if (surnameText) surnameText.text = lName;
        if (givenNamesText) givenNamesText.text = fName;
        if (nationalityText) nationalityText.text = "REPUBLIC OF BELARUS";
        if (dobText) dobText.text = dob;
        if (idNumberText) idNumberText.text = idNum;
        if (sexText) sexText.text = sex;
        if (pobText) pobText.text = "REPUBLIC OF BELARUS";
        if (issueDateText) issueDateText.text = issueDate;
        if (authorityText) authorityText.text = "MINISTRY OF INTERNAL AFFAIRS";
        if (expiryDateText) expiryDateText.text = expiryDate;

        if (photoImage && playerPortrait != null)
        {
            photoImage.sprite = playerPortrait;
        }
        else if (photoImage && defaultPlayerPhoto != null)
        {
            photoImage.sprite = defaultPlayerPhoto;
        }

        if (mrzText)
        {
            string mrzLine1 = $"P<BLR{lName.ToUpper()}<<{fName.ToUpper()}<<<<<<<<<<<<<<<<<<<<<<";
            string mrzLine2 = $"{passNum}0BLR{dob.Replace(".", "")}0{sex}{expiryDate.Replace(".", "")}0{idNum}<<<<<04";
            mrzText.text = $"{mrzLine1}\n{mrzLine2}";
        }
    }
}

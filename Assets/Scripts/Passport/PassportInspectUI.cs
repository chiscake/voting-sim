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
        playerController = FindAnyObjectByType<PlayerController>();
        if (inspectPanel != null)
            inspectPanel.SetActive(false);
    }

    private void Update()
    {
        if (!isOpen) return;

        if (playerController != null && playerController.closeAction != null)
        {
            if (playerController.closeAction.action.WasPressedThisFrame())
                CloseInspection();
        }
    }

    public void OpenInspection()
    {
        if (inspectPanel == null) return;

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
                playerController.interactionPromptText.text = "";
        }
    }

    public void CloseInspection()
    {
        if (inspectPanel == null) return;

        inspectPanel.SetActive(false);
        isOpen = false;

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
        if (rootCanvas != null && rootCanvas.transform.parent == null)
            Destroy(rootCanvas.gameObject);
    }

    private void FillPassportData()
    {
        PassportFields.Fill(
            typeText, codeText, passportNumberText, surnameText, givenNamesText,
            nationalityText, dobText, idNumberText, sexText, pobText,
            issueDateText, authorityText, expiryDateText, photoImage, mrzText,
            defaultPlayerPhoto);
    }
}

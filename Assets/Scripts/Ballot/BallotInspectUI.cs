using UnityEngine;

/// <summary>
/// Screen-space overlay inspection panel for the ballot held in hand.
/// Works the same way as <see cref="PassportInspectUI"/>: the overlay canvas lives inside
/// the former separate hand prefab of the ballot, the panel is disabled by default and is shown when the item is used.
/// </summary>
public class BallotInspectUI : MonoBehaviour
{
    [Header("UI Panel Container")]
    [SerializeField] private GameObject inspectPanel;

    [Header("Content")]
    [Tooltip("Filler that rebuilds the candidate rows inside the overlay panel on open.")]
    [SerializeField] private BallotFiller ballotFiller;

    private PlayerController playerController;
    private bool isOpen = false;

    private Canvas rootCanvas;
    private Transform originalParent;
    private Vector3 originalLocalPos;
    private Quaternion originalLocalRot;
    private Vector3 originalLocalScale;

    public bool IsOpen => isOpen;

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
        playerController = Object.FindFirstObjectByType<PlayerController>();
        if (inspectPanel != null)
        {
            inspectPanel.SetActive(false);
        }
    }

    private void Update()
    {
        if (!isOpen) return;

        // Предмет в руке уничтожили (выбросили/убрали из слота), пока панель была открыта:
        // закрываем её и удаляем отвязанный Canvas, чтобы он не остался в сцене.
        if (originalParent == null)
        {
            if (rootCanvas != null)
                Destroy(rootCanvas.gameObject);

            if (playerController != null)
            {
                playerController.isDrawingMode = false;
                playerController.LockCursor();
            }

            return;
        }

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
        if (inspectPanel == null || isOpen) return;

        if (playerController == null)
            playerController = Object.FindFirstObjectByType<PlayerController>();

        // Временно выносим Canvas в корень сцены и выравниваем масштаб,
        // чтобы рука не искажала форму интерфейса
        if (rootCanvas != null)
        {
            rootCanvas.transform.SetParent(null, false);
            rootCanvas.transform.localPosition = Vector3.zero;
            rootCanvas.transform.localRotation = Quaternion.identity;
            rootCanvas.transform.localScale = Vector3.one;
        }

        if (ballotFiller != null)
        {
            ballotFiller.Fill();
        }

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

        if (isOpen && playerController != null)
        {
            playerController.isDrawingMode = false;
            playerController.LockCursor();
        }
    }
}

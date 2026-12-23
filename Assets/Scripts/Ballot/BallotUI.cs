using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class BallotUI : MonoBehaviour
{
    [System.Serializable]
    public class BallotCandidateSlot
    {
        public GameObject rowRoot;          // Корневой объект строки кандидата (если кандидатов меньше, чем слотов, лишние скроются)
        public TextMeshProUGUI nameText;    // ФИО / название графы (например, "Против всех")
        public Button voteButton;           // Прозрачная кнопка поверх квадрата для отметки
        public Image checkmarkImage;        // Картинка галочки внутри квадрата
    }

    [Header("UI Panel Container")]
    [SerializeField] private GameObject ballotPanel;

    [Header("Candidate Slots (динамическое количество)")]
    [SerializeField] private List<BallotCandidateSlot> candidateSlots = new List<BallotCandidateSlot>();

    [Header("Settings")]
    [SerializeField] private float closeDelayAfterVote = 0.6f; // Небольшая пауза, чтобы игрок увидел поставленную галочку

    private PlayerController playerController;
    private bool isOpen = false;
    private bool isVotingMode = false;
    private Action onVoteCompletedCallback;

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
        if (ballotPanel != null)
        {
            ballotPanel.SetActive(false);
        }
    }

    private void Update()
    {
        if (!isOpen) return;

        if (playerController != null && playerController.closeAction != null)
        {
            if (playerController.closeAction.action.WasPressedThisFrame())
            {
                CloseBallot();
            }
        }
    }

    /// <summary>
    /// Открывает бюллетень только для осмотра (из рук игрока).
    /// </summary>
    public void OpenInspection()
    {
        isVotingMode = false;
        onVoteCompletedCallback = null;
        OpenInternal();
    }

    /// <summary>
    /// Открывает бюллетень для голосования (со стола в кабинке).
    /// </summary>
    public void OpenVoting(Action onVoteCompleted = null)
    {
        isVotingMode = true;
        onVoteCompletedCallback = onVoteCompleted;
        OpenInternal();
    }

    private void OpenInternal()
    {
        if (ballotPanel == null) return;

        if (rootCanvas != null)
        {
            rootCanvas.transform.SetParent(null, false);
            rootCanvas.transform.localPosition = Vector3.zero;
            rootCanvas.transform.localRotation = Quaternion.identity;
            rootCanvas.transform.localScale = Vector3.one;
        }

        RefreshBallotSlots();
        ballotPanel.SetActive(true);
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

    public void CloseBallot()
    {
        if (ballotPanel == null) return;

        CancelInvoke(nameof(FinishVotingAndClose));
        ballotPanel.SetActive(false);
        isOpen = false;
        isVotingMode = false;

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

    private void RefreshBallotSlots()
    {
        IReadOnlyList<CandidateData> candidates = System.Array.Empty<CandidateData>();
        if (ElectionSession.Instance != null)
        {
            ElectionSession.Instance.EnsureSelection();
            candidates = ElectionSession.Instance.SelectedCandidates;
        }

        string votedCandidateId = PlayerData.Instance != null
            ? PlayerData.Instance.votedCandidateId
            : string.Empty;
        bool alreadyVoted = !string.IsNullOrEmpty(votedCandidateId);

        for (int i = 0; i < candidateSlots.Count; i++)
        {
            BallotCandidateSlot slot = candidateSlots[i];
            if (slot == null) continue;

            // Скрываем лишние строки, если в текущей сессии кандидатов меньше, чем слотов в UI
            bool hasCandidate = i < candidates.Count;
            if (slot.rowRoot != null)
            {
                slot.rowRoot.SetActive(hasCandidate);
            }

            if (!hasCandidate) continue;

            CandidateData candidate = candidates[i];

            if (slot.nameText != null)
            {
                slot.nameText.text = candidate.DisplayName;
            }

            // Показываем галочку только у выбранного кандидата
            if (slot.checkmarkImage != null)
            {
                slot.checkmarkImage.enabled = alreadyVoted && candidate.Id == votedCandidateId;
            }

            if (slot.voteButton != null)
            {
                slot.voteButton.onClick.RemoveAllListeners();

                // Кнопки активны ТОЛЬКО в режиме голосования на столе и если голос ещё не отдан
                slot.voteButton.interactable = isVotingMode && !alreadyVoted;

                string capturedId = candidate.Id;
                slot.voteButton.onClick.AddListener(() => OnCandidateClicked(capturedId));
            }
        }
    }

    private void OnCandidateClicked(string candidateId)
    {
        if (!isVotingMode) return;

        if (PlayerData.Instance != null)
        {
            if (PlayerData.Instance.HasVotedOnBallot) return;
            PlayerData.Instance.SetVotedCandidate(candidateId);
        }

        // Сразу блокируем все кнопки и отрисовываем галочку
        RefreshBallotSlots();

        // Закрываем окно с небольшой задержкой, чтобы игрок увидел отметку
        Invoke(nameof(FinishVotingAndClose), closeDelayAfterVote);
    }

    private void FinishVotingAndClose()
    {
        Action callback = onVoteCompletedCallback;
        onVoteCompletedCallback = null;
        CloseBallot();
        callback?.Invoke();
    }

    private void OnDestroy()
    {
        if (rootCanvas != null && rootCanvas.transform.parent == null)
        {
            Destroy(rootCanvas.gameObject);
        }
    }
}

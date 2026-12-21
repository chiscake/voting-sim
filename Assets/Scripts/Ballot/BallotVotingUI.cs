using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// Screen Space Overlay voting UI opened when the ballot is placed on a booth table.
/// Reuses <see cref="BallotSlotView"/> rows filled by <see cref="BallotFiller"/>: clicking a row's
/// check button activates that row's picture, hides every check button and stores the candidate id
/// in <see cref="PlayerData"/>. Needs an EventSystem in the scene for pointer clicks.
/// </summary>
[DisallowMultipleComponent]
public class BallotVotingUI : MonoBehaviour
{
    public static BallotVotingUI Instance { get; private set; }

    [Header("UI References")]
    [Tooltip("Content root shown while the voting overlay is open (dim backdrop, board, rows, hints).")]
    [SerializeField] private GameObject ballotPanel;
    [SerializeField] private BallotFiller ballotFiller;
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private TMP_Text closeHintText;

    [Header("Texts")]
    [SerializeField] private string title = "ИЗБИРАТЕЛЬНЫЙ БЮЛЛЕТЕНЬ";
    [SerializeField] private string choosePromptText = "Поставьте отметку справа от выбранного кандидата";
    [SerializeField] private string votedPromptText = "Голос учтён";
    [SerializeField] private string alreadyVotedPromptText = "Вы уже проголосовали";
    [SerializeField] private string closeHint = "[ПКМ] Закрыть";

    [Header("Behaviour")]
    [Tooltip("Close automatically after a vote. Off by default: the marked ballot stays on screen until the close action.")]
    [SerializeField] private bool autoCloseAfterVote;
    [SerializeField] private float closeDelayAfterVote = 0.6f;

    private PlayerController _player;
    private BallotFiller _placedBallot;
    private bool _isOpen;
    private bool _voteLocked;

    public bool IsOpen => _isOpen;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;

        if (titleText != null) titleText.text = title;
        if (closeHintText != null) closeHintText.text = closeHint;
        if (ballotPanel != null) ballotPanel.SetActive(false);
    }

    private void Start()
    {
        _player = FindFirstObjectByType<PlayerController>();
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    private void Update()
    {
        if (!_isOpen)
            return;

        if (_player == null)
            _player = FindFirstObjectByType<PlayerController>();

        if (_player != null && _player.closeAction != null && _player.closeAction.action.WasPressedThisFrame())
            Close();
    }

    /// <summary>
    /// Opens the overlay on top of the placed world ballot (optional). Rows are rebuilt from the current
    /// <see cref="ElectionSession"/> selection; if the player has already voted, the clicked row is restored
    /// checked and every check button stays disabled.
    /// </summary>
    public void Open(BallotFiller placedBallot = null)
    {
        if (_isOpen)
            return;

        if (ballotPanel == null || ballotFiller == null)
        {
            Debug.LogError("[BallotVotingUI] ballotPanel / ballotFiller are not assigned.", this);
            return;
        }

        if (_player == null)
            _player = FindFirstObjectByType<PlayerController>();

        _placedBallot = placedBallot;
        CancelInvoke(nameof(Close));

        string votedCandidateId = PlayerData.Instance != null ? PlayerData.Instance.votedCandidateId : string.Empty;
        bool alreadyVoted = !string.IsNullOrEmpty(votedCandidateId);

        ballotFiller.Fill();
        IReadOnlyList<BallotSlotView> slots = ballotFiller.SpawnedSlots;
        if (slots.Count == 0)
            Debug.LogWarning("[BallotVotingUI] No candidate rows on the ballot; nothing to vote for.", this);

        for (int i = 0; i < slots.Count; i++)
        {
            BallotSlotView slot = slots[i];
            slot.Clicked -= HandleSlotClicked;
            slot.Clicked += HandleSlotClicked;
            slot.SetChecked(alreadyVoted && slot.CandidateId == votedCandidateId);
            slot.SetInteractionEnabled(!alreadyVoted);
        }

        _voteLocked = alreadyVoted;
        if (alreadyVoted)
            _placedBallot?.ApplyVotedCandidate(votedCandidateId);

        if (statusText != null)
            statusText.text = alreadyVoted ? alreadyVotedPromptText : choosePromptText;

        ballotPanel.SetActive(true);
        _isOpen = true;

        if (_player != null)
        {
            _player.isDrawingMode = true;
            _player.UnlockCursor();
            _player.SetCrosshairVisible(false);

            if (_player.interactionPromptText != null)
                _player.interactionPromptText.text = string.Empty;
            _player.InteractionKeyHint?.Clear();
        }
    }

    /// <summary>Closes the overlay and returns control to the first-person player.</summary>
    public void Close()
    {
        if (!_isOpen)
            return;

        CancelInvoke(nameof(Close));

        if (ballotPanel != null)
            ballotPanel.SetActive(false);

        _isOpen = false;
        _voteLocked = false;
        _placedBallot = null;

        if (_player != null)
        {
            _player.isDrawingMode = false;
            _player.LockCursor();
            _player.SetCrosshairVisible(true);
        }
    }

    private void HandleSlotClicked(BallotSlotView clickedSlot)
    {
        if (!_isOpen || _voteLocked || clickedSlot == null)
            return;

        string candidateId = clickedSlot.CandidateId;
        if (string.IsNullOrEmpty(candidateId))
            return;

        _voteLocked = true;

        if (PlayerData.Instance != null)
            PlayerData.Instance.SetVotedCandidate(candidateId);
        else
            Debug.LogWarning("[BallotVotingUI] PlayerData.Instance is missing; the vote was not stored.", this);

        IReadOnlyList<BallotSlotView> slots = ballotFiller.SpawnedSlots;
        for (int i = 0; i < slots.Count; i++)
        {
            BallotSlotView slot = slots[i];
            slot.Clicked -= HandleSlotClicked;
            slot.SetChecked(slot == clickedSlot);
            slot.SetInteractionEnabled(false);
        }

        _placedBallot?.ApplyVotedCandidate(candidateId);

        if (statusText != null)
            statusText.text = votedPromptText;

        if (autoCloseAfterVote)
            Invoke(nameof(Close), Mathf.Max(0f, closeDelayAfterVote));
    }
}

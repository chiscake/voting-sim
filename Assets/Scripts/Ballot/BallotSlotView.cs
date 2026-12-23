using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// One candidate row on the ballot canvas (BallotSlot prefab).
/// Filled at runtime by <see cref="BallotFiller"/>.
/// The optional check button stays disabled (inactive) on world-space ballots and is enabled only
/// by the Screen Space Overlay voting UI (<see cref="BallotVotingUI"/>).
/// </summary>
public class BallotSlotView : MonoBehaviour
{
    [Header("Row References")]
    [SerializeField] private TMP_Text nameText;
    [SerializeField] private TMP_Text descriptionText;
    [SerializeField] private Image checkmarkImage;
    [SerializeField] private Button checkButton;

    /// <summary>Id of the candidate currently shown in this row (empty when unbound).</summary>
    public string CandidateId { get; private set; } = string.Empty;

    /// <summary>Raised when the row's check button is clicked (only while it is active and interactable).</summary>
    public event Action<BallotSlotView> Clicked;

    private bool _clickHooked;

    private void Awake()
    {
        HookButton();
    }

    public void Bind(CandidateData candidate)
    {
        if (candidate == null)
        {
            Clear();
            return;
        }

        CandidateId = candidate.Id;

        if (nameText != null)
            nameText.text = candidate.DisplayName;
        if (descriptionText != null)
            descriptionText.text = candidate.Biography;

        SetChecked(false);
    }

    public void Clear()
    {
        CandidateId = string.Empty;

        if (nameText != null)
            nameText.text = string.Empty;
        if (descriptionText != null)
            descriptionText.text = string.Empty;

        SetChecked(false);
    }

    /// <summary>Shows or hides the check mark picture of this row.</summary>
    public void SetChecked(bool isChecked)
    {
        if (checkmarkImage == null)
            return;

        checkmarkImage.gameObject.SetActive(isChecked);
    }

    /// <summary>
    /// Shows or hides the row's check button. The prefab ships with the button disabled so the
    /// world-space ballot looks the same as before; only the overlay voting UI turns it on.
    /// </summary>
    public void SetInteractionEnabled(bool enabled)
    {
        if (checkButton == null)
            return;

        HookButton();
        checkButton.interactable = enabled;
        checkButton.gameObject.SetActive(enabled);
    }

    private void HookButton()
    {
        if (_clickHooked || checkButton == null)
            return;

        checkButton.onClick.AddListener(HandleButtonClicked);
        _clickHooked = true;
    }

    private void HandleButtonClicked()
    {
        Clicked?.Invoke(this);
    }
}

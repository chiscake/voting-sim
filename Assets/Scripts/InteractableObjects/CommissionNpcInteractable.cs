using UnityEngine;

/// <summary>
/// Commission member at the registration desk.
/// On Interact (E) the player hands over the passport, the member returns the passport and issues a ballot.
/// Place on the NPC root with a collider reachable by the interaction raycast.
/// </summary>
[DisallowMultipleComponent]
public class CommissionNpcInteractable : MonoBehaviour, IInteractable
{
    [Header("Items")]
    [SerializeField] private ItemData passportItem;
    [SerializeField] private ItemData ballotItem;

    [Header("Prompts")]
    [SerializeField] private string givePassportPromptText = "[E] Показать паспорт";
    [SerializeField] private string noFreeSlotPromptText = "Освободите место для бюллетеня";

    private PlayerController _player;
    private bool _ballotIssued;

    private PlayerController ResolvePlayer()
    {
        if (_player == null)
            _player = FindFirstObjectByType<PlayerController>();
        return _player;
    }

    private static bool PlayerHasVoted => PlayerData.Instance != null && PlayerData.Instance.HasVotedOnBallot;

    public string GetInteractPrompt()
    {
        if (_ballotIssued || PlayerHasVoted)
            return string.Empty;

        PlayerController player = ResolvePlayer();
        PlayerInventoryHandler inventory = player != null ? player.InventoryHandler : null;
        if (inventory == null || passportItem == null || ballotItem == null)
            return string.Empty;

        if (!inventory.HasItem(passportItem))
            return string.Empty;

        // The passport comes back and the ballot is added on top, so one inventory slot must stay free.
        return inventory.HasFreeSlot ? givePassportPromptText : noFreeSlotPromptText;
    }

    public void Interact(PlayerController player)
    {
        if (player == null || _ballotIssued || PlayerHasVoted)
            return;

        PlayerInventoryHandler inventory = player.InventoryHandler;
        if (inventory == null || passportItem == null || ballotItem == null)
            return;

        if (!inventory.HasItem(passportItem) || !inventory.HasFreeSlot)
            return;

        // Player gives the passport away, the member returns it and hands out the ballot.
        if (!inventory.TryRemoveItem(passportItem))
            return;

        if (!inventory.TryAddItem(passportItem))
        {
            Debug.LogWarning("[CommissionNpcInteractable] Could not return the passport to the inventory.", this);
            return;
        }

        if (!inventory.TryAddItem(ballotItem))
        {
            Debug.LogWarning("[CommissionNpcInteractable] Could not issue the ballot: inventory is full.", this);
            return;
        }

        _ballotIssued = true;

        if (player.interactionPromptText != null)
            player.interactionPromptText.text = string.Empty;
        player.InteractionKeyHint?.Clear();
    }
}

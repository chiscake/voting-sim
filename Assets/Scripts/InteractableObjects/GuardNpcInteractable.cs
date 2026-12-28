using UnityEngine;

/// <summary>
/// Security guard by the prize table with pryaniks.
/// After the player has dropped the ballot into the ballot box, interacting with E
/// hands out one pryanik (added to the inventory). Only one pryanik is given per session.
/// Place on the NPC root with a collider reachable by the interaction raycast.
/// </summary>
[DisallowMultipleComponent]
public class GuardNpcInteractable : MonoBehaviour, IInteractable
{
    [Header("Reward")]
    [SerializeField] private ItemData pryanikItem;

    [Header("Prompts")]
    [SerializeField] private string givePryanikPromptText = "[E] Получить пряник";

    private static ElectionSession Session => ElectionSession.Instance;

    private static bool IsBallotCastInUrn => Session != null && Session.IsBallotCastInUrn;

    private static bool IsPryanikClaimed => Session != null && Session.IsPryanikRewardClaimed;

    private PlayerController ResolvePlayer()
    {
        return Object.FindAnyObjectByType<PlayerController>();
    }

    public string GetInteractPrompt()
    {
        if (pryanikItem == null || !IsBallotCastInUrn || IsPryanikClaimed)
            return string.Empty;

        PlayerController player = ResolvePlayer();
        PlayerInventoryHandler inventory = player != null ? player.InventoryHandler : null;
        if (inventory == null || !inventory.HasFreeSlot)
            return string.Empty;

        return givePryanikPromptText;
    }

    public void Interact(PlayerController player)
    {
        if (player == null || pryanikItem == null || !IsBallotCastInUrn || IsPryanikClaimed)
            return;

        PlayerInventoryHandler inventory = player.InventoryHandler;
        if (inventory == null || !inventory.HasFreeSlot)
            return;

        if (!inventory.TryAddItem(pryanikItem))
            return;

        if (Session != null)
            Session.MarkPryanikRewardClaimed();

        if (player.interactionPromptText != null)
            player.interactionPromptText.text = string.Empty;
        player.InteractionKeyHint?.Clear();
    }
}

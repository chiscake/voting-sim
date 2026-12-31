using UnityEngine;

/// <summary>
/// Single place that answers "what player input is allowed right now?" while a dialogue is active.
/// Reads <see cref="DialogueService"/> state so <see cref="PlayerController"/> and UI do not
/// scatter dialogue checks across handlers.
/// </summary>
public static class PlayerFocusGate
{
    private static PlayerController cachedPlayer;

    /// <summary>Registers the scene player so gate checks avoid repeated scene searches.</summary>
    public static void SetPlayer(PlayerController player)
    {
        cachedPlayer = player;
    }

    /// <summary>Clears the cached player on destroy so the next scene resolves its own player.</summary>
    public static void ClearPlayer(PlayerController player)
    {
        if (cachedPlayer == player)
            cachedPlayer = null;
    }

    /// <summary>Current scene player, or null when the scene has none.</summary>
    public static PlayerController ResolvePlayer()
    {
        if (cachedPlayer != null)
            return cachedPlayer;

        cachedPlayer = Object.FindAnyObjectByType<PlayerController>();
        return cachedPlayer;
    }

    public static bool DialogueActive => DialogueService.Instance != null && DialogueService.Instance.IsActive;

    public static bool IsBlockingDialogue => DialogueService.Instance != null && DialogueService.Instance.IsBlocking;

    // Includes the frame the dialogue ended in, so the closing Space / LMB does not leak into gameplay.
    private static bool BlockingThisFrame =>
        DialogueService.Instance != null &&
        (DialogueService.Instance.IsBlocking || DialogueService.Instance.LastBlockingEndFrame == Time.frameCount);

    /// <summary>Blocking dialogue owns movement, sit/jump and stand-up input.</summary>
    public static bool BlocksGameplayLocomotion => BlockingThisFrame;

    /// <summary>Only FullLock takes look away; SeatedConversation lets the player look around while seated.</summary>
    public static bool BlocksLook =>
        IsBlockingDialogue &&
        DialogueService.Instance.ActiveInputPreset != DialogueInputPreset.SeatedConversation;

    /// <summary>Blocking dialogue suppresses E/F interaction and inventory hotkeys.</summary>
    public static bool BlocksInteractAndInventory => BlockingThisFrame;

    /// <summary>Any active dialogue blocks opening the phone BrowserFeed (B and pause menu path).</summary>
    public static bool BlocksPhoneBrowser => DialogueActive;

    /// <summary>
    /// Blocking dialogue advance (LMB / Space) is off while the pause phone is open
    /// (timeScale = 0) or while another modal lock such as ballot drawing is active.
    /// </summary>
    public static bool AllowsDialogueAdvance
    {
        get
        {
            if (!IsBlockingDialogue)
                return false;

            PlayerController player = ResolvePlayer();
            if (player == null)
                return true;

            return !player.isPaused && !player.isDrawingMode;
        }
    }
}

using System.Collections;
using UnityEngine;

/// <summary>
/// Commission member at the registration desk.
/// While the player holds the passport in hand (selected hotbar slot), pressing E hands it over;
/// after a short delay the member places the returned passport and the issued ballot on the desk
/// in front of the player.
/// Place on the NPC root with a collider reachable by the interaction raycast.
/// </summary>
[DisallowMultipleComponent]
public class CommissionNpcInteractable : MonoBehaviour, IInteractable, IQuestInteractionGate
{
    [Header("Items")]
    [SerializeField] private ItemData passportItem;
    [SerializeField] private ItemData ballotItem;

    [Header("Handover")]
    [Tooltip("Point on the desk where the returned passport is placed.")]
    [SerializeField] private Transform passportSpawnPoint;
    [Tooltip("Point on the desk where the issued ballot is placed.")]
    [SerializeField] private Transform ballotSpawnPoint;
    [Tooltip("Delay in seconds between taking the passport and placing the items on the desk.")]
    [SerializeField] private float handoverDelay = 1.5f;

    [Header("Dialogue")]
    [Tooltip("Blocking dialogue played before the passport is taken. Empty = hand over at once.")]
    [SerializeField] private DialogueDefinition registrationDialogue;

    [Header("Prompts")]
    [SerializeField] private string givePassportPromptText = "[E] Отдать паспорт";

    [Header("Quest Guide")]
    [Tooltip("Quest step for picking up the returned passport. 0 disables the target.")]
    [SerializeField, Min(0)] private int passportQuestId = 6;
    [Tooltip("Quest step for picking up the issued ballot. 0 disables the target.")]
    [SerializeField, Min(0)] private int ballotQuestId = 5;
    [Tooltip("Local offset of the navigation line end point from a spawned item.")]
    [SerializeField] private Vector3 questNavigationPointOffset = new Vector3(0f, 0.1f, 0f);

    private PlayerController _player;
    private bool _handoverStarted;
    private bool _handoverFinished;
    private bool _talking;
    private bool _dialogueDone;

    private PlayerController ResolvePlayer()
    {
        if (_player == null)
            _player = Object.FindAnyObjectByType<PlayerController>();
        return _player;
    }

    private static bool PlayerHasVoted => PlayerData.Instance != null && PlayerData.Instance.HasVotedOnBallot;

    // The "hand over passport" quest step must not complete while the member is still talking.
    public bool CanCompleteQuestInteraction(QuestInteractionTrigger trigger) =>
        registrationDialogue == null || _dialogueDone;

    public string GetInteractPrompt()
    {
        if (_talking || _handoverStarted || _handoverFinished || PlayerHasVoted)
            return string.Empty;

        PlayerController player = ResolvePlayer();
        PlayerInventoryHandler inventory = player != null ? player.InventoryHandler : null;
        if (inventory == null || passportItem == null || ballotItem == null)
            return string.Empty;

        // The passport must be held in hand (selected hotbar slot), not just carried in the inventory.
        if (inventory.GetSelectedItemData() != passportItem)
            return string.Empty;

        return givePassportPromptText;
    }

    public void Interact(PlayerController player)
    {
        if (player == null || _talking || _handoverStarted || _handoverFinished || PlayerHasVoted)
            return;

        PlayerInventoryHandler inventory = player.InventoryHandler;
        if (inventory == null || passportItem == null || ballotItem == null)
            return;

        if (inventory.GetSelectedItemData() != passportItem)
            return;

        if (registrationDialogue != null && !_dialogueDone)
        {
            StartCoroutine(TalkThenHandOver(player));
            return;
        }

        // The player gives the passport away; the member returns it and issues the ballot after a short delay.
        if (!inventory.TryRemoveItem(passportItem))
            return;

        _handoverStarted = true;

        if (player.interactionPromptText != null)
            player.interactionPromptText.text = string.Empty;
        player.InteractionKeyHint?.Clear();

        StartCoroutine(HandoverRoutine(player));
    }

    private IEnumerator TalkThenHandOver(PlayerController player)
    {
        _talking = true;
        DialoguePlayHandle handle = DialogueService.Ensure().Play(registrationDialogue);
        yield return handle;
        _talking = false;

        // Cancelled (e.g. paused or scene change): the next E starts the dialogue again.
        if (handle.WasCancelled)
            yield break;

        _dialogueDone = true;

        QuestTarget questTarget = GetComponentInParent<QuestTarget>();
        if (questTarget != null && questTarget.ShouldCompleteOn(QuestInteractionTrigger.Primary))
            QuestGuideManager.NotifyTargetInteraction(questTarget.QuestId);

        Interact(player);
    }

    private void OnDisable()
    {
        _talking = false;
    }

    private IEnumerator HandoverRoutine(PlayerController player)
    {
        if (handoverDelay > 0f)
            yield return new WaitForSeconds(handoverDelay);

        PlaceWorldItem(passportItem, passportSpawnPoint, 1f, "Passport_OnDesk");

        // Do not issue a second ballot if the player already carries one (e.g. picked up elsewhere).
        PlayerInventoryHandler inventory = player != null ? player.InventoryHandler : null;
        bool playerAlreadyHasBallot = inventory != null && inventory.HasItem(ballotItem);
        if (!playerAlreadyHasBallot)
            PlaceWorldItem(ballotItem, ballotSpawnPoint, 1f, "Ballot_OnDesk");

        _handoverFinished = true;
    }

    private void PlaceWorldItem(ItemData item, Transform point, float scale, string objectName)
    {
        if (item == null || item.itemPrefab == null)
        {
            Debug.LogWarning("[CommissionNpcInteractable] Missing world prefab for " + (item != null ? item.name : "null") + ".", this);
            return;
        }

        Vector3 position = point != null
            ? point.position
            : transform.position + transform.forward * 0.55f + Vector3.up * 0.75f;
        Quaternion rotation = point != null ? point.rotation : transform.rotation;

        GameObject spawned = Instantiate(item.itemPrefab, position, rotation);
        spawned.name = objectName;

        if (!Mathf.Approximately(scale, 1f))
            spawned.transform.localScale = Vector3.one * scale;

        // The items are placed on the desk and must stay there until the player picks them up.
        Rigidbody body = spawned.GetComponent<Rigidbody>();
        if (body != null)
        {
            body.isKinematic = true;
            body.useGravity = false;
        }

        int questId = objectName == "Passport_OnDesk"
            ? passportQuestId
            : objectName == "Ballot_OnDesk" ? ballotQuestId : 0;
        if (questId > 0)
            AttachQuestTarget(spawned, questId);
    }

    private void AttachQuestTarget(GameObject spawned, int questId)
    {
        bool wasActive = spawned.activeSelf;
        if (wasActive)
            spawned.SetActive(false);

        try
        {
            QuestTarget target = spawned.AddComponent<QuestTarget>();

            Transform navigation = new GameObject("Navigation Point").transform;
            navigation.SetParent(spawned.transform, false);
            navigation.localPosition = questNavigationPointOffset;
            navigation.localRotation = Quaternion.identity;

            target.ConfigureRuntime(questId, QuestInteractionTrigger.Pickup, navigation);
        }
        finally
        {
            if (wasActive)
                spawned.SetActive(true);
        }
    }
}

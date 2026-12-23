using UnityEngine;

/// <summary>
/// Voting booth table. On Interact (E) with the held ballot the ballot is placed on the table
/// (world-space <see cref="BallotFiller"/> prop) and the Screen Space Overlay voting UI opens.
/// Lives on the Booth prefab root so every booth instance supports the hand-off.
/// </summary>
[DisallowMultipleComponent]
public class BallotBoothInteractable : MonoBehaviour, IInteractable
{
    [Header("Items")]
    [SerializeField] private ItemData ballotItem;

    [Header("Placed Ballot")]
    [Tooltip("World Ballot prefab (BallotFiller on the root) instantiated on the booth table when placed.")]
    [SerializeField] private BallotFiller placedBallotPrefab;
    [Tooltip("Ballot position in booth-local space. The table top sits at about y = 1.01.")]
    [SerializeField] private Vector3 ballotLocalPosition = new Vector3(0f, 1.012f, -0.25f);
    [Tooltip("Ballot rotation in booth-local space; 180 around Y makes the paper face the voter at the booth opening.")]
    [SerializeField] private Vector3 ballotLocalEulerAngles = new Vector3(0f, 180f, 0f);
    [SerializeField] private float placedBallotScale = 0.32f;

    [Header("Prompts")]
    [SerializeField] private string placePromptText = "[E] Положить бюллетень на стол";
    [Tooltip("Shown when the ballot is in the inventory but not in the selected (held) slot. Empty hides the prompt.")]
    [SerializeField] private string takeInHandPromptText = "";

    private PlayerController _player;

    private PlayerController ResolvePlayer()
    {
        if (_player == null)
            _player = FindFirstObjectByType<PlayerController>();
        return _player;
    }

    private static bool PlayerHasVoted => PlayerData.Instance != null && PlayerData.Instance.HasVotedOnBallot;

    public string GetInteractPrompt()
    {
        if (PlayerHasVoted || ballotItem == null)
            return string.Empty;

        PlayerController player = ResolvePlayer();
        PlayerInventoryHandler inventory = player != null ? player.InventoryHandler : null;
        if (inventory == null)
            return string.Empty;

        if (inventory.GetSelectedItemData() == ballotItem)
            return placePromptText;

        if (inventory.HasItem(ballotItem) && !string.IsNullOrEmpty(takeInHandPromptText))
            return takeInHandPromptText;

        return string.Empty;
    }

    public void Interact(PlayerController player)
    {
        if (player == null || ballotItem == null || PlayerHasVoted)
            return;

        PlayerInventoryHandler inventory = player.InventoryHandler;
        if (inventory == null || inventory.GetSelectedItemData() != ballotItem)
            return;

        BallotVotingUI votingUI = BallotVotingUI.Instance;
        if (votingUI == null)
        {
            Debug.LogError("[BallotBoothInteractable] No BallotVotingUI in the scene; cannot open the ballot.", this);
            return;
        }

        if (!inventory.TryRemoveItem(ballotItem))
            return;

        BallotFiller placedBallot = SpawnPlacedBallot();
        votingUI.Open(placedBallot);

        if (player.interactionPromptText != null)
            player.interactionPromptText.text = string.Empty;
        player.InteractionKeyHint?.Clear();
    }

    private BallotFiller SpawnPlacedBallot()
    {
        if (placedBallotPrefab == null)
            return null;

        Vector3 worldPosition = transform.TransformPoint(ballotLocalPosition);
        Quaternion worldRotation = transform.rotation * Quaternion.Euler(ballotLocalEulerAngles);

        BallotFiller ballot = Instantiate(placedBallotPrefab, worldPosition, worldRotation);
        ballot.gameObject.name = "Ballot_OnTable";
        ballot.transform.localScale = Vector3.one * placedBallotScale;

        // The placed ballot is a cast paper on the table: it must not fall, be pushed or be picked up again.
        Rigidbody body = ballot.GetComponent<Rigidbody>();
        if (body != null)
        {
            body.isKinematic = true;
            body.useGravity = false;
        }

        Collider[] colliders = ballot.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
            colliders[i].enabled = false;

        WorldItem worldItem = ballot.GetComponent<WorldItem>();
        if (worldItem != null)
            worldItem.enabled = false;

        // Fill now so the placed paper matches the overlay; BallotFiller skips its own Start fill.
        ballot.Fill();
        return ballot;
    }
}

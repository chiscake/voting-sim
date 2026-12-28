using System.Collections;
using UnityEngine;

/// <summary>
/// Ballot box (urn) interaction.
/// With the ballot held in hand, pressing E removes the ballot from the player's inventory and
/// spawns the world A4 ballot (with the marks saved in <see cref="ElectionSession"/>) vertically,
/// centered above the lid slot. The sheet then slides straight down through the slot until it is
/// fully inside the box; afterwards its colliders and gravity are enabled so it falls to the bottom.
/// The cast ballot cannot be picked up again, and the cast is recorded in
/// <see cref="ElectionSession.MarkBallotCastInUrn"/>.
/// </summary>
[DisallowMultipleComponent]
public class BallotBoxInteractable : MonoBehaviour, IInteractable, IQuestInteractionGate
{
    [Header("Items")]
    [SerializeField] private ItemData ballotItem;
    [Tooltip("World Ballot prefab (native real-world A4: 210 x 297 mm, root scale 1).")]
    [SerializeField] private GameObject worldBallotPrefab;

    [Header("Slot Geometry (ballot box local space)")]
    [Tooltip("Center of the lid slot in local XZ.")]
    [SerializeField] private Vector2 slotCenterXZ = Vector2.zero;
    [Tooltip("Height of the top face of the lid.")]
    [SerializeField] private float lidTopY = 0.865f;
    [Tooltip("Gap between the lid top and the bottom edge of the ballot before it slides in.")]
    [SerializeField] private float startGap = 0.01f;
    [Tooltip("Extra distance the ballot travels past its own height, so its top edge ends below the lid.")]
    [SerializeField] private float extraDepth = 0.05f;
    [Tooltip("Duration (seconds) of the slide-in animation.")]
    [SerializeField] private float insertDuration = 0.7f;

    [Header("Prompts")]
    [SerializeField] private string castPromptText = "[E] Опустить бюллетень в урну";
    [SerializeField] private string takeInHandPromptText = "Возьмите бюллетень в руку";

    private const float BallotWidth = 0.210f;
    private const float BallotHeight = 0.297f;

    private bool _isInserting;

    private PlayerController ResolvePlayer()
    {
        return FindAnyObjectByType<PlayerController>();
    }

    public string GetInteractPrompt()
    {
        if (ballotItem == null)
            return string.Empty;

        PlayerController player = ResolvePlayer();
        PlayerInventoryHandler inventory = player != null ? player.InventoryHandler : null;
        if (inventory == null)
            return string.Empty;

        if (inventory.GetSelectedItemData() == ballotItem)
            return _isInserting ? string.Empty : castPromptText;

        if (inventory.HasItem(ballotItem) && !string.IsNullOrEmpty(takeInHandPromptText))
            return takeInHandPromptText;

        return string.Empty;
    }

    public bool CanCompleteQuestInteraction(QuestInteractionTrigger trigger)
    {
        if (trigger != QuestInteractionTrigger.Primary || _isInserting || ballotItem == null)
            return false;

        PlayerController player = ResolvePlayer();
        PlayerInventoryHandler inventory = player != null ? player.InventoryHandler : null;
        return inventory != null && inventory.GetSelectedItemData() == ballotItem;
    }

    public void Interact(PlayerController player)
    {
        if (_isInserting || player == null || ballotItem == null)
            return;

        PlayerInventoryHandler inventory = player.InventoryHandler;
        if (inventory == null || inventory.GetSelectedItemData() != ballotItem)
            return;

        GameObject prefab = worldBallotPrefab != null ? worldBallotPrefab : ballotItem.itemPrefab;
        if (prefab == null)
        {
            Debug.LogError("[BallotBoxInteractable] World ballot prefab is missing.", this);
            return;
        }

        if (!inventory.TryRemoveItem(ballotItem))
            return;

        GameObject ballot = SpawnCastBallot(prefab);
        RecordCast();
        StartCoroutine(InsertRoutine(ballot));
    }

    private GameObject SpawnCastBallot(GameObject prefab)
    {
        // Ballot local axes: X = width (0.210), Y = thickness, Z = height (0.297).
        // Stand it upright (local Z -> box up) with its width along the slot, which runs along local Z
        // (local X -> box forward). LookRotation(forward, upwards) maps local Z and local Y.
        Quaternion localRot = Quaternion.LookRotation(Vector3.up, Vector3.right);
        Vector3 localPos = new Vector3(slotCenterXZ.x, lidTopY + startGap + BallotHeight * 0.5f, slotCenterXZ.y);

        GameObject ballot = Instantiate(prefab, transform.TransformPoint(localPos), transform.rotation * localRot);
        ballot.name = "Ballot_InBallotBox";
        ballot.transform.localScale = Vector3.one;

        // The cast ballot stays in the box: it can no longer be picked up or highlighted.
        WorldItem worldItem = ballot.GetComponent<WorldItem>();
        if (worldItem != null)
        {
            worldItem.enabled = false;
            Destroy(worldItem);
        }

        Outline outline = ballot.GetComponent<Outline>();
        if (outline != null)
            outline.enabled = false;

        BallotSheetView sheetView = ballot.GetComponent<BallotSheetView>();
        if (sheetView == null)
            sheetView = ballot.AddComponent<BallotSheetView>();
        sheetView.BindAndRefresh();
        sheetView.SetInteractive(false);

        SetCollidersEnabled(ballot, false);

        Rigidbody body = ballot.GetComponent<Rigidbody>();
        if (body == null)
            body = ballot.AddComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;

        return ballot;
    }

    private void RecordCast()
    {
        ElectionSession session = ElectionSession.Instance;
        if (session == null)
        {
            Debug.LogWarning("[BallotBoxInteractable] ElectionSession is missing; ballot cast is not recorded.", this);
            return;
        }

        session.MarkBallotCastInUrn();
    }

    private IEnumerator InsertRoutine(GameObject ballot)
    {
        _isInserting = true;

        if (ballot != null)
        {
            Vector3 start = ballot.transform.position;
            float distance = BallotHeight + Mathf.Max(0f, extraDepth);
            Vector3 end = start - transform.up * distance;
            float duration = Mathf.Max(0.01f, insertDuration);

            float t = 0f;
            while (t < duration && ballot != null)
            {
                t += Time.deltaTime;
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / duration));
                ballot.transform.position = Vector3.Lerp(start, end, k);
                yield return null;
            }

            if (ballot != null)
            {
                ballot.transform.position = end;
                SetCollidersEnabled(ballot, true);
                // Keep the checkbox click colliders off: the cast ballot is not interactive.
                BallotSheetView sheetView = ballot.GetComponent<BallotSheetView>();
                if (sheetView != null)
                    sheetView.SetInteractive(false);

                Rigidbody body = ballot.GetComponent<Rigidbody>();
                if (body != null)
                {
                    body.isKinematic = false;
                    body.useGravity = true;
                    // The 1 mm sheet would tunnel through the one-sided pile mesh with discrete detection.
                    body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                    body.WakeUp();
                }
            }
        }

        _isInserting = false;
    }

    private static void SetCollidersEnabled(GameObject ballot, bool enabled)
    {
        Collider[] colliders = ballot.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
            colliders[i].enabled = enabled;
    }
}


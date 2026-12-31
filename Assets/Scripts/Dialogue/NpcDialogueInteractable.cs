using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// General-purpose talkable NPC component.
/// Picks the first matching conditional variant, otherwise falls back to
/// <see cref="firstMeetingDialogue"/> or <see cref="repeatDialogue"/>.
/// Tracks "already talked" state in <see cref="DialogueService"/> so it survives scene changes
/// and resets on <see cref="ElectionSession.NewGameStarted"/>.
/// </summary>
[DisallowMultipleComponent]
public class NpcDialogueInteractable : MonoBehaviour, IInteractable
{
    [Serializable]
    public class ConditionalDialogueVariant
    {
        public DialogueCondition condition = new DialogueCondition();
        public DialogueDefinition dialogue;
    }

    [Header("Identity")]
    [Tooltip("Playthrough-unique NPC key for first/repeat tracking. Empty = '<Scene>/<GameObject>'.")]
    [SerializeField] private string npcId = string.Empty;

    [Header("Prompts")]
    [SerializeField] private string interactPrompt = "[E] Поговорить";

    [Header("Dialogues")]
    [Tooltip("Checked top-to-bottom before first/repeat fallback; first matching variant wins.")]
    [SerializeField] private List<ConditionalDialogueVariant> conditionalVariants = new List<ConditionalDialogueVariant>();

    [Tooltip("Played on the first conversation when no conditional variant matches.")]
    [SerializeField] private DialogueDefinition firstMeetingDialogue;

    [Tooltip("Played on subsequent conversations when no conditional variant matches. Empty = replay firstMeetingDialogue.")]
    [SerializeField] private DialogueDefinition repeatDialogue;

    [Header("Facing")]
    [Tooltip("Smoothly rotates the NPC horizontally toward the player during the conversation.")]
    [SerializeField] private bool turnToPlayer = true;

    [Tooltip("Optional transform to rotate (defaults to this transform).")]
    [SerializeField] private Transform turnTarget;

    [SerializeField, Min(1f)]
    private float turnSpeedDegreesPerSecond = 360f;

    [Tooltip("When enabled, returns the NPC to its pre-dialogue rotation after talking.")]
    [SerializeField] private bool restoreRotationAfterDialogue;

    private bool _talking;
    private Coroutine _talkCoroutine;
    private Coroutine _turnCoroutine;

    public bool HasTalkedBefore => DialogueService.HasTalkedToNpcStatic(ResolveNpcKey());

    public string GetInteractPrompt()
    {
        if (_talking || PlayerFocusGate.IsBlockingDialogue)
            return string.Empty;

        DialogueDefinition dialogue = ResolveDialogue();
        if (dialogue == null)
            return string.Empty;

        return interactPrompt;
    }

    public void Interact(PlayerController player)
    {
        if (player == null || _talking || PlayerFocusGate.IsBlockingDialogue)
            return;

        DialogueDefinition dialogue = ResolveDialogue();
        if (dialogue == null)
            return;

        if (player.interactionPromptText != null)
            player.interactionPromptText.text = string.Empty;
        player.InteractionKeyHint?.Clear();

        if (dialogue.blockMode == DialogueBlockMode.NonBlocking)
        {
            DialogueService service = DialogueService.Ensure();
            service.PlayNonBlocking(dialogue);
            service.MarkTalkedToNpc(ResolveNpcKey());
            return;
        }

        _talkCoroutine = StartCoroutine(TalkRoutine(player, dialogue));
    }

    /// <summary>Selects the dialogue to play right now based on conditions and first/repeat state.</summary>
    public DialogueDefinition ResolveDialogue()
    {
        if (conditionalVariants != null)
        {
            for (int i = 0; i < conditionalVariants.Count; i++)
            {
                ConditionalDialogueVariant variant = conditionalVariants[i];
                if (variant == null || variant.dialogue == null)
                    continue;
                if (variant.condition == null || variant.condition.IsSatisfied())
                    return variant.dialogue;
            }
        }

        if (!HasTalkedBefore && firstMeetingDialogue != null)
            return firstMeetingDialogue;

        return repeatDialogue != null ? repeatDialogue : firstMeetingDialogue;
    }

    private IEnumerator TalkRoutine(PlayerController player, DialogueDefinition dialogue)
    {
        _talking = true;
        Transform target = turnTarget != null ? turnTarget : transform;
        Quaternion originalRotation = target.rotation;

        if (turnToPlayer && player != null)
            StartTurn(target, player.transform);

        DialoguePlayHandle handle = DialogueService.Ensure().Play(dialogue);
        yield return handle;

        StopTurn();
        if (turnToPlayer && restoreRotationAfterDialogue && target != null)
            _turnCoroutine = StartCoroutine(RotateToRoutine(target, originalRotation));

        _talking = false;
        _talkCoroutine = null;

        if (!handle.WasCancelled)
            DialogueService.Ensure().MarkTalkedToNpc(ResolveNpcKey());
    }

    private void StartTurn(Transform target, Transform lookAt)
    {
        StopTurn();
        _turnCoroutine = StartCoroutine(TurnTowardRoutine(target, lookAt));
    }

    private void StopTurn()
    {
        if (_turnCoroutine != null)
        {
            StopCoroutine(_turnCoroutine);
            _turnCoroutine = null;
        }
    }

    private IEnumerator TurnTowardRoutine(Transform target, Transform lookAt)
    {
        while (_talking && target != null && lookAt != null)
        {
            Vector3 direction = lookAt.position - target.position;
            direction.y = 0f;
            if (direction.sqrMagnitude > 0.0001f)
            {
                Quaternion desired = Quaternion.LookRotation(direction.normalized, Vector3.up);
                target.rotation = Quaternion.RotateTowards(
                    target.rotation,
                    desired,
                    turnSpeedDegreesPerSecond * Time.deltaTime);
            }
            yield return null;
        }

        _turnCoroutine = null;
    }

    private IEnumerator RotateToRoutine(Transform target, Quaternion desired)
    {
        while (target != null && Quaternion.Angle(target.rotation, desired) > 0.25f)
        {
            target.rotation = Quaternion.RotateTowards(
                target.rotation,
                desired,
                turnSpeedDegreesPerSecond * Time.deltaTime);
            yield return null;
        }

        if (target != null)
            target.rotation = desired;
        _turnCoroutine = null;
    }

    private void OnDisable()
    {
        if (_talkCoroutine != null)
        {
            StopCoroutine(_talkCoroutine);
            _talkCoroutine = null;
        }

        StopTurn();
        _talking = false;
    }

    private string ResolveNpcKey()
    {
        if (!string.IsNullOrWhiteSpace(npcId))
            return npcId.Trim();
        return gameObject.scene.name + "/" + gameObject.name;
    }
}

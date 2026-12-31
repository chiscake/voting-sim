using UnityEngine;

/// <summary>
/// One-shot non-blocking line when the player walks into a box volume. Uses a position test instead
/// of a trigger collider, so the volume never intercepts the interaction raycast.
/// Spawning inside the box does not play the bark; the player has to leave and enter again.
/// </summary>
public class DialogueBarkTrigger : MonoBehaviour
{
    // Lets the player be moved to its spawn point before "inside" is sampled.
    private const float ArmDelay = 0.5f;

    [SerializeField] private DialogueDefinition dialogue;
    [Tooltip("Playthrough-unique key; empty = dialogue id.")]
    [SerializeField] private string barkId;
    [SerializeField] private ElectionPhase phase = ElectionPhase.Any;
    [Tooltip("Optional story condition (phase, flags, completed dialogues) in addition to the phase field above.")]
    [SerializeField] private DialogueCondition condition = new DialogueCondition();
    [SerializeField] private Vector3 size = new Vector3(4f, 3f, 4f);

    private float _armTime;
    private bool _armed;
    private bool _wasInside;

    private void OnEnable()
    {
        _armed = false;
        _armTime = Time.time + ArmDelay;
    }

    private void Update()
    {
        if (Time.time < _armTime)
            return;

        PlayerController player = PlayerFocusGate.ResolvePlayer();
        if (player == null)
            return;

        bool inside = Contains(player.transform.position);
        bool entered = _armed && inside && !_wasInside;
        _armed = true;
        _wasInside = inside;

        if (entered &&
            ElectionPhaseUtility.IsSatisfied(phase) &&
            (condition == null || condition.IsSatisfied()))
        {
            DialogueService.Ensure().TryPlayBark(dialogue, barkId);
        }
    }

    private bool Contains(Vector3 worldPosition)
    {
        Vector3 local = transform.InverseTransformPoint(worldPosition);
        return Mathf.Abs(local.x) <= size.x * 0.5f &&
               Mathf.Abs(local.y) <= size.y * 0.5f &&
               Mathf.Abs(local.z) <= size.z * 0.5f;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireCube(Vector3.zero, size);
    }
}

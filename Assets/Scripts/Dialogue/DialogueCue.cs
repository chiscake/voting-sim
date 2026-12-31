using UnityEngine;

/// <summary>
/// Authored line-show cue asset. Referenced by <see cref="DialogueLine.cuesOnShow"/> and
/// matched in scenes by <see cref="DialogueCueListener"/> without relying on line indices.
/// </summary>
[CreateAssetMenu(fileName = "Cue_", menuName = "Voting Sim/Dialogue/Dialogue Cue", order = 23)]
public class DialogueCue : ScriptableObject
{
    [TextArea(1, 3)]
    [Tooltip("Author notes describing what scene listeners should do when this cue fires.")]
    public string description = string.Empty;
}

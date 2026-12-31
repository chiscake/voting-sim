using UnityEngine;

/// <summary>
/// Story flag asset used by <see cref="DialogueCondition"/>, <see cref="DialogueLine"/>
/// and gameplay scripts. Identity is the asset reference itself; runtime values live in
/// <see cref="DialogueService"/> and reset on <see cref="ElectionSession.NewGameStarted"/>.
/// </summary>
[CreateAssetMenu(fileName = "Flag_", menuName = "Voting Sim/Dialogue/Story Flag", order = 22)]
public class StoryFlag : ScriptableObject
{
    [TextArea(1, 3)]
    [Tooltip("Author notes describing when this flag is set or cleared.")]
    public string description = string.Empty;
}

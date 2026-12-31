using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Authored dialogue: a list of lines plus the channel and input preset used to play it.
/// Launch dialogues by asset reference; <see cref="id"/> is only for logs and one-shot bark keys.
/// </summary>
[CreateAssetMenu(fileName = "DialogueDefinition", menuName = "Voting Sim/Dialogue/Dialogue Definition", order = 20)]
public class DialogueDefinition : ScriptableObject
{
    [Tooltip("Debug/log id and default bark key. Not used to look up assets.")]
    public string id = string.Empty;

    [Tooltip("Blocking freezes gameplay input and waits for advance (or timed auto-advance). NonBlocking is a light subtitle.")]
    public DialogueBlockMode blockMode = DialogueBlockMode.Blocking;

    [Tooltip("Input lock preset for blocking playback. Ignored for non-blocking.")]
    public DialogueInputPreset inputPreset = DialogueInputPreset.FullLock;

    public List<DialogueLine> lines = new List<DialogueLine>();
}

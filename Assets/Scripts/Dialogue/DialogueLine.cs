using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// One subtitle line inside a <see cref="DialogueDefinition"/>.
/// Rich text is plain TMP markup; author highlighted words as &lt;kw&gt;слово&lt;/kw&gt;.
/// Supports runtime tokens such as <c>{firstName}</c>, <c>{candidate:1}</c>, <c>{candidateCount}</c>.
/// </summary>
[Serializable]
public class DialogueLine
{
    public DialogueLineKind kind = DialogueLineKind.ExternalSpeech;

    [Tooltip("Speaker name shown above the body for external speech. Leave empty for monologue. Supports {tokens}.")]
    public string speakerDisplayName = string.Empty;

    [TextArea(2, 6)]
    [Tooltip("Russian line text. Use <kw>слово</kw> for highlighted keywords and {tokens} for substitutions.")]
    public string body = string.Empty;

    public DialogueAdvanceMode advanceMode = DialogueAdvanceMode.Manual;

    [Min(0f)]
    [Tooltip("Seconds for a Timed auto-advance after the full line is shown, or for a non-blocking line. 0 = DialogueSettings default.")]
    public float timedSecondsOverride;

    [Header("Audio")]
    [Tooltip("Optional recorded voice clip. When set, the line reveals at once, blips are off and the line is marked shown when the clip ends.")]
    public AudioClip voicedLine;

    [Tooltip("Optional per-line voice profile override for gibberish blips.")]
    public DialogueVoiceProfile voiceProfileOverride;

    [Tooltip("Optional one-shot SFX clip played when this line is shown.")]
    public AudioClip sfxClipOnShow;

    [HideInInspector]
    [Obsolete("Replaced by sfxClipOnShow. Kept hidden for YAML serialization compatibility.")]
    public string sfxOnShow = string.Empty;

    [Header("Condition & Hooks")]
    [Tooltip("Optional condition required to show this line. Unsatisfied lines are skipped.")]
    public DialogueCondition condition = new DialogueCondition();

    [Tooltip("Optional cues fired when this line is shown (matched by DialogueCueListener in scenes).")]
    public List<DialogueCue> cuesOnShow = new List<DialogueCue>();

    [Tooltip("Optional story flags set when this line is shown (applied before cues and next line condition).")]
    public List<StoryFlag> setFlagsOnShow = new List<StoryFlag>();

    [Tooltip("Optional story flags cleared when this line is shown (applied before cues and next line condition).")]
    public List<StoryFlag> clearFlagsOnShow = new List<StoryFlag>();
}

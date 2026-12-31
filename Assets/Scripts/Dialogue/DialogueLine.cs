using System;
using UnityEngine;

/// <summary>
/// One subtitle line inside a <see cref="DialogueDefinition"/>.
/// Rich text is plain TMP markup; author highlighted words as &lt;kw&gt;слово&lt;/kw&gt;.
/// </summary>
[Serializable]
public class DialogueLine
{
    public DialogueLineKind kind = DialogueLineKind.ExternalSpeech;

    [Tooltip("Speaker name shown above the body for external speech. Leave empty for monologue.")]
    public string speakerDisplayName = string.Empty;

    [TextArea(2, 6)]
    [Tooltip("Russian line text. Use <kw>слово</kw> for highlighted keywords.")]
    public string body = string.Empty;

    public DialogueAdvanceMode advanceMode = DialogueAdvanceMode.Manual;

    [Min(0f)]
    [Tooltip("Seconds for a Timed auto-advance after the full line is shown, or for a non-blocking line. 0 = DialogueSettings default.")]
    public float timedSecondsOverride;

    [Tooltip("Optional recorded voice clip. When set, the line reveals at once, blips are off and the line is marked shown when the clip ends.")]
    public AudioClip voicedLine;

    [Tooltip("Optional per-line voice profile override for gibberish blips.")]
    public DialogueVoiceProfile voiceProfileOverride;

    [Tooltip("Optional SFX catalog id played on line show (reserved; the MVP catalog is empty).")]
    public string sfxOnShow = string.Empty;
}

using UnityEngine;

/// <summary>
/// Gibberish blip voice settings (short 30-80 ms clips) for unvoiced external speech.
/// </summary>
[CreateAssetMenu(fileName = "DialogueVoiceProfile", menuName = "Voting Sim/Dialogue/Voice Profile", order = 22)]
public class DialogueVoiceProfile : ScriptableObject
{
    [Header("Blips")]
    [Tooltip("Short blip clips (30-80 ms). One is picked at random per blip.")]
    public AudioClip[] blips;

    [Min(0.01f)]
    public float basePitch = 1f;

    [Min(0f)]
    [Tooltip("Random pitch offset applied in both directions.")]
    public float pitchRandomRange = 0.08f;

    [Min(1)]
    [Tooltip("Visible letters per blip. Whitespace and punctuation never trigger blips.")]
    public int charsPerBlip = 2;

    [Range(0f, 1f)]
    public float blipVolume = 0.7f;

    [Tooltip("Play gibberish blips under a voiced line too (off by default: recorded VO replaces blips).")]
    public bool playBlipsDuringVo;
}

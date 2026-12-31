using TMPro;
using UnityEngine;

/// <summary>
/// Global dialogue tuning and overlay assets. Loaded from Resources("Dialogue/DialogueSettings")
/// by <see cref="DialogueService"/>. Rebuild via Voting Sim → Dialogue → Build MVP Content.
/// </summary>
[CreateAssetMenu(fileName = "DialogueSettings", menuName = "Voting Sim/Dialogue/Dialogue Settings", order = 21)]
public class DialogueSettings : ScriptableObject
{
    [Tooltip("When enabled, every Timed blocking line waits for manual advance (LMB / Space) instead of auto-advancing.")]
    public bool disableAutoAdvanceTimers;

    [Min(1f)]
    [Tooltip("Typewriter speed in visible characters per second (external speech, blocking only).")]
    public float defaultCharsPerSecond = 30f;

    [Min(0f)]
    [Tooltip("Default seconds for a Timed line after the text is fully shown, and for a non-blocking line unless overridden.")]
    public float defaultTimedLineSeconds = 3f;

    [Tooltip("Default gibberish blip profile when a line has no override. Empty = generated placeholder blip.")]
    public DialogueVoiceProfile defaultVoiceProfile;

    [Header("Overlay assets")]
    public VsUiTheme uiTheme;
    public Shader arcShader;
    public TMP_FontAsset speakerFont;
    public Material speakerMaterial;
    public TMP_FontAsset bodyFont;
    public Material bodyMaterial;
}

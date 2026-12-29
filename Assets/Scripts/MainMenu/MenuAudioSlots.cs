using UnityEngine;

/// <summary>
/// Audio clip slots of the main menu. Every slot is optional; an empty slot stays silent.
/// </summary>
[CreateAssetMenu(fileName = "MenuAudioSlots", menuName = "Voting Sim/Menu Audio Slots", order = 22)]
public class MenuAudioSlots : ScriptableObject
{
    public AudioClip hoverClip;
    public AudioClip checkDrawClip;
    public AudioClip selectClip;
    public AudioClip cameraWhooshClip;
    public AudioClip shutterClip;
    public AudioClip flashClip;
    public AudioClip ambientLoopClip;
    public AudioClip menuMusicLoopClip;
}

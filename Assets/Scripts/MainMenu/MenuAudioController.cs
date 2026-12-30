using UnityEngine;

public enum MenuSound
{
    Hover,
    CheckDraw,
    Select,
    CameraWhoosh,
    Shutter,
    Flash
}

/// <summary>
/// Null-safe playback of the main menu audio slots.
/// </summary>
[DisallowMultipleComponent]
public class MenuAudioController : MonoBehaviour
{
    [SerializeField] private MenuAudioSlots slots;

    private AudioSource _oneShot;

    private void Awake()
    {
        _oneShot = CreateSource("OneShot", false);
    }

    private void Start()
    {
        if (slots == null)
            return;

        PlayLoop("AmbientLoop", slots.ambientLoopClip);
        PlayLoop("MusicLoop", slots.menuMusicLoopClip);
    }

    public void Play(MenuSound sound)
    {
        AudioClip clip = Resolve(sound);
        if (clip != null && _oneShot != null)
            _oneShot.PlayOneShot(clip);
    }

    private AudioClip Resolve(MenuSound sound)
    {
        if (slots == null)
            return null;

        switch (sound)
        {
            case MenuSound.Hover: return slots.hoverClip;
            case MenuSound.CheckDraw: return slots.checkDrawClip;
            case MenuSound.Select: return slots.selectClip;
            case MenuSound.CameraWhoosh: return slots.cameraWhooshClip;
            case MenuSound.Shutter: return slots.shutterClip;
            case MenuSound.Flash: return slots.flashClip;
            default: return null;
        }
    }

    private void PlayLoop(string sourceName, AudioClip clip)
    {
        if (clip == null)
            return;

        AudioSource source = CreateSource(sourceName, true);
        source.clip = clip;
        source.Play();
    }

    private AudioSource CreateSource(string sourceName, bool loop)
    {
        var go = new GameObject(sourceName);
        go.transform.SetParent(transform, false);
        AudioSource source = go.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = loop;
        source.spatialBlend = 0f;
        return source;
    }
}

using UnityEngine;
using UnityEngine.Audio;

/// <summary>
/// Plays separate one-shot sounds when the passport changes between its open and closed states.
/// Attach this component to the same GameObject as PassportOpenable.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(PassportOpenable), typeof(AudioSource))]
public sealed class PassportAudioController : MonoBehaviour
{
    [Header("Open Sound")]
    [SerializeField] private AudioClip openClip;
    [SerializeField, Range(0f, 1f)] private float openVolume = 0.65f;
    [SerializeField, Range(0.1f, 3f)] private float openPitch = 1f;

    [Header("Close Sound")]
    [SerializeField] private AudioClip closeClip;
    [SerializeField, Range(0f, 1f)] private float closeVolume = 0.65f;
    [SerializeField, Range(0.1f, 3f)] private float closePitch = 1f;

    [Header("Audio Source")]
    [SerializeField, Range(0f, 1f)]
    [Tooltip("0 = 2D sound, 1 = fully positional 3D sound.")]
    private float spatialBlend = 0f;
    [SerializeField, Min(0.01f)] private float minDistance = 1f;
    [SerializeField, Min(0.01f)] private float maxDistance = 12f;
    [SerializeField] private AudioMixerGroup outputMixerGroup;

    private PassportOpenable openable;
    private AudioSource audioSource;
    private bool previousOpenState;
    private bool hasInitialState;

    private void Awake()
    {
        openable = GetComponent<PassportOpenable>();
        audioSource = GetComponent<AudioSource>();

        ConfigureAudioSource();
    }

    private void Start()
    {
        if (openable == null)
        {
            Debug.LogError("PassportAudioController requires PassportOpenable on the same GameObject.", this);
            enabled = false;
            return;
        }

        // Capture the initial state without playing a sound during scene or prefab instantiation.
        previousOpenState = openable.IsOpen;
        hasInitialState = true;
    }

    private void Update()
    {
        if (!hasInitialState || openable == null)
            return;

        bool isOpen = openable.IsOpen;
        if (isOpen == previousOpenState)
            return;

        previousOpenState = isOpen;

        if (isOpen)
            Play(openClip, openVolume, openPitch);
        else
            Play(closeClip, closeVolume, closePitch);
    }

    private void ConfigureAudioSource()
    {
        if (audioSource == null)
            return;

        audioSource.playOnAwake = false;
        audioSource.loop = false;
        audioSource.volume = 1f;
        audioSource.pitch = 1f;
        audioSource.spatialBlend = spatialBlend;
        audioSource.dopplerLevel = 0f;
        audioSource.rolloffMode = AudioRolloffMode.Logarithmic;
        audioSource.minDistance = Mathf.Max(0.01f, minDistance);
        audioSource.maxDistance = Mathf.Max(audioSource.minDistance, maxDistance);
        audioSource.outputAudioMixerGroup = outputMixerGroup;
    }

    private void Play(AudioClip clip, float volume, float pitch)
    {
        if (clip == null || audioSource == null)
            return;

        audioSource.pitch = Mathf.Clamp(pitch, 0.1f, 3f);
        audioSource.PlayOneShot(clip, Mathf.Clamp01(volume));
    }

    private void OnValidate()
    {
        minDistance = Mathf.Max(0.01f, minDistance);
        maxDistance = Mathf.Max(minDistance, maxDistance);
        openPitch = Mathf.Clamp(openPitch, 0.1f, 3f);
        closePitch = Mathf.Clamp(closePitch, 0.1f, 3f);
    }
}

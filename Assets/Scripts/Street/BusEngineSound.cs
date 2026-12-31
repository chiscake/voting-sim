using System.Collections;
using UnityEngine;

/// <summary>
/// Continuous looping engine sound for a bus. The engine plays for as long as the bus exists and
/// smoothly blends between a louder moving volume and a slightly quieter stopped volume.
/// </summary>
[DisallowMultipleComponent]
public class BusEngineSound : MonoBehaviour
{
    [Tooltip("AudioSource used for the engine loop. Keep it separate from door sounds.")]
    [SerializeField] private AudioSource source;
    [Tooltip("Looping engine clip.")]
    [SerializeField] private AudioClip engineClip;
    [Tooltip("Engine volume while the bus is moving.")]
    [Range(0f, 1f)] [SerializeField] private float movingVolume = 0.7f;
    [Tooltip("Engine volume while the bus is standing still (slightly quieter than moving).")]
    [Range(0f, 1f)] [SerializeField] private float stoppedVolume = 0.5f;
    [Tooltip("Seconds the volume takes to blend between stopped and moving levels.")]
    [Min(0f)] [SerializeField] private float transitionSeconds = 0.45f;

    private float currentVolume;
    private float targetVolume;
    private Coroutine fadeCoroutine;
    private bool isMoving;

    public AudioSource Source => source;
    public AudioClip EngineClip => engineClip;
    public bool IsPlaying => source != null && source.isPlaying;
    public float Volume => source != null ? source.volume : 0f;
    public bool IsMoving => isMoving;

    private void Awake()
    {
        if (source != null)
            PrepareSource();
    }

    /// <summary>
    /// Sets up the engine for a runtime-created bus (Street traffic). The optional spatial settings
    /// position the sound at the bus in the world.
    /// </summary>
    public void Configure(
        AudioSource audioSource,
        AudioClip clip,
        float moving,
        float stopped,
        float smoothSeconds,
        float spatialBlend,
        float minDistance,
        float maxDistance)
    {
        source = audioSource;
        engineClip = clip;
        movingVolume = Mathf.Clamp01(moving);
        stoppedVolume = Mathf.Clamp01(stopped);
        transitionSeconds = Mathf.Max(0f, smoothSeconds);

        if (source != null)
        {
            source.spatialBlend = Mathf.Clamp01(spatialBlend);
            if (spatialBlend > 0f)
            {
                source.rolloffMode = AudioRolloffMode.Linear;
                source.minDistance = Mathf.Max(0.01f, minDistance);
                source.maxDistance = Mathf.Max(source.minDistance, maxDistance);
                source.dopplerLevel = 0f;
            }
        }

        PrepareSource();
    }

    /// <summary>Starts the engine loop at the volume matching the given motion state.</summary>
    public void Play(bool moving)
    {
        if (fadeCoroutine != null)
        {
            StopCoroutine(fadeCoroutine);
            fadeCoroutine = null;
        }

        PrepareSource();
        if (source == null)
            return;

        isMoving = moving;
        currentVolume = moving ? movingVolume : stoppedVolume;
        targetVolume = currentVolume;
        source.volume = currentVolume;
        if (engineClip != null && !source.isPlaying)
            source.Play();
    }

    /// <summary>Switches between moving (louder) and stopped (slightly quieter) target volume.</summary>
    public void SetMoving(bool moving)
    {
        isMoving = moving;
        targetVolume = moving ? movingVolume : stoppedVolume;
        if (fadeCoroutine == null && transitionSeconds <= 0f && source != null)
        {
            currentVolume = targetVolume;
            source.volume = currentVolume;
        }
    }

    /// <summary>Fades the engine to silence over unscaled time and stops it (e.g. with the screen fade).</summary>
    public void FadeOut(float seconds)
    {
        if (fadeCoroutine != null)
        {
            StopCoroutine(fadeCoroutine);
            fadeCoroutine = null;
        }

        if (source == null)
            return;

        if (seconds <= 0f)
        {
            source.volume = 0f;
            source.Stop();
            return;
        }

        fadeCoroutine = StartCoroutine(FadeOutRoutine(seconds));
    }

    private IEnumerator FadeOutRoutine(float seconds)
    {
        float start = source != null ? source.volume : 0f;
        float elapsed = 0f;
        while (elapsed < seconds && source != null)
        {
            elapsed += Time.unscaledDeltaTime;
            source.volume = Mathf.Lerp(start, 0f, Mathf.Clamp01(elapsed / seconds));
            yield return null;
        }

        if (source != null)
        {
            source.volume = 0f;
            source.Stop();
        }
        fadeCoroutine = null;
    }

    /// <summary>Stops the engine immediately and resets it (cutscene abort).</summary>
    public void StopImmediate()
    {
        if (fadeCoroutine != null)
        {
            StopCoroutine(fadeCoroutine);
            fadeCoroutine = null;
        }

        if (source != null)
        {
            source.Stop();
            source.volume = stoppedVolume;
        }
        currentVolume = targetVolume = stoppedVolume;
        isMoving = false;
    }

    private void PrepareSource()
    {
        if (source == null)
            return;

        source.playOnAwake = false;
        source.loop = true;
        source.clip = engineClip;
    }

    private void Update()
    {
        if (source == null || fadeCoroutine != null)
            return;
        if (Mathf.Approximately(currentVolume, targetVolume))
            return;

        float duration = Mathf.Max(0.0001f, transitionSeconds);
        float speed = Mathf.Abs(movingVolume - stoppedVolume) / duration;
        currentVolume = Mathf.MoveTowards(currentVolume, targetVolume, speed * Time.unscaledDeltaTime);
        source.volume = currentVolume;
    }
}

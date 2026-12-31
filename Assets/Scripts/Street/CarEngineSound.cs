using UnityEngine;

/// <summary>
/// Continuous two-clip engine sound for a regular car. A looping "move" loop plays while the car is
/// driving and a looping "idle" loop plays while it is standing still; switching between them is a
/// smooth crossfade so cars stopping at a crosswalk or pulling away sound natural.
/// </summary>
[DisallowMultipleComponent]
public class CarEngineSound : MonoBehaviour
{
    [SerializeField] private AudioSource moveSource;
    [SerializeField] private AudioSource idleSource;
    [SerializeField] private AudioClip moveClip;
    [SerializeField] private AudioClip idleClip;
    [Range(0f, 1f)] [SerializeField] private float movingVolume = 0.2f;
    [Range(0f, 1f)] [SerializeField] private float idleVolume = 0.18f;
    [Min(0f)] [SerializeField] private float fadeSeconds = 0.45f;

    // 1 = fully on the move loop, 0 = fully on the idle loop.
    private float moveBlend;
    private bool isMoving;

    public bool IsMoving => isMoving;
    public float MoveVolume => moveSource != null ? moveSource.volume : 0f;
    public float IdleVolume => idleSource != null ? idleSource.volume : 0f;
    public AudioClip MoveClip => moveClip;
    public AudioClip IdleClip => idleClip;

    /// <summary>Assigns the two looping clips and their audio sources (used by TrafficController on spawn).</summary>
    public void Configure(
        AudioSource move,
        AudioSource idle,
        AudioClip moveLoop,
        AudioClip idleLoop,
        float moveVolume,
        float idleVolumeAmount,
        float crossfadeSeconds,
        float moveMinDistance,
        float moveMaxDistance,
        float idleMinDistance,
        float idleMaxDistance)
    {
        moveSource = move;
        idleSource = idle;
        moveClip = moveLoop;
        idleClip = idleLoop;
        movingVolume = Mathf.Clamp01(moveVolume);
        idleVolume = Mathf.Clamp01(idleVolumeAmount);
        fadeSeconds = Mathf.Max(0f, crossfadeSeconds);

        PrepareSource(moveSource, moveClip, moveMinDistance, moveMaxDistance);
        PrepareSource(idleSource, idleClip, idleMinDistance, idleMaxDistance);
    }

    /// <summary>Starts both loops at the volume split matching the initial motion state.</summary>
    public void Play(bool moving)
    {
        isMoving = moving;
        moveBlend = moving ? 1f : 0f;
        ApplyVolumes();

        if (moveSource != null && moveClip != null && !moveSource.isPlaying)
            moveSource.Play();
        if (idleSource != null && idleClip != null && !idleSource.isPlaying)
            idleSource.Play();
    }

    /// <summary>Selects the target loop; the crossfade is advanced in Update.</summary>
    public void SetMoving(bool moving)
    {
        isMoving = moving;
    }

    /// <summary>Stops both loops immediately.</summary>
    public void StopImmediate()
    {
        if (moveSource != null)
            moveSource.Stop();
        if (idleSource != null)
            idleSource.Stop();
    }

    private void Update()
    {
        float target = isMoving ? 1f : 0f;
        if (Mathf.Approximately(moveBlend, target))
            return;

        if (fadeSeconds <= 0f)
            moveBlend = target;
        else
            moveBlend = Mathf.MoveTowards(moveBlend, target, Time.deltaTime / fadeSeconds);

        ApplyVolumes();
    }

    private void ApplyVolumes()
    {
        float blended = Mathf.SmoothStep(0f, 1f, moveBlend);
        if (moveSource != null)
            moveSource.volume = movingVolume * blended;
        if (idleSource != null)
            idleSource.volume = idleVolume * (1f - blended);
    }

    private static void PrepareSource(AudioSource source, AudioClip clip, float minDistance, float maxDistance)
    {
        if (source == null)
            return;

        source.playOnAwake = false;
        source.loop = true;
        source.clip = clip;
        source.volume = 0f;
        source.spatialBlend = 1f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = Mathf.Max(0.01f, minDistance);
        source.maxDistance = Mathf.Max(source.minDistance, maxDistance);
        source.dopplerLevel = 0f;
    }
}

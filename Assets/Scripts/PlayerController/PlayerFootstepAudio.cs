using System;
using UnityEngine;

/// <summary>
/// Plays one short sneaker footstep when the dominant locomotion clip raises an
/// OnFootstep Animation Event. This component must be on the Animator GameObject.
/// </summary>
[DisallowMultipleComponent]
public sealed class PlayerFootstepAudio : MonoBehaviour
{
    private const string FootstepResourcesPath = "Audio/Footsteps";
    private const float MinimumPlanarSpeed = 0.1f;
    private const float SprintBlendThreshold = 1.5f;
    private static readonly int SpeedParameterHash = Animator.StringToHash("Speed");
    private const float MinimumPitch = 0.985f;
    private const float MaximumPitch = 1.015f;
    private const float MinimumVolumeVariation = 0.88f;
    private const float MaximumVolumeVariation = 1.0f;

    private PlayerController player;
    private Animator characterAnimator;
    private AudioSource audioSource;
    private AudioClip[] footstepClips;
    private int previousClipIndex = -1;
    private float lastFootstepTime = -100f;
    private float volume = 0.14f;
    private float minimumStepInterval = 0.25f;
    private float dominantClipWeightThreshold = 0.55f;

    /// <summary>
    /// Called by PlayerCharacterVisual after the selected character is spawned.
    /// Frequency is a maximum rate: genuine animation events remain the source of timing.
    /// </summary>
    public void Initialize(
        PlayerController playerController,
        float playbackVolume,
        float maximumStepFrequency,
        float minimumDominantClipWeight)
    {
        player = playerController;
        characterAnimator = GetComponent<Animator>();
        if (characterAnimator == null)
        {
            Debug.LogWarning("PlayerFootstepAudio: Animator must be on the same GameObject.", this);
            enabled = false;
            return;
        }

        audioSource = GetComponent<AudioSource>();
        if (audioSource == null)
            audioSource = gameObject.AddComponent<AudioSource>();

        audioSource.playOnAwake = false;
        audioSource.loop = false;
        audioSource.spatialBlend = 0f;
        audioSource.dopplerLevel = 0f;
        audioSource.rolloffMode = AudioRolloffMode.Linear;
        audioSource.volume = 1f;
        audioSource.pitch = 1f;

        volume = Mathf.Clamp01(playbackVolume);
        maximumStepFrequency = Mathf.Clamp(maximumStepFrequency, 0.5f, 6f);
        minimumStepInterval = 1f / maximumStepFrequency;
        dominantClipWeightThreshold = Mathf.Clamp01(minimumDominantClipWeight);

        footstepClips = Resources.LoadAll<AudioClip>(FootstepResourcesPath);
        if (footstepClips == null || footstepClips.Length == 0)
        {
            Debug.LogWarning(
                "PlayerFootstepAudio: no AudioClips found in Resources/Audio/Footsteps. " +
                "Run Tools/InstallFootstepSounds.ps1 to install the sneaker one-shot.", this);
            enabled = false;
            return;
        }

        Array.Sort(footstepClips, (left, right) => string.CompareOrdinal(left.name, right.name));
    }

    /// <summary>
    /// Animation Event callback. Ignore events from weak Blend Tree contributions so
    /// Walk and Sprint cannot both produce a sound for one blended footfall.
    /// </summary>
    public void OnFootstep(AnimationEvent animationEvent)
    {
        if (!CanPlayFootstep(animationEvent))
            return;

        float now = Time.time;
        if (now - lastFootstepTime < minimumStepInterval)
            return;

        AudioClip clip = ChooseClip();
        if (clip == null)
            return;

        lastFootstepTime = now;
        audioSource.pitch = UnityEngine.Random.Range(MinimumPitch, MaximumPitch);
        float stepVolume = volume * UnityEngine.Random.Range(MinimumVolumeVariation, MaximumVolumeVariation);
        audioSource.PlayOneShot(clip, stepVolume);
    }

    private bool CanPlayFootstep(AnimationEvent animationEvent)
    {
        if (player == null || characterAnimator == null || audioSource == null ||
            footstepClips == null || footstepClips.Length == 0 || animationEvent == null)
        {
            return false;
        }

        if (!characterAnimator.isActiveAndEnabled || player.isPaused || player.isDrawingMode)
            return false;

        if (player.SitHandler != null && player.SitHandler.IsSitting)
            return false;

        // This receiver is used only by the UAL1 Animator, not legacy Animation components.
        if (!animationEvent.isFiredByAnimator)
            return false;

        AnimatorClipInfo clipInfo = animationEvent.animatorClipInfo;
        if (clipInfo.clip == null)
            return false;

        // The Walk/Sprint Blend Tree contributes both clips while changing speed.
        // Pick exactly one source based on the Blend Tree parameter so their event
        // timelines cannot interleave into a doubled or train-like rhythm.
        bool sprintIsDominant = characterAnimator.GetFloat(SpeedParameterHash) >= SprintBlendThreshold;
        string expectedClipMarker = sprintIsDominant ? "Sprint_Loop" : "Walk_Loop";
        if (clipInfo.clip.name.IndexOf(expectedClipMarker, StringComparison.OrdinalIgnoreCase) < 0)
            return false;

        if (clipInfo.weight < dominantClipWeightThreshold)
            return false;

        CharacterController controller = player.characterController;
        if (controller == null || !controller.enabled || !controller.isGrounded)
            return false;

        Vector3 velocity = controller.velocity;
        velocity.y = 0f;
        return velocity.sqrMagnitude >= MinimumPlanarSpeed * MinimumPlanarSpeed;
    }

    private AudioClip ChooseClip()
    {
        if (footstepClips.Length == 1)
            return footstepClips[0];

        int index = UnityEngine.Random.Range(0, footstepClips.Length);
        if (index == previousClipIndex)
            index = (index + UnityEngine.Random.Range(1, footstepClips.Length)) % footstepClips.Length;

        previousClipIndex = index;
        return footstepClips[index];
    }
}

using UnityEngine;
using UnityEngine.Audio;

/// <summary>
/// Centralized audio playback for the player.
/// Supports adaptive-random footsteps and independent random landing sounds.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerController), typeof(CharacterController), typeof(AudioSource))]
[DefaultExecutionOrder(200)]
public sealed class PlayerAudioController : MonoBehaviour
{
    [Header("Audio Output")]
    [Tooltip("AudioSource used for player sounds. If empty, the AudioSource on this GameObject is used.")]
    [SerializeField] private AudioSource audioSource;
    [Tooltip("Optional mixer group for all sounds played by this component.")]
    [SerializeField] private AudioMixerGroup outputMixerGroup;
    [Tooltip("0 = 2D sound (recommended for first-person footsteps), 1 = fully 3D sound.")]
    [Range(0f, 1f)]
    [SerializeField] private float spatialBlend = 0f;
    [SerializeField] private AudioRolloffMode rolloffMode = AudioRolloffMode.Logarithmic;
    [Min(0.01f)]
    [SerializeField] private float minDistance = 1f;
    [Min(0.02f)]
    [SerializeField] private float maxDistance = 18f;
    [Range(0, 256)]
    [SerializeField] private int audioPriority = 128;

    [Header("Master Volume and Pitch")]
    [Tooltip("Overall volume multiplier applied to every sound played by this component.")]
    [Range(0f, 1f)]
    [SerializeField] private float volume = 0.22f;
    [Tooltip("Random volume variation as a proportion of the main volume. 0.1 = ±10%.")]
    [Range(0f, 0.5f)]
    [SerializeField] private float volumeVariation = 0.05f;
    [Tooltip("Base playback pitch. 1 = original recording speed.")]
    [Range(0.1f, 3f)]
    [SerializeField] private float pitch = 1f;
    [Tooltip("Random pitch variation around the base pitch. 0.05 = ±0.05.")]
    [Range(0f, 0.5f)]
    [SerializeField] private float pitchVariation = 0.04f;

    [Header("Footsteps - Clips")]
    [Tooltip("Footstep recordings. The component chooses between populated entries using adaptive weighted randomness.")]
    [SerializeField] private AudioClip[] footstepClips = new AudioClip[0];

    [Header("Footsteps - Randomization")]
    [Tooltip("How many percentage points the played clip loses after each step. The removed probability is divided equally between all other populated clips. 0.10 = 10 percentage points. Set 0 to use equal, unchanging probabilities.")]
    [Range(0f, 0.5f)]
    [SerializeField] private float probabilityAdjustment = 0.10f;

    [Header("Footsteps - Frequency")]
    [Tooltip("Number of individual footstep sounds per second while walking.")]
    [Min(0.1f)]
    [SerializeField] private float walkStepsPerSecond = 1.5f;
    [Tooltip("Number of individual footstep sounds per second while sprinting.")]
    [Min(0.1f)]
    [SerializeField] private float runStepsPerSecond = 3f;
    [Tooltip("Horizontal CharacterController speed below which the player is treated as stationary.")]
    [Min(0f)]
    [SerializeField] private float minimumMovementSpeed = 0.15f;
    [Tooltip("Play a step immediately when movement starts. If disabled, wait for one full step interval.")]
    [SerializeField] private bool playImmediatelyOnMove = true;
    [Tooltip("Absolute safety limit: two step sounds can never start closer together than this, even after a state reset.")]
    [Min(0.01f)]
    [SerializeField] private float minimumStepInterval = 0.12f;

    [Header("Footsteps - Surface Stability")]
    [Tooltip("How long a brief CharacterController.isGrounded flicker is tolerated. The step timer is preserved during longer airborne periods too, but playback is paused.")]
    [Min(0f)]
    [SerializeField] private float groundGracePeriod = 0.15f;
    [Tooltip("How long a brief drop in horizontal movement speed is tolerated before the walking session is reset.")]
    [Min(0f)]
    [SerializeField] private float movementGracePeriod = 0.12f;

    [Header("Landing - Clips")]
    [Tooltip("Landing recordings. One populated entry is selected uniformly at random after a confirmed landing.")]
    [SerializeField] private AudioClip[] landingClips = new AudioClip[0];

    [Header("Landing - Detection")]
    [Tooltip("Only play landing sounds when the airborne period starts with an upward jump velocity. Disable this to also play landing sounds after falling from ledges.")]
    [SerializeField] private bool requireJumpTakeoff = true;
    [Tooltip("Minimum upward CharacterController velocity required to identify the start of a jump.")]
    [Min(0f)]
    [SerializeField] private float minimumTakeoffUpwardSpeed = 0.1f;
    [Tooltip("The player must remain airborne for at least this long before a touchdown is treated as a landing. Filters out tiny ground-contact flickers at collider seams.")]
    [Min(0f)]
    [SerializeField] private float minimumAirborneDuration = 0.12f;
    [Tooltip("How long the CharacterController must remain grounded before the landing sound is played. Prevents false triggers from one-frame ground flickers.")]
    [Min(0f)]
    [SerializeField] private float landingGroundConfirmationTime = 0.04f;

    [Header("Landing - Playback")]
    [Tooltip("Volume multiplier applied to landing sounds, in addition to the master Volume setting.")]
    [Range(0f, 2f)]
    [SerializeField] private float landingVolumeMultiplier = 1f;
    [Tooltip("Pitch multiplier applied to landing sounds, in addition to the master Pitch setting and random variation.")]
    [Range(0.1f, 3f)]
    [SerializeField] private float landingPitchMultiplier = 1f;

    [Header("Footsteps - Conditions")]
    [Tooltip("Do not play footsteps while the CharacterController is airborne beyond Ground Grace Period.")]
    [SerializeField] private bool requireGrounded = true;
    [Tooltip("Do not play footsteps while the player is seated.")]
    [SerializeField] private bool ignoreWhileSitting = true;
    [Tooltip("Do not play footsteps while the phone/pause screen is open.")]
    [SerializeField] private bool ignoreWhilePaused = true;
    [Tooltip("Do not play footsteps while a scripted interaction has locked player movement.")]
    [SerializeField] private bool ignoreDuringDrawingMode = true;
    [Tooltip("Use unscaled time for the step timer. Normally keep this disabled.")]
    [SerializeField] private bool useUnscaledTime = false;

    private PlayerController player;
    private CharacterController characterController;

    private bool wasMoving;
    private float elapsedSinceLastStep;
    private float previousStepInterval;

    private bool hasMovementTimestamp;
    private float lastMovementTime;
    private bool hasGroundedTimestamp;
    private float lastGroundedTime;

    private bool hasPlayedFootstep;
    private float lastFootstepTime;

    // Probability state is kept for the lifetime of this component. Stopping or
    // restarting movement does not reset it; only a new game/component or a changed
    // clip list rebuilds the equal starting distribution.
    private AudioClip[] probabilityClipSnapshot;
    private float[] footstepProbabilities;
    private int populatedFootstepClipCount;

    // Landing detection is deliberately independent from footstep timing and probability state.
    // Brief airborne flickers are ignored; a landing is emitted only after a qualified airborne
    // period followed by a stable grounded confirmation.
    private bool landingDetectionInitialized;
    private bool wasAirborne;
    private bool airbornePeriodStartedWithJump;
    private bool hasQualifiedAirbornePeriod;
    private float airborneDuration;
    private float landingGroundedDuration;

    private void Awake()
    {
        player = GetComponent<PlayerController>();
        characterController = GetComponent<CharacterController>();

        if (audioSource == null)
            audioSource = GetComponent<AudioSource>();

        EnsureFootstepProbabilities();
        ApplyAudioSourceSettings();
    }

    private void Update()
    {
        if (!CanProcessPlayerAudio())
        {
            ResetFootstepMovementState();
            ResetLandingDetectionState();
            return;
        }

        float currentTime = GetCurrentTime();
        float deltaTime = useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;

        bool isGrounded = characterController.isGrounded;
        UpdateLandingDetection(isGrounded, deltaTime);

        if (isGrounded)
        {
            lastGroundedTime = currentTime;
            hasGroundedTimestamp = true;
        }

        Vector3 planarVelocity = characterController.velocity;
        planarVelocity.y = 0f;
        float planarSpeed = planarVelocity.magnitude;

        bool hasMovementThisFrame = planarSpeed >= minimumMovementSpeed;
        if (hasMovementThisFrame)
        {
            lastMovementTime = currentTime;
            hasMovementTimestamp = true;
        }

        // Keep the current movement session alive through tiny speed fluctuations at collider seams.
        bool movementIsActive = hasMovementThisFrame ||
                                (wasMoving && hasMovementTimestamp &&
                                 currentTime - lastMovementTime <= movementGracePeriod);

        if (!movementIsActive)
        {
            ResetFootstepMovementState();
            return;
        }

        bool isRunning = IsRunning(planarSpeed);
        float stepInterval = GetStepInterval(isRunning);

        if (!wasMoving)
        {
            elapsedSinceLastStep = playImmediatelyOnMove ? stepInterval : 0f;
            previousStepInterval = stepInterval;
            wasMoving = true;
        }
        else if (!Mathf.Approximately(stepInterval, previousStepInterval))
        {
            // Preserve the current phase when switching between walking and sprinting.
            float phase = previousStepInterval > 0f
                ? Mathf.Clamp01(elapsedSinceLastStep / previousStepInterval)
                : 0f;

            elapsedSinceLastStep = phase * stepInterval;
            previousStepInterval = stepInterval;
        }

        // A brief loss of grounded state does not reset the rhythm. If the player remains
        // airborne longer than the grace period, pause the timer until the next landing.
        bool groundIsAvailable = !requireGrounded || isGrounded ||
                                 (hasGroundedTimestamp &&
                                  currentTime - lastGroundedTime <= groundGracePeriod);

        if (!groundIsAvailable)
            return;

        elapsedSinceLastStep += deltaTime;

        if (elapsedSinceLastStep < stepInterval)
            return;

        // This cooldown survives movement/ground resets, so no sequence of state flickers
        // can produce rapid repeated sounds.
        if (hasPlayedFootstep && currentTime - lastFootstepTime < minimumStepInterval)
            return;

        elapsedSinceLastStep -= stepInterval;
        if (elapsedSinceLastStep >= stepInterval)
        {
            // Never play catch-up bursts after a long frame or a temporary pause.
            elapsedSinceLastStep %= stepInterval;
        }

        PlayFootstep();
        lastFootstepTime = currentTime;
        hasPlayedFootstep = true;
    }

    /// <summary>
    /// Plays an arbitrary player sound using the shared volume and pitch settings.
    /// Can be used by other player systems for clothing, interaction, or other one-shot sounds.
    /// </summary>
    public void PlayOneShot(AudioClip clip, float volumeMultiplier = 1f, float pitchMultiplier = 1f)
    {
        if (clip == null || audioSource == null || !audioSource.isActiveAndEnabled)
            return;

        float randomPitch = Random.Range(pitch - pitchVariation, pitch + pitchVariation);
        audioSource.pitch = Mathf.Clamp(randomPitch * Mathf.Max(0.01f, pitchMultiplier), 0.1f, 3f);

        float randomVolume = Random.Range(1f - volumeVariation, 1f + volumeVariation);
        float finalVolume = Mathf.Clamp01(volume * Mathf.Max(0f, volumeMultiplier) * randomVolume);
        audioSource.PlayOneShot(clip, finalVolume);
    }

    /// <summary>Plays one random non-null clip from a collection using the shared audio settings.</summary>
    public void PlayRandomOneShot(AudioClip[] clips, float volumeMultiplier = 1f, float pitchMultiplier = 1f)
    {
        AudioClip clip = SelectRandomClip(clips);
        if (clip != null)
            PlayOneShot(clip, volumeMultiplier, pitchMultiplier);
    }

    private void UpdateLandingDetection(bool isGrounded, float deltaTime)
    {
        // The first sample only establishes the starting state. This prevents a false landing
        // sound on the first frame if CharacterController.isGrounded has not yet been refreshed.
        if (!landingDetectionInitialized)
        {
            landingDetectionInitialized = true;
            // Treat the first airborne sample as a possible takeoff so a jump started
            // immediately after spawning is still tracked correctly.
            wasAirborne = false;
            ResetLandingDetection();
            return;
        }

        if (!isGrounded)
        {
            if (!wasAirborne)
            {
                wasAirborne = true;
                landingGroundedDuration = 0f;

                // Check vertical velocity once, at takeoff. Walking off a curb has no upward
                // velocity, so it will not be mistaken for a jump landing by default.
                if (!hasQualifiedAirbornePeriod)
                {
                    float upwardVelocity = characterController.velocity.y;
                    airbornePeriodStartedWithJump = !requireJumpTakeoff ||
                                                    upwardVelocity >= minimumTakeoffUpwardSpeed;
                    airborneDuration = 0f;
                }
            }

            if (!airbornePeriodStartedWithJump)
                return;

            airborneDuration += deltaTime;
            if (airborneDuration >= minimumAirborneDuration)
                hasQualifiedAirbornePeriod = true;

            return;
        }

        wasAirborne = false;

        // A short loss of contact (for example, crossing a seam between road colliders) never
        // qualifies as a landing and simply clears itself once the player is grounded again.
        if (!hasQualifiedAirbornePeriod)
        {
            ResetLandingDetection();
            return;
        }

        landingGroundedDuration += deltaTime;
        if (landingGroundedDuration < landingGroundConfirmationTime)
            return;

        // Landing clips are selected uniformly and independently from the adaptive footstep list.
        PlayRandomOneShot(landingClips, landingVolumeMultiplier, landingPitchMultiplier);
        ResetLandingDetection();
    }

    private void ResetLandingDetection()
    {
        airbornePeriodStartedWithJump = false;
        hasQualifiedAirbornePeriod = false;
        airborneDuration = 0f;
        landingGroundedDuration = 0f;
    }

    private void ResetLandingDetectionState()
    {
        landingDetectionInitialized = false;
        ResetLandingDetection();
    }

    private bool CanProcessPlayerAudio()
    {
        if (player == null || characterController == null || audioSource == null ||
            !audioSource.isActiveAndEnabled || !characterController.enabled)
        {
            return false;
        }

        if (ignoreWhilePaused && (player.isPaused || Time.timeScale <= 0.0001f))
            return false;

        if (ignoreDuringDrawingMode && player.isDrawingMode)
            return false;

        if (ignoreWhileSitting && player.SitHandler != null && player.SitHandler.IsSitting)
            return false;

        return true;
    }

    private bool IsRunning(float planarSpeed)
    {
        if (player.sprintAction != null && player.sprintAction.action != null &&
            player.sprintAction.action.enabled)
        {
            return player.sprintAction.action.IsPressed();
        }

        // Fallback for a player prefab without an enabled sprint action.
        float runThreshold = (player.walkSpeed + player.runningSpeed) * 0.5f;
        return planarSpeed >= runThreshold;
    }

    private float GetStepInterval(bool isRunning)
    {
        float stepsPerSecond = isRunning ? runStepsPerSecond : walkStepsPerSecond;
        float requestedInterval = 1f / Mathf.Max(0.1f, stepsPerSecond);
        return Mathf.Max(requestedInterval, minimumStepInterval);
    }

    private float GetCurrentTime()
    {
        return useUnscaledTime ? Time.unscaledTime : Time.time;
    }

    private void PlayFootstep()
    {
        if (audioSource == null || !audioSource.isActiveAndEnabled)
            return;

        EnsureFootstepProbabilities();
        int selectedIndex = SelectWeightedFootstepIndex();
        if (selectedIndex < 0)
            return;

        AudioClip selectedClip = footstepClips[selectedIndex];
        if (selectedClip == null)
            return;

        PlayOneShot(selectedClip);
        AdjustFootstepProbabilities(selectedIndex);
    }

    /// <summary>
    /// Selects a populated clip using the current probability distribution.
    /// The probability of a clip is adjusted only after it has actually been played.
    /// </summary>
    private int SelectWeightedFootstepIndex()
    {
        if (footstepClips == null || footstepProbabilities == null || populatedFootstepClipCount == 0)
            return -1;

        float totalWeight = 0f;
        int lastPositiveIndex = -1;

        for (int i = 0; i < footstepClips.Length; i++)
        {
            if (footstepClips[i] == null || footstepProbabilities[i] <= 0f)
                continue;

            totalWeight += footstepProbabilities[i];
            lastPositiveIndex = i;
        }

        if (lastPositiveIndex < 0 || totalWeight <= Mathf.Epsilon)
        {
            EnsureFootstepProbabilities(forceRebuild: true);
            return SelectWeightedFootstepIndex();
        }

        float randomPoint = Random.value * totalWeight;
        float cumulativeWeight = 0f;

        for (int i = 0; i < footstepClips.Length; i++)
        {
            if (footstepClips[i] == null || footstepProbabilities[i] <= 0f)
                continue;

            cumulativeWeight += footstepProbabilities[i];
            if (randomPoint < cumulativeWeight)
                return i;
        }

        // Handles the extremely rare case where Random.value returns its upper endpoint.
        return lastPositiveIndex;
    }

    /// <summary>
    /// Reduces the played clip's probability by up to Probability Adjustment and shares
    /// the removed probability equally between all other populated clips. A clip at zero
    /// can recover when another clip is played and gives probability back to the group.
    /// </summary>
    private void AdjustFootstepProbabilities(int playedIndex)
    {
        if (probabilityAdjustment <= 0f || populatedFootstepClipCount <= 1 ||
            playedIndex < 0 || playedIndex >= footstepProbabilities.Length)
        {
            return;
        }

        float probabilityToRedistribute = Mathf.Min(
            probabilityAdjustment,
            footstepProbabilities[playedIndex]);

        if (probabilityToRedistribute <= Mathf.Epsilon)
            return;

        footstepProbabilities[playedIndex] -= probabilityToRedistribute;
        float sharePerOtherClip = probabilityToRedistribute / (populatedFootstepClipCount - 1);

        for (int i = 0; i < footstepClips.Length; i++)
        {
            if (i == playedIndex || footstepClips[i] == null)
                continue;

            footstepProbabilities[i] += sharePerOtherClip;
        }

        NormalizeFootstepProbabilities();
    }

    /// <summary>
    /// Creates an equal probability distribution for the currently populated clip slots.
    /// The snapshot lets the list be edited during Play Mode without stale probability data.
    /// </summary>
    private void EnsureFootstepProbabilities(bool forceRebuild = false)
    {
        int clipCount = footstepClips != null ? footstepClips.Length : 0;
        bool listUnchanged = !forceRebuild &&
                             probabilityClipSnapshot != null &&
                             footstepProbabilities != null &&
                             probabilityClipSnapshot.Length == clipCount &&
                             footstepProbabilities.Length == clipCount;

        if (listUnchanged)
        {
            for (int i = 0; i < clipCount; i++)
            {
                if (probabilityClipSnapshot[i] != footstepClips[i])
                {
                    listUnchanged = false;
                    break;
                }
            }
        }

        if (listUnchanged)
            return;

        probabilityClipSnapshot = new AudioClip[clipCount];
        footstepProbabilities = new float[clipCount];
        populatedFootstepClipCount = 0;

        for (int i = 0; i < clipCount; i++)
        {
            probabilityClipSnapshot[i] = footstepClips[i];
            if (footstepClips[i] != null)
                populatedFootstepClipCount++;
        }

        if (populatedFootstepClipCount == 0)
            return;

        float equalProbability = 1f / populatedFootstepClipCount;
        for (int i = 0; i < clipCount; i++)
        {
            if (footstepClips[i] != null)
                footstepProbabilities[i] = equalProbability;
        }
    }

    /// <summary>Corrects small floating-point drift while preserving zero-probability clips.</summary>
    private void NormalizeFootstepProbabilities()
    {
        float total = 0f;
        for (int i = 0; i < footstepProbabilities.Length; i++)
        {
            if (footstepClips[i] != null)
                total += footstepProbabilities[i];
        }

        if (total <= Mathf.Epsilon)
        {
            EnsureFootstepProbabilities(forceRebuild: true);
            return;
        }

        for (int i = 0; i < footstepProbabilities.Length; i++)
        {
            if (footstepClips[i] != null)
                footstepProbabilities[i] /= total;
        }
    }

    /// <summary>
    /// Selects one non-null clip uniformly. Used by the generic PlayRandomOneShot helper;
    /// footsteps use their separate adaptive weighted distribution.
    /// </summary>
    private static AudioClip SelectRandomClip(AudioClip[] clips)
    {
        if (clips == null || clips.Length == 0)
            return null;

        int validCount = 0;
        for (int i = 0; i < clips.Length; i++)
        {
            if (clips[i] != null)
                validCount++;
        }

        if (validCount == 0)
            return null;

        // Random.Range(int, int) excludes the upper bound. Select a populated slot,
        // then map the random ordinal back to the original array (which may contain nulls).
        int selectedOrdinal = Random.Range(0, validCount);
        int currentOrdinal = 0;

        for (int i = 0; i < clips.Length; i++)
        {
            if (clips[i] == null)
                continue;

            if (currentOrdinal == selectedOrdinal)
                return clips[i];

            currentOrdinal++;
        }

        return null;
    }

    private void ApplyAudioSourceSettings()
    {
        if (audioSource == null)
            return;

        audioSource.outputAudioMixerGroup = outputMixerGroup;
        audioSource.playOnAwake = false;
        audioSource.loop = false;
        audioSource.volume = 1f;
        audioSource.pitch = pitch;
        audioSource.spatialBlend = spatialBlend;
        audioSource.rolloffMode = rolloffMode;
        audioSource.minDistance = Mathf.Max(0.01f, minDistance);
        audioSource.maxDistance = Mathf.Max(audioSource.minDistance + 0.01f, maxDistance);
        audioSource.dopplerLevel = 0f;
        audioSource.priority = audioPriority;
    }

    private void ResetFootstepMovementState()
    {
        // Do not reset lastFootstepTime: the global cooldown must survive state changes.
        wasMoving = false;
        elapsedSinceLastStep = 0f;
        previousStepInterval = 0f;
        hasMovementTimestamp = false;
        hasGroundedTimestamp = false;
    }

    private void OnValidate()
    {
        volume = Mathf.Clamp01(volume);
        volumeVariation = Mathf.Clamp(volumeVariation, 0f, 0.5f);
        pitch = Mathf.Clamp(pitch, 0.1f, 3f);
        pitchVariation = Mathf.Clamp(pitchVariation, 0f, 0.5f);
        probabilityAdjustment = Mathf.Clamp(probabilityAdjustment, 0f, 0.5f);
        walkStepsPerSecond = Mathf.Max(0.1f, walkStepsPerSecond);
        runStepsPerSecond = Mathf.Max(0.1f, runStepsPerSecond);
        minimumMovementSpeed = Mathf.Max(0f, minimumMovementSpeed);
        minimumStepInterval = Mathf.Max(0.01f, minimumStepInterval);
        groundGracePeriod = Mathf.Max(0f, groundGracePeriod);
        movementGracePeriod = Mathf.Max(0f, movementGracePeriod);
        minimumTakeoffUpwardSpeed = Mathf.Max(0f, minimumTakeoffUpwardSpeed);
        minimumAirborneDuration = Mathf.Max(0f, minimumAirborneDuration);
        landingGroundConfirmationTime = Mathf.Max(0f, landingGroundConfirmationTime);
        landingVolumeMultiplier = Mathf.Clamp(landingVolumeMultiplier, 0f, 2f);
        landingPitchMultiplier = Mathf.Clamp(landingPitchMultiplier, 0.1f, 3f);
        minDistance = Mathf.Max(0.01f, minDistance);
        maxDistance = Mathf.Max(minDistance + 0.01f, maxDistance);

        if (Application.isPlaying)
        {
            EnsureFootstepProbabilities();
            if (audioSource != null)
                ApplyAudioSourceSettings();
        }
    }
}

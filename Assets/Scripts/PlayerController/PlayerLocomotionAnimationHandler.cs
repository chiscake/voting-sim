using UnityEngine;

/// <summary>
/// Drives the player's Quaternius Idle / Walk / Run Blend Tree.
/// The Animator is switched to the generated locomotion controller once when
/// the chosen character is spawned. Sit poses temporarily replace that
/// controller and restore it when the player stands up.
/// </summary>
public sealed class PlayerLocomotionAnimationHandler
{
    private const string ControllerResourcePath = "Animations/PlayerLocomotion";
    private const float IdleThresholdSpeed = 0.1f;
    private const float BlendChangeSpeed = 5f;

    private static readonly int SpeedParameterHash = Animator.StringToHash("Speed");

    private readonly PlayerController owner;
    private readonly Animator animator;
    private readonly bool hasSpeedParameter;
    private float currentBlendValue;

    public PlayerLocomotionAnimationHandler(PlayerController owner, Animator animator)
    {
        this.owner = owner;
        this.animator = animator;

        if (owner == null || animator == null)
            return;

        if (!animator.isHuman)
        {
            Debug.LogWarning("PlayerLocomotionAnimationHandler: the character Animator must use a Humanoid avatar.");
            return;
        }

        RuntimeAnimatorController controller = Resources.Load<RuntimeAnimatorController>(ControllerResourcePath);
        if (controller == null)
        {
            Debug.LogWarning(
                "PlayerLocomotionAnimationHandler: locomotion controller was not generated. " +
                "Open the project in Unity and check the Quaternius animation import.");
            return;
        }

        // Keep the character's own Humanoid Avatar; only the shared controller changes.
        animator.runtimeAnimatorController = controller;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

        hasSpeedParameter = HasSpeedParameter(animator);
        if (!hasSpeedParameter)
        {
            Debug.LogError("PlayerLocomotionAnimationHandler: the locomotion controller has no Float parameter named Speed.");
            return;
        }

        animator.SetFloat(SpeedParameterHash, 0f);
    }

    public void Update()
    {
        if (!hasSpeedParameter || owner == null || animator == null)
            return;

        // CharacterPoseDriver swaps to the baked sit controller, which has no Speed parameter.
        // Do not write Animator parameters while seated; Clear() restores this controller.
        if (owner.SitHandler != null && owner.SitHandler.IsSitting)
        {
            currentBlendValue = 0f;
            return;
        }

        if (owner.isPaused)
        {
            currentBlendValue = 0f;
            return;
        }

        float targetBlendValue = 0f;
        CharacterController characterController = owner.characterController;

        if (!owner.isDrawingMode &&
            characterController != null &&
            characterController.enabled &&
            characterController.isGrounded)
        {
            Vector3 planarVelocity = characterController.velocity;
            planarVelocity.y = 0f;

            // Use actual movement so pressing into a wall does not play a walk cycle.
            if (planarVelocity.sqrMagnitude >= IdleThresholdSpeed * IdleThresholdSpeed)
            {
                bool isRunning = owner.sprintAction != null &&
                                 owner.sprintAction.action != null &&
                                 owner.sprintAction.action.IsPressed();

                targetBlendValue = isRunning ? 2f : 1f;
            }
        }

        currentBlendValue = Mathf.MoveTowards(
            currentBlendValue,
            targetBlendValue,
            BlendChangeSpeed * Time.deltaTime);

        animator.SetFloat(SpeedParameterHash, currentBlendValue);
    }

    private static bool HasSpeedParameter(Animator targetAnimator)
    {
        AnimatorControllerParameter[] parameters = targetAnimator.parameters;
        for (int i = 0; i < parameters.Length; i++)
        {
            if (parameters[i].nameHash == SpeedParameterHash &&
                parameters[i].type == AnimatorControllerParameterType.Float)
            {
                return true;
            }
        }

        return false;
    }
}

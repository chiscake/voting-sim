using UnityEngine;

/// <summary>
/// Drives the player's Quaternius UAL1 locomotion and jump animations.
/// Sit poses temporarily replace the runtime controller and restore it when the player stands up.
/// </summary>
public sealed class PlayerLocomotionAnimationHandler
{
    private const string ControllerResourcePath = "Animations/PlayerLocomotion";
    private const float IdleThresholdSpeed = 0.1f;
    private const float BlendChangeSpeed = 5f;
    private const float MinimumJumpUpwardSpeed = 0.05f;

    private static readonly int SpeedParameterHash = Animator.StringToHash("Speed");
    private static readonly int JumpStartStateHash = Animator.StringToHash("Base Layer.Jump Start");
    private static readonly int IsGroundedParameterHash = Animator.StringToHash("IsGrounded");

    private readonly PlayerController owner;
    private readonly Animator animator;
    private readonly bool hasRequiredParameters;
    private float currentBlendValue;
    private bool wasGrounded;
    private bool hasGroundState;

    public float RunBlendWeight => Mathf.Clamp01(currentBlendValue - 1f);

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

        bool hasSpeed = HasParameter(animator, SpeedParameterHash, AnimatorControllerParameterType.Float);
        bool hasGrounded = HasParameter(animator, IsGroundedParameterHash, AnimatorControllerParameterType.Bool);
        hasRequiredParameters = hasSpeed && hasGrounded;

        if (!hasRequiredParameters)
        {
            Debug.LogError(
                "PlayerLocomotionAnimationHandler: the controller must contain Float Speed and " +
                "Bool IsGrounded parameters. Rebuild it from Tools/Voting Sim/Animations.");
            return;
        }

        animator.SetFloat(SpeedParameterHash, 0f);
        wasGrounded = IsCharacterGrounded();
        hasGroundState = true;
        animator.SetBool(IsGroundedParameterHash, wasGrounded);
    }

    public void Update()
    {
        if (!hasRequiredParameters || owner == null || animator == null)
            return;

        // CharacterPoseDriver swaps to the baked sit controller, which has no locomotion parameters.
        // Do not write Animator parameters while seated; Clear() restores this controller.
        if (owner.SitHandler != null && owner.SitHandler.IsSitting)
        {
            currentBlendValue = 0f;
            wasGrounded = IsCharacterGrounded();
            hasGroundState = true;
            return;
        }

        // Time.timeScale is zero while the phone is open. Leave the Animator frozen as-is.
        if (owner.isPaused)
        {
            currentBlendValue = 0f;
            return;
        }

        CharacterController characterController = owner.characterController;
        bool isGrounded = characterController != null &&
                          characterController.enabled &&
                          characterController.isGrounded;

        // Detect an actual take-off after CharacterController.Move(), rather than the input press.
        // This avoids treating the seated Space action (stand up) as a jump.
        if (hasGroundState && wasGrounded && !isGrounded &&
            characterController != null &&
            characterController.velocity.y > MinimumJumpUpwardSpeed)
        {
            // Force a fresh take-off animation even if Jump Start, Jump Loop, or Jump Land
            // is still playing (or the Animator is in a transition). Play resets its time
            // to zero and interrupts the current state immediately.
            animator.Play(JumpStartStateHash, 0, 0f);
        }

        animator.SetBool(IsGroundedParameterHash, isGrounded);
        wasGrounded = isGrounded;
        hasGroundState = true;

        // Scripted body movement (voting booth, cutscene) still drives the walk cycle while the
        // body lock is on; only sprinting requires normal player input.
        float targetBlendValue = 0f;
        if (isGrounded && characterController != null)
        {
            Vector3 planarVelocity = characterController.velocity;
            planarVelocity.y = 0f;

            // Use actual movement so pressing into a wall does not play a walk cycle.
            if (planarVelocity.sqrMagnitude >= IdleThresholdSpeed * IdleThresholdSpeed)
            {
                // Scripted body movement (voting booth, cutscene) is always a walk; never blend to sprint.
                bool isRunning = !owner.isDrawingMode &&
                                 owner.sprintAction != null &&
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

    private bool IsCharacterGrounded()
    {
        CharacterController characterController = owner != null ? owner.characterController : null;
        return characterController != null && characterController.enabled && characterController.isGrounded;
    }

    private static bool HasParameter(
        Animator targetAnimator,
        int parameterHash,
        AnimatorControllerParameterType parameterType)
    {
        AnimatorControllerParameter[] parameters = targetAnimator.parameters;
        for (int i = 0; i < parameters.Length; i++)
        {
            if (parameters[i].nameHash == parameterHash && parameters[i].type == parameterType)
                return true;
        }

        return false;
    }
}

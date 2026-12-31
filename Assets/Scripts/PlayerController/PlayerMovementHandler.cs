using UnityEngine;

public class PlayerMovementHandler
{
    private const float HeadBobBlendSpeed = 8f;

    private PlayerController owner;
    private Vector3 moveDirection = Vector3.zero;
    private float bobTimer = 0f;
    private float defaultCameraPosY = 0f;
    private float bobWeight = 0f;
    private float currentBobSpeed = 0f;
    private float currentBobAmount = 0f;

    public PlayerMovementHandler(PlayerController owner)
    {
        this.owner = owner;
        if (owner.mainCamera != null)
        {
            defaultCameraPosY = owner.mainCamera.transform.localPosition.y;
        }
    }

    public void Update()
    {
        if (owner.moveAction == null) return;

        // Seated: no walk / sprint / jump. Jump is consumed by PlayerSitHandler to stand.
        if (owner.SitHandler != null && owner.SitHandler.IsSitting)
        {
            moveDirection = Vector3.zero;
            return;
        }

        // A blocking dialogue removes input but gravity keeps applying.
        bool locked = PlayerFocusGate.BlocksGameplayLocomotion;
        Vector2 moveVector = locked ? Vector2.zero : owner.moveAction.action.ReadValue<Vector2>();
        bool isRunning = owner.sprintAction != null && owner.sprintAction.action.IsPressed();
        float currentSpeed = isRunning ? owner.runningSpeed : owner.walkSpeed;

        Vector3 forward = owner.transform.TransformDirection(Vector3.forward);
        Vector3 right = owner.transform.TransformDirection(Vector3.right);

        float verticalVelocity = moveDirection.y;
        Vector3 movement = (forward * (moveVector.y * currentSpeed)) + (right * (moveVector.x * currentSpeed));

        if (owner.characterController.isGrounded)
        {
            verticalVelocity = -0.5f;
            bool jumpAllowed = !locked && (owner.SitHandler == null || owner.SitHandler.CanJumpFromInput());
            if (jumpAllowed &&
                owner.jumpAction != null &&
                owner.jumpAction.action.IsPressed())
            {
                verticalVelocity = owner.jumpForce;
            }
        }
        else
        {
            verticalVelocity -= owner.gravity * Time.deltaTime;
        }

        moveDirection = movement;
        moveDirection.y = verticalVelocity;

        owner.characterController.Move(moveDirection * Time.deltaTime);
    }

    /// <summary>Clears the stored planar/vertical velocity so the player does not resume a jump or fall later.</summary>
    public void StopMotion()
    {
        moveDirection = Vector3.zero;
    }

    public void LateUpdate()
    {
        if (!owner.enableHeadBob || owner.mainCamera == null) return;

        // Seated camera height is owned by PlayerSitHandler — never touch it here.
        if (owner.SitHandler != null && owner.SitHandler.IsSitting)
        {
            ResetHeadBobState();
            // Sitting while moving freezes the lateral head-bob where it was (up to a few cm).
            // Clear only X; Y is owned by PlayerSitHandler, which then aligns X with the seated head.
            Vector3 seatedLocal = owner.mainCamera.transform.localPosition;
            seatedLocal.x = 0f;
            owner.mainCamera.transform.localPosition = seatedLocal;
            return;
        }

        bool isMoving = false;
        bool isRunning = false;
        if (!PlayerFocusGate.BlocksGameplayLocomotion &&
            owner.characterController.isGrounded && owner.moveAction != null)
        {
            Vector2 moveVector = owner.moveAction.action.ReadValue<Vector2>();
            isMoving = moveVector.sqrMagnitude > 0.1f;
            isRunning = isMoving && owner.sprintAction != null && owner.sprintAction.action.IsPressed();
        }

        float targetSpeed = isRunning ? owner.sprintBobSpeed : owner.walkBobSpeed;
        float targetAmount = isRunning ? owner.sprintBobAmount : owner.walkBobAmount;

        // Ease cadence/amplitude changes (walk <-> sprint) and fade the bob in/out smoothly.
        float blend = 1f - Mathf.Exp(-HeadBobBlendSpeed * Time.deltaTime);
        currentBobSpeed = Mathf.Lerp(currentBobSpeed, targetSpeed, blend);
        currentBobAmount = Mathf.Lerp(currentBobAmount, targetAmount, blend);
        bobWeight = Mathf.MoveTowards(bobWeight, isMoving ? 1f : 0f, Time.deltaTime * HeadBobBlendSpeed);

        if (bobWeight <= 0f)
        {
            currentBobSpeed = targetSpeed;
            currentBobAmount = targetAmount;
            bobTimer = 0f;
            ApplyHeadBobOffset(0f, 0f);
            return;
        }

        bobTimer += Time.deltaTime * currentBobSpeed;

        // One vertical bounce per step (Walk_Loop: 1.5 Hz, Sprint_Loop: 3 Hz); the lateral sway
        // runs at half that rate — once per stride (left + right foot), like the clips.
        float offsetY = Mathf.Sin(bobTimer) * currentBobAmount * bobWeight;
        float offsetX = Mathf.Cos(bobTimer * 0.5f) * (currentBobAmount * 0.5f) * bobWeight;
        ApplyHeadBobOffset(offsetX, offsetY);
    }

    private void ResetHeadBobState()
    {
        bobWeight = 0f;
        bobTimer = 0f;
        currentBobSpeed = 0f;
        currentBobAmount = 0f;
    }

    private void ApplyHeadBobOffset(float offsetX, float offsetY)
    {
        Vector3 local = owner.mainCamera.transform.localPosition;
        local.x = offsetX;
        local.y = defaultCameraPosY + offsetY;
        owner.mainCamera.transform.localPosition = local;
    }
}
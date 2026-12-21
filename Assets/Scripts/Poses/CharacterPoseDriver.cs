using UnityEngine;

/// <summary>
/// Holds a humanoid character in a reusable pose. Works on the player model
/// and on NPC instances. Sitting uses the Quaternius Sitting_Idle_Loop clip,
/// then fits hips to the seat and plants the feet. Relaxed sitting rests
/// both hands on the thighs with aligned wrists. Desk sitting folds the
/// hands onto optional hand targets.
/// </summary>
[DisallowMultipleComponent]
[ExecuteAlways]
[DefaultExecutionOrder(40)]
public class CharacterPoseDriver : MonoBehaviour
{
    [SerializeField] private RuntimeAnimatorController sitController;
    [SerializeField] private CharacterPoseId pose = CharacterPoseId.None;
    [SerializeField] private Transform leftHandTarget;
    [SerializeField] private Transform rightHandTarget;
    [SerializeField] private bool plantFeet = true;
    [SerializeField] private float footPlantY = 0.02f;
    [SerializeField] private bool restHandsOnLap;

    private Animator animator;
    private RuntimeAnimatorController previousController;
    private bool capturedPrevious;
    private float frozenTime = 0.35f;

    public CharacterPoseId CurrentPose => pose;

    public void SetSitController(RuntimeAnimatorController controller)
    {
        sitController = controller;
    }

    public void SetRestHandsOnLap(bool enabled)
    {
        restHandsOnLap = enabled;
    }

    public void Apply(CharacterPoseId nextPose)
    {
        Apply(nextPose, null, null);
    }

    public void Apply(CharacterPoseId nextPose, Transform leftHand, Transform rightHand)
    {
        leftHandTarget = leftHand;
        rightHandTarget = rightHand;
        pose = nextPose;
        Evaluate();
    }

    public void Clear()
    {
        pose = CharacterPoseId.None;
        leftHandTarget = null;
        rightHandTarget = null;
        RestoreAnimator();
    }

    /// <summary>
    /// Moves the character so the hips sit on <paramref name="seatSurfaceY"/>
    /// and the body faces <paramref name="facing"/>. Call after <see cref="Apply"/>.
    /// </summary>
    public void SeatHips(Vector3 seatPoint, Quaternion facing, float seatSurfaceY, float hipAboveSeat)
    {
        Evaluate();
        CacheAnimator();
        if (animator == null || !animator.isHuman)
            return;

        transform.rotation = facing;

        Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        if (hips == null)
            return;

        Vector3 delta = seatPoint - hips.position;
        delta.y = 0f;
        transform.position += delta;

        hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        float targetHipY = seatSurfaceY + hipAboveSeat;
        transform.position += Vector3.up * (targetHipY - hips.position.y);

        Evaluate();
    }

    public void Evaluate()
    {
        CacheAnimator();
        if (animator == null || !animator.isHuman)
            return;

        if (pose == CharacterPoseId.None)
        {
            RestoreAnimator();
            return;
        }

        if (sitController == null)
        {
            Debug.LogWarning("CharacterPoseDriver: sit controller is not assigned on " + name);
            return;
        }

        if (!capturedPrevious)
        {
            previousController = animator.runtimeAnimatorController;
            capturedPrevious = true;
        }

        animator.runtimeAnimatorController = sitController;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        animator.enabled = true;
        animator.Play(0, 0, frozenTime);
        animator.Update(0f);

        if (plantFeet)
            PlantFeet(pose == CharacterPoseId.SitAtDesk);

        if (pose == CharacterPoseId.SitRelaxed)
        {
            PlaceHandsOnLap();
            PlaceHandsOnLap();
            SettleHandOnLap(true);
            SettleHandOnLap(false);
        }

        if (pose == CharacterPoseId.SitAtDesk)
        {
            LeanTowardDesk();
            if (plantFeet)
                PlantFeet(true);
            for (int i = 0; i < 6; i++)
                PlaceHandsOnDesk();
        }
    }

    private void OnEnable()
    {
        if (pose != CharacterPoseId.None)
            Evaluate();
    }

    private void LateUpdate()
    {
        if (pose == CharacterPoseId.None)
            return;

        Evaluate();
    }

    private void CacheAnimator()
    {
        if (animator == null)
            animator = GetComponent<Animator>();
        if (animator == null)
            animator = GetComponentInChildren<Animator>();
    }

    private void RestoreAnimator()
    {
        CacheAnimator();
        if (animator == null || !capturedPrevious)
            return;

        animator.runtimeAnimatorController = previousController;
        animator.Rebind();
        animator.Update(0f);
        capturedPrevious = false;
    }

    private void PlantFeet(bool tuckUnderSeat)
    {
        Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        PlantOneFoot(HumanBodyBones.LeftFoot, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, hips, -1f, tuckUnderSeat);
        PlantOneFoot(HumanBodyBones.RightFoot, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, hips, 1f, tuckUnderSeat);
    }

    private void PlantOneFoot(
        HumanBodyBones footBone,
        HumanBodyBones upperBone,
        HumanBodyBones lowerBone,
        Transform hips,
        float side,
        bool tuckUnderSeat)
    {
        Transform foot = animator.GetBoneTransform(footBone);
        if (foot == null)
            return;

        Vector3 target = foot.position;
        if (tuckUnderSeat && hips != null)
        {
            // Keep desk sitters' shoes on the near side of the desk front.
            target = hips.position + transform.forward * 0.20f + transform.right * (0.11f * side);
        }

        target.y = footPlantY;
        SolveLeg(
            animator.GetBoneTransform(upperBone),
            animator.GetBoneTransform(lowerBone),
            foot,
            target);
    }

    private void LeanTowardDesk()
    {
        Transform spine = animator.GetBoneTransform(HumanBodyBones.Spine);
        if (spine == null)
            return;

        spine.rotation = Quaternion.AngleAxis(16f, transform.right) * spine.rotation;
    }

    private void PlaceHandsOnLap()
    {
        Transform leftThigh = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
        Transform rightThigh = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
        Transform leftKnee = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
        Transform rightKnee = animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
        if (leftThigh != null && leftKnee != null)
        {
            Vector3 target = Vector3.Lerp(leftThigh.position, leftKnee.position, 0.62f) + Vector3.up * 0.045f;
            SolveArm(
                animator.GetBoneTransform(HumanBodyBones.LeftUpperArm),
                animator.GetBoneTransform(HumanBodyBones.LeftLowerArm),
                animator.GetBoneTransform(HumanBodyBones.LeftHand),
                target,
                transform.right * -1f + Vector3.down * 0.2f);
        }

        if (rightThigh != null && rightKnee != null)
        {
            Vector3 target = Vector3.Lerp(rightThigh.position, rightKnee.position, 0.62f) + Vector3.up * 0.045f;
            SolveArm(
                animator.GetBoneTransform(HumanBodyBones.RightUpperArm),
                animator.GetBoneTransform(HumanBodyBones.RightLowerArm),
                animator.GetBoneTransform(HumanBodyBones.RightHand),
                target,
                transform.right + Vector3.down * 0.2f);
        }
    }

    private void SettleHandOnLap(bool left)
    {
        Transform hand = animator.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
        Transform index = animator.GetBoneTransform(left ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal);
        Transform middle = animator.GetBoneTransform(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
        Transform middleNext = animator.GetBoneTransform(left ? HumanBodyBones.LeftMiddleIntermediate : HumanBodyBones.RightMiddleIntermediate);
        Transform little = animator.GetBoneTransform(left ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal);
        Transform thigh = animator.GetBoneTransform(left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg);
        Transform knee = animator.GetBoneTransform(left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
        if (hand == null || middle == null || thigh == null || knee == null)
            return;

        TwistPalmTowardThigh(hand, index, middle, little, thigh);
        CloseFingersAlongThigh(left, middle, middleNext, thigh, knee);
    }

    private static void TwistPalmTowardThigh(
        Transform hand,
        Transform index,
        Transform middle,
        Transform little,
        Transform thigh)
    {
        Vector3 finger = middle.position - hand.position;
        if (finger.sqrMagnitude < 0.000001f)
            return;
        finger.Normalize();

        Vector3 across = hand.right;
        if (index != null && little != null)
        {
            Vector3 span = index.position - little.position;
            if (span.sqrMagnitude > 0.000001f)
                across = span.normalized;
        }

        Vector3 palm = Vector3.Cross(finger, across);
        if (palm.sqrMagnitude < 0.000001f)
            return;
        palm.Normalize();

        Vector3 toThigh = thigh.position - hand.position;
        if (toThigh.sqrMagnitude < 0.000001f)
            toThigh = Vector3.down;
        if (Vector3.Dot(palm, toThigh) < 0f)
            palm = -palm;

        Vector3 palmFlat = Vector3.ProjectOnPlane(palm, finger);
        Vector3 desired = Vector3.ProjectOnPlane((toThigh.normalized + Vector3.down).normalized, finger);
        if (palmFlat.sqrMagnitude < 0.0001f || desired.sqrMagnitude < 0.0001f)
            return;

        hand.rotation = Quaternion.FromToRotation(palmFlat.normalized, desired.normalized) * hand.rotation;
    }

    private void CloseFingersAlongThigh(
        bool left,
        Transform middle,
        Transform middleNext,
        Transform thigh,
        Transform knee)
    {
        Vector3 along = knee.position - thigh.position;
        along.y = 0f;
        if (along.sqrMagnitude < 0.0001f)
            along = transform.forward;
        along.Normalize();

        Vector3 target = along;
        AimBone(middle, middleNext, target);

        HumanBodyBones[] proximals = left
            ? new[]
            {
                HumanBodyBones.LeftIndexProximal,
                HumanBodyBones.LeftRingProximal,
                HumanBodyBones.LeftLittleProximal
            }
            : new[]
            {
                HumanBodyBones.RightIndexProximal,
                HumanBodyBones.RightRingProximal,
                HumanBodyBones.RightLittleProximal
            };
        HumanBodyBones[] intermediates = left
            ? new[]
            {
                HumanBodyBones.LeftIndexIntermediate,
                HumanBodyBones.LeftRingIntermediate,
                HumanBodyBones.LeftLittleIntermediate
            }
            : new[]
            {
                HumanBodyBones.RightIndexIntermediate,
                HumanBodyBones.RightRingIntermediate,
                HumanBodyBones.RightLittleIntermediate
            };

        for (int i = 0; i < proximals.Length; i++)
        {
            AimBone(
                animator.GetBoneTransform(proximals[i]),
                animator.GetBoneTransform(intermediates[i]),
                target);
        }
    }

    private static void AimBone(Transform proximal, Transform next, Vector3 direction)
    {
        if (proximal == null || next == null)
            return;

        Vector3 current = next.position - proximal.position;
        if (current.sqrMagnitude < 0.000001f || direction.sqrMagnitude < 0.000001f)
            return;

        proximal.rotation = Quaternion.FromToRotation(current.normalized, direction.normalized) * proximal.rotation;
    }

    private void PlaceHandsOnDesk()
    {
        if (leftHandTarget != null)
        {
            SolveArm(
                animator.GetBoneTransform(HumanBodyBones.LeftUpperArm),
                animator.GetBoneTransform(HumanBodyBones.LeftLowerArm),
                animator.GetBoneTransform(HumanBodyBones.LeftHand),
                leftHandTarget.position,
                transform.right * -1f + transform.forward * 0.2f + Vector3.down * 0.4f);
        }

        if (rightHandTarget != null)
        {
            SolveArm(
                animator.GetBoneTransform(HumanBodyBones.RightUpperArm),
                animator.GetBoneTransform(HumanBodyBones.RightLowerArm),
                animator.GetBoneTransform(HumanBodyBones.RightHand),
                rightHandTarget.position,
                transform.right + transform.forward * 0.2f + Vector3.down * 0.4f);
        }
    }

    private static void SolveLeg(Transform upper, Transform lower, Transform foot, Vector3 target)
    {
        SolveTwoBone(upper, lower, foot, target, Vector3.up);
    }

    private static void SolveArm(Transform upper, Transform lower, Transform hand, Vector3 target, Vector3 hint)
    {
        SolveTwoBone(upper, lower, hand, target, hint);
    }

    // Analytic two-bone IK. Hint keeps knees forward and elbows out.
    private static void SolveTwoBone(Transform upper, Transform lower, Transform end, Vector3 target, Vector3 hint)
    {
        if (upper == null || lower == null || end == null)
            return;

        Vector3 root = upper.position;
        float upperLen = Vector3.Distance(root, lower.position);
        float lowerLen = Vector3.Distance(lower.position, end.position);
        if (upperLen < 0.001f || lowerLen < 0.001f)
            return;

        Vector3 toTarget = target - root;
        float dist = Mathf.Clamp(toTarget.magnitude, 0.02f, upperLen + lowerLen - 0.001f);
        Vector3 dir = toTarget.sqrMagnitude > 0.0001f ? toTarget.normalized : upper.forward;

        float cos = (upperLen * upperLen + dist * dist - lowerLen * lowerLen) / (2f * upperLen * dist);
        float angle = Mathf.Acos(Mathf.Clamp(cos, -1f, 1f));

        Vector3 axis = Vector3.Cross(dir, hint);
        if (axis.sqrMagnitude < 0.0001f)
            axis = Vector3.Cross(dir, Vector3.right);
        axis.Normalize();

        Vector3 bendDir = Quaternion.AngleAxis(angle * Mathf.Rad2Deg, axis) * dir;
        Vector3 knee = root + bendDir * upperLen;

        RotateBoneToward(upper, lower.position, knee);
        RotateBoneToward(lower, end.position, target);
    }

    private static void RotateBoneToward(Transform bone, Vector3 currentEnd, Vector3 desiredEnd)
    {
        Vector3 from = currentEnd - bone.position;
        Vector3 to = desiredEnd - bone.position;
        if (from.sqrMagnitude < 0.000001f || to.sqrMagnitude < 0.000001f)
            return;

        bone.rotation = Quaternion.FromToRotation(from, to) * bone.rotation;
    }
}

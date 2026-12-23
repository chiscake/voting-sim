using UnityEngine;

/// <summary>
/// Holds a humanoid character in a reusable pose. Works on the player model
/// and on NPC instances. Sitting uses the Quaternius Sitting_Idle_Loop clip,
/// then fits hips to the seat and plants the feet. Relaxed sitting rests
/// both hands on the thighs, or on optional hand targets when they are
/// assigned. Desk sitting folds the hands onto optional hand targets.
/// Optional LowerArm handles place the elbows, and optional Hips and Chest
/// handles set those bones before the hands are solved again.
/// Optional LowerLeg handles place the knees after the feet are planted:
/// the thigh turns so the knee points at the handle, the shin keeps the
/// direction it had relative to the knee before, so the foot follows the
/// knee, and a planted foot is put back at its planted height and leveled again.
/// Wrists are straightened onto the forearm because the sit clip
/// retargets a sharp bend into the right hand.
/// After the clip, the head is leveled so the character looks straight ahead.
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
    [SerializeField] private Transform leftLowerArmTarget;
    [SerializeField] private Transform rightLowerArmTarget;
    [SerializeField] private Transform hipsTarget;
    [SerializeField] private Transform chestTarget;
    [SerializeField, Tooltip("Optional left knee handle. Unassigned keeps the planted leg unchanged.")] private Transform leftLowerLegTarget;
    [SerializeField, Tooltip("Optional right knee handle. Unassigned keeps the planted leg unchanged.")] private Transform rightLowerLegTarget;
    [SerializeField] private bool plantFeet = true;
    [SerializeField] private float footPlantY = 0.02f;
    [SerializeField, Tooltip("Toe lift above horizontal after planting, degrees.")] private float footLevelPitch = 3f;
    [SerializeField, Tooltip("Forward spine lean in SitAtDesk, degrees.")] private float deskLeanAngle = 4f;
    [SerializeField, Tooltip("Straighten and level all five fingers to the desk plane in SitAtDesk.")] private bool flattenFingersOnDesk = true;
    [SerializeField, Tooltip("How far below the wrist bone center the leveled fingertips sit, meters.")] private float deskFingerTipDrop = 0.012f;
    [SerializeField] private bool restHandsOnLap;
    [SerializeField, Tooltip("Mirror both feet across the character's local x = 0 plane: ankle positions and toe directions. Off keeps the pose unchanged.")]
    private bool symmetrizeFeet = false;
    [SerializeField, Tooltip("With Symmetrize Feet on, use the right foot as the sample instead of the left one.")]
    private bool symmetrizeFeetFromRight = false;

    private Animator animator;
    private RuntimeAnimatorController previousController;
    private bool capturedPrevious;
    private float frozenTime = 0.35f;
    private Transform[] fingerBones;

    public CharacterPoseId CurrentPose => pose;

    public bool SymmetrizeFeet => symmetrizeFeet;
    public bool SymmetrizeFeetFromRight => symmetrizeFeetFromRight;

    /// <summary>Handles assigned to this driver (hands, elbows, hips, chest, knees), for pose-group lookups.</summary>
    public Transform[] PoseHandles => new[]
    {
        leftHandTarget, rightHandTarget,
        leftLowerArmTarget, rightLowerArmTarget,
        hipsTarget, chestTarget,
        leftLowerLegTarget, rightLowerLegTarget
    };

    /// <summary>
    /// Turns foot mirroring on or off. The sample foot stays as the pose put it,
    /// the other foot gets its mirrored ankle position and toe direction.
    /// </summary>
    public void SetSymmetrizeFeet(bool enabled, bool fromRight)
    {
        symmetrizeFeet = enabled;
        symmetrizeFeetFromRight = fromRight;
        if (pose != CharacterPoseId.None)
            Evaluate();
    }

    public void SetSitController(RuntimeAnimatorController controller)
    {
        sitController = controller;
    }

    public void SetRestHandsOnLap(bool enabled)
    {
        restHandsOnLap = enabled;
    }

    public void SetLowerArmTargets(Transform leftLowerArm, Transform rightLowerArm)
    {
        leftLowerArmTarget = leftLowerArm;
        rightLowerArmTarget = rightLowerArm;
        Evaluate();
    }

    public void SetBodyTargets(Transform hips, Transform chest)
    {
        hipsTarget = hips;
        chestTarget = chest;
        Evaluate();
    }

    public void SetLowerLegTargets(Transform leftLowerLeg, Transform rightLowerLeg)
    {
        leftLowerLegTarget = leftLowerLeg;
        rightLowerLegTarget = rightLowerLeg;
        Evaluate();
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

    /// <summary>
    /// Applies a sit pose whose hand, elbow, hips, and chest handles were baked from PoseTest.
    /// </summary>
    public void ApplyBakedSit(
        CharacterPoseId nextPose,
        Transform leftHand,
        Transform rightHand,
        Transform leftLowerArm,
        Transform rightLowerArm,
        Transform hips,
        Transform chest)
    {
        ApplyBakedSit(nextPose, leftHand, rightHand, leftLowerArm, rightLowerArm, hips, chest, null, null);
    }

    /// <summary>
    /// Applies a baked sit pose that also carries optional knee handles.
    /// Null knee handles keep the planted legs unchanged.
    /// </summary>
    public void ApplyBakedSit(
        CharacterPoseId nextPose,
        Transform leftHand,
        Transform rightHand,
        Transform leftLowerArm,
        Transform rightLowerArm,
        Transform hips,
        Transform chest,
        Transform leftLowerLeg,
        Transform rightLowerLeg)
    {
        leftHandTarget = leftHand;
        rightHandTarget = rightHand;
        leftLowerArmTarget = leftLowerArm;
        rightLowerArmTarget = rightLowerArm;
        hipsTarget = hips;
        chestTarget = chest;
        leftLowerLegTarget = leftLowerLeg;
        rightLowerLegTarget = rightLowerLeg;
        pose = nextPose;
        Evaluate();
    }

    public void Clear()
    {
        pose = CharacterPoseId.None;
        leftHandTarget = null;
        rightHandTarget = null;
        leftLowerArmTarget = null;
        rightLowerArmTarget = null;
        hipsTarget = null;
        chestTarget = null;
        leftLowerLegTarget = null;
        rightLowerLegTarget = null;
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

        // Keep the sit clip's finger locals. World-space aiming twists the
        // Quaternius finger bones off their authored axes.
        CacheFingerBones();
        Quaternion[] clipFingers = CaptureFingerLocals();

        ApplyBoneHandle(hipsTarget, animator.GetBoneTransform(HumanBodyBones.Hips));

        if (plantFeet)
            PlantFeet(pose == CharacterPoseId.SitAtDesk);

        ApplyLowerLegHandles();

        if (pose == CharacterPoseId.SitRelaxed)
        {
            ApplyBoneHandle(chestTarget, ResolveChestBone());
            PlaceHandsOnLap();
            PlaceHandsOnLap();
            StraightenWrist(true);
            StraightenWrist(false);
            SettleHandOnLap(true);
            SettleHandOnLap(false);
            ApplyHandRotation(true, leftHandTarget);
            ApplyHandRotation(false, rightHandTarget);
        }

        if (pose == CharacterPoseId.SitAtDesk)
        {
            LeanTowardDesk();
            ApplyBoneHandle(chestTarget, ResolveChestBone());
            if (plantFeet)
            {
                PlantFeet(true);
                ApplyLowerLegHandles();
            }
            for (int i = 0; i < 6; i++)
                PlaceHandsOnDesk();
            StraightenWrist(true);
            StraightenWrist(false);
            SettlePalmDown(true);
            SettlePalmDown(false);
            ApplyHandRotation(true, leftHandTarget);
            ApplyHandRotation(false, rightHandTarget);
        }

        if (symmetrizeFeet)
            SymmetrizeFeetAcrossCenter();

        RestoreFingerLocals(clipFingers);
        if (pose == CharacterPoseId.SitAtDesk && flattenFingersOnDesk)
            FlattenFingersForDesk();
        LookStraightAhead();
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
        LevelFoot(foot);
    }

    // Knee handles run after foot planting. The thigh turns toward the handle,
    // which carries the shin and the foot along, and the shin keeps its previous
    // direction, so the foot moves together with the knee instead of staying put.
    private void ApplyLowerLegHandles()
    {
        ApplyOneLowerLegHandle(true, leftLowerLegTarget);
        ApplyOneLowerLegHandle(false, rightLowerLegTarget);
    }

    private void ApplyOneLowerLegHandle(bool left, Transform kneeHandle)
    {
        if (kneeHandle == null)
            return;

        Transform upper = animator.GetBoneTransform(left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg);
        Transform lower = animator.GetBoneTransform(left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
        Transform foot = animator.GetBoneTransform(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
        if (upper == null || lower == null || foot == null)
            return;

        float upperLen = Vector3.Distance(upper.position, lower.position);
        if (upperLen < 0.001f)
            return;

        Vector3 toKnee = kneeHandle.position - upper.position;
        if (toKnee.sqrMagnitude < 0.000001f)
            toKnee = lower.position - upper.position;
        if (toKnee.sqrMagnitude < 0.000001f)
            return;

        // Shin relative to the knee before the knee moves, and the planted foot orientation.
        Vector3 shinBefore = foot.position - lower.position;
        // The height the ankle was planted at (the ankle bone sits above footPlantY).
        float plantedFootY = foot.position.y;
        Quaternion footRotationBefore = foot.rotation;

        Vector3 kneeTarget = upper.position + toKnee.normalized * upperLen;
        RotateBoneToward(upper, lower.position, kneeTarget);

        Vector3 footTarget = plantFeet
            ? PlantedFootTargetForShin(lower.position, shinBefore, plantedFootY)
            : lower.position + shinBefore;
        RotateBoneToward(lower, foot.position, footTarget);

        // Turning the thigh and shin can twist the foot; keep the orientation it had before.
        foot.rotation = footRotationBefore;
        if (plantFeet)
            LevelFoot(foot);
    }

    // Foot back at its planted height under the new knee: keep the horizontal
    // direction the shin had before, and tilt the shin so the ankle reaches that height.
    // If the knee is too high for the shin to reach it, the shin hangs straight down.
    private Vector3 PlantedFootTargetForShin(Vector3 knee, Vector3 shinBefore, float plantedFootY)
    {
        float shinLen = shinBefore.magnitude;
        if (shinLen < 0.001f)
            return knee + shinBefore;

        float drop = knee.y - plantedFootY;
        if (drop >= shinLen)
            return knee + Vector3.down * shinLen;

        if (drop <= -shinLen)
            return knee + Vector3.up * shinLen;

        Vector3 horizontal = new Vector3(shinBefore.x, 0f, shinBefore.z);
        if (horizontal.sqrMagnitude < 0.000001f)
            horizontal = new Vector3(transform.forward.x, 0f, transform.forward.z);
        if (horizontal.sqrMagnitude < 0.000001f)
            horizontal = Vector3.forward;
        horizontal.Normalize();

        float horizontalLen = Mathf.Sqrt(Mathf.Max(0f, shinLen * shinLen - drop * drop));
        return new Vector3(knee.x, plantedFootY, knee.z) + horizontal * horizontalLen;
    }

    // Lay the sole flat on the floor: the Quaternius foot bone's local +Y points to the toes.
    // Keep the foot's yaw, drop the clip's pitch, then tilt the toes up by footLevelPitch.
    private void LevelFoot(Transform foot)
    {
        Vector3 toToes = foot.rotation * Vector3.up;
        Vector3 flat = new Vector3(toToes.x, 0f, toToes.z);
        if (flat.sqrMagnitude < 0.0001f)
            flat = new Vector3(transform.forward.x, 0f, transform.forward.z);
        flat.Normalize();
        Vector3 desired = Quaternion.AngleAxis(-footLevelPitch, Vector3.Cross(Vector3.up, flat).normalized) * flat;
        foot.rotation = Quaternion.FromToRotation(toToes, desired) * foot.rotation;
    }

    // Mirrors the slave foot from the sample foot across the character's local x = 0 plane.
    // The ankle is moved to the mirrored position by turning the shin (the knee stays),
    // then the foot gets the mirrored orientation, so the toes point the mirrored way.
    private void SymmetrizeFeetAcrossCenter()
    {
        bool masterLeft = !symmetrizeFeetFromRight;
        Transform masterFoot = animator.GetBoneTransform(masterLeft ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
        Transform slaveFoot = animator.GetBoneTransform(masterLeft ? HumanBodyBones.RightFoot : HumanBodyBones.LeftFoot);
        Transform slaveLower = animator.GetBoneTransform(masterLeft ? HumanBodyBones.RightLowerLeg : HumanBodyBones.LeftLowerLeg);
        if (masterFoot == null || slaveFoot == null)
            return;

        Vector3 masterLocal = transform.InverseTransformPoint(masterFoot.position);
        Vector3 mirroredAnkle = transform.TransformPoint(new Vector3(-masterLocal.x, masterLocal.y, masterLocal.z));
        if (slaveLower != null && (slaveFoot.position - mirroredAnkle).sqrMagnitude > 0.00000001f)
            RotateBoneToward(slaveLower, slaveFoot.position, mirroredAnkle);

        // Reflect the orientation: R' = M * R * M with M = diag(-1, 1, 1) in character space.
        Quaternion masterLocalRotation = Quaternion.Inverse(transform.rotation) * masterFoot.rotation;
        Matrix4x4 mirror = Matrix4x4.Scale(new Vector3(-1f, 1f, 1f));
        Matrix4x4 mirrored = mirror * Matrix4x4.Rotate(masterLocalRotation) * mirror;
        slaveFoot.rotation = transform.rotation * mirrored.rotation;
    }

    private void LookStraightAhead()
    {
        Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
        if (head == null)
            return;

        Transform neck = animator.GetBoneTransform(HumanBodyBones.Neck);
        Transform pivot = neck != null ? neck : head;

        Vector3 desired = transform.forward;
        desired.y = 0f;
        if (desired.sqrMagnitude < 0.0001f)
            desired = Vector3.forward;
        desired.Normalize();

        Vector3 flatFace = Vector3.ProjectOnPlane(head.forward, Vector3.up);
        if (flatFace.sqrMagnitude > 0.0001f)
        {
            float yaw = Vector3.SignedAngle(flatFace.normalized, desired, Vector3.up);
            pivot.rotation = Quaternion.AngleAxis(yaw, Vector3.up) * pivot.rotation;
        }

        Vector3 face = head.forward;
        Vector3 levelFace = Vector3.ProjectOnPlane(face, Vector3.up);
        if (levelFace.sqrMagnitude > 0.0001f)
        {
            levelFace.Normalize();
            Vector3 pitchAxis = Vector3.Cross(face, levelFace);
            if (pitchAxis.sqrMagnitude > 0.0001f)
            {
                float pitch = Vector3.SignedAngle(face, levelFace, pitchAxis.normalized);
                pivot.rotation = Quaternion.AngleAxis(pitch, pitchAxis.normalized) * pivot.rotation;
            }
        }

        Vector3 uprightUp = Vector3.ProjectOnPlane(Vector3.up, head.forward);
        Vector3 currentUp = Vector3.ProjectOnPlane(head.up, head.forward);
        if (uprightUp.sqrMagnitude > 0.0001f && currentUp.sqrMagnitude > 0.0001f)
        {
            float roll = Vector3.SignedAngle(currentUp.normalized, uprightUp.normalized, head.forward);
            pivot.rotation = Quaternion.AngleAxis(roll, head.forward) * pivot.rotation;
        }
    }

    private void LeanTowardDesk()
    {
        Transform spine = animator.GetBoneTransform(HumanBodyBones.Spine);
        if (spine == null)
            return;

        spine.rotation = Quaternion.AngleAxis(deskLeanAngle, transform.right) * spine.rotation;
    }

    private void PlaceHandsOnLap()
    {
        PlaceOneHandOnLap(true, leftHandTarget);
        PlaceOneHandOnLap(false, rightHandTarget);
    }

    private void PlaceOneHandOnLap(bool left, Transform handTarget)
    {
        Vector3 target;
        if (handTarget != null)
        {
            target = handTarget.position;
        }
        else
        {
            Transform thigh = animator.GetBoneTransform(left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg);
            Transform knee = animator.GetBoneTransform(left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
            if (thigh == null || knee == null)
                return;

            target = Vector3.Lerp(thigh.position, knee.position, 0.62f) + Vector3.up * 0.045f;
        }

        SolveArmToTarget(
            left,
            target,
            (left ? transform.right * -1f : transform.right) + Vector3.down * 0.2f);
    }

    private void SettleHandOnLap(bool left)
    {
        Transform hand = animator.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
        Transform index = animator.GetBoneTransform(left ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal);
        Transform middle = animator.GetBoneTransform(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
        Transform little = animator.GetBoneTransform(left ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal);
        Transform thigh = animator.GetBoneTransform(left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg);
        if (hand == null || middle == null || thigh == null)
            return;

        TwistPalmTowardThigh(hand, index, middle, little, thigh);
    }

    private void SettlePalmDown(bool left)
    {
        Transform hand = animator.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
        Transform index = animator.GetBoneTransform(left ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal);
        Transform middle = animator.GetBoneTransform(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
        Transform little = animator.GetBoneTransform(left ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal);
        if (hand == null || middle == null)
            return;

        TwistPalmToward(hand, index, middle, little, hand.position + Vector3.down);
    }

    // Turns the wrist by the hand handle's rotation relative to its parent,
    // around the same world axes the Scene View rotate gizmo shows.
    // An identity handle leaves the solved hand unchanged.
    private void ApplyHandRotation(bool left, Transform handTarget)
    {
        if (handTarget == null)
            return;

        Transform hand = animator.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
        if (hand == null)
            return;

        Quaternion parentRotation = handTarget.parent != null ? handTarget.parent.rotation : Quaternion.identity;
        Quaternion worldDelta = handTarget.rotation * Quaternion.Inverse(parentRotation);
        hand.rotation = worldDelta * hand.rotation;
    }

    // The sit clip retargets a sharp bend into the right wrist. Keep the
    // forearm aim from IK and swing the hand back onto that line.
    private void StraightenWrist(bool left)
    {
        Transform hand = animator.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
        Transform lower = animator.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
        Transform middle = animator.GetBoneTransform(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
        if (hand == null || lower == null || middle == null)
            return;

        Vector3 forearm = hand.position - lower.position;
        Vector3 finger = middle.position - hand.position;
        if (forearm.sqrMagnitude < 0.000001f || finger.sqrMagnitude < 0.000001f)
            return;

        Vector3 desired = (forearm.normalized + Vector3.down * 0.08f).normalized;
        hand.rotation = Quaternion.FromToRotation(finger.normalized, desired) * hand.rotation;
    }

    private void CacheFingerBones()
    {
        if (fingerBones != null && fingerBones.Length > 0 && fingerBones[0] != null)
            return;

        var bones = new System.Collections.Generic.List<Transform>();
        CollectFingerBones(animator.transform, bones);
        fingerBones = bones.ToArray();
    }

    private Quaternion[] CaptureFingerLocals()
    {
        var locals = new Quaternion[fingerBones.Length];
        for (int i = 0; i < fingerBones.Length; i++)
            locals[i] = fingerBones[i] != null ? fingerBones[i].localRotation : Quaternion.identity;
        return locals;
    }

    private void FlattenFingersForDesk()
    {
        FlattenHandFingers(animator.GetBoneTransform(HumanBodyBones.LeftHand));
        FlattenHandFingers(animator.GetBoneTransform(HumanBodyBones.RightHand));
    }

    private void FlattenHandFingers(Transform hand)
    {
        if (hand == null)
            return;

        float targetY = hand.position.y - deskFingerTipDrop;
        for (int i = 0; i < hand.childCount; i++)
        {
            Transform root = hand.GetChild(i);
            if (!IsFingerBoneName(root.name))
                continue;

            Vector3 rootDir = root.up;
            Transform prev = root;
            Transform cur = root.childCount > 0 ? root.GetChild(0) : null;
            float lastSegLen = 0.025f;
            while (cur != null)
            {
                float segLen = Vector3.Distance(prev.position, cur.position);
                if (segLen > 0.001f)
                    lastSegLen = segLen;
                cur.rotation = Quaternion.FromToRotation(cur.up, rootDir) * cur.rotation;
                prev = cur;
                cur = cur.childCount > 0 ? cur.GetChild(0) : null;
            }

            Vector3 tipPos = prev.position + rootDir * (lastSegLen * 0.85f);
            Vector3 toTip = tipPos - root.position;
            float len = toTip.magnitude;
            if (len < 0.005f)
                continue;

            Vector3 flat = new Vector3(toTip.x, 0f, toTip.z);
            if (flat.sqrMagnitude < 0.00001f)
                continue;
            flat.Normalize();

            float dy = Mathf.Clamp(targetY - root.position.y, -len * 0.7f, len * 0.7f);
            float horiz = Mathf.Sqrt(Mathf.Max(0.0001f, len * len - dy * dy));
            Vector3 desired = (flat * horiz + Vector3.up * dy).normalized;

            root.rotation = Quaternion.FromToRotation(toTip.normalized, desired) * root.rotation;
        }
    }
    private void RestoreFingerLocals(Quaternion[] locals)
    {
        if (fingerBones == null || locals == null)
            return;

        int count = Mathf.Min(fingerBones.Length, locals.Length);
        for (int i = 0; i < count; i++)
        {
            if (fingerBones[i] != null)
                fingerBones[i].localRotation = locals[i];
        }
    }

    private static void CollectFingerBones(Transform root, System.Collections.Generic.List<Transform> bones)
    {
        if (root == null)
            return;

        if (IsFingerBoneName(root.name))
            bones.Add(root);

        for (int i = 0; i < root.childCount; i++)
            CollectFingerBones(root.GetChild(i), bones);
    }

    private static bool IsFingerBoneName(string boneName)
    {
        return boneName.Contains("Thumb")
            || boneName.Contains("Index")
            || boneName.Contains("Middle")
            || boneName.Contains("Ring")
            || boneName.Contains("Little")
            || boneName.Contains("Pinky");
    }

    private static void TwistPalmTowardThigh(
        Transform hand,
        Transform index,
        Transform middle,
        Transform little,
        Transform thigh)
    {
        TwistPalmToward(hand, index, middle, little, thigh.position);
    }

    private static void TwistPalmToward(
        Transform hand,
        Transform index,
        Transform middle,
        Transform little,
        Vector3 target)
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

        Vector3 toTarget = target - hand.position;
        if (toTarget.sqrMagnitude < 0.000001f)
            toTarget = Vector3.down;
        if (Vector3.Dot(palm, toTarget) < 0f)
            palm = -palm;

        Vector3 palmFlat = Vector3.ProjectOnPlane(palm, finger);
        Vector3 desired = Vector3.ProjectOnPlane((toTarget.normalized + Vector3.down).normalized, finger);
        if (palmFlat.sqrMagnitude < 0.0001f || desired.sqrMagnitude < 0.0001f)
            return;

        hand.rotation = Quaternion.FromToRotation(palmFlat.normalized, desired.normalized) * hand.rotation;
    }

    private void PlaceHandsOnDesk()
    {
        if (leftHandTarget != null)
        {
            SolveArmToTarget(
                true,
                leftHandTarget.position,
                transform.right * -1f + transform.forward * 0.2f + Vector3.down * 0.4f);
        }

        if (rightHandTarget != null)
        {
            SolveArmToTarget(
                false,
                rightHandTarget.position,
                transform.right + transform.forward * 0.2f + Vector3.down * 0.4f);
        }
    }

    private void SolveArmToTarget(bool left, Vector3 handTarget, Vector3 fallbackHint)
    {
        Transform upper = animator.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
        Transform lower = animator.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
        Transform hand = animator.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
        Transform elbow = left ? leftLowerArmTarget : rightLowerArmTarget;
        if (elbow != null)
        {
            // Nearly straight sit arms ignore a pole hint, so the handle places the elbow.
            SolveArmWithElbow(upper, lower, hand, handTarget, elbow.position);
            TwistForearmToHandle(lower, hand, elbow);
            return;
        }

        SolveArm(upper, lower, hand, handTarget, fallbackHint);
    }

    private Transform ResolveChestBone()
    {
        Transform chest = animator.GetBoneTransform(HumanBodyBones.UpperChest);
        if (chest != null)
            return chest;

        chest = animator.GetBoneTransform(HumanBodyBones.Chest);
        if (chest != null)
            return chest;

        return animator.GetBoneTransform(HumanBodyBones.Spine);
    }

    private static void ApplyBoneHandle(Transform handle, Transform bone)
    {
        if (handle == null || bone == null)
            return;

        bone.SetPositionAndRotation(handle.position, handle.rotation);
    }

    private static void SolveLegWithKnee(Transform upper, Transform lower, Transform foot, Vector3 footTarget, Vector3 knee)
    {
        if (upper == null || lower == null || foot == null)
            return;

        float upperLen = Vector3.Distance(upper.position, lower.position);
        if (upperLen < 0.001f)
            return;

        Vector3 toKnee = knee - upper.position;
        if (toKnee.sqrMagnitude < 0.000001f)
            toKnee = lower.position - upper.position;
        if (toKnee.sqrMagnitude < 0.000001f)
            return;

        Vector3 kneeTarget = upper.position + toKnee.normalized * upperLen;
        RotateBoneToward(upper, lower.position, kneeTarget);
        RotateBoneToward(lower, foot.position, footTarget);
    }

    private static void SolveArmWithElbow(Transform upper, Transform lower, Transform hand, Vector3 handTarget, Vector3 elbow)
    {
        if (upper == null || lower == null || hand == null)
            return;

        float upperLen = Vector3.Distance(upper.position, lower.position);
        if (upperLen < 0.001f)
            return;

        Vector3 toElbow = elbow - upper.position;
        if (toElbow.sqrMagnitude < 0.000001f)
            toElbow = lower.position - upper.position;
        if (toElbow.sqrMagnitude < 0.000001f)
            return;

        Vector3 elbowTarget = upper.position + toElbow.normalized * upperLen;
        RotateBoneToward(upper, lower.position, elbowTarget);
        RotateBoneToward(lower, hand.position, handTarget);
    }

    private static void TwistForearmToHandle(Transform lower, Transform hand, Transform handle)
    {
        if (lower == null || hand == null || handle == null)
            return;

        Vector3 axis = hand.position - lower.position;
        if (axis.sqrMagnitude < 0.000001f)
            return;
        axis.Normalize();

        // Quaternius lower-arm bones run along local Y, so twist uses the
        // same local axis on the bone and on the handle.
        Vector3 localAxis = TwistLocalAxis(lower, axis);
        Vector3 currentRef = Vector3.ProjectOnPlane(lower.rotation * localAxis, axis);
        Vector3 desiredRef = Vector3.ProjectOnPlane(handle.rotation * localAxis, axis);
        if (currentRef.sqrMagnitude < 0.0001f || desiredRef.sqrMagnitude < 0.0001f)
            return;

        float twist = Vector3.SignedAngle(currentRef.normalized, desiredRef.normalized, axis);
        lower.rotation = Quaternion.AngleAxis(twist, axis) * lower.rotation;
    }

    private static Vector3 TwistLocalAxis(Transform bone, Vector3 forearmAxis)
    {
        float alongRight = Mathf.Abs(Vector3.Dot(bone.right, forearmAxis));
        float alongUp = Mathf.Abs(Vector3.Dot(bone.up, forearmAxis));
        float alongForward = Mathf.Abs(Vector3.Dot(bone.forward, forearmAxis));
        if (alongRight <= alongUp && alongRight <= alongForward)
            return Vector3.right;
        if (alongUp <= alongForward)
            return Vector3.up;
        return Vector3.forward;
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

    private void OnDrawGizmos()
    {
        if (leftHandTarget != null)
        {
            Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.9f);
            Gizmos.DrawSphere(leftHandTarget.position, 0.03f);
        }

        if (rightHandTarget != null)
        {
            Gizmos.color = new Color(0.3f, 0.85f, 1f, 0.9f);
            Gizmos.DrawSphere(rightHandTarget.position, 0.03f);
        }

        DrawLowerArmGizmo(leftLowerArmTarget, new Color(0.95f, 0.45f, 0.85f, 0.9f));
        DrawLowerArmGizmo(rightLowerArmTarget, new Color(0.55f, 0.9f, 0.4f, 0.9f));
        DrawLowerArmGizmo(hipsTarget, new Color(1f, 0.55f, 0.15f, 0.9f));
        DrawLowerArmGizmo(chestTarget, new Color(0.45f, 0.55f, 1f, 0.9f));
        DrawLowerArmGizmo(leftLowerLegTarget, new Color(0.95f, 0.25f, 0.25f, 0.9f));
        DrawLowerArmGizmo(rightLowerLegTarget, new Color(0.25f, 0.55f, 0.95f, 0.9f));
    }

    private static void DrawLowerArmGizmo(Transform target, Color color)
    {
        if (target == null)
            return;

        Gizmos.color = color;
        Gizmos.DrawSphere(target.position, 0.025f);
    }
}

using UnityEngine;

/// <summary>
/// Shows the chosen character on a sofa or office chair and holds the sit pose baked from PoseTest.
/// The body stays aligned with the seat while the first-person camera can still look around.
/// </summary>
public class PlayerSofaSitPose : MonoBehaviour
{
    private PlayerCharacterVisual visual;
    private GameObject model;
    private Transform modelParent;
    private Vector3 modelLocalPosition;
    private Quaternion modelLocalRotation;
    private Vector3 modelLocalScale;
    private bool modelWasVisible;
    private bool capturedModel;
    private GameObject poseRoot;
    private Transform leftHandHandle;
    private Transform rightHandHandle;
    private Transform leftLowerArmHandle;
    private Transform rightLowerArmHandle;
    private Transform hipsHandle;
    private Transform chestHandle;
    private Transform leftLowerLegHandle;
    private Transform rightLowerLegHandle;
    private Transform activeFurniture;
    private SitPoseBake activeBake;
    private SitPoseLibrary activeLibrary;
    private Vector3 animatedSitStartPosition;
    private Quaternion animatedSitStartRotation;
    private Vector3 animatedSitWorldScale;
    private bool animatedSitPrepared;
    private Transform[] bakedBlendBones;
    private Vector3[] bakedBlendPositions;
    private Quaternion[] bakedBlendRotations;
    private Renderer[] hiddenHeadRenderers;
    private bool[] hiddenHeadWasEnabled;

    /// <summary>Eye line sits a little above the Head bone on these casual models.</summary>
    private const float EyeAboveHeadBone = 0.08f;

    public bool HasActiveBakedPose { get; private set; }

    public void Begin(SitInteractable seat)
    {
        End();
        if (!BeginAnimatedSit(seat))
            return;

        UpdateAnimatedSit(1f);
        CompleteAnimatedSit();
    }

    /// <summary>
    /// Captures and detaches the visual model before the sit animation starts.
    /// The caller then blends the model toward the exact furniture-local baked pose.
    /// </summary>
    public bool BeginAnimatedSit(SitInteractable seat)
    {
        if (seat == null || seat.BakedSitPose == BakedSitPoseId.None)
            return false;

        SitPoseLibrary library = SitPoseLibrary.Load();
        if (library == null || library.sitController == null)
        {
            Debug.LogWarning("PlayerSofaSitPose: baked sit pose library is missing.");
            return false;
        }

        bool female = IsFemale();
        SitPoseBake bake = library.Get(seat.BakedSitPose, female);
        if (bake == null || !bake.IsValid)
        {
            Debug.LogWarning("PlayerSofaSitPose: sit pose bake is missing for " + seat.BakedSitPose + " " + (female ? "female." : "male."));
            return false;
        }

        visual = GetComponent<PlayerCharacterVisual>();
        if (visual == null)
            visual = GetComponentInChildren<PlayerCharacterVisual>();
        if (visual == null || visual.SpawnedModel == null)
        {
            Debug.LogWarning("PlayerSofaSitPose: player character model is not spawned.");
            return false;
        }

        model = visual.SpawnedModel;
        if (model == null)
            return false;

        modelParent = model.transform.parent;
        modelLocalPosition = model.transform.localPosition;
        modelLocalRotation = model.transform.localRotation;
        modelLocalScale = model.transform.localScale;
        modelWasVisible = visual.ShowCharacterModel;
        capturedModel = true;
        visual.SetShowCharacterModel(true);

        activeFurniture = seat.transform;
        activeBake = bake;
        activeLibrary = library;
        animatedSitWorldScale = model.transform.lossyScale;
        animatedSitStartPosition = model.transform.position;
        animatedSitStartRotation = model.transform.rotation;

        // Preserve the model's current world pose while switching to the furniture
        // coordinate frame. PlayerCharacterVisual no longer overwrites it in LateUpdate.
        model.transform.SetParent(activeFurniture, true);
        model.transform.localScale = DivideScale(animatedSitWorldScale, activeFurniture.lossyScale);
        model.transform.SetPositionAndRotation(animatedSitStartPosition, animatedSitStartRotation);
        animatedSitPrepared = true;

        // Sample the baked pose once before the enter clip starts. The clip ends with
        // the hips far above the seat, so the transition blends the skeleton toward
        // this pose instead of letting the baked IK snap the whole body down at the end.
        CaptureBakedLocalPose();
        return true;
    }

    /// <summary>
    /// Blends rotation by yaw around the vertical axis from <paramref name="from"/> to
    /// <paramref name="to"/>. Unlike <see cref="Quaternion.Slerp"/>, a turn of ~180 degrees
    /// keeps one direction for the whole blend instead of flipping or degenerating, and any
    /// tilt of the endpoints is blended separately. The player root and the detached visual
    /// model both use this while sitting down so they turn the same way.
    /// </summary>
    public static Quaternion LerpYaw(Quaternion from, Quaternion to, float t)
    {
        t = Mathf.Clamp01(t);
        if (!TryGetFlatYaw(from, out float fromYaw) || !TryGetFlatYaw(to, out float toYaw))
            return Quaternion.Slerp(from, to, t);

        float delta = Mathf.DeltaAngle(fromYaw, toYaw);
        // DeltaAngle returns [-180, 180]; pin the exact opposite case to one direction.
        if (delta <= -179.99f)
            delta = 180f;

        Quaternion fromTilt = Quaternion.Inverse(Quaternion.Euler(0f, fromYaw, 0f)) * from;
        Quaternion toTilt = Quaternion.Inverse(Quaternion.Euler(0f, toYaw, 0f)) * to;
        return Quaternion.Euler(0f, fromYaw + delta * t, 0f) * Quaternion.Slerp(fromTilt, toTilt, t);
    }

    private static bool TryGetFlatYaw(Quaternion rotation, out float yaw)
    {
        Vector3 flat = Vector3.ProjectOnPlane(rotation * Vector3.forward, Vector3.up);
        if (flat.sqrMagnitude < 0.0001f)
        {
            yaw = 0f;
            return false;
        }

        yaw = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
        return true;
    }

    public void UpdateAnimatedSit(float progress)
    {
        if (!animatedSitPrepared || model == null || activeFurniture == null || activeBake == null)
            return;

        float t = Mathf.Clamp01(progress);
        Vector3 targetPosition = activeFurniture.TransformPoint(activeBake.characterLocalPosition);
        Quaternion targetRotation = activeFurniture.rotation * activeBake.characterLocalRotation;
        model.transform.SetPositionAndRotation(
            Vector3.Lerp(animatedSitStartPosition, targetPosition, t),
            LerpYaw(animatedSitStartRotation, targetRotation, t));
        model.transform.localScale = DivideScale(animatedSitWorldScale, activeFurniture.lossyScale);

        if (bakedBlendBones == null || bakedBlendPositions == null || bakedBlendRotations == null)
            return;

        // The Animator has already evaluated the enter clip this frame; ease every bone
        // from that pose into the baked seated pose so both reach the target together.
        for (int i = 0; i < bakedBlendBones.Length; i++)
        {
            Transform bone = bakedBlendBones[i];
            if (bone == null)
                continue;
            bone.localPosition = Vector3.Lerp(bone.localPosition, bakedBlendPositions[i], t);
            bone.localRotation = Quaternion.Slerp(bone.localRotation, bakedBlendRotations[i], t);
        }
    }

    /// <summary>Applies the baked IK pose after the enter animation reaches its target.</summary>
    public bool CompleteAnimatedSit()
    {
        if (!animatedSitPrepared || model == null || activeFurniture == null || activeBake == null || activeLibrary == null)
            return false;

        UpdateAnimatedSit(1f);
        EnsureBakedPoseHandles();

        CharacterPoseDriver driver = CharacterPose.Bind(model, activeLibrary.sitController);
        if (driver == null)
            return false;

        driver.SetRestHandsOnLap(true);
        driver.ApplyBakedSit(
            activeBake.pose,
            leftHandHandle,
            rightHandHandle,
            leftLowerArmHandle,
            rightLowerArmHandle,
            hipsHandle,
            chestHandle,
            leftLowerLegHandle,
            rightLowerLegHandle);
        HideHeadForFirstPerson();
        HasActiveBakedPose = true;
        animatedSitPrepared = false;
        bakedBlendBones = null;
        bakedBlendPositions = null;
        bakedBlendRotations = null;
        return true;
    }

    /// <summary>
    /// Evaluates the baked sit pose at the final furniture pose and remembers every
    /// descendant bone's local pose, then restores the Animator controller so the
    /// enter clip can play. The handles stay alive for <see cref="CompleteAnimatedSit"/>.
    /// </summary>
    private bool CaptureBakedLocalPose()
    {
        if (model == null || activeFurniture == null || activeBake == null || activeLibrary == null)
            return false;

        Vector3 targetPosition = activeFurniture.TransformPoint(activeBake.characterLocalPosition);
        Quaternion targetRotation = activeFurniture.rotation * activeBake.characterLocalRotation;
        model.transform.SetPositionAndRotation(targetPosition, targetRotation);
        model.transform.localScale = DivideScale(animatedSitWorldScale, activeFurniture.lossyScale);

        EnsureBakedPoseHandles();
        CharacterPoseDriver driver = CharacterPose.Bind(model, activeLibrary.sitController);
        if (driver == null)
            return false;

        driver.SetRestHandsOnLap(true);
        driver.ApplyBakedSit(
            activeBake.pose,
            leftHandHandle,
            rightHandHandle,
            leftLowerArmHandle,
            rightLowerArmHandle,
            hipsHandle,
            chestHandle,
            leftLowerLegHandle,
            rightLowerLegHandle);

        Transform[] allBones = model.GetComponentsInChildren<Transform>(true);
        int count = 0;
        for (int i = 0; i < allBones.Length; i++)
        {
            if (allBones[i] != null && allBones[i] != model.transform)
                count++;
        }

        bakedBlendBones = new Transform[count];
        bakedBlendPositions = new Vector3[count];
        bakedBlendRotations = new Quaternion[count];
        int write = 0;
        for (int i = 0; i < allBones.Length; i++)
        {
            Transform bone = allBones[i];
            if (bone == null || bone == model.transform)
                continue;
            bakedBlendBones[write] = bone;
            bakedBlendPositions[write] = bone.localPosition;
            bakedBlendRotations[write] = bone.localRotation;
            write++;
        }

        driver.Clear();

        // Rebind restored the default controller state; BeginTransition now plays the
        // enter clip from the model's original pre-sit world pose.
        model.transform.SetPositionAndRotation(animatedSitStartPosition, animatedSitStartRotation);
        model.transform.localScale = DivideScale(animatedSitWorldScale, activeFurniture.lossyScale);
        return write > 0;
    }

    private void EnsureBakedPoseHandles()
    {
        if (poseRoot != null || model == null || activeFurniture == null || activeBake == null)
            return;

        poseRoot = new GameObject("BakedSitPose");
        poseRoot.transform.SetParent(activeFurniture, true);
        // PoseTest characters face +Z under an identity pose root, and wrist rotation
        // is relative to that parent. Match the seated character so the same delta
        // is applied after the seat turns the body.
        poseRoot.transform.SetPositionAndRotation(activeFurniture.position, model.transform.rotation);

        leftHandHandle = CreateHandle("LeftHand", activeFurniture, activeBake.leftHand);
        rightHandHandle = CreateHandle("RightHand", activeFurniture, activeBake.rightHand);
        leftLowerArmHandle = CreateHandle("LeftLowerArm", activeFurniture, activeBake.leftLowerArm);
        rightLowerArmHandle = CreateHandle("RightLowerArm", activeFurniture, activeBake.rightLowerArm);
        hipsHandle = CreateHandle("Hips", activeFurniture, activeBake.hips);
        chestHandle = CreateHandle("Chest", activeFurniture, activeBake.chest);
        leftLowerLegHandle = CreateOptionalHandle("LeftLowerLeg", activeFurniture, activeBake.leftLowerLeg);
        rightLowerLegHandle = CreateOptionalHandle("RightLowerLeg", activeFurniture, activeBake.rightLowerLeg);
    }

    // Knee handles exist only in bakes made after they were added to PoseTest.
    private Transform CreateOptionalHandle(string name, Transform furniture, SitPoseHandleBake bake)
    {
        if (bake == null || !bake.assigned)
            return null;

        return CreateHandle(name, furniture, bake);
    }

    public bool TryPlayAnimation(string stateName, out float durationSeconds)
    {
        return TryPlayAnimation(stateName, 1f, out durationSeconds);
    }

    /// <summary>
    /// Plays <paramref name="stateName"/> from its start with <see cref="Animator.speed"/> set to
    /// <paramref name="playbackSpeed"/>. <paramref name="durationSeconds"/> is the unscaled clip
    /// length (at speed 1): AnimatorStateInfo.length already divides by Animator.speed, so the
    /// reported length is multiplied back by the speed that is currently applied.
    /// </summary>
    public bool TryPlayAnimation(string stateName, float playbackSpeed, out float durationSeconds)
    {
        durationSeconds = 0f;
        Animator targetAnimator = ResolveAnimator();
        if (targetAnimator == null || !targetAnimator.isActiveAndEnabled ||
            targetAnimator.runtimeAnimatorController == null ||
            string.IsNullOrEmpty(stateName))
        {
            return false;
        }

        int stateHash = Animator.StringToHash("Base Layer." + stateName);
        if (!targetAnimator.HasState(0, stateHash))
        {
            Debug.LogWarning("PlayerSofaSitPose: Animator state is missing: " + stateName);
            return false;
        }

        // The player root and the model are positioned by PlayerSitHandler. Letting
        // the clip apply root motion would add a second, uncontrolled displacement.
        targetAnimator.applyRootMotion = false;
        float speed = Mathf.Max(0.1f, playbackSpeed);
        targetAnimator.speed = speed;
        targetAnimator.Play(stateHash, 0, 0f);
        targetAnimator.Update(0f);

        AnimatorStateInfo state = targetAnimator.GetCurrentAnimatorStateInfo(0);
        durationSeconds = state.length * Mathf.Abs(targetAnimator.speed);
        return state.fullPathHash == stateHash;
    }

    /// <summary>
    /// Sets the Animator playback speed of the character model. Sit enter/exit use it to apply
    /// the inspector speed multipliers; callers restore 1 when the transition ends.
    /// </summary>
    public void SetAnimationPlaybackSpeed(float speed)
    {
        Animator targetAnimator = ResolveAnimator();
        if (targetAnimator == null)
            return;

        speed = Mathf.Max(0.1f, speed);
        if (!Mathf.Approximately(targetAnimator.speed, speed))
            targetAnimator.speed = speed;
    }

    public bool TryGetAnimationProgress(string stateName, out float normalizedProgress)
    {
        normalizedProgress = 0f;
        Animator targetAnimator = ResolveAnimator();
        if (targetAnimator == null || !targetAnimator.isActiveAndEnabled ||
            string.IsNullOrEmpty(stateName))
        {
            return false;
        }

        int stateHash = Animator.StringToHash("Base Layer." + stateName);
        AnimatorStateInfo state = targetAnimator.GetCurrentAnimatorStateInfo(0);
        if (state.fullPathHash != stateHash)
            return false;

        normalizedProgress = state.normalizedTime;
        return true;
    }

    public void PlayLocomotion()
    {
        Animator targetAnimator = ResolveAnimator();
        if (targetAnimator == null || targetAnimator.runtimeAnimatorController == null)
            return;

        // Locomotion always plays at the authored speed, even if a sit transition changed it.
        targetAnimator.speed = 1f;

        int locomotionHash = Animator.StringToHash("Base Layer.Locomotion");
        if (targetAnimator.HasState(0, locomotionHash))
            targetAnimator.CrossFade(locomotionHash, 0.12f, 0, 0f);
    }

    /// <summary>
    /// Drives the locomotion blend tree while the sit handler walks the player to the seat.
    /// The regular locomotion handler skips updates while IsSitting is true, so this lets the
    /// approach play a matching walk cycle instead of sliding in an idle pose.
    /// </summary>
    public bool SetLocomotionSpeed(float speed)
    {
        Animator targetAnimator = ResolveAnimator();
        if (targetAnimator == null || !targetAnimator.isActiveAndEnabled ||
            targetAnimator.runtimeAnimatorController == null)
        {
            return false;
        }

        int speedHash = Animator.StringToHash("Speed");
        int parameterCount = targetAnimator.parameterCount;
        for (int i = 0; i < parameterCount; i++)
        {
            AnimatorControllerParameter parameter = targetAnimator.GetParameter(i);
            if (parameter.nameHash != speedHash || parameter.type != AnimatorControllerParameterType.Float)
                continue;

            targetAnimator.SetFloat(speedHash, Mathf.Max(0f, speed));
            return true;
        }

        return false;
    }

    private Animator ResolveAnimator()
    {
        if (visual == null)
        {
            visual = GetComponent<PlayerCharacterVisual>();
            if (visual == null)
                visual = GetComponentInChildren<PlayerCharacterVisual>();
        }

        if (model == null && visual != null)
            model = visual.SpawnedModel;

        return model != null ? model.GetComponentInChildren<Animator>(true) : null;
    }

    /// <summary>
    /// Flat world direction the seated body faces. The sit anchor can yaw away from
    /// that facing, so look limits use the body instead of the anchor.
    /// </summary>
    public bool TryGetSeatedFacing(out Vector3 flatForward)
    {
        flatForward = Vector3.forward;
        if (model == null || !model.activeInHierarchy)
            return false;

        Vector3 flat = Vector3.ProjectOnPlane(model.transform.forward, Vector3.up);
        if (flat.sqrMagnitude < 0.0001f)
            return false;

        flatForward = flat.normalized;
        return true;
    }

    /// <summary>
    /// World Y of the seated eye line after the baked pose is applied.
    /// Male and female heads sit at different heights, so the camera follows this value.
    /// </summary>
    public bool TryGetSeatedEyeWorldY(out float worldY)
    {
        worldY = 0f;
        if (!TryGetSeatedEyeWorldPosition(out Vector3 eyeWorldPos))
            return false;

        worldY = eyeWorldPos.y;
        return true;
    }

    /// <summary>
    /// World position of the seated eye line (Head bone plus <see cref="EyeAboveHeadBone"/>).
    /// A baked pose can shift the head sideways from the seat anchor, so the seated camera
    /// follows this point both vertically and laterally.
    /// </summary>
    public bool TryGetSeatedEyeWorldPosition(out Vector3 eyeWorldPos)
    {
        eyeWorldPos = Vector3.zero;
        if (model == null || !model.activeInHierarchy)
            return false;

        Animator animator = model.GetComponentInChildren<Animator>();
        if (animator == null || !animator.isHuman)
            return false;

        Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
        if (head == null)
            return false;

        eyeWorldPos = head.position + Vector3.up * EyeAboveHeadBone;
        return true;
    }

    public void End()
    {
        HasActiveBakedPose = false;
        if (model != null)
        {
            CharacterPose.Clear(model);
            RestoreHead();
            Animator endAnimator = model.GetComponentInChildren<Animator>(true);
            if (endAnimator != null)
                endAnimator.speed = 1f;
        }

        if (poseRoot != null)
        {
            Destroy(poseRoot);
            poseRoot = null;
        }

        leftHandHandle = null;
        rightHandHandle = null;
        leftLowerArmHandle = null;
        rightLowerArmHandle = null;
        hipsHandle = null;
        chestHandle = null;
        leftLowerLegHandle = null;
        rightLowerLegHandle = null;
        bakedBlendBones = null;
        bakedBlendPositions = null;
        bakedBlendRotations = null;

        if (capturedModel && model != null)
        {
            model.transform.SetParent(modelParent, false);
            model.transform.localPosition = modelLocalPosition;
            model.transform.localRotation = modelLocalRotation;
            model.transform.localScale = modelLocalScale;
            if (visual != null)
                visual.SetShowCharacterModel(modelWasVisible);
        }

        model = null;
        visual = null;
        modelParent = null;
        activeFurniture = null;
        activeBake = null;
        activeLibrary = null;
        animatedSitPrepared = false;
        capturedModel = false;
    }

    private Transform CreateHandle(string name, Transform furniture, SitPoseHandleBake bake)
    {
        var handle = new GameObject(name);
        handle.transform.SetParent(poseRoot.transform, true);
        handle.transform.SetPositionAndRotation(
            furniture.TransformPoint(bake.localPosition),
            furniture.rotation * bake.localRotation);
        return handle.transform;
    }

    private void HideHeadForFirstPerson()
    {
        hiddenHeadRenderers = null;
        hiddenHeadWasEnabled = null;
        if (model == null)
            return;

        Renderer[] renderers = model.GetComponentsInChildren<Renderer>(true);
        int count = 0;
        for (int i = 0; i < renderers.Length; i++)
        {
            if (IsHeadRenderer(renderers[i]))
                count++;
        }

        if (count == 0)
            return;

        hiddenHeadRenderers = new Renderer[count];
        hiddenHeadWasEnabled = new bool[count];
        int write = 0;
        for (int i = 0; i < renderers.Length; i++)
        {
            if (!IsHeadRenderer(renderers[i]))
                continue;

            hiddenHeadRenderers[write] = renderers[i];
            hiddenHeadWasEnabled[write] = renderers[i].enabled;
            renderers[i].enabled = false;
            write++;
        }
    }

    private void RestoreHead()
    {
        if (hiddenHeadRenderers == null)
            return;

        for (int i = 0; i < hiddenHeadRenderers.Length; i++)
        {
            if (hiddenHeadRenderers[i] != null)
                hiddenHeadRenderers[i].enabled = hiddenHeadWasEnabled[i];
        }

        hiddenHeadRenderers = null;
        hiddenHeadWasEnabled = null;
    }

    private static bool IsHeadRenderer(Renderer renderer)
    {
        if (renderer == null)
            return false;

        Transform current = renderer.transform;
        while (current != null)
        {
            if (current.name == "Head" || current.name.EndsWith("_Head"))
                return true;
            current = current.parent;
        }

        return false;
    }

    private static Vector3 DivideScale(Vector3 worldScale, Vector3 parentScale)
    {
        return new Vector3(
            DivideAxis(worldScale.x, parentScale.x),
            DivideAxis(worldScale.y, parentScale.y),
            DivideAxis(worldScale.z, parentScale.z));
    }

    private static float DivideAxis(float world, float parent)
    {
        return Mathf.Abs(parent) > 0.0001f ? world / parent : world;
    }

    private static bool IsFemale()
    {
        string sex = PlayerData.Instance != null ? PlayerData.Instance.sex : "M";
        return !string.IsNullOrEmpty(sex) && sex.Trim().ToUpperInvariant().StartsWith("F");
    }
}

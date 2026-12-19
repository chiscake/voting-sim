using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Matches the character-choice preview: Idle_Neutral on the upper body,
/// then bind-pose stance and straight fingers. Test-scene player models use this
/// so they stand like the creation previews.
/// </summary>
public class CharacterPreviewPose : MonoBehaviour
{
    private static readonly HumanBodyBones[] StanceBones =
    {
        HumanBodyBones.Hips,
        HumanBodyBones.LeftUpperLeg,
        HumanBodyBones.RightUpperLeg,
        HumanBodyBones.LeftLowerLeg,
        HumanBodyBones.RightLowerLeg,
        HumanBodyBones.LeftFoot,
        HumanBodyBones.RightFoot,
        HumanBodyBones.LeftToes,
        HumanBodyBones.RightToes
    };

    // Same outward swing the character-choice preview uses so female hands clear the hips.
    private const float FemaleArmAbductionDegrees = 12f;

    private static readonly HumanBodyBones[] TorsoBones =
    {
        HumanBodyBones.Spine,
        HumanBodyBones.Chest,
        HumanBodyBones.UpperChest
    };

    // Clavicles. Idle_Neutral can leave these rotated after the torso is squared.
    private static readonly HumanBodyBones[] ShoulderBones =
    {
        HumanBodyBones.LeftShoulder,
        HumanBodyBones.RightShoulder
    };

    private Transform[] _fingerBones;
    private Quaternion[] _fingerRestRotations;
    private Transform[] _stanceBones;
    private Quaternion[] _stanceRestRotations;
    private Vector3[] _stanceRestPositions;
    private Transform[] _torsoBones;
    private Quaternion[] _torsoRestRotations;
    private Transform[] _shoulderBones;
    private Quaternion[] _shoulderRestRotations;
    private bool _female;

    public void Apply(RuntimeAnimatorController idleController)
    {
        Apply(idleController, IsFemaleName(name));
    }

    public void Apply(RuntimeAnimatorController idleController, bool female)
    {
        _female = female;
        CacheFingerRestPose();
        CacheStanceRestPose();
        CacheTorsoRestPose();
        CacheShoulderRestPose();
        ApplyIdle(idleController);
        ApplyStance();
        ApplyTorso();
        ApplyShoulders();
        ClearFemaleArms();
        MirrorRightArmFromLeft();
        StraightenFingers();
    }

    private void LateUpdate()
    {
        ApplyStance();
        ApplyTorso();
        ApplyShoulders();
        ClearFemaleArms();
        MirrorRightArmFromLeft();
        StraightenFingers();
    }

    /// <summary>
    /// Restores bind-pose hips and torso after idle so the model stands straight.
    /// Call after the idle pose has been evaluated and before any head alignment.
    /// </summary>
    public static void StraightenTorsoFromBindPose(GameObject model)
    {
        if (model == null)
            return;

        Animator animator = model.GetComponentInChildren<Animator>();
        if (animator == null || !animator.isHuman)
            return;

        bool wasEnabled = animator.enabled;
        RuntimeAnimatorController controller = animator.runtimeAnimatorController;
        animator.enabled = true;
        animator.runtimeAnimatorController = null;
        animator.Rebind();
        animator.Update(0f);

        Quaternion hipsRot = Quaternion.identity;
        Vector3 hipsPos = Vector3.zero;
        Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        if (hips != null)
        {
            hipsRot = hips.localRotation;
            hipsPos = hips.localPosition;
        }

        var torsoRot = new Quaternion[TorsoBones.Length];
        var torso = new Transform[TorsoBones.Length];
        for (int i = 0; i < TorsoBones.Length; i++)
        {
            torso[i] = animator.GetBoneTransform(TorsoBones[i]);
            if (torso[i] != null)
                torsoRot[i] = torso[i].localRotation;
        }

        var shoulderRot = new Quaternion[ShoulderBones.Length];
        var shoulders = new Transform[ShoulderBones.Length];
        for (int i = 0; i < ShoulderBones.Length; i++)
        {
            shoulders[i] = animator.GetBoneTransform(ShoulderBones[i]);
            if (shoulders[i] != null)
                shoulderRot[i] = shoulders[i].localRotation;
        }

        animator.runtimeAnimatorController = controller;
        animator.Rebind();
        animator.Update(0f);
        animator.Update(0.45f);
        animator.enabled = wasEnabled;

        if (hips != null)
        {
            hips.localRotation = hipsRot;
            hips.localPosition = hipsPos;
        }

        for (int i = 0; i < torso.Length; i++)
        {
            if (torso[i] != null)
                torso[i].localRotation = torsoRot[i];
        }

        for (int i = 0; i < shoulders.Length; i++)
        {
            if (shoulders[i] != null)
                shoulders[i].localRotation = shoulderRot[i];
        }

        // Idle_Neutral twists the right arm, which pulls that shoulder back even
        // after the clavicles are squared. Mirror the left arm so both sides match.
        MirrorRightArmFromLeft(animator);
    }

    // Quaternius left/right arm bones use mirrored local axes. Copying the left
    // chain with Y and Z flipped keeps the idle hang and squares the shoulder mesh.
    private void MirrorRightArmFromLeft()
    {
        Animator animator = GetComponentInChildren<Animator>();
        MirrorRightArmFromLeft(animator);
    }

    private static void MirrorRightArmFromLeft(Animator animator)
    {
        if (animator == null || !animator.isHuman)
            return;

        MirrorLocal(animator.GetBoneTransform(HumanBodyBones.LeftUpperArm), animator.GetBoneTransform(HumanBodyBones.RightUpperArm));
        MirrorLocal(animator.GetBoneTransform(HumanBodyBones.LeftLowerArm), animator.GetBoneTransform(HumanBodyBones.RightLowerArm));
        MirrorLocal(animator.GetBoneTransform(HumanBodyBones.LeftHand), animator.GetBoneTransform(HumanBodyBones.RightHand));
    }

    private static void MirrorLocal(Transform left, Transform right)
    {
        if (left == null || right == null)
            return;

        Quaternion q = left.localRotation;
        right.localRotation = new Quaternion(q.x, -q.y, -q.z, q.w);
    }

    private void ApplyIdle(RuntimeAnimatorController idleController)
    {
        if (idleController == null)
            return;

        Animator animator = GetComponentInChildren<Animator>();
        if (animator == null)
            return;

        animator.runtimeAnimatorController = idleController;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        animator.Play(0, 0, 0f);
        animator.Update(0f);
    }

    private void CacheFingerRestPose()
    {
        var bones = new List<Transform>();
        CollectFingerBones(transform, bones);
        _fingerBones = bones.ToArray();
        _fingerRestRotations = new Quaternion[_fingerBones.Length];
        for (int i = 0; i < _fingerBones.Length; i++)
            _fingerRestRotations[i] = _fingerBones[i].localRotation;
    }

    private void StraightenFingers()
    {
        if (_fingerBones == null || _fingerRestRotations == null)
            return;

        for (int i = 0; i < _fingerBones.Length; i++)
        {
            if (_fingerBones[i] != null)
                _fingerBones[i].localRotation = _fingerRestRotations[i];
        }
    }

    private static void CollectFingerBones(Transform root, List<Transform> bones)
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

    private void CacheStanceRestPose()
    {
        Animator animator = GetComponentInChildren<Animator>();
        if (animator == null || !animator.isHuman)
        {
            _stanceBones = null;
            return;
        }

        var bones = new List<Transform>();
        for (int i = 0; i < StanceBones.Length; i++)
        {
            Transform bone = animator.GetBoneTransform(StanceBones[i]);
            if (bone != null)
                bones.Add(bone);
        }

        _stanceBones = bones.ToArray();
        _stanceRestRotations = new Quaternion[_stanceBones.Length];
        _stanceRestPositions = new Vector3[_stanceBones.Length];
        for (int i = 0; i < _stanceBones.Length; i++)
        {
            _stanceRestRotations[i] = _stanceBones[i].localRotation;
            _stanceRestPositions[i] = _stanceBones[i].localPosition;
        }
    }

    private void ClearFemaleArms()
    {
        if (!_female)
            return;

        Animator animator = GetComponentInChildren<Animator>();
        if (animator == null || !animator.isHuman)
            return;

        Transform leftUpper = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        Transform rightUpper = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
        Vector3 axis = transform.forward;
        if (leftUpper != null)
            leftUpper.Rotate(axis, -FemaleArmAbductionDegrees, Space.World);
        if (rightUpper != null)
            rightUpper.Rotate(axis, FemaleArmAbductionDegrees, Space.World);
    }

    private void CacheTorsoRestPose()
    {
        Animator animator = GetComponentInChildren<Animator>();
        if (animator == null || !animator.isHuman)
        {
            _torsoBones = null;
            return;
        }

        var bones = new System.Collections.Generic.List<Transform>();
        for (int i = 0; i < TorsoBones.Length; i++)
        {
            Transform bone = animator.GetBoneTransform(TorsoBones[i]);
            if (bone != null)
                bones.Add(bone);
        }

        _torsoBones = bones.ToArray();
        _torsoRestRotations = new Quaternion[_torsoBones.Length];
        for (int i = 0; i < _torsoBones.Length; i++)
            _torsoRestRotations[i] = _torsoBones[i].localRotation;
    }

    private void CacheShoulderRestPose()
    {
        Animator animator = GetComponentInChildren<Animator>();
        if (animator == null || !animator.isHuman)
        {
            _shoulderBones = null;
            return;
        }

        var bones = new List<Transform>();
        for (int i = 0; i < ShoulderBones.Length; i++)
        {
            Transform bone = animator.GetBoneTransform(ShoulderBones[i]);
            if (bone != null)
                bones.Add(bone);
        }

        _shoulderBones = bones.ToArray();
        _shoulderRestRotations = new Quaternion[_shoulderBones.Length];
        for (int i = 0; i < _shoulderBones.Length; i++)
            _shoulderRestRotations[i] = _shoulderBones[i].localRotation;
    }

    private void ApplyShoulders()
    {
        if (_shoulderBones == null || _shoulderRestRotations == null)
            return;

        for (int i = 0; i < _shoulderBones.Length; i++)
        {
            if (_shoulderBones[i] != null)
                _shoulderBones[i].localRotation = _shoulderRestRotations[i];
        }
    }

    private void ApplyTorso()
    {
        if (_torsoBones == null || _torsoRestRotations == null)
            return;

        for (int i = 0; i < _torsoBones.Length; i++)
        {
            if (_torsoBones[i] != null)
                _torsoBones[i].localRotation = _torsoRestRotations[i];
        }
    }

    private static bool IsFemaleName(string objectName)
    {
        if (string.IsNullOrEmpty(objectName))
            return false;

        return objectName.IndexOf("Female", System.StringComparison.OrdinalIgnoreCase) >= 0
            || objectName.IndexOf("_F_", System.StringComparison.OrdinalIgnoreCase) >= 0
            || objectName.IndexOf("woman", System.StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private void ApplyStance()
    {
        if (_stanceBones == null || _stanceRestRotations == null || _stanceRestPositions == null)
            return;

        for (int i = 0; i < _stanceBones.Length; i++)
        {
            if (_stanceBones[i] == null)
                continue;

            _stanceBones[i].localRotation = _stanceRestRotations[i];
            _stanceBones[i].localPosition = _stanceRestPositions[i];
        }
    }
}

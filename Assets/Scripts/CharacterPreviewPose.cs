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

    private Transform[] _fingerBones;
    private Quaternion[] _fingerRestRotations;
    private Transform[] _stanceBones;
    private Quaternion[] _stanceRestRotations;
    private Vector3[] _stanceRestPositions;

    public void Apply(RuntimeAnimatorController idleController)
    {
        CacheFingerRestPose();
        CacheStanceRestPose();
        ApplyIdle(idleController);
        ApplyStance();
        ClearFemaleArms();
        StraightenFingers();
    }

    private void LateUpdate()
    {
        ApplyStance();
        ClearFemaleArms();
        StraightenFingers();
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
        if (name.IndexOf("Female", System.StringComparison.OrdinalIgnoreCase) < 0
            && name.IndexOf("_F_", System.StringComparison.OrdinalIgnoreCase) < 0)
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

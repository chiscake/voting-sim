using UnityEditor;
using UnityEngine;

/// <summary>
/// Adds optional LeftLowerLeg / RightLowerLeg knee handles for the selected
/// PoseTest character, next to its other pose handles, and assigns them on
/// its CharacterPoseDriver. Each handle starts on the current knee bone, so
/// the pose does not change until the handle is moved. The scene is not saved.
/// </summary>
public static class PoseTestLowerLegHandles
{
    private const string MenuPath = "Voting Sim/Pose Test/Add LowerLeg Handles To Selected Character";

    [MenuItem(MenuPath)]
    private static void AddToSelected()
    {
        CharacterPoseDriver driver = ResolveDriver(Selection.activeGameObject);
        if (driver == null)
        {
            Debug.LogWarning("[PoseTestLowerLegHandles] Select a PoseTest character (or one of its pose handles) first.");
            return;
        }

        Animator animator = driver.GetComponent<Animator>();
        if (animator == null)
            animator = driver.GetComponentInChildren<Animator>();
        if (animator == null || !animator.isHuman)
        {
            Debug.LogWarning("[PoseTestLowerLegHandles] No humanoid Animator on " + driver.name);
            return;
        }

        SerializedObject so = new SerializedObject(driver);
        Transform group = FindHandleGroup(so);

        Transform left = EnsureHandle(so, "leftLowerLegTarget", "LeftLowerLeg", group,
            animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg));
        Transform right = EnsureHandle(so, "rightLowerLegTarget", "RightLowerLeg", group,
            animator.GetBoneTransform(HumanBodyBones.RightLowerLeg));
        so.ApplyModifiedProperties();

        driver.Evaluate();
        Selection.activeTransform = left != null ? left : right;
        Debug.Log("[PoseTestLowerLegHandles] Knee handles ready on " + driver.name
            + ". Move LeftLowerLeg / RightLowerLeg in the Scene view, then run 'Voting Sim/Bake Sit Poses From Pose Test'. Scene not saved.");
    }

    [MenuItem(MenuPath, true)]
    private static bool ValidateAddToSelected()
    {
        return ResolveDriver(Selection.activeGameObject) != null;
    }

    private static CharacterPoseDriver ResolveDriver(GameObject selected)
    {
        if (selected == null)
            return null;

        CharacterPoseDriver driver = selected.GetComponentInParent<CharacterPoseDriver>();
        if (driver != null)
            return driver;

        // A pose handle is selected: find the driver in the same scene that references it.
        Transform root = selected.transform;
        while (root.parent != null)
            root = root.parent;

        foreach (CharacterPoseDriver candidate in Object.FindObjectsByType<CharacterPoseDriver>(FindObjectsInactive.Include))
        {
            if (candidate.gameObject.scene != selected.scene)
                continue;

            SerializedObject so = new SerializedObject(candidate);
            foreach (string field in new[] { "leftHandTarget", "rightHandTarget", "leftLowerArmTarget", "rightLowerArmTarget", "hipsTarget", "chestTarget", "leftLowerLegTarget", "rightLowerLegTarget" })
            {
                Transform handle = so.FindProperty(field).objectReferenceValue as Transform;
                if (handle == null)
                    continue;
                if (handle == selected.transform || handle.parent == selected.transform || handle.parent == selected.transform.parent)
                    return candidate;
            }
        }

        return null;
    }

    private static Transform FindHandleGroup(SerializedObject so)
    {
        foreach (string field in new[] { "hipsTarget", "chestTarget", "leftLowerArmTarget", "rightLowerArmTarget", "leftHandTarget", "rightHandTarget" })
        {
            Transform handle = so.FindProperty(field).objectReferenceValue as Transform;
            if (handle != null && handle.parent != null)
                return handle.parent;
        }

        return null;
    }

    private static Transform EnsureHandle(SerializedObject so, string field, string handleName, Transform group, Transform kneeBone)
    {
        SerializedProperty property = so.FindProperty(field);
        Transform existing = property.objectReferenceValue as Transform;
        if (existing != null)
            return existing;

        if (group != null)
        {
            Transform named = group.Find(handleName);
            if (named != null)
            {
                property.objectReferenceValue = named;
                return named;
            }
        }

        if (kneeBone == null)
            return null;

        var go = new GameObject(handleName);
        Undo.RegisterCreatedObjectUndo(go, "Add LowerLeg handle");
        if (group != null)
            go.transform.SetParent(group, true);
        go.transform.SetPositionAndRotation(kneeBone.position, kneeBone.rotation);
        property.objectReferenceValue = go.transform;
        return go.transform;
    }
}

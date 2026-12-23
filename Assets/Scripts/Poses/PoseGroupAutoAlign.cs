using UnityEngine;

/// <summary>
/// Edit-mode helper for a PoseTest pose group (for example MaleCasual_Chair_Pose).
/// Each option is off by default, so adding the component moves nothing until a toggle is enabled.
/// alignHipsAndChestX puts the Hips and Chest handles on the group's local x = 0 plane.
/// mirrorLowerArm keeps LeftLowerArm and RightLowerArm mirrored: the handle that was moved last
/// leads, and the other one gets (-x, y, z). The same applies to mirrorLowerLeg for
/// LeftLowerLeg and RightLowerLeg; while it is on, the matching CharacterPoseDriver also
/// mirrors the feet (position and toe direction) across the character's local x = 0 plane.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[AddComponentMenu("Voting Sim/Pose Group Auto Align")]
public class PoseGroupAutoAlign : MonoBehaviour
{
    public enum MasterSide
    {
        Left,
        Right
    }

    [SerializeField, Tooltip("Set local X of the Hips and Chest handles to 0 (in this _Pose group).")]
    private bool alignHipsAndChestX = false;

    [SerializeField, Tooltip("Keep LeftLowerArm and RightLowerArm mirrored. The handle moved last leads.")]
    private bool mirrorLowerArm = false;

    [SerializeField, Tooltip("Keep LeftLowerLeg and RightLowerLeg mirrored and mirror the feet. The handle moved last leads.")]
    private bool mirrorLowerLeg = false;

    [SerializeField, Tooltip("Side used as the sample when a mirror toggle is switched on, or when both handles changed at once.")]
    private MasterSide masterSide = MasterSide.Left;

    [SerializeField, Tooltip("Character whose feet are mirrored. Leave empty to find the model that uses this pose group.")]
    private CharacterPoseDriver targetDriver;

    private const float PositionEpsilon = 1e-4f;
    private const float PositionEpsilonSqr = PositionEpsilon * PositionEpsilon;

    private Transform hips;
    private Transform chest;
    private readonly MirrorPair lowerArms = new MirrorPair("LeftLowerArm", "RightLowerArm");
    private readonly MirrorPair lowerLegs = new MirrorPair("LeftLowerLeg", "RightLowerLeg");
    private bool handlesCached;

    private bool wasMirrorLowerArm;
    private bool wasMirrorLowerLeg;
    private MasterSide lastMasterSide = MasterSide.Left;
    private bool stateInitialized;

    public CharacterPoseDriver TargetDriver => targetDriver;

    private sealed class MirrorPair
    {
        public readonly string LeftName;
        public readonly string RightName;
        public Transform Left;
        public Transform Right;
        public Vector3 PreviousLeft;
        public Vector3 PreviousRight;
        public bool HasPrevious;

        public MirrorPair(string leftName, string rightName)
        {
            LeftName = leftName;
            RightName = rightName;
        }
    }

    private void OnEnable()
    {
        handlesCached = false;
        stateInitialized = false;
        lowerArms.HasPrevious = false;
        lowerLegs.HasPrevious = false;
    }

    private void OnValidate()
    {
        handlesCached = false;
    }

    private void OnTransformChildrenChanged()
    {
        handlesCached = false;
    }

    private void Update()
    {
        if (Application.isPlaying)
            return;

        Align();
    }

    private void Align()
    {
        CacheHandles();

        if (!stateInitialized)
        {
            // Remember the current toggle state without treating a reload as a fresh switch-on.
            wasMirrorLowerArm = mirrorLowerArm;
            wasMirrorLowerLeg = mirrorLowerLeg;
            lastMasterSide = masterSide;
            stateInitialized = true;
        }

        bool masterSideChanged = masterSide != lastMasterSide;
        lastMasterSide = masterSide;

        if (alignHipsAndChestX)
        {
            AlignHandleX(hips);
            AlignHandleX(chest);
        }

        bool armJustEnabled = mirrorLowerArm && (!wasMirrorLowerArm || masterSideChanged);
        UpdatePair(lowerArms, mirrorLowerArm, armJustEnabled);
        wasMirrorLowerArm = mirrorLowerArm;

        bool legJustEnabled = mirrorLowerLeg && (!wasMirrorLowerLeg || masterSideChanged);
        UpdatePair(lowerLegs, mirrorLowerLeg, legJustEnabled);
        wasMirrorLowerLeg = mirrorLowerLeg;

        SyncFeetSymmetry();
    }

    private void CacheHandles()
    {
        if (handlesCached && hips != null && chest != null)
            return;

        hips = FindHandle("Hips");
        chest = FindHandle("Chest");
        lowerArms.Left = FindHandle(lowerArms.LeftName);
        lowerArms.Right = FindHandle(lowerArms.RightName);
        lowerLegs.Left = FindHandle(lowerLegs.LeftName);
        lowerLegs.Right = FindHandle(lowerLegs.RightName);
        handlesCached = true;
    }

    private Transform FindHandle(string handleName)
    {
        Transform direct = transform.Find(handleName);
        if (direct != null)
            return direct;

        foreach (Transform child in GetComponentsInChildren<Transform>(true))
        {
            if (child != transform && child.name == handleName)
                return child;
        }

        return null;
    }

    // Position of a handle in this pose group's local space.
    private Vector3 GroupLocalPosition(Transform handle)
    {
        return handle.parent == transform ? handle.localPosition : transform.InverseTransformPoint(handle.position);
    }

    private void SetGroupLocalPosition(Transform handle, Vector3 groupLocal, string undoName)
    {
        if ((GroupLocalPosition(handle) - groupLocal).sqrMagnitude <= PositionEpsilonSqr)
            return;

#if UNITY_EDITOR
        UnityEditor.Undo.RecordObject(handle, undoName);
#endif
        if (handle.parent == transform)
            handle.localPosition = groupLocal;
        else
            handle.position = transform.TransformPoint(groupLocal);
    }

    private void AlignHandleX(Transform handle)
    {
        if (handle == null)
            return;

        Vector3 local = GroupLocalPosition(handle);
        if (Mathf.Abs(local.x) <= PositionEpsilon)
            return;

        local.x = 0f;
        SetGroupLocalPosition(handle, local, "Align Pose Handle X");
    }

    private void UpdatePair(MirrorPair pair, bool enabled, bool justEnabled)
    {
        if (pair.Left == null || pair.Right == null)
        {
            pair.HasPrevious = false;
            return;
        }

        Vector3 left = GroupLocalPosition(pair.Left);
        Vector3 right = GroupLocalPosition(pair.Right);

        if (!enabled)
        {
            // Keep tracking while off, so switching on later only reacts to new moves.
            pair.PreviousLeft = left;
            pair.PreviousRight = right;
            pair.HasPrevious = true;
            return;
        }

        bool leftChanged = pair.HasPrevious && (left - pair.PreviousLeft).sqrMagnitude > PositionEpsilonSqr;
        bool rightChanged = pair.HasPrevious && (right - pair.PreviousRight).sqrMagnitude > PositionEpsilonSqr;

        bool leftLeads;
        if (justEnabled || (leftChanged && rightChanged))
        {
            leftLeads = masterSide == MasterSide.Left;
        }
        else if (leftChanged)
        {
            leftLeads = true;
        }
        else if (rightChanged)
        {
            leftLeads = false;
        }
        else
        {
            // Nothing moved (or the pair is seen for the first time after a reload): leave it alone.
            pair.PreviousLeft = left;
            pair.PreviousRight = right;
            pair.HasPrevious = true;
            return;
        }

        if (leftLeads)
            SetGroupLocalPosition(pair.Right, new Vector3(-left.x, left.y, left.z), "Mirror Pose Handle");
        else
            SetGroupLocalPosition(pair.Left, new Vector3(-right.x, right.y, right.z), "Mirror Pose Handle");

        pair.PreviousLeft = GroupLocalPosition(pair.Left);
        pair.PreviousRight = GroupLocalPosition(pair.Right);
        pair.HasPrevious = true;
    }

    private void SyncFeetSymmetry()
    {
        CharacterPoseDriver driver = ResolveDriver();
        if (driver == null)
            return;

        bool fromRight = masterSide == MasterSide.Right;
        if (driver.SymmetrizeFeet == mirrorLowerLeg && (!mirrorLowerLeg || driver.SymmetrizeFeetFromRight == fromRight))
            return;

#if UNITY_EDITOR
        UnityEditor.Undo.RecordObject(driver, "Mirror Pose Feet");
#endif
        driver.SetSymmetrizeFeet(mirrorLowerLeg, fromRight);
    }

    /// <summary>
    /// The assigned driver, or the CharacterPoseDriver whose handles belong to this pose group,
    /// or the sibling model named like this group without the "_Pose" suffix.
    /// </summary>
    public CharacterPoseDriver ResolveDriver()
    {
        if (targetDriver != null)
            return targetDriver;

        CharacterPoseDriver[] drivers = FindObjectsByType<CharacterPoseDriver>(FindObjectsInactive.Include);
        foreach (CharacterPoseDriver driver in drivers)
        {
            if (driver.gameObject.scene != gameObject.scene)
                continue;
            if (DriverUsesThisGroup(driver))
                return driver;
        }

        if (name.EndsWith("_Pose") && transform.parent != null)
        {
            string modelName = name.Substring(0, name.Length - "_Pose".Length);
            Transform sibling = transform.parent.Find(modelName);
            if (sibling != null)
                return sibling.GetComponent<CharacterPoseDriver>();
        }

        return null;
    }

    private bool DriverUsesThisGroup(CharacterPoseDriver driver)
    {
        foreach (Transform handle in driver.PoseHandles)
        {
            if (handle != null && handle != transform && handle.IsChildOf(transform))
                return true;
        }

        return false;
    }
}

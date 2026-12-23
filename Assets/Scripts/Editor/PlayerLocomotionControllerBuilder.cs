using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Creates the runtime Resources controller from Quaternius UAL1 Humanoid clips.
/// The Blend Tree uses Speed: 0 = Idle, 1 = Walk, 2 = Sprint.
/// It also enables looping for the three locomotion clips.
/// </summary>
[InitializeOnLoad]
public static class PlayerLocomotionControllerBuilder
{
    private const string AnimationFbxPath = "Assets/Art/Quaternius/Characters/Animations/UAL1_Standard.fbx";
    private const string ResourcesFolder = "Assets/Resources";
    private const string AnimationsFolder = "Assets/Resources/Animations";
    private const string ControllerPath = AnimationsFolder + "/PlayerLocomotion.controller";
    private const string SpeedParameter = "Speed";

    private const string IdleClipName = "Idle_Loop";
    private const string WalkClipName = "Walk_Loop";
    private const string RunClipName = "Sprint_Loop";

    static PlayerLocomotionControllerBuilder()
    {
        // delayCall expects a void callback; EnsureController returns a status value.
        EditorApplication.delayCall += () => { EnsureController(); };
    }

    [MenuItem("Tools/Voting Sim/Animations/Rebuild Player Locomotion Controller")]
    public static void RebuildController()
    {
        BuildController(true);
    }

    public static bool EnsureController()
    {
        return BuildController(false);
    }

    private static bool BuildController(bool forceRebuild)
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            return false;

        if (!EnsureLoopingAnimationClips())
            return false;

        AnimatorController existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (!forceRebuild && IsControllerReady(existing))
            return true;

        AnimationClip[] clips = AssetDatabase.LoadAllAssetsAtPath(AnimationFbxPath)
            .OfType<AnimationClip>()
            .Where(clip => clip != null && !clip.name.StartsWith("__preview__", StringComparison.Ordinal))
            .ToArray();

        AnimationClip idleClip = FindClip(clips, IdleClipName);
        AnimationClip walkClip = FindClip(clips, WalkClipName);
        AnimationClip runClip = FindClip(clips, RunClipName);

        if (idleClip == null || walkClip == null || runClip == null)
        {
            string availableClips = clips.Length == 0
                ? "(no AnimationClip sub-assets were imported)"
                : string.Join(", ", clips.Select(clip => clip.name));

            Debug.LogError(
                "[PlayerLocomotionControllerBuilder] Could not find all required Quaternius UAL1 clips " +
                "(Armature|" + IdleClipName + ", Armature|" + WalkClipName + ", Armature|" + RunClipName + ") at " +
                AnimationFbxPath + ". Available clips: " + availableClips);
            return false;
        }

        EnsureFolder(ResourcesFolder);
        EnsureFolder(AnimationsFolder);

        if (existing != null || AssetDatabase.LoadMainAssetAtPath(ControllerPath) != null)
            AssetDatabase.DeleteAsset(ControllerPath);

        AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
        if (controller == null)
        {
            Debug.LogError("[PlayerLocomotionControllerBuilder] Failed to create " + ControllerPath);
            return false;
        }

        controller.AddParameter(SpeedParameter, AnimatorControllerParameterType.Float);

        BlendTree blendTree = new BlendTree
        {
            name = "Player Locomotion",
            blendType = BlendTreeType.Simple1D,
            blendParameter = SpeedParameter,
            useAutomaticThresholds = false
        };

        blendTree.AddChild(idleClip, 0f);
        blendTree.AddChild(walkClip, 1f);
        blendTree.AddChild(runClip, 2f);

        Debug.Log(
            "[PlayerLocomotionControllerBuilder] Selected UAL1 clips: Idle=" + idleClip.name +
            ", Walk=" + walkClip.name + ", Run=" + runClip.name + ".");
        AssetDatabase.AddObjectToAsset(blendTree, controller);

        AnimatorStateMachine stateMachine = controller.layers[0].stateMachine;
        ChildAnimatorState[] oldStates = stateMachine.states;
        for (int i = 0; i < oldStates.Length; i++)
            stateMachine.RemoveState(oldStates[i].state);

        AnimatorState locomotionState = stateMachine.AddState("Locomotion");
        locomotionState.motion = blendTree;
        locomotionState.writeDefaultValues = true;
        stateMachine.defaultState = locomotionState;

        EditorUtility.SetDirty(blendTree);
        EditorUtility.SetDirty(locomotionState);
        EditorUtility.SetDirty(stateMachine);
        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();

        Debug.Log(
            "[PlayerLocomotionControllerBuilder] Generated UAL1 Idle / Walk / Sprint Blend Tree at " +
            ControllerPath + ". Loop Time and Loop Pose are enabled for all three clips.");

        return true;
    }

    /// <summary>
    /// Explicitly enables looping for the imported UAL1 idle, walk, and sprint clips.
    /// </summary>
    private static bool EnsureLoopingAnimationClips()
    {
        ModelImporter importer = AssetImporter.GetAtPath(AnimationFbxPath) as ModelImporter;
        if (importer == null)
        {
            Debug.LogError(
                "[PlayerLocomotionControllerBuilder] UAL1 FBX importer not found at " + AnimationFbxPath);
            return false;
        }

        ModelImporterClipAnimation[] clipAnimations = importer.clipAnimations;
        if (clipAnimations == null || clipAnimations.Length == 0)
            clipAnimations = importer.defaultClipAnimations;

        if (clipAnimations == null || clipAnimations.Length == 0)
        {
            Debug.LogError(
                "[PlayerLocomotionControllerBuilder] No animation clip definitions found in " + AnimationFbxPath);
            return false;
        }

        bool changed = false;
        int configuredCount = 0;

        for (int i = 0; i < clipAnimations.Length; i++)
        {
            ModelImporterClipAnimation clip = clipAnimations[i];
            if (!IsLocomotionClip(clip.name))
                continue;

            configuredCount++;
            if (!clip.loopTime)
            {
                clip.loopTime = true;
                changed = true;
            }

            if (!clip.loopPose)
            {
                clip.loopPose = true;
                changed = true;
            }
        }

        if (configuredCount < 3)
        {
            Debug.LogWarning(
                "[PlayerLocomotionControllerBuilder] Expected UAL1 Idle, Walk, and Sprint clips, but matched " +
                configuredCount + ". Matched names: " +
                string.Join(", ", clipAnimations.Where(clip => IsLocomotionClip(clip.name)).Select(clip => clip.name)));
        }

        if (changed)
        {
            importer.clipAnimations = clipAnimations;
            importer.SaveAndReimport();
            Debug.Log(
                "[PlayerLocomotionControllerBuilder] Enabled Loop Time and Loop Pose for UAL1 " +
                "Idle / Walk / Sprint. The FBX is being reimported; the controller will be generated afterward.");
            return false;
        }

        return true;
    }

    private static bool IsLocomotionClip(string clipName)
    {
        return IsClipName(clipName, IdleClipName) ||
               IsClipName(clipName, WalkClipName) ||
               IsClipName(clipName, RunClipName);
    }

    private static bool IsClipName(string clipName, string shortName)
    {
        if (string.IsNullOrEmpty(clipName))
            return false;

        return string.Equals(clipName, "Armature|" + shortName, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(clipName, shortName, StringComparison.OrdinalIgnoreCase) ||
               clipName.EndsWith("|" + shortName, StringComparison.OrdinalIgnoreCase);
    }

    private static AnimationClip FindClip(AnimationClip[] clips, string shortName)
    {
        string expectedName = "Armature|" + shortName;

        AnimationClip exact = clips.FirstOrDefault(clip =>
            string.Equals(clip.name, expectedName, StringComparison.OrdinalIgnoreCase));
        if (exact != null)
            return exact;

        return clips.FirstOrDefault(clip => IsClipName(clip.name, shortName));
    }

    private static bool IsControllerReady(AnimatorController controller)
    {
        if (controller == null)
            return false;

        bool hasSpeed = controller.parameters.Any(parameter =>
            parameter.name == SpeedParameter &&
            parameter.type == AnimatorControllerParameterType.Float);
        if (!hasSpeed)
            return false;

        AnimatorControllerLayer[] layers = controller.layers;
        for (int i = 0; i < layers.Length; i++)
        {
            ChildAnimatorState[] states = layers[i].stateMachine.states;
            for (int stateIndex = 0; stateIndex < states.Length; stateIndex++)
            {
                BlendTree blendTree = states[stateIndex].state.motion as BlendTree;
                if (blendTree == null ||
                    blendTree.blendType != BlendTreeType.Simple1D ||
                    blendTree.blendParameter != SpeedParameter ||
                    blendTree.children.Length != 3)
                {
                    continue;
                }

                ChildMotion[] children = blendTree.children;
                return IsExpectedClip(children[0].motion, IdleClipName) &&
                       Mathf.Approximately(children[0].threshold, 0f) &&
                       IsExpectedClip(children[1].motion, WalkClipName) &&
                       Mathf.Approximately(children[1].threshold, 1f) &&
                       IsExpectedClip(children[2].motion, RunClipName) &&
                       Mathf.Approximately(children[2].threshold, 2f);
            }
        }

        return false;
    }

    private static bool IsExpectedClip(Motion motion, string shortName)
    {
        return motion is AnimationClip clip && IsClipName(clip.name, shortName);
    }

    private static void EnsureFolder(string assetPath)
    {
        if (AssetDatabase.IsValidFolder(assetPath))
            return;

        string parent = Path.GetDirectoryName(assetPath)?.Replace("\\", "/");
        string folderName = Path.GetFileName(assetPath);

        if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
            EnsureFolder(parent);

        AssetDatabase.CreateFolder(parent, folderName);
    }
}

/// <summary>
/// Rebuilds the controller after Unity has imported or reimported the UAL1 FBX.
/// </summary>
internal sealed class PlayerLocomotionAnimationImportPostprocessor : AssetPostprocessor
{
    private static void OnPostprocessAllAssets(
        string[] importedAssets,
        string[] deletedAssets,
        string[] movedAssets,
        string[] movedFromAssetPaths)
    {
        if (importedAssets.Any(path => path == "Assets/Art/Quaternius/Characters/Animations/UAL1_Standard.fbx"))
            EditorApplication.delayCall += () => { PlayerLocomotionControllerBuilder.EnsureController(); };
    }
}

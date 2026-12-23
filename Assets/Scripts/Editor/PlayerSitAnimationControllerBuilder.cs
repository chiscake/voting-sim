using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Adds the UAL1 sit enter, idle, and exit states to the generated player controller.
/// These states are intentionally disconnected: runtime code plays them explicitly.
/// </summary>
[InitializeOnLoad]
public static class PlayerSitAnimationControllerBuilder
{
    private const string AnimationFbxPath = "Assets/Art/Quaternius/Characters/Animations/UAL1_Standard.fbx";
    private const string ControllerPath = "Assets/Resources/Animations/PlayerLocomotion.controller";

    private const string SitEnterClipName = "Sitting_Enter";
    private const string SitIdleClipName = "Sitting_Idle_Loop";
    private const string SitExitClipName = "Sitting_Exit";

    private const string SitEnterStateName = "Sitting Enter";
    private const string SitIdleStateName = "Sitting Idle";
    private const string SitExitStateName = "Sitting Exit";

    private static bool ensureScheduled;

    static PlayerSitAnimationControllerBuilder()
    {
        ScheduleEnsureController();
    }

    internal static void ScheduleEnsureController()
    {
        if (ensureScheduled)
            return;

        ensureScheduled = true;
        EditorApplication.delayCall += EnsureControllerDelayed;
    }

    public static bool EnsureController()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            return false;

        // The jump builder owns creation of the shared locomotion controller.
        if (!PlayerJumpAnimationControllerBuilder.EnsureController())
            return false;

        if (!EnsureSitClipImportSettings())
            return false;

        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (controller == null)
        {
            Debug.LogError("[PlayerSitAnimationControllerBuilder] Player locomotion controller was not found at " + ControllerPath);
            return false;
        }

        AnimationClip[] clips = AssetDatabase.LoadAllAssetsAtPath(AnimationFbxPath)
            .OfType<AnimationClip>()
            .Where(clip => clip != null && !clip.name.StartsWith("__preview__", StringComparison.Ordinal))
            .ToArray();

        AnimationClip enterClip = FindClip(clips, SitEnterClipName);
        AnimationClip idleClip = FindClip(clips, SitIdleClipName);
        AnimationClip exitClip = FindClip(clips, SitExitClipName);

        if (enterClip == null || idleClip == null || exitClip == null)
        {
            Debug.LogError(
                "[PlayerSitAnimationControllerBuilder] Could not find all UAL1 sit clips: " +
                "Armature|" + SitEnterClipName + ", Armature|" + SitIdleClipName +
                ", Armature|" + SitExitClipName + ". Check " + AnimationFbxPath);
            return false;
        }

        AnimatorControllerLayer[] layers = controller.layers;
        if (layers == null || layers.Length == 0)
        {
            Debug.LogError("[PlayerSitAnimationControllerBuilder] The player controller has no Animator layer.");
            return false;
        }

        AnimatorStateMachine stateMachine = layers[0].stateMachine;
        bool changed = false;

        AnimatorState enterState = GetOrCreateState(stateMachine, SitEnterStateName, out bool enterCreated);
        AnimatorState idleState = GetOrCreateState(stateMachine, SitIdleStateName, out bool idleCreated);
        AnimatorState exitState = GetOrCreateState(stateMachine, SitExitStateName, out bool exitCreated);
        changed |= enterCreated || idleCreated || exitCreated;

        changed |= SetMotionIfChanged(enterState, enterClip);
        changed |= SetMotionIfChanged(idleState, idleClip);
        changed |= SetMotionIfChanged(exitState, exitClip);
        changed |= SetSpeedIfChanged(enterState, 1f);
        changed |= SetSpeedIfChanged(idleState, 1f);
        changed |= SetSpeedIfChanged(exitState, 1f);

        // These are one-shot / idle states selected directly by PlayerSitHandler.
        // Do not add automatic transitions: the runtime handler owns the timing.
        if (!changed)
            return true;

        EditorUtility.SetDirty(enterState);
        EditorUtility.SetDirty(idleState);
        EditorUtility.SetDirty(exitState);
        EditorUtility.SetDirty(stateMachine);
        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();

        Debug.Log(
            "[PlayerSitAnimationControllerBuilder] Added explicit sit animation states: " +
            SitEnterStateName + " -> " + SitIdleStateName + " -> " + SitExitStateName + ".");
        return true;
    }

    private static void EnsureControllerDelayed()
    {
        ensureScheduled = false;
        EnsureController();
    }

    private static bool EnsureSitClipImportSettings()
    {
        ModelImporter importer = AssetImporter.GetAtPath(AnimationFbxPath) as ModelImporter;
        if (importer == null)
        {
            Debug.LogError("[PlayerSitAnimationControllerBuilder] UAL1 FBX importer was not found at " + AnimationFbxPath);
            return false;
        }

        ModelImporterClipAnimation[] clipAnimations = importer.clipAnimations;
        if (clipAnimations == null || clipAnimations.Length == 0)
            clipAnimations = importer.defaultClipAnimations;

        if (clipAnimations == null || clipAnimations.Length == 0)
        {
            Debug.LogError("[PlayerSitAnimationControllerBuilder] No animation clip definitions were found in " + AnimationFbxPath);
            return false;
        }

        bool changed = false;
        int matchedCount = 0;

        for (int i = 0; i < clipAnimations.Length; i++)
        {
            ModelImporterClipAnimation clip = clipAnimations[i];
            bool isIdle = IsClipName(clip.name, SitIdleClipName);
            bool isSitClip = isIdle ||
                             IsClipName(clip.name, SitEnterClipName) ||
                             IsClipName(clip.name, SitExitClipName);
            if (!isSitClip)
                continue;

            matchedCount++;
            if (clip.loopTime != isIdle)
            {
                clip.loopTime = isIdle;
                changed = true;
            }

            if (clip.loopPose != isIdle)
            {
                clip.loopPose = isIdle;
                changed = true;
            }
        }

        if (matchedCount < 3)
        {
            Debug.LogWarning(
                "[PlayerSitAnimationControllerBuilder] Expected three UAL1 sit clips but matched " +
                matchedCount + ".");
            return false;
        }

        if (changed)
        {
            importer.clipAnimations = clipAnimations;
            importer.SaveAndReimport();
            Debug.Log(
                "[PlayerSitAnimationControllerBuilder] Configured Sitting_Enter / Sitting_Exit as one-shots " +
                "and Sitting_Idle_Loop as looping. The FBX is being reimported.");
            return false;
        }

        return true;
    }

    private static AnimatorState GetOrCreateState(
        AnimatorStateMachine stateMachine,
        string stateName,
        out bool created)
    {
        ChildAnimatorState[] states = stateMachine.states;
        for (int i = 0; i < states.Length; i++)
        {
            if (states[i].state != null && states[i].state.name == stateName)
            {
                created = false;
                return states[i].state;
            }
        }

        created = true;
        return stateMachine.AddState(stateName);
    }

    private static bool SetMotionIfChanged(AnimatorState state, Motion motion)
    {
        if (state.motion == motion)
            return false;

        state.motion = motion;
        return true;
    }

    private static bool SetSpeedIfChanged(AnimatorState state, float speed)
    {
        if (Mathf.Approximately(state.speed, speed))
            return false;

        state.speed = speed;
        return true;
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

    private static bool IsClipName(string clipName, string shortName)
    {
        if (string.IsNullOrEmpty(clipName))
            return false;

        return string.Equals(clipName, "Armature|" + shortName, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(clipName, shortName, StringComparison.OrdinalIgnoreCase) ||
               clipName.EndsWith("|" + shortName, StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>
/// Reconfigures sit animation states when the source UAL1 FBX is imported.
/// </summary>
internal sealed class PlayerSitAnimationImportPostprocessor : AssetPostprocessor
{
    private static void OnPostprocessAllAssets(
        string[] importedAssets,
        string[] deletedAssets,
        string[] movedAssets,
        string[] movedFromAssetPaths)
    {
        if (importedAssets.Any(path => path == "Assets/Art/Quaternius/Characters/Animations/UAL1_Standard.fbx"))
            PlayerSitAnimationControllerBuilder.ScheduleEnsureController();
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Adds one-shot footstep Animation Events to the UAL1 walk and sprint cycles.
/// Events are stored in the FBX importer settings, not in the generated Animator Controller.
/// </summary>
[InitializeOnLoad]
public static class PlayerFootstepAnimationEventBuilder
{
    private const string AnimationFbxPath = "Assets/Art/Quaternius/Characters/Animations/UAL1_Standard.fbx";
    private const string FootstepEventName = "OnFootstep";
    private const string WalkClipName = "Walk_Loop";
    private const string SprintClipName = "Sprint_Loop";
    private const float FirstStepNormalizedTime = 0.04f;
    private const float SecondStepNormalizedTime = 0.54f;
    private const float EventTimeTolerance = 0.0001f;

    private static bool ensureScheduled;

    static PlayerFootstepAnimationEventBuilder()
    {
        ScheduleEnsureEvents();
    }

    [MenuItem("Tools/Voting Sim/Animations/Configure Footstep Events")]
    public static void ConfigureFootstepEvents()
    {
        bool ready = EnsureFootstepEvents();
        if (ready)
        {
            Debug.Log(
                "[PlayerFootstepAnimationEventBuilder] Footstep events are configured on Walk_Loop and Sprint_Loop. " +
                "Runtime playback filters events by the source clip's Blend Tree weight.");
        }
    }

    internal static void ScheduleEnsureEvents()
    {
        if (ensureScheduled)
            return;

        ensureScheduled = true;
        EditorApplication.delayCall += EnsureFootstepEventsDelayed;
    }

    public static bool EnsureFootstepEvents()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            return false;

        ModelImporter importer = AssetImporter.GetAtPath(AnimationFbxPath) as ModelImporter;
        if (importer == null)
        {
            Debug.LogError("[PlayerFootstepAnimationEventBuilder] UAL1 FBX importer not found at " + AnimationFbxPath);
            return false;
        }

        ModelImporterClipAnimation[] clipAnimations = importer.clipAnimations;
        if (clipAnimations == null || clipAnimations.Length == 0)
            clipAnimations = importer.defaultClipAnimations;

        if (clipAnimations == null || clipAnimations.Length == 0)
        {
            Debug.LogError("[PlayerFootstepAnimationEventBuilder] No animation clip definitions found at " + AnimationFbxPath);
            return false;
        }

        AnimationClip[] importedClips = AssetDatabase.LoadAllAssetsAtPath(AnimationFbxPath)
            .OfType<AnimationClip>()
            .Where(clip => clip != null && !clip.name.StartsWith("__preview__", StringComparison.Ordinal))
            .ToArray();

        bool changed = false;
        int configuredCount = 0;

        for (int i = 0; i < clipAnimations.Length; i++)
        {
            ModelImporterClipAnimation clip = clipAnimations[i];
            if (!IsClipName(clip.name, WalkClipName) && !IsClipName(clip.name, SprintClipName))
                continue;

            AnimationClip importedClip = FindClip(importedClips, clip.name);
            if (importedClip == null || importedClip.length <= 0f)
            {
                Debug.LogError("[PlayerFootstepAnimationEventBuilder] Could not resolve imported clip length for " + clip.name);
                return false;
            }

            configuredCount++;
            AnimationEvent[] desiredEvents = BuildEvents(importedClip.length);
            AnimationEvent[] existingEvents = clip.events ?? Array.Empty<AnimationEvent>();
            if (EventsMatch(existingEvents, desiredEvents))
                continue;

            // Keep unrelated animation events authored by the source asset.
            List<AnimationEvent> mergedEvents = existingEvents
                .Where(animationEvent => animationEvent != null && animationEvent.functionName != FootstepEventName)
                .ToList();
            mergedEvents.AddRange(desiredEvents);
            mergedEvents.Sort((left, right) => left.time.CompareTo(right.time));
            clip.events = mergedEvents.ToArray();
            changed = true;
        }

        if (configuredCount < 2)
        {
            Debug.LogError(
                "[PlayerFootstepAnimationEventBuilder] Expected UAL1 Walk_Loop and Sprint_Loop, but found " +
                configuredCount + " matching clips.");
            return false;
        }

        if (!changed)
            return true;

        importer.clipAnimations = clipAnimations;
        importer.SaveAndReimport();
        Debug.Log(
            "[PlayerFootstepAnimationEventBuilder] Added two OnFootstep events to UAL1 Walk_Loop and Sprint_Loop. " +
            "Runtime playback will ignore low-weight Blend Tree contributions. The FBX is being reimported.");
        return false;
    }

    private static void EnsureFootstepEventsDelayed()
    {
        ensureScheduled = false;
        EnsureFootstepEvents();
    }

    private static AnimationEvent[] BuildEvents(float clipLength)
    {
        return new[]
        {
            CreateFootstepEvent(clipLength * FirstStepNormalizedTime),
            CreateFootstepEvent(clipLength * SecondStepNormalizedTime)
        };
    }

    private static AnimationEvent CreateFootstepEvent(float time)
    {
        return new AnimationEvent
        {
            time = time,
            functionName = FootstepEventName,
            messageOptions = SendMessageOptions.DontRequireReceiver
        };
    }

    private static bool EventsMatch(AnimationEvent[] existingEvents, AnimationEvent[] desiredEvents)
    {
        AnimationEvent[] footstepEvents = existingEvents
            .Where(animationEvent => animationEvent != null && animationEvent.functionName == FootstepEventName)
            .OrderBy(animationEvent => animationEvent.time)
            .ToArray();

        if (footstepEvents.Length != desiredEvents.Length)
            return false;

        for (int i = 0; i < desiredEvents.Length; i++)
        {
            if (Mathf.Abs(footstepEvents[i].time - desiredEvents[i].time) > EventTimeTolerance)
                return false;
        }

        return true;
    }

    private static AnimationClip FindClip(AnimationClip[] clips, string importerClipName)
    {
        return clips.FirstOrDefault(clip => string.Equals(
            clip.name, importerClipName, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsClipName(string clipName, string shortName)
    {
        return string.Equals(clipName, "Armature|" + shortName, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(clipName, shortName, StringComparison.OrdinalIgnoreCase) ||
               (!string.IsNullOrEmpty(clipName) && clipName.EndsWith("|" + shortName, StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>
/// Re-applies footstep events when the source UAL1 FBX is imported or reimported.
/// </summary>
internal sealed class PlayerFootstepAnimationImportPostprocessor : AssetPostprocessor
{
    private static void OnPostprocessAllAssets(
        string[] importedAssets,
        string[] deletedAssets,
        string[] movedAssets,
        string[] movedFromAssetPaths)
    {
        if (importedAssets.Any(path => path == "Assets/Art/Quaternius/Characters/Animations/UAL1_Standard.fbx"))
            PlayerFootstepAnimationEventBuilder.ScheduleEnsureEvents();
    }
}

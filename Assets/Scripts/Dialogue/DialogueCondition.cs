using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Serializable story condition evaluated against election phase, runtime <see cref="StoryFlag"/>s
/// and completed <see cref="DialogueDefinition"/>s. Empty condition is always satisfied.
/// </summary>
[Serializable]
public class DialogueCondition
{
    [Tooltip("Required election phase (Any, OnlyBeforeVoting, OnlyAfterVoting).")]
    public ElectionPhase phase = ElectionPhase.Any;

    [Tooltip("Every non-null flag listed here must be active.")]
    public List<StoryFlag> requiredFlags = new List<StoryFlag>();

    [Tooltip("None of the non-null flags listed here may be active.")]
    public List<StoryFlag> forbiddenFlags = new List<StoryFlag>();

    [Tooltip("Every non-null dialogue listed here must have completed in the current playthrough.")]
    public List<DialogueDefinition> requiredDialogues = new List<DialogueDefinition>();

    [Tooltip("None of the non-null dialogues listed here may have completed in the current playthrough.")]
    public List<DialogueDefinition> forbiddenDialogues = new List<DialogueDefinition>();

    public bool IsSatisfied()
    {
        if (!ElectionPhaseUtility.IsSatisfied(phase))
            return false;

        if (requiredFlags != null)
        {
            for (int i = 0; i < requiredFlags.Count; i++)
            {
                StoryFlag flag = requiredFlags[i];
                if (flag != null && !DialogueService.IsFlagSet(flag))
                    return false;
            }
        }

        if (forbiddenFlags != null)
        {
            for (int i = 0; i < forbiddenFlags.Count; i++)
            {
                StoryFlag flag = forbiddenFlags[i];
                if (flag != null && DialogueService.IsFlagSet(flag))
                    return false;
            }
        }

        if (requiredDialogues != null)
        {
            for (int i = 0; i < requiredDialogues.Count; i++)
            {
                DialogueDefinition dialogue = requiredDialogues[i];
                if (dialogue != null && !DialogueService.IsDialogueCompleted(dialogue))
                    return false;
            }
        }

        if (forbiddenDialogues != null)
        {
            for (int i = 0; i < forbiddenDialogues.Count; i++)
            {
                DialogueDefinition dialogue = forbiddenDialogues[i];
                if (dialogue != null && DialogueService.IsDialogueCompleted(dialogue))
                    return false;
            }
        }

        return true;
    }
}

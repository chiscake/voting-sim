using System;
using UnityEngine;

/// <summary>
/// One ordered task in the quest guide. The ID links this step to every QuestTarget
/// with the same ID in the currently loaded gameplay scene.
/// </summary>
[Serializable]
public sealed class QuestGuideStep
{
    [SerializeField, Min(1)] private int questId = 1;
    [SerializeField, TextArea(1, 3)] private string taskText = "New task";

    public int QuestId => questId;
    public string TaskText => taskText;
}

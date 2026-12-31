using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Scene listener that invokes <see cref="UnityEvent"/>s when matching <see cref="DialogueCue"/>s
/// fire on shown dialogue lines. Subscribes statically to <see cref="DialogueService.AnyCueTriggered"/>
/// so initialization order does not matter.
/// </summary>
public class DialogueCueListener : MonoBehaviour
{
    [Serializable]
    public class CueBinding
    {
        public DialogueCue cue;
        [Tooltip("When enabled, this binding fires at most once per playthrough (resets on NewGameStarted).")]
        public bool onlyOnce;
        public UnityEvent onCue = new UnityEvent();

        [NonSerialized] internal bool Fired;
    }

    [SerializeField] private List<CueBinding> bindings = new List<CueBinding>();

    private void OnEnable()
    {
        DialogueService.AnyCueTriggered += HandleCueTriggered;
        ElectionSession.NewGameStarted += HandleNewGameStarted;
    }

    private void OnDisable()
    {
        DialogueService.AnyCueTriggered -= HandleCueTriggered;
        ElectionSession.NewGameStarted -= HandleNewGameStarted;
    }

    private void HandleCueTriggered(
        DialogueCue cue,
        DialogueDefinition definition,
        int lineIndex,
        DialogueLine line)
    {
        if (cue == null || bindings == null)
            return;

        for (int i = 0; i < bindings.Count; i++)
        {
            CueBinding binding = bindings[i];
            if (binding == null || binding.cue != cue)
                continue;
            if (binding.onlyOnce && binding.Fired)
                continue;

            binding.Fired = true;
            binding.onCue?.Invoke();
        }
    }

    private void HandleNewGameStarted()
    {
        if (bindings == null)
            return;

        for (int i = 0; i < bindings.Count; i++)
        {
            if (bindings[i] != null)
                bindings[i].Fired = false;
        }
    }
}

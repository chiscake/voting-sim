using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Yieldable handle returned by <see cref="DialogueService.Play"/>. Coroutines can
/// <c>yield return</c> it to wait until a blocking dialogue completes or is cancelled.
/// </summary>
public class DialoguePlayHandle : CustomYieldInstruction
{
    private bool _done;
    private bool _cancelled;

    public bool WasCancelled => _cancelled;
    public bool IsDone => _done;

    public override bool keepWaiting => !_done;

    internal void MarkCompleted()
    {
        if (_done)
            return;
        _done = true;
    }

    internal void MarkCancelled()
    {
        if (_done)
            return;
        _done = true;
        _cancelled = true;
    }
}

/// <summary>
/// Root DontDestroyOnLoad owner of dialogue state: active blocking / non-blocking channel,
/// line index, timed advance, one-shot bark keys, runtime story flags, completed dialogues,
/// talked NPC keys, line cues and presenter coordination.
/// Does not pause time (<c>Time.timeScale</c> stays 1) and never moves the player.
/// </summary>
[DisallowMultipleComponent]
public class DialogueService : MonoBehaviour
{
    public const string SettingsResourcePath = "Dialogue/DialogueSettings";

    private struct PendingBlocking
    {
        public DialogueDefinition Definition;
        public DialoguePlayHandle Handle;

        public PendingBlocking(DialogueDefinition definition, DialoguePlayHandle handle)
        {
            Definition = definition;
            Handle = handle;
        }
    }

    public static DialogueService Instance { get; private set; }

    /// <summary>Static cue broadcast so scene <see cref="DialogueCueListener"/>s can subscribe without initialization-order races.</summary>
    public static event Action<DialogueCue, DialogueDefinition, int, DialogueLine> AnyCueTriggered;

    private DialogueSettings _settings;
    private readonly HashSet<string> _playedBarkIds = new HashSet<string>();
    private readonly HashSet<StoryFlag> _activeFlags = new HashSet<StoryFlag>();
    private readonly HashSet<DialogueDefinition> _completedDialogues = new HashSet<DialogueDefinition>();
    private readonly HashSet<string> _talkedNpcKeys = new HashSet<string>();
    private readonly Queue<PendingBlocking> _pendingBlocking = new Queue<PendingBlocking>();

    private DialogueDefinition _activeDefinition;
    private bool _activeIsBlocking;
    private DialogueInputPreset _activeInputPreset = DialogueInputPreset.None;
    private DialoguePlayHandle _activeHandle;
    private int _lineIndex = -1;
    private bool _lineFullyShown;
    private float _lineTimer;
    private float _nonBlockingLineDuration;
    private bool _inCompletion;
    private bool _sceneLoadedSubscribed;

    private DialoguePresenter _presenter;

    /// <summary>Frame in which the last blocking dialogue ended; that frame's input still belongs to it.</summary>
    public int LastBlockingEndFrame { get; private set; } = -1;

    public DialogueSettings Settings => EnsureSettings();

    public bool IsActive => _activeDefinition != null;
    public bool IsBlocking => _activeDefinition != null && _activeIsBlocking;
    public DialogueDefinition ActiveDefinition => _activeDefinition;
    public int CurrentLineIndex => _lineIndex;
    public DialogueInputPreset ActiveInputPreset => IsBlocking ? _activeInputPreset : DialogueInputPreset.None;
    public DialogueBlockMode ActiveBlockMode =>
        IsBlocking ? DialogueBlockMode.Blocking : DialogueBlockMode.NonBlocking;

    public IReadOnlyCollection<string> PlayedBarkIds => _playedBarkIds;
    public IReadOnlyCollection<StoryFlag> ActiveFlags => _activeFlags;
    public IReadOnlyCollection<DialogueDefinition> CompletedDialogues => _completedDialogues;

    public event Action<DialogueDefinition> DialogueStarted;
    public event Action<DialogueDefinition, int, DialogueLine> LineShown;
    public event Action<DialogueCue, DialogueDefinition, int, DialogueLine> CueTriggered;
    public event Action<StoryFlag, bool> FlagChanged;
    public event Action<DialogueDefinition> DialogueCompleted;
    public event Action<DialogueDefinition> DialogueCancelled;

    /// <summary>Creates the root DDOL service when it does not exist yet (e.g. direct scene launch).</summary>
    public static DialogueService Ensure()
    {
        if (Instance != null)
            return Instance;

        var existing = FindAnyObjectByType<DialogueService>();
        if (existing != null)
            return existing;

        var go = new GameObject("DialogueService");
        DontDestroyOnLoad(go);
        return go.AddComponent<DialogueService>();
    }

    /// <summary>Passive flag check safe when the service has not been created yet.</summary>
    public static bool IsFlagSet(StoryFlag flag)
    {
        return flag != null && Instance != null && Instance.HasFlag(flag);
    }

    /// <summary>Passive dialogue completion check safe when the service has not been created yet.</summary>
    public static bool IsDialogueCompleted(DialogueDefinition definition)
    {
        return definition != null && Instance != null && Instance.HasCompletedDialogue(definition);
    }

    /// <summary>Passive talked-NPC check safe when the service has not been created yet.</summary>
    public static bool HasTalkedToNpcStatic(string npcKey)
    {
        return !string.IsNullOrEmpty(npcKey) && Instance != null && Instance.HasTalkedToNpc(npcKey);
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        if (transform.parent == null)
            DontDestroyOnLoad(gameObject);
        else
            Debug.LogWarning("[DialogueService] Must be a root object; DontDestroyOnLoad is ignored under a parent.", this);

        var overlay = new GameObject("DialogueOverlay");
        overlay.transform.SetParent(transform, false);
        var presenter = overlay.AddComponent<DialoguePresenter>();
        presenter.Init(EnsureSettings());
        RegisterPresenter(presenter);

        ElectionSession.NewGameStarted += ResetSessionState;

        if (!_sceneLoadedSubscribed)
        {
            SceneManager.sceneLoaded += HandleSceneLoaded;
            _sceneLoadedSubscribed = true;
        }
    }

    private void OnDestroy()
    {
        ElectionSession.NewGameStarted -= ResetSessionState;

        if (_sceneLoadedSubscribed)
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            _sceneLoadedSubscribed = false;
        }

        if (Instance == this)
            Instance = null;
    }

    private DialogueSettings EnsureSettings()
    {
        if (_settings != null)
            return _settings;

        _settings = Resources.Load<DialogueSettings>(SettingsResourcePath);
        if (_settings == null)
        {
            _settings = ScriptableObject.CreateInstance<DialogueSettings>();
            _settings.name = "DialogueSettings (runtime default)";
        }

        return _settings;
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        CancelAll();
    }

    // ---------------------------------------------------------------------
    // Presenter registration
    // ---------------------------------------------------------------------

    public void RegisterPresenter(DialoguePresenter presenter)
    {
        if (presenter == null)
            return;

        if (_presenter != null && _presenter != presenter)
        {
            _presenter.OnLineFullyShown -= HandlePresenterLineFullyShown;
            _presenter.OnAdvanceRequested -= HandlePresenterAdvanceRequested;
        }

        _presenter = presenter;
        presenter.OnLineFullyShown += HandlePresenterLineFullyShown;
        presenter.OnAdvanceRequested += HandlePresenterAdvanceRequested;
    }

    public void UnregisterPresenter(DialoguePresenter presenter)
    {
        if (presenter == null || _presenter != presenter)
            return;

        presenter.OnLineFullyShown -= HandlePresenterLineFullyShown;
        presenter.OnAdvanceRequested -= HandlePresenterAdvanceRequested;
        _presenter = null;
    }

    // ---------------------------------------------------------------------
    // Story flags, completed dialogues & NPC tracking
    // ---------------------------------------------------------------------

    public bool HasFlag(StoryFlag flag)
    {
        return flag != null && _activeFlags.Contains(flag);
    }

    public void SetFlag(StoryFlag flag)
    {
        SetFlag(flag, true);
    }

    public void ClearFlag(StoryFlag flag)
    {
        SetFlag(flag, false);
    }

    public void SetFlag(StoryFlag flag, bool value)
    {
        if (flag == null)
            return;

        bool changed = value ? _activeFlags.Add(flag) : _activeFlags.Remove(flag);
        if (changed)
            FlagChanged?.Invoke(flag, value);
    }

    public bool HasCompletedDialogue(DialogueDefinition definition)
    {
        return definition != null && _completedDialogues.Contains(definition);
    }

    public void MarkDialogueCompleted(DialogueDefinition definition)
    {
        if (definition != null)
            _completedDialogues.Add(definition);
    }

    public bool HasTalkedToNpc(string npcKey)
    {
        return !string.IsNullOrEmpty(npcKey) && _talkedNpcKeys.Contains(npcKey);
    }

    public void MarkTalkedToNpc(string npcKey)
    {
        if (!string.IsNullOrEmpty(npcKey))
            _talkedNpcKeys.Add(npcKey);
    }

    // ---------------------------------------------------------------------
    // Public API
    // ---------------------------------------------------------------------

    /// <summary>
    /// Starts (or queues behind an active blocking dialogue) a blocking dialogue.
    /// Rejected with a completed cancelled handle when the player is drawing or paused
    /// (<c>isDrawingMode || isPaused</c>). Clearing a playing non-blocking line is automatic.
    /// </summary>
    public DialoguePlayHandle Play(DialogueDefinition definition)
    {
        var handle = new DialoguePlayHandle();
        if (definition == null || definition.lines == null || definition.lines.Count == 0)
        {
            handle.MarkCompleted();
            return handle;
        }

        if (definition.blockMode == DialogueBlockMode.NonBlocking)
        {
            PlayNonBlocking(definition);
            handle.MarkCompleted();
            return handle;
        }

        if (!CanStartBlockingNow())
        {
            handle.MarkCancelled();
            return handle;
        }

        _pendingBlocking.Enqueue(new PendingBlocking(definition, handle));
        if (!_inCompletion)
            TryStartNextPendingBlocking();
        return handle;
    }

    /// <summary>
    /// Plays a light subtitle on the single non-blocking channel. A new non-blocking line
    /// replaces the current one; dropped while a blocking dialogue owns the screen.
    /// </summary>
    public void PlayNonBlocking(DialogueDefinition definition)
    {
        if (definition == null || definition.lines == null || definition.lines.Count == 0)
            return;
        if (IsBlocking)
            return;
        if (!CanStartNonBlockingNow())
            return;

        CancelNonBlockingForReplacement();
        StartNonBlocking(definition);
    }

    /// <summary>
    /// Plays a non-blocking bark at most once per playthrough (keyed by <paramref name="barkId"/>,
    /// or the definition id/name when empty). The key set resets in <see cref="ResetSessionState"/>.
    /// </summary>
    public bool TryPlayBark(DialogueDefinition definition, string barkId = null)
    {
        if (definition == null || definition.lines == null || definition.lines.Count == 0)
            return false;

        string key = ResolveBarkKey(definition, barkId);
        if (string.IsNullOrEmpty(key))
            return false;
        if (_playedBarkIds.Contains(key))
            return false;
        if (IsBlocking)
            return false;
        if (!CanStartNonBlockingNow())
            return false;
        if (FindNextMatchingLineIndex(definition, 0) < 0)
            return false;

        _playedBarkIds.Add(key);
        StartNonBlocking(definition);
        return true;
    }

    public bool HasPlayedBark(string barkId)
    {
        return !string.IsNullOrEmpty(barkId) && _playedBarkIds.Contains(barkId);
    }

    /// <summary>Marks a one-shot key as used for this playthrough (also used by scenarios).</summary>
    public void MarkBarkPlayed(string barkId)
    {
        if (!string.IsNullOrEmpty(barkId))
            _playedBarkIds.Add(barkId);
    }

    /// <summary>Clears playthrough dialogue state on <see cref="ElectionSession.NewGameStarted"/>.</summary>
    public void ResetSessionState()
    {
        _playedBarkIds.Clear();
        _activeFlags.Clear();
        _completedDialogues.Clear();
        _talkedNpcKeys.Clear();
        DialogueTextFormatter.ResetUnknownTokenWarnings();
    }

    /// <summary>Cancels the active dialogue, queued blocking requests and the overlay UI (scene loads).</summary>
    public void CancelAll()
    {
        while (_pendingBlocking.Count > 0)
        {
            PendingBlocking pending = _pendingBlocking.Dequeue();
            pending.Handle?.MarkCancelled();
        }

        DialogueDefinition def = _activeDefinition;
        bool wasBlocking = _activeIsBlocking;
        DialoguePlayHandle activeHandle = _activeHandle;

        _activeDefinition = null;
        _activeIsBlocking = false;
        _activeInputPreset = DialogueInputPreset.None;
        _activeHandle = null;
        _lineIndex = -1;
        _lineFullyShown = false;
        _lineTimer = 0f;
        _nonBlockingLineDuration = 0f;

        if (_presenter != null)
            _presenter.HideImmediate();

        if (def == null)
            return;

        if (wasBlocking)
            LastBlockingEndFrame = Time.frameCount;
        if (wasBlocking && activeHandle != null)
            activeHandle.MarkCancelled();

        _inCompletion = true;
        DialogueCancelled?.Invoke(def);
        _inCompletion = false;
    }

    // ---------------------------------------------------------------------
    // Runtime loop
    // ---------------------------------------------------------------------

    private void Update()
    {
        if (_activeDefinition == null || _activeDefinition.lines == null || _activeDefinition.lines.Count == 0)
            return;

        if (_activeIsBlocking)
        {
            if (_presenter == null)
            {
                if (_lineFullyShown && PlayerFocusGate.AllowsDialogueAdvance && IsAdvancePressed())
                {
                    AdvanceBlockingLine();
                    return;
                }
            }
            else if (!_lineFullyShown)
            {
                SyncAdvanceTimerVisual();
                return;
            }

            DialogueLine line = CurrentLine;
            if (line == null || line.advanceMode != DialogueAdvanceMode.Timed)
            {
                SyncAdvanceTimerVisual();
                return;
            }
            if (EnsureSettings().disableAutoAdvanceTimers)
            {
                SyncAdvanceTimerVisual();
                return;
            }

            _lineTimer += Time.deltaTime;
            SyncAdvanceTimerVisual();
            if (_lineTimer >= ResolveTimedSeconds(line))
                AdvanceBlockingLine();
            return;
        }

        // Non-blocking subtitles always dismiss on their own timer (scaled time;
        // disableAutoAdvanceTimers is a blocking-line authoring switch only).
        _lineTimer += Time.deltaTime;
        SyncAdvanceTimerVisual();
        if (_lineTimer >= _nonBlockingLineDuration)
            AdvanceNonBlockingLine();
    }

    /// <summary>Shows the shrinking bar only while an auto-advance countdown is running.</summary>
    private void SyncAdvanceTimerVisual()
    {
        if (_presenter == null)
            return;

        if (!TryGetAdvanceTimerRemaining(out float remaining))
        {
            _presenter.SetAutoAdvanceTimer(false, 0f);
            return;
        }

        _presenter.SetAutoAdvanceTimer(true, remaining);
    }

    private bool TryGetAdvanceTimerRemaining(out float remaining)
    {
        remaining = 0f;
        if (_activeDefinition == null || !_lineFullyShown)
            return false;

        float duration;
        if (_activeIsBlocking)
        {
            DialogueLine line = CurrentLine;
            if (line == null || line.advanceMode != DialogueAdvanceMode.Timed)
                return false;
            if (EnsureSettings().disableAutoAdvanceTimers)
                return false;
            duration = ResolveTimedSeconds(line);
        }
        else
        {
            duration = _nonBlockingLineDuration;
        }

        if (duration <= 0f)
            return false;

        remaining = 1f - Mathf.Clamp01(_lineTimer / duration);
        return true;
    }

    private DialogueLine CurrentLine
    {
        get
        {
            if (_activeDefinition == null || _activeDefinition.lines == null ||
                _activeDefinition.lines.Count == 0)
                return null;
            int index = Mathf.Clamp(_lineIndex, 0, _activeDefinition.lines.Count - 1);
            return _activeDefinition.lines[index];
        }
    }

    private float ResolveTimedSeconds(DialogueLine line)
    {
        float seconds = line.timedSecondsOverride > 0f
            ? line.timedSecondsOverride
            : EnsureSettings().defaultTimedLineSeconds;
        return Mathf.Max(0f, seconds);
    }

    private float ResolveNonBlockingDuration(DialogueLine line)
    {
        float seconds = line.timedSecondsOverride > 0f
            ? line.timedSecondsOverride
            : EnsureSettings().defaultTimedLineSeconds;
        return Mathf.Max(0f, seconds);
    }

    private static bool CanStartBlockingNow()
    {
        PlayerController player = PlayerFocusGate.ResolvePlayer();
        return player == null || (!player.isPaused && !player.isDrawingMode);
    }

    private static bool CanStartNonBlockingNow()
    {
        PlayerController player = PlayerFocusGate.ResolvePlayer();
        return player == null || (!player.isPaused && !player.isDrawingMode);
    }

    private static bool IsAdvancePressed()
    {
        PlayerController player = PlayerFocusGate.ResolvePlayer();
        return player != null && player.IsDialogueAdvancePressedThisFrame();
    }

    private static int FindNextMatchingLineIndex(DialogueDefinition definition, int startIndex)
    {
        if (definition == null || definition.lines == null)
            return -1;

        for (int i = Mathf.Max(0, startIndex); i < definition.lines.Count; i++)
        {
            DialogueLine candidate = definition.lines[i];
            if (candidate == null)
                continue;
            if (candidate.condition != null && !candidate.condition.IsSatisfied())
                continue;
            return i;
        }

        return -1;
    }

    // ---------------------------------------------------------------------
    // Blocking channel
    // ---------------------------------------------------------------------

    private void TryStartNextPendingBlocking()
    {
        if (IsBlocking)
            return;

        while (_pendingBlocking.Count > 0)
        {
            PendingBlocking pending = _pendingBlocking.Dequeue();
            if (pending.Handle != null && pending.Handle.IsDone)
                continue;

            if (pending.Definition == null ||
                pending.Definition.lines == null ||
                pending.Definition.lines.Count == 0 ||
                !CanStartBlockingNow())
            {
                pending.Handle?.MarkCancelled();
                continue;
            }

            StartBlocking(pending.Definition, pending.Handle);
            if (IsBlocking)
                return;
        }
    }

    private void StartBlocking(DialogueDefinition definition, DialoguePlayHandle handle)
    {
        int firstIndex = FindNextMatchingLineIndex(definition, 0);
        if (firstIndex < 0)
        {
            _completedDialogues.Add(definition);
            handle?.MarkCompleted();
            _inCompletion = true;
            DialogueCompleted?.Invoke(definition);
            _inCompletion = false;
            return;
        }

        CancelNonBlockingForReplacement();

        _activeDefinition = definition;
        _activeIsBlocking = true;
        _activeInputPreset = definition.inputPreset;
        _activeHandle = handle;
        _lineIndex = -1;
        _lineFullyShown = false;
        _lineTimer = 0f;
        _nonBlockingLineDuration = 0f;

        DialogueStarted?.Invoke(definition);
        ShowLine(firstIndex, true);
    }

    private void HandlePresenterLineFullyShown()
    {
        if (_activeDefinition == null || !_activeIsBlocking || _lineFullyShown)
            return;

        _lineFullyShown = true;
        _lineTimer = 0f;
    }

    private void HandlePresenterAdvanceRequested()
    {
        if (!IsBlocking || !_lineFullyShown)
            return;
        if (!PlayerFocusGate.AllowsDialogueAdvance)
            return;

        AdvanceBlockingLine();
    }

    private void AdvanceBlockingLine()
    {
        if (!IsBlocking)
            return;
        if (!_lineFullyShown)
            return;

        int next = FindNextMatchingLineIndex(_activeDefinition, _lineIndex + 1);
        if (next >= 0)
        {
            ShowLine(next, true);
            return;
        }

        CompleteBlocking();
    }

    private void CompleteBlocking()
    {
        DialogueDefinition def = _activeDefinition;
        DialoguePlayHandle handle = _activeHandle;
        LastBlockingEndFrame = Time.frameCount;

        _activeDefinition = null;
        _activeIsBlocking = false;
        _activeInputPreset = DialogueInputPreset.None;
        _activeHandle = null;
        _lineIndex = -1;
        _lineFullyShown = false;
        _lineTimer = 0f;

        if (def != null)
            _completedDialogues.Add(def);

        if (_presenter != null)
            _presenter.Hide(false);

        handle?.MarkCompleted();

        _inCompletion = true;
        DialogueCompleted?.Invoke(def);
        _inCompletion = false;

        TryStartNextPendingBlocking();
    }

    // ---------------------------------------------------------------------
    // Non-blocking channel
    // ---------------------------------------------------------------------

    private void StartNonBlocking(DialogueDefinition definition)
    {
        int firstIndex = FindNextMatchingLineIndex(definition, 0);
        if (firstIndex < 0)
        {
            _completedDialogues.Add(definition);
            return;
        }

        _activeDefinition = definition;
        _activeIsBlocking = false;
        _activeInputPreset = DialogueInputPreset.None;
        _activeHandle = null;
        _lineIndex = -1;
        _lineFullyShown = true;
        _lineTimer = 0f;

        DialogueStarted?.Invoke(definition);
        ShowLine(firstIndex, false);
    }

    private void CancelNonBlockingForReplacement()
    {
        if (_activeDefinition == null || _activeIsBlocking)
            return;

        DialogueDefinition old = _activeDefinition;
        _activeDefinition = null;
        _activeInputPreset = DialogueInputPreset.None;
        _lineIndex = -1;
        _lineFullyShown = false;
        _lineTimer = 0f;
        _nonBlockingLineDuration = 0f;

        _inCompletion = true;
        DialogueCancelled?.Invoke(old);
        _inCompletion = false;
    }

    private void AdvanceNonBlockingLine()
    {
        if (_activeDefinition == null || _activeIsBlocking)
            return;

        int next = FindNextMatchingLineIndex(_activeDefinition, _lineIndex + 1);
        if (next >= 0)
        {
            ShowLine(next, false);
            return;
        }

        CompleteNonBlocking();
    }

    private void CompleteNonBlocking()
    {
        DialogueDefinition def = _activeDefinition;
        _activeDefinition = null;
        _activeInputPreset = DialogueInputPreset.None;
        _lineIndex = -1;
        _lineFullyShown = false;
        _lineTimer = 0f;
        _nonBlockingLineDuration = 0f;

        if (def != null)
            _completedDialogues.Add(def);

        if (_presenter != null)
            _presenter.Hide(false);

        _inCompletion = true;
        DialogueCompleted?.Invoke(def);
        _inCompletion = false;
    }

    // ---------------------------------------------------------------------
    // Shared line start
    // ---------------------------------------------------------------------

    private void ShowLine(int index, bool blocking)
    {
        DialogueLine line = _activeDefinition.lines[index];
        _lineIndex = index;
        _lineTimer = 0f;

        ApplyLineFlags(line);

        if (blocking)
        {
            _lineFullyShown = false;
            if (_presenter != null)
                _presenter.ShowBlockingLine(_activeDefinition, index, line);
            else
                _lineFullyShown = true;
        }
        else
        {
            _lineFullyShown = true;
            _nonBlockingLineDuration = ResolveNonBlockingDuration(line);
            if (_presenter != null)
                _presenter.ShowNonBlockingLine(_activeDefinition, index, line);
        }

        LineShown?.Invoke(_activeDefinition, index, line);
        EmitLineCues(index, line);
    }

    private void ApplyLineFlags(DialogueLine line)
    {
        if (line == null)
            return;

        if (line.setFlagsOnShow != null)
        {
            for (int i = 0; i < line.setFlagsOnShow.Count; i++)
                SetFlag(line.setFlagsOnShow[i], true);
        }

        if (line.clearFlagsOnShow != null)
        {
            for (int i = 0; i < line.clearFlagsOnShow.Count; i++)
                SetFlag(line.clearFlagsOnShow[i], false);
        }
    }

    private void EmitLineCues(int index, DialogueLine line)
    {
        if (line == null || line.cuesOnShow == null || line.cuesOnShow.Count == 0)
            return;

        DialogueDefinition def = _activeDefinition;
        for (int i = 0; i < line.cuesOnShow.Count; i++)
        {
            DialogueCue cue = line.cuesOnShow[i];
            if (cue == null)
                continue;

            CueTriggered?.Invoke(cue, def, index, line);
            AnyCueTriggered?.Invoke(cue, def, index, line);
        }
    }

    private static string ResolveBarkKey(DialogueDefinition definition, string barkId)
    {
        if (!string.IsNullOrWhiteSpace(barkId))
            return barkId.Trim();
        if (!string.IsNullOrWhiteSpace(definition.id))
            return definition.id.Trim();
        return definition.name;
    }
}

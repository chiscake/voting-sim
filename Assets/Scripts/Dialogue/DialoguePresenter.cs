using System;
using TMPro;
using UnityEngine;

/// <summary>
/// Shows dialogue lines: fade, typewriter, gibberish blips / recorded voice, one-shot line SFX
/// and advance input. All timers use scaled time, so they freeze while the pause phone is open.
/// </summary>
public class DialoguePresenter : MonoBehaviour
{
    private const float FadeSeconds = 0.2f;

    public event Action OnLineFullyShown;
    public event Action OnAdvanceRequested;

    private DialogueSettings _settings;
    private DialogueOverlayView _view;
    private AudioSource _blipSource;
    private AudioSource _voiceSource;
    private AudioSource _sfxSource;
    private AudioClip _placeholderBlip;

    private DialogueLine _line;
    private bool _blocking;
    private bool _fullyShown;
    private bool _reportPending;
    private bool _typing;
    private float _typed;
    private int _visibleCount;
    private int _lettersSinceBlip;
    private float _voiceLeft;
    private float _targetAlpha;
    private float _fadeAlpha;
    private bool _wasPaused;

    public void Init(DialogueSettings settings)
    {
        _settings = settings;
        _view = new DialogueOverlayView(transform, settings);
        _blipSource = CreateSource();
        _voiceSource = CreateSource();
        _sfxSource = CreateSource();
    }

    public void ShowBlockingLine(DialogueDefinition definition, int index, DialogueLine line)
    {
        Present(line, true);
    }

    public void ShowNonBlockingLine(DialogueDefinition definition, int index, DialogueLine line)
    {
        Present(line, false);
    }

    public void Hide(bool immediate)
    {
        _line = null;
        _typing = false;
        _reportPending = false;
        _targetAlpha = 0f;
        _voiceSource.Stop();
        _view.SetHint(false, false);
        if (immediate)
        {
            _view.HideAdvanceTimerImmediate();
            _fadeAlpha = 0f;
            _view.Group.alpha = 0f;
            _view.Visible = false;
        }
        else
        {
            _view.SetAdvanceTimer(false, 0f);
        }
    }

    /// <summary>
    /// Drives the auto-advance bar. Active only while a timed line (or a non-blocking line)
    /// is counting down after the text is fully shown.
    /// </summary>
    public void SetAutoAdvanceTimer(bool active, float remaining01)
    {
        if (_view == null)
            return;
        _view.SetAdvanceTimer(active, remaining01);
    }

    public void HideImmediate() => Hide(true);

    private void Present(DialogueLine line, bool blocking)
    {
        _line = line;
        _blocking = blocking;
        _targetAlpha = 1f;
        if (!_view.Visible)
        {
            _fadeAlpha = 0f;
            _view.Group.alpha = 0f;
            _view.Visible = true;
        }

        _view.SetHint(false, false);
        _view.SetAdvanceTimer(false, 0f);
        _voiceSource.Stop();

        bool external = line.kind == DialogueLineKind.ExternalSpeech;
        string resolvedSpeaker = external ? DialogueTextFormatter.FormatSpeaker(line.speakerDisplayName) : string.Empty;
        bool hasSpeaker = external && !string.IsNullOrWhiteSpace(resolvedSpeaker);
        _view.Speaker.gameObject.SetActive(hasSpeaker);
        if (hasSpeaker)
            _view.Speaker.text = resolvedSpeaker;

        TextMeshProUGUI body = _view.Body;
        body.fontStyle = external ? FontStyles.Normal : FontStyles.Italic;
        body.text = DialogueTextFormatter.FormatBody(line.body);
        body.maxVisibleCharacters = int.MaxValue;

        if (line.sfxClipOnShow != null && _sfxSource != null)
            _sfxSource.PlayOneShot(line.sfxClipOnShow);

        bool voiced = line.voicedLine != null;
        _voiceLeft = voiced ? line.voicedLine.length : 0f;
        if (voiced)
        {
            _voiceSource.clip = line.voicedLine;
            _voiceSource.Play();
        }

        // Typewriter only for unvoiced external speech in the blocking channel.
        _typing = blocking && external && !voiced;
        _fullyShown = !_typing && !(blocking && voiced);
        _reportPending = blocking && _fullyShown;
        _typed = 0f;
        _visibleCount = 0;
        _lettersSinceBlip = 0;

        if (_typing)
        {
            body.maxVisibleCharacters = 0;
            body.ForceMeshUpdate();
        }
    }

    private void Update()
    {
        if (_view == null || !_view.Visible)
            return;

        PlayerController player = PlayerFocusGate.ResolvePlayer();
        bool paused = player != null && player.isPaused;

        float step = Time.deltaTime / FadeSeconds;
        _fadeAlpha = Mathf.MoveTowards(_fadeAlpha, _targetAlpha, step);
        // Overlay canvas draws above the in-world phone, so hide it while the pause phone is open.
        _view.Group.alpha = paused ? 0f : _fadeAlpha;
        _view.TickAdvanceTimer(Time.deltaTime);
        if (_line == null)
        {
            if (_fadeAlpha <= 0f)
                _view.Visible = false;
            return;
        }

        if (paused)
            _voiceSource.Pause();
        else
            _voiceSource.UnPause();

        UpdateReveal();
        UpdateAdvance(player, paused);
    }

    private void UpdateReveal()
    {
        if (_fullyShown)
        {
            if (_reportPending)
            {
                _reportPending = false;
                OnLineFullyShown?.Invoke();
            }

            return;
        }

        if (_typing)
        {
            TMP_TextInfo info = _view.Body.textInfo;
            int total = info.characterCount;
            _typed += Time.deltaTime * _settings.defaultCharsPerSecond;
            int visible = Mathf.Min(total, Mathf.FloorToInt(_typed));
            for (int i = _visibleCount; i < visible; i++)
            {
                if (char.IsLetterOrDigit(info.characterInfo[i].character))
                    TickBlip();
            }

            _visibleCount = visible;
            _view.Body.maxVisibleCharacters = visible;
            if (visible < total)
                return;
        }
        else
        {
            _voiceLeft -= Time.deltaTime;
            if (_voiceLeft > 0f)
                return;
        }

        FinishReveal();
    }

    private void FinishReveal()
    {
        _typing = false;
        _fullyShown = true;
        _view.Body.maxVisibleCharacters = int.MaxValue;
        OnLineFullyShown?.Invoke();
    }

    private void UpdateAdvance(PlayerController player, bool paused)
    {
        // Ignore the click that closed the phone on the same or previous frame.
        bool justUnpaused = _wasPaused && !paused;
        _wasPaused = paused;

        // The service may have switched or closed the line inside OnLineFullyShown.
        if (_line == null)
            return;

        bool pressed = !justUnpaused && player != null && player.IsDialogueAdvancePressedThisFrame();
        bool canInput = _blocking && PlayerFocusGate.AllowsDialogueAdvance;
        bool skippedReveal = false;

        // First press while the typewriter is running completes the line; the next press advances.
        if (canInput && pressed && _typing)
        {
            FinishReveal();
            skippedReveal = true;
            if (_line == null)
                return;
        }

        bool canAdvance = canInput && _fullyShown;
        bool canSkip = canInput && _typing;
        // Timed lines can also be advanced by hand, so the hint stays up after the typewriter.
        _view.SetHint(canSkip || canAdvance, canSkip);

        // Timed lines can also be advanced by hand. The skip press must not also advance.
        if (canAdvance && pressed && !skippedReveal)
            OnAdvanceRequested?.Invoke();
    }

    private void TickBlip()
    {
        DialogueVoiceProfile profile = _line.voiceProfileOverride != null
            ? _line.voiceProfileOverride
            : _settings.defaultVoiceProfile;

        int every = profile != null ? Mathf.Max(1, profile.charsPerBlip) : 3;
        if (_lettersSinceBlip++ % every != 0)
            return;

        AudioClip clip = null;
        if (profile != null && profile.blips != null && profile.blips.Length > 0)
            clip = profile.blips[UnityEngine.Random.Range(0, profile.blips.Length)];
        if (clip == null)
            clip = GetPlaceholderBlip();

        float pitch = profile != null ? profile.basePitch : 1f;
        float range = profile != null ? profile.pitchRandomRange : 0.08f;
        _blipSource.pitch = pitch + UnityEngine.Random.Range(-range, range);
        _blipSource.PlayOneShot(clip, profile != null ? profile.blipVolume : 0.35f);
    }

    /// <summary>45 ms soft tone used until real blip clips are assigned.</summary>
    private AudioClip GetPlaceholderBlip()
    {
        if (_placeholderBlip != null)
            return _placeholderBlip;

        const int rate = 44100;
        const float frequency = 320f;
        var samples = new float[rate * 45 / 1000];
        for (int i = 0; i < samples.Length; i++)
        {
            float envelope = Mathf.Sin(Mathf.PI * i / samples.Length);
            samples[i] = Mathf.Sin(2f * Mathf.PI * frequency * i / rate) * envelope * 0.5f;
        }

        _placeholderBlip = AudioClip.Create("DialoguePlaceholderBlip", samples.Length, 1, rate, false);
        _placeholderBlip.SetData(samples, 0);
        return _placeholderBlip;
    }

    private AudioSource CreateSource()
    {
        var source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        return source;
    }

    private void OnDestroy()
    {
        _view?.Dispose();
        if (_placeholderBlip != null)
            Destroy(_placeholderBlip);
    }
}

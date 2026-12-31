# Dialogue system

Subtitles / dialogues without pausing the world (`timeScale` stays 1; only player input is locked).

## Map

| Path | Role |
| --- | --- |
| `Assets/Scripts/Dialogue/DialogueService.cs` | Root DDOL owner (`Ensure()`): blocking queue, non-blocking channel, barks, runtime story flags, completed dialogues, talked NPCs, cues, scene-load cancel |
| `Assets/Scripts/Dialogue/DialoguePresenter.cs` / `DialogueOverlayView.cs` | Runtime-built overlay, same 1920×1080 / match-width scaler as `PlayerHUD` (child of the service); handles typewriter, blips, voice clips and one-shot line SFX |
| `Assets/Scripts/Dialogue/DialogueTextFormatter.cs` | Token substitution (`{firstName}`, `{candidate:N}`, `{candidateCount}`, etc.) before `<kw>` formatting and typewriter |
| `Assets/Scripts/Dialogue/DialogueKeywordFormatter.cs` | Converts `<kw>…</kw>` into TMP rich text |
| `Assets/Scripts/Dialogue/StoryFlag.cs` | SO asset representing a runtime story flag (identity = asset reference) |
| `Assets/Scripts/Dialogue/DialogueCondition.cs` | Serializable condition: `ElectionPhase`, required/forbidden `StoryFlag`s, required/forbidden completed `DialogueDefinition`s |
| `Assets/Scripts/Dialogue/DialogueCue.cs` / `DialogueCueListener.cs` | Line-show cue SO and scene listener (`cue → UnityEvent`) subscribed statically to `DialogueService.AnyCueTriggered` |
| `Assets/Scripts/Dialogue/NpcDialogueInteractable.cs` | General-purpose talkable NPC (`IInteractable`): conditional variants, first/repeat dialogue, optional yaw turn to player |
| `Assets/Scripts/Dialogue/PlayerFocusGate.cs` | What input a dialogue blocks |
| `Assets/Scripts/Dialogue/HomeIntroRunner.cs` | Home scenario (coroutine) |
| `Assets/Scripts/Dialogue/DialogueBarkTrigger.cs` | One-shot bark box (position test, no collider; supports `ElectionPhase` + `DialogueCondition`) |
| `Assets/Data/Dialogue/` | Line assets (edit texts here); test assets live in `Assets/Data/Dialogue/Tests/` |
| `Assets/Resources/Dialogue/DialogueSettings.asset` | Speeds, timers, overlay fonts / materials / shader |
| `Assets/Editor/DialogueContentBuilder.cs` | **Voting Sim → Dialogue → Build MVP Content** |
| `Assets/Editor/DialogueSandboxBuilder.cs` | **Voting Sim → Dialogue → Build Sandbox Scene** (`Assets/Scenes/Tests/DialogueSandbox.unity`) |

## Rules

- Launch by asset reference: `Play` (yieldable, check `WasCancelled`), `PlayNonBlocking`, `TryPlayBark`.
- `FullLock` also locks look; `SeatedConversation` leaves look free. Both block movement, stand-up, E/F, inventory.
- The pause phone opens during dialogue (no advance, timers freeze). While the phone is open the dialogue overlay is hidden so the phone stays in front; it returns when the phone closes. The browser feed is blocked while any dialogue is active.
- Typewriter and blips: blocking, external speech, no `voicedLine`. Without blip clips a generated tone is used.
- While the typewriter is running, the hint reads "Пропуск"; the first LMB / Space press reveals the rest of the line. After that the hint reads "Далее" and the next press advances.
- After a timed line is fully shown, a bar under the body counts down the auto-advance: it fades in at full width, shrinks toward the center, and fades out when the line ends. Manual lines have no bar. The countdown and the bar freeze with the pause phone (`Time.deltaTime`).
- `disableAutoAdvanceTimers` affects blocking lines only; non-blocking lines always time out. The bar follows the same rule: hidden on blocking lines when timers are disabled, still shown on non-blocking lines.
- Highlight words with `<kw>…</kw>`.
- Line-level conditions (`DialogueLine.condition`) are evaluated dynamically when reaching each line; unsatisfied lines are skipped. Flag mutations (`setFlagsOnShow` / `clearFlagsOnShow`) run before `LineShown`, cues and the next line's condition check.
- Line-level SFX uses `DialogueLine.sfxClipOnShow` (`AudioClip`), played once when the line appears. Legacy `string sfxOnShow` is hidden/obsolete and kept only for YAML compatibility.
- Playthrough state (one-shot barks, active `StoryFlag`s, completed dialogues, talked NPCs, unknown-token warning deduplication) resets on `ElectionSession.NewGameStarted` (`ElectionSession` is in its own asmdef, so it cannot call the service).

## Text tokens

Tokens work in both `DialogueLine.body` and `DialogueLine.speakerDisplayName`, are resolved before `<kw>` and typewriter counting, and coexist with TMP tags (`<kw>{firstName}</kw>`, `<b>{candidate:1}</b>`).

| Token | Value | Fallback (no session / missing data) |
| --- | --- | --- |
| `{firstName}` | `PlayerData.Instance.firstName` (trimmed, no surname) | `Избиратель` |
| `{candidateCount}` | `ElectionSession.Instance.SelectedCandidates.Count` | `0` |
| `{candidate:N}` | 1-based candidate `DisplayName` in alphabetical session order | `Кандидат №N` |
| `{candidateFull:N}` | 1-based candidate `FullName` | `Кандидат №N` |
| `{candidateLast:N}` | 1-based candidate `LastName` | `Кандидат №N` |
| `{votedCandidate}` | `BallotResult.SelectedCandidate.DisplayName` | `кандидат` |

Unknown tokens remain visible as authored and log one warning per unique token per playthrough.

## Known limits

- `TvStudioController` has no program switching, so the home intro does not change the TV picture.
- The home intro does not notify quest steps; step 2 is completed by the door.
- `PollingStationSceneBuilder` rebuilds drop the NPC's `registrationDialogue`; run Build MVP Content again.
- `CommissionNpcInteractable` is intentionally kept separate from `NpcDialogueInteractable` because it couples passport hotbar checks, `IQuestInteractionGate` (quest step 4) and desk item spawning.
- `docs/ROADMAP.md` still says dialogues pause the world; fix when merging (on user request).

## Manual QA

- **Sandbox (`Assets/Scenes/Tests/DialogueSandbox.unity`)**:
  - Talk to `NPC_FirstAndRepeat` (E): NPC turns to player; first meeting shows fallback tokens (`Избиратель`, `0`, `Кандидат №1`, `Кандидат №2`) without exceptions; second talk plays the repeat line.
  - Walk onto `BarkPad_Conditional` before talking to `NPC_CueAndFlag`: nothing plays (flag not set).
  - Talk to `NPC_CueAndFlag` (E): line 1 fires `Cue_Sandbox_ToggleLamp` and sets `Flag_Sandbox_LampLit` → `Sandbox_CueLamp` lights up visibly; line 2 appears (requires flag); line 3 is skipped (forbids flag).
  - Talk to `NPC_CueAndFlag` again: conditional variant plays (confirming the lamp is lit).
  - Walk onto `BarkPad_Conditional` now: conditional non-blocking bark plays once.
- **Home**: news types and auto-advances, thoughts are instant italics without blips; look works, Space does not stand up. After a news line finishes typing, the countdown bar appears under the text and shrinks; thoughts have no bar.
- **Pause phone**: P during news freezes typing and timers; LMB / Space do nothing; B does nothing; overlay hides while phone is open and resumes when closed.
- **Commission member**: E with passport → greets player by `{firstName}` → passport taken, items appear on the desk; quest step 4 completes after the talk.
- **Street**: `NPC_Passerby` near bus stop responds to E (first meeting with `{firstName}`, `{candidateCount}`, `{candidate:1}`; repeat line; post-voting variant after casting ballot). `Bark_Passerby` plays once per playthrough and resets on new game.
- Loading a scene during a subtitle clears it.

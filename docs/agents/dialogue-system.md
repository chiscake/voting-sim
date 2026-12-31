# Dialogue system

Subtitles / dialogues without pausing the world (`timeScale` stays 1; only player input is locked).

## Map

| Path | Role |
| --- | --- |
| `Assets/Scripts/Dialogue/DialogueService.cs` | Root DDOL owner (`Ensure()`): blocking queue, non-blocking channel, barks, scene-load cancel |
| `Assets/Scripts/Dialogue/DialoguePresenter.cs` / `DialogueOverlayView.cs` | Runtime-built overlay, same 1920×1080 / match-width scaler as `PlayerHUD` (child of the service) |
| `Assets/Scripts/Dialogue/PlayerFocusGate.cs` | What input a dialogue blocks |
| `Assets/Scripts/Dialogue/HomeIntroRunner.cs` | Home scenario (coroutine) |
| `Assets/Scripts/Dialogue/DialogueBarkTrigger.cs` | One-shot bark box (position test, no collider) |
| `Assets/Data/Dialogue/` | Line assets (edit texts here) |
| `Assets/Resources/Dialogue/DialogueSettings.asset` | Speeds, timers, overlay fonts / materials / shader |
| `Assets/Editor/DialogueContentBuilder.cs` | **Voting Sim → Dialogue → Build MVP Content** |

## Rules

- Launch by asset reference: `Play` (yieldable, check `WasCancelled`), `PlayNonBlocking`, `TryPlayBark`.
- `FullLock` also locks look; `SeatedConversation` leaves look free. Both block movement, stand-up, E/F, inventory.
- The pause phone opens during dialogue (no advance, timers freeze). While the phone is open the dialogue overlay is hidden so the phone stays in front; it returns when the phone closes. The browser feed is blocked while any dialogue is active.
- Typewriter and blips: blocking, external speech, no `voicedLine`. Without blip clips a generated tone is used.
- While the typewriter is running, the hint reads "Пропуск"; the first LMB / Space press reveals the rest of the line. After that the hint reads "Далее" and the next press advances.
- After a timed line is fully shown, a bar under the body counts down the auto-advance: it fades in at full width, shrinks toward the center, and fades out when the line ends. Manual lines have no bar. The countdown and the bar freeze with the pause phone (`Time.deltaTime`).
- `disableAutoAdvanceTimers` affects blocking lines only; non-blocking lines always time out. The bar follows the same rule: hidden on blocking lines when timers are disabled, still shown on non-blocking lines.
- Highlight words with `<kw>…</kw>`.
- Future name placeholders use `PlayerData.firstName`, not the surname.
- One-shot keys reset on `ElectionSession.NewGameStarted` (`ElectionSession` is in its own asmdef, so it cannot call the service).

## Known limits

- `TvStudioController` has no program switching, so the home intro does not change the TV picture.
- The home intro does not notify quest steps; step 2 is completed by the door.
- `PollingStationSceneBuilder` rebuilds drop the NPC's `registrationDialogue`; run Build MVP Content again.
- `docs/ROADMAP.md` still says dialogues pause the world; fix when merging (on user request).

## Manual QA

- Home: news types and auto-advances, thoughts are instant italics without blips; look works, Space does not stand up. After a news line finishes typing, the countdown bar appears under the text and shrinks; thoughts have no bar.
- P during news: typing and timers freeze, LMB / Space do nothing to the dialogue; B does nothing. The phone is in front; dialogue text is not drawn over it. After closing the phone the same line continues.
- Closing the last line with Space does not stand up or jump.
- After thoughts: open feed (B), close it → light thoughts, player can stand up meanwhile.
- Commission member: E with passport → dialogue → passport taken, items appear on the desk; quest step 4 completes after the talk.
- Street bark: once per playthrough; again after a new game.
- Loading a scene during a subtitle clears it.

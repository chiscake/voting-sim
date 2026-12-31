# Street Traffic & Home Exit Cutscene

Agent reference for the `Street` traffic system, vehicle audio, and the standalone `HomeExitCutscene` scene.

## Traffic Architecture (`Assets/Scripts/Street/`)

`TrafficController` is split into focused `partial` files so scene serialization in `Street.unity` remains intact while keeping subsystems isolated:

| File | Responsibility |
| --- | --- |
| `TrafficController.cs` | Core lifecycle (`OnValidate`, `InitializeTraffic`, `Update`), scene references, `TrafficSettings` accessors, crosswalk/obstacle caching, player crossing-zone detection |
| `TrafficController.Types.cs` | Nested settings and runtime types (`BusRouteSettings`, `TurnRouteSettings`, `Lane`, `Car`, `ObstacleSpan`, `TurnFootprint`) |
| `TrafficController.Spawning.cs` | Lane prefill, spawn intervals, clearance checks, prefab selection, bounding-box dimensions |
| `TrafficController.Movement.cs` | Directional car stepping, leader following, crosswalk yielding, S-curve lane changes and return-to-lane |
| `TrafficController.Buses.cs` | Bus route setup, stop dwell timers, dynamic bus obstacles for overtaking cars |
| `TrafficController.Turns.cs` | Cubic Bezier intersection turns, conflict-interval yield checks, footprint overlap tests |
| `TrafficController.Audio.cs` | Runtime attachment of `BusEngineSound`, `CarEngineSound`, and 3D bus door one-shots |
| `TrafficSettings.cs` | ScriptableObject holding all 39 tunable traffic & audio parameters |

### Tuning Traffic Without Editing `Street.unity`

- Active settings asset: `Assets/Data/Street/TrafficSettings_Street.asset` (assigned to `TrafficController.settings` in `Street.unity`).
- Edit speeds (`speedMin`, `speedMax`, `acceleration`, `braking`), lane density, spawn intervals, lane-change margins, turn geometry, or engine/door audio volumes & 3D distances directly on the asset.
- Changes take effect immediately through `TrafficController`'s property accessors; scene fallback fields remain serialized for backward compatibility if `settings` is unassigned.

### Vehicle Audio

- **`BusEngineSound`**: continuous looping engine clip blending between `movingVolume` and `stoppedVolume` over `transitionSeconds` (`Time.unscaledDeltaTime`). In `Street`, configured with `spatialBlend = 1`, linear rolloff (`minDistance = 4`, `maxDistance = 55`), `dopplerLevel = 0`.
- **`CarEngineSound`**: dual looping sources (`Move` + random `Idle` clip) crossfaded smoothly via `SmoothStep` when speed crosses `carEngineMovingThreshold`. Configured with `spatialBlend = 1`, linear rolloff (`minDistance = 2`, `maxDistance = 18`), `dopplerLevel = 0`.
- **Bus doors**: played on the bus's root `AudioSource` (reused, not duplicated) with linear rolloff (`minDistance = 4`, `maxDistance = 45`).

## Home Exit Cutscene (`Assets/Scenes/HomeExitCutscene.unity`)

Flow: `Home` → black fade (`SceneFadeOverlay`) → `HomeExitCutscene` → black fade → `Street` (`targetSpawnPointId = "BusStopArrival"`).

- **Trigger (`DoorInteractable`)**: configured with `cutsceneSceneName = "HomeExitCutscene"` and `cutsceneAllowedPhase = ElectionPhase.OnlyBeforeVoting`. Before voting, interacting with the apartment exit door locks player input and calls `SceneTransitionManager.StartCutscene(...)`. After voting, the door skips the morning-departure cutscene and loads `Street` directly.
- **Transition (`SceneTransitionManager` + `SceneFadeOverlay`)**: `StartCutscene` stores `PendingCutsceneTargetSceneName` / `PendingCutsceneTargetSpawnPointId` and calls `SceneFadeOverlay.FadeToBlackAndLoadCutscene`, which loads `HomeExitCutscene` underneath while keeping `alpha = 1`. Note: `SceneFlashOverlay` (white passport-photo flash in `MainMenu`, `sortingOrder = 1000`) remains separate from `SceneFadeOverlay` (black fade, `sortingOrder = 1001`).
- **Standalone Controller (`DoorCutsceneController`)**:
  - Runs automatically on `Start()` (`playOnStart = true`), consuming the pending target from `SceneTransitionManager` or falling back to its serialized `targetSceneName` / `targetSpawnPointId` when launched directly in Play Mode.
  - Spawns a lightweight `CutsceneActor` (`CharacterController` matching `Player.prefab` dimensions + chosen character prefab from `PlayerData` and `PlayerCharacterCatalog`, with head visible and `Resources/Animations/PlayerLocomotion`).
  - No `Player` or `PlayerHUD` exists in `HomeExitCutscene.unity`; `QuestGuideManager` automatically hides its task panel when `_player == null`.
  - Toggles both `Camera.enabled` and `AudioListener.enabled` per shot (`Camera1` → `Camera2` → `Camera3`) so only one `AudioListener` is active at a time.
  - Fades out bus engine and door audio alongside `SceneFadeOverlay.FadeToBlackAndLoadScene`.

## Manual QA Checklist (Play Mode)

1. **Full flow (`MainMenu` → `Home` → `HomeExitCutscene` → `Street`)**:
   - Create a character (try both M and F models), wake up on the sofa in `Home`, pick up passport, complete step 2 at the exit door.
   - Verify smooth fade to black (player cannot walk during fade), no HUD / quest panel / phone UI during cutscene, chosen character model walks down the porch steps with head visible and walk animation, no "2 audio listeners" console warning.
   - Verify Shot 1 (porch exit), Shot 2 (approaching bus stop), Shot 3 (bus arrives, engine softens on stop, door sound plays, audio fades out with screen fade), and arrival in `Street` at `BusStopArrival` with quest guide restored.
2. **Direct Play Mode in `HomeExitCutscene.unity`**:
   - Press Play directly in `HomeExitCutscene`; verify fallback character prefab spawns, all 3 shots play, and `Street` loads at `BusStopArrival`.
3. **Post-voting door behavior**:
   - After casting ballot and returning to `Home`, verify exiting via `Door` skips `HomeExitCutscene` and loads `Street` directly.
4. **Street traffic & dialogues**:
   - Verify cars spawn, yield at crosswalk when player enters crossing zone, change lanes around stopped buses, execute intersection turns, and crossfade move/idle engine sounds.
   - Tweak `speedMax` in `Assets/Data/Street/TrafficSettings_Street.asset` and verify cars react without editing `Street.unity`.
   - Verify `NPC_Passerby` at `(8, 0.13, -9.5)` and `Bark_Passerby` trigger dialogues normally.

# AGENTS.md

## Language

- **Reply in the user's language** (match the language of their latest message). Code and this file stay English unless project rules say otherwise. Commit messages are always in Russian (see Git / LFS).
- **Pull requests in Russian:** write PR titles and descriptions in Russian.

## Rules for this file

- This file is for AI coding agents only. Keep all content in English.
- Include only information needed for fast orientation and navigation — no fluff, no human-facing docs.

## Project Overview

**voting-sim** — Unity educational voting-procedure simulator (first-person, greybox → MVP).

| Item   | Value                                                 |
| ------ | ----------------------------------------------------- |
| Engine | Unity **6000.6.6f1**                                  |
| Render | URP (`com.unity.render-pipelines.universal` 17.6)     |
| Input  | New Input System (`Assets/InputActions.inputactions`) |
| UI     | uGUI + TextMesh Pro (core only; no Examples & Extras); Figma UI Kit — see [`docs/agents/ui-kit.md`](docs/agents/ui-kit.md) |
| Target | Windows desktop MVP                                   |

## Repo layout

| Path                                                      | Role                                                                  |
| --------------------------------------------------------- | --------------------------------------------------------------------- |
| `Assets/Scripts/`                                         | Gameplay C# (player, interact, ballot, inventory, pause)              |
| `Assets/Scripts/PlayerController/`                        | Movement / look / interaction / inventory handlers                    |
| `Assets/Scripts/InteractableObjects/`                     | World interactables (e.g. ballot)                                     |
| `Assets/Scenes/`                                          | Scene root: only the main game scenes (`MainMenu`, `Home`, `PollingStation`, `Street`) |
| `Assets/Scenes/Tests/SampleScene.unity`                   | Dev/test sandbox — keep; do not replace with the polling station      |
| `Assets/Scenes/Tests/`                                    | Test/sandbox scenes: `SampleScene`, `PoseTest`, `InteractionRaycastTest`, `ProfilePhotoTest`, legacy `CharacterCreationScene` |
| `Assets/Scenes/Preview/`                                  | Preview scenes: `CharacterPreview`, `CharactersPreview`, `NaturePreview` |
| `Assets/Scenes/PollingStation.unity`                      | Sports-hall greybox 12×24×6 (specs); windows W, doors E               |
| `Assets/Scripts/MainMenu/`, `Assets/Data/MainMenu/`       | Diegetic main menu ("passport desk") scripts and configs; see Main menu |
| `Assets/Prefabs/Player.prefab`                            | FPS player extracted from SampleScene                                 |
| `Assets/Prefabs/PlayerHUD.prefab`                         | Canvas (inventory / KeyHint / crosshair)                              |
| `Assets/Scripts/UI/`, `Assets/Prefabs/UI/`, `Assets/UI/`  | Figma UI Kit (theme tokens, kit components, Nunito)                   |
| `Assets/Fonts/Nunito/`                                    | Nunito TTFs (Cyrillic) for TMP kit fonts                              |
| `Assets/Settings/`                                        | URP PC/Mobile assets + volume profile                                 |
| `Assets/QuickOutline/`                                    | Outline plugin (Scripts + Resources only)                             |
| `Art/Source/`                                             | Blender sources (outside Unity). Mirror: `Shared/`, `Interior/<Loc>/` |
| `Assets/Art/Interior/PollingStation/`                     | Sports-hall runtime art (FBX, Materials, Textures, Prefabs)           |
| `Assets/Art/Interior/Home/`                               | Home location runtime art (same subfolders)                           |
| `Assets/Art/Exterior/<Location>/`                         | Exterior per location (e.g. `Street/`)                                |
| `Assets/Art/Shared/`                                      | Shared `M_*` materials & `T_*` textures (no `.blend` under Assets)    |
| `Assets/Materials/`, `Prefabs/`, `Sprites/`, `Inventory/` | Greybox mats (`M_*`), UI prefabs, test sprites/items                  |
| `Packages/`, `ProjectSettings/`                           | UPM + Unity project settings                                          |
| `docs/ROADMAP.md`                                         | Product roadmap (Russian; human planning)                             |
| docs/CREDITS.md                                         | Third-party asset attribution (Quaternius and others)                 |
| `docs/agents/blender-unity-textures.md`                   | Bake/resolution + Blender↔Unity MCP material/texture runbook          |
| `docs/agents/quaternius-characters.md`                    | Quaternius modular character assembly runbook                         |
| `docs/agents/ui-kit.md`                                   | uGUI UI Kit tokens, components, KeyHint Variant 1, scope              |
| `docs/agents/pose-system.md`                              | Sit pose authoring, PoseTest bake, player/NPC playback                |
| `docs/agents/player-locomotion.md`                        | Generated UAL1 locomotion / jump / sit Animator controller            |
| `docs/agents/dialogue-system.md`                          | Subtitles / dialogues / barks runbook and manual QA                   |
| `docs/agents/lighting.md`                                 | PollingStation baked lighting setup, rebake checklist, pitfalls       |
| `.cursor/rules/`                                          | Cursor agent rules (skills routing, conventions); `ui-kit.mdc`        |
| `.gitignore` / `.gitattributes`                           | Unity ignore + YAML merge + Git LFS                                   |

## Art naming and materials

- **Sources:** `.blend` only under `Art/Source/` (Git LFS). Do not keep editable Blender files under `Assets/`.
- **Runtime:** FBX / textures / `.mat` / art prefabs under `Assets/Art/…`.
- **Prefixes:** `M_` materials, `T_` textures (Latin PascalCase). FBX/prefab names stay readable without `SM_`/`PF_`.
- **Shared-first:** new materials go in `Assets/Art/Shared/Materials` (and `Art/Source/Shared/MaterialsLibrary.blend`). Location folders hold unique texture content; local `.mat` only for true one-shots.
- **Remapper:** [`Assets/Editor/SharedMaterialRemapper.cs`](Assets/Editor/SharedMaterialRemapper.cs) matches Blender slot names to Shared materials by **exact** name — keep Blender material names = Unity `M_*` names.
- **Pipeline details:** [`docs/agents/blender-unity-textures.md`](docs/agents/blender-unity-textures.md) (resolution formula, bake, MCP runbook, pilot tile).
- **Moves inside `Assets/`:** Unity Editor / Unity MCP only (preserve GUID/`.meta`), then `git add -A`. Do not `git mv` the same assets in parallel.

## Attribution

- **Quaternius** ([https://quaternius.com/](https://quaternius.com/)) is a 3D asset source for this project (assets under Assets/Art/Quaternius/ and ArtSources/Quaternius/).
- When implementing the in-game **About** / authors / credits UI, credit Quaternius and include that link. See [docs/CREDITS.md](docs/CREDITS.md).

## Current gameplay state

Implemented (prototype in `SampleScene`): FPS walk/look/sprint/jump; raycast interact (E); grab/throw/drop; inventory hotbar; ballot draw UI; pause menu; QuickOutline highlights. Candidate catalog ScriptableObjects; ElectionSession picks X per playthrough; phone BrowserFeed lists intro + selected candidates; CandidateStandDisplay stub for world stands. App chrome UI Kit (Nunito Cyrillic, tactile buttons, Character Creation + phone + HUD KeyHint) — see [`docs/agents/ui-kit.md`](docs/agents/ui-kit.md). Sit poses: PoseTest authoring + baked sofa/office-chair playback — see [`docs/agents/pose-system.md`](docs/agents/pose-system.md). Player locomotion / jump / sit Animator: [`docs/agents/player-locomotion.md`](docs/agents/player-locomotion.md).

Not done yet (roadmap Stage 1–2+): furnish polling station (desk/booth/urn); registration desk flow; ballot validation; ballot box; on-screen guidance; ballot **paper** UI (out of UI Kit scope for now); final art and audio for the main menu; Windows build polish.

## Main menu

`MainMenu.unity` is a greybox office: paper sheets on the desk (play / settings / credits / exit), a phone with the settings page, and a photo corner with the character creation form. It replaces the old `CharacterCreationScene`.

- The scene is generated: **Voting Sim → Build Main Menu Scene** (`Assets/Editor/MainMenuSceneBuilder.cs`). A rebuild overwrites hand edits.
- Art swap: each object is a `Slot_*` root (keeps the collider) with a `Placeholder_Mesh` child to replace.
- Configs in `Assets/Data/MainMenu/`: `MenuConfig` (title, credits), `PlayerCharacterCatalog`, `MenuAudioSlots` (empty clips are silent).
- Phone settings page: **Voting Sim → Build Phone Settings Page**; shared by the menu and the in-game pause phone.

Greybox room scene exists: `PollingStation.unity` (rebuild via menu **Voting Sim → Build Polling Station Greybox Scene** or `PollingStationSceneBuilder.Build`).

## Required skills (read before related work)

Agent skills live under the user's installed skills roots (e.g. `.agents/skills/`) and project [`.cursor/skills/`](.cursor/skills/). **Read the matching `SKILL.md` before implementing.** Cursor rules in `.cursor/rules/` reinforce this.

| When                                                  | Skill name                                                                                                                         |
| ----------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------- |
| Any Unity `.cs` / MonoBehaviour                       | `unity-csharp-scripting`                                                                                                           |
| Input / `.inputactions` / actions                     | `unity-input-system`                                                                                                               |
| UI without named framework                            | `ui` (then route)                                                                                                                  |
| Canvas / RectTransform / uGUI                         | `ui-ugui` (+ [`docs/agents/ui-kit.md`](docs/agents/ui-kit.md) for kit screens)                                                      |
| Voting Sim UI Kit / Nunito / KeyHint                  | Read [`docs/agents/ui-kit.md`](docs/agents/ui-kit.md); rule `.cursor/rules/ui-kit.mdc`                                              |
| Colliders, triggers, raycasts miss                    | `physics-3d-collision`                                                                                                             |
| Drive Editor / scenes / batch / tests                 | `unity-cli` (+ `unity-pipeline` if Editor is open)                                                                                 |
| Cloud Agent Unity launch / Scene Unlit / Safe Mode    | `unity-cloud-agent` (`.cursor/skills/`) — prefer over bare `unity-cli` help on this env                                            |
| URP Volume / post-processing                          | `urp-postprocessing`                                                                                                               |
| Add/remove/upgrade UPM packages                       | `unity-package-management`                                                                                                         |
| TMP fonts / atlas / performance                       | `optimize-text-mesh-pro`                                                                                                           |
| Project Auditor CSV fixes                             | `project-auditor-fixes`                                                                                                            |
| Blender procedural shader / node assembly             | `blender-shader-assembly` (`.cursor/skills/`)                                                                                      |
| Furniture / arch UV stretch, grain, islands           | `blender-uv-furniture` (`.cursor/skills/`)                                                                                         |
| Bake tile/atlas → `T_*` / `M_*`, FBX for single props | `blender-unity-textures` (`.cursor/skills/`; see [`docs/agents/blender-unity-textures.md`](docs/agents/blender-unity-textures.md)) |
| Room/location bake manifest + FBX gate                | `art-bake-orchestrator` (`.cursor/skills/`)                                                                                        |
| Sit poses / PoseTest / bake / seated look             | Read [`docs/agents/pose-system.md`](docs/agents/pose-system.md)                                                                    |
| Player locomotion / jump / sit Animator               | Read [`docs/agents/player-locomotion.md`](docs/agents/player-locomotion.md)                                                        |

Do **not** pull unrelated stacks (MAUI, Blazor, web, etc.) into this repo.

## Setup / open project

- Open folder in Unity Hub with Editor **6000.6.6f1** (or matching 6000.6.x).
- First open generates `Library/` (gitignored). Wait for import + script compile.
- CLI (if installed): `unity` / Unity Editor batchmode against this project path.
- Do not commit `Library/`, `Temp/`, `Logs/`, `UserSettings/`, `obj/`, Builds.

## Cloud Agents (voting-sim Unity environment)

- Env branch / config: `cursor/unity-cloud-env-5057`, `.cursor/environment.json` (sourced from `.cursor/scripts/`).
- Wrapper: `/usr/local/bin/unity` → Editor. **Never** run `unity --help` against an unpatched wrapper (hangs). Prefer `unity --version` or read the wrapper. Official `unity-cli` skill assumes a different `unity` binary — on this env follow `unity-cloud-agent` first.
- Batchmode import/tests: already done in env `install` with `xvfb-run` + `-nographics`.
- Headed Scene work: `DISPLAY=:1`, `LIBGL_ALWAYS_SOFTWARE=1`, `GALLIUM_DRIVER=llvmpipe`, `-force-glcore`. Read skill `unity-cloud-agent`.
- Personal license is activated via Cloud secrets; ignore Hub access-token noise unless license-missing greps match.
- Before relaunch after kills: `pkill` Editor tree + `rm -f Temp/UnityLockfile` (start script clears lockfile if no PID).

## Development workflow

- Prefer English in code, comments, and agent docs.
- **Scene organization:** the root `Assets/Scenes/` holds only the main game scenes: `MainMenu.unity`, `Home.unity`, `PollingStation.unity`, `Street.unity`. Put every test/sandbox scene (e.g. `SampleScene`, `PoseTest`, `InteractionRaycastTest`, `ProfilePhotoTest`) in `Assets/Scenes/Tests/`, and every preview scene (e.g. `CharacterPreview`) in `Assets/Scenes/Preview/`. Do not add test or preview scenes to the `Assets/Scenes/` root.
- `SampleScene` (`Assets/Scenes/Tests/SampleScene.unity`) = tests/sandbox. New playable space (polling station greybox) = **new scene** in the `Assets/Scenes/` root; add to Build Settings when ready; do not overwrite SampleScene.
- Keep `.meta` files with their assets; never hand-delete `.meta` without the asset (or vice versa).
- Prefer editing scenes/prefabs via Unity Editor or `unity-cli` / pipeline when available — avoid huge blind YAML edits unless necessary.
- UPM: use Package Manager / `unity-package-management` skill — avoid casual hand-edits to `Packages/manifest.json`.
- Roadmap is Russian in `docs/ROADMAP.md`; translate intent when aligning work — do not rewrite it unless asked.

## Code style

- C# / Unity idioms per `unity-csharp-scripting` (lifecycle, `[SerializeField]`, no heavy `Find` in `Update`).
- New scripts under `Assets/Scripts/` (or a clear subfolder); match existing handler split under `PlayerController/`.
- uGUI for runtime UI unless a decision is made to migrate.
- New Input System only — do not reintroduce legacy `Input.GetAxis` / `Input.GetKey` for gameplay.
- **Encoding:** all text sources UTF-8 (see root `.editorconfig` `charset = utf-8`). Never save `.cs` as Windows-1251 — Cyrillic comments break on GitHub and other machines.
- **Edit Mode preview on prefabs:** scripts with `[ExecuteAlways]` / `[ExecuteInEditMode]`, `OnValidate`, or `EditorApplication.delayCall` previews must not run on **Prefab Assets** (Project window selection, reimport, domain reload). Guard every such entry point (and any create / reparent / `DestroyImmediate` / transform or mesh mutation it reaches) with a Prefab Asset check: in the Editor `EditorUtility.IsPersistent(this) || EditorUtility.IsPersistent(gameObject) || !gameObject.scene.IsValid()`; outside the Editor `!gameObject.scene.IsValid()`. Scene instances and Prefab Mode contents are not persistent and have a valid scene, so their preview still runs. See `IsPrefabAsset()` in `PassportOpenable`, `PassportDataPage`, `BallotSheetView`. Preview objects must also never be saved into a prefab asset (tear them down before saving).
- **Unity 6000.6 API hygiene (0 CS0618 / UAC0005 warnings):** use `FindAnyObjectByType<T>()` instead of `FindFirstObjectByType<T>()`; use `FindObjectsByType<T>(FindObjectsInactive)` without the `FindObjectsSortMode` argument; do not call `AppDomain.CurrentDomain.GetAssemblies()` — use `UnityEngine.Assemblies.CurrentAssemblies.GetLoadedAssemblies()`, `TypeCache`, `CompilationPipeline`, or `Type.GetType(...)` instead.

## Testing

- Manual play in Editor (SampleScene / future station scene).
- `com.unity.test-framework` is present; add EditMode/PlayMode tests under `Assets/` when introducing non-trivial logic (ballot validity, voter state).
- With Editor + pipeline: `unity command` test runners per `unity-cli` / `unity-pipeline`.

## Build

- MVP target: Windows standalone (roadmap Stage 4).
- Use Unity Build Settings / CLI build — do not commit build output folders.

## Git / LFS

- Branch work away from `main` for features. **Branch naming:** long-lived topic branches `feat/<system>` (e.g. `feat/hud`, `feat/menu`, `feat/polling-station`); a sub-topic is `feat/<system>/<subsystem>` (e.g. `feat/audio/sfx`). Names are English kebab-case. Git cannot keep `feat/audio` and `feat/audio/sfx` at the same time, so a parent branch must be removed (or never created) before its sub-branches. Topic branches are periodically merged into `main` and then fast-forwarded back to `main`.
- **Commit message format (all branches):** [Conventional Commits](https://www.conventionalcommits.org/) with a **bulleted body**.
  - Subject: `type: short description` — types include `feat`, `fix`, `docs`, `refactor`, `style`, `test`, `chore`, `build`, `ci`, `perf`.
  - Body: bullet list of what changed (`- …`).
  - On **all branches** (`main`, `feat/*`, and any other): subject description and bullets in **Russian** (type stays English), using past tense / past-passive participle form («добавлено/добавлена/добавлены», «исправлено», «обновлено»), not infinitive («добавить»).
  - Example:

    ```
    feat: greybox сцена избирательного участка, очистка и база для арта

    - добавлена сцена PollingStation
    - удалены туториалы TMP/URP
    - настроен EditorConfig UTF-8
    ```

- **Merging into `main`:** merge commit must use the same format and **summarize** what the branch adds (not a bare `Merge branch …`).
  - Write the summary from `main`'s point of view: only what changes compared to `main`. Do not mention bugs that were introduced and fixed inside the branch itself; list a fix only if the bug already existed in `main`.
- **Bug-fix provenance on feature branches:** after describing a fix in a commit body, note where the bug came from, e.g. `(баг появился в <hash> этой ветки)` or `(баг был в main)`, so the merge summary can tell them apart.
- `.gitattributes`: text/diff for C#/shaders; `merge=unityyamlmerge` + `eol=lf` for Unity YAML; Git LFS for images, audio, video, 3D, fonts, `.dll`, `.unitypackage`, etc. Also LFS for `.blend` / `.fbx` / `.glb`.
- Never commit secrets or local Editor caches.
- **Preflight hook:** enable once per clone with `git config core.hooksPath .githooks`. Before each commit `.githooks/pre-commit` runs `tools/preflight.sh` (no Unity needed): `.meta` pairing, Build Settings scenes present, Unity version `6000.6.6f1`, no `Library/`/`Temp/`/build folders, UTF-8, no conflict markers, large files via LFS, locomotion builders/UAL1 changes ship with `PlayerLocomotion.controller`. `tools/preflight.sh --all` checks the whole repo. Bump `EXPECTED_UNITY_VERSION` in the script when upgrading Unity on purpose.

## Cleanup policy

Already removed: URP `TutorialInfo`, root `Readme.asset`, TMP `Examples & Extras`, QuickOutline `Samples`.
Keep unless asked otherwise: test sprites (`Коля`, `Серая сфера`), `Sphere` prefab, `NewItemData`, TMP core (`Fonts` / `Resources` / `Shaders`), QuickOutline Scripts + Resources.

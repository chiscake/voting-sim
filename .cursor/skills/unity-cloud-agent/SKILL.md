---
name: unity-cloud-agent
description: Cloud Agent rules for voting-sim Unity on software GL — launch profiles, Safe Mode, Scene Unlit capture, lockfiles, Library media paths. Use when running Unity on Cursor Cloud, capturing Scene View, or debugging Editor hangs.
---

# Unity Cloud Agent (voting-sim)

## Hard rules (do not violate)

1. Never run `unity --help` / bare GUI probes against an unpatched Editor wrapper (hangs). Use `unity --version`, or `unity --help` only after the wrapper prints usage without launching the Editor.
2. Never `-executeMethod` / Pipeline-drive a brand-new Editor script until the project compiles with zero `error CS` in the log (or console). Temp helpers must use known public APIs for Unity 6000.6 only.
3. If Enter Safe Mode appears: you introduced compile errors. Fix or delete the helper, kill the Editor tree, clear `Temp/UnityLockfile`, relaunch without executeMethod. Do not click through Safe Mode as a workflow.
4. Scene View Unlit ≠ `sceneLighting = false` ≠ `AddCameraMode("Unlit")`. True Unlit is the Scene toolbar solid-circle (tooltip Unlit Draw Mode). Prefer desktop click + proof crop of blue highlight.
5. Do not ask `-batchmode -nographics` to produce Scene Unlit screenshots.
6. Do not leave `strace -f` attached across full project load.
7. Do not leave broken temp scripts under `Assets/Editor/` after the task.

## Kill + lockfile before relaunch

```bash
pkill -9 -f '/opt/unity/6000.6.6f1/Editor/Unity' 2>/dev/null || true
pkill -9 -f 'UnityPackageManager|Unity.DataStore|Unity.ILPP|ScriptCompilationBuildProgram|bcl.dll' 2>/dev/null || true
rm -f /agent/repos/voting-sim/Temp/UnityLockfile
```

## Headed launch (Scene / Unlit)

```bash
export DISPLAY=:1
export LIBGL_ALWAYS_SOFTWARE=1
export GALLIUM_DRIVER=llvmpipe
export SDL_VIDEODRIVER=x11
export UNITY_THISISABUILDMACHINE=1

unity -force-glcore \
  -projectPath /agent/repos/voting-sim \
  -logFile /tmp/unity-editor.log
```

Wait until the log has no `error CS` and the main window exists before automation.

## Batchmode launch (import / tests / vetted executeMethod)

```bash
xvfb-run -a unity -batchmode -nographics -quit \
  -projectPath /agent/repos/voting-sim \
  -logFile /tmp/unity-batch.log
```

Add `-executeMethod` only after a clean compile.

## Unlit Scene capture recipe (toolbar truth)

1. Open the target scene (e.g. `Assets/Scenes/PollingStation.unity`).
2. Maximize Unity; maximize Scene pane (`Shift+Space`).
3. Close the floating MCP Setup window if present.
4. Hierarchy: select the prop → Frame (F). Hide large architecture via Hierarchy eye if it steals framing.
5. Scene toolbar draw-mode cluster: Wireframe, Shaded Wireframe, Unlit (solid circle), Shaded. Hover for tooltip Unlit Draw Mode. Click until the icon stays blue.
6. Do not trust `EditorApplication.ExecuteMenuItem("Scene View/Render Mode/Unlit")` or `AddCameraMode("Unlit")`.
7. Prefer desktop screenshot of Scene view, or `InternalEditorUtility.ReadScreenPixel` on the SceneView window — not `SceneView.camera.Render()`.
8. Orbit: on XFCE, Alt-drag may move the window; use Scene gizmo cones.
9. Under software GL, Shaded can look flat cyan — that is not Unlit.
10. Save a proof crop of the Unlit toolbar highlight under `/opt/cursor/artifacts/` when required.

## Framing checklist

- Name the GameObject in the kickoff.
- Select + FrameSelected / pivot from that renderer's bounds only.
- Isolate or hide hall/building meshes for prop-tight shots.
- Capture Front/Back via gizmo axes.

## Media paths and when to open a PR

- Chat review PNGs: `/cursor/stores/self/media/<topic>/…` as `![alt](/cursor/stores/self/media/...)`.
- Walkthrough evidence: `/opt/cursor/artifacts/` (`walkthrough-artifacts` skill).
- Open a repo PR for env/skill/AGENTS or game asset changes — not solely to attach Library screenshots.
- Optional: merge `cursor/unity-cloud-env-5057` and rebuild the Cloud env snapshot.

## License

Ignore Hub access-token noise when Personal success lines appear. Fail only on missing-license / activation errors.

## Software Terms modal (headed)

Headed Editor may block on **Unity Editor Software Terms** until Accept. Acceptance is stored as:

`~/.local/share/unity3d/prefs` → `<pref name="Terms-<md5>" type="int">1</pref>`

where `<md5>` is `md5sum` of `/opt/unity/6000.6.6f1/Editor/Data/Resources/UnityEditorSoftwareTerms.rtf` (for 6000.6.6f1: `a406f2015eeb4822cbb013b27860953b`).

Cloud `start` / `install` (`.cursor/scripts/cloud-start.sh`, `cloud-install.sh`) seed this pref automatically. If a new Editor version ships new terms text, the MD5 changes — re-run start or Accept once, then the new key is written.

If the modal still appears: click Accept/Agree, then continue. Do not treat it as a license failure.

## XFCE / desktop tips

- Maximize Editor (title bar double-click); maximize Scene with `Shift+Space`.
- Dismiss Coplay MCP Setup with the window X (not always modal).
- First click on Unlit may not stick — click again until the solid-circle icon stays blue.
- Alt-drag orbit can move the XFCE window instead of the Scene camera; use Scene gizmo cones / View menu.
- Cyan flat Shaded under software GL is not Unlit; Unlit shows albedo textures.

## Kickoff template

Paste into future worker briefs:

```text
Headed Unlit capture: use unity-cloud-agent. Object: <Name>. Scene: PollingStation.
Deliver PNGs to /cursor/stores/self/media/<topic>/ and Unlit toolbar proof to /opt/cursor/artifacts/.
No unity --help. No executeMethod until zero error CS. No Safe Mode click-through.
```

## Related skills

Prefer this skill first on Cloud Agents. On this image `/usr/local/bin/unity` is the **Editor wrapper**, not Unity Technologies’ multi-command CLI.

### Adopt / keep

| Skill | Verdict |
| --- | --- |
| `unity-technologies/skills@unity-cli` | Adopt conceptually (already in AGENTS). Do not follow bare `unity --help` against the Editor wrapper. Install the real CLI under another name (`unity-cli` / `ucli`) before PATH-order changes. |
| `unity-technologies/skills@unity-pipeline` | Adopt when Editor + `com.unity.pipeline` are available; still fix CS errors rather than Safe Mode click-through. |
| `unity-csharp-scripting`, `unity-input-system`, physics/UI skills | Keep existing gameplay routes. |
| `unity-package-management`, `ui-ugui`, `urp-postprocessing` | Keep existing routes. |
| Cursor `walkthrough-artifacts` | Keep for `/opt/cursor/artifacts/` proof crops. |

### Gaps this skill covers

| Gap | Why public skills miss it |
| --- | --- |
| Editor wrapper vs Unity CLI PATH clash | Official CLI assumes `unity` is its own binary |
| Software GL / llvmpipe / `-force-glcore` | No Mesa Cloud skill in `npx skills find` hits |
| True Scene Unlit toolbar on Unity 6000.6 | No skill documents builtin vs `AddCameraMode` trap |
| Safe Mode from temp capture helpers | Official recovery ≠ ban executeMethod-before-compile |
| Library `media/` vs PR policy | Project-specific |
| XFCE Alt-drag steals orbit | Desktop-specific |

### Skip

Browser screenshot packs (`openai/skills@screenshot`, etc.), unrelated `frame-capture`, generic “cloud agent” packs, and `safe-mode` skills that are not Unity Safe Mode.

Search queries used: `npx skills find` with `"Unity"`, `"Unity Editor"`, `"scene capture"`, `"cloud agent"`, `"unity-cli"`, `"screenshot"`, `"software rendering"`, `"llvmpipe"`, `"mesa"`, `"Safe Mode"`.

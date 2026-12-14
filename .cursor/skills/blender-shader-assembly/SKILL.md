---
name: blender-shader-assembly
description: >
  Use when creating or tweaking Blender procedural material node graphs (wood,
  fabric, plaster) in MaterialsLibrary or location .blend files; when the user
  mentions node assembly, Wave/Noise wood, fabric weave, or Shared-first materials
  before bake; or when capturing lookdev preview PNGs via Blender MCP (Eevee
  timeouts, execute_blender_code failures, Windows AgentStores media paths).
---

# Blender shader assembly

Procedural materials live as **assemblies**. Export/Unity uses a paired **baked**
material (`*Image` or `M_*`) — never ship raw procedurals via FBX.

Canonical texture/bake rules: [`docs/agents/blender-unity-textures.md`](../../../docs/agents/blender-unity-textures.md).
Bake/export: skill `blender-unity-textures`. Room batch: `art-bake-orchestrator`.

## When to use

- New wood / fabric / paint / plaster look in Blender
- Edit Wave, Noise, ColorRamp, Mapping on an existing assembly
- Add material to `Art/Source/Shared/MaterialsLibrary.blend` (Shared-first)
- Lookdev preview PNGs through live Blender MCP on this machine

**Not this skill:** resolution formula, Cycles bake, Unity importer, UV stretch fixes.

## Contract

| Role | Blender name | Purpose |
| --- | --- | --- |
| Assembly | `Walnut`, `Wall`, … | Procedural graph for lookdev / bake source |
| Baked | `WalnutImage` / prefer Unity slot `M_Walnut` | Image Texture → Principled → Output only |

Keep both. Do not delete the assembly after bake.

## Rules

1. Shared-first: new reusable mats go in `MaterialsLibrary.blend`; Unity `.mat` under `Assets/Art/Shared/Materials` as `M_PascalCase`. Blender slot names for remapper must match Unity mat names exactly when exporting.
2. Find nodes by `n.type` (e.g. `BSDF_PRINCIPLED`, `TEX_IMAGE`), never by localized UI names.
3. Prefer **Object** coordinates for procedural wood/plaster on furniture; **UV** when the bake target is a repeating tile plane or atlas.
4. Flat colors (plastic, metal, glass): Principled numbers only — no bake; Unity sets Base Color + Smoothness + Metallic.
5. Run helpers via Blender MCP by pasting/executing script file contents (not as add-ons).

## Workflow

1. Open/target the correct `.blend` (`MaterialsLibrary` or location file).
2. Create or edit the assembly graph (see [reference.md](reference.md)).
3. Ensure a Principled BSDF feeds Material Output.
4. For lookdev tiles, use LookdevGrid planes sized to physical tile meters.
5. Stop here unless the user asked to bake — then hand off to `blender-unity-textures`.

## Helper

- `scripts/assemble_principled_pair.py` — ensure assembly exists and create/update empty `*Image` pair (Image → Principled → Output).

## Pitfalls / MCP previews

Lessons from live Blender MCP lookdev on Windows self-hosted workers. Apply whenever
`execute_blender_code` / `look` / preview PNGs are involved.

| # | Do | Don't |
| --- | --- | --- |
| 1 | **Validate bpy before send** — `compile(source, "<mcp>", "exec")` (or equivalent) on the snippet, or keep a minimal SyntaxError retry that re-sends a fixed script. | Paste long unvalidated multiline scripts into `execute_blender_code` and treat the first failure as a Blender/API bug. |
| 2 | **Eevee or Workbench for MCP preview PNGs** — set `scene.render.engine` to a fast realtime engine for interactive lookdev stills. | Run **Cycles** over interactive MCP for quick previews (call times out). Use Cycles only for offline/headless bake jobs with long timeouts, not MCP chat turns. |
| 3 | **Continue on addon protocol skew** — warnings like protocol `16` vs client expected `19` are **non-fatal**; note the version skew and keep working. | Abort the session or “upgrade everything” mid-demo solely because of the protocol mismatch warning. |
| 4 | **Write previews to dual Windows paths and report both absolute paths:** (a) AgentStores `…\AppData\Local\Cursor\AgentStores\cursor_agent_stores\<project-agent-id>\files\media\…`; (b) repo mirror under `Temp\…`. Cloud form `/cursor/stores/<id>/media/…` is coordinator-side only. | Rely on `/cursor/stores/self/…` as a writable mount on Windows self-hosted — **it is not mounted** there. |
| 5 | **Show rasters in chat / Library `media/`** (markdown image links to store or mirrored files). | Promise a **Canvas raster gallery** — Canvas has no Image component; do not embed PNGs via Canvas `<img>` filesystem paths or huge base64 blobs. |

**Quick checklist before an MCP lookdev still:** compile snippet → engine Eevee/Workbench → write PNG to AgentStores `media/` + `Temp/` mirror → cite both abs paths in the report → attach in chat, not Canvas.

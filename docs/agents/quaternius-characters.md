# Quaternius modular characters

Agent-facing runbook for assembling modular characters from the Quaternius master files. Facts below were checked against the master `.blend` files, the build script of the four test characters (`man_1`, `man_2`, `woman_1`, `woman_2`), the exported FBX files, and the Unity import settings.

## Locations

| Path | Content |
| ---- | ------- |
| `ArtSources/Quaternius/Characters/Humans_Master.blend` | Men master (Ultimate Modular Men, Humanoid Rig) |
| `ArtSources/Quaternius/Characters/Humanoid Rig.blend` | Women master (Ultimate Modular Women, Humanoid Rig) |
| `ArtSources/Quaternius/Characters/License.txt` | Quaternius CC0 1.0 license |
| `Assets/Art/Quaternius/Characters/Models/` | Exported character FBX (legacy `man_*/woman_*` plus 60 `PlayerVariant_*` roster models) |
| `Assets/Art/Quaternius/Characters/Animations/Animations.fbx` | Shared Quaternius animation clips (24 clips, e.g. `CharacterArmature\|Idle`, `\|Walk`, `\|Run`, `\|Wave`, `\|Interact`) |
| `Assets/Art/Quaternius/Characters/Prefabs/` | Prefabs generated from `Models/` |
| `Assets/Prefabs/Characters/` | Player-facing `PlayerVariant_{M\|F}_{Formal\|SemiFormal\|Casual}_01..10` prefabs (60) |
| `Assets/Sprites/PassportPhoto/` | Passport portraits matching each PlayerVariant |
| `Assets/Scenes/Preview/CharacterPreview.unity` | Grid preview of all 60 roster variants (Formal/SemiFormal/Casual × M/F) |
| `Assets/Scenes/Preview/CharactersPreview.unity` | Legacy preview of art pack prefabs in a row |
| `Assets/Editor/QuaterniusShowcaseBuilder.cs` | Menu **Tools → Quaternius → Setup Materials & Build Preview Scenes** |
| `Assets/Editor/CharacterRosterBuilder.cs` | Menu **Tools → Voting Sim → Build Character Roster** (humanoid, prefabs, CharacterPreview; fills the main menu `PlayerCharacterCatalog`) |
| `Assets/Data/MainMenu/PlayerCharacterCatalog.asset` | Player-selectable models: `Casual_01..04` per sex; the other roster variants are not offered (NPC use) |
| `AgentScripts/build_character_roster.py` | Blender batch export of the 60 modular outfits + passport PNGs |

Rules:

- Keep `.blend` sources **only** in `ArtSources/Quaternius/Characters/`, outside `Assets/`. A `.blend` inside `Assets/` makes Unity and GameCI invoke Blender on import, which breaks machines without Blender. This folder is the Quaternius exception to the general `Art/Source/` rule in `AGENTS.md`.
- Never edit the master files in place. Open a master, delete what you do not need, and use **File → Save As** (or `bpy.ops.wm.save_as_mainfile`) for a per-character working copy outside the repo or in a scratch folder. Only the exported FBX goes into `Assets/`.
- Do not put per-character `.blend` files into `Assets/`.

## Master file structure

Both masters contain one armature `CharacterArmature` and all part meshes parented to it, in a single `Collection 1`. The armature is in the rest pose (T-pose), with unit scale and no rotation. There are no actions in the master files; animations live in `Animations.fbx`.

Each character is four modules: `*_Head` (head + hair/facial hair), `*_Body` (torso + arms), `*_Legs`, `*_Feet`. Parts from different outfits can be mixed (e.g. `man_2` uses `Adventurer_Head` with the `Suit_*` outfit).

Modifiers:

- Every mesh has an `Armature` modifier. **Do not apply it** — it holds the skinning.
- Many `Legs`/`Feet` meshes (and, in the women master, many `Body` meshes) have a `Mirror` modifier on the X axis, listed before `Armature`. See FBX export.
- Many men meshes also have an `Auto Smooth` geometry-nodes modifier.

Rig difference: men `CharacterArmature` has 51 bones with fingers named `Index2–4`, `Thumb2–3`; women `CharacterArmature` has 51 bones with fingers named `Index1–3`, `Thumb1–3`.

### Men — `Humans_Master.blend`

Outfits: `Adventurer`, `Beach`, `Casual`, `Casual2`, `Farmer`, `King`, `Punk`, `SpaceSuit`, `Suit`, `Swat`, `Worker`. Extras: `Horse_Head`, `Backpack`, `Sword`, `Pistol`. Note: `Farmer` has `Farmer_Pants` instead of `Farmer_Legs`.

### Women — `Humanoid Rig.blend`

Outfits: `Adventurer`, `Casual`, `Formal`, `Medieval`, `Punk`, `SciFi`, `Soldier`, `Suit`, `Witch`, `Worker`. Extras: `Sword`, `Pistol`.

### Choosing parts for this game

The game is a present-day setting, so pick ordinary 21st-century clothes:

- Prefer men `Casual`, `Casual2`, `Suit`; women `Casual`, `Formal`, `Suit`. `Worker` and `Punk` can work if recoloured.
- Skip medieval/fantasy/costume parts: `King`, `Medieval`, `Witch`, `SpaceSuit`, `SciFi`, `Swat`, `Soldier` outfits, `Horse_Head`, `Sword`, `Pistol`, `Backpack`. A head from such a set is fine if the face/hair is ordinary (e.g. `Soldier_Head`, `Adventurer_Head`).

The four test characters:

| Character | Parts | Look |
| --------- | ----- | ---- |
| `man_1` | `Casual_Head`, `Casual_Body`, `Casual2_Legs`, `Casual2_Feet` | Casual: hoodie, jeans, sneakers |
| `man_2` | `Adventurer_Head`, `Suit_Body`, `Suit_Legs`, `Suit_Feet` | Business: suit, shirt, tie |
| `woman_1` | `Soldier_Head`, `Casual_Body`, `Casual_Legs`, `Casual_Feet` | Casual: T-shirt, jeans, sneakers |
| `woman_2` | `Formal_Head`, `Suit_Body`, `Suit_Legs`, `Suit_Feet` | Office: trouser suit, blouse |

## Assembly steps

1. Open the master for the required sex.
2. Keep `CharacterArmature` and the chosen part meshes; delete every other object.
3. Make sure the kept objects are visible in the viewport and render.
4. Recolour materials (next section).
5. Purge orphan data (`bpy.ops.outliner.orphans_purge(do_recursive=True)`).
6. Save the working `.blend` copy in the rest pose (before any preview posing).
7. Apply `Mirror` modifiers, then export FBX.

## Materials, palette and skin tone

- Source materials have **no nodes** (`use_nodes = False`); the colour is only in `diffuse_color`. For predictable export, rebuild each used material as a plain Principled BSDF: clear nodes, add Output + Principled BSDF, set **Base Color**, link BSDF → Surface.
- Material names are colour names, not garment names (`Skin`, `Hair`, `Hair_Brown`, `Purple`, `LightBlue`, `Orange`, `White`, `Black`, `Suit`, `Tie`, …). The same name is reused for different garments, and one material is shared by several meshes. Changing `White` changes every part that uses `White`.
- If one slot must differ from another part with the same material, copy the material for that object only. Example: in `woman_2`, `Suit_Feet` slot `Black` was replaced by a new material `Shoe_Black`, because `Black` is also the burgundy suit on `Suit_Body`/`Suit_Legs`.
- Colours in the build script are sRGB hex values converted to linear before being written to Base Color.
- Skin: set one `Skin` material shared by face, neck, arms and ankles. Test characters used light skin tones `#EEB996`, `#EBB590`, `#F0BC9B`, `#F1BFA0`.
- Hair/face slots differ by head: men heads use `Hair`, `Eyebrows`, `Eye`; women heads use `Hair_Brown`/`Hair_Blond`/`Red` for hair and `Brown` for eyes/brows (e.g. `Formal_Head` hair is the `Red` slot, recoloured to blonde `#D4AE68`).
- The Quaternius characters do not use the project's `M_*`/`T_*` shared materials; their colours come from the FBX materials (imported as URP Lit).

Example palettes of the test characters (sRGB hex):

| Character | Slots |
| --------- | ----- |
| `man_1` | `Skin` `#EEB996`, `Hair` `#4A3120`, `Purple` `#9C4D3B` (hoodie), `LightBlue` `#2E4463` (jeans), `Red_Dark` `#2C3542` + `White` `#ECEFF2` (sneakers) |
| `man_2` | `Skin` `#EBB590`, `Suit` `#2B3340`, `White` `#F3F5F8` (shirt), `Tie` `#7D242E`, `Black` `#222224` (shoes) |
| `woman_1` | `Skin` `#F0BC9B`, `Hair_Brown` `#3B2519`, `White` `#688B76` (T-shirt), `Orange` `#3A557A` (jeans), `Grey` `#C4C9D1` (sneakers) |
| `woman_2` | `Skin` `#F1BFA0`, `Red` `#D4AE68` (hair), `Black` `#622D3D` (suit), `White` `#F5F6F8` (blouse), `Shoe_Black` `#232428` |

## FBX export

Export the **rest pose (T-pose)**. The relaxed pose with lowered arms was used only for the portrait renders and is not exported.

1. Apply every `Mirror` modifier on the kept meshes (`modifier_apply`), leaving the `Armature` modifier untouched. Otherwise the mirrored half can be missing: e.g. women `Casual_Body` has 678 vertices before and 1328 after applying Mirror.
2. Export with `bpy.ops.export_scene.fbx`:

```python
bpy.ops.export_scene.fbx(
    filepath=fbx_out,            # Assets/Art/Quaternius/Characters/Models/<name>.fbx
    use_selection=False,         # only armature + kept parts remain in the file
    object_types={"ARMATURE", "MESH"},
    add_leaf_bones=False,
    bake_anim=False,             # animations live in Animations/Animations.fbx
    path_mode="AUTO",
)
```

Other options stay at Blender defaults: `global_scale=1.0`, `apply_unit_scale=True`, `apply_scale_options='FBX_SCALE_NONE'`, `axis_forward='-Z'`, `axis_up='Y'`, `use_mesh_modifiers=True`.

Resulting FBX: `CharacterArmature` root with the part meshes as children, no leaf bones, no actions, object rotations 0 and scale 1. In Unity the characters are ~1.84–1.88 m tall and stand on Y ≈ 0, upright.

## Unity import

- `Tools/Quaternius/Setup Materials & Build Preview Scenes` (`QuaterniusShowcaseBuilder.RunAll`) sets every model in `Characters/Models/` and `Characters/Animations/` to **Animation Type = Humanoid**, **Avatar Definition = Create From This Model**, creates prefabs in `Characters/Prefabs/`, and rebuilds `Assets/Scenes/Preview/CharactersPreview.unity` with all character prefabs in a row.
- Equivalent batch call: `-executeMethod QuaterniusShowcaseBuilder.RunAll`. If the Editor is open on the project, do not start a second batchmode instance; use the menu or Unity MCP.
- Check the imported model: avatar `<name>Avatar` is Human and valid; the character stands upright, feet at Y ≈ 0.
- Preview scenes under `Assets/Scenes/Preview/` are **not** added to Build Settings.
- Keep every new file and folder under `Assets/` paired with its `.meta` (preflight check). Move assets inside `Assets/` only through Unity so GUIDs stay intact.

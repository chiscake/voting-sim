# PollingStation lighting

Agent reference for the baked lighting of the polling-station sports hall (`Assets/Scenes/PollingStation.unity`). Values were checked against the scene and the project assets.

## Paths

| Path | Role |
| --- | --- |
| `Assets/Scenes/PollingStation.unity` | Hall scene |
| `Assets/Settings/Lighting/PollingStationLighting.lighting` | Lighting Settings asset of the scene |
| `Assets/Scenes/PollingStation/` | Bake output: `LightingData.asset`, lightmaps, reflection probes |
| `Assets/Art/Interior/PollingStation/Prefabs/LinearLight.prefab` | Wall fixture prefab |
| `Assets/Art/Interior/PollingStation/Models/LinearLight.fbx` | Fixture model |
| `Art/Source/Interior/PollingStation/LinearLight.blend` | Fixture source |
| `Art/Source/Interior/PollingStation/SchoolSportsHall.blend` | Hall source |
| `Assets/Art/Interior/PollingStation/Models/SchoolSportsHall.fbx` | Hall model |
| `Assets/Art/Interior/PollingStation/Prefabs/SchoolSportsHall.prefab` | Hall prefab, holds the Static flags |
| `Assets/Art/Shared/Materials/` | `M_PlasticDiffuserWhiteEmissive`, `M_WindowWhiteoutEmissiveDim`, `M_Ornament` |
| `.cursor/skills/blender-unity-textures/scripts/export_fbx.py` | FBX export conventions |

## Lighting setup

The scene uses its own Lighting Settings asset, `Assets/Settings/Lighting/PollingStationLighting.lighting`:

| Setting | Value |
| --- | --- |
| Baked Global Illumination | on |
| Realtime Global Illumination | off |
| Lightmapper | Progressive GPU |
| Lightmap Resolution | 14 texels per meter |
| Lightmap Max Size | 2048 |
| Padding | 2 |
| Mixed Lighting | Shadowmask |
| Indirect Output Scale | 1.75 |
| Bounce Scale | 1.5 |
| Ambient Occlusion | off |
| Bounces | 4 (min 2) |

Bake output in `Assets/Scenes/PollingStation/`:

- `LightingData.asset`
- `Lightmap-0_comp_light.exr`, `Lightmap-0_comp_dir.png`
- `Lightmap-1_comp_light.exr`, `Lightmap-1_comp_dir.png`
- `ReflectionProbe-0.exr` … `ReflectionProbe-3.exr` — the four probes in use
- `ReflectionProbe-4.exr` was written to the same folder during the bake, but no scene probe references it

Both lightmaps are 1024×1024. `Roof` and `Floor` are in Lightmap-1; the rest of the baked decor is in Lightmap-0.

Every light in the scene is Baked. There are no Mixed lights, so the Shadowmask mode currently affects no light.

- **Directional Light** (sun): Baked, intensity 1.35, temperature 6000 K (Use Color Temperature on), soft shadows. Before this lighting work the sun was Realtime at intensity 1.15.
- **10 LinearLight fixtures**: each has a child Rectangle Light, Baked, intensity 48.125, 6500 K, shadows None, area about 0.142 × 1.183 m. The fixtures live under `Lighting/FixtureLights`.

Scene ambient: Trilight, intensity 1.

- Sky: (1.28, 1.37, 1.55)
- Equator: (0.87, 0.92, 1.04)
- Ground: (0.39, 0.41, 0.46)

Light probes: one `Light Probe Group`, 155 probes.

Reflection probes, all Baked, Box Projection, resolution 128:

| Object | Position | Size |
| --- | --- | --- |
| Reflection Probe (hall) | (0, 2.90, 0) | 11.80 × 5.80 × 23.80 |
| BoothProbe_Booth1 | (0, 1.00, 3.00) | 0.99 × 1.97 × 0.99 |
| BoothProbe_Booth | (−1.20, 1.00, 3.00) | 0.99 × 1.97 × 0.99 |
| BoothProbe_Booth2 | (1.20, 1.00, 3.00) | 0.99 × 1.97 × 0.99 |

The booth probes are under `BoothReflectionProbes`.

Emissive materials in `Assets/Art/Shared/Materials/`:

- `M_PlasticDiffuserWhiteEmissive` — LinearLight diffuser, Emission (1.1, 1.037, 1.081). It is assigned on the prefab renderer: the shared material remapper matches by exact name and puts the slot back to `M_PlasticDiffuserWhite` if the material is set only through the model remap.
- `M_WindowWhiteoutEmissiveDim` — whitened windows `WindowWhiteout`, Emission (1.35, 1.35, 1.35).

`M_Ornament` is matte: Metallic 0, Smoothness 0.08, Specular Highlights and Environment Reflections off.

## Static decor

A baked static object gets Contribute GI, Occluder Static and Reflection Probe Static. In YAML that is `m_StaticEditorFlags: 67`. `WindowWhiteout` has every Static flag (127).

The model importer has Generate Lightmap UVs on (`generateSecondaryUV: 1`). This is set on the hall and decor models: `SchoolSportsHall`, `BallotBox`, `BallotPile`, `BasketballHoop`, `Booth`, `CctvCamera`, `ChairIso`, `Flagpole`, `MiniFootballGoal`, `SchoolDesk`, `WallBars`, `LinearLight`.

Checklist for new static decor:

1. Enable Generate Lightmap UVs in the FBX importer.
2. Set Contribute GI, Occluder Static and Reflection Probe Static (value 67) on the object and its meshes. Prefer editing the prefab, so later instances get the same flags.
3. Check that the object landed in a lightmap: the MeshRenderer `lightmapIndex` is not −1.
4. Rebake the lighting.

The school desks `SchoolDesk` (meshes `Desk`, `Legs`, `Pads`) stay dynamic: Static flags 0, not in a lightmap, lit by light probes (Blend Probes). Office chairs and the booth tables `Table` are baked (flags 67). Small movable props (pens, passports, gingerbread, phone) are not in a lightmap either.

## New fixture

Prefab: `Assets/Art/Interior/PollingStation/Prefabs/LinearLight.prefab`.

- Source: `Art/Source/Interior/PollingStation/LinearLight.blend`.
- Model: `Assets/Art/Interior/PollingStation/Models/LinearLight.fbx`.
- The body length runs along local Y; thickness runs along Z from 0 to 0.05 m. The back plane is at local z = 0, and the diffuser faces +Z.
- The child Rectangle Light sits at local (0, 0, 0.055), just in front of the diffuser, and shines toward +Z.
- The fixture mesh is static (67) and uses `M_MetalWhitePaint` and `M_PlasticDiffuserWhiteEmissive`.

The fixtures are on the walls, under the beams, at window level, not on the windows themselves. The body center matches the window-opening center in height: y = 3.952. The 1.2 m body spans y 3.352 to 4.552.

| Instances | Wall | Root position | Y rotation | Diffuser |
| --- | --- | --- | --- | --- |
| LinearLight_00…02 | left, x −5.950 | z −7.5, 0, 7.5 | 90° | +X |
| LinearLight_03…05 | right, x 5.900 | z −7.5, 0, 7.5 | 270° | −X |
| LinearLight_06, 07 | end, z −11.900 | x −2.52, 2.52 | 0° | +Z |
| LinearLight_08, 09 | end, z 11.900 | x −2.52, 2.52 | 180° | −Z |

Place a new instance as a copy of the prefab under `Lighting/FixtureLights`, keep intensity 48.125, then rebake.

## Rebake

1. Make sure `PollingStation` is open and `PollingStationLighting` is assigned to it.
2. Check the Static flags of baked decor and Generate Lightmap UVs on the models.
3. Run Generate Lighting. Lightmaps, light probes and reflection probes are baked.
4. Save the scene. Output goes to `Assets/Scenes/PollingStation/`.
5. Compare the ceiling, beam joints and booths with the previous view, including the game camera.

## Blender export

FBX export uses `.cursor/skills/blender-unity-textures/scripts/export_fbx.py`. Its settings:

- selected meshes only;
- Path Mode COPY, textures not embedded;
- Forward −Z, Up Y;
- Apply Transform, Apply Scalings = FBX Units Scale (`FBX_SCALE_UNITS`);
- Apply Unit, and Apply Transform to the space (`bake_space_transform`);
- smoothing by face (`mesh_smooth_type = FACE`);
- modifiers applied.

The source `.blend` is kept in the repo together with the FBX: the model in `Assets/Art/.../Models/`, the source in `Art/Source/.../`.

For joints of baked geometry:

- Do not leave hidden or coplanar faces at joints: two surfaces in the same plane cause lightmap artifacts. The top faces of the beams, which coincided with the underside of `Roof`, were removed.
- The top vertices of the beams are snapped to the grid of the underside of `Roof`. Before snapping the mismatch reached about 1.9 mm; afterwards the top vertices matched the roof vertices, with no duplicates.
- If a large face is cut, the cut must not leave a gap, a hidden face, or an overlap at the joint.

After reimporting the FBX, check the Static flags. They reset on new model objects: after the hall re-export, `Beam.001`, `Beam.002` and `Beam.003` had flags 0, and they were set back to 67 on the `SchoolSportsHall` prefab.

## Pitfalls and decisions

- **A spot or arc on the ceiling that changes with FOV and camera position.** Those are the cascade boundaries of the realtime sun shadows. Fix: set Directional Light to Baked and rebake. Do not switch the shared `PC_RPAsset` to one cascade for this, and do not set the ceiling to Two Sided: the asset is shared, and Two Sided changes shadows of all geometry.
- **The Volume profile `Assets/Settings/SampleSceneProfile.asset`** is assigned to the Global Volume in `PollingStation`, `Street` and `Assets/Scenes/Tests/SampleScene`. Editing the profile changes the other scenes too; do not touch it for hall lighting.
- **AntiAliasingApplier** (`Assets/Scripts/MainMenu/AntiAliasingApplier.cs`) rewrites the URP and camera anti-aliasing mode in Play Mode. A difference in anti-aliasing between Play Mode and Scene View is expected and is not a bake error.
- **Fixtures** sit on the walls under the beams at window level. Placing them on the ceiling or on the windows makes them look like they are floating.
- **A residual thin diagonal at a beam joint** remains in the ceiling lightmap, but it is not noticeable in play and was accepted. If it ever needs to go away, possible levers are raising the ceiling lightmap resolution (Lightmap Resolution, or Scale In Lightmap on `Roof`) and changing Padding, the gap between lightmap charts. Current values: resolution 14 texels per meter, Padding 2, Scale In Lightmap 1 on the objects.

## Diagnostics

- A camera-dependent spot: open the Rendering Debugger, Lighting section, and enable the Shadow Cascades view. If the spot boundary matches a cascade boundary, the cause is realtime directional shadows.
- Separate the lightmap from the rest of the lighting: temporarily turn off Contribute GI on the suspect MeshRenderer, or view the object in the lightmap display mode. If the stripe disappears without the object's lightmap, it is stored in the lightmap, not in realtime shadows.
- Check the renderer `lightmapIndex`: −1 means the object is not baked and takes light from probes.
- Compare the same viewpoint before and after a rebake, including a close-up of the beam joint and the game-camera view.

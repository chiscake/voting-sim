#!/usr/bin/env python3
"""
Build 60 Quaternius modular character FBX exports + passport portrait PNGs.

Uses ArtSources/Quaternius/Characters masters (Ultimate Modular Men / Women).
Does not modify masters in place — opens, strips, recolours copies, exports.
"""
from __future__ import annotations

import os
import sys
from copy import deepcopy
from pathlib import Path

import bpy
from mathutils import Color, Euler, Vector

REPO = Path(__file__).resolve().parents[1]
MEN_MASTER = REPO / "ArtSources/Quaternius/Characters/Humans_Master.blend"
WOMEN_MASTER = REPO / "ArtSources/Quaternius/Characters/Humanoid Rig.blend"
MODELS_DIR = REPO / "Assets/Art/Quaternius/Characters/Models"
PORTRAIT_DIR = REPO / "Assets/Sprites/PassportPhoto"
SCRATCH = Path("/tmp/character-roster-scratch")

# sRGB hex → linear float RGB for Principled BSDF
def srgb_to_linear(hex_color: str) -> tuple[float, float, float]:
    h = hex_color.lstrip("#")
    r, g, b = int(h[0:2], 16) / 255.0, int(h[2:4], 16) / 255.0, int(h[4:6], 16) / 255.0

    def conv(c: float) -> float:
        return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4

    return conv(r), conv(g), conv(b)


def set_principled(mat: bpy.types.Material, hex_color: str) -> None:
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Base Color"].default_value = (*srgb_to_linear(hex_color), 1.0)
    bsdf.inputs["Roughness"].default_value = 0.55
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    # Keep diffuse_color in sync for FBX exporters that read it
    lin = srgb_to_linear(hex_color)
    mat.diffuse_color = (*lin, 1.0)


def ensure_unique_materials(objects: list[bpy.types.Object], suffix: str) -> dict[str, bpy.types.Material]:
    """Duplicate shared materials so recolouring one character cannot bleed into others."""
    mapping: dict[str, bpy.types.Material] = {}
    for ob in objects:
        if ob.type != "MESH":
            continue
        for i, slot in enumerate(ob.material_slots):
            src = slot.material
            if src is None:
                continue
            key = src.name
            if key not in mapping:
                new_mat = src.copy()
                new_mat.name = f"{src.name}_{suffix}"[:63]
                mapping[key] = new_mat
            ob.material_slots[i].material = mapping[key]
    return mapping


def apply_colors(mat_map: dict[str, bpy.types.Material], colors: dict[str, str]) -> None:
    for base_name, hex_color in colors.items():
        mat = mat_map.get(base_name)
        if mat is None:
            continue
        set_principled(mat, hex_color)


def apply_mirrors(objects: list[bpy.types.Object]) -> None:
    for ob in objects:
        if ob.type != "MESH":
            continue
        bpy.context.view_layer.objects.active = ob
        # Apply Mirror modifiers only (leave Armature)
        for mod in list(ob.modifiers):
            if mod.type == "MIRROR":
                bpy.ops.object.modifier_apply(modifier=mod.name)


def purge() -> None:
    bpy.ops.outliner.orphans_purge(do_recursive=True)


def clear_scene_load(path: Path) -> None:
    bpy.ops.wm.open_mainfile(filepath=str(path))


def keep_parts(part_names: list[str]) -> list[bpy.types.Object]:
    keep = set(part_names) | {"CharacterArmature"}
    for ob in list(bpy.data.objects):
        if ob.name not in keep:
            bpy.data.objects.remove(ob, do_unlink=True)
    kept = [bpy.data.objects[n] for n in part_names if n in bpy.data.objects]
    arm = bpy.data.objects.get("CharacterArmature")
    if arm is None:
        raise RuntimeError("CharacterArmature missing after strip")
    # Ensure visibility
    for ob in [arm] + kept:
        ob.hide_set(False)
        ob.hide_render = False
        ob.hide_viewport = False
    return [arm] + kept


def export_fbx(out_path: Path) -> None:
    out_path.parent.mkdir(parents=True, exist_ok=True)
    bpy.ops.export_scene.fbx(
        filepath=str(out_path),
        use_selection=False,
        object_types={"ARMATURE", "MESH"},
        add_leaf_bones=False,
        bake_anim=False,
        path_mode="AUTO",
    )


def setup_portrait_camera() -> tuple[bpy.types.Object, bpy.types.Object]:
    # Soft studio light
    for o in list(bpy.data.objects):
        if o.type == "LIGHT" or o.type == "CAMERA":
            bpy.data.objects.remove(o, do_unlink=True)

    light_data = bpy.data.lights.new(name="Key", type="AREA")
    light_data.energy = 250.0
    light_data.size = 2.0
    key = bpy.data.objects.new("Key", light_data)
    bpy.context.collection.objects.link(key)
    key.location = (1.2, -1.4, 2.0)
    key.rotation_euler = Euler((0.9, 0.2, 0.6), "XYZ")

    fill_data = bpy.data.lights.new(name="Fill", type="AREA")
    fill_data.energy = 80.0
    fill_data.size = 2.5
    fill = bpy.data.objects.new("Fill", fill_data)
    bpy.context.collection.objects.link(fill)
    fill.location = (-1.5, -0.8, 1.6)

    cam_data = bpy.data.cameras.new("PortraitCam")
    cam_data.lens = 85
    cam = bpy.data.objects.new("PortraitCam", cam_data)
    bpy.context.collection.objects.link(cam)
    # Passport framing: face + shoulders (~head at Z 1.5–1.85)
    cam.location = (0.0, -1.35, 1.68)
    # Point camera at head centre
    direction = Vector((0.0, 0.0, 1.68)) - cam.location
    cam.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
    bpy.context.scene.camera = cam
    return cam, key


def pose_arms_down(arm: bpy.types.Object) -> None:
    """Lower arms from T-pose for portrait (AFTER FBX export)."""
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode="POSE")
    import math
    for bone_name, axis, deg in (
        ("UpperArm.L", "Z", 70),
        ("UpperArm.R", "Z", -70),
        ("LowerArm.L", "Y", 20),
        ("LowerArm.R", "Y", -20),
    ):
        pb = arm.pose.bones.get(bone_name)
        if pb is None:
            continue
        pb.rotation_mode = "XYZ"
        pb.rotation_euler.rotate_axis(axis, math.radians(deg))
    bpy.ops.object.mode_set(mode="OBJECT")


def render_portrait(out_path: Path) -> None:
    out_path.parent.mkdir(parents=True, exist_ok=True)
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE_NEXT" if "BLENDER_EEVEE_NEXT" in dir(bpy.types) or True else "BLENDER_EEVEE"
    # Prefer EEVEE; fall back if name differs across versions
    try:
        scene.render.engine = "BLENDER_EEVEE_NEXT"
    except Exception:
        scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x = 256
    scene.render.resolution_y = 320
    scene.render.filepath = str(out_path)
    scene.render.image_settings.file_format = "PNG"
    scene.render.film_transparent = False
    # Fast EEVEE settings for batch portraits
    eevee = getattr(scene, "eevee", None)
    if eevee is not None:
        if hasattr(eevee, "taa_render_samples"):
            eevee.taa_render_samples = 8
        if hasattr(eevee, "use_raytracing"):
            eevee.use_raytracing = False
    # Neutral backdrop
    world = bpy.data.worlds.new("PortraitWorld") if "PortraitWorld" not in bpy.data.worlds else bpy.data.worlds["PortraitWorld"]
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs[0].default_value = (0.72, 0.74, 0.78, 1.0)
        bg.inputs[1].default_value = 1.0
    bpy.ops.render.render(write_still=True)


# ---------------------------------------------------------------------------
# Recipes: (name, sex, style, parts, colors)
# colors keyed by original material base name before uniquify
# ---------------------------------------------------------------------------

SKIN_LIGHT = "#EEB996"
SKIN_MED = "#D4A074"
SKIN_WARM = "#F0BC9B"
SKIN_DEEP = "#A86B45"
SKIN_OLIVE = "#C48A5E"

HAIR_BLACK = "#1A1412"
HAIR_BROWN = "#4A3120"
HAIR_DARK = "#2C1E14"
HAIR_BLOND = "#D4AE68"
HAIR_AUBURN = "#6B3A28"
HAIR_GREY = "#8A8580"

# Men formal — Suit base, varied heads + palette
MEN_FORMAL = [
    ("PlayerVariant_M_Formal_01", ["Suit_Head", "Suit_Body", "Suit_Legs", "Suit_Feet"], {
        "Skin": SKIN_LIGHT, "Hair": HAIR_BROWN, "Eyebrows": HAIR_BROWN, "Eye": "#1A120C",
        "Suit": "#2B3340", "White": "#F3F5F8", "Tie": "#7D242E", "Black": "#222224",
    }),
    ("PlayerVariant_M_Formal_02", ["Casual_Head", "Suit_Body", "Suit_Legs", "Suit_Feet"], {
        "Skin": SKIN_MED, "Hair": HAIR_BLACK, "Eyebrows": HAIR_BLACK, "Eye": "#0F0A08",
        "Suit": "#1E2430", "White": "#F7F7F5", "Tie": "#2A4A7A", "Black": "#1A1A1C",
    }),
    ("PlayerVariant_M_Formal_03", ["Casual2_Head", "Suit_Body", "Suit_Legs", "Suit_Feet"], {
        "Skin": SKIN_WARM, "Hair": HAIR_AUBURN, "Eyebrows": HAIR_AUBURN, "Eye": "#2A1A10",
        "Skin_Darker": "#C8946A", "Suit": "#3A3F4A", "White": "#EEF0F3", "Tie": "#5C2A3A", "Black": "#232428",
    }),
    ("PlayerVariant_M_Formal_04", ["Adventurer_Head", "Suit_Body", "Suit_Legs", "Suit_Feet"], {
        "Skin": SKIN_OLIVE, "Hair": HAIR_DARK, "Eyebrows": HAIR_DARK, "Eye": "#14100C",
        "Suit": "#243028", "White": "#F5F6F8", "Tie": "#3D5A3A", "Black": "#1E1E20",
    }),
    ("PlayerVariant_M_Formal_05", ["Suit_Head", "Suit_Body", "Suit_Legs", "Suit_Feet"], {
        "Skin": SKIN_DEEP, "Hair": HAIR_BLACK, "Eyebrows": HAIR_BLACK, "Eye": "#0C0806",
        "Suit": "#2A2A32", "White": "#F0F1F3", "Tie": "#6A2A1A", "Black": "#1A1818",
    }),
    ("PlayerVariant_M_Formal_06", ["Casual_Head", "Suit_Body", "Suit_Legs", "Suit_Feet"], {
        "Skin": SKIN_LIGHT, "Hair": HAIR_GREY, "Eyebrows": HAIR_GREY, "Eye": "#1A1410",
        "Suit": "#4A4E58", "White": "#FAFAF8", "Tie": "#3A3A48", "Black": "#2A2A2C",
    }),
    ("PlayerVariant_M_Formal_07", ["Casual2_Head", "Suit_Body", "Suit_Legs", "Suit_Feet"], {
        "Skin": SKIN_MED, "Hair": HAIR_BROWN, "Eyebrows": HAIR_BROWN, "Eye": "#18120E",
        "Skin_Darker": "#B88860", "Suit": "#1A2838", "White": "#F2F4F6", "Tie": "#8A3030", "Black": "#202022",
    }),
    ("PlayerVariant_M_Formal_08", ["Adventurer_Head", "Suit_Body", "Suit_Legs", "Suit_Feet"], {
        "Skin": SKIN_WARM, "Hair": HAIR_BLOND, "Eyebrows": "#A88858", "Eye": "#2A2218",
        "Suit": "#3A2E2A", "White": "#F8F6F2", "Tie": "#5A4030", "Black": "#241E1C",
    }),
    ("PlayerVariant_M_Formal_09", ["Suit_Head", "Suit_Body", "Suit_Legs", "Suit_Feet"], {
        "Skin": SKIN_OLIVE, "Hair": HAIR_BLACK, "Eyebrows": HAIR_BLACK, "Eye": "#100C08",
        "Suit": "#2E3440", "White": "#F4F5F7", "Tie": "#1A3A5A", "Black": "#1C1C1E",
    }),
    ("PlayerVariant_M_Formal_10", ["Casual_Head", "Suit_Body", "Suit_Legs", "Suit_Feet"], {
        "Skin": SKIN_DEEP, "Hair": HAIR_DARK, "Eyebrows": HAIR_DARK, "Eye": "#0A0806",
        "Suit": "#222830", "White": "#F6F7F9", "Tie": "#4A2028", "Black": "#181616",
    }),
]

# Men semi-formal — office-adjacent only (blazer/knit + full Suit trousers). No Worker/Farmer/Adventurer/Punk.
# Suit_Body includes a tie mesh: recolour Tie ≈ shirt so it reads open-collar / no-tie.
# Always Suit_Legs (not Casual/Casual2 legs) so bottoms read as trousers, not jeans/shorts.
MEN_SEMIFORMAL = [
    ("PlayerVariant_M_SemiFormal_01", ["Casual_Head", "Suit_Body", "Suit_Legs", "Suit_Feet"], {
        "Skin": SKIN_LIGHT, "Hair": HAIR_BROWN, "Eyebrows": HAIR_BROWN, "Eye": "#1A120C",
        "Suit": "#3A4555", "White": "#F3F5F8", "Tie": "#F3F5F8", "Black": "#222224",
    }),
    ("PlayerVariant_M_SemiFormal_02", ["Casual2_Head", "Casual2_Body", "Suit_Legs", "Suit_Feet"], {
        "Skin": SKIN_MED, "Hair": HAIR_BLACK, "Eyebrows": HAIR_BLACK, "Eye": "#0F0A08",
        "Skin_Darker": "#C8946A", "LightBrown": "#5A6A7A", "Suit": "#2B3340", "Black": "#222224",
    }),
    ("PlayerVariant_M_SemiFormal_03", ["Suit_Head", "Suit_Body", "Suit_Legs", "Suit_Feet"], {
        "Skin": SKIN_WARM, "Hair": HAIR_DARK, "Eyebrows": HAIR_DARK, "Eye": "#14100C",
        "Suit": "#4A5565", "White": "#F5F6F8", "Tie": "#F5F6F8", "Black": "#222224",
    }),
    ("PlayerVariant_M_SemiFormal_04", ["Casual_Head", "Casual2_Body", "Suit_Legs", "Suit_Feet"], {
        "Skin": SKIN_OLIVE, "Hair": HAIR_BROWN, "Eyebrows": HAIR_BROWN, "Eye": "#18120E",
        "LightBrown": "#6A7080", "Suit": "#2E3440", "Black": "#222224",
    }),
    ("PlayerVariant_M_SemiFormal_05", ["Casual2_Head", "Suit_Body", "Suit_Legs", "Suit_Feet"], {
        "Skin": SKIN_LIGHT, "Hair": HAIR_AUBURN, "Eyebrows": HAIR_AUBURN, "Eye": "#2A1A10",
        "Skin_Darker": "#D4A074", "Suit": "#3A3E48", "White": "#FAFAF8", "Tie": "#FAFAF8",
        "Black": "#222224",
    }),
    ("PlayerVariant_M_SemiFormal_06", ["Adventurer_Head", "Suit_Body", "Suit_Legs", "Suit_Feet"], {
        "Skin": SKIN_DEEP, "Hair": HAIR_BLACK, "Eyebrows": HAIR_BLACK, "Eye": "#0C0806",
        "Suit": "#2A3038", "White": "#F0F1F3", "Tie": "#F0F1F3", "Black": "#222224",
    }),
    ("PlayerVariant_M_SemiFormal_07", ["Casual_Head", "Casual2_Body", "Suit_Legs", "Suit_Feet"], {
        "Skin": SKIN_MED, "Hair": HAIR_GREY, "Eyebrows": HAIR_GREY, "Eye": "#1A1410",
        "Skin_Darker": "#B88860", "LightBrown": "#4A5A6A", "Suit": "#3A4555", "Black": "#1E1E20",
    }),
    ("PlayerVariant_M_SemiFormal_08", ["Suit_Head", "Casual2_Body", "Suit_Legs", "Suit_Feet"], {
        "Skin": SKIN_WARM, "Hair": HAIR_BLOND, "Eyebrows": "#A88858", "Eye": "#2A2218",
        "LightBrown": "#5A6878", "Suit": "#2B3340", "Black": "#222224",
    }),
    ("PlayerVariant_M_SemiFormal_09", ["Casual2_Head", "Suit_Body", "Suit_Legs", "Suit_Feet"], {
        "Skin": SKIN_OLIVE, "Hair": HAIR_DARK, "Eyebrows": HAIR_DARK, "Eye": "#100C08",
        "Skin_Darker": "#A86B45", "Suit": "#354050", "White": "#F4F5F7", "Tie": "#F4F5F7",
        "Black": "#222224",
    }),
    ("PlayerVariant_M_SemiFormal_10", ["Casual_Head", "Casual2_Body", "Suit_Legs", "Suit_Feet"], {
        "Skin": SKIN_LIGHT, "Hair": HAIR_BROWN, "Eyebrows": HAIR_BROWN, "Eye": "#1A120C",
        "LightBrown": "#6A7A88", "Suit": "#3A5068", "Black": "#222224",
    }),
]

# Men casual — everyday only (Casual / Casual2). No Punk/Worker/Farmer/Adventurer outfits.
MEN_CASUAL = [
    ("PlayerVariant_M_Casual_01", ["Casual_Head", "Casual_Body", "Casual2_Legs", "Casual2_Feet"], {
        "Skin": SKIN_LIGHT, "Hair": HAIR_BROWN, "Eyebrows": HAIR_BROWN, "Eye": "#1A120C",
        "Purple": "#9C4D3B", "LightBlue": "#2E4463", "Red_Dark": "#2C3542", "White": "#ECEFF2",
    }),
    ("PlayerVariant_M_Casual_02", ["Casual2_Head", "Casual2_Body", "Casual_Legs", "Casual_Feet"], {
        "Skin": SKIN_MED, "Hair": HAIR_BLACK, "Eyebrows": HAIR_BLACK, "Eye": "#0F0A08",
        "Skin_Darker": "#C8946A", "LightBrown": "#6A7A5A", "LightBlue": "#3A557A",
        "Purple": "#4A5560", "White": "#E8EAEC",
    }),
    ("PlayerVariant_M_Casual_03", ["Suit_Head", "Casual_Body", "Casual_Legs", "Casual_Feet"], {
        "Skin": SKIN_WARM, "Hair": HAIR_DARK, "Eyebrows": HAIR_DARK, "Eye": "#14100C",
        "Purple": "#3A5A6A", "LightBlue": "#2E4463", "White": "#ECEFF2",
    }),
    ("PlayerVariant_M_Casual_04", ["Casual_Head", "Casual2_Body", "Casual2_Legs", "Casual_Feet"], {
        "Skin": SKIN_OLIVE, "Hair": HAIR_AUBURN, "Eyebrows": HAIR_AUBURN, "Eye": "#2A1A10",
        "LightBrown": "#5A6A78", "LightBlue": "#4A6080", "Purple": "#6A5A48", "White": "#E8EAEC",
    }),
    ("PlayerVariant_M_Casual_05", ["Casual2_Head", "Casual_Body", "Casual2_Legs", "Casual2_Feet"], {
        "Skin": SKIN_DEEP, "Hair": HAIR_BLACK, "Eyebrows": HAIR_BLACK, "Eye": "#0C0806",
        "Skin_Darker": "#8A5A38", "Purple": "#4A6A5A", "LightBlue": "#2E4463",
        "Red_Dark": "#2C3542", "White": "#ECEFF2",
    }),
    ("PlayerVariant_M_Casual_06", ["Adventurer_Head", "Casual2_Body", "Casual_Legs", "Casual2_Feet"], {
        "Skin": SKIN_LIGHT, "Hair": HAIR_DARK, "Eyebrows": HAIR_DARK, "Eye": "#1A120C",
        "LightBrown": "#7A6A58", "LightBlue": "#3A4A5A", "Purple": "#5A5A60",
        "Red_Dark": "#2A2A30", "White": "#E0E2E4",
    }),
    ("PlayerVariant_M_Casual_07", ["Casual_Head", "Casual2_Body", "Casual2_Legs", "Casual2_Feet"], {
        "Skin": SKIN_MED, "Hair": HAIR_BLOND, "Eyebrows": "#A88858", "Eye": "#2A2218",
        "Skin_Darker": "#D4A074", "LightBrown": "#5A6A7A", "LightBlue": "#354860",
        "Red_Dark": "#2C3542", "White": "#ECEFF2",
    }),
    ("PlayerVariant_M_Casual_08", ["Casual2_Head", "Casual_Body", "Casual_Legs", "Casual2_Feet"], {
        "Skin": SKIN_WARM, "Hair": HAIR_BROWN, "Eyebrows": HAIR_BROWN, "Eye": "#18120E",
        "Skin_Darker": "#C8946A", "Purple": "#6A4A3A", "LightBlue": "#3A557A",
        "Red_Dark": "#2C3542", "White": "#ECEFF2",
    }),
    ("PlayerVariant_M_Casual_09", ["Suit_Head", "Casual2_Body", "Casual_Legs", "Casual_Feet"], {
        "Skin": SKIN_OLIVE, "Hair": HAIR_GREY, "Eyebrows": HAIR_GREY, "Eye": "#1A1410",
        "LightBrown": "#4A5A68", "LightBlue": "#4A6080", "Purple": "#5A6058", "White": "#E8EAEC",
    }),
    ("PlayerVariant_M_Casual_10", ["Casual_Head", "Casual_Body", "Casual_Legs", "Casual_Feet"], {
        "Skin": SKIN_DEEP, "Hair": HAIR_BLACK, "Eyebrows": HAIR_BLACK, "Eye": "#0A0806",
        "Purple": "#3A4A5A", "LightBlue": "#2E4463", "White": "#D8DAD8",
    }),
]

# Women formal — Suit / Formal with restrained office colours
WOMEN_FORMAL = [
    ("PlayerVariant_F_Formal_01", ["Suit_Head", "Suit_Body", "Suit_Legs", "Suit_Feet"], {
        "Skin": SKIN_WARM, "Hair_Brown": HAIR_BROWN, "Hair_Blond": HAIR_BROWN, "Brown": HAIR_BROWN,
        "Black": "#622D3D", "White": "#F5F6F8",
    }),
    ("PlayerVariant_F_Formal_02", ["Formal_Head", "Suit_Body", "Suit_Legs", "Suit_Feet"], {
        "Skin": SKIN_LIGHT, "Hair_Brown": HAIR_BLOND, "Hair_Blond": HAIR_BLOND, "Brown": "#A88858",
        "Red": HAIR_BLOND, "LimeGreen": "#3A4555", "Gold": "#8A7A50",
        "Black": "#2B3340", "White": "#F3F5F8",
    }),
    ("PlayerVariant_F_Formal_03", ["Casual_Head", "Formal_Body", "Formal_Legs", "Formal_Feet"], {
        "Skin": SKIN_MED, "Hair_Brown": HAIR_BLACK, "Hair_Blond": HAIR_BLACK, "Brown": HAIR_BLACK,
        "LimeGreen": "#2A3A4A", "Gold": "#7A6A48", "Red": "#3A2A28", "White": "#F0F1F3",
    }),
    ("PlayerVariant_F_Formal_04", ["Soldier_Head", "Suit_Body", "Suit_Legs", "Suit_Feet"], {
        "Skin": SKIN_OLIVE, "Hair_Brown": HAIR_DARK, "Hair_Blond": HAIR_DARK, "Brown": HAIR_DARK,
        "Grey": "#4A4A50", "Black": "#1E2430", "Swat": "#2A3038", "White": "#F4F5F7",
    }),
    ("PlayerVariant_F_Formal_05", ["Suit_Head", "Formal_Body", "Suit_Legs", "Suit_Feet"], {
        "Skin": SKIN_DEEP, "Hair_Brown": HAIR_BLACK, "Hair_Blond": HAIR_BLACK, "Brown": HAIR_BLACK,
        "LimeGreen": "#3A2A38", "Gold": "#6A5A40", "Red": "#2A1A18",
        "Black": "#2A2A32", "White": "#F2F3F5",
    }),
    ("PlayerVariant_F_Formal_06", ["Formal_Head", "Formal_Body", "Formal_Legs", "Formal_Feet"], {
        "Skin": SKIN_LIGHT, "Hair_Brown": HAIR_AUBURN, "Hair_Blond": HAIR_AUBURN, "Brown": HAIR_AUBURN,
        "Red": HAIR_AUBURN, "LimeGreen": "#3A4558", "Gold": "#8A7050",
    }),
    ("PlayerVariant_F_Formal_07", ["Casual_Head", "Suit_Body", "Suit_Legs", "Suit_Feet"], {
        "Skin": SKIN_WARM, "Hair_Brown": HAIR_GREY, "Hair_Blond": HAIR_GREY, "Brown": HAIR_GREY,
        "Black": "#3A3E48", "White": "#FAFAF8",
    }),
    ("PlayerVariant_F_Formal_08", ["Soldier_Head", "Formal_Body", "Formal_Legs", "Suit_Feet"], {
        "Skin": SKIN_MED, "Hair_Brown": HAIR_BROWN, "Hair_Blond": HAIR_BROWN, "Brown": HAIR_BROWN,
        "Grey": "#5A5A58", "Black": "#222428", "Swat": "#3A4048",
        "LimeGreen": "#2E3848", "Gold": "#7A6A48", "Red": "#3A2828",
    }),
    ("PlayerVariant_F_Formal_09", ["Suit_Head", "Suit_Body", "Suit_Legs", "Suit_Feet"], {
        "Skin": SKIN_OLIVE, "Hair_Brown": HAIR_BLOND, "Hair_Blond": HAIR_BLOND, "Brown": "#A88858",
        "Black": "#243028", "White": "#F5F6F8",
    }),
    ("PlayerVariant_F_Formal_10", ["Formal_Head", "Suit_Body", "Formal_Legs", "Formal_Feet"], {
        "Skin": SKIN_DEEP, "Hair_Brown": HAIR_DARK, "Hair_Blond": HAIR_DARK, "Brown": HAIR_DARK,
        "Red": HAIR_DARK, "LimeGreen": "#2A3038", "Gold": "#6A5A40",
        "Black": "#1A2030", "White": "#F0F1F3",
    }),
]

# Women semi-formal — Suit / Formal / Casual mixes only (blouse+trousers, blazer, smart knit).
# No Worker / Adventurer / Punk.
WOMEN_SEMIFORMAL = [
    ("PlayerVariant_F_SemiFormal_01", ["Casual_Head", "Suit_Body", "Suit_Legs", "Casual_Feet"], {
        "Skin": SKIN_LIGHT, "Hair_Brown": HAIR_BROWN, "Hair_Blond": HAIR_BROWN, "Brown": HAIR_BROWN,
        "Black": "#3A4555", "White": "#F0F1F3", "Grey": "#C4C9D1", "Orange": "#3A557A",
    }),
    ("PlayerVariant_F_SemiFormal_02", ["Suit_Head", "Casual_Body", "Suit_Legs", "Suit_Feet"], {
        "Skin": SKIN_MED, "Hair_Brown": HAIR_BLACK, "Hair_Blond": HAIR_BLACK, "Brown": HAIR_BLACK,
        "Orange": "#5A6A7A", "White": "#E8E4DC", "Black": "#2B3340",
    }),
    ("PlayerVariant_F_SemiFormal_03", ["Formal_Head", "Formal_Body", "Suit_Legs", "Suit_Feet"], {
        "Skin": SKIN_WARM, "Hair_Brown": HAIR_BLOND, "Hair_Blond": HAIR_BLOND, "Brown": "#A88858",
        "Red": HAIR_BLOND, "LimeGreen": "#4A5A6A", "Gold": "#8A7A50", "Black": "#2B3340", "White": "#F3F5F8",
    }),
    ("PlayerVariant_F_SemiFormal_04", ["Soldier_Head", "Suit_Body", "Casual_Legs", "Suit_Feet"], {
        "Skin": SKIN_OLIVE, "Hair_Brown": HAIR_DARK, "Hair_Blond": HAIR_DARK, "Brown": HAIR_DARK,
        "Grey": HAIR_DARK, "Black": "#2A3038", "Swat": HAIR_DARK, "White": "#F3F5F8",
        "Orange": "#3A4555",
    }),
    ("PlayerVariant_F_SemiFormal_05", ["Casual_Head", "Formal_Body", "Casual_Legs", "Formal_Feet"], {
        "Skin": SKIN_DEEP, "Hair_Brown": HAIR_AUBURN, "Hair_Blond": HAIR_AUBURN, "Brown": HAIR_AUBURN,
        "LimeGreen": "#4A3A48", "Gold": "#6A5A40", "Red": "#3A2A28",
        "Orange": "#2E4463", "White": "#E8EAEC",
    }),
    ("PlayerVariant_F_SemiFormal_06", ["Suit_Head", "Suit_Body", "Formal_Legs", "Suit_Feet"], {
        "Skin": SKIN_LIGHT, "Hair_Brown": HAIR_GREY, "Hair_Blond": HAIR_GREY, "Brown": HAIR_GREY,
        "Black": "#3A3E48", "White": "#FAFAF8", "LimeGreen": "#4A5565", "Gold": "#7A6A48", "Red": "#3A2828",
    }),
    ("PlayerVariant_F_SemiFormal_07", ["Formal_Head", "Casual_Body", "Suit_Legs", "Casual_Feet"], {
        "Skin": SKIN_MED, "Hair_Brown": HAIR_BROWN, "Hair_Blond": HAIR_BROWN, "Brown": HAIR_BROWN,
        "Red": HAIR_BROWN, "LimeGreen": "#3A4555", "Gold": "#8A7050",
        "Orange": "#5A6878", "White": "#F5F6F8", "Black": "#2B3340", "Grey": "#C4C9D1",
    }),
    ("PlayerVariant_F_SemiFormal_08", ["Soldier_Head", "Formal_Body", "Suit_Legs", "Suit_Feet"], {
        "Skin": SKIN_WARM, "Hair_Brown": HAIR_BLACK, "Hair_Blond": HAIR_BLACK, "Brown": HAIR_BLACK,
        "Grey": HAIR_BLACK, "Black": "#222428", "Swat": HAIR_BLACK,
        "LimeGreen": "#2E3848", "Gold": "#7A6A48", "Red": "#3A2828", "White": "#F0F1F3",
    }),
    ("PlayerVariant_F_SemiFormal_09", ["Casual_Head", "Suit_Body", "Casual_Legs", "Casual_Feet"], {
        "Skin": SKIN_OLIVE, "Hair_Brown": HAIR_BLOND, "Hair_Blond": HAIR_BLOND, "Brown": "#A88858",
        "Black": "#2E3440", "White": "#F0F1F3", "Orange": "#3A557A", "Grey": "#C4C9D1",
    }),
    ("PlayerVariant_F_SemiFormal_10", ["Suit_Head", "Formal_Body", "Formal_Legs", "Casual_Feet"], {
        "Skin": SKIN_DEEP, "Hair_Brown": HAIR_DARK, "Hair_Blond": HAIR_DARK, "Brown": HAIR_DARK,
        "LimeGreen": "#2A3848", "Gold": "#6A5A40", "Red": "#2A1A18",
        "Grey": "#C4C9D1", "Orange": "#3A4555", "White": "#E8EAEC", "Black": "#222428",
    }),
]

# Women casual — Casual outfit only + ordinary heads. No Punk/Worker/Adventurer.
WOMEN_CASUAL = [
    ("PlayerVariant_F_Casual_01", ["Soldier_Head", "Casual_Body", "Casual_Legs", "Casual_Feet"], {
        "Skin": SKIN_WARM, "Hair_Brown": HAIR_BROWN, "Hair_Blond": HAIR_BROWN, "Brown": HAIR_BROWN,
        "Grey": HAIR_BROWN, "Black": HAIR_BROWN, "Swat": HAIR_BROWN,
        "Orange": "#3A557A", "White": "#688B76",
    }),
    ("PlayerVariant_F_Casual_02", ["Casual_Head", "Casual_Body", "Casual_Legs", "Casual_Feet"], {
        "Skin": SKIN_LIGHT, "Hair_Brown": HAIR_BLOND, "Hair_Blond": HAIR_BLOND, "Brown": "#A88858",
        "Orange": "#6A4A3A", "White": "#4A6A8A", "Grey": "#C4C9D1",
    }),
    ("PlayerVariant_F_Casual_03", ["Suit_Head", "Casual_Body", "Casual_Legs", "Casual_Feet"], {
        "Skin": SKIN_MED, "Hair_Brown": HAIR_DARK, "Hair_Blond": HAIR_DARK, "Brown": HAIR_DARK,
        "Black": "#2A2A2E", "White": "#5A6A7A", "Orange": "#4A5A6A", "Grey": "#C4C9D1",
    }),
    ("PlayerVariant_F_Casual_04", ["Formal_Head", "Casual_Body", "Casual_Legs", "Casual_Feet"], {
        "Skin": SKIN_OLIVE, "Hair_Brown": HAIR_BLACK, "Hair_Blond": HAIR_BLACK, "Brown": HAIR_BLACK,
        "Red": HAIR_BLACK, "LimeGreen": "#5A6A7A", "Gold": "#7A6A48",
        "Orange": "#3A557A", "White": "#E8EAEC", "Grey": "#C4C9D1",
    }),
    ("PlayerVariant_F_Casual_05", ["Casual_Head", "Casual_Body", "Casual_Legs", "Casual_Feet"], {
        "Skin": SKIN_DEEP, "Hair_Brown": HAIR_AUBURN, "Hair_Blond": HAIR_AUBURN, "Brown": HAIR_AUBURN,
        "Orange": "#5A6A48", "White": "#3A5A70", "Grey": "#C4C9D1",
    }),
    ("PlayerVariant_F_Casual_06", ["Soldier_Head", "Casual_Body", "Casual_Legs", "Casual_Feet"], {
        "Skin": SKIN_LIGHT, "Hair_Brown": HAIR_GREY, "Hair_Blond": HAIR_GREY, "Brown": HAIR_GREY,
        "Grey": HAIR_GREY, "Black": HAIR_GREY, "Swat": HAIR_GREY,
        "Orange": "#5A3A2A", "White": "#3A5A6A",
    }),
    ("PlayerVariant_F_Casual_07", ["Suit_Head", "Casual_Body", "Casual_Legs", "Casual_Feet"], {
        "Skin": SKIN_WARM, "Hair_Brown": HAIR_BROWN, "Hair_Blond": HAIR_BROWN, "Brown": HAIR_BROWN,
        "Black": "#2A2A30", "Orange": "#2E4463", "White": "#7A8A70", "Grey": "#C4C9D1",
    }),
    ("PlayerVariant_F_Casual_08", ["Casual_Head", "Casual_Body", "Casual_Legs", "Casual_Feet"], {
        "Skin": SKIN_MED, "Hair_Brown": HAIR_BLACK, "Hair_Blond": HAIR_BLACK, "Brown": HAIR_BLACK,
        "Orange": "#4A6A5A", "White": "#E8EAEC", "Grey": "#C4C9D1",
    }),
    ("PlayerVariant_F_Casual_09", ["Formal_Head", "Casual_Body", "Casual_Legs", "Casual_Feet"], {
        "Skin": SKIN_OLIVE, "Hair_Brown": HAIR_DARK, "Hair_Blond": HAIR_DARK, "Brown": HAIR_DARK,
        "Red": HAIR_DARK, "LimeGreen": "#4A5A6A", "Gold": "#7A6A48",
        "Orange": "#4A5A6A", "White": "#D8D0C0", "Grey": "#C4C9D1",
    }),
    ("PlayerVariant_F_Casual_10", ["Soldier_Head", "Casual_Body", "Casual_Legs", "Casual_Feet"], {
        "Skin": SKIN_DEEP, "Hair_Brown": HAIR_BLOND, "Hair_Blond": HAIR_BLOND, "Brown": "#A88858",
        "Grey": "#A88858", "Black": "#A88858", "Swat": "#A88858",
        "Orange": "#5A6A40", "White": "#3A5A70",
    }),
]


def all_recipes():
    for name, parts, colors in MEN_FORMAL:
        yield name, "M", "Formal", parts, colors
    for name, parts, colors in MEN_SEMIFORMAL:
        yield name, "M", "SemiFormal", parts, colors
    for name, parts, colors in MEN_CASUAL:
        yield name, "M", "Casual", parts, colors
    for name, parts, colors in WOMEN_FORMAL:
        yield name, "F", "Formal", parts, colors
    for name, parts, colors in WOMEN_SEMIFORMAL:
        yield name, "F", "SemiFormal", parts, colors
    for name, parts, colors in WOMEN_CASUAL:
        yield name, "F", "Casual", parts, colors


def build_one(name: str, sex: str, parts: list[str], colors: dict[str, str], do_portrait: bool) -> None:
    master = MEN_MASTER if sex == "M" else WOMEN_MASTER
    clear_scene_load(master)
    objs = keep_parts(parts)
    meshes = [o for o in objs if o.type == "MESH"]
    mat_map = ensure_unique_materials(meshes, name)
    apply_colors(mat_map, colors)
    apply_mirrors(meshes)
    purge()

    fbx_path = MODELS_DIR / f"{name}.fbx"
    export_fbx(fbx_path)
    print(f"EXPORTED {fbx_path}")

    if do_portrait:
        arm = bpy.data.objects.get("CharacterArmature")
        if arm:
            try:
                pose_arms_down(arm)
            except Exception as e:
                print(f"pose skip {name}: {e}")
        setup_portrait_camera()
        portrait_path = PORTRAIT_DIR / f"{name}.png"
        try:
            render_portrait(portrait_path)
            print(f"PORTRAIT {portrait_path}")
        except Exception as e:
            print(f"PORTRAIT_FAIL {name}: {e}")


def main() -> None:
    only = None
    styles = None
    do_portraits = True
    argv = sys.argv
    if "--" in argv:
        args = argv[argv.index("--") + 1 :]
        for i, a in enumerate(args):
            if a == "--only" and i + 1 < len(args):
                only = args[i + 1]
            if a == "--styles" and i + 1 < len(args):
                styles = {s.strip() for s in args[i + 1].split(",") if s.strip()}
            if a == "--no-portraits":
                do_portraits = False

    MODELS_DIR.mkdir(parents=True, exist_ok=True)
    PORTRAIT_DIR.mkdir(parents=True, exist_ok=True)
    SCRATCH.mkdir(parents=True, exist_ok=True)

    recipes = list(all_recipes())
    if only:
        recipes = [r for r in recipes if r[0] == only]
    if styles:
        recipes = [r for r in recipes if r[2] in styles]
    print(f"Building {len(recipes)} characters (portraits={do_portraits})")

    for name, sex, style, parts, colors in recipes:
        print(f"=== {name} ({sex}/{style}) ===")
        try:
            build_one(name, sex, parts, colors, do_portraits)
        except Exception as e:
            print(f"FAIL {name}: {e}")
            raise

    print("DONE")


if __name__ == "__main__":
    main()

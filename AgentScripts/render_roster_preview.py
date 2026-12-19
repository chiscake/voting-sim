#!/usr/bin/env python3
"""Render CharacterPreview-style shots from PlayerVariant FBX (EEVEE) for QA media."""
from __future__ import annotations

import math
from pathlib import Path

import bpy
from mathutils import Vector

REPO = Path(__file__).resolve().parents[1]
MODELS = REPO / "Assets/Art/Quaternius/Characters/Models"
OUT = Path("/cursor/stores/self/media/character-roster")
ARTIFACTS = Path("/opt/cursor/artifacts/character-roster")

ROWS = [
    ("02b-formal-men.png", [("M", "Formal")]),
    ("02c-formal-women.png", [("F", "Formal")]),
    ("02-formal-men-women.png", [("M", "Formal"), ("F", "Formal")]),
    ("03b-semiformal-men.png", [("M", "SemiFormal")]),
    ("03c-semiformal-women.png", [("F", "SemiFormal")]),
    ("03-semiformal-rows.png", [("M", "SemiFormal"), ("F", "SemiFormal")]),
    ("04b-casual-men.png", [("M", "Casual")]),
    ("04c-casual-women.png", [("F", "Casual")]),
    ("04-casual-rows.png", [("M", "Casual"), ("F", "Casual")]),
]


def ensure_principled(mat: bpy.types.Material) -> None:
    if mat.use_nodes and any(n.type == "BSDF_PRINCIPLED" for n in mat.node_tree.nodes):
        return
    col = tuple(mat.diffuse_color)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Base Color"].default_value = col
    bsdf.inputs["Roughness"].default_value = 0.55
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])


def reset_scene(res_x: int = 1600, res_y: int = 720) -> None:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    try:
        scene.render.engine = "BLENDER_EEVEE_NEXT"
    except Exception:
        scene.render.engine = "BLENDER_EEVEE"
    if hasattr(scene, "eevee") and hasattr(scene.eevee, "taa_render_samples"):
        scene.eevee.taa_render_samples = 12
    scene.render.resolution_x = res_x
    scene.render.resolution_y = res_y
    scene.render.image_settings.file_format = "PNG"
    scene.render.film_transparent = False

    world = bpy.data.worlds.new("World")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes["Background"]
    bg.inputs[0].default_value = (0.78, 0.80, 0.84, 1.0)
    bg.inputs[1].default_value = 1.0

    for energy, loc, rot in (
        (420.0, (2.5, -3.0, 4.0), (0.9, 0.2, 0.5)),
        (200.0, (-3.0, -1.5, 2.5), (1.0, -0.3, -0.4)),
        (90.0, (0.0, 2.0, 3.0), (0.4, 0.0, 3.14)),
    ):
        data = bpy.data.lights.new(name="L", type="AREA")
        data.energy = energy
        data.size = 3.0
        ob = bpy.data.objects.new("L", data)
        bpy.context.collection.objects.link(ob)
        ob.location = loc
        ob.rotation_euler = rot

    bpy.ops.mesh.primitive_plane_add(size=50, location=(0, 0, 0))
    ground = bpy.context.active_object
    mat = bpy.data.materials.new("GroundMat")
    mat.use_nodes = True
    mat.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.86, 0.87, 0.89, 1.0)
    mat.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.9
    ground.data.materials.append(mat)


def import_character(sex: str, style: str, index: int, x: float, y: float) -> None:
    name = f"PlayerVariant_{sex}_{style}_{index:02d}"
    path = MODELS / f"{name}.fbx"
    if not path.exists():
        print(f"MISSING {path}")
        return
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=str(path), automatic_bone_orientation=True)
    new_objs = [o for o in bpy.data.objects if o not in before]
    arms = [o for o in new_objs if o.type == "ARMATURE"]
    root = arms[0] if arms else new_objs[0]
    root.location = (x, y, 0.0)
    # Face camera placed on +Y (Quaternius FBX faces -Y after import)
    root.rotation_euler = (0.0, 0.0, 0.0)
    for ob in new_objs:
        if ob.type != "MESH":
            continue
        for slot in ob.material_slots:
            if slot.material:
                ensure_principled(slot.material)


def place_rows(row_specs: list[tuple[str, str]], spacing: float = 1.7, row_pitch: float = 2.4) -> None:
    for row_i, (sex, style) in enumerate(row_specs):
        for i in range(1, 11):
            import_character(sex, style, i, (i - 5.5) * spacing, row_i * row_pitch)


def add_camera(location: tuple[float, float, float], look_at: tuple[float, float, float], lens: float = 45) -> None:
    cam_data = bpy.data.cameras.new("Cam")
    cam_data.lens = lens
    cam = bpy.data.objects.new("Cam", cam_data)
    bpy.context.collection.objects.link(cam)
    cam.location = location
    direction = Vector(look_at) - Vector(location)
    cam.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
    bpy.context.scene.camera = cam


def save_render(filename: str) -> None:
    OUT.mkdir(parents=True, exist_ok=True)
    ARTIFACTS.mkdir(parents=True, exist_ok=True)
    out_path = OUT / filename
    bpy.context.scene.render.filepath = str(out_path)
    bpy.ops.render.render(write_still=True)
    (ARTIFACTS / filename).write_bytes(out_path.read_bytes())
    print(f"WROTE {out_path}")


def render_overview() -> None:
    reset_scene(1800, 1000)
    styles = ["Formal", "SemiFormal", "Casual"]
    sexes = ["M", "F"]
    row = 0
    for style in styles:
        for sex in sexes:
            for i in range(1, 11):
                import_character(sex, style, i, (i - 5.5) * 1.55, row * 2.35)
            row += 1
    # Characters face -Y; camera sits in front on -Y
    add_camera((0.0, -18.0, 6.5), (0.0, 5.5, 1.0), lens=40)
    save_render("01-overview-all-groups.png")


def render_shot(filename: str, row_specs: list[tuple[str, str]]) -> None:
    multi = len(row_specs) > 1
    reset_scene(1600, 900 if multi else 720)
    place_rows(row_specs)
    look_y = 0.5 * (len(row_specs) - 1) * 2.4
    cam_y = -16.5 if multi else -15.0
    cam_z = 2.6 if multi else 1.85
    add_camera((0.0, cam_y, cam_z), (0.0, look_y, 1.0), lens=36 if multi else 38)
    save_render(filename)


def main() -> None:
    render_overview()
    for filename, specs in ROWS:
        render_shot(filename, specs)
    print("DONE")


if __name__ == "__main__":
    main()

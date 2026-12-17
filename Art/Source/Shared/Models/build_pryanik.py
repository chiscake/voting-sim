"""Build classic rectangular Тульский пряник + cellophane wrap for voting-sim.

Real-world scale (meters) — товарный словарь / classic Tula:
  Unwrapped: 0.140 × 0.070 × 0.018
  Wrapped:   ~0.148 × 0.078 × 0.024  (flat pouch, not a tub)

Run: blender -b -P Art/Source/Shared/Models/build_pryanik.py
"""

from __future__ import annotations

import math
import os

import bpy
from mathutils import Vector

REPO = os.path.abspath(
    os.path.join(os.path.dirname(__file__), "..", "..", "..", "..")
)
BLEND_OUT = os.path.join(REPO, "Art/Source/Shared/Models/Pryanik.blend")
TEX_DIR = os.path.join(REPO, "Assets/Art/Shared/Textures")
MODELS_DIR = os.path.join(REPO, "Assets/Art/Shared/Models")
LABEL_PNG = os.path.join(TEX_DIR, "T_PryanikLabel.png")
GLAZE_PNG = os.path.join(TEX_DIR, "T_PryanikGlaze.png")
GLAZE_N_PNG = os.path.join(TEX_DIR, "T_PryanikGlaze_N.png")
FONT = "/usr/share/fonts/truetype/noto/NotoSerifDisplay-Bold.ttf"
if not os.path.isfile(FONT):
    FONT = "/usr/share/fonts/truetype/noto/NotoSerifDisplay-Regular.ttf"

# Classic rectangular Tula (meters) — soft bakery slab, not a sharp brick.
SIZE_X = 0.140
SIZE_Y = 0.070
HEIGHT = 0.016
WRAP_PAD = 0.0025  # tight flow-wrap overhang
WRAP_H = HEIGHT + 0.004
ATLAS = 512


def ensure_dirs():
    os.makedirs(TEX_DIR, exist_ok=True)
    os.makedirs(MODELS_DIR, exist_ok=True)
    os.makedirs(os.path.dirname(BLEND_OUT), exist_ok=True)


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def make_label_texture(path: str, size: int = 1024):
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete()

    # Landscape card matching bar aspect (~2:1)
    bpy.ops.mesh.primitive_plane_add(size=1.0, location=(0, 0, 0))
    card = bpy.context.active_object
    card.name = "LabelCard"
    card.scale = (1.0, 0.55, 1.0)
    bpy.ops.object.transform_apply(scale=True)

    mat_card = bpy.data.materials.new("LabelCardMat")
    mat_card.use_nodes = True
    nodes = mat_card.node_tree.nodes
    links = mat_card.node_tree.links
    nodes.clear()
    out = nodes.new("ShaderNodeOutputMaterial")
    bsdf = nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Base Color"].default_value = (0.96, 0.93, 0.86, 1.0)
    bsdf.inputs["Roughness"].default_value = 0.85
    links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    card.data.materials.append(mat_card)

    def add_bar(name, loc, scale):
        bpy.ops.mesh.primitive_cube_add(size=1.0, location=loc)
        b = bpy.context.active_object
        b.name = name
        b.scale = scale
        bpy.ops.object.transform_apply(scale=True)
        mat_gold = bpy.data.materials.get("LabelGold") or bpy.data.materials.new("LabelGold")
        mat_gold.use_nodes = True
        n = mat_gold.node_tree.nodes
        n.clear()
        o = n.new("ShaderNodeOutputMaterial")
        p = n.new("ShaderNodeBsdfPrincipled")
        p.inputs["Base Color"].default_value = (0.55, 0.12, 0.10, 1.0)
        p.inputs["Roughness"].default_value = 0.4
        mat_gold.node_tree.links.new(p.outputs["BSDF"], o.inputs["Surface"])
        b.data.materials.append(mat_gold)
        return b

    add_bar("BorderT", (0, 0.24, 0.002), (0.92, 0.010, 0.004))
    add_bar("BorderB", (0, -0.24, 0.002), (0.92, 0.010, 0.004))
    add_bar("BorderL", (-0.46, 0, 0.002), (0.010, 0.48, 0.004))
    add_bar("BorderR", (0.46, 0, 0.002), (0.010, 0.48, 0.004))
    for i, loc in enumerate(
        [(-0.40, 0.18, 0.003), (0.40, 0.18, 0.003), (-0.40, -0.18, 0.003), (0.40, -0.18, 0.003)]
    ):
        bpy.ops.mesh.primitive_cube_add(size=0.045, location=loc)
        d = bpy.context.active_object
        d.name = f"Ornament{i}"
        d.rotation_euler = (0, 0, math.radians(45))
        bpy.ops.object.transform_apply(rotation=True)
        d.data.materials.append(bpy.data.materials["LabelGold"])

    bpy.ops.object.text_add(location=(0, 0.05, 0.004))
    title = bpy.context.active_object
    title.name = "Title"
    title.data.body = "Тульский"
    title.data.align_x = "CENTER"
    title.data.align_y = "CENTER"
    title.data.size = 0.16
    title.data.extrude = 0.001
    if os.path.isfile(FONT):
        title.data.font = bpy.data.fonts.load(FONT)

    bpy.ops.object.text_add(location=(0, -0.09, 0.004))
    sub = bpy.context.active_object
    sub.name = "Subtitle"
    sub.data.body = "пряник"
    sub.data.align_x = "CENTER"
    sub.data.align_y = "CENTER"
    sub.data.size = 0.14
    sub.data.extrude = 0.001
    if os.path.isfile(FONT):
        sub.data.font = title.data.font

    mat_ink = bpy.data.materials.new("LabelInk")
    mat_ink.use_nodes = True
    ni = mat_ink.node_tree.nodes
    ni.clear()
    oi = ni.new("ShaderNodeOutputMaterial")
    pi = ni.new("ShaderNodeBsdfPrincipled")
    pi.inputs["Base Color"].default_value = (0.35, 0.05, 0.05, 1.0)
    pi.inputs["Roughness"].default_value = 0.55
    mat_ink.node_tree.links.new(pi.outputs["BSDF"], oi.inputs["Surface"])
    for _ in (title, sub):
        bpy.context.view_layer.objects.active = _
        bpy.ops.object.convert(target="MESH")
        t = bpy.context.active_object
        t.data.materials.append(mat_ink)

    cam_data = bpy.data.cameras.new("LabelCam")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = 1.05
    cam = bpy.data.objects.new("LabelCam", cam_data)
    bpy.context.scene.collection.objects.link(cam)
    cam.location = (0, 0, 2)
    bpy.context.scene.camera = cam

    light_data = bpy.data.lights.new("LabelLight", type="AREA")
    light_data.energy = 40
    light_data.size = 3
    light = bpy.data.objects.new("LabelLight", light_data)
    bpy.context.scene.collection.objects.link(light)
    light.location = (0, 0, 1.5)

    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE_NEXT"
    scene.render.resolution_x = size
    scene.render.resolution_y = int(size * 0.55)
    scene.render.filepath = path
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    bpy.ops.render.render(write_still=True)
    print(f"OK label {path}")


def make_glaze_assembly(name: str = "PryanikGlaze") -> bpy.types.Material:
    """Soft sugar glaze — readable, low-frequency, no mold/petri blotches."""
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    nodes = nt.nodes
    links = nt.links
    nodes.clear()

    out = nodes.new("ShaderNodeOutputMaterial")
    out.location = (700, 0)
    bsdf = nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.location = (450, 0)
    bsdf.inputs["Metallic"].default_value = 0.0
    bsdf.inputs["Roughness"].default_value = 0.48

    texcoord = nodes.new("ShaderNodeTexCoord")
    mapping = nodes.new("ShaderNodeMapping")
    mapping.inputs["Scale"].default_value = (2.2, 4.0, 2.2)

    # One soft noise only — keep glaze simple
    noise = nodes.new("ShaderNodeTexNoise")
    noise.inputs["Scale"].default_value = 3.2
    noise.inputs["Detail"].default_value = 2.0
    noise.inputs["Roughness"].default_value = 0.35
    links.new(texcoord.outputs["Object"], mapping.inputs["Vector"])
    links.new(mapping.outputs["Vector"], noise.inputs["Vector"])

    ramp = nodes.new("ShaderNodeValToRGB")
    # Mostly cream glaze; dough peeks only in soft valleys
    ramp.color_ramp.elements[0].position = 0.22
    ramp.color_ramp.elements[0].color = (0.28, 0.14, 0.07, 1.0)
    ramp.color_ramp.elements[1].position = 0.55
    ramp.color_ramp.elements[1].color = (0.95, 0.93, 0.88, 1.0)
    mid = ramp.color_ramp.elements.new(0.38)
    mid.color = (0.82, 0.74, 0.62, 1.0)
    links.new(noise.outputs["Fac"], ramp.inputs["Fac"])

    links.new(ramp.outputs["Color"], bsdf.inputs["Base Color"])
    links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    return mat


def make_cellophane_material() -> bpy.types.Material:
    mat = bpy.data.materials.new("M_PryanikCellophane")
    mat.use_nodes = True
    mat.blend_method = "BLEND"
    mat.use_backface_culling = False
    nt = mat.node_tree
    nodes = nt.nodes
    links = nt.links
    nodes.clear()
    out = nodes.new("ShaderNodeOutputMaterial")
    bsdf = nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Base Color"].default_value = (0.97, 0.97, 0.94, 1.0)
    bsdf.inputs["Roughness"].default_value = 0.12
    bsdf.inputs["Metallic"].default_value = 0.0
    if "Alpha" in bsdf.inputs:
        bsdf.inputs["Alpha"].default_value = 0.18
    if "Transmission Weight" in bsdf.inputs:
        bsdf.inputs["Transmission Weight"].default_value = 0.9
    elif "Transmission" in bsdf.inputs:
        bsdf.inputs["Transmission"].default_value = 0.9
    if "IOR" in bsdf.inputs:
        bsdf.inputs["IOR"].default_value = 1.48
    links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    return mat


def make_label_material(image: bpy.types.Image) -> bpy.types.Material:
    mat = bpy.data.materials.new("M_PryanikLabel")
    mat.use_nodes = True
    nt = mat.node_tree
    nodes = nt.nodes
    links = nt.links
    nodes.clear()
    out = nodes.new("ShaderNodeOutputMaterial")
    bsdf = nodes.new("ShaderNodeBsdfPrincipled")
    tex = nodes.new("ShaderNodeTexImage")
    tex.image = image
    bsdf.inputs["Roughness"].default_value = 0.7
    links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    return mat


def _bottom_on_z0(obj: bpy.types.Object):
    zs = [v.co.z for v in obj.data.vertices]
    zmin = min(zs)
    for v in obj.data.vertices:
        v.co.z -= zmin


def build_cookie_mesh(name: str) -> bpy.types.Object:
    """Soft rectangular gingerbread — rounded bakery silhouette, not a brick."""
    bpy.ops.mesh.primitive_cube_add(size=1.0, location=(0, 0, 0))
    obj = bpy.context.active_object
    obj.name = name
    obj.scale = (SIZE_X, SIZE_Y, HEIGHT)
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

    # Extra loops so corner round-over reads as dough, not a box.
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.mesh.subdivide(number_cuts=2)
    bpy.ops.object.mode_set(mode="OBJECT")

    # Generous bevel → soft corners / edges like a pressed pryanik.
    bevel = obj.modifiers.new("Bevel", "BEVEL")
    bevel.width = 0.0055
    bevel.segments = 3
    bevel.limit_method = "ANGLE"
    bevel.angle_limit = math.radians(30)
    bpy.ops.object.modifier_apply(modifier=bevel.name)

    mesh = obj.data
    # Gentle pillow crown + tiny outline wobble (baked, not CNC).
    for v in mesh.vertices:
        nx = v.co.x / (SIZE_X * 0.5) if SIZE_X else 0.0
        ny = v.co.y / (SIZE_Y * 0.5) if SIZE_Y else 0.0
        # Soften plan toward a rounded rectangle (pull corners in slightly).
        corner = min(1.0, abs(nx) * abs(ny))
        v.co.x *= 1.0 - 0.03 * corner
        v.co.y *= 1.0 - 0.03 * corner
        # Low-frequency outline wobble
        ang = math.atan2(v.co.y, v.co.x)
        wobble = 1.0 + 0.008 * math.sin(ang * 2.0) + 0.005 * math.cos(ang * 3.0)
        v.co.x *= wobble
        v.co.y *= wobble
        # Pillow top (only upper half)
        if v.co.z > 0:
            dome = (1.0 - min(1.0, nx * nx * 0.55 + ny * ny * 0.85)) * HEIGHT * 0.14
            v.co.z += dome

    bpy.ops.object.shade_smooth()
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    # Cube project keeps a clear top island for glaze (smart_project shreds beveled slabs).
    bpy.ops.uv.cube_project(cube_size=0.12, correct_aspect=True, clip_to_bounds=False, scale_to_bounds=True)
    bpy.ops.object.mode_set(mode="OBJECT")
    _bottom_on_z0(obj)
    return obj


def build_wrapper_pouch(name: str) -> bpy.types.Object:
    """Flat flow-wrap style cellophane pouch (thin sleeve, sealed short ends — not a tub)."""
    wx = SIZE_X + WRAP_PAD * 2
    wy = SIZE_Y + WRAP_PAD * 2
    wh = WRAP_H

    bpy.ops.mesh.primitive_cube_add(size=1.0, location=(0, 0, 0))
    obj = bpy.context.active_object
    obj.name = name
    obj.scale = (wx, wy, wh)
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

    # Subdivide so end-taper only hits the short-end ring (a raw cube has all verts at |x|=edge).
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.mesh.subdivide(number_cuts=6)
    bpy.ops.object.mode_set(mode="OBJECT")

    edge = wx * 0.5
    for v in obj.data.vertices:
        ax = abs(v.co.x)
        # Only the outer ~12% of length
        t = max(0.0, (ax - edge * 0.88) / max(1e-6, edge * 0.12))
        if t <= 0:
            continue
        v.co.y *= 1.0 - 0.55 * t
        v.co.z *= 1.0 - 0.65 * t
        # Pull sealed ends slightly outward
        v.co.x *= 1.0 + 0.03 * t

    solid = obj.modifiers.new("Solidify", "SOLIDIFY")
    solid.thickness = 0.0003
    solid.offset = 1.0
    bpy.ops.object.modifier_apply(modifier=solid.name)

    bevel = obj.modifiers.new("Bevel", "BEVEL")
    bevel.width = 0.0005
    bevel.segments = 2
    bpy.ops.object.modifier_apply(modifier=bevel.name)

    bpy.ops.object.shade_smooth()
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.02)
    bpy.ops.object.mode_set(mode="OBJECT")
    _bottom_on_z0(obj)
    return obj


def build_label_plane(wrapper: bpy.types.Object) -> bpy.types.Object:
    """Printed paper face on top of the flow-wrap (product branding)."""
    # Cover most of the top — reads as printed packaging, not a floating sticker.
    w = SIZE_X * 0.88
    h = SIZE_Y * 0.78
    wz = max(v.co.z for v in wrapper.data.vertices)
    bpy.ops.mesh.primitive_cube_add(size=1.0, location=(0, 0, wz + 0.00025))
    obj = bpy.context.active_object
    obj.name = "PryanikLabel"
    # Very thin paper sheet
    obj.scale = (w, h, 0.0004)
    bpy.ops.object.transform_apply(location=True, scale=True)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.01)
    bpy.ops.object.mode_set(mode="OBJECT")
    return obj


def bake_object(obj, mat, image_name, path, bake_type="DIFFUSE"):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    if obj.data.materials:
        obj.data.materials[0] = mat
    else:
        obj.data.materials.append(mat)

    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    for n in list(nodes):
        if n.name.startswith("BakeReceiver"):
            nodes.remove(n)

    img = bpy.data.images.get(image_name)
    if img is None:
        img = bpy.data.images.new(image_name, width=ATLAS, height=ATLAS, alpha=False)
    else:
        img.scale(ATLAS, ATLAS)

    receiver = nodes.new("ShaderNodeTexImage")
    receiver.name = "BakeReceiver"
    receiver.image = img
    nodes.active = receiver

    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 8
    scene.cycles.bake_type = bake_type
    bake = scene.render.bake
    bake.margin = 16
    bake.use_selected_to_active = False
    if bake_type == "DIFFUSE":
        bake.use_pass_direct = False
        bake.use_pass_indirect = False
        bake.use_pass_color = True

    bpy.ops.object.bake(type=bake_type)
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    pixels = list(img.pixels)
    print(
        f"OK bake {bake_type} {path} minR={min(pixels[0::4]):.3f} maxR={max(pixels[0::4]):.3f}"
    )
    return img


def export_fbx(object_names, rel_path):
    bpy.ops.object.select_all(action="DESELECT")
    for name in object_names:
        obj = bpy.data.objects.get(name)
        if obj is None:
            raise KeyError(name)
        obj.select_set(True)
        bpy.context.view_layer.objects.active = obj
    out = os.path.join(REPO, rel_path)
    os.makedirs(os.path.dirname(out), exist_ok=True)
    bpy.ops.export_scene.fbx(
        filepath=out,
        use_selection=True,
        apply_scale_options="FBX_SCALE_UNITS",
        axis_forward="-Z",
        axis_up="Y",
        apply_unit_scale=True,
        bake_space_transform=True,
        path_mode="AUTO",
        embed_textures=False,
        use_mesh_modifiers=True,
        mesh_smooth_type="FACE",
    )
    print(f"OK FBX {out} {object_names}")


def main():
    ensure_dirs()
    clear_scene()
    make_label_texture(LABEL_PNG, size=1024)
    clear_scene()

    glaze_asm = make_glaze_assembly("PryanikGlaze")
    cookie = build_cookie_mesh("Pryanik")
    cookie.data.materials.append(glaze_asm)

    bake_object(cookie, glaze_asm, "BakePryanikAlbedo", GLAZE_PNG, "DIFFUSE")
    # No normal bake — keep the cookie readable and undetailed.

    albedo_img = bpy.data.images.load(GLAZE_PNG)
    albedo_img.name = "T_PryanikGlaze"

    mat_glaze = bpy.data.materials.new("M_PryanikGlaze")
    mat_glaze.use_nodes = True
    nt = mat_glaze.node_tree
    nodes = nt.nodes
    links = nt.links
    nodes.clear()
    out = nodes.new("ShaderNodeOutputMaterial")
    bsdf = nodes.new("ShaderNodeBsdfPrincipled")
    tex = nodes.new("ShaderNodeTexImage")
    tex.image = albedo_img
    bsdf.inputs["Roughness"].default_value = 0.48
    links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    cookie.data.materials[0] = mat_glaze

    wrapped_cookie = cookie.copy()
    wrapped_cookie.data = cookie.data.copy()
    wrapped_cookie.name = "PryanikInWrap"
    bpy.context.scene.collection.objects.link(wrapped_cookie)
    wrapped_cookie.scale = (0.96, 0.96, 0.92)
    bpy.ops.object.select_all(action="DESELECT")
    wrapped_cookie.select_set(True)
    bpy.context.view_layer.objects.active = wrapped_cookie
    bpy.ops.object.transform_apply(scale=True)
    for v in wrapped_cookie.data.vertices:
        v.co.z += 0.0025

    cellophane = make_cellophane_material()
    wrapper = build_wrapper_pouch("PryanikWrapper")
    wrapper.data.materials.append(cellophane)

    label_img = bpy.data.images.load(LABEL_PNG)
    label_img.name = "T_PryanikLabel"
    label_mat = make_label_material(label_img)
    label = build_label_plane(wrapper)
    label.data.materials.append(label_mat)

    col_u = bpy.data.collections.new("Unwrapped")
    col_w = bpy.data.collections.new("Wrapped")
    bpy.context.scene.collection.children.link(col_u)
    bpy.context.scene.collection.children.link(col_w)
    for o, col in (
        (cookie, col_u),
        (wrapped_cookie, col_w),
        (wrapper, col_w),
        (label, col_w),
    ):
        for c in list(o.users_collection):
            c.objects.unlink(o)
        col.objects.link(o)

    bpy.ops.wm.save_as_mainfile(filepath=BLEND_OUT)
    print(f"OK blend {BLEND_OUT}")

    for o in bpy.data.objects:
        o.hide_set(False)
        o.hide_render = False
    export_fbx(["Pryanik"], "Assets/Art/Shared/Models/Pryanik.fbx")
    export_fbx(
        ["PryanikInWrap", "PryanikWrapper", "PryanikLabel"],
        "Assets/Art/Shared/Models/PryanikWrapped.fbx",
    )
    print(
        f"DONE sizes: unwrapped {SIZE_X}×{SIZE_Y}×{HEIGHT}; "
        f"wrapped ~{SIZE_X + 2 * WRAP_PAD}×{SIZE_Y + 2 * WRAP_PAD}×{WRAP_H}"
    )


if __name__ == "__main__":
    main()

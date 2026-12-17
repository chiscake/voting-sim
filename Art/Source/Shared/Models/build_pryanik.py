"""Build Тульский пряник (round glazed) + wrapped variant for voting-sim.

Real-world scale (meters):
  Unwrapped: diameter 0.09 m, height 0.020 m
    — round glazed gingerbread snack size (photo-matched);
      classic rectangular Tula is 0.14×0.07×0.018 m (ГОСТ/товарный словарь).
  Wrapped: outer ~0.098 m × 0.028 m (loose cellophane + label).

Run: blender -b -P Art/Source/Shared/Models/build_pryanik.py
"""

from __future__ import annotations

import math
import os
import struct
import zlib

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

# Physical sizes (meters)
DIAMETER = 0.09
HEIGHT = 0.020
WRAP_DIAM = 0.098
WRAP_HEIGHT = 0.028

# Atlas: small hero prop — 512² ≈ 5700 px/m over diameter (clamp atlas)
ATLAS = 512


def ensure_dirs():
    os.makedirs(TEX_DIR, exist_ok=True)
    os.makedirs(MODELS_DIR, exist_ok=True)
    os.makedirs(os.path.dirname(BLEND_OUT), exist_ok=True)


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def write_png_rgba(path: str, width: int, height: int, rgba: bytes):
    """Minimal PNG writer (RGBA8)."""
    assert len(rgba) == width * height * 4

    def chunk(tag: bytes, data: bytes) -> bytes:
        return (
            struct.pack(">I", len(data))
            + tag
            + data
            + struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF)
        )

    raw = b"".join(
        b"\x00" + rgba[y * width * 4 : (y + 1) * width * 4] for y in range(height)
    )
    ihdr = struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0)
    data = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", ihdr) + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b"")
    with open(path, "wb") as f:
        f.write(data)


def make_label_texture(path: str, size: int = 1024):
    """Render ornate label via Blender EEVEE text → PNG, then keep alpha."""
    # Isolated temp scene objects
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete()

    # White card background
    bpy.ops.mesh.primitive_plane_add(size=1.0, location=(0, 0, 0))
    card = bpy.context.active_object
    card.name = "LabelCard"
    card.scale = (1.0, 0.62, 1.0)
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

    # Decorative border (thin torus-like frame via curve? use scaled plane ring via boolean — simpler: 4 thin cubes)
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

    add_bar("BorderT", (0, 0.28, 0.002), (0.92, 0.012, 0.004))
    add_bar("BorderB", (0, -0.28, 0.002), (0.92, 0.012, 0.004))
    add_bar("BorderL", (-0.46, 0, 0.002), (0.012, 0.56, 0.004))
    add_bar("BorderR", (0.46, 0, 0.002), (0.012, 0.56, 0.004))

    # Corner ornaments (small diamonds)
    for i, loc in enumerate([(-0.40, 0.22, 0.003), (0.40, 0.22, 0.003), (-0.40, -0.22, 0.003), (0.40, -0.22, 0.003)]):
        bpy.ops.mesh.primitive_cube_add(size=0.05, location=loc)
        d = bpy.context.active_object
        d.name = f"Ornament{i}"
        d.rotation_euler = (0, 0, math.radians(45))
        bpy.ops.object.transform_apply(rotation=True)
        d.data.materials.append(bpy.data.materials["LabelGold"])

    # Text
    bpy.ops.object.text_add(location=(0, 0.06, 0.004))
    title = bpy.context.active_object
    title.name = "Title"
    title.data.body = "Тульский"
    title.data.align_x = "CENTER"
    title.data.align_y = "CENTER"
    title.data.size = 0.18
    title.data.extrude = 0.001
    if os.path.isfile(FONT):
        font = bpy.data.fonts.load(FONT)
        title.data.font = font

    bpy.ops.object.text_add(location=(0, -0.10, 0.004))
    sub = bpy.context.active_object
    sub.name = "Subtitle"
    sub.data.body = "пряник"
    sub.data.align_x = "CENTER"
    sub.data.align_y = "CENTER"
    sub.data.size = 0.16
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
    for t in (title, sub):
        bpy.context.view_layer.objects.active = t
        bpy.ops.object.convert(target="MESH")
        t = bpy.context.active_object
        t.data.materials.append(mat_ink)

    # Camera orthographic looking down -Z? Plane is XY, camera above +Z
    cam_data = bpy.data.cameras.new("LabelCam")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = 1.05
    cam = bpy.data.objects.new("LabelCam", cam_data)
    bpy.context.scene.collection.objects.link(cam)
    cam.location = (0, 0, 2)
    cam.rotation_euler = (0, 0, 0)
    bpy.context.scene.camera = cam

    # Light
    light_data = bpy.data.lights.new("LabelLight", type="AREA")
    light_data.energy = 40
    light_data.size = 3
    light = bpy.data.objects.new("LabelLight", light_data)
    bpy.context.scene.collection.objects.link(light)
    light.location = (0, 0, 1.5)

    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE_NEXT"
    scene.render.resolution_x = size
    scene.render.resolution_y = int(size * 0.62)
    scene.render.filepath = path
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.film_transparent = False
    bpy.ops.render.render(write_still=True)
    print(f"OK label texture {path}")


def make_glaze_assembly(name: str = "PryanikGlaze") -> bpy.types.Material:
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    nodes = nt.nodes
    links = nt.links
    nodes.clear()

    out = nodes.new("ShaderNodeOutputMaterial")
    out.location = (800, 0)
    bsdf = nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.location = (500, 0)
    bsdf.inputs["Roughness"].default_value = 0.55
    bsdf.inputs["Metallic"].default_value = 0.0

    # Object coords → mottled glaze mask
    texcoord = nodes.new("ShaderNodeTexCoord")
    texcoord.location = (-800, 0)
    mapping = nodes.new("ShaderNodeMapping")
    mapping.location = (-600, 0)
    mapping.inputs["Scale"].default_value = (4.5, 4.5, 4.5)

    noise1 = nodes.new("ShaderNodeTexNoise")
    noise1.location = (-400, 100)
    noise1.inputs["Scale"].default_value = 6.0
    noise1.inputs["Detail"].default_value = 12.0
    noise1.inputs["Roughness"].default_value = 0.65

    noise2 = nodes.new("ShaderNodeTexNoise")
    noise2.location = (-400, -120)
    noise2.inputs["Scale"].default_value = 18.0
    noise2.inputs["Detail"].default_value = 8.0
    noise2.inputs["Roughness"].default_value = 0.55

    links.new(texcoord.outputs["Object"], mapping.inputs["Vector"])
    links.new(mapping.outputs["Vector"], noise1.inputs["Vector"])
    links.new(mapping.outputs["Vector"], noise2.inputs["Vector"])

    # Combine noises for patchy crystalline glaze
    mix_mask = nodes.new("ShaderNodeMix")
    mix_mask.data_type = "FLOAT"
    mix_mask.location = (-150, 0)
    mix_mask.inputs["Factor"].default_value = 0.45
    links.new(noise1.outputs["Fac"], mix_mask.inputs["A"])
    links.new(noise2.outputs["Fac"], mix_mask.inputs["B"])

    ramp = nodes.new("ShaderNodeValToRGB")
    ramp.location = (50, 0)
    # Patchy white over dark brown — crystalline look
    ramp.color_ramp.elements[0].position = 0.28
    ramp.color_ramp.elements[0].color = (0.10, 0.04, 0.02, 1.0)  # dark dough
    ramp.color_ramp.elements[1].position = 0.62
    ramp.color_ramp.elements[1].color = (0.93, 0.91, 0.87, 1.0)  # glaze
    mid = ramp.color_ramp.elements.new(0.48)
    mid.color = (0.38, 0.18, 0.09, 1.0)
    links.new(mix_mask.outputs["Result"], ramp.inputs["Fac"])

    # Slight roughness variation: glaze shinier
    ramp_r = nodes.new("ShaderNodeValToRGB")
    ramp_r.location = (50, -250)
    ramp_r.color_ramp.elements[0].position = 0.3
    ramp_r.color_ramp.elements[0].color = (0.72, 0.72, 0.72, 1.0)  # dough matte
    ramp_r.color_ramp.elements[1].position = 0.65
    ramp_r.color_ramp.elements[1].color = (0.35, 0.35, 0.35, 1.0)  # glaze less rough
    links.new(mix_mask.outputs["Result"], ramp_r.inputs["Fac"])

    bump = nodes.new("ShaderNodeBump")
    bump.location = (280, -120)
    bump.inputs["Strength"].default_value = 0.15
    links.new(noise2.outputs["Fac"], bump.inputs["Height"])

    links.new(ramp.outputs["Color"], bsdf.inputs["Base Color"])
    links.new(ramp_r.outputs["Color"], bsdf.inputs["Roughness"])
    links.new(bump.outputs["Normal"], bsdf.inputs["Normal"])
    links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    return mat


def make_image_export_material(name: str, image: bpy.types.Image, roughness: float = 0.5) -> bpy.types.Material:
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    nodes = nt.nodes
    links = nt.links
    nodes.clear()
    out = nodes.new("ShaderNodeOutputMaterial")
    bsdf = nodes.new("ShaderNodeBsdfPrincipled")
    tex = nodes.new("ShaderNodeTexImage")
    tex.image = image
    tex.location = (-300, 0)
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = 0.0
    links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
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
    # Slight warm tint, mostly transparent
    bsdf.inputs["Base Color"].default_value = (0.95, 0.95, 0.9, 1.0)
    bsdf.inputs["Roughness"].default_value = 0.15
    bsdf.inputs["Metallic"].default_value = 0.0
    if "Alpha" in bsdf.inputs:
        bsdf.inputs["Alpha"].default_value = 0.22
    if "Transmission Weight" in bsdf.inputs:
        bsdf.inputs["Transmission Weight"].default_value = 0.85
    elif "Transmission" in bsdf.inputs:
        bsdf.inputs["Transmission"].default_value = 0.85
    if "IOR" in bsdf.inputs:
        bsdf.inputs["IOR"].default_value = 1.45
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


def build_cookie_mesh(name: str, diameter: float, height: float) -> bpy.types.Object:
    """Rounded thick disk with slight dome — organic irregular rim."""
    bpy.ops.mesh.primitive_cylinder_add(
        vertices=48,
        radius=diameter * 0.5,
        depth=height * 0.85,
        end_fill_type="NGON",
        location=(0, 0, height * 0.42),
    )
    obj = bpy.context.active_object
    obj.name = name

    # Slight dome: displace top verts
    mesh = obj.data
    z_top = max(v.co.z for v in mesh.vertices)
    for v in mesh.vertices:
        if abs(v.co.z - z_top) < 1e-4:
            r = math.sqrt(v.co.x * v.co.x + v.co.y * v.co.y)
            dome = (1.0 - (r / (diameter * 0.5)) ** 2) * height * 0.18
            v.co.z += dome
            # Mild irregular rim
            ang = math.atan2(v.co.y, v.co.x)
            jitter = 0.0025 * math.sin(ang * 5.0) + 0.0015 * math.cos(ang * 3.0)
            scale = 1.0 + jitter / max(r, 1e-6) * (diameter * 0.5)
            if r > 1e-6:
                v.co.x *= scale
                v.co.y *= scale

    # Bevel soft edges
    bpy.ops.object.shade_smooth()
    bevel = obj.modifiers.new("Bevel", "BEVEL")
    bevel.width = 0.0018
    bevel.segments = 3
    bevel.limit_method = "ANGLE"
    bevel.angle_limit = math.radians(40)
    bpy.ops.object.modifier_apply(modifier=bevel.name)

    # UV smart project
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.02)
    bpy.ops.object.mode_set(mode="OBJECT")
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    # Keep bottom on Z=0
    zs = [v.co.z for v in obj.data.vertices]
    zmin = min(zs)
    for v in obj.data.vertices:
        v.co.z -= zmin
    return obj


def build_wrapper_shell(name: str) -> bpy.types.Object:
    """Loose cellophane envelope — slightly irregular capsule around cookie."""
    bpy.ops.mesh.primitive_cylinder_add(
        vertices=32,
        radius=WRAP_DIAM * 0.5,
        depth=WRAP_HEIGHT,
        end_fill_type="NGON",
        location=(0, 0, WRAP_HEIGHT * 0.5),
    )
    obj = bpy.context.active_object
    obj.name = name
    # Soften + slight squash for bag look
    for v in obj.data.vertices:
        # Pinch mid slightly? leave mostly cylindrical with rounded ends via subdiv
        pass
    bpy.ops.object.shade_smooth()
    solid = obj.modifiers.new("Solidify", "SOLIDIFY")
    solid.thickness = 0.0004
    solid.offset = 1.0
    bpy.ops.object.modifier_apply(modifier=solid.name)

    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.cylinder_project(direction="VIEW_ON_EQUATOR", align="POLAR_ZX")
    bpy.ops.object.mode_set(mode="OBJECT")
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    zs = [v.co.z for v in obj.data.vertices]
    zmin = min(zs)
    for v in obj.data.vertices:
        v.co.z -= zmin
    return obj


def build_label_plane() -> bpy.types.Object:
    """Small decorative label on top of wrapper."""
    aspect = 0.62
    w = 0.055
    h = w * aspect
    bpy.ops.mesh.primitive_plane_add(size=1.0, location=(0, 0, WRAP_HEIGHT + 0.0005))
    obj = bpy.context.active_object
    obj.name = "PryanikLabel"
    obj.scale = (w, h, 1.0)
    bpy.ops.object.transform_apply(scale=True)
    # UV fill 0-1
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.reset()
    bpy.ops.object.mode_set(mode="OBJECT")
    return obj


def bake_object(obj: bpy.types.Object, mat: bpy.types.Material, image_name: str, path: str, bake_type: str = "DIFFUSE"):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    if obj.data.materials:
        obj.data.materials[0] = mat
    else:
        obj.data.materials.append(mat)

    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    # Remove old receivers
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
    # Spot-check
    pixels = list(img.pixels)
    mn = min(pixels[0::4]) if pixels else 0
    mx = max(pixels[0::4]) if pixels else 0
    print(f"OK bake {bake_type} {path} minR={mn:.3f} maxR={mx:.3f}")
    return img


def export_fbx(object_names: list[str], rel_path: str):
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
    print(f"OK FBX {out} {[n for n in object_names]}")


def main():
    ensure_dirs()
    clear_scene()

    # --- Label texture (own mini scene) ---
    make_label_texture(LABEL_PNG, size=1024)
    clear_scene()

    # --- Cookie ---
    glaze_asm = make_glaze_assembly("PryanikGlaze")
    cookie = build_cookie_mesh("Pryanik", DIAMETER, HEIGHT)
    cookie.data.materials.append(glaze_asm)

    # Bake albedo
    albedo = bake_object(cookie, glaze_asm, "BakePryanikAlbedo", GLAZE_PNG, "DIFFUSE")
    # Bake normal from assembly
    bake_object(cookie, glaze_asm, "BakePryanikNormal", GLAZE_N_PNG, "NORMAL")

    # Replace with Image→Principled export materials named M_*
    # Reload images from disk for clean Source=FILE
    albedo_img = bpy.data.images.load(GLAZE_PNG)
    albedo_img.name = "T_PryanikGlaze"
    normal_img = bpy.data.images.load(GLAZE_N_PNG)
    normal_img.name = "T_PryanikGlaze_N"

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
    ntex = nodes.new("ShaderNodeTexImage")
    ntex.image = normal_img
    ntex.image.colorspace_settings.name = "Non-Color"
    nmap = nodes.new("ShaderNodeNormalMap")
    bsdf.inputs["Roughness"].default_value = 0.5
    links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    links.new(ntex.outputs["Color"], nmap.inputs["Color"])
    links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
    links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    cookie.data.materials[0] = mat_glaze

    # Duplicate cookie for wrapped variant (slightly smaller inside wrap)
    wrapped_cookie = cookie.copy()
    wrapped_cookie.data = cookie.data.copy()
    wrapped_cookie.name = "PryanikInWrap"
    bpy.context.scene.collection.objects.link(wrapped_cookie)
    wrapped_cookie.scale = (0.92, 0.92, 0.85)
    bpy.ops.object.select_all(action="DESELECT")
    wrapped_cookie.select_set(True)
    bpy.context.view_layer.objects.active = wrapped_cookie
    bpy.ops.object.transform_apply(scale=True)
    # Raise slightly off bag bottom
    for v in wrapped_cookie.data.vertices:
        v.co.z += 0.003

    cellophane = make_cellophane_material()
    wrapper = build_wrapper_shell("PryanikWrapper")
    wrapper.data.materials.append(cellophane)

    label_img = bpy.data.images.load(LABEL_PNG)
    label_img.name = "T_PryanikLabel"
    label_mat = make_label_material(label_img)
    label = build_label_plane()
    label.data.materials.append(label_mat)

    # Save blend with both variants
    # Collections
    col_u = bpy.data.collections.new("Unwrapped")
    col_w = bpy.data.collections.new("Wrapped")
    bpy.context.scene.collection.children.link(col_u)
    bpy.context.scene.collection.children.link(col_w)
    for o, col in ((cookie, col_u), (wrapped_cookie, col_w), (wrapper, col_w), (label, col_w)):
        # unlink from scene collection then link
        for c in list(o.users_collection):
            c.objects.unlink(o)
        col.objects.link(o)

    bpy.ops.wm.save_as_mainfile(filepath=BLEND_OUT)
    print(f"OK blend {BLEND_OUT}")

    # Export FBXs (selection-based)
    # Unwrapped
    for o in bpy.data.objects:
        o.hide_set(False)
        o.hide_render = False
    export_fbx(["Pryanik"], "Assets/Art/Shared/Models/Pryanik.fbx")
    export_fbx(
        ["PryanikInWrap", "PryanikWrapper", "PryanikLabel"],
        "Assets/Art/Shared/Models/PryanikWrapped.fbx",
    )
    print("DONE sizes: unwrapped diam={:.3f}m h={:.3f}m; wrapped {:.3f}×{:.3f}m".format(
        DIAMETER, HEIGHT, WRAP_DIAM, WRAP_HEIGHT
    ))


if __name__ == "__main__":
    main()

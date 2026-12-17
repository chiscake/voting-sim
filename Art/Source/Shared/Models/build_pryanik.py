"""Build classic rectangular Тульский пряник + tight flow-wrap for voting-sim.

Sizes (meters):
  Cookie: ~0.140 × 0.070 × 0.014 — soft bakery slab (rounded pillow, not brick)
  Wrap: cookie silhouette × ~1.02 with thin film + pinched ends (not a loose tub)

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
LABEL_PNG = os.path.join(TEX_DIR, "T_PryanikLabel.png")
GLAZE_PNG = os.path.join(TEX_DIR, "T_PryanikGlaze.png")
GLAZE_N_PNG = os.path.join(TEX_DIR, "T_PryanikGlaze_N.png")
QA_DIR = "/cursor/stores/self/media"
FONT = "/usr/share/fonts/truetype/noto/NotoSerifDisplay-Bold.ttf"
if not os.path.isfile(FONT):
    FONT = "/usr/share/fonts/truetype/noto/NotoSerifDisplay-Regular.ttf"

SIZE_X = 0.140
SIZE_Y = 0.070
HEIGHT = 0.014
ATLAS = 1024


def ensure_dirs():
    os.makedirs(TEX_DIR, exist_ok=True)
    os.makedirs(os.path.dirname(BLEND_OUT), exist_ok=True)
    os.makedirs(os.path.join(REPO, "Assets/Art/Shared/Models"), exist_ok=True)
    os.makedirs(QA_DIR, exist_ok=True)


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def _bottom_on_z0(obj: bpy.types.Object):
    zs = [v.co.z for v in obj.data.vertices]
    zmin = min(zs)
    for v in obj.data.vertices:
        v.co.z -= zmin


def _bounds(obj: bpy.types.Object):
    corners = [obj.matrix_world @ Vector(c) for c in obj.bound_box]
    xs = [c.x for c in corners]
    ys = [c.y for c in corners]
    zs = [c.z for c in corners]
    return (
        max(xs) - min(xs),
        max(ys) - min(ys),
        max(zs) - min(zs),
    )


def make_label_texture(path: str, size: int = 1024):
    """Full readable «Тульский пряник» with safe margins (no edge clipping)."""
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete()

    bpy.ops.mesh.primitive_plane_add(size=1.0, location=(0, 0, 0))
    card = bpy.context.active_object
    card.scale = (1.0, 0.58, 1.0)
    bpy.ops.object.transform_apply(scale=True)

    mat_card = bpy.data.materials.new("LabelCardMat")
    mat_card.use_nodes = True
    nodes = mat_card.node_tree.nodes
    links = mat_card.node_tree.links
    nodes.clear()
    out = nodes.new("ShaderNodeOutputMaterial")
    bsdf = nodes.new("ShaderNodeBsdfPrincipled")
    # Warm paper cream — classic Tula packaging card
    bsdf.inputs["Base Color"].default_value = (0.96, 0.91, 0.82, 1.0)
    bsdf.inputs["Roughness"].default_value = 0.88
    links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    card.data.materials.append(mat_card)

    def ink_mat(name, rgb):
        m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
        m.use_nodes = True
        n = m.node_tree.nodes
        n.clear()
        o = n.new("ShaderNodeOutputMaterial")
        p = n.new("ShaderNodeBsdfPrincipled")
        p.inputs["Base Color"].default_value = (*rgb, 1.0)
        p.inputs["Roughness"].default_value = 0.45
        m.node_tree.links.new(p.outputs["BSDF"], o.inputs["Surface"])
        return m

    g = ink_mat("LabelGold", (0.52, 0.08, 0.07))

    def bar(name, loc, scale):
        bpy.ops.mesh.primitive_cube_add(size=1.0, location=loc)
        b = bpy.context.active_object
        b.name = name
        b.scale = scale
        bpy.ops.object.transform_apply(scale=True)
        b.data.materials.append(g)

    # Inner frame with generous outer margin so UV clip never eats text
    bar("BorderT", (0, 0.175, 0.002), (0.72, 0.007, 0.003))
    bar("BorderB", (0, -0.175, 0.002), (0.72, 0.007, 0.003))
    bar("BorderL", (-0.36, 0, 0.002), (0.007, 0.35, 0.003))
    bar("BorderR", (0.36, 0, 0.002), (0.007, 0.35, 0.003))
    for i, loc in enumerate(
        [(-0.31, 0.13, 0.003), (0.31, 0.13, 0.003), (-0.31, -0.13, 0.003), (0.31, -0.13, 0.003)]
    ):
        bpy.ops.mesh.primitive_cube_add(size=0.035, location=loc)
        d = bpy.context.active_object
        d.name = f"Orn{i}"
        d.rotation_euler = (0, 0, math.radians(45))
        bpy.ops.object.transform_apply(rotation=True)
        d.data.materials.append(g)

    font = bpy.data.fonts.load(FONT) if os.path.isfile(FONT) else None

    def add_text(body, loc, size_v):
        bpy.ops.object.text_add(location=loc)
        t = bpy.context.active_object
        t.data.body = body
        t.data.align_x = "CENTER"
        t.data.align_y = "CENTER"
        t.data.size = size_v
        t.data.extrude = 0.001
        if font:
            t.data.font = font
        return t

    title = add_text("Тульский", (0, 0.045, 0.004), 0.125)
    sub = add_text("пряник", (0, -0.07, 0.004), 0.115)

    mat_ink = ink_mat("LabelInk", (0.28, 0.02, 0.02))
    for t in (title, sub):
        bpy.context.view_layer.objects.active = t
        bpy.ops.object.convert(target="MESH")
        bpy.context.active_object.data.materials.append(mat_ink)

    cam_data = bpy.data.cameras.new("LabelCam")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = 1.05  # tighter crop, still keeps margins
    cam = bpy.data.objects.new("LabelCam", cam_data)
    bpy.context.scene.collection.objects.link(cam)
    cam.location = (0, 0, 2)
    bpy.context.scene.camera = cam

    light_data = bpy.data.lights.new("LabelLight", type="AREA")
    light_data.energy = 55
    light_data.size = 3
    light = bpy.data.objects.new("LabelLight", light_data)
    bpy.context.scene.collection.objects.link(light)
    light.location = (0, 0, 1.5)

    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE_NEXT"
    scene.render.resolution_x = size
    scene.render.resolution_y = int(size * 0.58)
    scene.render.filepath = path
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.film_transparent = False
    world = bpy.data.worlds.new("LabelWorld")
    scene.world = world
    world.use_nodes = True
    wn = world.node_tree.nodes
    wn["Background"].inputs[0].default_value = (0.96, 0.91, 0.82, 1.0)
    bpy.ops.render.render(write_still=True)
    print(f"OK label {path}")


def make_glaze_assembly(name: str = "PryanikGlaze") -> bpy.types.Material:
    """Procedural dough + sugar glaze. Normal.Z drives top glaze vs brown sides."""
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    nodes = nt.nodes
    links = nt.links
    nodes.clear()

    out = nodes.new("ShaderNodeOutputMaterial")
    bsdf = nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Metallic"].default_value = 0.0

    texcoord = nodes.new("ShaderNodeTexCoord")
    mapping = nodes.new("ShaderNodeMapping")
    mapping.inputs["Scale"].default_value = (8.0, 12.0, 8.0)
    links.new(texcoord.outputs["Object"], mapping.inputs["Vector"])

    # Dough grain
    noise = nodes.new("ShaderNodeTexNoise")
    noise.inputs["Scale"].default_value = 7.0
    noise.inputs["Detail"].default_value = 8.0
    noise.inputs["Roughness"].default_value = 0.65
    links.new(mapping.outputs["Vector"], noise.inputs["Vector"])

    # Sugar crystal mottling on glaze
    sugar = nodes.new("ShaderNodeTexNoise")
    sugar.inputs["Scale"].default_value = 28.0
    sugar.inputs["Detail"].default_value = 4.0
    sugar.inputs["Roughness"].default_value = 0.5
    links.new(mapping.outputs["Vector"], sugar.inputs["Vector"])

    # Emboss ring hint (radial)
    sep = nodes.new("ShaderNodeSeparateXYZ")
    links.new(texcoord.outputs["Object"], sep.inputs["Vector"])
    len_xy = nodes.new("ShaderNodeVectorMath")
    len_xy.operation = "LENGTH"
    # Flatten Z for radial
    vec_xy = nodes.new("ShaderNodeCombineXYZ")
    links.new(sep.outputs["X"], vec_xy.inputs["X"])
    links.new(sep.outputs["Y"], vec_xy.inputs["Y"])
    vec_xy.inputs["Z"].default_value = 0.0
    links.new(vec_xy.outputs["Vector"], len_xy.inputs[0])

    # Facing: top vs sides via geometry normal
    geom = nodes.new("ShaderNodeNewGeometry")
    nsep = nodes.new("ShaderNodeSeparateXYZ")
    links.new(geom.outputs["Normal"], nsep.inputs["Vector"])
    top_fac = nodes.new("ShaderNodeMapRange")
    top_fac.inputs["From Min"].default_value = 0.35
    top_fac.inputs["From Max"].default_value = 0.92
    top_fac.inputs["To Min"].default_value = 0.0
    top_fac.inputs["To Max"].default_value = 1.0
    links.new(nsep.outputs["Z"], top_fac.inputs["Value"])

    # Keep a brown dough rim on the top face near edges
    rim = nodes.new("ShaderNodeMapRange")
    rim.inputs["From Min"].default_value = 0.028
    rim.inputs["From Max"].default_value = 0.068
    rim.inputs["To Min"].default_value = 1.0
    rim.inputs["To Max"].default_value = 0.0
    links.new(len_xy.outputs["Value"], rim.inputs["Value"])

    glaze_amt = nodes.new("ShaderNodeMath")
    glaze_amt.operation = "MULTIPLY"
    links.new(top_fac.outputs["Result"], glaze_amt.inputs[0])
    links.new(rim.outputs["Result"], glaze_amt.inputs[1])

    # Molded-frame darkening band on top
    frame = nodes.new("ShaderNodeMath")
    frame.operation = "MULTIPLY"
    band = nodes.new("ShaderNodeMath")
    # Soft band around 0.045–0.058
    band_a = nodes.new("ShaderNodeMapRange")
    band_a.inputs["From Min"].default_value = 0.042
    band_a.inputs["From Max"].default_value = 0.048
    band_a.inputs["To Min"].default_value = 0.0
    band_a.inputs["To Max"].default_value = 1.0
    links.new(len_xy.outputs["Value"], band_a.inputs["Value"])
    band_b = nodes.new("ShaderNodeMapRange")
    band_b.inputs["From Min"].default_value = 0.052
    band_b.inputs["From Max"].default_value = 0.058
    band_b.inputs["To Min"].default_value = 1.0
    band_b.inputs["To Max"].default_value = 0.0
    links.new(len_xy.outputs["Value"], band_b.inputs["Value"])
    links.new(band_a.outputs["Result"], band.inputs[0])
    links.new(band_b.outputs["Result"], band.inputs[1])
    links.new(band.outputs["Value"], frame.inputs[0])
    links.new(glaze_amt.outputs["Value"], frame.inputs[1])

    # Dough: rich gingerbread brown with grain
    dough_ramp = nodes.new("ShaderNodeValToRGB")
    dough_ramp.color_ramp.elements[0].position = 0.15
    dough_ramp.color_ramp.elements[0].color = (0.12, 0.05, 0.02, 1.0)
    dough_ramp.color_ramp.elements[1].position = 0.8
    dough_ramp.color_ramp.elements[1].color = (0.48, 0.26, 0.10, 1.0)
    mid = dough_ramp.color_ramp.elements.new(0.45)
    mid.color = (0.32, 0.16, 0.06, 1.0)
    links.new(noise.outputs["Fac"], dough_ramp.inputs["Fac"])

    # Glaze: ivory sugar with brown show-through (never flat plastic white)
    glaze_base = nodes.new("ShaderNodeMix")
    glaze_base.data_type = "RGBA"
    glaze_base.inputs["A"].default_value = (0.78, 0.62, 0.42, 1.0)  # warm undertone
    glaze_base.inputs["B"].default_value = (0.94, 0.89, 0.78, 1.0)
    links.new(noise.outputs["Fac"], glaze_base.inputs["Factor"])

    glaze_sugar = nodes.new("ShaderNodeMix")
    glaze_sugar.data_type = "RGBA"
    glaze_sugar.inputs["B"].default_value = (0.99, 0.96, 0.90, 1.0)
    links.new(sugar.outputs["Fac"], glaze_sugar.inputs["Factor"])
    links.new(glaze_base.outputs["Result"], glaze_sugar.inputs["A"])

    # Darken molded frame into glaze
    glaze_framed = nodes.new("ShaderNodeMix")
    glaze_framed.data_type = "RGBA"
    glaze_framed.inputs["B"].default_value = (0.55, 0.38, 0.22, 1.0)
    links.new(frame.outputs["Value"], glaze_framed.inputs["Factor"])
    links.new(glaze_sugar.outputs["Result"], glaze_framed.inputs["A"])

    mix = nodes.new("ShaderNodeMix")
    mix.data_type = "RGBA"
    links.new(glaze_amt.outputs["Value"], mix.inputs["Factor"])
    links.new(dough_ramp.outputs["Color"], mix.inputs["A"])
    links.new(glaze_framed.outputs["Result"], mix.inputs["B"])

    links.new(mix.outputs["Result"], bsdf.inputs["Base Color"])

    # Roughness: dough matte, glaze slightly smoother but not plastic-shiny
    rough = nodes.new("ShaderNodeMapRange")
    rough.inputs["From Min"].default_value = 0.0
    rough.inputs["From Max"].default_value = 1.0
    rough.inputs["To Min"].default_value = 0.78
    rough.inputs["To Max"].default_value = 0.42
    links.new(glaze_amt.outputs["Value"], rough.inputs["Value"])
    links.new(rough.outputs["Result"], bsdf.inputs["Roughness"])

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
    # Warm-clear film (avoids milky plastic brick under flat lighting)
    bsdf.inputs["Base Color"].default_value = (0.95, 0.92, 0.86, 1.0)
    bsdf.inputs["Roughness"].default_value = 0.12
    bsdf.inputs["Metallic"].default_value = 0.0
    if "Alpha" in bsdf.inputs:
        bsdf.inputs["Alpha"].default_value = 0.08
    if "Transmission Weight" in bsdf.inputs:
        bsdf.inputs["Transmission Weight"].default_value = 0.95
    elif "Transmission" in bsdf.inputs:
        bsdf.inputs["Transmission"].default_value = 0.95
    if "IOR" in bsdf.inputs:
        bsdf.inputs["IOR"].default_value = 1.42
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
    tex.extension = "CLIP"
    bsdf.inputs["Roughness"].default_value = 0.78
    links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    return mat


def build_cookie_mesh(name: str) -> bpy.types.Object:
    """Soft pillow-like bakery slab — rounded corners, slight dome, not a brick."""
    bpy.ops.mesh.primitive_cube_add(size=1.0, location=(0, 0, 0))
    obj = bpy.context.active_object
    obj.name = name
    obj.scale = (SIZE_X, SIZE_Y, HEIGHT)
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

    # Heavy corner roundness via bevel before subdiv
    bevel = obj.modifiers.new("Bevel", "BEVEL")
    bevel.width = 0.011
    bevel.segments = 5
    bevel.limit_method = "ANGLE"
    bevel.angle_limit = math.radians(20)
    bevel.affect = "EDGES"
    bpy.ops.object.modifier_apply(modifier=bevel.name)

    sub = obj.modifiers.new("Subsurf", "SUBSURF")
    sub.levels = 2
    sub.render_levels = 2
    bpy.ops.object.modifier_apply(modifier=sub.name)

    mesh = obj.data
    for v in mesh.vertices:
        nx = v.co.x / (SIZE_X * 0.5)
        ny = v.co.y / (SIZE_Y * 0.5)
        # Soften silhouette — less square, slight organic wobble
        corner = min(1.0, (abs(nx) ** 1.6) * (abs(ny) ** 1.6))
        v.co.x *= 1.0 - 0.07 * corner
        v.co.y *= 1.0 - 0.07 * corner
        ang = math.atan2(v.co.y, v.co.x)
        wobble = 1.0 + 0.018 * math.sin(ang * 2.0) + 0.01 * math.cos(ang * 5.0)
        v.co.x *= wobble
        v.co.y *= wobble
        # Gentle bakery dome on top (not a hard bevel brick)
        if v.co.z > HEIGHT * 0.2:
            r2 = min(1.0, nx * nx * 0.55 + ny * ny * 0.9)
            dome = (1.0 - r2) * HEIGHT * 0.28
            v.co.z += dome
            # Slight top edge soft roll-off
            v.co.z *= 0.97 + 0.03 * (1.0 - r2)

    # Micro emboss ring (classic molded gingerbread hint)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.mesh.normals_make_consistent(inside=False)
    bpy.ops.object.mode_set(mode="OBJECT")

    for v in mesh.vertices:
        nx = v.co.x / (SIZE_X * 0.5)
        ny = v.co.y / (SIZE_Y * 0.5)
        r = math.sqrt(nx * nx * 0.55 + ny * ny)
        if v.co.z > HEIGHT * 0.55 and 0.55 < r < 0.78:
            v.co.z += 0.00045

    bpy.ops.object.shade_smooth()
    # Cube project → stable atlas, less shredded tops than smart UV
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.cube_project(cube_size=0.16, correct_aspect=True, clip_to_bounds=False, scale_to_bounds=True)
    bpy.ops.object.mode_set(mode="OBJECT")
    _bottom_on_z0(obj)
    return obj


def build_tight_wrapper(cookie: bpy.types.Object, name: str) -> bpy.types.Object:
    """Thin flow-wrap hugging the cookie with candy-style pinched ends."""
    wrap = cookie.copy()
    wrap.data = cookie.data.copy()
    wrap.name = name
    bpy.context.scene.collection.objects.link(wrap)

    # Barely larger than cookie — film, not a tub
    wrap.scale = (1.012, 1.015, 1.025)
    bpy.ops.object.select_all(action="DESELECT")
    wrap.select_set(True)
    bpy.context.view_layer.objects.active = wrap
    bpy.ops.object.transform_apply(scale=True)

    # Extra density for soft pinch deformation
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.mesh.subdivide(number_cuts=1)
    bpy.ops.object.mode_set(mode="OBJECT")

    solid = wrap.modifiers.new("Solidify", "SOLIDIFY")
    solid.thickness = 0.00012
    solid.offset = 1.0
    bpy.ops.object.modifier_apply(modifier=solid.name)

    xs = [v.co.x for v in wrap.data.vertices]
    xmax = max(abs(min(xs)), abs(max(xs)))
    zmax = max(v.co.z for v in wrap.data.vertices)
    mid_z = zmax * 0.48
    for v in wrap.data.vertices:
        # Flow-wrap seal: pinch Y/Z near long ends only (no X inflate → no tub gap)
        t = max(0.0, (abs(v.co.x) - xmax * 0.82) / max(1e-6, xmax * 0.18))
        t = t * t
        if t > 0:
            v.co.y *= 1.0 - 0.38 * t
            v.co.z = mid_z + (v.co.z - mid_z) * (1.0 - 0.5 * t)

    bpy.ops.object.shade_smooth()
    _bottom_on_z0(wrap)
    return wrap


def build_label_plane(cookie: bpy.types.Object) -> bpy.types.Object:
    top_z = max(v.co.z for v in cookie.data.vertices)
    # Label stays well inside top face so text never clips at wrap edges
    w = SIZE_X * 0.62
    h = SIZE_Y * 0.46
    bpy.ops.mesh.primitive_plane_add(size=1.0, location=(0, 0, top_z + 0.00035))
    obj = bpy.context.active_object
    obj.name = "PryanikLabel"
    obj.scale = (w, h, 1.0)
    bpy.ops.object.transform_apply(location=True, scale=True)

    # Full 0–1 UV — entire «Тульский пряник» readable
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.reset()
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
    scene.cycles.samples = 16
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


def setup_qa_lights():
    for name, loc, energy in (
        ("Key", (0.25, -0.35, 0.45), 40),
        ("Fill", (-0.3, 0.2, 0.3), 18),
        ("Rim", (0.0, 0.4, 0.25), 12),
    ):
        ld = bpy.data.lights.new(name, type="AREA")
        ld.energy = energy
        ld.size = 0.4
        o = bpy.data.objects.new(name, ld)
        bpy.context.scene.collection.objects.link(o)
        o.location = loc


def render_qa(path, objects, camera_loc, ortho_scale, look_at=(0, 0, 0.008)):
    for o in bpy.data.objects:
        hide = o.type == "MESH" and o.name not in objects
        o.hide_set(hide)
        o.hide_render = hide

    cam_data = bpy.data.cameras.new("QACam")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = ortho_scale
    cam = bpy.data.objects.new("QACam", cam_data)
    bpy.context.scene.collection.objects.link(cam)
    cam.location = camera_loc
    direction = Vector(look_at) - Vector(camera_loc)
    cam.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
    bpy.context.scene.camera = cam

    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 24
    scene.render.resolution_x = 1024
    scene.render.resolution_y = 768
    scene.render.filepath = path
    scene.render.image_settings.file_format = "PNG"
    scene.render.film_transparent = False
    if scene.world is None:
        scene.world = bpy.data.worlds.new("QAWorld")
    scene.world.use_nodes = True
    scene.world.node_tree.nodes["Background"].inputs[0].default_value = (0.55, 0.55, 0.55, 1.0)
    bpy.ops.render.render(write_still=True)
    print(f"OK QA {path}")
    bpy.data.objects.remove(cam, do_unlink=True)
    bpy.data.cameras.remove(cam_data)


def main():
    ensure_dirs()
    clear_scene()
    make_label_texture(LABEL_PNG, size=1024)
    clear_scene()

    glaze_asm = make_glaze_assembly("PryanikGlaze")
    cookie = build_cookie_mesh("Pryanik")
    cookie.data.materials.append(glaze_asm)
    bake_object(cookie, glaze_asm, "BakePryanikAlbedo", GLAZE_PNG, "DIFFUSE")
    # Keep normal map file if present from earlier builds; optional bake
    try:
        bake_object(cookie, glaze_asm, "BakePryanikNormal", GLAZE_N_PNG, "NORMAL")
    except Exception as exc:
        print(f"WARN normal bake skipped: {exc}")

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
    bsdf.inputs["Roughness"].default_value = 0.45
    links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    cookie.data.materials[0] = mat_glaze

    wrapped_cookie = cookie.copy()
    wrapped_cookie.data = cookie.data.copy()
    wrapped_cookie.name = "PryanikInWrap"
    bpy.context.scene.collection.objects.link(wrapped_cookie)
    # Cookie fills wrap — no air gap that reads as a plastic case
    wrapped_cookie.scale = (1.0, 1.0, 0.99)
    bpy.ops.object.select_all(action="DESELECT")
    wrapped_cookie.select_set(True)
    bpy.context.view_layer.objects.active = wrapped_cookie
    bpy.ops.object.transform_apply(scale=True)
    for v in wrapped_cookie.data.vertices:
        v.co.z += 0.0004

    cellophane = make_cellophane_material()
    wrapper = build_tight_wrapper(cookie, "PryanikWrapper")
    wrapper.data.materials.clear()
    wrapper.data.materials.append(cellophane)

    label_img = bpy.data.images.load(LABEL_PNG)
    label_img.name = "T_PryanikLabel"
    label_mat = make_label_material(label_img)
    label = build_label_plane(wrapped_cookie)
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

    for name in ("Pryanik", "PryanikInWrap", "PryanikWrapper", "PryanikLabel"):
        sx, sy, sz = _bounds(bpy.data.objects[name])
        print(name, "size", round(sx, 4), round(sy, 4), round(sz, 4))

    # Self-QA beauty renders (Cycles) — prove food silhouette + readable label
    setup_qa_lights()
    render_qa(
        os.path.join(QA_DIR, "pryanik-blender-unwrapped-rect.png"),
        ["Pryanik"],
        (0.18, -0.22, 0.16),
        0.22,
    )
    render_qa(
        os.path.join(QA_DIR, "pryanik-blender-wrapped-rect.png"),
        ["PryanikInWrap", "PryanikWrapper", "PryanikLabel"],
        (0.18, -0.22, 0.16),
        0.22,
    )
    render_qa(
        os.path.join(QA_DIR, "pryanik-qa-label-top.png"),
        ["PryanikInWrap", "PryanikWrapper", "PryanikLabel"],
        (0.0, 0.0, 0.28),
        0.18,
        look_at=(0, 0, 0.01),
    )
    print("DONE")


if __name__ == "__main__":
    main()

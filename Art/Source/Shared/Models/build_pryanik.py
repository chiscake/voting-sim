"""Build Тульский пряник (rectangular pillow) + tight flow-wrap for voting-sim.

Cookie: superellipsoid pillow 0.140 x 0.070 x 0.018 m, bottom on z = 0.
Wrap: cookie offset along its normals (constant gap) with short crimped tails;
every wrapper vertex is pushed outside the cookie, then the fit is verified.
Albedo: dark gingerbread dough with irregular marbled powdered-sugar patches
(see Art/Source/Shared/Models reference: Tula pryanik photo).

Run: blender -b -P Art/Source/Shared/Models/build_pryanik.py
"""

from __future__ import annotations

import math
import os
import struct
import zlib

import bmesh
import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

REPO = os.path.abspath(
    os.path.join(os.path.dirname(__file__), "..", "..", "..", "..")
)
BLEND_OUT = os.path.join(REPO, "Art/Source/Shared/Models/Pryanik.blend")
TEX_DIR = os.path.join(REPO, "Assets/Art/Shared/Textures")
LABEL_PNG = os.path.join(TEX_DIR, "T_PryanikLabel.png")
GLAZE_PNG = os.path.join(TEX_DIR, "T_PryanikGlaze.png")
QA_DIR = os.environ.get("PRYANIK_QA_DIR", "/cursor/stores/self/media")
FONT = "/usr/share/fonts/truetype/noto/NotoSerifDisplay-Bold.ttf"
if not os.path.isfile(FONT):
    FONT = "/usr/share/fonts/truetype/noto/NotoSerifDisplay-Regular.ttf"

SIZE_X = 0.140
SIZE_Y = 0.070
HEIGHT = 0.018
TEX_W, TEX_H = 1024, 512

PILLOW_N = 3.4  # footprint squareness (2 = ellipse)
PILLOW_M = 3.0  # profile roundness (2 = ellipse)
WRAP_GAP = 0.0007
WRAP_TAIL = 0.008
MIN_CLEARANCE = 0.0003
UV_MARGIN = 0.0095  # atlas border that holds the unfolded rim/side of the pillow
UV_SPAN_X = SIZE_X + 2 * UV_MARGIN
UV_SPAN_Y = SIZE_Y + 2 * UV_MARGIN


def ensure_dirs():
    os.makedirs(TEX_DIR, exist_ok=True)
    os.makedirs(os.path.dirname(BLEND_OUT), exist_ok=True)
    os.makedirs(os.path.join(REPO, "Assets/Art/Shared/Models"), exist_ok=True)
    os.makedirs(QA_DIR, exist_ok=True)


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def _bounds(obj):
    corners = [obj.matrix_world @ Vector(c) for c in obj.bound_box]
    return tuple(
        max(c[i] for c in corners) - min(c[i] for c in corners) for i in range(3)
    )


def _srgb_to_linear(rgb):
    return tuple(((c / 255.0) / 12.92 if c / 255.0 <= 0.04045 else (((c / 255.0) + 0.055) / 1.055) ** 2.4) for c in rgb)


# --------------------------------------------------------------------- label


def make_label_texture(path: str, size: int = 1024):
    """«Тульский пряник» on a warm paper card, flat emission so colors are exact."""
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete()

    paper = _srgb_to_linear((243, 230, 200))
    ink = _srgb_to_linear((120, 26, 22))

    def emission_mat(name, rgb):
        m = bpy.data.materials.new(name)
        m.use_nodes = True
        n = m.node_tree.nodes
        n.clear()
        o = n.new("ShaderNodeOutputMaterial")
        e = n.new("ShaderNodeEmission")
        e.inputs["Color"].default_value = (*rgb, 1.0)
        e.inputs["Strength"].default_value = 1.0
        m.node_tree.links.new(e.outputs["Emission"], o.inputs["Surface"])
        return m

    mat_card = emission_mat("LabelCardMat", paper)
    mat_ink = emission_mat("LabelInk", ink)

    bpy.ops.mesh.primitive_plane_add(size=1.0, location=(0, 0, 0))
    card = bpy.context.active_object
    card.scale = (1.0, 0.58, 1.0)
    bpy.ops.object.transform_apply(scale=True)
    card.data.materials.append(mat_card)

    def bar(name, loc, scale):
        bpy.ops.mesh.primitive_cube_add(size=1.0, location=loc)
        b = bpy.context.active_object
        b.name = name
        b.scale = scale
        bpy.ops.object.transform_apply(scale=True)
        b.data.materials.append(mat_ink)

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
        d.data.materials.append(mat_ink)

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

    for t in (
        add_text("Тульский", (0, 0.045, 0.004), 0.125),
        add_text("пряник", (0, -0.07, 0.004), 0.115),
    ):
        bpy.context.view_layer.objects.active = t
        bpy.ops.object.convert(target="MESH")
        bpy.context.active_object.data.materials.append(mat_ink)

    cam_data = bpy.data.cameras.new("LabelCam")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = 0.80
    cam = bpy.data.objects.new("LabelCam", cam_data)
    bpy.context.scene.collection.objects.link(cam)
    cam.location = (0, 0, 2)
    bpy.context.scene.camera = cam

    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE_NEXT"
    scene.render.resolution_x = size
    scene.render.resolution_y = int(size * 0.58)
    scene.render.filepath = path
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.film_transparent = False
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.look = "None"
    world = bpy.data.worlds.new("LabelWorld")
    scene.world = world
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (*paper, 1.0)
    bpy.ops.render.render(write_still=True)
    print(f"OK label {path}")


# ----------------------------------------------------------------- albedo


def _write_png_rgb(path, rgb8):
    h, w, _ = rgb8.shape
    raw = b"".join(b"\x00" + rgb8[y].tobytes() for y in range(h))

    def chunk(tag, data):
        body = tag + data
        return struct.pack(">I", len(data)) + body + struct.pack(">I", zlib.crc32(body) & 0xFFFFFFFF)

    png = b"\x89PNG\r\n\x1a\n"
    png += chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 2, 0, 0, 0))
    png += chunk(b"IDAT", zlib.compress(raw, 9))
    png += chunk(b"IEND", b"")
    with open(path, "wb") as f:
        f.write(png)


def _fbm(rng, h, w, beta):
    """Tileable 1/f^beta noise, zero mean, unit std."""
    white = rng.standard_normal((h, w))
    fy = np.fft.fftfreq(h)[:, None]
    fx = np.fft.fftfreq(w)[None, :]
    f = np.sqrt(fx * fx + fy * fy)
    f[0, 0] = 1.0
    spec = np.fft.fft2(white) / f ** (beta / 2.0)
    spec[0, 0] = 0.0
    out = np.real(np.fft.ifft2(spec))
    return (out - out.mean()) / (out.std() + 1e-9)


def _smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def paint_glaze_texture(path: str):
    """Dark brown dough with irregular marbled powdered-sugar patches (no grain/lines)."""
    rng = np.random.default_rng(7)
    h, w = TEX_H, TEX_W

    blotch = _fbm(rng, h, w, 2.6)
    ragged = _fbm(rng, h, w, 1.5)
    fine = _fbm(rng, h, w, 0.6)
    crack = _fbm(rng, h, w, 2.0)

    yy, xx = np.mgrid[0:h, 0:w]
    px = ((xx + 0.5) / w - 0.5) * UV_SPAN_X / SIZE_X
    py = ((yy + 0.5) / h - 0.5) * UV_SPAN_Y / SIZE_Y
    rr = (np.abs(px * 2) ** PILLOW_N + np.abs(py * 2) ** PILLOW_N) ** (1.0 / PILLOW_N)
    rim = _smoothstep(0.78, 1.0, rr)

    field = blotch + 0.32 * ragged + 0.10 * fine - 0.8 * rim
    thr = np.percentile(field, 46)
    powder = _smoothstep(thr - 0.12, thr + 0.12, field)
    powder *= 0.80 + 0.20 * _smoothstep(-1.5, 1.5, fine)
    thin = _smoothstep(-0.2, 1.0, crack) * 0.18
    powder = np.clip(powder - thin * powder, 0.0, 1.0)

    dough_dark = np.array([44, 28, 24], dtype=np.float64)
    dough_mid = np.array([92, 60, 48], dtype=np.float64)
    tone = _smoothstep(-1.2, 1.4, _fbm(rng, h, w, 1.8) + 0.4 * fine)[..., None]
    dough = dough_dark * (1 - tone) + dough_mid * tone

    sugar_lo = np.array([205, 193, 180], dtype=np.float64)
    sugar_hi = np.array([238, 231, 222], dtype=np.float64)
    s = _smoothstep(-1.4, 1.6, fine)[..., None]
    sugar = sugar_lo * (1 - s) + sugar_hi * s

    a = powder[..., None]
    img = dough * (1 - a) + sugar * a
    # dry speckle: tiny dark pits inside powder, tiny bright grains in dough
    grain = _fbm(rng, h, w, 0.0)[..., None]
    img += grain * (3.0 + 4.0 * a)
    _write_png_rgb(path, np.clip(img, 0, 255).astype(np.uint8))
    print(f"OK glaze {path} powder_cover={float((powder > 0.5).mean()):.2f}")


# ------------------------------------------------------------------- meshes


def build_cookie_mesh(name: str) -> bpy.types.Object:
    """Superellipsoid pillow from a subdivided cube: no poles, no seams, closed."""
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=2.0)
    bmesh.ops.subdivide_edges(bm, edges=bm.edges[:], cuts=36, use_grid_fill=True)

    a, b, hh = SIZE_X / 2, SIZE_Y / 2, HEIGHT / 2
    n, m = PILLOW_N, PILLOW_M
    for v in bm.verts:
        cx, cy, cz = v.co
        rho = (abs(cx) ** n + abs(cy) ** n) ** (1.0 / n)
        s = (rho ** m + abs(cz) ** m) ** (-1.0 / m)
        v.co = Vector((a * cx * s, b * cy * s, hh * cz * s))

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)

    zmin = min(v.co.z for v in bm.verts)
    uv = bm.loops.layers.uv.verify()
    for f in bm.faces:
        for loop in f.loops:
            co = loop.vert.co
            z = co.z - zmin
            # Unfold the rim: slide outward by the distance travelled down the side,
            # so vertical walls sample the atlas margin instead of smearing the top.
            d = (HEIGHT - z) if z >= HEIGHT * 0.5 else z
            gx = math.copysign(abs(co.x / a) ** (n - 1), co.x)
            gy = math.copysign(abs(co.y / b) ** (n - 1), co.y)
            gl = math.hypot(gx, gy) or 1.0
            ux = co.x + gx / gl * d
            uy = co.y + gy / gl * d
            loop[uv].uv = (
                min(0.999, max(0.001, ux / UV_SPAN_X + 0.5)),
                min(0.999, max(0.001, uy / UV_SPAN_Y + 0.5)),
            )

    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    for p in mesh.polygons:
        p.use_smooth = True
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    zmin = min(v.co.z for v in mesh.vertices)
    for v in mesh.vertices:
        v.co.z -= zmin
    mesh.update()
    return obj


def _bvh(obj):
    return BVHTree.FromObject(obj, bpy.context.evaluated_depsgraph_get())


def build_tight_wrapper(cookie, name: str) -> bpy.types.Object:
    """Film = cookie offset along vertex normals + crimped tails, forced outside cookie."""
    mesh = cookie.data.copy()
    mesh.name = name
    # Mesh.copy() keeps the cookie's material slots; clear them so faces never keep glaze.
    mesh.materials.clear()
    wrap = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(wrap)

    normals = [v.normal.copy() for v in mesh.vertices]
    xs = [abs(v.co.x) for v in mesh.vertices]
    xmax = max(xs)
    zs = [v.co.z for v in mesh.vertices]
    mid_z = (min(zs) + max(zs)) * 0.5

    for v, nrm in zip(mesh.vertices, normals):
        v.co += nrm * WRAP_GAP
        t = max(0.0, (abs(v.co.x) - xmax * 0.80) / (xmax * 0.20))
        t2 = t * t
        if t2 > 0.0:
            sgn = 1.0 if v.co.x > 0 else -1.0
            v.co.x += sgn * WRAP_TAIL * t2
            v.co.z = mid_z + (v.co.z - mid_z) * (1.0 - 0.45 * t2)
            v.co.z += 0.00035 * math.sin(v.co.y * 520.0) * t2

    mesh.update()

    # Hard guarantee: no wrapper vertex inside (or touching) the cookie surface.
    tree = _bvh(cookie)
    fixed = 0
    for v in mesh.vertices:
        loc, nrm, _idx, dist = tree.find_nearest(v.co)
        if loc is None:
            continue
        signed = (v.co - loc).dot(nrm)
        if signed < MIN_CLEARANCE:
            v.co = loc + nrm * MIN_CLEARANCE
            fixed += 1
    mesh.update()
    print(f"wrapper vertices pushed out of cookie: {fixed}")
    return wrap


def verify_fit(cookie, wrap):
    wtree = _bvh(wrap)
    ctree = _bvh(cookie)
    inside_bad = 0
    min_margin = 1e9
    for v in cookie.data.vertices:
        loc, nrm, _i, _d = wtree.find_nearest(v.co)
        margin = -(v.co - loc).dot(nrm)
        min_margin = min(min_margin, margin)
        if margin <= 0.0:
            inside_bad += 1
    poke = 0
    min_clear = 1e9
    for v in wrap.data.vertices:
        loc, nrm, _i, _d = ctree.find_nearest(v.co)
        c = (v.co - loc).dot(nrm)
        min_clear = min(min_clear, c)
        if c < 0.0:
            poke += 1
    print(
        f"FIT cookie_verts_outside_wrap={inside_bad} min_margin_mm={min_margin*1000:.3f} "
        f"wrap_verts_inside_cookie={poke} min_clear_mm={min_clear*1000:.3f}"
    )
    if inside_bad or poke:
        raise SystemExit("FIT FAILED: cookie pokes through wrapper")


def build_label_plane(wrap, w, h) -> bpy.types.Object:
    """Label grid draped on the wrapper top (ray-cast), UV 0-1 over the whole card."""
    nx, ny = 32, 12
    bm = bmesh.new()
    verts = {}
    tree = _bvh(wrap)
    for j in range(ny + 1):
        for i in range(nx + 1):
            x = (i / nx - 0.5) * w
            y = (j / ny - 0.5) * h
            hit, _n, _idx, _d = tree.ray_cast(Vector((x, y, 0.2)), Vector((0, 0, -1)))
            if hit is None:
                raise SystemExit("label ray missed wrapper")
            verts[(i, j)] = bm.verts.new((x, y, hit.z + 0.00025))
    uv = bm.loops.layers.uv.verify()
    for j in range(ny):
        for i in range(nx):
            f = bm.faces.new(
                (verts[(i, j)], verts[(i + 1, j)], verts[(i + 1, j + 1)], verts[(i, j + 1)])
            )
            for loop in f.loops:
                co = loop.vert.co
                loop[uv].uv = (co.x / w + 0.5, co.y / h + 0.5)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new("PryanikLabel")
    bm.to_mesh(mesh)
    bm.free()
    for p in mesh.polygons:
        p.use_smooth = True
    obj = bpy.data.objects.new("PryanikLabel", mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj


# ---------------------------------------------------------------- materials


def make_glaze_material(image):
    mat = bpy.data.materials.new("M_PryanikGlaze")
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    links = mat.node_tree.links
    nodes.clear()
    out = nodes.new("ShaderNodeOutputMaterial")
    bsdf = nodes.new("ShaderNodeBsdfPrincipled")
    tex = nodes.new("ShaderNodeTexImage")
    tex.image = image
    tex.extension = "EXTEND"
    bsdf.inputs["Roughness"].default_value = 0.82
    links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    return mat


def make_cellophane_material():
    mat = bpy.data.materials.new("M_PryanikCellophane")
    mat.use_nodes = True
    mat.use_backface_culling = False
    nodes = mat.node_tree.nodes
    links = mat.node_tree.links
    nodes.clear()
    out = nodes.new("ShaderNodeOutputMaterial")
    bsdf = nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Base Color"].default_value = (0.95, 0.93, 0.88, 1.0)
    bsdf.inputs["Roughness"].default_value = 0.10
    bsdf.inputs["Alpha"].default_value = 0.14
    links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    return mat


def make_label_material(image):
    mat = bpy.data.materials.new("M_PryanikLabel")
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    links = mat.node_tree.links
    nodes.clear()
    out = nodes.new("ShaderNodeOutputMaterial")
    bsdf = nodes.new("ShaderNodeBsdfPrincipled")
    tex = nodes.new("ShaderNodeTexImage")
    tex.image = image
    tex.extension = "CLIP"
    bsdf.inputs["Roughness"].default_value = 0.7
    links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    return mat


# ------------------------------------------------------------------- export


def export_fbx(object_names, rel_path):
    bpy.ops.object.select_all(action="DESELECT")
    for name in object_names:
        obj = bpy.data.objects[name]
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
        mesh_smooth_type="OFF",
    )
    print(f"OK FBX {out} {object_names}")


def setup_qa_lights():
    for name, loc, energy in (
        ("Key", (0.25, -0.35, 0.45), 5),
        ("Fill", (-0.3, 0.2, 0.3), 2.5),
        ("Rim", (0.0, 0.4, 0.25), 1.5),
    ):
        ld = bpy.data.lights.new(name, type="AREA")
        ld.energy = energy
        ld.size = 0.4
        o = bpy.data.objects.new(name, ld)
        bpy.context.scene.collection.objects.link(o)
        o.location = loc


def render_qa(path, objects, camera_loc, ortho_scale, look_at=(0, 0, 0.01)):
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
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.look = "None"
    scene.render.resolution_x = 1024
    scene.render.resolution_y = 768
    scene.render.filepath = path
    scene.render.image_settings.file_format = "PNG"
    scene.render.film_transparent = False
    if scene.world is None:
        scene.world = bpy.data.worlds.new("QAWorld")
    scene.world.use_nodes = True
    scene.world.node_tree.nodes["Background"].inputs[0].default_value = (0.25, 0.25, 0.25, 1.0)
    bpy.ops.render.render(write_still=True)
    print(f"OK QA {path}")
    bpy.data.objects.remove(cam, do_unlink=True)
    bpy.data.cameras.remove(cam_data)


def main():
    ensure_dirs()
    clear_scene()
    make_label_texture(LABEL_PNG, size=1024)
    clear_scene()

    paint_glaze_texture(GLAZE_PNG)
    albedo = bpy.data.images.load(GLAZE_PNG)
    albedo.name = "T_PryanikGlaze"
    mat_glaze = make_glaze_material(albedo)

    cookie = build_cookie_mesh("Pryanik")
    cookie.data.materials.append(mat_glaze)

    in_wrap = cookie.copy()
    in_wrap.data = cookie.data.copy()
    in_wrap.name = "PryanikInWrap"
    bpy.context.scene.collection.objects.link(in_wrap)

    wrapper = build_tight_wrapper(cookie, "PryanikWrapper")
    wrapper.data.materials.clear()
    wrapper.data.materials.append(make_cellophane_material())
    bpy.context.view_layer.update()
    verify_fit(cookie, wrapper)

    label_img = bpy.data.images.load(LABEL_PNG)
    label_img.name = "T_PryanikLabel"
    label = build_label_plane(wrapper, 0.084, 0.084 / 1.724)
    label.data.materials.append(make_label_material(label_img))

    # Wrapped group: wrapper bottom rests on z = 0
    drop = -min(v.co.z for v in wrapper.data.vertices)
    for obj in (in_wrap, wrapper, label):
        for v in obj.data.vertices:
            v.co.z += drop
        obj.data.update()

    col_u = bpy.data.collections.new("Unwrapped")
    col_w = bpy.data.collections.new("Wrapped")
    bpy.context.scene.collection.children.link(col_u)
    bpy.context.scene.collection.children.link(col_w)
    for o, col in ((cookie, col_u), (in_wrap, col_w), (wrapper, col_w), (label, col_w)):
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
        print("SIZE", name, round(sx, 4), round(sy, 4), round(sz, 4))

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
    render_qa(
        os.path.join(QA_DIR, "pryanik-blender-top-unwrapped.png"),
        ["Pryanik"],
        (0.0, 0.0, 0.28),
        0.18,
        look_at=(0, 0, 0.01),
    )
    print("DONE")


if __name__ == "__main__":
    main()

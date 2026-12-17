"""Build openable passport — book volume, rounded covers, two-page open spread.

Textures:
  T_PassportCover.png — front+back spread (white fringe cleaned to navy).
  T_PassportInnerPage.png — portrait two-page stack (top=PageLeft, bottom=PageRight).

Hierarchy:
  Passport
    CoverBack     # thin rounded cover
    PageBlock     # thicker page stack (dominates closed thickness)
    PageRight     # hierarchy stub (hidden)
    CoverFront    # hinge (Unity local Z ≈ -180°); navy spine edge meets CoverBack
      PageLeft    # hierarchy stub (hidden); print on CoverFront inner
  # No separate Spine mesh — a glued-on bar/tube looked wrong open and closed.
"""

from __future__ import annotations

import math
import os

import bpy
import bmesh
from mathutils import Vector

REPO = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", "..", ".."))
BLEND_OUT = os.path.join(REPO, "Art/Source/Shared/Models/Passport.blend")
FBX_OUT = os.path.join(REPO, "Assets/Art/Shared/Models/Passport.fbx")
TEX_COVER = os.path.join(REPO, "Assets/Art/Shared/Textures/T_PassportCover.png")
TEX_INNER = os.path.join(REPO, "Assets/Art/Shared/Textures/T_PassportInnerPage.png")

# Portrait cover matching cover-art aspect
# Real biometric passport ≈ 3–5 mm closed; covers thin, pages dominate thickness.
W = 0.088
H = 0.125
COVER_T = 0.00045         # thin cover boards (~0.45 mm)
PAGE_STACK_T = 0.0040     # page block dominates closed thickness (~4.0 mm)
PAGE_T = 0.00025
PAGE_INSET = 0.00035      # outer margin
PAGE_SPINE_GAP = 0.00015  # keep pages tight to the binding (no gutter “float”)
CORNER_R = 0.0045         # rounded corners (~passport)
PAGE_W = W - PAGE_INSET - PAGE_SPINE_GAP
PAGE_H = H - PAGE_INSET * 2

# Cover art UV inset so rounded mesh never samples fringe outside art
COVER_V0, COVER_V1 = 0.06, 0.94
COVER_BACK_U0, COVER_BACK_U1 = 0.06, 0.46
COVER_FRONT_U0, COVER_FRONT_U1 = 0.54, 0.94


def clear_scene():
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete(use_global=False)
    for block in (bpy.data.meshes, bpy.data.materials, bpy.data.images):
        for b in list(block):
            block.remove(b)


def make_image_mat(name, path, roughness, metallic):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    for n in list(nt.nodes):
        nt.nodes.remove(n)
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    tex = nt.nodes.new("ShaderNodeTexImage")
    img = bpy.data.images.load(path, check_existing=True)
    img.colorspace_settings.name = "sRGB"
    img.reload()
    tex.image = img
    tex.extension = "CLIP"
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = metallic
    if "Specular IOR Level" in bsdf.inputs:
        bsdf.inputs["Specular IOR Level"].default_value = 0.12
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    return mat


def make_flat_mat(name, color, roughness=0.7):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    for n in list(nt.nodes):
        nt.nodes.remove(n)
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Base Color"].default_value = (*color, 1.0)
    bsdf.inputs["Roughness"].default_value = roughness
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    return mat


def new_empty(name):
    empty = bpy.data.objects.new(name, None)
    empty.empty_display_type = "PLAIN_AXES"
    empty.empty_display_size = 0.01
    bpy.context.scene.collection.objects.link(empty)
    return empty


def rounded_slab(name, sx, sy, sz, radius, segs=5):
    """Rounded-rect box, origin at spine: X[0,sx], Y[-sy/2,sy/2], Z[-sz/2,sz/2]."""
    mesh = bpy.data.meshes.new(name + "_Mesh")
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)

    bm = bmesh.new()
    r = min(radius, sx * 0.45, sy * 0.45)
    # Build 2D rounded rect profile in XY, extrude Z
    pts = []
    # order CCW around outline starting at spine bottom
    corners = [
        (r, -sy / 2 + r, math.pi, math.pi * 1.5),           # bottom-left (near spine)
        (sx - r, -sy / 2 + r, math.pi * 1.5, math.pi * 2), # bottom-right
        (sx - r, sy / 2 - r, 0.0, math.pi * 0.5),          # top-right
        (r, sy / 2 - r, math.pi * 0.5, math.pi),           # top-left
    ]
    for cx, cy, a0, a1 in corners:
        for i in range(segs + 1):
            t = i / segs
            a = a0 + (a1 - a0) * t
            pts.append((cx + r * math.cos(a), cy + r * math.sin(a)))

    # Remove duplicate seam verts
    clean = [pts[0]]
    for p in pts[1:]:
        if (p[0] - clean[-1][0]) ** 2 + (p[1] - clean[-1][1]) ** 2 > 1e-12:
            clean.append(p)
    if (clean[0][0] - clean[-1][0]) ** 2 + (clean[0][1] - clean[-1][1]) ** 2 < 1e-12:
        clean.pop()

    bottom = []
    top = []
    z0, z1 = -sz / 2, sz / 2
    for x, y in clean:
        bottom.append(bm.verts.new((x, y, z0)))
        top.append(bm.verts.new((x, y, z1)))
    bm.verts.ensure_lookup_table()

    n = len(clean)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((bottom[i], bottom[j], top[j], top[i]))
    bm.faces.new(list(reversed(bottom)))
    bm.faces.new(top)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()
    return obj


def flat_slab(name, sx, sy, sz):
    mesh = bpy.data.meshes.new(name + "_Mesh")
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    for v in bm.verts:
        v.co.x = (v.co.x + 0.5) * sx
        v.co.y *= sy
        v.co.z *= sz
    bm.normal_update()
    bm.to_mesh(mesh)
    bm.free()
    return obj


def spine_fillet(name, length_y, radius, segs=10):
    """Half-cylinder along Y, bulge toward −X — wraps closed covers without a boxy bar."""
    mesh = bpy.data.meshes.new(name + "_Mesh")
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    bm = bmesh.new()
    y0, y1 = -length_y * 0.5, length_y * 0.5
    ring0, ring1 = [], []
    for i in range(segs + 1):
        # π/2 → 3π/2 goes through −X (outer spine)
        a = math.pi * 0.5 + math.pi * (i / segs)
        x = radius * math.cos(a)
        z = radius * math.sin(a)
        ring0.append(bm.verts.new((x, y0, z)))
        ring1.append(bm.verts.new((x, y1, z)))
    bm.verts.ensure_lookup_table()
    for i in range(segs):
        bm.faces.new((ring0[i], ring0[i + 1], ring1[i + 1], ring1[i]))
    # Cap open side toward +X (into the book) with a flat diametral face
    bm.faces.new((ring0[0], ring1[0], ring1[-1], ring0[-1]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()
    return obj


def set_mats(obj, mats):
    obj.data.materials.clear()
    for m in mats:
        obj.data.materials.append(m)


def paint(obj, printed_neg_z=False):
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    for f in bm.faces:
        n = f.normal
        if printed_neg_z:
            f.material_index = 0 if n.z < -0.5 else (1 if n.z > 0.5 else 2)
        else:
            f.material_index = 0 if n.z > 0.5 else (1 if n.z < -0.5 else 2)
    bm.to_mesh(obj.data)
    bm.free()


def _xy_bounds(bm, pred):
    xs, ys = [], []
    for f in bm.faces:
        if pred(f.normal):
            for v in f.verts:
                xs.append(v.co.x)
                ys.append(v.co.y)
    if not xs:
        return None
    return min(xs), max(xs), min(ys), max(ys)


def _map_uv(tx, ty, u0, u1, v0, v1, rotate90=False):
    """Map normalized page XY to UV. rotate90 → ornament runs vertical (BY passport)."""
    if rotate90:
        # 90° CCW: page height → texture U (folk band), page width → texture V
        return (u0 + ty * (u1 - u0), v1 - tx * (v1 - v0))
    return (u0 + tx * (u1 - u0), v0 + ty * (v1 - v0))


def project_uv_xy(obj, u0, u1, v0, v1, printed_neg_z=False, blank_uv=(0.25, 0.5),
                  rotate90=False):
    """Project printed face from object XY into given UV rect."""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    uv = bm.loops.layers.uv.new("UVMap") if not bm.loops.layers.uv else bm.loops.layers.uv[0]
    pred = (lambda n: n.z < -0.5) if printed_neg_z else (lambda n: n.z > 0.5)
    bounds = _xy_bounds(bm, pred)
    if not bounds:
        bm.free()
        return
    min_x, max_x, min_y, max_y = bounds
    for f in bm.faces:
        printed = pred(f.normal)
        for loop in f.loops:
            co = loop.vert.co
            tx = (co.x - min_x) / (max_x - min_x) if max_x > min_x else 0.5
            ty = (co.y - min_y) / (max_y - min_y) if max_y > min_y else 0.5
            if printed:
                loop[uv].uv = _map_uv(tx, ty, u0, u1, v0, v1, rotate90=rotate90)
            else:
                loop[uv].uv = blank_uv
    bm.to_mesh(obj.data)
    bm.free()


def project_uv_cover_and_endpaper(obj, cover_uv, endpaper_uv, edge_uv=(0.25, 0.5),
                                  endpaper_rotate90=True):
    """+Z = cover art, −Z = left-page print (no separate floating leaf)."""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    uv = bm.loops.layers.uv.new("UVMap") if not bm.loops.layers.uv else bm.loops.layers.uv[0]
    cu0, cu1, cv0, cv1 = cover_uv
    eu0, eu1, ev0, ev1 = endpaper_uv
    b_pos = _xy_bounds(bm, lambda n: n.z > 0.5)
    b_neg = _xy_bounds(bm, lambda n: n.z < -0.5)
    for f in bm.faces:
        n = f.normal
        for loop in f.loops:
            co = loop.vert.co
            if n.z > 0.5 and b_pos:
                min_x, max_x, min_y, max_y = b_pos
                tx = (co.x - min_x) / (max_x - min_x) if max_x > min_x else 0.5
                ty = (co.y - min_y) / (max_y - min_y) if max_y > min_y else 0.5
                loop[uv].uv = _map_uv(tx, ty, cu0, cu1, cv0, cv1, rotate90=False)
            elif n.z < -0.5 and b_neg:
                min_x, max_x, min_y, max_y = b_neg
                tx = (co.x - min_x) / (max_x - min_x) if max_x > min_x else 0.5
                ty = (co.y - min_y) / (max_y - min_y) if max_y > min_y else 0.5
                loop[uv].uv = _map_uv(tx, ty, eu0, eu1, ev0, ev1, rotate90=endpaper_rotate90)
            else:
                loop[uv].uv = edge_uv
    bm.to_mesh(obj.data)
    bm.free()


def main():
    clear_scene()
    bpy.context.scene.unit_settings.system = "METRIC"

    mat_cover = make_image_mat("M_PassportCover", TEX_COVER, 0.48, 0.08)
    mat_inner = make_image_mat("M_PassportInnerPage", TEX_INNER, 0.82, 0.0)
    mat_paper = make_flat_mat("M_PassportPaper", (0.96, 0.93, 0.88), 0.85)
    mat_navy = make_flat_mat("M_PassportNavyEdge", (0.05, 0.08, 0.18), 0.4)

    # Stack Z-up: CoverBack → page stack → PageRight → CoverFront
    z_back = COVER_T * 0.5
    z_stack = COVER_T + PAGE_STACK_T * 0.5
    z_page_right = COVER_T + PAGE_STACK_T + PAGE_T * 0.5
    z_front = COVER_T + PAGE_STACK_T + PAGE_T + COVER_T * 0.5

    root = new_empty("Passport")

    cover_back = rounded_slab("CoverBack", W, H, COVER_T, CORNER_R)
    cover_back.location = (0.0, 0.0, z_back)
    set_mats(cover_back, [mat_cover, mat_paper, mat_navy])
    paint(cover_back, printed_neg_z=True)
    project_uv_xy(cover_back, COVER_BACK_U0, COVER_BACK_U1, COVER_V0, COVER_V1,
                  printed_neg_z=True, blank_uv=(0.25, 0.5))
    cover_back.parent = root

    # Page stack inset under covers so cream does not read as a white “fringe” at the rim
    page_block = rounded_slab("PageBlock", W - 0.0025, H - 0.0025, PAGE_STACK_T, CORNER_R * 0.75)
    page_block.location = (0.00125, 0.0, z_stack)
    # +Z print, −Z paper, edges navy so closed spine edge reads as bound wrap (not a tube)
    set_mats(page_block, [mat_inner, mat_paper, mat_navy])
    paint(page_block, printed_neg_z=False)
    project_uv_xy(page_block, 0.02, 0.98, 0.02, 0.50, printed_neg_z=False, blank_uv=(0.5, 0.25),
                  rotate90=True)
    page_block.parent = root

    # PageRight kept for Unity hierarchy/verify; embedded + hidden like PageLeft
    page_right = rounded_slab("PageRight", PAGE_W * 0.9, PAGE_H * 0.9, PAGE_T * 0.5, CORNER_R * 0.5)
    page_right.location = (0.002, 0.0, z_stack)
    set_mats(page_right, [mat_paper, mat_paper, mat_paper])
    paint(page_right, printed_neg_z=False)
    project_uv_xy(page_right, 0.02, 0.98, 0.02, 0.50, printed_neg_z=False, blank_uv=(0.5, 0.25),
                  rotate90=True)
    page_right.parent = root
    page_right.hide_render = True

    # Hinge pivot at mid-height so 180° open lands CoverFront at CoverBack height
    # (not still elevated at z_front — that looked like a levitating left leaf).
    z_hinge = (z_front + z_back) * 0.5
    cover_dz = z_front - z_hinge  # mesh shift so closed pose stays at z_front
    closed_thickness = z_front + COVER_T * 0.5

    cover_front = rounded_slab("CoverFront", W, H, COVER_T, CORNER_R)
    # Shift mesh up in local Z; object origin stays at spine hinge height
    for v in cover_front.data.vertices:
        v.co.z += cover_dz
    cover_front.data.update()
    cover_front.location = (0.0, 0.0, z_hinge)
    # +Z cover art, −Z left-page print (eliminates a separate leaf that read as floating)
    set_mats(cover_front, [mat_cover, mat_inner, mat_navy])
    paint(cover_front, printed_neg_z=False)
    project_uv_cover_and_endpaper(
        cover_front,
        cover_uv=(COVER_FRONT_U0, COVER_FRONT_U1, COVER_V0, COVER_V1),
        endpaper_uv=(0.02, 0.98, 0.50, 0.98),
        edge_uv=(0.25, 0.5),
    )
    cover_front.parent = root

    # PageLeft stays under CoverFront for hierarchy/Unity verify, but is fully embedded
    # inside the cover solid so it cannot levitate in open screenshots.
    page_left = rounded_slab("PageLeft", PAGE_W * 0.92, PAGE_H * 0.92, PAGE_T * 0.5, CORNER_R * 0.5)
    page_left.parent = cover_front
    page_left.matrix_parent_inverse.identity()
    sink = 0.0
    page_left.location = (PAGE_INSET + 0.002, 0.0, cover_dz)  # cover mid-thickness
    set_mats(page_left, [mat_paper, mat_paper, mat_paper])
    paint(page_left, printed_neg_z=True)
    project_uv_xy(page_left, 0.02, 0.98, 0.50, 0.98, printed_neg_z=True, blank_uv=(0.5, 0.75))
    page_left.hide_render = True

    cover_front["open_angle_deg"] = -180.0
    cover_front["hinge_z"] = float(z_hinge)
    root["closed_thickness_m"] = float(z_front + COVER_T * 0.5)
    root["page_size_m"] = f"{W}x{H}"

    bpy.ops.object.select_all(action="DESELECT")
    for obj in (cover_back, page_block, page_right, cover_front, page_left):
        obj.select_set(True)
        bpy.context.view_layer.objects.active = obj
        bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
        obj.select_set(False)

    cover_back.location = (0.0, 0.0, z_back)
    page_block.location = (0.00125, 0.0, z_stack)
    page_right.location = (0.002, 0.0, z_stack)
    page_right.hide_render = True
    cover_front.location = (0.0, 0.0, z_hinge)
    page_left.matrix_parent_inverse.identity()
    page_left.location = (PAGE_INSET + 0.002, 0.0, cover_dz)
    page_left.hide_render = True
    bpy.context.view_layer.update()
    pl_z = page_left.matrix_world.translation.z
    if abs(pl_z - z_front) > COVER_T:
        raise RuntimeError(f"PageLeft world Z {pl_z} not inside CoverFront (parent_inverse?)")

    os.makedirs(os.path.dirname(BLEND_OUT), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=BLEND_OUT)

    bpy.ops.object.select_all(action="DESELECT")

    def sel(o):
        o.select_set(True)
        for c in o.children:
            sel(c)

    sel(root)
    bpy.context.view_layer.objects.active = root
    os.makedirs(os.path.dirname(FBX_OUT), exist_ok=True)
    bpy.ops.export_scene.fbx(
        filepath=FBX_OUT,
        use_selection=True,
        object_types={"EMPTY", "MESH"},
        apply_scale_options="FBX_SCALE_UNITS",
        axis_forward="-Z",
        axis_up="Y",
        apply_unit_scale=True,
        bake_space_transform=True,
        path_mode="COPY",
        embed_textures=False,
        use_mesh_modifiers=True,
        mesh_smooth_type="FACE",
        add_leaf_bones=False,
        use_custom_props=True,
    )

    print("OK", FBX_OUT, "closed_thickness_m", z_front + COVER_T * 0.5,
          "PageLeft_world_z", round(page_left.matrix_world.translation.z, 5))


if __name__ == "__main__":
    main()

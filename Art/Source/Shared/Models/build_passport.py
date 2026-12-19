"""Build the openable BY passport: thin covers, thick PageLeft block, flexible spine.

Textures (see prepare_passport_textures.py):
  T_PassportCover.png     front+back cover spread (art bbox u 0.051..0.948, v 0.070..0.931)
  T_PassportInnerPage.png two landscape pages stacked (top half = PageLeft, bottom half = PageRight)

Layers, closed, Blender Z-up (book extends +X from the spine at x=0):
  CoverBack   0.5 mm   outer art on -Z
  PageRight   0.3 mm   thin last sheet on CoverBack, print on +Z
  PageLeft    4.0 mm   thick page block, child of CoverFront, print on -Z (shows once opened)
  CoverFront  0.5 mm   outer art on +Z; origin on its own spine edge (hinge pivot)

Hierarchy:
  Passport
    CoverBack
    PageRight
    CoverFront
      PageLeft
    Spine        closed-pose half-round shell; Unity rebuilds it every frame while opening

Unity (FBX axes): book extends -X, thickness is Y, spine axis is Z.
PassportOpenable moves CoverFront along the spine arc (constant arc length = pi * d)
so the covers separate by the spine width when open instead of pivoting on one point.
"""

from __future__ import annotations

import math
import os

import bmesh
import bpy

REPO = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", "..", ".."))
BLEND_OUT = os.path.join(REPO, "Art/Source/Shared/Models/Passport.blend")
FBX_OUT = os.path.join(REPO, "Assets/Art/Shared/Models/Passport.fbx")
TEX_COVER = os.path.join(REPO, "Assets/Art/Shared/Textures/T_PassportCover.png")
TEX_INNER = os.path.join(REPO, "Assets/Art/Shared/Textures/T_PassportInnerPage.png")

# Landscape pages: long edge runs away from the spine, short edge follows the spine.
# The closed cover stays portrait in the player's view by mapping the cover art
# with its upright axis along the long edge.
W = 0.125
H = 0.088
COVER_T = 0.0005
PAGE_RIGHT_T = 0.0003
PAGE_LEFT_T = 0.0040
CORNER_R = 0.0042
PAPER_COLOR = (0.917, 0.859, 0.799)  # mean of T_PassportInnerPage, so gutter/rim paper matches the printed pages
PAGE_INSET = 0.0010          # pages sit inside the cover overhang on the fore/top/bottom edges
PAGE_CORNER_R = 0.0032
SPINE_SEGS = 24

# Art bbox inside the 2048x1516 cover sheet (matches the source jpg proportions).
ART_U0, ART_U1, ART_UMID = 0.0508, 0.9482, 0.4995
ART_V0, ART_V1 = 0.0700, 0.9310

Z_BACK = COVER_T * 0.5
Z_PAGE_RIGHT = COVER_T + PAGE_RIGHT_T * 0.5
Z_PAGE_LEFT_CLOSED = COVER_T + PAGE_RIGHT_T + PAGE_LEFT_T * 0.5
Z_FRONT = COVER_T + PAGE_RIGHT_T + PAGE_LEFT_T + COVER_T * 0.5
TOTAL_T = Z_FRONT + COVER_T * 0.5
D_HALF = (Z_FRONT - Z_BACK) * 0.5  # spine arc centreline radius when closed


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
    tex.interpolation = "Cubic"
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


def _arc(cx, cy, r, a0, a1, segs):
    if r <= 1e-9:
        return [(cx, cy)]
    return [(cx + r * math.cos(a0 + (a1 - a0) * i / segs), cy + r * math.sin(a0 + (a1 - a0) * i / segs))
            for i in range(segs + 1)]


def slab(name, sx, sy, sz, r_fore, segs=6, x0=0.0):
    """Slab spanning X[x0,x0+sx] Y[-sy/2,sy/2] Z[-sz/2,sz/2]; only fore-edge corners are rounded."""
    r = min(r_fore, sx * 0.45, sy * 0.45)
    pts = [(x0, -sy / 2)]
    pts += _arc(x0 + sx - r, -sy / 2 + r, r, -math.pi / 2, 0.0, segs)
    pts += _arc(x0 + sx - r, sy / 2 - r, r, 0.0, math.pi / 2, segs)
    pts += [(x0, sy / 2)]

    clean = [pts[0]]
    for p in pts[1:]:
        if (p[0] - clean[-1][0]) ** 2 + (p[1] - clean[-1][1]) ** 2 > 1e-12:
            clean.append(p)

    mesh = bpy.data.meshes.new(name + "_Mesh")
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    bm = bmesh.new()
    z0, z1 = -sz / 2, sz / 2
    bottom = [bm.verts.new((x, y, z0)) for x, y in clean]
    top = [bm.verts.new((x, y, z1)) for x, y in clean]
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


def spine_shell(name):
    """Closed-pose spine: half-round shell, centreline radius D_HALF, bulging toward -X."""
    mesh = bpy.data.meshes.new(name + "_Mesh")
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    bm = bmesh.new()
    y0, y1 = -H * 0.5, H * 0.5
    r_out, r_in = D_HALF + COVER_T * 0.5, D_HALF - COVER_T * 0.5
    zc = Z_BACK + D_HALF
    outer0, outer1, inner0, inner1 = [], [], [], []
    for i in range(SPINE_SEGS + 1):
        phi = math.pi * i / SPINE_SEGS
        sx, cz = -math.sin(phi), -math.cos(phi)  # starts at the back cover (-Z), ends at the front (+Z)
        for r, a, b in ((r_out, outer0, outer1), (r_in, inner0, inner1)):
            x, z = r * sx, zc + r * cz
            a.append(bm.verts.new((x, y0, z)))
            b.append(bm.verts.new((x, y1, z)))
    for i in range(SPINE_SEGS):
        bm.faces.new((outer0[i], outer0[i + 1], outer1[i + 1], outer1[i]))
        bm.faces.new((inner0[i], inner0[i + 1], inner1[i + 1], inner1[i]))
        bm.faces.new((outer0[i], outer0[i + 1], inner0[i + 1], inner0[i]))
        bm.faces.new((outer1[i], outer1[i + 1], inner1[i + 1], inner1[i]))
    for end in (0, SPINE_SEGS):
        bm.faces.new((outer0[end], outer1[end], inner1[end], inner0[end]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()
    return obj


def assign_spine_inner_material(obj):
    """Inner skin of the spine shell (every 4th face starting at 1) gets slot 1; call after set_mats."""
    for i, poly in enumerate(obj.data.polygons):
        if i < SPINE_SEGS * 4 and i % 4 == 1:
            poly.material_index = 1


def set_mats(obj, mats):
    obj.data.materials.clear()
    for m in mats:
        obj.data.materials.append(m)


def _classify(obj, print_sign):
    """material_index: 0 = printed face (normal.z == print_sign), 1 = opposite face, 2 = sides."""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    for f in bm.faces:
        nz = f.normal.z
        if nz * print_sign > 0.5:
            f.material_index = 0
        elif nz * print_sign < -0.5:
            f.material_index = 1
        else:
            f.material_index = 2
    bm.to_mesh(obj.data)
    bm.free()


def _face_bounds(bm, sign):
    xs, ys = [], []
    for f in bm.faces:
        if f.normal.z * sign > 0.5:
            for v in f.verts:
                xs.append(v.co.x)
                ys.append(v.co.y)
    return min(xs), max(xs), min(ys), max(ys)


def assign_uv(obj, print_sign, mapper, side_uv=(0.25, 0.5)):
    """mapper(tx, ty) -> (u, v) for the printed face; tx,ty in 0..1 over that face's XY extent."""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    uv = bm.loops.layers.uv.new("UVMap") if not bm.loops.layers.uv else bm.loops.layers.uv[0]
    min_x, max_x, min_y, max_y = _face_bounds(bm, print_sign)
    for f in bm.faces:
        printed = f.normal.z * print_sign > 0.5
        for loop in f.loops:
            if printed:
                tx = (loop.vert.co.x - min_x) / (max_x - min_x)
                ty = (loop.vert.co.y - min_y) / (max_y - min_y)
                loop[uv].uv = mapper(tx, ty)
            else:
                loop[uv].uv = side_uv
    bm.to_mesh(obj.data)
    bm.free()


def main():
    clear_scene()
    bpy.context.scene.unit_settings.system = "METRIC"

    mat_cover = make_image_mat("M_PassportCover", TEX_COVER, 0.5, 0.05)
    mat_inner = make_image_mat("M_PassportInnerPage", TEX_INNER, 0.8, 0.0)
    mat_paper = make_flat_mat("M_PassportPaper", PAPER_COLOR, 0.8)
    mat_navy = make_flat_mat("M_PassportNavyEdge", (0.05, 0.08, 0.18), 0.45)

    root = new_empty("Passport")
    v0, v1 = ART_V0 + 0.002, ART_V1 - 0.002

    # CoverBack: outer art (left half of the sheet) on -Z. Art is rotated so the
    # portrait cover still reads upright when the long edge stands vertically.
    cover_back = slab("CoverBack", W, H, COVER_T, CORNER_R)
    set_mats(cover_back, [mat_cover, mat_paper, mat_navy])
    _classify(cover_back, -1)
    assign_uv(cover_back, -1, lambda tx, ty: (ART_UMID - ty * (ART_UMID - ART_U0 - 0.002), v0 + tx * (v1 - v0)))
    cover_back.location = (0.0, 0.0, Z_BACK)
    cover_back.parent = root

    # PageRight: thin last sheet. Bottom half of the inner sheet stays landscape,
    # with the security band along the long outer edge.
    pr_w, pr_h = W - PAGE_INSET, H - 2 * PAGE_INSET
    page_right = slab("PageRight", pr_w, pr_h, PAGE_RIGHT_T, PAGE_CORNER_R)
    set_mats(page_right, [mat_inner, mat_paper, mat_paper])
    _classify(page_right, +1)
    assign_uv(page_right, +1, lambda tx, ty: (0.003 + tx * 0.994, 0.003 + ty * 0.494), side_uv=(0.5, 0.25))
    page_right.location = (0.0, 0.0, Z_PAGE_RIGHT)
    page_right.parent = root

    # CoverFront: origin on the cover's own spine edge so the hinge can ride the spine arc.
    cover_front = slab("CoverFront", W, H, COVER_T, CORNER_R)
    set_mats(cover_front, [mat_cover, mat_paper, mat_navy])
    _classify(cover_front, +1)
    assign_uv(cover_front, +1, lambda tx, ty: (ART_UMID + 0.002 + ty * (ART_U1 - ART_UMID - 0.002), v0 + (1.0 - tx) * (v1 - v0)))
    cover_front.location = (0.0, 0.0, Z_FRONT)
    cover_front.parent = root

    # PageLeft: thick block hanging under CoverFront (local -Z); print faces up once opened.
    # Top half of the inner sheet stays landscape, ornament band across the page.
    page_left = slab("PageLeft", pr_w, pr_h, PAGE_LEFT_T, PAGE_CORNER_R)
    set_mats(page_left, [mat_inner, mat_paper, mat_paper])
    _classify(page_left, -1)
    assign_uv(page_left, -1, lambda tx, ty: (0.003 + tx * 0.994, 0.503 + (1.0 - ty) * 0.494), side_uv=(0.5, 0.75))
    page_left.parent = cover_front
    page_left.matrix_parent_inverse.identity()
    page_left.location = (0.0, 0.0, -(COVER_T + PAGE_LEFT_T) * 0.5)

    spine = spine_shell("Spine")
    set_mats(spine, [mat_navy, mat_paper])
    assign_spine_inner_material(spine)
    spine.parent = root

    bpy.context.view_layer.update()
    pl_world_z = page_left.matrix_world.translation.z
    if abs(pl_world_z - Z_PAGE_LEFT_CLOSED) > 1e-6:
        raise RuntimeError(f"PageLeft closed z {pl_world_z} != {Z_PAGE_LEFT_CLOSED}")

    root["closed_thickness_m"] = TOTAL_T
    root["spine_half_gap_m"] = D_HALF
    cover_front["open_angle_deg"] = 180.0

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
        path_mode="STRIP",
        embed_textures=False,
        use_mesh_modifiers=True,
        mesh_smooth_type="FACE",
        add_leaf_bones=False,
        use_custom_props=True,
    )
    print("OK", FBX_OUT, "closed_thickness_m", round(TOTAL_T, 5), "half_gap", round(D_HALF, 5))


if __name__ == "__main__":
    main()

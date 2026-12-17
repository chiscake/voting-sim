"""Build openable ICAO ID-3 passport for voting-sim and export FBX.

Hierarchy (Blender Z-up; Unity export remaps to Y-up):
  Passport
    CoverBack          — back cover; pivot at spine (X=0); stays put
    PageBlock          — blank middle pages (stay with back)
    PageLast           — textured last/inner template (visible when open)
    Spine              — thin spine strip
    Hinge              — empty at spine; ONLY CoverFront rotates to open
      CoverFront

Closed size: 125 x 88 x ~5 mm (ICAO Doc 9303 TD3 / ID-3).
Cover texture: left half = CoverBack outer, right half = CoverFront outer.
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

W = 0.125
H = 0.088
COVER_T = 0.0018
PAGE_T = 0.0004
PAGE_INSET = 0.0015
SPINE_W = 0.0022
PAGE_W = W - PAGE_INSET * 2
PAGE_H = H - PAGE_INSET * 2


def clear_scene():
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete(use_global=False)
    for block in (bpy.data.meshes, bpy.data.materials, bpy.data.images):
        for b in list(block):
            block.remove(b)


def make_image_mat(name: str, image_path: str, roughness: float = 0.45, metallic: float = 0.0):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    for n in list(nt.nodes):
        nt.nodes.remove(n)
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    tex = nt.nodes.new("ShaderNodeTexImage")
    img = bpy.data.images.load(image_path, check_existing=True)
    img.colorspace_settings.name = "sRGB"
    tex.image = img
    tex.extension = "CLIP"
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = metallic
    # Keep cover readable under bright lights (no heavy specular washout)
    if "Specular IOR Level" in bsdf.inputs:
        bsdf.inputs["Specular IOR Level"].default_value = 0.2
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    return mat


def make_flat_mat(name: str, color, roughness: float = 0.7, metallic: float = 0.0):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    for n in list(nt.nodes):
        nt.nodes.remove(n)
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Base Color"].default_value = (*color, 1.0)
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = metallic
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    return mat


def new_empty(name: str, parent=None, loc=(0, 0, 0)):
    empty = bpy.data.objects.new(name, None)
    empty.empty_display_type = "PLAIN_AXES"
    empty.empty_display_size = 0.02
    empty.location = loc
    bpy.context.scene.collection.objects.link(empty)
    if parent is not None:
        empty.parent = parent
    return empty


def slab_mesh(name: str, size_xyz):
    """Thin box with origin at spine (X: 0→sx, Y centered, Z centered)."""
    sx, sy, sz = size_xyz
    mesh = bpy.data.meshes.new(name + "_Mesh")
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    for v in bm.verts:
        v.co.x = (v.co.x + 0.5) * sx
        v.co.y *= sy
        v.co.z *= sz
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()
    return obj


def set_face_mats(obj, outer_slot: int, inner_slot: int, edge_slot: int, outer_is_neg_z: bool = False):
    mesh = obj.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    for f in bm.faces:
        n = f.normal
        if outer_is_neg_z:
            if n.z < -0.5:
                f.material_index = outer_slot
            elif n.z > 0.5:
                f.material_index = inner_slot
            else:
                f.material_index = edge_slot
        else:
            if n.z > 0.5:
                f.material_index = outer_slot
            elif n.z < -0.5:
                f.material_index = inner_slot
            else:
                f.material_index = edge_slot
    bm.to_mesh(mesh)
    bm.free()


def unwrap_cover_half(obj, half: str, printed_neg_z: bool = False):
    """Map printed face into atlas half, inset to skip white margins around rounded cover art."""
    mesh = obj.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    uv_layer = bm.loops.layers.uv.new("UVMap") if not bm.loops.layers.uv else bm.loops.layers.uv[0]
    # Atlas halves with ~6% inset to avoid white padding around navy rounded rect
    inset_u = 0.03
    inset_v = 0.06
    if half == "back":
        u0, u1 = 0.0 + inset_u, 0.5 - inset_u
    else:
        u0, u1 = 0.5 + inset_u, 1.0 - inset_u
    v0, v1 = 0.0 + inset_v, 1.0 - inset_v
    blank_uv = (0.25, 0.5)  # navy sample in back half

    for f in bm.faces:
        n = f.normal
        is_printed = (n.z < -0.5) if printed_neg_z else (n.z > 0.5)
        is_inner = (n.z > 0.5) if printed_neg_z else (n.z < -0.5)
        if is_printed or is_inner:
            xs = [v.co.x for v in f.verts]
            ys = [v.co.y for v in f.verts]
            min_x, max_x = min(xs), max(xs)
            min_y, max_y = min(ys), max(ys)
            for loop in f.loops:
                co = loop.vert.co
                tx = (co.x - min_x) / (max_x - min_x) if max_x > min_x else 0.5
                ty = (co.y - min_y) / (max_y - min_y) if max_y > min_y else 0.5
                if is_inner:
                    loop[uv_layer].uv = (0.18 + 0.14 * tx, 0.4 + 0.2 * ty)
                else:
                    loop[uv_layer].uv = (u0 + tx * (u1 - u0), v0 + ty * (v1 - v0))
        else:
            for loop in f.loops:
                loop[uv_layer].uv = blank_uv

    bm.to_mesh(mesh)
    bm.free()


def unwrap_page_full(obj):
    mesh = obj.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    uv_layer = bm.loops.layers.uv.new("UVMap") if not bm.loops.layers.uv else bm.loops.layers.uv[0]
    cream_uv = (0.05, 0.95)
    for f in bm.faces:
        n = f.normal
        if n.z > 0.5:
            xs = [v.co.x for v in f.verts]
            ys = [v.co.y for v in f.verts]
            min_x, max_x = min(xs), max(xs)
            min_y, max_y = min(ys), max(ys)
            for loop in f.loops:
                co = loop.vert.co
                u = (co.x - min_x) / (max_x - min_x) if max_x > min_x else 0.5
                v = (co.y - min_y) / (max_y - min_y) if max_y > min_y else 0.5
                loop[uv_layer].uv = (u, v)
        else:
            for loop in f.loops:
                loop[uv_layer].uv = cream_uv
    bm.to_mesh(mesh)
    bm.free()


def main():
    clear_scene()
    bpy.context.scene.unit_settings.system = "METRIC"
    bpy.context.scene.unit_settings.scale_length = 1.0

    mat_cover = make_image_mat("M_PassportCover", TEX_COVER, roughness=0.55, metallic=0.05)
    mat_inner = make_image_mat("M_PassportInnerPage", TEX_INNER, roughness=0.8, metallic=0.0)
    mat_paper = make_flat_mat("M_PassportPaper", (0.96, 0.93, 0.88), roughness=0.85)
    mat_navy = make_flat_mat("M_PassportNavyEdge", (0.05, 0.08, 0.18), roughness=0.45, metallic=0.0)

    root = new_empty("Passport")

    z_back = COVER_T * 0.5
    z_pages = COVER_T + PAGE_T * 2.5
    z_last = COVER_T + PAGE_T * 5.5
    z_front = COVER_T + PAGE_T * 7.0 + COVER_T * 0.5
    z_spine = (z_back + z_front) * 0.5

    cover_back = slab_mesh("CoverBack", (W, H, COVER_T))
    cover_back.location = (0.0, 0.0, z_back)
    cover_back.data.materials.append(mat_cover)
    cover_back.data.materials.append(mat_cover)  # inner also samples navy blank via UV
    cover_back.data.materials.append(mat_navy)
    set_face_mats(cover_back, 0, 1, 2, outer_is_neg_z=True)
    unwrap_cover_half(cover_back, "back", printed_neg_z=True)
    cover_back.parent = root

    page_block = slab_mesh("PageBlock", (PAGE_W, PAGE_H, PAGE_T * 4))
    page_block.location = (PAGE_INSET, 0.0, z_pages)
    page_block.data.materials.append(mat_paper)
    page_block.data.materials.append(mat_paper)
    page_block.data.materials.append(mat_paper)
    set_face_mats(page_block, 0, 1, 2)
    unwrap_page_full(page_block)
    page_block.parent = root

    page_last = slab_mesh("PageLast", (PAGE_W, PAGE_H, PAGE_T))
    page_last.location = (PAGE_INSET, 0.0, z_last)
    page_last.data.materials.append(mat_inner)
    page_last.data.materials.append(mat_paper)
    page_last.data.materials.append(mat_paper)
    set_face_mats(page_last, 0, 1, 2)
    unwrap_page_full(page_last)
    page_last.parent = root

    spine = slab_mesh("Spine", (SPINE_W, H * 0.98, (z_front - z_back)))
    # Centered thin spine near X=0
    for v in spine.data.vertices:
        v.co.x -= SPINE_W * 0.5
    spine.location = (SPINE_W * 0.15, 0.0, z_spine)
    spine.data.materials.append(mat_navy)
    spine.data.materials.append(mat_navy)
    spine.data.materials.append(mat_navy)
    spine.parent = root

    hinge = new_empty("Hinge", parent=root, loc=(0.0, 0.0, z_spine))
    hinge["open_angle_deg"] = -165.0
    hinge["open_axis"] = "Y"

    cover_front = slab_mesh("CoverFront", (W, H, COVER_T))
    cover_front.location = (0.0, 0.0, z_front - z_spine)
    cover_front.data.materials.append(mat_cover)
    cover_front.data.materials.append(mat_cover)
    cover_front.data.materials.append(mat_navy)
    set_face_mats(cover_front, 0, 1, 2, outer_is_neg_z=False)
    unwrap_cover_half(cover_front, "front", printed_neg_z=False)
    cover_front.parent = hinge

    root["closed_thickness_m"] = float(z_front + COVER_T * 0.5)
    root["page_size_m"] = f"{W}x{H}"

    bpy.ops.object.select_all(action="DESELECT")
    for obj in (cover_back, cover_front, page_block, page_last, spine):
        obj.select_set(True)
        bpy.context.view_layer.objects.active = obj
        bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
        obj.select_set(False)

    os.makedirs(os.path.dirname(BLEND_OUT), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=BLEND_OUT)

    bpy.ops.object.select_all(action="DESELECT")

    def select_hierarchy(obj):
        obj.select_set(True)
        for c in obj.children:
            select_hierarchy(c)

    select_hierarchy(root)
    bpy.context.view_layer.objects.active = root

    os.makedirs(os.path.dirname(FBX_OUT), exist_ok=True)
    bpy.ops.export_scene.fbx(
        filepath=FBX_OUT,
        use_selection=True,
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
    )
    print("OK blend", BLEND_OUT)
    print("OK fbx", FBX_OUT)
    print("hierarchy: Passport > CoverBack, PageBlock, PageLast, Spine, Hinge > CoverFront")


if __name__ == "__main__":
    main()

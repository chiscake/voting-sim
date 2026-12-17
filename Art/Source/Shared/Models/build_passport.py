"""Build openable passport for voting-sim.

Textures:
  T_PassportCover.png — front+back SPREAD (left=back outer, right=front outer).
  T_PassportInnerPage.png — TWO pages stacked vertically (top=left, bottom=right)
                            for the open spread.

Cover art in the user texture is portrait per half (~0.70 W/H), so the closed
cover mesh is 88×125 mm (portrait) to avoid stretching. Open spread ≈ 176×125 mm.

Hierarchy (Blender Z-up → Unity Y-up):
  Passport
    CoverBack
    PageRight          # bottom half of inner tex (static)
    Spine
    CoverFront         # hinge; rotate local Y / Unity Z ≈ -175°
      PageLeft         # top half of inner tex (opens with front)
"""

from __future__ import annotations

import os

import bpy
import bmesh

REPO = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", "..", ".."))
BLEND_OUT = os.path.join(REPO, "Art/Source/Shared/Models/Passport.blend")
FBX_OUT = os.path.join(REPO, "Assets/Art/Shared/Models/Passport.fbx")
TEX_COVER = os.path.join(REPO, "Assets/Art/Shared/Textures/T_PassportCover.png")
TEX_INNER = os.path.join(REPO, "Assets/Art/Shared/Textures/T_PassportInnerPage.png")

# Portrait cover matching texture half aspect (not ICAO landscape 125×88).
W = 0.088   # from spine across cover
H = 0.125   # along spine (tall)
COVER_T = 0.0022
PAGE_T = 0.00055
PAGE_INSET = 0.0010
SPINE_W = 0.0018
PAGE_W = W - PAGE_INSET * 2
PAGE_H = H - PAGE_INSET * 2

# Measured navy content UV in T_PassportCover (1024×757), normalized
# full content ~ (50,51)-(971,705); fold at x=512
COVER_V0, COVER_V1 = 51 / 757, 705 / 757
COVER_BACK_U0, COVER_BACK_U1 = 50 / 1024, 512 / 1024
COVER_FRONT_U0, COVER_FRONT_U1 = 512 / 1024, 971 / 1024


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


def slab(name, sx, sy, sz):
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


def unwrap_cover(obj, half, printed_neg_z):
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    uv = bm.loops.layers.uv.new("UVMap") if not bm.loops.layers.uv else bm.loops.layers.uv[0]
    if half == "back":
        u0, u1 = COVER_BACK_U0, COVER_BACK_U1
    else:
        u0, u1 = COVER_FRONT_U0, COVER_FRONT_U1
    v0, v1 = COVER_V0, COVER_V1
    # Navy sample well inside back half
    blank = ((COVER_BACK_U0 + COVER_BACK_U1) * 0.5, (COVER_V0 + COVER_V1) * 0.5)
    for f in bm.faces:
        n = f.normal
        printed = (n.z < -0.5) if printed_neg_z else (n.z > 0.5)
        xs = [v.co.x for v in f.verts]
        ys = [v.co.y for v in f.verts]
        min_x, max_x, min_y, max_y = min(xs), max(xs), min(ys), max(ys)
        for loop in f.loops:
            co = loop.vert.co
            tx = (co.x - min_x) / (max_x - min_x) if max_x > min_x else 0.5
            ty = (co.y - min_y) / (max_y - min_y) if max_y > min_y else 0.5
            if printed:
                loop[uv].uv = (u0 + tx * (u1 - u0), v0 + ty * (v1 - v0))
            else:
                loop[uv].uv = blank
    bm.to_mesh(obj.data)
    bm.free()


def unwrap_page(obj, which, printed_neg_z=False):
    """Top half of inner tex → left page; bottom half → right page."""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    uv = bm.loops.layers.uv.new("UVMap") if not bm.loops.layers.uv else bm.loops.layers.uv[0]
    iu, iv = 0.025, 0.012
    if which == "left":
        u0, u1 = iu, 1.0 - iu
        v0, v1 = 0.5 + iv, 1.0 - iv
    else:
        u0, u1 = iu, 1.0 - iu
        v0, v1 = iv, 0.5 - iv
    cream = (0.07, 0.93)
    for f in bm.faces:
        n = f.normal
        printed = (n.z < -0.5) if printed_neg_z else (n.z > 0.5)
        xs = [v.co.x for v in f.verts]
        ys = [v.co.y for v in f.verts]
        min_x, max_x, min_y, max_y = min(xs), max(xs), min(ys), max(ys)
        for loop in f.loops:
            co = loop.vert.co
            tx = (co.x - min_x) / (max_x - min_x) if max_x > min_x else 0.5
            ty = (co.y - min_y) / (max_y - min_y) if max_y > min_y else 0.5
            loop[uv].uv = (u0 + tx * (u1 - u0), v0 + ty * (v1 - v0)) if printed else cream
    bm.to_mesh(obj.data)
    bm.free()


def main():
    clear_scene()
    bpy.context.scene.unit_settings.system = "METRIC"

    mat_cover = make_image_mat("M_PassportCover", TEX_COVER, 0.5, 0.08)
    mat_inner = make_image_mat("M_PassportInnerPage", TEX_INNER, 0.82, 0.0)
    mat_paper = make_flat_mat("M_PassportPaper", (0.96, 0.93, 0.88), 0.85)
    mat_navy = make_flat_mat("M_PassportNavyEdge", (0.05, 0.08, 0.18), 0.4)

    z_back = COVER_T * 0.5
    z_page_right = COVER_T + PAGE_T * 0.55
    z_front = COVER_T + PAGE_T * 1.3 + COVER_T * 0.5

    root = new_empty("Passport")

    cover_back = slab("CoverBack", W, H, COVER_T)
    cover_back.location = (0.0, 0.0, z_back)
    set_mats(cover_back, [mat_cover, mat_navy, mat_navy])
    paint(cover_back, printed_neg_z=True)
    unwrap_cover(cover_back, "back", printed_neg_z=True)
    cover_back.parent = root

    page_right = slab("PageRight", PAGE_W, PAGE_H, PAGE_T)
    page_right.location = (PAGE_INSET, 0.0, z_page_right)
    set_mats(page_right, [mat_inner, mat_paper, mat_navy])
    paint(page_right, printed_neg_z=False)
    unwrap_page(page_right, "right", printed_neg_z=False)
    page_right.parent = root

    spine = slab("Spine", SPINE_W, H * 0.98, z_front - z_back + COVER_T * 0.1)
    spine.location = (-SPINE_W * 0.25, 0.0, (z_back + z_front) * 0.5)
    set_mats(spine, [mat_navy, mat_navy, mat_navy])
    spine.parent = root

    cover_front = slab("CoverFront", W, H, COVER_T)
    cover_front.location = (0.0, 0.0, z_front)
    set_mats(cover_front, [mat_cover, mat_navy, mat_navy])
    paint(cover_front, printed_neg_z=False)
    unwrap_cover(cover_front, "front", printed_neg_z=False)
    cover_front.parent = root

    page_left = slab("PageLeft", PAGE_W, PAGE_H, PAGE_T)
    page_left.parent = cover_front
    page_left.location = (PAGE_INSET, 0.0, -COVER_T * 0.55 - PAGE_T * 0.5)
    set_mats(page_left, [mat_inner, mat_paper, mat_navy])
    paint(page_left, printed_neg_z=True)
    unwrap_page(page_left, "left", printed_neg_z=True)

    cover_front["open_angle_deg"] = -175.0
    root["page_size_m"] = f"{W}x{H}"

    bpy.ops.object.select_all(action="DESELECT")
    for obj in (cover_back, page_right, spine, cover_front, page_left):
        obj.select_set(True)
        bpy.context.view_layer.objects.active = obj
        bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
        obj.select_set(False)

    cover_back.location = (0.0, 0.0, z_back)
    page_right.location = (PAGE_INSET, 0.0, z_page_right)
    spine.location = (-SPINE_W * 0.25, 0.0, (z_back + z_front) * 0.5)
    cover_front.location = (0.0, 0.0, z_front)
    page_left.location = (PAGE_INSET, 0.0, -COVER_T * 0.55 - PAGE_T * 0.5)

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

    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete()
    bpy.ops.import_scene.fbx(filepath=FBX_OUT)
    cf = bpy.data.objects["CoverFront"]
    pl = bpy.data.objects["PageLeft"]
    print("REIMPORT", sorted(o.name for o in bpy.data.objects))
    print("CoverFront", tuple(round(v, 5) for v in cf.location),
          "PageLeft parent", pl.parent.name)
    if pl.parent.name != "CoverFront":
        raise RuntimeError("PageLeft parent")
    print("OK", FBX_OUT)


if __name__ == "__main__":
    main()

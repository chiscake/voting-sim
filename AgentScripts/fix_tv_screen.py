"""Fix TV.blend Screen — rebuild from main Room.fbx world verts (no double FBX axis bake)."""

from __future__ import annotations

import os

import bmesh
import bpy
from mathutils import Matrix, Vector

REPO = "/agent/repos/voting-sim"
TV_BLEND = os.path.join(REPO, "Art/Source/Interior/Home/TV.blend")
MAIN_ROOM_FBX = "/tmp/room-pos/Room_main.fbx"
TV_FBX_OUT = os.path.join(REPO, "Assets/Art/Interior/Home/Models/TV.fbx")
LIB_BLEND = os.path.join(REPO, "Art/Source/Shared/MaterialsLibrary.blend")


def _ensure_screen_off() -> bpy.types.Material:
    mat = bpy.data.materials.get("M_ScreenOff")
    if mat is not None and mat.library is None:
        return mat
    if mat is None:
        with bpy.data.libraries.load(LIB_BLEND, link=True) as (data_from, data_to):
            if "M_ScreenOff" in data_from.materials:
                data_to.materials = ["M_ScreenOff"]
        mat = bpy.data.materials.get("M_ScreenOff")
    if mat is not None and mat.library is not None:
        mat = mat.copy()
        mat.name = "M_ScreenOff"
        return mat
    mat = bpy.data.materials.new("M_ScreenOff")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Base Color"].default_value = (0.02, 0.02, 0.02, 1.0)
    bsdf.inputs["Roughness"].default_value = 1.0
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    return mat


def _world_verts_and_faces_from_main(fbx_path: str):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=fbx_path)
    screen = bpy.data.objects.get("Screen")
    if screen is None:
        raise RuntimeError("Screen missing in " + fbx_path)

    mw = screen.matrix_world.copy()
    verts = [mw @ v.co for v in screen.data.vertices]
    faces = [list(p.vertices) for p in screen.data.polygons]

    # Per-loop UVs if present
    uvs = None
    if screen.data.uv_layers.active:
        uv_data = screen.data.uv_layers.active.data
        uvs = [uv_data[i].uv.copy() for i in range(len(uv_data))]

    print(
        "source world AABB",
        tuple(round(min(v[i] for v in verts), 4) for i in range(3)),
        tuple(round(max(v[i] for v in verts), 4) for i in range(3)),
    )
    return verts, faces, uvs


def main() -> None:
    verts, faces, uvs = _world_verts_and_faces_from_main(MAIN_ROOM_FBX)

    bpy.ops.wm.open_mainfile(filepath=TV_BLEND)
    tv = bpy.data.objects.get("TV")
    if tv is None:
        raise RuntimeError("TV missing")

    # Remove bad Screen objects + leftover Screen meshes
    for obj in list(bpy.data.objects):
        if obj.name.startswith("Screen"):
            bpy.data.objects.remove(obj, do_unlink=True)
    for me in list(bpy.data.meshes):
        if me.name.startswith("Screen"):
            bpy.data.meshes.remove(me)

    mesh = bpy.data.meshes.new("Screen")
    mesh.from_pydata([Vector(v) for v in verts], [], faces)
    mesh.update()
    if uvs is not None and len(uvs) == len(mesh.loops):
        uv_layer = mesh.uv_layers.new(name="UVMap")
        for i, uv in enumerate(uvs):
            uv_layer.data[i].uv = uv

    # Recalc normals outward (toward -X / into room)
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()

    screen = bpy.data.objects.new("Screen", mesh)
    bpy.context.scene.collection.objects.link(screen)
    screen.location = (0.0, 0.0, 0.0)
    screen.rotation_euler = (0.0, 0.0, 0.0)
    screen.scale = (1.0, 1.0, 1.0)
    screen.parent = tv
    screen.matrix_parent_inverse = tv.matrix_world.inverted()

    mat = _ensure_screen_off()
    screen.data.materials.clear()
    screen.data.materials.append(mat)

    xs = [v.co.x for v in screen.data.vertices]
    ys = [v.co.y for v in screen.data.vertices]
    zs = [v.co.z for v in screen.data.vertices]
    print(
        "blend Screen AABB",
        (round(min(xs), 4), round(min(ys), 4), round(min(zs), 4)),
        (round(max(xs), 4), round(max(ys), 4), round(max(zs), 4)),
    )

    bpy.ops.wm.save_mainfile()

    bpy.ops.object.select_all(action="DESELECT")
    tv.select_set(True)
    screen.select_set(True)
    for child in tv.children_recursive:
        child.select_set(True)
    bpy.context.view_layer.objects.active = tv
    bpy.ops.export_scene.fbx(
        filepath=TV_FBX_OUT,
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
    )
    print("OK exported", TV_FBX_OUT)


if __name__ == "__main__":
    main()

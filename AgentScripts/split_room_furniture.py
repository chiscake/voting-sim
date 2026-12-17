"""Split Home Room furniture into separate .blend + FBX sources.

Base: Blender-4.5 coffee-table Room.blend (HEAD Room.blend is Blender 5).
Imports TV Screen child from current Room.fbx, then writes shell Room + props.
"""

from __future__ import annotations

import os

import bpy
from mathutils import Matrix

REPO = "/agent/repos/voting-sim"
COFFEE_BLEND = os.path.join(REPO, "Art/Source/Interior/Home/_RoomCoffeeBase.blend")
ROOM_FBX = os.path.join(REPO, "Assets/Art/Interior/Home/Models/Room.fbx")
SRC_DIR = os.path.join(REPO, "Art/Source/Interior/Home")
MODELS_DIR = os.path.join(REPO, "Assets/Art/Interior/Home/Models")
WORKING = "/tmp/room-recover/Room_with_screen.blend"

FURNITURE = ["Cabinet", "Chair", "CoffeeTable", "Sofa", "Table", "TV"]
SHELL = [
    "Walls",
    "Floor",
    "Roof",
    "Window",
    "Door",
    "Blackout",
    "Lamp",
    "LightSwitch",
    "LightSwitchButton",
]


def _purge() -> None:
    for coll in (bpy.data.meshes, bpy.data.materials, bpy.data.images):
        for block in list(coll):
            if block.users == 0:
                coll.remove(block)


def _export_selected(names: list[str], out_path: str) -> None:
    bpy.ops.object.select_all(action="DESELECT")
    selected = []
    for name in names:
        obj = bpy.data.objects.get(name)
        if obj is None:
            raise KeyError(name)
        obj.select_set(True)
        selected.append(obj)
        bpy.context.view_layer.objects.active = obj
        for child in obj.children_recursive:
            child.select_set(True)
            selected.append(child)

    os.makedirs(os.path.dirname(out_path), exist_ok=True)
    bpy.ops.export_scene.fbx(
        filepath=out_path,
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
    print(f"OK FBX {out_path} -> {[o.name for o in selected]}")


def _delete_by_names(names: list[str]) -> None:
    # Expand children, then delete leaf-first by collecting names snapshot.
    expand: list[str] = []
    for name in names:
        obj = bpy.data.objects.get(name)
        if obj is None:
            continue
        expand.extend(c.name for c in obj.children_recursive)
        expand.append(name)
    # Unique, children already listed before parents roughly; reverse so parents last
    ordered = []
    seen = set()
    for name in reversed(expand):
        if name in seen:
            continue
        seen.add(name)
        ordered.append(name)
    for name in ordered:
        obj = bpy.data.objects.get(name)
        if obj is not None:
            bpy.data.objects.remove(obj, do_unlink=True)
    _purge()


def _ensure_local_screen_off() -> bpy.types.Material:
    mat = bpy.data.materials.get("M_ScreenOff")
    if mat is not None and not mat.library:
        return mat
    # Create a local flat black stand-in named M_ScreenOff (Unity remaps by name).
    if mat is not None and mat.library:
        # Make local copy
        mat = mat.copy()
        mat.name = "M_ScreenOff"
    else:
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


def _import_screen_from_fbx() -> None:
    tv = bpy.data.objects.get("TV")
    if tv is None:
        raise RuntimeError("TV missing")

    before = set(bpy.data.objects.keys())
    bpy.ops.import_scene.fbx(filepath=ROOM_FBX)
    imported_names = [n for n in bpy.data.objects.keys() if n not in before]
    imported = [bpy.data.objects[n] for n in imported_names]

    screen_src = None
    for obj in imported:
        base = obj.name.split(".")[0]
        if base == "Screen":
            screen_src = obj
            break
    if screen_src is None:
        for obj in imported:
            if obj.parent and obj.parent.name.split(".")[0] == "TV" and obj.type == "MESH":
                if len(obj.data.vertices) <= 8:
                    screen_src = obj
                    break
    if screen_src is None:
        raise RuntimeError(f"Screen missing in FBX import: {imported_names}")

    # Capture world mesh data before deleting imports (do NOT purge before linking).
    mesh_copy = screen_src.data.copy()
    mesh_copy.name = "Screen"
    world = screen_src.matrix_world.copy()

    screen = bpy.data.objects.new("Screen", mesh_copy)
    bpy.context.scene.collection.objects.link(screen)
    screen.matrix_world = world
    screen.parent = tv
    # Keep world transform after parenting
    screen.matrix_parent_inverse = tv.matrix_world.inverted() @ world

    screen_mat = _ensure_local_screen_off()
    screen.data.materials.clear()
    screen.data.materials.append(screen_mat)

    for name in imported_names:
        obj = bpy.data.objects.get(name)
        if obj is not None:
            bpy.data.objects.remove(obj, do_unlink=True)
    _purge()

    if tv.data is not None:
        keep = [
            m
            for m in tv.data.materials
            if m is not None and m.name.split(".")[0] != "M_ScreenOff" and "Screen" not in m.name
        ]
        if not keep:
            matte = bpy.data.materials.get("M_Matte")
            if matte is not None:
                keep = [matte]
        tv.data.materials.clear()
        for m in keep:
            tv.data.materials.append(m)

    print(
        "OK Screen under TV; parent=",
        screen.parent.name if screen.parent else None,
        "TV mats=",
        [m.name if m else None for m in tv.data.materials],
        "Screen mats=",
        [m.name if m else None for m in screen.data.materials],
        "screen verts=",
        len(screen.data.vertices),
    )


def _save_keep_only(keep_roots: list[str], blend_path: str) -> None:
    bpy.ops.wm.open_mainfile(filepath=WORKING)
    keep: set[str] = set()
    for root_name in keep_roots:
        root = bpy.data.objects.get(root_name)
        if root is None:
            raise KeyError(root_name)
        keep.add(root.name)
        for child in root.children_recursive:
            keep.add(child.name)

    delete = [o.name for o in list(bpy.data.objects) if o.name not in keep]
    _delete_by_names(delete)
    os.makedirs(os.path.dirname(blend_path), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=blend_path)
    print(f"OK blend {blend_path} keep={sorted(keep)}")


def main() -> None:
    if not os.path.isfile(COFFEE_BLEND):
        raise FileNotFoundError(COFFEE_BLEND)
    if not os.path.isfile(ROOM_FBX):
        raise FileNotFoundError(ROOM_FBX)

    os.makedirs(SRC_DIR, exist_ok=True)
    os.makedirs(MODELS_DIR, exist_ok=True)
    os.makedirs("/tmp/room-recover", exist_ok=True)

    bpy.ops.wm.open_mainfile(filepath=COFFEE_BLEND)
    _import_screen_from_fbx()
    bpy.ops.wm.save_as_mainfile(filepath=WORKING)
    print("OK working", WORKING)
    for o in sorted(bpy.data.objects, key=lambda x: x.name):
        print(
            " ",
            o.name,
            "parent=",
            o.parent.name if o.parent else None,
        )

    for name in FURNITURE:
        blend_path = os.path.join(SRC_DIR, f"{name}.blend")
        _save_keep_only([name], blend_path)
        bpy.ops.wm.open_mainfile(filepath=blend_path)
        _export_selected([name], os.path.join(MODELS_DIR, f"{name}.fbx"))

    room_blend = os.path.join(SRC_DIR, "Room.blend")
    _save_keep_only(SHELL, room_blend)
    bpy.ops.wm.open_mainfile(filepath=room_blend)
    _export_selected(SHELL, os.path.join(MODELS_DIR, "Room.fbx"))

    print("DONE furniture=", FURNITURE)
    print("DONE shell=", SHELL)


if __name__ == "__main__":
    main()

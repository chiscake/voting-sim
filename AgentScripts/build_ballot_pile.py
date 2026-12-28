"""Builds the pre-cast ballot pile for the ballot box and exports it to Unity.

Run: blender -b --factory-startup --python AgentScripts/build_ballot_pile.py

Folded A4 sheets are dropped with rigid body physics (convex hull per sheet),
joined into one mesh, and covered with a low-poly heightfield used as collider.
Blender axes: X = box width, Y = box depth, Z = up; floor top is Z = 0.
"""
import math
import os
import random

import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
BLEND_PATH = os.path.join(ROOT, "Art", "Source", "Interior", "PollingStation", "BallotPile.blend")
FBX_PATH = os.path.join(ROOT, "Assets", "Art", "Interior", "PollingStation", "Models", "BallotPile.fbx")

SEED = 7
SHEET_COUNT = 52
TILT = 0.6                    # random spawn tilt, radians: makes the pile chaotic
SIM_SCALE = 10.0              # simulate 10x larger: thin paper is unstable at real size
WIDTH, HEIGHT = 0.210, 0.297  # A4
THICKNESS = 0.0008
FOLD_ANGLE = (5.0, 30.0)      # degrees between the two halves
INNER_X, INNER_Y = 0.198, 0.248  # inner half extents of the urn minus clearance
GRID_X, GRID_Y = 9, 11


def make_sheet(name, angle, material, scale):
    """A4 folded along its width: two thin slabs sharing the fold at the local X axis."""
    half_w, leaf = WIDTH * 0.5 * scale, HEIGHT * 0.5 * scale
    t = THICKNESS * scale
    verts, faces, uvs = [], [], []
    for side, uv0, uv1 in ((1, 0.5, 1.0), (-1, 0.5, 0.0)):
        half = math.radians(angle) * 0.5
        # Both halves leave the fold towards +Y and open by +-half the angle.
        direction = Vector((0, math.cos(half), side * math.sin(half)))
        normal = Vector((0, -side * math.sin(half), math.cos(half)))
        base = len(verts)
        for offset in (0.0, t):
            for x, d in ((-half_w, 0), (half_w, 0), (half_w, leaf), (-half_w, leaf)):
                verts.append(Vector((x, 0, 0)) + direction * d + normal * (offset - t * 0.5))
        quads = [(4, 5, 6, 7), (3, 2, 1, 0), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)]
        for quad in quads:
            faces.append([base + i for i in quad])
            uvs.append([(1.0 if (i % 4) in (1, 2) else 0.0, uv1 if (i % 4) in (2, 3) else uv0) for i in quad])
    # Center the geometry so the rigid body mass center is inside the wedge.
    center = sum(verts, Vector()) / len(verts)
    verts = [v - center for v in verts]

    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    layer = mesh.uv_layers.new(name="UVMap")
    for poly, poly_uvs in zip(mesh.polygons, uvs):
        for loop_index, uv in zip(poly.loop_indices, poly_uvs):
            layer.data[loop_index].uv = uv
    mesh.materials.append(material)
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def add_body(obj, kind, shape):
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    bpy.ops.rigidbody.object_add(type=kind)
    body = obj.rigid_body
    body.collision_shape = shape
    body.use_margin = True
    body.collision_margin = 0.0005 * SIM_SCALE
    body.friction = 0.3
    body.restitution = 0.0
    body.linear_damping = 0.2
    body.angular_damping = 0.3
    obj.select_set(False)
    return body


def add_wall(center, size):
    bpy.ops.mesh.primitive_cube_add(size=1, location=Vector(center) * SIM_SCALE)
    wall = bpy.context.active_object
    wall.scale = Vector(size) * SIM_SCALE
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    add_body(wall, "PASSIVE", "BOX")
    return wall


def paper_material(name, value):
    material = bpy.data.materials.new(name)
    material.diffuse_color = (value, value, value, 1)
    return material


def main():
    random.seed(SEED)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    materials = [paper_material("M_PaperA4", 0.9), paper_material("M_PaperA4_Shade", 0.72)]

    bpy.ops.rigidbody.world_add()
    world = scene.rigidbody_world
    scene.gravity = (0, 0, -9.81 * SIM_SCALE)  # keep real-time falling at the larger scale
    world.substeps_per_frame = 60
    world.solver_iterations = 30

    wall = 0.1
    walls = [add_wall((0, 0, -wall / 2), (0.6, 0.7, wall))]
    for sign in (-1, 1):
        walls.append(add_wall((sign * (INNER_X + wall / 2), 0, 3.9), (wall, 0.7, 7.8)))
        walls.append(add_wall((0, sign * (INNER_Y + wall / 2), 3.9), (0.6, wall, 7.8)))

    sheets = []
    for i in range(SHEET_COUNT):
        angle = random.uniform(*FOLD_ANGLE)
        sheet = make_sheet(f"Sheet_{i:03d}", angle, materials[i % 3 == 0], SIM_SCALE)
        yaw = random.uniform(0, math.tau)
        flip = math.pi if random.random() < 0.5 else 0.0
        # Keep the rotated 210 x 148.5 footprint inside the walls at spawn.
        half_x = abs(math.cos(yaw)) * WIDTH / 2 + abs(math.sin(yaw)) * HEIGHT / 4
        half_y = abs(math.sin(yaw)) * WIDTH / 2 + abs(math.cos(yaw)) * HEIGHT / 4
        x = random.uniform(-1, 1) * max(0.0, INNER_X - half_x - 0.008)
        y = random.uniform(-1, 1) * max(0.0, INNER_Y - half_y - 0.008)
        sheet.location = Vector((x, y, 0.05 + i * 0.045)) * SIM_SCALE
        sheet.rotation_euler = (flip + random.uniform(-TILT, TILT), random.uniform(-TILT, TILT), yaw)
        body = add_body(sheet, "ACTIVE", "CONVEX_HULL")
        body.mass = 0.05
        sheets.append(sheet)

    frames = 500
    scene.frame_end = frames
    world.point_cache.frame_end = frames
    for frame in range(1, frames + 1):
        scene.frame_set(frame)

    depsgraph = bpy.context.evaluated_depsgraph_get()
    matrices = [sheet.evaluated_get(depsgraph).matrix_world.copy() for sheet in sheets]

    bpy.ops.object.select_all(action="DESELECT")
    bpy.ops.rigidbody.world_remove()
    for obj in walls:
        bpy.data.objects.remove(obj)
    escaped = 0
    kept = []
    for sheet, matrix in zip(sheets, matrices):
        pos = matrix.translation / SIM_SCALE
        if abs(pos.x) > INNER_X or abs(pos.y) > INNER_Y or pos.z < -0.01:
            escaped += 1
            bpy.data.objects.remove(sheet)
            continue
        sheet.data.transform(matrix)
        sheet.matrix_world.identity()
        sheet.data.transform(__import__("mathutils").Matrix.Scale(1.0 / SIM_SCALE, 4))
        # Pull contact-margin overshoot back inside the glass.
        for v in sheet.data.vertices:
            v.co.x = max(-INNER_X, min(INNER_X, v.co.x))
            v.co.y = max(-INNER_Y, min(INNER_Y, v.co.y))
            v.co.z = max(0.0005, v.co.z)
        kept.append(sheet)

    for sheet in kept:
        sheet.select_set(True)
    bpy.context.view_layer.objects.active = kept[0]
    bpy.ops.object.join()
    pile = bpy.context.active_object
    pile.name = pile.data.name = "BallotPile"

    collider = build_collider(pile)

    os.makedirs(os.path.dirname(BLEND_PATH), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=BLEND_PATH)
    bpy.ops.object.select_all(action="DESELECT")
    pile.select_set(True)
    collider.select_set(True)
    bpy.ops.export_scene.fbx(
        filepath=FBX_PATH, use_selection=True, object_types={"MESH"},
        apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y",
        bake_space_transform=True, mesh_smooth_type="FACE", add_leaf_bones=False, bake_anim=False)

    zs = [v.co.z for v in pile.data.vertices]
    print(f"RESULT sheets={len(kept)} escaped={escaped} top={max(zs):.3f} "
          f"tris={sum(len(p.vertices) - 2 for p in pile.data.polygons)} "
          f"collider_top={max(v.co.z for v in collider.data.vertices):.3f} "
          f"collider_mean={sum(v.co.z for v in collider.data.vertices) / len(collider.data.vertices):.3f}")


def build_collider(pile):
    """Single-sided top surface: per grid vertex the highest paper around it, so gaps are bridged."""
    tree = BVHTree.FromObject(pile, bpy.context.evaluated_depsgraph_get())
    cell_x, cell_y = 2 * INNER_X / (GRID_X - 1), 2 * INNER_Y / (GRID_Y - 1)
    samples = 6
    verts = []
    for j in range(GRID_Y):
        for i in range(GRID_X):
            x, y = -INNER_X + i * cell_x, -INNER_Y + j * cell_y
            top = 0.005
            for a in range(-samples, samples + 1):
                for b in range(-samples, samples + 1):
                    px = x + a / samples * cell_x * 0.5
                    py = y + b / samples * cell_y * 0.5
                    hit = tree.ray_cast(Vector((px, py, 2)), Vector((0, 0, -1)))[0]
                    if hit:
                        top = max(top, hit.z)
            verts.append((x, y, top))
    faces = []
    for j in range(GRID_Y - 1):
        for i in range(GRID_X - 1):
            k = j * GRID_X + i
            faces.append((k, k + 1, k + GRID_X + 1, k + GRID_X))
    mesh = bpy.data.meshes.new("BallotPileCollider")
    mesh.from_pydata(verts, [], faces)
    collider = bpy.data.objects.new("BallotPileCollider", mesh)
    bpy.context.scene.collection.objects.link(collider)
    return collider


main()

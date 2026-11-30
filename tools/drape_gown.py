"""Drape a hospital gown over the seated patient with Blender's cloth solver and bake it.

The gown is worn with its top lowered to the waist. It is two layers, pinned at the waist: the skirt
falling over the lap, and the lowered top folded over it. The result is a static mesh, so no cloth
runs in the application.

Input is the OBJ from AuscultaVR -> Export Body For Gown Drape, in Unity coordinates.
Run: blender -b --python tools/drape_gown.py -- COLLIDER.obj OUTPUT.glb [FRAMES]
"""

import math
import sys

import bpy
import bmesh
from mathutils import Vector
from mathutils.bvhtree import BVHTree

argv = sys.argv[sys.argv.index("--") + 1:]
collider_path, output_path = argv[0], argv[1]
FRAMES = int(argv[2]) if len(argv) > 2 else 130

WAIST_Y = 0.755          # Unity height of the pinned fold.
SKIN_GAP = 0.012         # Fabric sits this far off the skin at the waist.
CLOTH_CLEARANCE = 0.012  # Kept off colliders while falling, so smoothing cannot sink it into the body.
RINGS, COLUMNS = 46, 150
SKIRT_FRONT, SKIRT_BACK = 0.56, 0.5   # Over the lap, and long enough behind to rest on the seat.
FOLD_RINGS, FOLD_LENGTH = 12, 0.11
SKIRT_SIDE_TRIM = 0.24
BACKREST_SIDE_TRIM = 0.36
MAX_EDGE = 0.035          # Longer edges are cloth the solver over-stretched into spikes.
BACKREST_TRIM_X = 0.35   # Blender x; Unity -0.35, the patient's left side.
FABRIC_THICKNESS = 0.0025
SEAT_TOP = 0.503
SEAT_MIN, SEAT_MAX = (-0.38, -0.57), (0.94, 0.17)    # Unity x, z.


def to_blender(x, y, z):
    """glTF export and glTFast import turn Blender (x, y, z) into Unity (-x, z, -y)."""
    return Vector((-x, -z, y))


def load_collider(path):
    positions, faces = [], []
    with open(path) as source:
        for line in source:
            if line.startswith("v "):
                positions.append(to_blender(*map(float, line.split()[1:4])))
            elif line.startswith("f "):
                faces.append([int(i) - 1 for i in line.split()[1:4]])
    mesh = bpy.data.meshes.new("BodyCollider")
    mesh.from_pydata(positions, [], faces)
    # The axis change mirrors the mesh, so its faces must be turned back outward.
    edit = bmesh.new()
    edit.from_mesh(mesh)
    bmesh.ops.recalc_face_normals(edit, faces=edit.faces)
    edit.to_mesh(mesh)
    edit.free()
    mesh.update()
    body = bpy.data.objects.new("BodyCollider", mesh)
    bpy.context.collection.objects.link(body)
    return body


def add_box(name, low, high):
    """Box between two Unity corners, as a cloth collider."""
    corners = [to_blender(x, y, z) for x in (low[0], high[0]) for y in (low[1], high[1]) for z in (low[2], high[2])]
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(corners, [], [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)])
    mesh.update()
    box = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(box)
    return box


def waist_ring(body):
    """A closed ring just off the skin at waist height, irregular so that it does not read as a belt."""
    bvh = BVHTree.FromObject(body, bpy.context.evaluated_depsgraph_get())
    centre = to_blender(0.0, WAIST_Y, -0.03)
    ring = []
    for column in range(COLUMNS):
        angle = column / COLUMNS * math.tau
        direction = Vector((math.cos(angle), math.sin(angle), 0.0))
        hit = bvh.ray_cast(centre + direction * 0.6, -direction, 0.7)
        radius = (hit[0] - centre).length if hit[0] is not None else 0.2
        wobble = 0.006 * math.sin(3 * angle + 0.7) + 0.004 * math.sin(7 * angle + 2.1)
        ring.append((angle, radius + SKIN_GAP + wobble))
    return centre, ring


def build_gown(centre, ring):
    """Two flared cones, already clear of the thighs, for gravity to bring down."""
    vertices, faces, uvs, pinned = [], [], [], []

    def add_layer(rings, length, rise, gathers, lift):
        first = len(vertices)
        for r in range(rings):
            t = r / (rings - 1)
            for column, (angle, radius) in enumerate(ring):
                # Gathers: the wide gown fabric bunches where it meets the waist.
                gather = 0.012 * t * math.sin(gathers * angle + column * 0.0)
                facing = (1.0 - math.sin(angle)) * 0.5    # 1 toward the patient's front, 0 behind.
                # Short at the hips, or the sides reach the raised backrest and crumple against it.
                side = math.cos(angle) ** 2
                # Shorter still toward the backrest (Blender +x, the patient's left), so the skirt
                # falls onto the seat beside the hip instead of resting on the backrest above it.
                backrest = max(0.0, math.cos(angle)) ** 2
                trim = SKIRT_SIDE_TRIM * side + BACKREST_SIDE_TRIM * backrest
                span = length if length is not None else (SKIRT_BACK + (SKIRT_FRONT - SKIRT_BACK) * facing) * (1.0 - trim)
                reach = radius + span * t + gather
                vertices.append(centre + Vector((math.cos(angle) * reach, math.sin(angle) * reach, lift + rise * t)))
                uvs.append((column / COLUMNS * 3.0, t * span / 0.5))
                if r == 0:
                    pinned.append(len(vertices) - 1)
        for r in range(rings - 1):
            for column in range(COLUMNS):
                a = first + r * COLUMNS + column
                b = first + r * COLUMNS + (column + 1) % COLUMNS
                faces.append((a, b, b + COLUMNS, a + COLUMNS))

    add_layer(RINGS, None, -0.06, 19, 0.0)
    add_layer(FOLD_RINGS, FOLD_LENGTH, 0.05, 23, 0.012)

    mesh = bpy.data.meshes.new("Gown")
    mesh.from_pydata(vertices, [], faces)
    mesh.update()
    layer = mesh.uv_layers.new(name="UVMap")
    for loop in mesh.loops:
        layer.data[loop.index].uv = uvs[loop.vertex_index]
    for polygon in mesh.polygons:
        polygon.use_smooth = True
    gown = bpy.data.objects.new("Gown", mesh)
    bpy.context.collection.objects.link(gown)
    pin = gown.vertex_groups.new(name="pin")
    pin.add(pinned, 1.0, "REPLACE")
    return gown


def simulate(gown, colliders):
    for collider in colliders:
        collider.modifiers.new("Collision", "COLLISION")
        collider.collision.thickness_outer = CLOTH_CLEARANCE
        collider.collision.use_culling = False
        collider.collision.cloth_friction = 12.0
    cloth = gown.modifiers.new("Cloth", "CLOTH")
    cloth.settings.quality = 8
    cloth.settings.mass = 0.2
    cloth.settings.tension_stiffness = 12
    cloth.settings.compression_stiffness = 12
    cloth.settings.shear_stiffness = 6
    cloth.settings.bending_stiffness = 0.6
    cloth.settings.air_damping = 2.0
    cloth.settings.tension_damping = 5
    cloth.settings.vertex_group_mass = "pin"
    cloth.settings.pin_stiffness = 1.0
    cloth.collision_settings.collision_quality = 4
    cloth.collision_settings.distance_min = CLOTH_CLEARANCE
    cloth.collision_settings.use_self_collision = True
    cloth.collision_settings.self_distance_min = 0.004
    cloth.collision_settings.self_friction = 8
    scene = bpy.context.scene
    cloth.point_cache.frame_start = 1
    cloth.point_cache.frame_end = FRAMES
    scene.frame_start, scene.frame_end = 1, FRAMES
    for frame in range(1, FRAMES + 1):
        scene.frame_set(frame)
        if frame % 10 == 0:
            print("frame", frame, flush=True)
    bpy.context.view_layer.objects.active = gown
    gown.select_set(True)
    bpy.ops.object.modifier_apply(modifier=cloth.name)


def trim_at_backrest(gown):
    """Fabric pressed against the raised backrest crumples into strips, so end it just before there."""
    edit = bmesh.new()
    edit.from_mesh(gown.data)
    # A plane cut leaves a straight hem; deleting whole vertices would leave a sawtooth.
    bmesh.ops.bisect_plane(edit, geom=edit.verts[:] + edit.edges[:] + edit.faces[:], dist=1e-5,
                           plane_co=(BACKREST_TRIM_X, 0.0, 0.0), plane_no=(1.0, 0.0, 0.0), clear_outer=True)
    stretched = [f for f in edit.faces if any(e.calc_length() > MAX_EDGE for e in f.edges)]
    bmesh.ops.delete(edit, geom=stretched, context="FACES")
    bmesh.ops.delete(edit, geom=[v for v in edit.verts if not v.link_faces], context="VERTS")
    print("REMOVED STRETCHED FACES", len(stretched))
    edit.to_mesh(gown.data)
    edit.free()


def finish(gown):
    """Smooth stray solver noise, and leave one object with no pin group."""
    smooth = gown.modifiers.new("Smooth", "SMOOTH")
    smooth.factor = 0.5
    smooth.iterations = 6
    bpy.ops.object.modifier_apply(modifier=smooth.name)
    gown.vertex_groups.clear()
    trim_at_backrest(gown)
    # Real fabric has thickness; a single sheet shows its edges as ragged lines.
    bpy.context.view_layer.objects.active = gown
    solid = gown.modifiers.new("Thickness", "SOLIDIFY")
    solid.thickness = FABRIC_THICKNESS
    solid.offset = 1.0
    # Even offset spikes out at sharp folds; clamping keeps the shell within the fold.
    solid.use_even_offset = False
    solid.thickness_clamp = 1.0
    bpy.ops.object.modifier_apply(modifier=solid.name)
    bounds = [gown.matrix_world @ Vector(c) for c in gown.bound_box]
    print("GOWN Z", min(c.z for c in bounds), max(c.z for c in bounds), "VERTS", len(gown.data.vertices))
    bpy.ops.object.select_all(action="DESELECT")
    gown.select_set(True)
    bpy.ops.export_scene.gltf(filepath=output_path, export_format="GLB", use_selection=True, export_apply=False,
                              export_animations=False, export_materials="NONE", export_yup=True)


for existing in list(bpy.data.objects):
    bpy.data.objects.remove(existing)
body = load_collider(collider_path)
seat = add_box("Seat", (SEAT_MIN[0], 0.2, SEAT_MIN[1]), (SEAT_MAX[0], SEAT_TOP, SEAT_MAX[1]))
back = add_box("Back", (-1.0, 0.2, SEAT_MIN[1]), (-0.36, 0.78, SEAT_MAX[1]))
centre, ring = waist_ring(body)
gown = build_gown(centre, ring)
simulate(gown, [body, seat, back])
finish(gown)

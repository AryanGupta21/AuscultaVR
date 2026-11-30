"""Bake stage1.blend to PatientBody.glb: targets and helpers baked, outfit cut down to shorts.

Run: blender -b OUTPUT_DIR/stage1.blend --python tools/export_patient_body.py -- OUTPUT_DIR
"""
import bpy, bmesh, sys, os
argv = sys.argv[sys.argv.index("--") + 1:]
out = argv[0]
from bl_ext.user_default.mpfb.services.targetservice import TargetService
from bl_ext.user_default.mpfb.services.exportservice import ExportService
body = bpy.data.objects["Human"]
rig = bpy.data.objects["Human.rig"]
bpy.ops.object.select_all(action="DESELECT")
# Clothes add a mask that hides the skin beneath them. Only shorts are kept, under the gown, so the
# whole body must stay.
WAIST, ABOVE_KNEE = 1.03, 0.62
for modifier in [m for m in body.modifiers if m.type == "MASK" and m.name != "Hide helpers"]:
    body.modifiers.remove(modifier)
TargetService.bake_targets(body)
ExportService.bake_modifiers_remove_helpers(body, bake_masks=True, remove_helpers=True)
clothes = bpy.data.objects["Human.male_casualsuit04"]
bm = bmesh.new(); bm.from_mesh(clothes.data)
bmesh.ops.delete(bm, geom=[v for v in bm.verts if not ABOVE_KNEE < (clothes.matrix_world @ v.co).z <= WAIST], context="VERTS")
bm.to_mesh(clothes.data); bm.free()
print("BODY VERTS", len(body.data.vertices), "TRIS", sum(len(p.vertices) - 2 for p in body.data.polygons), "SK", bool(body.data.shape_keys), [m.name for m in body.modifiers])
print("Z RANGE", min((body.matrix_world @ v.co).z for v in body.data.vertices), max((body.matrix_world @ v.co).z for v in body.data.vertices))
for o in bpy.data.objects:
    if o.type == "MESH":
        print(o.name, [m.type for m in o.modifiers], "sk", bool(o.data.shape_keys))
bpy.ops.object.select_all(action="SELECT")
bpy.ops.export_scene.gltf(filepath=os.path.join(out, "PatientBody.glb"), export_format="GLB", use_selection=True, export_apply=False,
    export_animations=False, export_morph=False, export_skins=True, export_image_format="NONE", export_materials="EXPORT", export_yup=True)

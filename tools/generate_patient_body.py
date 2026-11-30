"""Generate the MakeHuman patient in Blender with MPFB and save stage1.blend.

Run: blender -b --python tools/generate_patient_body.py -- ASSET_PACK_DIR OUTPUT_DIR
"""
import bpy, bmesh, sys, os, json, addon_utils
argv = sys.argv[sys.argv.index("--") + 1:]
assets, out = argv[0], argv[1]  # asset pack folder, output folder
from bl_ext.user_default.mpfb.services.humanservice import HumanService
from bl_ext.user_default.mpfb.services.targetservice import TargetService
from bl_ext.user_default.mpfb.services.exportservice import ExportService

macro = TargetService.get_default_macro_info_dict()
macro.update(gender=1.0, age=0.6, muscle=0.42, weight=0.38, proportions=0.62, height=0.55)
macro["race"] = {"asian": 0.45, "caucasian": 0.45, "african": 0.10}
for o in list(bpy.data.objects): bpy.data.objects.remove(o)
body = HumanService.create_human(macro_detail_dict=macro)
rig = HumanService.add_builtin_rig(body, "game_engine")
HumanService.set_character_skin(f"{assets}/skins/middleage_asian_male/middleage_asian_male.mhmat", body, skin_type="MAKESKIN")
parts = [("Eyes", "eyes/high-poly/high-poly.mhclo"), ("Eyebrows", "eyebrows/eyebrow001/eyebrow001.mhclo"),
         ("Eyelashes", "eyelashes/eyelashes01/eyelashes01.mhclo"), ("Teeth", "teeth/teeth_base/teeth_base.mhclo"),
         ("Tongue", "tongue/tongue01/tongue01.mhclo"), ("Hair", "hair/short04/short04.mhclo"),
         ("Clothes", "clothes/male_casualsuit04/male_casualsuit04.mhclo")]
objects = {}
for kind, path in parts:
    objects[kind] = HumanService.add_mhclo_asset(os.path.join(assets, path), body, asset_type=kind, subdiv_levels=0, material_type="MAKESKIN")
print("OBJECTS", [(o.name, o.type, len(o.data.vertices) if o.type == "MESH" else 0, [m.name for m in o.data.materials] if o.type == "MESH" else None) for o in bpy.data.objects])
print("BONES", [b.name for b in rig.data.bones])
print("HEAD", {n: list(rig.data.bones[n].head_local) for n in ("pelvis", "spine_01", "head")})
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(out, "stage1.blend"))

# Driver arms - quick Workbench look at the current DriverArms scene (geometry check during modelling).
import bpy, math, os
from mathutils import Vector

OUT = os.environ.get("TEMP", "c:/temp").replace("\\", "/") + "/claude/afd773e032fc23a9/531421c1-c759-481d-9248-fff2956d7a9c/scratchpad/"
sc = bpy.data.scenes["DriverArms"]
C0 = Vector((0.0, -0.50, -0.20))
SHOTS = globals().get("QV_SHOTS", [
    ("qv_fp", C0 + Vector((0, 0.55, 0.40)), C0 + Vector((0, 0, -0.02)), 18),
    ("qv_34", C0 + Vector((0.55, -0.35, 0.30)), C0 + Vector((0.12, 0, 0)), 35),
    ("qv_hand", C0 + Vector((0.40, 0.06, 0.12)), C0 + Vector((0.20, 0.0, 0.0)), 50),
    ("qv_hand_front", C0 + Vector((0.22, -0.30, 0.05)), C0 + Vector((0.19, 0.0, 0.0)), 50),
    ("qv_driver", C0 + Vector((0.0, 0.55, 0.40)), C0 + Vector((0.19, 0.0, 0.0)), 55),
])
cam = bpy.data.objects.get("QV_Cam") or bpy.data.objects.new("QV_Cam", bpy.data.cameras.new("QV_Cam"))
if cam.name not in sc.collection.objects:
    sc.collection.objects.link(cam)
sc.camera = cam
sc.render.engine = "BLENDER_WORKBENCH"
sh = sc.display.shading
sh.light = "STUDIO"
sh.color_type = globals().get("QV_COLOR", "OBJECT")
sh.show_cavity = False
sh.show_backface_culling = True
sc.render.resolution_x = sc.render.resolution_y = 640
sc.render.resolution_percentage = 100
sc.render.image_settings.file_format = "PNG"
cols = {"DA_Hand": (0.80, 0.60, 0.50, 1), "DA_Sleeve": (0.25, 0.28, 0.36, 1), "HELPER": (0.12, 0.12, 0.12, 1),
        "DriverArm": (0.8, 0.6, 0.5, 1)}
for ob in sc.objects:
    for k, c in cols.items():
        if ob.name.startswith(k):
            ob.color = c
res = []
win = bpy.context.window
old = win.scene if win else None
if win:
    win.scene = sc
try:
    for name, pos, tgt, lens in SHOTS:
        cam.location = pos
        cam.rotation_euler = (tgt - pos).to_track_quat("-Z", "Y").to_euler()
        cam.data.lens = lens
        cam.data.clip_start = 0.01
        sc.render.filepath = OUT + name + ".png"
        bpy.ops.render.render(write_still=True)
        res.append(sc.render.filepath)
finally:
    if win:
        win.scene = old
print("\n".join(res))

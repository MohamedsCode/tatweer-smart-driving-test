# Driver arms - deformation test: pose elbow / wrist, Workbench renders to the scratchpad, then back to rest.
import bpy, math
from mathutils import Vector, Euler

OUT = "C:/Users/MOHAME~1/AppData/Local/Temp/claude/afd773e032fc23a9/531421c1-c759-481d-9248-fff2956d7a9c/scratchpad/"
sc = bpy.data.scenes["DriverArms"]
arm = bpy.data.objects["DriverArmsRig"]
POSES = [("elbow_open", {"Forearm.L": (-45, 0, 0)}), ("elbow_close", {"Forearm.L": (40, 0, 0)}),
         ("wrist_flex", {"Hand.L": (-30, 0, 0)}), ("wrist_ext", {"Hand.L": (30, 0, 0)}),
         ("wrist_dev", {"Hand.L": (0, 0, 28)}), ("wrist_dev2", {"Hand.L": (0, 0, -28)}),
         ("hand_twist", {"Hand.L": (0, 60, 0)}), ("right_elbow", {"Forearm.R": (40, 0, 0), "Hand.R": (-25, 0, 0)})]
cam = bpy.data.objects.get("QV_Cam") or bpy.data.objects.new("QV_Cam", bpy.data.cameras.new("QV_Cam"))
if cam.name not in sc.collection.objects:
    sc.collection.objects.link(cam)
sc.camera = cam
sc.render.engine = "BLENDER_WORKBENCH"
sc.display.shading.light = "STUDIO"
sc.display.shading.color_type = "MATERIAL"
sc.display.shading.show_backface_culling = True
sc.render.resolution_x = sc.render.resolution_y = 420
sc.render.image_settings.file_format = "PNG"
hide = [o for o in sc.objects if o.name in ("HELPER_RefWheel",)]
for o in hide:
    o.hide_render = True
res = []
win = bpy.context.window
old = win.scene
win.scene = sc
try:
    for name, rots in POSES:
        for pb in arm.pose.bones:
            pb.rotation_mode = "XYZ"
            pb.rotation_euler = (0, 0, 0)
        for b, r in rots.items():
            arm.pose.bones[b].rotation_euler = Euler([math.radians(a) for a in r])
        bpy.context.view_layer.update()
        focus = arm.matrix_world @ arm.pose.bones["Forearm.R" if "right" in name else ("Hand.L" if "wrist" in name or "twist" in name else "Forearm.L")].head
        for view, off, lens in (("a", Vector((0.45, 0.10, 0.05)), 45), ("b", Vector((-0.05, 0.12, 0.45)), 45)):
            cam.location = focus + off
            cam.rotation_euler = (focus - cam.location).to_track_quat("-Z", "Y").to_euler()
            cam.data.lens = lens
            cam.data.clip_start = 0.01
            sc.render.filepath = OUT + "pose_%s_%s.png" % (name, view)
            bpy.ops.render.render(write_still=True)
            res.append(sc.render.filepath)
finally:
    for pb in arm.pose.bones:
        pb.rotation_euler = (0, 0, 0)
    for o in hide:
        o.hide_render = False
    win.scene = old
print("\n".join(res))

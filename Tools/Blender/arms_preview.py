# Driver arms - CPU (Cycles) preview renders of the DriverArms scene into the session scratchpad (never the project).
import bpy, math, os
from mathutils import Vector

OUT = globals().get("PREVIEW_OUT", "C:/Users/MOHAME~1/AppData/Local/Temp/claude/afd773e032fc23a9/531421c1-c759-481d-9248-fff2956d7a9c/scratchpad/")
sc = bpy.data.scenes["DriverArms"]
wheel = bpy.data.objects["HELPER_RefWheel"]
C0 = sum((wheel.matrix_world @ v.co for v in wheel.data.vertices), Vector()) / len(wheel.data.vertices)
SHOTS = globals().get("PREVIEW_SHOTS", [
    ("arms_firstperson", C0 + Vector((0, 0.55, 0.40)), C0 + Vector((0, 0.0, -0.04)), 17, (900, 700)),
    ("arms_threequarter", C0 + Vector((0.50, -0.42, 0.36)), C0 + Vector((0.0, 0.02, -0.02)), 30, (900, 700)),
    ("arms_hand_closeup", C0 + Vector((0.36, 0.20, 0.17)), C0 + Vector((0.19, 0.0, 0.0)), 55, (800, 800)),
])


def mat(name, col, rough):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes.get("Principled BSDF")
    b.inputs["Base Color"].default_value = (*col, 1)
    b.inputs["Roughness"].default_value = rough
    return m


wheel.data.materials.clear()
wheel.data.materials.append(mat("PREVIEW_Rim", (0.025, 0.024, 0.023), 0.55))
cam = bpy.data.objects.get("PREVIEW_Cam") or bpy.data.objects.new("PREVIEW_Cam", bpy.data.cameras.new("PREVIEW_Cam"))
if cam.name not in sc.collection.objects:
    sc.collection.objects.link(cam)
sc.camera = cam
sun = bpy.data.objects.get("PREVIEW_Sun") or bpy.data.objects.new("PREVIEW_Sun", bpy.data.lights.new("PREVIEW_Sun", "SUN"))
if sun.name not in sc.collection.objects:
    sc.collection.objects.link(sun)
sun.data.energy = 3.2
sun.data.angle = math.radians(3)
sun.rotation_euler = (math.radians(40), math.radians(10), math.radians(150))
w = bpy.data.worlds.get("DA_World") or bpy.data.worlds.new("DA_World")
sc.world = w
w.use_nodes = True
bg = w.node_tree.nodes.get("Background")
bg.inputs[0].default_value = (0.55, 0.62, 0.72, 1)
bg.inputs[1].default_value = 0.8
sc.render.engine = "CYCLES"
sc.cycles.device = "CPU"
sc.cycles.samples = 48
sc.cycles.use_denoising = True
try:
    sc.cycles.denoiser = "OPENIMAGEDENOISE"
except Exception:
    pass
sc.view_settings.view_transform = "AgX" if "AgX" in [i.identifier for i in sc.view_settings.bl_rna.properties["view_transform"].enum_items] else "Filmic"
sc.render.resolution_percentage = 100
sc.render.image_settings.file_format = "PNG"
res = []
win = bpy.context.window
old = win.scene if win else None
if win:
    win.scene = sc
try:
    for name, pos, tgt, lens, (rx, ry) in SHOTS:
        cam.location = pos
        cam.rotation_euler = (tgt - pos).to_track_quat("-Z", "Y").to_euler()
        cam.data.lens = lens
        cam.data.clip_start = 0.01
        sc.render.resolution_x, sc.render.resolution_y = rx, ry
        sc.render.filepath = OUT + name + ".png"
        bpy.ops.render.render(write_still=True)
        res.append(sc.render.filepath)
finally:
    if win:
        win.scene = old
print("\n".join(res))

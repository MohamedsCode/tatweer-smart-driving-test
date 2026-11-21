# Road sign kit - CPU preview renders (Cycles on the CPU only: the GPU is shared with the Unity editor).
# Lays the SIGN_* objects out for the preview, renders, then puts every sign back at the world origin.
import bpy, math, os
from mathutils import Vector

ROOT = "c:/UnityProjects/VRRR/"
OUT = ROOT + "Artifacts/Signs/"
SCENE = "SignKit"
SHOTS = os.environ.get("SIGNKIT_SHOTS", "overview,signs,arabic,back").split(",")

LAYOUT = {"SIGN_Way_Corniche": (-3.6, 5.0, 4.0), "SIGN_Way_Waterfront": (3.6, 5.0, 4.0),
          "SIGN_Stop": (-2.6, 0, 2.2), "SIGN_Speed_60": (-1.3, 0, 2.2), "SIGN_Speed_70": (0.0, 0, 2.2),
          "SIGN_Speed_80": (1.3, 0, 2.2), "SIGN_PedCrossing": (2.6, 0, 2.2)}


def prev_obj(sc, name, verts, faces, color):
    ob = bpy.data.objects.get(name)
    if ob: bpy.data.objects.remove(ob, do_unlink=True)
    me = bpy.data.meshes.new(name); me.from_pydata(verts, [], faces)
    ob = bpy.data.objects.new(name, me); sc.collection.objects.link(ob)
    m = bpy.data.materials.get(name + "_M") or bpy.data.materials.new(name + "_M"); m.use_nodes = True
    m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (*color, 1)
    m.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = .6
    me.materials.append(m)
    return ob


def stage(sc):
    # ground + preview poles (not exported: PREVIEW_ prefix, scene collection only)
    prev_obj(sc, "PREVIEW_Ground", [(-40, -40, 0), (40, -40, 0), (40, 40, 0), (-40, 40, 0)], [(0, 1, 2, 3)], (0.42, 0.40, 0.37))
    for name, (x, y, z) in LAYOUT.items():
        if "Way" in name: continue
        seg, r, ay = 12, .04, y + .055
        v, f = [], []
        for i in range(seg):
            a = 2 * math.pi * i / seg
            v += [(x + r * math.cos(a), ay + r * math.sin(a), 0), (x + r * math.cos(a), ay + r * math.sin(a), z + .5)]
        for i in range(seg):
            j = (i + 1) % seg
            f.append((2 * i, 2 * j, 2 * j + 1, 2 * i + 1))
        prev_obj(sc, "PREVIEW_Pole_" + name, v, f, (0.33, 0.34, 0.35))
    cam = bpy.data.objects.get("PREVIEW_Cam")
    if not cam:
        cam = bpy.data.objects.new("PREVIEW_Cam", bpy.data.cameras.new("PREVIEW_Cam")); sc.collection.objects.link(cam)
    sc.camera = cam
    sun = bpy.data.objects.get("PREVIEW_Sun")
    if not sun:
        sun = bpy.data.objects.new("PREVIEW_Sun", bpy.data.lights.new("PREVIEW_Sun", "SUN")); sc.collection.objects.link(sun)
    sun.data.energy = 3.5; sun.data.angle = math.radians(2)
    sun.rotation_euler = (math.radians(50), 0, math.radians(-25))
    w = bpy.data.worlds.get("SignKitWorld") or bpy.data.worlds.new("SignKitWorld"); sc.world = w; w.use_nodes = True
    bg = w.node_tree.nodes.get("Background"); bg.inputs[0].default_value = (0.62, 0.74, 0.90, 1); bg.inputs[1].default_value = 0.9
    sc.render.engine = "CYCLES"; sc.cycles.device = "CPU"; sc.cycles.samples = 24; sc.cycles.use_denoising = True
    try: sc.cycles.denoiser = "OPENIMAGEDENOISE"
    except Exception: pass
    sc.view_settings.view_transform = "Standard"
    sc.render.resolution_percentage = 100
    return cam


def aim(cam, target, pos, lens):
    cam.data.lens = lens; cam.location = Vector(pos)
    cam.rotation_euler = (Vector(target) - cam.location).to_track_quat("-Z", "Y").to_euler()


def render(sc, path, w, h):
    sc.render.resolution_x, sc.render.resolution_y = w, h
    sc.render.filepath = path
    win = bpy.context.window
    if win is not None:
        old = win.scene; win.scene = sc
        try: bpy.ops.render.render(write_still=True)
        finally: win.scene = old
    else:
        with bpy.context.temp_override(scene=sc):
            bpy.ops.render.render(write_still=True)


def run():
    os.makedirs(OUT, exist_ok=True)
    sc = bpy.data.scenes[SCENE]
    cam = stage(sc)
    for name, loc in LAYOUT.items(): bpy.data.objects[name].location = loc
    done = []
    try:
        if "overview" in SHOTS:
            aim(cam, (0, 2.5, 2.6), (-3.0, -13.5, 3.4), 30); render(sc, OUT + "kit_overview.png", 800, 500); done.append("overview")
        if "signs" in SHOTS:       # stop + speed 60 close-up
            aim(cam, (-1.95, 0, 2.2), (-1.95, -3.3, 2.2), 50); render(sc, OUT + "kit_closeup.png", 800, 400); done.append("signs")
        if "arabic" in SHOTS:      # Corniche board top half: Arabic shaping check
            aim(cam, (-3.6, 5.0, 4.45), (-3.6, 2.2, 4.45), 50); render(sc, OUT + "kit_closeup_arabic.png", 800, 400); done.append("arabic")
        if "back" in SHOTS:        # rolled rim + pole clamps
            aim(cam, (-1.3, 0, 2.2), (-0.1, 1.5, 2.45), 50); render(sc, OUT + "kit_back.png", 800, 500); done.append("back")
    finally:
        for name in LAYOUT: bpy.data.objects[name].location = (0, 0, 0)
    return "rendered " + ", ".join(done)


print(run())

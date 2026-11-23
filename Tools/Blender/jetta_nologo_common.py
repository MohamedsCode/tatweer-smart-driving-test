# Shared helpers for the Jetta steering-wheel logo removal (background Blender only).
import bpy, bmesh, os
from mathutils import Vector

SRC = r"C:\UnityProjects\VRRR\Assets\Driving\ThirdParty\volkswagen_jetta_gli_2025\scene.gltf"
DST_DIR = r"C:\UnityProjects\VRRR\ThirdPartyWork\jetta_nologo"
SCR = r"C:\Users\MOHAME~1\AppData\Local\Temp\claude\afd773e032fc23a9\531421c1-c759-481d-9248-fff2956d7a9c\scratchpad\jnl"
os.makedirs(SCR, exist_ok=True)

HUB_C = Vector((-0.350, 0.355, 0.918))   # logo centre (world, Blender Z-up)


def fresh_import(path=SRC):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=path)


def components(obj):
    bm = bmesh.new(); bm.from_mesh(obj.data); bm.faces.ensure_lookup_table()
    seen = set(); comps = []
    for f in bm.faces:
        if f.index in seen: continue
        stack = [f]; seen.add(f.index); fl = []
        while stack:
            g = stack.pop(); fl.append(g.index)
            for e in g.edges:
                for h in e.link_faces:
                    if h.index not in seen:
                        seen.add(h.index); stack.append(h)
        comps.append(fl)
    return bm, comps


def setup_render(cam_target, cam_dir, dist=0.22, res=640, name="shot", lens=50, samples=48):
    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'
    sc.cycles.device = 'CPU'
    sc.cycles.samples = samples
    sc.cycles.use_denoising = True
    try: sc.cycles.denoiser = 'OPENIMAGEDENOISE'
    except Exception: pass
    sc.render.resolution_x = res; sc.render.resolution_y = res
    sc.render.resolution_percentage = 100
    sc.render.image_settings.file_format = 'PNG'
    if sc.world is None:
        sc.world = bpy.data.worlds.new("W")
    sc.world.use_nodes = True
    bg = sc.world.node_tree.nodes.get("Background")
    bg.inputs[0].default_value = (0.55, 0.58, 0.62, 1); bg.inputs[1].default_value = 1.0
    cam = bpy.data.objects.get("JNL_Cam")
    if cam is None:
        cam = bpy.data.objects.new("JNL_Cam", bpy.data.cameras.new("JNL_Cam"))
        sc.collection.objects.link(cam)
    cam.data.lens = lens; cam.data.clip_start = 0.005
    d = Vector(cam_dir).normalized()
    cam.location = Vector(cam_target) + d * dist
    cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler()
    sc.camera = cam
    lt = bpy.data.objects.get("JNL_Light")
    if lt is None:
        ld = bpy.data.lights.new("JNL_Light", 'AREA'); ld.energy = 6; ld.size = 0.3
        lt = bpy.data.objects.new("JNL_Light", ld); sc.collection.objects.link(lt)
    up = Vector((0, 0, 1))
    lt.location = Vector(cam_target) + d * 0.35 + up * 0.25 + Vector((0.15, 0, 0))
    lt.rotation_euler = (Vector(cam_target) - lt.location).to_track_quat('-Z', 'Y').to_euler()
    sc.render.filepath = os.path.join(SCR, name + ".png")
    return cam


def hide_except(keep_names):
    """Hide the car body shell etc. from render so the camera sees the wheel (render visibility only)."""
    for o in bpy.data.objects:
        if o.type == 'MESH' and o.name not in keep_names:
            o.hide_render = True

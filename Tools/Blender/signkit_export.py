# Road sign kit - save the editable source (ArtSource/Blender/SignKit.blend, SignKit scene only) and export the FBX.
# FBX settings are the architecture kit's (adkit_export.py): Blender -Y front ends up facing Unity +Z, metres, scale 1.
import bpy, os

ROOT = "c:/UnityProjects/VRRR/"
OUT_DIR = ROOT + "Assets/Driving/World/Signs/"
SRC = ROOT + "ArtSource/Blender/SignKit.blend"
NAMES = ["SIGN_Stop", "SIGN_Speed_60", "SIGN_Speed_70", "SIGN_Speed_80", "SIGN_PedCrossing", "SIGN_Way_Corniche", "SIGN_Way_Waterfront"]


def run():
    os.makedirs(OUT_DIR, exist_ok=True)
    sc = bpy.data.scenes["SignKit"]
    obs = [bpy.data.objects[n] for n in NAMES]
    for ob in obs:                              # export-ready: identity transforms at the origin
        ob.location = (0, 0, 0); ob.rotation_euler = (0, 0, 0); ob.scale = (1, 1, 1)
    win = bpy.context.window
    old = win.scene if win else None
    if win: win.scene = sc
    try:
        vl = sc.view_layers[0]
        for o in sc.objects: o.select_set(False, view_layer=vl)
        for o in obs: o.select_set(True, view_layer=vl)
        vl.objects.active = obs[0]
        with bpy.context.temp_override(scene=sc, view_layer=vl, selected_objects=obs, active_object=obs[0]):
            bpy.ops.export_scene.fbx(filepath=OUT_DIR + "SignKit.fbx", use_selection=True, object_types={"MESH"},
                                     apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y",
                                     bake_space_transform=True, mesh_smooth_type="FACE", use_triangles=True,
                                     colors_type="SRGB", use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False,
                                     path_mode="STRIP")
    finally:
        if win: win.scene = old
    # editable source: only the SignKit scene and what it uses (the running session / AbuDhabiKit.blend are untouched)
    ids = {sc} | set(obs) | {bpy.data.materials["SignKit_VC"]}
    bpy.data.libraries.write(SRC, ids, fake_user=True, compress=True)
    with bpy.data.libraries.load(SRC) as (src, _):
        content = f"scenes {src.scenes}, objects {len(src.objects)}, meshes {len(src.meshes)}"
    tris = {o.name: len(o.data.polygons) for o in obs}
    return f"exported {OUT_DIR}SignKit.fbx ({os.path.getsize(OUT_DIR + 'SignKit.fbx')} bytes)\nsaved {SRC}: {content}\n{tris}"


print(run())

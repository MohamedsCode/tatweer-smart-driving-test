# Driver arms - export the Unity FBX (armature + 2 skinned meshes, no helper wheel / cameras / lights) and save the
# editable source .blend (DriverArms scene only; the running session's other scenes are untouched).
# Then re-imports the FBX raw (no axis conversion) into a throw-away scene to verify the socket frames in FBX space.
import bpy, os, math
from mathutils import Vector, Matrix

ROOT = "c:/UnityProjects/VRRR/"
OUT_DIR = ROOT + "Assets/Driving/Characters/DriverArms/"
FBX = OUT_DIR + "DriverArms.fbx"
SRC = ROOT + "ArtSource/Blender/DriverArms.blend"
sc = bpy.data.scenes["DriverArms"]
arm = bpy.data.objects["DriverArmsRig"]
meshes = [bpy.data.objects["DriverArm.L"], bpy.data.objects["DriverArm.R"]]


def export():
    os.makedirs(OUT_DIR, exist_ok=True)
    for pb in arm.pose.bones:
        pb.location = (0, 0, 0)
        pb.rotation_quaternion = (1, 0, 0, 0)
        pb.rotation_euler = (0, 0, 0)
        pb.scale = (1, 1, 1)
    obs = [arm] + meshes
    win = bpy.context.window
    old = win.scene
    win.scene = sc
    vl = sc.view_layers[0]
    try:
        for o in vl.objects:
            o.select_set(False)
        for o in obs:
            o.select_set(True)
        vl.objects.active = arm
        with bpy.context.temp_override(window=win, scene=sc, view_layer=vl, selected_objects=obs, active_object=arm):
            bpy.ops.export_scene.fbx(filepath=FBX, use_selection=True, object_types={"ARMATURE", "MESH"},
                                     apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", global_scale=1.0,
                                     axis_forward="-Z", axis_up="Y", bake_space_transform=True,
                                     mesh_smooth_type="FACE", use_tspace=True, use_triangles=False,
                                     use_mesh_modifiers=False, colors_type="NONE", add_leaf_bones=False,
                                     primary_bone_axis="Y", secondary_bone_axis="X", use_armature_deform_only=False,
                                     armature_nodetype="NULL", bake_anim=False, path_mode="STRIP",
                                     embed_textures=False)
    finally:
        win.scene = old
    ids = {sc} | {o for o in sc.objects if not o.name.startswith(("QV_", "PREVIEW_"))}
    ids |= {o.data for o in ids if hasattr(o, "data") and o.data is not None}
    for o in meshes:
        ids |= {m for m in o.data.materials if m}
    for m in list(ids):
        if isinstance(m, bpy.types.Material) and m.node_tree:
            ids |= {n.image for n in m.node_tree.nodes if n.type == "TEX_IMAGE" and n.image}
    if sc.world:
        ids.add(sc.world)
    os.makedirs(os.path.dirname(SRC), exist_ok=True)
    bpy.data.libraries.write(SRC, ids, fake_user=True, compress=True, path_remap="RELATIVE_ALL")
    return os.path.getsize(FBX), os.path.getsize(SRC)


def verify():
    """import the FBX with no axis conversion into a temp scene; report socket frames in FBX space"""
    tmp = bpy.data.scenes.new("DA_FBXCheck")
    win = bpy.context.window
    old = win.scene
    win.scene = tmp
    lines = []
    before = set(bpy.data.objects)
    try:
        with bpy.context.temp_override(window=win, scene=tmp, view_layer=tmp.view_layers[0]):
            bpy.ops.import_scene.fbx(filepath=FBX, use_manual_orientation=True, axis_forward="Y", axis_up="Z",
                                     global_scale=1.0, automatic_bone_orientation=False, ignore_leaf_bones=False)
        new = [o for o in bpy.data.objects if o not in before]
        a = [o for o in new if o.type == "ARMATURE"][0]
        lines.append("imported objects: %s" % sorted(o.name for o in new))
        for o in sorted(new, key=lambda o: o.name):
            lines.append("node %s parent %s loc %s rot %s scale %s" % (
                o.name, o.parent.name if o.parent else None, tuple(round(v, 4) for v in o.location),
                tuple(round(math.degrees(r), 2) for r in o.rotation_euler), tuple(round(v, 4) for v in o.scale)))
        lines.append("bones %d, meshes %s" % (len(a.data.bones),
                                              [(o.name, len(o.data.polygons), len(o.vertex_groups)) for o in new if o.type == "MESH"]))
        for bname in ("GripSocket.L", "GripSocket.R", "Shoulder.L", "Hand.L"):
            m = a.matrix_world @ a.data.bones[bname].matrix_local
            lines.append("%s head %s X %s Y %s Z %s" % (bname, tuple(round(v, 4) for v in m.translation),
                                                     tuple(round(v, 3) for v in m.col[0][:3]),
                                                     tuple(round(v, 3) for v in m.col[1][:3]),
                                                     tuple(round(v, 3) for v in m.col[2][:3])))
    finally:
        for o in [o for o in bpy.data.objects if o not in before]:
            d = o.data
            bpy.data.objects.remove(o, do_unlink=True)
            if d is not None and d.users == 0:
                if isinstance(d, bpy.types.Mesh):
                    bpy.data.meshes.remove(d)
                elif isinstance(d, bpy.types.Armature):
                    bpy.data.armatures.remove(d)
        for m in [m for m in bpy.data.materials if m.users == 0 and m.name.startswith("DriverArms_") and "." in m.name]:
            bpy.data.materials.remove(m)
        win.scene = old
        bpy.data.scenes.remove(tmp)
    return lines


sizes = export()
print("fbx %d bytes, blend %d bytes" % sizes)
print("\n".join(verify()))

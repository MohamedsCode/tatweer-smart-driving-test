# Driver arms - remove the DriverArms build scene and its data from the running Blender session (the saved
# ArtSource/Blender/DriverArms.blend is the editable source; rebuild with arms_build.py).
import bpy
SRC = "c:/UnityProjects/VRRR/ArtSource/Blender/DriverArms.blend"
with bpy.data.libraries.load(SRC) as (src, _):
    content = "saved blend has scenes %s, objects %s, images %d, materials %s" % (src.scenes, sorted(src.objects), len(src.images), src.materials)
sc = bpy.data.scenes.get("DriverArms")
if sc:
    for ob in list(sc.collection.objects):
        bpy.data.objects.remove(ob, do_unlink=True)
    bpy.data.scenes.remove(sc)
for coll, prefixes in ((bpy.data.meshes, ("DriverArm", "HELPER_", "DA_")), (bpy.data.armatures, ("DriverArmsRig",)),
                       (bpy.data.materials, ("DriverArms_", "DA_", "PREVIEW_Rim")), (bpy.data.images, ("DriverArms_", "DA_")),
                       (bpy.data.cameras, ("QV_Cam", "PREVIEW_Cam")), (bpy.data.lights, ("PREVIEW_Sun",)),
                       (bpy.data.worlds, ("DA_World",))):
    for d in list(coll):
        if d.name.startswith(prefixes) and d.users == 0:
            coll.remove(d)
print(content)
print("left in session:", [s.name for s in bpy.data.scenes])

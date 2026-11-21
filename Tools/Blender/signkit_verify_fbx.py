# Road sign kit - re-import the exported FBX into a throw-away scene and compare names, triangle counts, bounds
# and vertex colours with the source objects, then delete the scene again.
import bpy
from mathutils import Vector

FBX = "c:/UnityProjects/VRRR/Assets/Driving/World/Signs/SignKit.fbx"
tmp = bpy.data.scenes.new("SignKit_FBXCheck")
win = bpy.context.window
old = win.scene; win.scene = tmp
rep = []
try:
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=FBX, axis_forward="-Z", axis_up="Y")
    new = [o for o in bpy.data.objects if o not in before]
    for o in sorted(new, key=lambda o: o.name):
        src = bpy.data.objects.get(o.name.split(".")[0])
        bb = [o.matrix_world @ Vector(c) for c in o.bound_box]
        mn = tuple(round(min(v[i] for v in bb), 3) for i in range(3)); mx = tuple(round(max(v[i] for v in bb), 3) for i in range(3))
        ca = o.data.color_attributes
        c = ca[0].data[0].color_srgb[:] if len(ca) else None
        rep.append(f"{o.name}: tris {sum(len(p.vertices) - 2 for p in o.data.polygons)} (src {len(src.data.polygons) if src else '?'}), "
                   f"bounds {mn}..{mx}, loc {tuple(round(x, 3) for x in o.location)}, rot {tuple(round(x, 3) for x in o.rotation_euler)}, "
                   f"scale {tuple(round(x, 3) for x in o.scale)}, colour attrs {[a.name for a in ca]} first {tuple(round(x, 3) for x in c) if c else None}")
    for o in new:
        me = o.data; bpy.data.objects.remove(o, do_unlink=True)
        if me and me.users == 0: bpy.data.meshes.remove(me)
finally:
    win.scene = old
    bpy.data.scenes.remove(tmp)
for m in list(bpy.data.materials):
    if m.users == 0 and m.name.startswith("SignKit_VC."): bpy.data.materials.remove(m)
print("\n".join(rep))

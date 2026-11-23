# Driver arms - dump the numbers ARMS_SPEC.md needs (bones, lengths, sockets, wheel, tri counts) in Blender and
# Unity conventions.  Unity (FBX -Z fwd / Y up, then Unity's X flip):  p_unity = (-x, z, -y) of a Blender point;
# bone local axes keep their physical Y and Z, local X flips (left-handed).
import bpy, math
from mathutils import Vector

ARMS_STAGE = "spec"
exec(open("c:/UnityProjects/VRRR/Tools/Blender/arms_core.py", encoding="utf-8").read(), globals())
arm = bpy.data.objects["DriverArmsRig"]
B = arm.data.bones


def U3(v):
    return "(%.4f, %.4f, %.4f)" % (-v.x, v.z, -v.y)


def B3(v):
    return "(%.4f, %.4f, %.4f)" % tuple(v)


lines = []
mw = arm.matrix_world


def walk(b, depth):
    lines.append("%s%s  len %.4f  deform %s  head_bl %s  head_unity %s" % (
        "  " * depth, b.name, b.length, b.use_deform, B3(mw @ b.head_local), U3(mw @ b.head_local)))
    for c in sorted(b.children, key=lambda c: c.name):
        walk(c, depth + 1)


for r in sorted([b for b in B if b.parent is None], key=lambda b: b.name):
    walk(r, 0)
for side in ("L", "R"):
    s = B["GripSocket." + side]
    h = B["Hand." + side]
    ms = mw @ s.matrix_local
    mh = mw @ h.matrix_local
    d = ms.translation - mh.translation
    lx, ly, lz = d.dot(mh.col[0].xyz), d.dot(mh.col[1].xyz), d.dot(mh.col[2].xyz)
    rel = (mh.to_3x3().inverted() @ ms.to_3x3())
    q = rel.to_quaternion()
    lines.append("GripSocket.%s world_bl %s unity %s" % (side, B3(ms.translation), U3(ms.translation)))
    lines.append("  axes bl X %s Y %s Z %s" % (B3(ms.col[0].xyz), B3(ms.col[1].xyz), B3(ms.col[2].xyz)))
    lines.append("  axes unity right %s up %s forward %s" % (U3(-ms.col[0].xyz), U3(ms.col[1].xyz), U3(ms.col[2].xyz)))
    lines.append("  rel Hand.%s: blender local (%.4f, %.4f, %.4f)  unity localPosition (%.4f, %.4f, %.4f)" % (
        side, lx, ly, lz, -lx, ly, lz))
    lines.append("  rel rot blender quat (w,x,y,z) (%.4f, %.4f, %.4f, %.4f)  unity localRotation (x,y,z,w) (%.4f, %.4f, %.4f, %.4f)" % (
        q.w, q.x, q.y, q.z, q.x, -q.y, -q.z, q.w))
    sh = mw @ B["Shoulder." + side].head_local
    lines.append("  shoulder - wheel centre: bl %s unity %s" % (B3(sh - C), U3(sh - C)))
lines.append("wheel centre bl %s unity %s; axis->driver bl %s unity %s; 12 o'clock bl %s unity %s" % (
    B3(C), U3(C), B3(N), U3(N), B3(U), U3(U)))
sol = solve()
lines.append(report(sol))
for o in ("DriverArm.L", "DriverArm.R"):
    me = bpy.data.objects[o].data
    per = {}
    for p in me.polygons:
        per[p.material_index] = per.get(p.material_index, 0) + len(p.vertices) - 2
    lines.append("%s tris %d by material %s verts %d mats %s groups %d" % (
        o, sum(per.values()), per, len(me.vertices), [m.name for m in me.materials], len(bpy.data.objects[o].vertex_groups)))
print("\n".join(lines))

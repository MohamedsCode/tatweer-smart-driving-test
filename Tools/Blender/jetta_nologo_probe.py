import sys, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from jetta_nologo_common import *
import bpy
from mathutils import Vector

fresh_import()
o = bpy.data.objects["Object_88"]
bm, comps = components(o)
mw = o.matrix_world
near = []; best=None
for i, fl in enumerate(comps):
    fs = [bm.faces[j] for j in fl]
    vs = {v for f in fs for v in f.verts}
    pts = [mw @ v.co for v in vs]
    c = sum(pts, Vector()) / len(pts)
    if (c - HUB_C).length < 0.04:
        n = sum((mw.to_3x3() @ f.normal * f.calc_area() for f in fs), Vector()).normalized()
        uvs = [[tuple(round(x, 3) for x in l[bm.loops.layers.uv[k]].uv) for l in fs[0].loops][:1] for k in range(len(bm.loops.layers.uv))]
        near.append(i)
        if best is None or len(fl)>best[0]: best=(len(fl),n)
        print("NEAR comp", i, "faces", len(fl), "centre", tuple(round(x, 4) for x in c), "normal", tuple(round(x, 3) for x in n), "uvs", uvs)

# what lies behind the logo along the column axis?
axis = best[1]; print("AXIS", tuple(axis))
dg = bpy.context.evaluated_depsgraph_get()
for off in [(0, 0, 0), (0.03, 0, 0), (-0.03, 0, 0), (0, 0, 0.03), (0, 0, -0.03), (0.05, 0, 0), (0, -0.02, -0.04)]:
    start = HUB_C + Vector(off) + axis * 0.1
    hits = []
    s = start
    for _ in range(6):
        ok, loc, nor, idx, ob, _m = bpy.context.scene.ray_cast(dg, s, -axis)
        if not ok: break
        hits.append((ob.name, round((loc - start).length, 4), ob.active_material.name if ob.active_material else None))
        s = loc - axis * 0.0005
    print("RAY", off, hits)

# render overview of the wheel
keep = {c.name for c in bpy.data.objects["INT_STEERING_WHEEL_43"].children_recursive} | {"Object_7"}
hide_except(keep)
setup_render(Vector((-0.35, 0.37, 0.90)), axis, dist=0.75, res=640, name="probe_wheel")
bpy.ops.render.render(write_still=True)
setup_render(HUB_C, axis, dist=0.22, res=640, name="probe_hub")
bpy.ops.render.render(write_still=True)
print("DONE")

# Inspect the Jetta steering wheel (run in a background Blender: blender -b --factory-startup --python this)
import bpy, bmesh, sys, os
from mathutils import Vector

SRC = r"C:\UnityProjects\VRRR\Assets\Driving\ThirdParty\volkswagen_jetta_gli_2025\scene.gltf"
OUT = os.environ.get("JNL_OUT", r"C:\Users\MOHAME~1\AppData\Local\Temp\claude\afd773e032fc23a9\531421c1-c759-481d-9248-fff2956d7a9c\scratchpad\jnl")
os.makedirs(OUT, exist_ok=True)

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=SRC)

sw = bpy.data.objects["INT_STEERING_WHEEL_43"]
kids = [o for o in sw.children_recursive if o.type == 'MESH']
for o in kids:
    me = o.data
    bb = [o.matrix_world @ Vector(c) for c in o.bound_box]
    lo = Vector((min(v.x for v in bb), min(v.y for v in bb), min(v.z for v in bb)))
    hi = Vector((max(v.x for v in bb), max(v.y for v in bb), max(v.z for v in bb)))
    print("OBJ", o.name, me.name, "parent", o.parent.name, "tris", sum(len(p.vertices) - 2 for p in me.polygons),
          "mats", [m.name for m in me.materials], "uvs", [u.name for u in me.uv_layers], "bb", tuple(round(x, 3) for x in lo), tuple(round(x, 3) for x in hi))

# connected components of the atlas mesh
o = bpy.data.objects["Object_88"]
bm = bmesh.new(); bm.from_mesh(o.data); bm.faces.ensure_lookup_table()
seen = set(); comps = []
for f in bm.faces:
    if f.index in seen: continue
    stack = [f]; seen.add(f.index); fl = []
    while stack:
        g = stack.pop(); fl.append(g)
        for e in g.edges:
            for h in e.link_faces:
                if h.index not in seen:
                    seen.add(h.index); stack.append(h)
    comps.append(fl)
uv0 = bm.loops.layers.uv[0]
mw = o.matrix_world
print("COMPONENTS", len(comps))
for i, fl in enumerate(sorted(comps, key=lambda c: -len(c))):
    vs = {v for f in fl for v in f.verts}
    pts = [mw @ v.co for v in vs]
    c = sum(pts, Vector()) / len(pts)
    ext = Vector((max(p.x for p in pts) - min(p.x for p in pts), max(p.y for p in pts) - min(p.y for p in pts), max(p.z for p in pts) - min(p.z for p in pts)))
    us = [l[uv0].uv for f in fl for l in f.loops]
    ul = (min(u.x for u in us), min(u.y for u in us), max(u.x for u in us), max(u.y for u in us))
    tris = sum(len(f.verts) - 2 for f in fl)
    print("C%d tris=%d centre=(%.3f,%.3f,%.3f) ext=(%.3f,%.3f,%.3f) uv0=(%.3f,%.3f..%.3f,%.3f)" % (i, tris, *c, *ext, *ul))

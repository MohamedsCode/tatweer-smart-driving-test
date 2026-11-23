# Import a Jetta glTF in a background Blender, dump a structural summary and render hub close-ups.
# env JNL_SRC = gltf path, JNL_TAG = before|after
import sys, os, json
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from jetta_nologo_common import *
import bpy
from mathutils import Vector

src = os.environ["JNL_SRC"]; tag = os.environ["JNL_TAG"]
fresh_import(src)
summ = {}
tot = 0
for o in bpy.data.objects:
    tris = sum(len(p.vertices) - 2 for p in o.data.polygons) if o.type == 'MESH' else 0
    tot += tris
    summ[o.name] = {"type": o.type, "parent": o.parent.name if o.parent else None,
                    "mw": [round(x, 6) for r in o.matrix_world for x in r], "tris": tris,
                    "mats": [m.name for m in o.data.materials] if o.type == 'MESH' else []}
json.dump({"total_tris": tot, "objects": summ}, open(os.path.join(SCR, "summary_%s.json" % tag), "w"), indent=0)
print("SUMMARY", tag, len(summ), tot)

axis = Vector((0.0, -0.6986, 0.7156)).normalized()
keep = {c.name for c in bpy.data.objects["INT_STEERING_WHEEL_43"].children_recursive}
hide_except(keep)
side = Vector((1, 0, 0))
shots = [("hub", HUB_C, axis, 0.22, 50),
         ("hub_oblique", HUB_C, (axis + side * 0.9 + Vector((0, 0, 0.3))).normalized(), 0.16, 50),
         ("hub_grazing", HUB_C, (axis * 0.35 + Vector((0, 0, 1)) * 0.0 + side).normalized(), 0.14, 50),
         ("wheel", Vector((-0.35, 0.37, 0.90)), axis, 0.75, 50)]
for name, tgt, d, dist, lens in shots:
    setup_render(tgt, d, dist=dist, res=512, name="%s_%s" % (tag, name), lens=lens, samples=48)
    bpy.ops.render.render(write_still=True)
print("DONE", tag)

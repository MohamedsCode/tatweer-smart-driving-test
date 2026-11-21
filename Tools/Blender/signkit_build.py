# Road sign kit - Blender builder (run inside Blender via the MCP socket, after signkit_layout.py produced the JSON).
# Builds SIGN_* objects in their own scene/collection "SignKit". Conventions (same as the architecture kit):
#   readable face -> Blender -Y, up +Z, metres; vertex colour attribute "Col" (sRGB) with alpha = gloss; one material.
#   Pole signs: pivot = centre of the plate's BACK face (plate spans y = -0.02 .. 0, rolled rim + clamps behind, y > 0).
#   Wayfinding boards: pivot = centre of the 6 x 2 x 0.15 m panel box; posts at x = +-2.1 down to z = -4.0.
import bpy, bmesh, json, math, os
from mathutils import Vector

ROOT = "c:/UnityProjects/VRRR/"
LAYOUT = ROOT + "ArtSource/Blender/SignKit_layout.json"
GALV = (0.55, 0.55, 0.55)
G_BACK = .20
SCENE, COLL = "SignKit", "SignKit"


class B:
    def __init__(self, name):
        self.name = name
        self.bm = bmesh.new()
        self.col = self.bm.loops.layers.color.new("Col")

    def poly(self, pts, color, gloss, hint=None):
        P = [Vector(p) for p in pts]
        if hint is not None:
            n = Vector((0, 0, 0))
            for i in range(len(P)): n += P[i].cross(P[(i + 1) % len(P)])     # Newell normal
            if n.dot(Vector(hint)) < 0: P.reverse()
        f = self.bm.faces.new([self.bm.verts.new(p) for p in P])
        c = (color[0], color[1], color[2], gloss)
        for l in f.loops: l[self.col] = c
        return f

    def box(self, mn, mx, color, gloss, skip=""):
        x0, y0, z0 = mn; x1, y1, z1 = mx
        F = {"y": ([(x0, y0, z0), (x1, y0, z0), (x1, y0, z1), (x0, y0, z1)], (0, -1, 0)),
             "Y": ([(x0, y1, z0), (x1, y1, z0), (x1, y1, z1), (x0, y1, z1)], (0, 1, 0)),
             "x": ([(x0, y0, z0), (x0, y1, z0), (x0, y1, z1), (x0, y0, z1)], (-1, 0, 0)),
             "X": ([(x1, y0, z0), (x1, y1, z0), (x1, y1, z1), (x1, y0, z1)], (1, 0, 0)),
             "z": ([(x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0)], (0, 0, -1)),
             "Z": ([(x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)], (0, 0, 1))}
        for k, (pts, n) in F.items():
            if k not in skip: self.poly(pts, color, gloss, n)

    def finish(self, collection, material):
        bm = self.bm
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
        bmesh.ops.triangulate(bm, faces=bm.faces, quad_method="BEAUTY", ngon_method="BEAUTY")
        me = bpy.data.meshes.new(self.name)
        bm.to_mesh(me); bm.free()
        ob = bpy.data.objects.new(self.name, me)
        collection.objects.link(ob)
        me.materials.append(material)
        for p in me.polygons: p.use_smooth = False
        return ob


# ---------------------------------------------------------------- parametric outlines (must match signkit_layout.py)
def octagon(R0, d):
    R = R0 - d / math.cos(math.pi / 8)
    return [(R * math.cos(math.radians(22.5 + 45 * k)), R * math.sin(math.radians(22.5 + 45 * k))) for k in range(8)]


def circle(R0, d, n=64):
    R = R0 - d
    return [(R * math.cos(2 * math.pi * k / n), R * math.sin(2 * math.pi * k / n)) for k in range(n)]


def rrect(w, h, r, d, nc=6):
    hw, hh, rr = w / 2 - d, h / 2 - d, max(r - d, .0015)
    pts = []
    for (sx, sy, a0) in ((1, -1, -90), (1, 1, 0), (-1, 1, 90), (-1, -1, 180)):
        ccx, ccy = sx * (hw - rr), sy * (hh - rr)
        for i in range(nc + 1):
            a = math.radians(a0 + 90 * i / nc)
            pts.append((ccx + rr * math.cos(a), ccy + rr * math.sin(a)))
    return pts


def outline_fn(s):
    if s["kind"] == "board": return lambda d: rrect(6.0, 2.0, .08, d, 6)
    if s["outline"] == "octagon": return lambda d: octagon(s["R0"], d)
    if s["outline"] == "circle": return lambda d: circle(s["R0"], d)
    return lambda d: rrect(s["W"], s["W"], s["R"], d, 6)


def band(b, ringA, yA, ringB, yB, color, gloss, ref, yref):
    """Quad strip between two rings (same vertex count). Normals point away from the plate's cross-section core,
    given as a reference ring 'ref' at depth yref (an inset ring roughly in the middle of the edge profile)."""
    n = len(ringA)
    for i in range(n):
        j = (i + 1) % n
        a0, a1, b0, b1 = ringA[i], ringA[j], ringB[i], ringB[j]
        q = [Vector((a0[0], yA, a0[1])), Vector((a1[0], yA, a1[1])), Vector((b1[0], yB, b1[1])), Vector((b0[0], yB, b0[1]))]
        c = sum(q, Vector()) / 4
        r = Vector(((ref[i][0] + ref[j][0]) / 2, yref, (ref[i][1] + ref[j][1]) / 2))
        b.poly([tuple(v) for v in q], color, gloss, c - r)


def face_layers(b, s, yF):
    for L in s["layers"]:
        col, g, base, rz = L["color"], L["gloss"], L["base"], L["raise"]
        y0 = yF - base; y1 = y0 - rz
        for t in L["tris"]:
            b.poly([(p[0], y1, p[1]) for p in t], col, g, (0, -1, 0))
        levels = [y0] + [y0 - h for h in L.get("splits", [])] + [y1]
        for ring in L["rings"]:
            n = len(ring)
            for i in range(n):
                a, c = ring[i], ring[(i + 1) % n]
                du, dv = c[0] - a[0], c[1] - a[1]
                for ya, yb in zip(levels[:-1], levels[1:]):
                    b.poly([(a[0], ya, a[1]), (c[0], ya, c[1]), (c[0], yb, c[1]), (a[0], yb, a[1])], col, g, (dv, 0, -du))


def clamp(b, zc):
    """Bracket rail on the plate back + U strap around a 0.08 m pole whose axis is 0.055 m behind the back face."""
    b.box((-.15, 0.0, zc - .022), (.15, .015, zc + .022), GALV, G_BACK, skip="y")
    ay, ri, ro, h = .055, .040, .046, .016
    path_o, path_i = [], []
    path_o.append((ro, .015)); path_i.append((ri, .015))
    for k in range(13):
        a = math.pi * k / 12                     # 0 .. 180 deg around the far side of the pole
        path_o.append((ro * math.cos(a), ay + ro * math.sin(a))); path_i.append((ri * math.cos(a), ay + ri * math.sin(a)))
    path_o.append((-ro, .015)); path_i.append((-ri, .015))
    z0, z1 = zc - h, zc + h
    for i in range(len(path_o) - 1):
        o0, o1, i0, i1 = path_o[i], path_o[i + 1], path_i[i], path_i[i + 1]
        mo = ((o0[0] + o1[0]) / 2, (o0[1] + o1[1]) / 2)
        out = Vector((mo[0], mo[1] - ay if mo[1] > ay else 0, 0))
        if out.length < 1e-6: out = Vector((1 if mo[0] > 0 else -1, 0, 0))
        b.poly([(o0[0], o0[1], z0), (o1[0], o1[1], z0), (o1[0], o1[1], z1), (o0[0], o0[1], z1)], GALV, G_BACK, out)
        b.poly([(i0[0], i0[1], z0), (i1[0], i1[1], z0), (i1[0], i1[1], z1), (i0[0], i0[1], z1)], GALV, G_BACK, -out)
        b.poly([(o0[0], o0[1], z1), (o1[0], o1[1], z1), (i1[0], i1[1], z1), (i0[0], i0[1], z1)], GALV, G_BACK, (0, 0, 1))
        b.poly([(o0[0], o0[1], z0), (o1[0], o1[1], z0), (i1[0], i1[1], z0), (i0[0], i0[1], z0)], GALV, G_BACK, (0, 0, -1))
    # two bolt heads on the strap legs
    for x in (-.043, .043):
        b.box((x - .009, .02, zc - .009), (x + .009, .032, zc + .009), (0.45, 0.45, 0.46), G_BACK)


def cyl(b, cx, cy, z0, z1, r, seg, color, gloss):
    pts = [(cx + r * math.cos(2 * math.pi * i / seg), cy + r * math.sin(2 * math.pi * i / seg)) for i in range(seg)]
    for i in range(seg):
        (ax, ay), (bx, by) = pts[i], pts[(i + 1) % seg]
        b.poly([(ax, ay, z0), (bx, by, z0), (bx, by, z1), (ax, ay, z1)], color, gloss, ((ax + bx) / 2 - cx, (ay + by) / 2 - cy, 0))


def pole_sign(s, coll, mat):
    b = B(s["name"])
    T, CH = .020, .004
    out = outline_fn(s)
    face = [tuple(p) for p in s["face"]]
    face_layers(b, s, -T)
    RIM = .010
    prof = [(face, -T), (out(0), -T + CH), (out(0), RIM - .003), (out(.003), RIM), (out(.020), RIM), (out(.024), 0.0)]
    for k in range(len(prof) - 1):
        (ra, ya), (rb, yb) = prof[k], prof[k + 1]
        col, g = (s["edge_color"], s["edge_gloss"]) if k == 0 else (GALV, G_BACK)
        band(b, ra, ya, rb, yb, col, g, out(.012), .004)
    back = out(.024)
    b.poly([(p[0], 0.0, p[1]) for p in back], GALV, G_BACK, (0, 1, 0))
    for zc in (s["clamp_z"], -s["clamp_z"]): clamp(b, zc)
    return b.finish(coll, mat)


def board(s, coll, mat):
    b = B(s["name"])
    D, CH = .075, .005
    out = outline_fn(s)
    face = [tuple(p) for p in s["face"]]
    face_layers(b, s, -D)
    prof = [(face, -D), (out(0), -D + CH), (out(0), D - CH), (out(CH), D)]
    for k in range(len(prof) - 1):
        (ra, ya), (rb, yb) = prof[k], prof[k + 1]
        col, g = (s["edge_color"], s["edge_gloss"]) if k == 0 else (GALV, G_BACK)
        band(b, ra, ya, rb, yb, col, g, out(.05), 0.0)
    b.poly([(p[0], D, p[1]) for p in out(CH)], GALV, G_BACK, (0, 1, 0))
    # horizontal back rails (top-hat stiffeners) the posts clamp to
    for zc in (.55, -.55):
        b.box((-2.85, D, zc - .05), (2.85, D + .045, zc + .05), GALV, G_BACK, skip="y")
    # posts: 0.20 m galvanised tubes from the panel bottom (z = -1.0) down to the base (z = -4.0)
    for x in (-2.1, 2.1):
        b.box((x - .15, -.12, -1.02), (x + .15, .12, -1.0), GALV, G_BACK, skip="Z")          # top saddle plate
        cyl(b, x, 0.0, -3.98, -1.02, .10, 16, GALV, G_BACK)
        b.box((x - .20, -.20, -4.0), (x + .20, .20, -3.98), GALV, G_BACK, skip="z")         # base plate
        for sx in (-1, 1):
            for sy in (-1, 1):
                bx, by = x + sx * .155, sy * .155
                b.box((bx - .018, by - .018, -3.98), (bx + .018, by + .018, -3.955), (0.45, 0.45, 0.46), G_BACK, skip="z")
    return b.finish(coll, mat)


def sign_material():
    m = bpy.data.materials.get("SignKit_VC") or bpy.data.materials.new("SignKit_VC")
    m.use_nodes = True
    nt = m.node_tree
    for n in list(nt.nodes):
        if n.type not in ("OUTPUT_MATERIAL",): nt.nodes.remove(n)
    out = [n for n in nt.nodes if n.type == "OUTPUT_MATERIAL"][0]
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    ca = nt.nodes.new("ShaderNodeVertexColor"); ca.layer_name = "Col"
    inv = nt.nodes.new("ShaderNodeMath"); inv.operation = "MULTIPLY_ADD"
    inv.inputs[1].default_value = -.8; inv.inputs[2].default_value = .9          # roughness = 0.9 - 0.8 * gloss
    nt.links.new(ca.outputs["Color"], bsdf.inputs["Base Color"])
    nt.links.new(ca.outputs["Alpha"], inv.inputs[0]); nt.links.new(inv.outputs[0], bsdf.inputs["Roughness"])
    nt.links.new(bsdf.outputs[0], out.inputs[0])
    return m


def run():
    data = json.load(open(LAYOUT, encoding="utf-8"))
    sc = bpy.data.scenes.get(SCENE) or bpy.data.scenes.new(SCENE)
    sc.unit_settings.system = "METRIC"; sc.unit_settings.scale_length = 1.0
    coll = bpy.data.collections.get(COLL)
    if not coll:
        coll = bpy.data.collections.new(COLL); sc.collection.children.link(coll)
    for ob in list(coll.objects):
        if ob.name.startswith("SIGN_"): bpy.data.objects.remove(ob, do_unlink=True)
    for me in list(bpy.data.meshes):
        if me.users == 0 and me.name.startswith("SIGN_"): bpy.data.meshes.remove(me)
    mat = sign_material()
    rep = []
    for s in data["signs"]:
        ob = (board if s["kind"] == "board" else pole_sign)(s, coll, mat)
        me = ob.data
        tris = len(me.polygons)
        bb = [Vector(c) for c in ob.bound_box]
        mn = Vector((min(v.x for v in bb), min(v.y for v in bb), min(v.z for v in bb)))
        mx = Vector((max(v.x for v in bb), max(v.y for v in bb), max(v.z for v in bb)))
        rep.append(f"{ob.name}: {tris} tris, bbox min {tuple(round(x, 3) for x in mn)} max {tuple(round(x, 3) for x in mx)}")
    a = mat and bpy.data.objects["SIGN_Stop"].data.color_attributes.get("Col")
    rep.append(f"Col attribute: {a.data_type} / {a.domain}; sample color {tuple(round(x, 3) for x in a.data[0].color)} srgb {tuple(round(x, 3) for x in a.data[0].color_srgb)}")
    return "\n".join(rep)


print(run())

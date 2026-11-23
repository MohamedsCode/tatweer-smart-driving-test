# Driver arms - LEFT arm geometry: hand cage (Catmull-Clark level 1) + sleeve (final resolution), weights, UVs.
# Needs arms_core.py exec'd first (arms_build.py does that).
import bpy, bmesh, math
from mathutils import Vector, Matrix, Quaternion

INF = 1.17          # finger cage inflate (hexagon cage shrinks ~15% under subdivision)
INF_PALM = 1.07
SIDE = "L"
HEX = [(-0.92, 0.56), (0.0, 1.0), (0.92, 0.56), (0.92, -0.50), (0.0, -1.0), (-0.92, -0.50)]   # wt_l d wt_r wb_r p wb_l
SEAM_J = 4          # palmar centre line of every finger / thumb carries the UV seam
FNAMES = {"Pinky": "Pinky", "Ring": "Ring", "Middle": "Middle", "Index": "Index", "Thumb": "Thumb"}


def bn(name):
    return name + "." + SIDE


class Cage:
    def __init__(self):
        self.v, self.w, self.f, self.fuv, self.fisl = [], [], [], [], []

    def add(self, p, w):
        self.v.append(Vector(p))
        self.w.append(dict(w))
        return len(self.v) - 1

    def face(self, idx, isl, uvs):
        self.f.append(tuple(idx))
        self.fisl.append(isl)
        self.fuv.append([tuple(u) for u in uvs])


def ring_uv(ring_pts, start, align):
    """arc-length u around a closed ring starting at index `start`; shifted so vertex `align` sits at u=0"""
    n = len(ring_pts)
    u = [0.0] * (n + 1)
    acc = 0.0
    for k in range(1, n + 1):
        acc += (ring_pts[(start + k) % n] - ring_pts[(start + k - 1) % n]).length
        u[k] = acc
    per = acc
    uu = {}
    for k in range(n):
        uu[(start + k) % n] = u[k]
    shift = uu[align]
    return {j: uu[j] - shift for j in range(n)}, per, -shift   # dict j->u ; perimeter ; u of the seam start


def tube_faces(cage, rings, isl, start, align, v_of_ring, wrap_closed=True):
    """quads between consecutive rings (lists of vertex indices, same cyclic order), with cylinder UVs"""
    uvr = []
    for r in rings:
        pts = [cage.v[i] for i in r]
        uvr.append(ring_uv(pts, start, align))
    n = len(rings[0])
    for k in range(len(rings) - 1):
        for j in range(n):
            j2 = (j + 1) % n
            quad = (rings[k][j], rings[k][j2], rings[k + 1][j2], rings[k + 1][j])
            us = []
            for (rk, jj) in ((k, j), (k, j2), (k + 1, j2), (k + 1, j)):
                d, per, u0 = uvr[rk]
                uu = d[jj]
                if j2 == start and jj == start:     # closing quad of the ring: seam corner takes the far side
                    uu += per
                us.append([uu, v_of_ring[rk], per])
            cage.face(quad, isl, [(a, b) for a, b, _ in us])
    return uvr


def hex_ring(cage, centre, x, z, w, ht, hb, wts, k_top=1.0, k_bot=1.0):
    idx = []
    for (hx, hz) in HEX:
        zz = hz * (ht * k_top if hz > 0 else hb * k_bot)
        idx.append(cage.add(centre + x * (hx * w) + z * zz, wts))
    return idx


def build_hand_cage(sol):
    cage = Cage()
    W, Rh, Xh, Yh, Zh, f = sol["W"], sol["Rh"], sol["Xh"], sol["Yh"], sol["Zh"], sol["f"]
    HB, FB = bn("Hand"), bn("Forearm")

    def HL(x, y, z):
        return W + Rh @ Vector((x, y, z))
    # ---- palm / wrist rings (18 verts: T0..T8 then B8..B0) ----
    knx = [-0.0405, -0.0310, -0.0228, -0.0145, -0.0053, 0.0040, 0.0135, 0.0230, 0.0335]
    frac = [(x - knx[0]) / (knx[-1] - knx[0]) for x in knx]
    PALM = [  # y, x_left, x_right, top, bot, weights
        (-0.062, -0.0280, 0.0262, 0.0145, 0.0148, {FB: 1.0}),
        (-0.034, -0.0282, 0.0264, 0.0150, 0.0156, {FB: 0.85, HB: 0.15}),
        (-0.012, -0.0290, 0.0270, 0.0152, 0.0166, {FB: 0.45, HB: 0.55}),
        (0.012, -0.0362, 0.0318, 0.0136, 0.0164, {HB: 1.0}),
        (0.040, -0.0416, 0.0350, 0.0118, 0.0150, {HB: 1.0}),
        (0.062, -0.0422, 0.0348, 0.0110, 0.0140, {HB: 1.0}),
    ]
    yb = (f + Yh).normalized()
    rings = []
    for ri, (y, xl, xr, top, bot, wts) in enumerate(PALM):
        if y < -0.02:
            yy = f
            ctr = W + f * y
        elif y < 0:
            yy = yb
            ctr = W + yb * y
        else:
            yy, ctr = None, None
        if yy is not None:
            xx = (Xh - Xh.dot(yy) * yy).normalized()
            zz = xx.cross(yy)
        xc = 0.5 * (xl + xr)
        loc = []
        for j in range(9):        # top row
            x = xl + frac[j] * (xr - xl)
            xn = 2 * frac[j] - 1
            z = top * 0.45 if j in (0, 8) else top * (1 - 0.22 * xn * xn)
            loc.append([x, z])
        for j in range(8, -1, -1):  # bottom row
            x = xl + frac[j] * (xr - xl)
            xn = 2 * frac[j] - 1
            z = -bot * 0.50 if j in (0, 8) else -bot * (1 - 0.30 * xn ** 4)
            if ri in (3, 4) and j <= 2:          # hypothenar pad
                z -= 0.0012
                if j == 0:
                    x -= 0.0008
            if ri == 3 and j == 6:               # thenar side
                z -= 0.0020
            loc.append([x, z])
        idx = []
        for (x, z) in loc:
            x = xc + (x - xc) * INF_PALM
            z = z * INF_PALM
            if yy is None:
                p = HL(x, y, z)
            else:
                p = ctr + xx * x + zz * z
            idx.append(cage.add(p, wts))
        rings.append(idx)
    # ---- knuckle ring: built from the finger root hexes, webs shared ----
    fl = sol["fingers"]
    order = ["Pinky", "Ring", "Middle", "Index"]
    roots = []
    for name in order:
        fd = dict(FINGERS)[name]
        mx, my, mz = fd["mcp"]
        rz = Matrix.Rotation(math.radians(fd["splay"]), 3, "Z")
        xf = rz @ Vector((1, 0, 0))
        hx = {}
        for k, (ex, ez) in enumerate(HEX):
            w = fd["w"][0] * 1.10 * INF
            zz = ez * (0.0122 if ez > 0 else 0.0142) * INF_PALM
            p = Vector((mx, my - 0.007, mz - 0.001)) + xf * (ex * w) + Vector((0, 0, zz))
            if ez < 0:
                p.y += 0.006
            hx[k] = p
        roots.append(hx)
    T, B = [None] * 9, [None] * 9
    for i, hx in enumerate(roots):
        T[2 * i + 1] = hx[1]
        B[2 * i + 1] = hx[4]
        if i == 0:
            T[0], B[0] = hx[0], hx[5]
        else:
            T[2 * i] = (T[2 * i] + hx[0]) * 0.5
            B[2 * i] = (B[2 * i] + hx[5]) * 0.5
        T[2 * i + 2], B[2 * i + 2] = hx[2], hx[3]
    for j in (2, 4, 6):                     # valleys between the knuckles
        T[j] = T[j] - Vector((0, 0, 0.0035))
    kr = [cage.add(HL(*T[j]), {HB: 1.0}) for j in range(9)] + [cage.add(HL(*B[j]), {HB: 1.0}) for j in range(8, -1, -1)]
    rings.append(kr)
    # palm faces (hole for the thumb between rings 3 and 4, quads j=8 and j=9)
    vring = [0.0]
    for k in range(1, len(rings)):
        ca = sum((cage.v[i] for i in rings[k - 1]), Vector()) / 18
        cb = sum((cage.v[i] for i in rings[k]), Vector()) / 18
        vring.append(vring[-1] + (cb - ca).length)
    nf0 = len(cage.f)
    tube_faces(cage, rings, "palm", 13, 4, vring)
    # drop the two thumb-hole quads
    hole_quads = {(rings[3][8], rings[3][9], rings[4][9], rings[4][8]), (rings[3][9], rings[3][10], rings[4][10], rings[4][9])}
    keep = [k for k in range(len(cage.f)) if not (k >= nf0 and cage.f[k] in hole_quads)]
    cage.f = [cage.f[k] for k in keep]
    cage.fuv = [cage.fuv[k] for k in keep]
    cage.fisl = [cage.fisl[k] for k in keep]
    hole = [rings[3][8], rings[3][9], rings[3][10], rings[4][10], rings[4][9], rings[4][8]]
    for i in hole:
        cage.w[i] = {HB: 0.7, bn("Thumb1"): 0.3}
    # ---- fingers ----
    for i, name in enumerate(order):
        fd = dict(FINGERS)[name]
        root = [kr[2 * i], kr[2 * i + 1], kr[2 * i + 2], kr[17 - (2 * i + 2)], kr[17 - (2 * i + 1)], kr[17 - 2 * i]]
        rz = Matrix.Rotation(math.radians(fd["splay"]), 3, "Z")
        y_parent = Rh @ (rz @ Vector((0, 1, 0)))
        finger_tube(cage, name, fl[name], root, y_parent, fd["w"], fd["h"])
    # ---- thumb ----
    t = THUMB
    finger_tube(cage, "Thumb", fl["Thumb"], hole, None, t["w"], t["h"], thumb=True)
    return cage


def finger_tube(cage, name, segs, root, y_parent, ws, hs, thumb=False):
    g = [bn(name + "1"), bn(name + "2"), bn(name + "3")]
    HB = bn("Hand")
    mids = []      # (ring indices) for mid-segment rings
    seq = []       # ordered list of ring index lists after the root

    def seg_ring(j, t, scale=1.0, wts=None):
        s = segs[j]
        wv = (ws[j] + (ws[min(j + 1, 2)] - ws[j]) * t * 0.6) * 0.93
        hv = hs[j] + (hs[min(j + 1, 2)] - hs[j]) * t * 0.6
        if thumb and j == 0:
            wv, hv = 0.0138, 0.0117      # thenar mass around the metacarpal
        c = s["o"] + s["y"] * (s["L"] * t)
        return hex_ring(cage, c, s["x"], s["z"], wv * INF * scale, hv * 0.95 * INF * scale, hv * 1.05 * INF * scale,
                        wts or {g[j]: 1.0})
    if thumb:
        r_a = seg_ring(0, 0.55, wts={g[0]: 0.8, HB: 0.2})
        r_b = seg_ring(1, 0.50)
        r_c = seg_ring(2, 0.45)
        r_d = seg_ring(2, 0.85, scale=0.86)
        plan = [("ring", r_a), ("joint", 1), ("ring", r_b), ("joint", 2), ("ring", r_c), ("ring", r_d)]
    else:
        r_a = seg_ring(0, 0.50)
        r_b = seg_ring(1, 0.50)
        r_c = seg_ring(2, 0.45)
        r_d = seg_ring(2, 0.85, scale=0.86)
        plan = [("joint", 0), ("ring", r_a), ("joint", 1), ("ring", r_b), ("joint", 2), ("ring", r_c), ("ring", r_d)]
    # resolve joint rings from neighbours (dorsal: bisector + knuckle push, palmar: neighbour average -> no zig-zag)
    rings_only = [root] + [r for kind, r in plan if kind == "ring"]
    out = [root]
    ri = 1
    for kind, val in plan:
        if kind == "ring":
            out.append(val)
            ri += 1
            continue
        j = val
        prev = out[-1]
        nxt = rings_only[ri]
        s = segs[j]
        y_a = segs[j - 1]["y"] if j > 0 else y_parent
        y_b = s["y"]
        ym = (y_a + y_b).normalized()
        x = s["x"]
        zm = x.cross(ym).normalized()
        phi = y_a.angle(y_b)
        kd = 1.0 + 0.55 * math.sin(phi / 2)
        wv = ws[j] * INF * (1.06 if j == 0 else 1.0)
        hv = hs[j] * INF
        wts = {g[j - 1] if j > 0 else HB: 0.5, g[j]: 0.5}
        idx = []
        for k, (hx, hz) in enumerate(HEX):
            bis = s["o"] + x * (hx * wv) + zm * (hz * hv * (kd if hz > 0 else 1.0))
            avg = (cage.v[prev[k]] + cage.v[nxt[k]]) * 0.5
            avg = avg + (s["o"] - avg) * 0.08
            dors = (hz + 1.0) * 0.5
            dors = dors ** 1.5
            idx.append(cage.add(avg.lerp(bis, dors), wts))
        out.append(idx)
    # if the thumb root (palm hole) is in a different cyclic order, rotate/flip the thumb rings to match it
    if thumb:
        best = None
        r1 = out[1]
        for flip in (False, True):
            for off in range(6):
                perm = [(off + (k if not flip else -k)) % 6 for k in range(6)]
                cost = sum((cage.v[root[k]] - cage.v[r1[perm[k]]]).length_squared for k in range(6))
                if best is None or cost < best[0]:
                    best = (cost, perm)
        perm = best[1]
        out = [root] + [[r[perm[k]] for k in range(6)] for r in out[1:]]
        seam = perm.index(SEAM_J) if SEAM_J in perm else 4
        cap_order = out[-1]
    else:
        seam = SEAM_J
        cap_order = out[-1]
    v_of = [0.0]
    for k in range(1, len(out)):
        ca = sum((cage.v[i] for i in out[k - 1]), Vector()) / 6
        cb = sum((cage.v[i] for i in out[k]), Vector()) / 6
        v_of.append(v_of[-1] + (cb - ca).length)
    align = (seam + 3) % 6
    uvr = tube_faces(cage, out, name, seam, align, v_of)
    # fingertip cap: 3 quads around a centre vertex, the seam vertex is one of the centre's neighbours
    s = segs[2]
    tip = s["o"] + s["y"] * (s["L"] + TIP_EXT * 0.70) - s["z"] * 0.0012
    c = cage.add(tip, {g[2]: 1.0})
    last = cap_order
    d, per, _ = uvr[-1]
    vt = v_of[-1] + 0.009
    for a in range(3):
        k0 = (seam + 2 * a) % 6
        k1, k2 = (k0 + 1) % 6, (k0 + 2) % 6
        us = [d[k0], d[k1], d[k2]]
        if k2 == seam:
            us[2] += per
        if k1 == seam:
            us[1] += per
        cu = sum(us) / 3.0
        cage.face((c, last[k0], last[k1], last[k2]), name,
                  [(cu, vt), (us[0], v_of[-1]), (us[1], v_of[-1]), (us[2], v_of[-1])])


def pack_uvs(cage, margin=0.010):
    isl = {}
    for fi, name in enumerate(cage.fisl):
        isl.setdefault(name, []).append(fi)
    boxes = {}
    for name, fis in isl.items():
        us = [u for fi in fis for (u, v) in cage.fuv[fi]]
        vs = [v for fi in fis for (u, v) in cage.fuv[fi]]
        boxes[name] = (min(us), min(vs), max(us) - min(us), max(vs) - min(vs))
    names = sorted(boxes, key=lambda n: -boxes[n][3])

    def place(k):
        x = y = rowh = 0.0
        pos = {}
        for n in names:
            w, h = boxes[n][2] * k, boxes[n][3] * k
            if x + w > 1.0 - margin:
                x, y, rowh = 0.0, y + rowh + margin, 0.0
            pos[n] = (x + margin, y + margin)
            x += w + margin
            rowh = max(rowh, h)
        return pos, y + rowh + 2 * margin
    lo, hi = 0.5, 20.0
    for _ in range(40):
        mid = 0.5 * (lo + hi)
        if place(mid)[1] <= 1.0:
            lo = mid
        else:
            hi = mid
    pos, _ = place(lo)
    for name, fis in isl.items():
        u0, v0, _, _ = boxes[name]
        px, py = pos[name]
        for fi in fis:
            cage.fuv[fi] = [((u - u0) * lo + px, (v - v0) * lo + py) for (u, v) in cage.fuv[fi]]
    return lo


def cage_to_object(cage, name, sc):
    me = bpy.data.meshes.new(name)
    me.from_pydata([tuple(v) for v in cage.v], [], cage.f)
    me.update()
    uvl = me.uv_layers.new(name="UVMap")
    for poly in me.polygons:
        for c, li in enumerate(poly.loop_indices):
            uvl.data[li].uv = cage.fuv[poly.index][c]
    ob = bpy.data.objects.new(name, me)
    sc.collection.objects.link(ob)
    groups = {}
    for vi, wd in enumerate(cage.w):
        for gname, wt in wd.items():
            if gname not in groups:
                groups[gname] = ob.vertex_groups.new(name=gname)
            groups[gname].add([vi], wt, "REPLACE")
    return ob


def recalc_outward(ob):
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(ob.data)
    bm.free()


def apply_subsurf(ob, sc, levels=1):
    m = ob.modifiers.new("Subsurf", "SUBSURF")
    m.levels = levels
    m.render_levels = levels
    m.uv_smooth = "PRESERVE_BOUNDARIES"
    m.boundary_smooth = "ALL"
    dg = bpy.context.evaluated_depsgraph_get()
    vl = sc.view_layers[0]
    dg = sc.view_layers[0].depsgraph if hasattr(vl, "depsgraph") else dg
    dg.update()
    me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg), preserve_all_data_layers=True, depsgraph=dg)
    old = ob.data
    ob.modifiers.remove(m)
    names = [g.name for g in ob.vertex_groups]
    ob.data = me
    bpy.data.meshes.remove(old)
    me.name = ob.name
    return names, [g.name for g in ob.vertex_groups], len(me.vertices)


# ------------------------------------------------------------------ sleeve
def lerp_table(tab, s):
    if s <= tab[0][0]:
        return tab[0][1:]
    for (s0, *a), (s1, *b) in zip(tab, tab[1:]):
        if s <= s1:
            t = (s - s0) / (s1 - s0)
            t = t * t * (3 - 2 * t)
            return tuple(x + (y - x) * t for x, y in zip(a, b))
    return tab[-1][1:]


def build_sleeve(sol, nseg=32):
    S, E, W, f, Xh = sol["S"], sol["E"], sol["W"], sol["f"], sol["Xh"]
    UB, FB = bn("UpperArm"), bn("Forearm")
    ud = (E - S).normalized()
    b = 0.075
    Wc = W - f * 0.012                       # cuff edge
    B1, B2 = E - ud * b, E + f * b
    # dense centreline from the cuff edge back to the shoulder (+ the dome beyond it)
    pts = []
    n1 = 60
    for k in range(n1):
        pts.append(Wc.lerp(B2, k / n1))
    for k in range(80):
        t = k / 80.0
        pts.append(B2 * ((1 - t) ** 2) + E * (2 * (1 - t) * t) + B1 * (t * t))
    for k in range(101):
        pts.append(B1.lerp(S - ud * 0.05, k / 100.0))
    cum = [0.0]
    for k in range(1, len(pts)):
        cum.append(cum[-1] + (pts[k] - pts[k - 1]).length)
    s_e = min(range(len(pts)), key=lambda k: (pts[k] - E).length)
    s_e = cum[s_e]
    s_s = cum[min(range(len(pts)), key=lambda k: (pts[k] - S).length)]
    s_end = cum[-1]

    def at(s):
        s = max(0.0, min(s_end, s))
        for k in range(1, len(cum)):
            if cum[k] >= s:
                t = (s - cum[k - 1]) / max(1e-9, cum[k] - cum[k - 1])
                p = pts[k - 1].lerp(pts[k], t)
                tg = (pts[k - 1] - pts[k]).normalized()      # distal direction
                return p, tg
        return pts[-1], (pts[-2] - pts[-1]).normalized()
    # rotation-minimising frames, seeded at the cuff with the wrist width axis
    frames = {}
    steps = [i * 0.002 for i in range(int(s_end / 0.002) + 2)]
    y0 = at(0.0)[1]
    x0 = (Xh - Xh.dot(y0) * y0).normalized()
    fr = []
    xc = x0
    yprev = y0
    for s in steps:
        p, y = at(s)
        q = yprev.rotation_difference(y)
        xc = q @ xc
        xc = (xc - xc.dot(y) * y).normalized()
        fr.append((s, xc.copy(), y.copy()))
        yprev = y

    def frame(s):
        k = min(len(fr) - 1, max(0, int(round(s / 0.002))))
        _, x, y = fr[k]
        return x, y, x.cross(y)
    in_dir = ((S - E).normalized() + (W - E).normalized()).normalized()
    RAD = [(0.000, 0.0345, 0.0285), (0.044, 0.0355, 0.0295), (0.050, 0.0360, 0.0300), (0.054, 0.0366, 0.0310),
           (0.060, 0.0410, 0.0350), (0.070, 0.0436, 0.0376), (0.100, 0.0446, 0.0386),
           (s_e - 0.08, 0.0470, 0.0420), (s_e, 0.0500, 0.0470), (s_e + 0.10, 0.0530, 0.0510), (s_s, 0.0570, 0.0550)]
    # stations: outer surface from the shoulder dome down to the cuff edge, then lip and turned-in lining
    st = []
    for e in (0.050, 0.046, 0.038, 0.026, 0.012):      # dome (beyond the shoulder joint)
        st.append(("dome", s_s + e))
    s = s_s
    while s > s_e + 0.075:
        st.append(("out", s))
        s -= 0.030
    s = s_e + 0.072
    while s > s_e - 0.075:
        st.append(("out", s))
        s -= 0.009
    s = s_e - 0.08
    while s > 0.11:
        st.append(("out", s))
        s -= 0.018
    for s in (0.095, 0.080, 0.068, 0.060, 0.054, 0.050, 0.044, 0.030, 0.016, 0.005, 0.0):
        st.append(("out", s))
    st.append(("lip", -0.0026))
    for s in (0.001, 0.012, 0.032):
        st.append(("in", s))
    verts, wts, rings, sv = [], [], [], []
    for kind, s in st:
        if kind == "dome":
            e = s - s_s
            p, _ = at(s_s)
            x, y, z = frame(s_s)
            c = p - y * e
            rx, rz = RAD[-1][1:]
            sc_ = math.sqrt(max(0.0, 1 - (e / 0.052) ** 2))
            rx, rz = rx * sc_, rz * sc_
        else:
            c, _ = at(max(0.0, s))
            if kind == "lip":
                c = c + at(0.0)[1] * 0.0026
            x, y, z = frame(max(0.0, s))
            rx, rz = lerp_table(RAD, max(0.0, s))
            if kind == "lip":
                rx, rz = rx - 0.0017, rz - 0.0017
            elif kind == "in":
                rx, rz = rx - 0.0038 - 0.0008 * s / 0.03, rz - 0.0038 - 0.0008 * s / 0.03
        inp = in_dir - in_dir.dot(y) * y
        inp = inp.normalized() if inp.length > 1e-6 else z
        ring = []
        for j in range(nseg):
            ph = -math.pi / 2 + 2 * math.pi * j / nseg
            d = x * math.cos(ph) + z * math.sin(ph)
            r = 1.0 / math.sqrt((math.cos(ph) / rx) ** 2 + (math.sin(ph) / rz) ** 2) if rx > 1e-5 else 0.0
            if kind in ("out", "dome"):
                ci = max(0.0, d.dot(inp))
                co = max(0.0, -d.dot(inp))
                ds = s - s_e
                win = math.exp(-(ds / 0.055) ** 2)
                ang = math.atan2(d.dot(inp.cross(y)), d.dot(inp))
                wave = 0.5 + 0.5 * math.sin(2 * math.pi * ds / 0.027 + 1.35 * ang)
                r += win * (0.0050 * (ci ** 1.2) * (wave ** 1.6) - 0.0020 * ci)
                r += 0.0032 * (co ** 2) * math.exp(-(ds / 0.024) ** 2)            # elbow point
                if 0.054 < s < 0.12:                                               # gathers above the cuff
                    wb = math.sin(math.pi * (s - 0.054) / 0.066)
                    r += wb * (0.0020 * math.sin(6 * ph + 1.3) + 0.0012 * math.sin(2 * math.pi * (s - 0.054) / 0.03))
                if 0.11 < s < s_e - 0.04:                                          # soft drape on the forearm
                    r += 0.0014 * math.sin(2 * math.pi * s / 0.11 + 2 * ph) * math.sin(math.pi * (s - 0.11) / (s_e - 0.15))
                if s > s_e + 0.05 and kind == "out":
                    r += 0.0011 * math.sin(3 * ph + 25 * s)
            ring.append(len(verts))
            verts.append(c + d * r)
            if kind == "dome" or s > s_e + 0.07:
                wd = {UB: 1.0}
            elif s < s_e - 0.07 or kind in ("lip", "in"):
                wd = {FB: 1.0}
            else:
                t = (s - (s_e - 0.07)) / 0.14
                t = t * t * (3 - 2 * t)
                wd = {UB: t, FB: 1 - t}
            wts.append(wd)
        rings.append(ring)
        sv.append((kind, s))
    # pole of the dome
    p, _ = at(s_s)
    x, y, z = frame(s_s)
    pole = len(verts)
    verts.append(p - y * 0.052)
    wts.append({UB: 1.0})
    faces, fuv = [], []
    TILE = 0.06
    vacc = [0.0]
    for k in range(1, len(rings)):
        ca = sum((verts[i] for i in rings[k - 1]), Vector()) / nseg
        cb = sum((verts[i] for i in rings[k]), Vector()) / nseg
        vacc.append(vacc[-1] + max((cb - ca).length, 0.004))
    per = []
    for k, r in enumerate(rings):
        L = sum((verts[r[(j + 1) % nseg]] - verts[r[j]]).length for j in range(nseg))
        cuff = sv[k][0] in ("lip", "in") or sv[k][1] < 0.052
        per.append(L / TILE * (0.5 if cuff else 1.0))
    for k in range(len(rings) - 1):
        for j in range(nseg):
            j2 = j + 1
            q = (rings[k][j], rings[k + 1][j], rings[k + 1][j2 % nseg], rings[k][j2 % nseg])
            faces.append(q)
            fuv.append([(per[k] * j / nseg, vacc[k] / TILE), (per[k + 1] * j / nseg, vacc[k + 1] / TILE),
                        (per[k + 1] * j2 / nseg, vacc[k + 1] / TILE), (per[k] * j2 / nseg, vacc[k] / TILE)])
    for j in range(nseg):
        j2 = j + 1
        faces.append((pole, rings[0][j], rings[0][j2 % nseg]))
        fuv.append([(per[0] * (j + 0.5) / nseg, -0.01 / TILE), (per[0] * j / nseg, 0.0), (per[0] * j2 / nseg, 0.0)])
    # winding: the first outer ring quad must face away from the centreline
    k = 6
    a, b_, c_ = verts[faces[k * nseg][0]], verts[faces[k * nseg][1]], verts[faces[k * nseg][2]]
    nrm = (b_ - a).cross(c_ - a)
    cen = sum((verts[i] for i in rings[k]), Vector()) / nseg
    if nrm.dot(a - cen) < 0:
        faces = [tuple(reversed(fc)) for fc in faces]
        fuv = [list(reversed(u)) for u in fuv]
    info = dict(s_e=s_e, s_s=s_s, rings=len(rings))
    return verts, wts, faces, fuv, info


def sleeve_object(sol, name, sc):
    verts, wts, faces, fuv, info = build_sleeve(sol)
    me = bpy.data.meshes.new(name)
    me.from_pydata([tuple(v) for v in verts], [], faces)
    me.update()
    uvl = me.uv_layers.new(name="UVMap")
    for poly in me.polygons:
        for c, li in enumerate(poly.loop_indices):
            uvl.data[li].uv = fuv[poly.index][c]
    ob = bpy.data.objects.new(name, me)
    sc.collection.objects.link(ob)
    groups = {}
    for vi, wd in enumerate(wts):
        for g, wt in wd.items():
            if wt <= 1e-4:
                continue
            if g not in groups:
                groups[g] = ob.vertex_groups.new(name=g)
            groups[g].add([vi], wt, "REPLACE")
    return ob, info

"""Build ThirdPartyWork/jetta_nologo from the original Jetta glTF.

Run inside Blender (needs mathutils.geometry.delaunay_2d_cdt):
    blender -b --factory-startup --python Tools/Blender/jetta_nologo_build.py

1. mesh 39 "Object_39" (node Object_88, material Material_Atlas_6e44401f): drop the floating VW roundel shell.
2. mesh 37 "Object_37" (node Object_84, material Leather_Rough_Black_Darker_fxyse4gp, the airbag cover):
   the cover has a roundel-shaped cut-out (walls ~2-3.5 mm deep, no floor, plus three loose islands between
   the W strokes, each its own UV chart).  Delete walls + islands inside the roundel's outer circle and
   re-skin the disc with a fresh triangulation lying on the fitted cover surface, using the surrounding
   chart's UV mapping (so the tiled leather grain continues), smooth normals from the surface fit and
   matching tangents.
All edits are written IN PLACE (same accessor offsets, smaller or equal counts): every other byte of the
.bin and every other line of the .gltf stay identical.
"""
import sys, os, shutil, numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from jetta_nologo_gl import *
from mathutils import Vector
from mathutils.geometry import delaunay_2d_cdt

G = Gltf()
g = G.g
e1 = np.cross([0, 1, 0], AXIS); e1 /= np.linalg.norm(e1); e2 = np.cross(AXIS, e1)


def weld_of(P):
    _, w = np.unique(np.round(P / 1e-6).astype(np.int64), axis=0, return_inverse=True)
    return w.ravel()


def rewrite_prim(mesh, keep_tris, new_attr=None):
    """keep_tris: (n,3) old vertex indices; new_attr: dict name->array of appended vertices
    (indices >= old vertex count in keep_tris refer to them, in order)."""
    p = g["meshes"][mesh]["primitives"][0]
    attrs = p["attributes"]
    nold = G.capacity(attrs["POSITION"])
    nnew = 0 if not new_attr else len(next(iter(new_attr.values())))
    used = np.unique(keep_tris[keep_tris < nold])
    remap = -np.ones(nold + nnew, np.int64)
    remap[used] = np.arange(len(used))
    remap[nold:] = len(used) + np.arange(nnew)
    for name, ai in attrs.items():
        cap = G.capacity(ai)
        data = G.read(ai)[used]
        if nnew:
            data = np.vstack([data, new_attr[name].astype(data.dtype)])
        G.write(ai, data, cap)
    cap = G.capacity(p["indices"])
    G.write(p["indices"], remap[keep_tris].reshape(-1, 1).astype(np.uint32), cap)
    return len(used) + nnew


# ---------------------------------------------------------------- 1. roundel shell in mesh 39
MESH_LOGO = 39
p = g["meshes"][MESH_LOGO]["primitives"][0]
M = G.world(G.mesh_node(MESH_LOGO))
idx = G.read(p["indices"]).reshape(-1, 3).astype(np.int64)
pos = G.read(p["attributes"]["POSITION"]).astype(float)
uv0 = G.read(p["attributes"]["TEXCOORD_0"]).astype(float)
W = (np.c_[pos, np.ones(len(pos))] @ M.T)[:, :3]
wl = weld_of(pos)
par = np.arange(wl.max() + 1)


def find(a):
    while par[a] != a:
        par[a] = par[par[a]]; a = par[a]
    return a


for t in wl[idx]:
    ra = find(t[0]); par[find(t[1])] = ra; par[find(t[2])] = ra
root = np.array([find(wl[t[0]]) for t in idx])
remove = np.zeros(len(idx), bool)
for rt in np.unique(root):
    ts = np.where(root == rt)[0]; vs = np.unique(idx[ts])
    if np.linalg.norm(W[vs].mean(0) - LOGO_C) < 0.03 and np.linalg.norm(uv0[vs].mean(0) - [0.167, 0.092]) < 0.003:
        remove[ts] = True
logo_tris = int(remove.sum())
print("LOGO mesh39: tris", len(idx), "->", len(idx) - logo_tris)
rewrite_prim(MESH_LOGO, idx[~remove])

# ---------------------------------------------------------------- 2. cut-out in the airbag cover (mesh 37)
MESH_HUB = 37
p = g["meshes"][MESH_HUB]["primitives"][0]
A = p["attributes"]
M = G.world(G.mesh_node(MESH_HUB))
R = M[:3, :3]; Rinv = np.linalg.inv(R)
idx = G.read(p["indices"]).reshape(-1, 3).astype(np.int64)
pos = G.read(A["POSITION"]).astype(float)
nor = G.read(A["NORMAL"]).astype(float)
tan = G.read(A["TANGENT"]).astype(float)
uv0 = G.read(A["TEXCOORD_0"]).astype(float)
uv1 = G.read(A["TEXCOORD_1"]).astype(float)
W = (np.c_[pos, np.ones(len(pos))] @ M.T)[:, :3]
d = W - LOGO_C
U, V, H = d @ e1, d @ e2, d @ AXIS
Rr = np.hypot(U, V)
tc = W[idx].mean(1); dc = tc - LOGO_C
tR = np.hypot(dc @ e1, dc @ e2); tH = dc @ AXIS

# cover surface fit h(u,v) from the plain cover around the roundel
ring = (Rr > 0.0225) & (Rr < 0.05) & (np.abs(H) < 0.02) & ((nor @ R.T) @ AXIS > 0.5)
B6 = lambda u, v: np.c_[np.ones(len(u)), u, v, u * u, u * v, v * v]
coef, *_ = np.linalg.lstsq(B6(U[ring], V[ring]), H[ring], rcond=None)
res = H - B6(U, V) @ coef
print("HUB fit rms (m)", np.sqrt(np.mean(res[ring] ** 2)))

# everything of the cover strictly inside the roundel's outer circle goes: walls (below the surface)
# and the islands between the strokes (all their vertices inside r < 0.0236)
near = (tR < 0.03) & (np.abs(tH) < 0.02)
walls = near & (res[idx].min(1) < -0.0003)
inside = near & (Rr[idx].max(1) < 0.0236) & ~walls
dele = walls | inside
print("HUB delete: walls", int(walls.sum()), "islands", int(inside.sum()))
keep = idx[~dele]

# boundary loop of the remaining cover around the hole (welded positions)
wl = weld_of(pos)
from collections import Counter, defaultdict
ec = Counter()
erep = {}
for t in keep:
    for a, b in ((t[0], t[1]), (t[1], t[2]), (t[2], t[0])):
        k = (min(wl[a], wl[b]), max(wl[a], wl[b]))
        ec[k] += 1; erep.setdefault(k, (a, b))
bedges = [erep[k] for k, c in ec.items() if c == 1 and all(Rr[x] < 0.03 and abs(H[x]) < 0.02 for x in erep[k])]
nxt = {}
for a, b in bedges:
    nxt[a] = b
print("HUB boundary edges near hole", len(bedges))
start = bedges[0][0]; loop = [start]
while True:
    n = nxt[loop[-1]]
    if n == start: break
    loop.append(n)
    assert len(loop) <= len(bedges)
assert len(loop) == len(bedges), (len(loop), len(bedges))
loop = np.array(loop)
print("HUB hole loop verts", len(loop), "radius range", Rr[loop].min().round(4), Rr[loop].max().round(4))
# the loop must belong to a single UV chart (the surrounding cover chart)
chart_vs = loop

# affine UV map of the surrounding chart: fit over cover verts in the annulus sharing the loop's chart
# (the chart = index-connected keep triangles touching the loop)
par2 = {}
def f2(a):
    while par2.setdefault(a, a) != a:
        par2[a] = par2[par2[a]]; a = par2[a]
    return a
for t in keep:
    par2[f2(t[1])] = f2(t[0]); par2[f2(t[2])] = f2(t[0])
roots = {f2(v) for v in loop}
assert len(roots) == 1, "hole rim spans several UV charts"
rt = roots.pop()
cv = np.array([v for v in np.unique(keep) if f2(v) == rt and Rr[v] < 0.05])
Aff = np.c_[np.ones(len(cv)), U[cv], V[cv]]
cuv, *_ = np.linalg.lstsq(Aff, uv0[cv], rcond=None)
print("HUB chart verts", len(cv), "uv affine rms", np.sqrt(np.mean((uv0[cv] - Aff @ cuv) ** 2)))

# interior points on a hex grid, kept away from the rim
s = 0.0032
pts = []
for j in range(-12, 13):
    for i in range(-12, 13):
        x = (i + 0.5 * (j & 1)) * s; y = j * s * np.sqrt(3) / 2
        pts.append((x, y))
pts = np.array(pts)
poly = np.c_[U[loop], V[loop]]


def inside_poly(q):
    x, y = q[:, 0][:, None], q[:, 1][:, None]
    x1, y1 = poly[:, 0][None], poly[:, 1][None]
    x2, y2 = np.roll(poly[:, 0], -1)[None], np.roll(poly[:, 1], -1)[None]
    cross = ((y1 > y) != (y2 > y)) & (x < (x2 - x1) * (y - y1) / np.where(y2 - y1 == 0, 1e-30, y2 - y1) + x1)
    return cross.sum(1) % 2 == 1


def dist_poly(q):
    a = poly[None]; b = np.roll(poly, -1, 0)[None]; qq = q[:, None]
    ab = b - a; t = np.clip(((qq - a) * ab).sum(-1) / (ab * ab).sum(-1), 0, 1)
    return np.linalg.norm(qq - (a + ab * t[..., None]), axis=-1).min(1)


rim_spacing = np.median(np.linalg.norm(poly - np.roll(poly, -1, 0), axis=1))
pts = pts[inside_poly(pts) & (dist_poly(pts) > 0.65 * s)]
print("HUB rim spacing (m)", round(float(rim_spacing), 5), "interior points", len(pts))

# constrained Delaunay of rim loop + interior points
verts2 = [Vector((float(x), float(y))) for x, y in np.vstack([poly, pts])]
nL = len(loop)
edges2 = [(i, (i + 1) % nL) for i in range(nL)]
out = delaunay_2d_cdt(verts2, edges2, [list(range(nL))], 1, 1e-7)
ocoords, oedges, ofaces, overts = out[0], out[1], out[2], out[3]
assert len(ocoords) == len(verts2), "CDT added vertices"
omap = [ov[0] for ov in overts]
nold = len(pos)
gidx = np.concatenate([loop, nold + np.arange(len(pts))])   # cdt input index -> mesh vertex index
fill = []
for fc in ofaces:
    assert len(fc) == 3
    a, b, c = (gidx[omap[k]] for k in fc)
    fill.append((a, b, c))
fill = np.array(fill, np.int64)
print("HUB fill triangles", len(fill))

# new vertices: on the fitted surface, normals from the fit gradient, chart UVs, tangents
pu, pv = pts[:, 0], pts[:, 1]
ph = B6(pu, pv) @ coef
Pw = LOGO_C + np.outer(pu, e1) + np.outer(pv, e2) + np.outer(ph, AXIS)
dhu = coef[1] + 2 * coef[3] * pu + coef[4] * pv
dhv = coef[2] + coef[4] * pu + 2 * coef[5] * pv
Su = e1[None] + np.outer(dhu, AXIS); Sv = e2[None] + np.outer(dhv, AXIS)
Nw = np.cross(Su, Sv); Nw /= np.linalg.norm(Nw, axis=1, keepdims=True)
if (Nw @ AXIS).mean() < 0: Nw = -Nw
L = cuv[1:].T                     # d(uv)/d(u,v): 2x2
Linv = np.linalg.inv(L)           # d(u,v)/d(uv)
Tw = np.outer(np.ones(len(pts)), Linv[0, 0] * e1 + Linv[1, 0] * e2)   # dP/dU (in the u,v plane)
Tw = Tw + np.outer(dhu * Linv[0, 0] + dhv * Linv[1, 0], AXIS)
Tw -= Nw * (Tw * Nw).sum(1, keepdims=True); Tw /= np.linalg.norm(Tw, axis=1, keepdims=True)
UV0 = np.c_[np.ones(len(pts)), pu, pv] @ cuv

# sanity: same recipe on the rim verts vs their stored data
rimN = nor[loop] @ R.T; rimN /= np.linalg.norm(rimN, axis=1, keepdims=True)
dh_u = coef[1] + 2 * coef[3] * U[loop] + coef[4] * V[loop]; dh_v = coef[2] + coef[4] * U[loop] + 2 * coef[5] * V[loop]
fitN = np.cross(e1[None] + np.outer(dh_u, AXIS), e2[None] + np.outer(dh_v, AXIS)); fitN /= np.linalg.norm(fitN, axis=1, keepdims=True)
print("HUB rim normal vs fit normal: max angle (deg)", np.degrees(np.arccos(np.clip((rimN * fitN).sum(1), -1, 1))).max().round(2))
print("HUB rim uv vs chart map: max err", np.abs(uv0[loop] - np.c_[np.ones(nL), U[loop], V[loop]] @ cuv).max().round(4))
rimT = tan[loop, :3] @ R.T
fitT = np.outer(np.ones(nL), Linv[0, 0] * e1 + Linv[1, 0] * e2)
fitT -= rimN * (fitT * rimN).sum(1, keepdims=True); fitT /= np.linalg.norm(fitT, axis=1, keepdims=True)
rimT /= np.linalg.norm(rimT, axis=1, keepdims=True)
print("HUB rim tangent vs recipe: max angle (deg)", np.degrees(np.arccos(np.clip((rimT * fitT).sum(1), -1, 1))).max().round(2),
      "w values", np.unique(tan[loop, 3]))
wsign = float(np.sign(np.median(tan[loop, 3])))

new = {
    "POSITION": (np.c_[Pw, np.ones(len(pts))] @ np.linalg.inv(M).T)[:, :3],
    "NORMAL": (Nw @ Rinv.T) / np.linalg.norm(Nw @ Rinv.T, axis=1, keepdims=True),   # R is a rotation here
    "TANGENT": np.c_[Tw @ Rinv.T, np.full(len(pts), wsign)],
    "TEXCOORD_0": UV0,
    "TEXCOORD_1": np.tile(uv1[loop[0]], (len(pts), 1)),
}
assert abs(np.linalg.det(R) - 1) < 1e-6

# winding: glTF front faces are CCW; make every fill triangle face the driver (+AXIS)
allP = np.vstack([W, Pw])
fn = np.cross(allP[fill[:, 1]] - allP[fill[:, 0]], allP[fill[:, 2]] - allP[fill[:, 0]])
flip = fn @ AXIS < 0
fill[flip] = fill[flip][:, [0, 2, 1]]
# reference: winding of the kept cover triangles next to the rim
kr = keep[np.isin(keep, loop).any(1)]
kn = np.cross(W[kr[:, 1]] - W[kr[:, 0]], W[kr[:, 2]] - W[kr[:, 0]])
print("HUB rim-adjacent cover tris facing +axis:", int((kn @ AXIS > 0).sum()), "/", len(kr), "| fill flipped", int(flip.sum()))
area = np.linalg.norm(fn, axis=1) / 2
print("HUB fill min/max tri area (mm2)", (area.min() * 1e6).round(3), (area.max() * 1e6).round(3))

nv = rewrite_prim(MESH_HUB, np.vstack([keep, fill]), new)
print("HUB tris", len(idx), "->", len(keep) + len(fill), "verts", len(pos), "->", nv)
G.save(DST)
tdst = os.path.join(DST, "textures"); os.makedirs(tdst, exist_ok=True)
for fn_ in os.listdir(os.path.join(SRC, "textures")):
    if fn_.lower().endswith(".png") and not os.path.exists(os.path.join(tdst, fn_)):
        shutil.copy2(os.path.join(SRC, "textures", fn_), os.path.join(tdst, fn_))
print("BUILD OK", DST)

import sys, os, numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from jetta_nologo_gl import *

G = Gltf()
g = G.g
MESH = 37
node = G.mesh_node(MESH)
M = G.world(node)
prim = g["meshes"][MESH]["primitives"]; print("prims", len(prim), prim[0]["attributes"], prim[0]["indices"])
p = prim[0]
idx = G.read(p["indices"]).reshape(-1, 3).astype(np.int64)
pos = G.read(p["attributes"]["POSITION"]).astype(float)
nor = G.read(p["attributes"]["NORMAL"]).astype(float)
uv0 = G.read(p["attributes"]["TEXCOORD_0"]).astype(float)
uv1 = G.read(p["attributes"]["TEXCOORD_1"]).astype(float)
W = (np.c_[pos, np.ones(len(pos))] @ M.T)[:, :3]
Wn = nor @ np.linalg.inv(M[:3, :3])  # normal transform (inverse transpose, row vectors)
Wn /= np.linalg.norm(Wn, axis=1, keepdims=True)
print("verts", len(pos), "tris", len(idx), "node scale det", np.linalg.det(M[:3, :3]))

# local frame on the hub: e1, e2 span the face, AXIS is height
e1 = np.cross([0, 1, 0], AXIS); e1 /= np.linalg.norm(e1); e2 = np.cross(AXIS, e1)
d = W - LOGO_C
u, v, h = d @ e1, d @ e2, d @ AXIS
r = np.hypot(u, v)
ring = (r > 0.028) & (r < 0.05) & (np.abs(h) < 0.02) & (Wn @ AXIS > 0.5)
A = np.c_[np.ones(ring.sum()), u[ring], v[ring], u[ring] ** 2, u[ring] * v[ring], v[ring] ** 2]
coef, *_ = np.linalg.lstsq(A, h[ring], rcond=None)
fit = np.c_[np.ones(len(u)), u, v, u ** 2, u * v, v ** 2] @ coef
res = h - fit
print("ring verts", ring.sum(), "fit rms", np.sqrt(np.mean(res[ring] ** 2)))
inner = (r < 0.032) & (np.abs(h) < 0.02)
print("inner verts", inner.sum())
hist = np.histogram(res[inner], bins=[-0.01, -0.003, -0.002, -0.0015, -0.001, -0.0005, -0.0002, 0.0002, 0.0005, 0.001, 0.01])
print("residual hist", hist)
for rr in [0.020, 0.024, 0.025, 0.026, 0.027, 0.028, 0.030]:
    m = inner & (r < rr)
    print("r<%.3f" % rr, m.sum(), "below-surface(>0.3mm)", (m & (res < -0.0003)).sum())
# triangles touching inner region
tin = inner[idx].any(1)
print("tris touching inner", tin.sum())
tc = W[idx].mean(1); tr = np.hypot((tc - LOGO_C) @ e1, (tc - LOGO_C) @ e2)
print("tri radius hist", np.histogram(tr[tin], bins=[0, .005, .01, .015, .02, .025, .03, .035]))
# triangle normals vs axis
tn = np.cross(W[idx[:, 1]] - W[idx[:, 0]], W[idx[:, 2]] - W[idx[:, 0]])
area = np.linalg.norm(tn, axis=1) / 2
tn /= np.maximum(2 * area[:, None], 1e-12)
deep = tin & (res[idx].min(1) < -0.0003)
print("deep tris", deep.sum(), "of which walls(|n.axis|<0.5)", (deep & (np.abs(tn @ AXIS) < 0.5)).sum(), "floor", (deep & (tn @ AXIS > 0.8)).sum())
print("min residual inside", res[inner].min(), "uv0 range inner", uv0[inner].min(0), uv0[inner].max(0))
np.savez(os.path.join(os.environ.get("TEMP", "."), "jnl_probe.npz"), res=res, r=r)

print("fit coef", coef)
surf = (r < 0.05) & (np.abs(h) < 0.02) & (res > -0.0003)
print("surface verts r<0.05", surf.sum())
for nm, U in [("uv0", uv0), ("uv1", uv1)]:
    A2 = np.c_[np.ones(surf.sum()), u[surf], v[surf]]
    cu, *_ = np.linalg.lstsq(A2, U[surf], rcond=None)
    rr_ = U[surf] - A2 @ cu
    print(nm, "affine coef", cu.T.round(2), "resid rms", np.sqrt((rr_ ** 2).mean(0)), "max", np.abs(rr_).max(0))
# split-vertex check: deep tris' top verts vs surface verts at same position
key = np.round(W / 1e-6).astype(np.int64)
_, weld = np.unique(key, axis=0, return_inverse=True); weld = weld.ravel()
top_in_walls = np.unique(idx[deep][~(res[idx[deep]] < -0.0003)])
surf_tris = tin & ~deep
surf_vs = np.unique(idx[surf_tris])
shared = np.intersect1d(top_in_walls, surf_vs)
print("wall-top verts", len(top_in_walls), "shared index with surface tris", len(shared),
      "welded shared", len(np.intersect1d(weld[top_in_walls], weld[surf_vs])))
print("normals of surface verts vs axis: min", (Wn[surf_vs] @ AXIS).min())

# UV charts among surface triangles near the logo (index-connected)
reg = np.where(~deep & (np.hypot((tc - LOGO_C) @ e1, (tc - LOGO_C) @ e2) < 0.05) & (np.abs((tc - LOGO_C) @ AXIS) < 0.02))[0]
par = {}
def f(a):
    while par.setdefault(a, a) != a:
        par[a] = par[par[a]]; a = par[a]
    return a
for t in reg:
    a, b, c = idx[t]; par[f(b)] = f(a); par[f(c)] = f(a)
charts = {}
for t in reg:
    charts.setdefault(f(idx[t][0]), []).append(t)
print("charts", len(charts))
for k, ts in sorted(charts.items(), key=lambda kv: -len(kv[1])):
    vs = np.unique(idx[ts])
    A2 = np.c_[np.ones(len(vs)), u[vs], v[vs]]
    cu, *_ = np.linalg.lstsq(A2, uv0[vs], rcond=None)
    rr_ = uv0[vs] - A2 @ cu
    print(" chart tris", len(ts), "verts", len(vs), "rmin", r[vs].min().round(4), "rmax", r[vs].max().round(4),
          "coef", cu.T.round(2).tolist(), "rms", np.sqrt((rr_ ** 2).mean()).round(4))

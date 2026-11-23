"""Surgically remove the VW roundel from the Jetta steering-wheel hub.

The roundel is a separate floating shell inside mesh 39 ("Object_39", node "Object_88" under
"Int_SW#Material_Atlas_41").  We drop its triangles and its now-unused vertices from that one
primitive, rewriting the data IN PLACE (same byte offsets, smaller counts), so every other byte of
scene.bin, every node/material/texture and the file layout stay identical.

Plain Python (numpy), not Blender.  Usage: python jetta_nologo_strip.py
"""
import json, os, shutil, numpy as np

SRC = r"C:\UnityProjects\VRRR\Assets\Driving\ThirdParty\volkswagen_jetta_gli_2025"
DST = r"C:\UnityProjects\VRRR\ThirdPartyWork\jetta_nologo"
MESH = 39
# logo centre in Blender world coords (-0.350, 0.355, 0.918) -> glTF Y-up world (x, z, -y)
LOGO_C = np.array([-0.350, 0.918, -0.355])
LOGO_UV = np.array([0.167, 1 - 0.908])    # flat colour swatch the roundel samples (glTF V = 1 - Blender V)

g = json.load(open(os.path.join(SRC, "scene.gltf"), encoding="utf-8"))
binb = bytearray(open(os.path.join(SRC, "scene.bin"), "rb").read())

NC = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4}
DT = {5126: np.float32, 5125: np.uint32, 5123: np.uint16, 5121: np.uint8}


def acc_info(i):
    a = g["accessors"][i]; bv = g["bufferViews"][a["bufferView"]]
    n = NC[a["type"]]; dt = np.dtype(DT[a["componentType"]])
    stride = bv.get("byteStride", n * dt.itemsize)
    start = bv.get("byteOffset", 0) + a.get("byteOffset", 0)
    return a, n, dt, stride, start


def read(i):
    a, n, dt, stride, start = acc_info(i)
    assert stride == n * dt.itemsize, "interleaved data not handled"
    return np.frombuffer(bytes(binb[start:start + a["count"] * stride]), dtype=dt).reshape(a["count"], n).copy()


def write(i, arr):
    a, n, dt, stride, start = acc_info(i)
    assert arr.shape[1] == n and arr.shape[0] <= a["count"]
    raw = arr.astype(dt).tobytes()
    binb[start:start + len(raw)] = raw
    # zero the tail that is no longer referenced (keeps the file deterministic)
    old_len = a["count"] * stride
    binb[start + len(raw):start + old_len] = bytes(old_len - len(raw))
    a["count"] = int(arr.shape[0])
    if "min" in a:
        a["min"] = [float(x) if dt.kind == "f" else int(x) for x in arr.min(0)]
        a["max"] = [float(x) if dt.kind == "f" else int(x) for x in arr.max(0)]


# world matrix of the node that uses the mesh (glTF space)
parent = {c: i for i, n in enumerate(g["nodes"]) for c in n.get("children", [])}


def local(n):
    if "matrix" in n:
        return np.array(n["matrix"], dtype=float).reshape(4, 4).T
    t = np.eye(4); t[:3, 3] = n.get("translation", [0, 0, 0])
    x, y, z, w = n.get("rotation", [0, 0, 0, 1])
    r = np.eye(4); r[:3, :3] = [[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
                                [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
                                [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]]
    s = np.diag(list(n.get("scale", [1, 1, 1])) + [1])
    return t @ r @ s


users = [i for i, n in enumerate(g["nodes"]) if n.get("mesh") == MESH]
assert len(users) == 1, users
node = users[0]
M = np.eye(4); k = node
while k is not None:
    M = local(g["nodes"][k]) @ M; k = parent.get(k)

prim = g["meshes"][MESH]["primitives"]
assert len(prim) == 1
prim = prim[0]
attrs = prim["attributes"]
idx = read(prim["indices"]).reshape(-1, 3).astype(np.int64)
pos = read(attrs["POSITION"]).astype(np.float64)
uv0 = read(attrs["TEXCOORD_0"]).astype(np.float64)
wpos = (np.c_[pos, np.ones(len(pos))] @ M.T)[:, :3]

# connected components over triangles, welding split vertices by position
key = np.round(pos / 1e-6).astype(np.int64)
_, weld = np.unique(key, axis=0, return_inverse=True)
weld = weld.ravel()
par = np.arange(weld.max() + 1)


def find(a):
    while par[a] != a:
        par[a] = par[par[a]]; a = par[a]
    return a


for t in weld[idx]:
    ra, rb, rc = find(t[0]), find(t[1]), find(t[2])
    par[rb] = ra; par[find(rc)] = ra
tri_root = np.array([find(weld[t[0]]) for t in idx])

remove = np.zeros(len(idx), bool)
report = []
for r in np.unique(tri_root):
    tris = np.where(tri_root == r)[0]
    vs = np.unique(idx[tris])
    c = wpos[vs].mean(0)
    uvc = uv0[vs].mean(0)
    d = np.linalg.norm(c - LOGO_C)
    if d < 0.03 and np.linalg.norm(uvc - LOGO_UV) < 0.003:
        ext = wpos[vs].max(0) - wpos[vs].min(0)
        report.append((len(tris), np.round(c, 4).tolist(), np.round(ext, 4).tolist(), np.round(uvc, 3).tolist()))
        remove[tris] = True
print("removing components:", report)
print("triangles before", len(idx), "removed", int(remove.sum()), "after", int((~remove).sum()))

keep_tris = idx[~remove]
used = np.unique(keep_tris)
remap = -np.ones(len(pos), np.int64); remap[used] = np.arange(len(used))
# keep the original vertex order (monotonic remap) so nothing else changes in ordering
new_idx = remap[keep_tris].reshape(-1, 1)
print("vertices before", len(pos), "after", len(used))

for name, ai in attrs.items():
    write(ai, read(ai)[used])
write(prim["indices"], new_idx.astype(np.uint32))

os.makedirs(DST, exist_ok=True)
with open(os.path.join(DST, "scene.bin"), "wb") as f:
    f.write(binb)
# keep the original JSON formatting style (indent width + CRLF line endings)
raw = open(os.path.join(SRC, "scene.gltf"), encoding="utf-8", newline="").read()
nl = "\r\n" if raw.startswith("{\r\n") else "\n"
indent = None
if raw.startswith("{" + nl):
    line2 = raw.split(nl)[1]
    indent = len(line2) - len(line2.lstrip(" "))
new_lines = json.dumps(g, indent=indent, ensure_ascii=False).split("\n")
old_lines = raw.split(nl)
if old_lines and old_lines[-1] == "":
    new_lines.append("")
assert len(new_lines) == len(old_lines), (len(new_lines), len(old_lines))


def same_number(a, b):
    try:
        return float(a.strip().rstrip(",")) == float(b.strip().rstrip(",")) and a.rstrip().endswith(",") == b.rstrip().endswith(",")
    except ValueError:
        return False


# keep the original text for every line whose value did not change (float repr differs only)
merged = [o if (o == n or same_number(o, n)) else n for o, n in zip(old_lines, new_lines)]
with open(os.path.join(DST, "scene.gltf"), "w", encoding="utf-8", newline="") as f:
    f.write(nl.join(merged))
tdst = os.path.join(DST, "textures")
os.makedirs(tdst, exist_ok=True)
for fn in os.listdir(os.path.join(SRC, "textures")):
    if fn.lower().endswith(".png"):
        shutil.copy2(os.path.join(SRC, "textures", fn), os.path.join(tdst, fn))
print("written", DST)

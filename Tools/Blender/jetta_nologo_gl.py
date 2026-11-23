"""Tiny glTF accessor helper shared by the jetta_nologo tools (plain Python + numpy)."""
import json, os, numpy as np

SRC = r"C:\UnityProjects\VRRR\Assets\Driving\ThirdParty\volkswagen_jetta_gli_2025"
DST = r"C:\UnityProjects\VRRR\ThirdPartyWork\jetta_nologo"
NC = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4}
DT = {5126: np.float32, 5125: np.uint32, 5123: np.uint16, 5121: np.uint8}
# glTF world (Y-up) <- Blender world (Z-up):  (x, y, z)_gl = (x, z, -y)_bl
LOGO_C = np.array([-0.350, 0.918, -0.355])
AXIS = np.array([0.0, 0.7156, 0.6986]); AXIS /= np.linalg.norm(AXIS)   # hub facing direction (towards driver)


class Gltf:
    def __init__(self, folder=SRC):
        self.folder = folder
        self.raw = open(os.path.join(folder, "scene.gltf"), encoding="utf-8", newline="").read()
        self.g = json.loads(self.raw)
        self.bin = bytearray(open(os.path.join(folder, "scene.bin"), "rb").read())
        self.parent = {c: i for i, n in enumerate(self.g["nodes"]) for c in n.get("children", [])}

    def info(self, i):
        a = self.g["accessors"][i]; bv = self.g["bufferViews"][a["bufferView"]]
        n = NC[a["type"]]; dt = np.dtype(DT[a["componentType"]])
        stride = bv.get("byteStride", n * dt.itemsize)
        assert stride == n * dt.itemsize
        return a, n, dt, stride, bv.get("byteOffset", 0) + a.get("byteOffset", 0)

    def read(self, i):
        a, n, dt, stride, s = self.info(i)
        return np.frombuffer(bytes(self.bin[s:s + a["count"] * stride]), dtype=dt).reshape(a["count"], n).copy()

    def capacity(self, i):
        return self.info(i)[0]["count"]

    def write(self, i, arr, capacity):
        """Write arr in place at accessor i's offset; capacity = ORIGINAL element count (region size)."""
        a, n, dt, stride, s = self.info(i)
        assert arr.shape[1] == n and arr.shape[0] <= capacity, (arr.shape, capacity)
        raw = np.ascontiguousarray(arr.astype(dt)).tobytes()
        self.bin[s:s + len(raw)] = raw
        self.bin[s + len(raw):s + capacity * stride] = bytes(capacity * stride - len(raw))
        a["count"] = int(arr.shape[0])
        if "min" in a:
            a["min"] = [float(x) if dt.kind == "f" else int(x) for x in arr.min(0)]
            a["max"] = [float(x) if dt.kind == "f" else int(x) for x in arr.max(0)]

    def local(self, n):
        if "matrix" in n:
            return np.array(n["matrix"], dtype=float).reshape(4, 4).T
        t = np.eye(4); t[:3, 3] = n.get("translation", [0, 0, 0])
        x, y, z, w = n.get("rotation", [0, 0, 0, 1])
        r = np.eye(4); r[:3, :3] = [[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
                                    [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
                                    [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]]
        return t @ r @ np.diag(list(n.get("scale", [1, 1, 1])) + [1])

    def world(self, node):
        M = np.eye(4); k = node
        while k is not None:
            M = self.local(self.g["nodes"][k]) @ M; k = self.parent.get(k)
        return M

    def mesh_node(self, mesh):
        users = [i for i, n in enumerate(self.g["nodes"]) if n.get("mesh") == mesh]
        assert len(users) == 1, users
        return users[0]

    def save(self, folder=DST):
        os.makedirs(folder, exist_ok=True)
        with open(os.path.join(folder, "scene.bin"), "wb") as f:
            f.write(self.bin)
        raw = self.raw
        nl = "\r\n" if raw.startswith("{\r\n") else "\n"
        line2 = raw.split(nl)[1]
        indent = len(line2) - len(line2.lstrip(" "))
        new_lines = json.dumps(self.g, indent=indent, ensure_ascii=False).split("\n")
        old_lines = raw.split(nl)
        if old_lines[-1] == "":
            new_lines.append("")
        assert len(new_lines) == len(old_lines)

        def same(a, b):
            try:
                return float(a.strip().rstrip(",")) == float(b.strip().rstrip(",")) and a.rstrip().endswith(",") == b.rstrip().endswith(",")
            except ValueError:
                return False
        merged = [o if (o == n or same(o, n)) else n for o, n in zip(old_lines, new_lines)]
        with open(os.path.join(folder, "scene.gltf"), "w", encoding="utf-8", newline="") as f:
            f.write(nl.join(merged))

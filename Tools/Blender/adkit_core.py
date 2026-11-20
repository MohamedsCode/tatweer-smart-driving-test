# Abu Dhabi architecture kit - core helpers (run inside Blender via the Blender MCP socket).
# Coordinates: metres, Z up. Every module's street-facing FRONT faces -Y (Blender front view), centred on X,
# ground at Z = 0. Colours are stored in a colour attribute "Col" (sRGB); key colours are repainted per building in
# Unity: KEY_WALL (magenta), KEY_TRIM (cyan), KEY_ACCENT (yellow). Vertex alpha = gloss.
import bpy, bmesh, math, random
from mathutils import Vector, Matrix

KEY_WALL = (1.0, 0.0, 1.0)
KEY_TRIM = (0.0, 1.0, 1.0)
KEY_ACCENT = (1.0, 1.0, 0.0)
GLASS = (0.16, 0.22, 0.26)
GLASS_DARK = (0.10, 0.13, 0.16)
FRAME = (0.23, 0.21, 0.19)          # dark bronze aluminium
FRAME_WHITE = (0.86, 0.86, 0.84)
METAL = (0.32, 0.33, 0.34)
WOOD = (0.40, 0.26, 0.15)
DOOR_DARK = (0.18, 0.16, 0.14)
ROOF = (0.66, 0.64, 0.60)
CONCRETE = (0.72, 0.70, 0.66)
FABRIC = (0.93, 0.92, 0.88)
STONE = (0.80, 0.72, 0.60)
MASH = (0.78, 0.70, 0.56)            # mashrabiya / screen
AC = (0.85, 0.86, 0.86)
TANK = (0.88, 0.88, 0.86)
ASPHALT = (0.24, 0.24, 0.25)
PLANT = (0.24, 0.36, 0.18)
GLOSS = {GLASS: .85, GLASS_DARK: .85, METAL: .35, FRAME: .3, FRAME_WHITE: .25}


class Builder:
    """Accumulates geometry in one bmesh with a per-face-corner colour layer."""

    def __init__(self, name):
        self.name = name
        self.bm = bmesh.new()
        self.col = self.bm.loops.layers.color.new("Col")
        self.M = Matrix.Identity(4)
        self.stack = []

    # ---- transform stack (local frames for facades)
    def push(self, m):
        self.stack.append(self.M.copy()); self.M = self.M @ m

    def pop(self):
        self.M = self.stack.pop()

    def _v(self, p):
        return self.bm.verts.new(self.M @ Vector(p))

    def _paint(self, face, color, gloss=None):
        g = GLOSS.get(tuple(color), .05) if gloss is None else gloss
        c = (color[0], color[1], color[2], g)
        for l in face.loops: l[self.col] = c

    def quad(self, a, b, c, d, color, gloss=None):
        vs = [self._v(a), self._v(b), self._v(c), self._v(d)]
        if self.M.determinant() < 0: vs.reverse()          # mirrored frame (facade frames): keep normals outward
        f = self.bm.faces.new(vs); self._paint(f, color, gloss); return f

    def oquad(self, a, b, c, d, hint, color, gloss=None):
        """Quad whose normal is forced to agree with 'hint' (local direction)."""
        A, B, D = Vector(a), Vector(b), Vector(d)
        n = (B - A).cross(D - A)
        if n.dot(Vector(hint)) < 0: a, b, c, d = b, a, d, c
        return self.quad(a, b, c, d, color, gloss)

    def opoly(self, pts, hint, color, gloss=None):
        P = [Vector(p) for p in pts]
        n = (P[1] - P[0]).cross(P[2] - P[0])
        if n.dot(Vector(hint)) < 0: pts = list(reversed(pts))
        return self.poly(pts, color, gloss)

    def poly(self, pts, color, gloss=None):
        vs = [self._v(p) for p in pts]
        if self.M.determinant() < 0: vs.reverse()
        f = self.bm.faces.new(vs); self._paint(f, color, gloss); return f

    def box(self, mn, mx, color, bevel=0.0, faces="all", gloss=None):
        """Axis-aligned box in the current frame. faces: 'all' or a string of letters among
        x X y Y z Z (min/max sides) to keep. bevel > 0 chamfers the vertical + top edges."""
        x0, y0, z0 = mn; x1, y1, z1 = mx
        if bevel > 0:
            b = min(bevel, (x1 - x0) * .45, (y1 - y0) * .45, (z1 - z0) * .45)
            # chamfered box: an octagonal prism (corners cut) with a chamfered top ring
            ring = [(x0 + b, y0), (x1 - b, y0), (x1, y0 + b), (x1, y1 - b), (x1 - b, y1), (x0 + b, y1), (x0, y1 - b), (x0, y0 + b)]
            inner = [(x0 + b, y0 + b), (x1 - b, y0 + b), (x1 - b, y0 + b), (x1 - b, y1 - b), (x1 - b, y1 - b), (x0 + b, y1 - b), (x0 + b, y1 - b), (x0 + b, y0 + b)]
            # sides
            for i in range(8):
                (ax, ay), (bx, by) = ring[i], ring[(i + 1) % 8]
                self.quad((ax, ay, z0), (bx, by, z0), (bx, by, z1 - b), (ax, ay, z1 - b), color, gloss)
            # top chamfer band
            top_in = [(x0 + b, y0 + b), (x1 - b, y0 + b), (x1 - b, y0 + b), (x1 - b, y1 - b), (x1 - b, y1 - b), (x0 + b, y1 - b), (x0 + b, y1 - b), (x0 + b, y0 + b)]
            for i in range(8):
                (ax, ay), (bx, by) = ring[i], ring[(i + 1) % 8]
                (cx, cy), (dx, dy) = top_in[(i + 1) % 8], top_in[i]
                if (cx, cy) == (dx, dy):
                    self.poly([(ax, ay, z1 - b), (bx, by, z1 - b), (cx, cy, z1)], color, gloss)
                else:
                    self.quad((ax, ay, z1 - b), (bx, by, z1 - b), (cx, cy, z1), (dx, dy, z1), color, gloss)
            self.quad((x0 + b, y0 + b, z1), (x1 - b, y0 + b, z1), (x1 - b, y1 - b, z1), (x0 + b, y1 - b, z1), color, gloss)
            return
        keep = "xXyYzZ" if faces == "all" else faces
        if "y" in keep: self.quad((x0, y0, z0), (x1, y0, z0), (x1, y0, z1), (x0, y0, z1), color, gloss)
        if "Y" in keep: self.quad((x1, y1, z0), (x0, y1, z0), (x0, y1, z1), (x1, y1, z1), color, gloss)
        if "x" in keep: self.quad((x0, y1, z0), (x0, y0, z0), (x0, y0, z1), (x0, y1, z1), color, gloss)
        if "X" in keep: self.quad((x1, y0, z0), (x1, y1, z0), (x1, y1, z1), (x1, y0, z1), color, gloss)
        if "Z" in keep: self.quad((x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1), color, gloss)
        if "z" in keep: self.quad((x0, y1, z0), (x1, y1, z0), (x1, y0, z0), (x0, y0, z0), color, gloss)

    def cyl(self, c, r, h, color, seg=10, caps=True, gloss=None):
        cx, cy, cz = c
        pts = [(cx + r * math.cos(2 * math.pi * i / seg), cy + r * math.sin(2 * math.pi * i / seg)) for i in range(seg)]
        for i in range(seg):
            (ax, ay), (bx, by) = pts[i], pts[(i + 1) % seg]
            self.quad((ax, ay, cz), (bx, by, cz), (bx, by, cz + h), (ax, ay, cz + h), color, gloss)
        if caps: self.poly([(x, y, cz + h) for x, y in pts], color, gloss)

    def dome(self, c, r, color, seg=12, rings=5, gloss=None, squash=1.0):
        cx, cy, cz = c
        for j in range(rings):
            a0, a1 = j / rings * math.pi / 2, (j + 1) / rings * math.pi / 2
            for i in range(seg):
                t0, t1 = 2 * math.pi * i / seg, 2 * math.pi * (i + 1) / seg
                def P(a, t): return (cx + r * math.cos(a) * math.cos(t), cy + r * math.cos(a) * math.sin(t), cz + r * squash * math.sin(a))
                if j == rings - 1:
                    self.poly([P(a0, t0), P(a0, t1), (cx, cy, cz + r * squash)], color, gloss)
                else:
                    self.quad(P(a0, t0), P(a0, t1), P(a1, t1), P(a1, t0), color, gloss)

    def lathe(self, c, profile, color, seg=16, gloss=None, cap=True):
        """Surface of revolution around Z through c; profile = [(radius, height), ...] from bottom to top."""
        cx, cy, cz = c
        for j in range(len(profile) - 1):
            (r0, z0), (r1, z1) = profile[j], profile[j + 1]
            for i in range(seg):
                t0, t1 = 2 * math.pi * i / seg, 2 * math.pi * (i + 1) / seg
                a = (cx + r0 * math.cos(t0), cy + r0 * math.sin(t0), cz + z0); b = (cx + r0 * math.cos(t1), cy + r0 * math.sin(t1), cz + z0)
                d = (cx + r1 * math.cos(t0), cy + r1 * math.sin(t0), cz + z1); e = (cx + r1 * math.cos(t1), cy + r1 * math.sin(t1), cz + z1)
                out = (math.cos((t0 + t1) / 2), math.sin((t0 + t1) / 2), 0.0)
                if r1 < 1e-4: self.opoly([a, b, d], (out[0], out[1], .5), color, gloss)
                elif r0 < 1e-4: self.opoly([a, e, d], (out[0], out[1], -.5), color, gloss)
                else: self.oquad(a, b, e, d, out, color, gloss)
        r, z = profile[-1]
        if cap and r > 1e-4:
            self.opoly([(cx + r * math.cos(2 * math.pi * i / seg), cy + r * math.sin(2 * math.pi * i / seg), cz + z) for i in range(seg)], (0, 0, 1), color, gloss)

    # ---- facade frame: local (u along the facade, v up, w towards the street) -> world
    @staticmethod
    def facade_matrix(origin, side):
        """side: 'front' (-Y), 'back' (+Y), 'left' (-X), 'right' (+X). Local u runs left->right as seen from outside."""
        o = Vector(origin)
        if side == "front": U, W = Vector((1, 0, 0)), Vector((0, -1, 0))
        elif side == "back": U, W = Vector((-1, 0, 0)), Vector((0, 1, 0))
        elif side == "left": U, W = Vector((0, -1, 0)), Vector((-1, 0, 0))
        else: U, W = Vector((0, 1, 0)), Vector((1, 0, 0))
        V = Vector((0, 0, 1))
        m = Matrix.Identity(4)
        m.col[0][:3] = U; m.col[1][:3] = W; m.col[2][:3] = V; m.col[3][:3] = o
        return m   # local (x=u, y=w (outward), z=v)

    def wall(self, u0, u1, v0, v1, holes, color, w=0.0):
        """Flat wall in the local facade frame (outward +y) at depth w with rectangular holes [(u0,u1,v0,v1)]."""
        us = sorted(set([u0, u1] + [h[0] for h in holes] + [h[1] for h in holes]))
        vs = sorted(set([v0, v1] + [h[2] for h in holes] + [h[3] for h in holes]))
        for i in range(len(us) - 1):
            for j in range(len(vs) - 1):
                a, b, c, d = us[i], us[i + 1], vs[j], vs[j + 1]
                if a < u0 - 1e-6 or b > u1 + 1e-6 or c < v0 - 1e-6 or d > v1 + 1e-6: continue
                mu, mv = (a + b) / 2, (c + d) / 2
                if any(h[0] < mu < h[1] and h[2] < mv < h[3] for h in holes): continue
                self.oquad((a, w, c), (b, w, c), (b, w, d), (a, w, d), (0, 1, 0), color)

    def window(self, u0, u1, v0, v1, depth=.22, frame=FRAME, mullions=1, transoms=0, sill=True, reveal=None, glass=GLASS, w=0.0, frame_w=.06):
        """Recessed window in a hole of the local wall: reveals, glass, frame and mullions, sill."""
        rv = reveal or KEY_TRIM
        d = w - depth
        # reveals (inward-facing)
        self.oquad((u0, w, v0), (u0, d, v0), (u0, d, v1), (u0, w, v1), (1, 0, 0), rv)
        self.oquad((u1, d, v0), (u1, w, v0), (u1, w, v1), (u1, d, v1), (-1, 0, 0), rv)
        self.oquad((u0, d, v1), (u1, d, v1), (u1, w, v1), (u0, w, v1), (0, 0, -1), rv)
        self.oquad((u0, w, v0), (u1, w, v0), (u1, d, v0), (u0, d, v0), (0, 0, 1), rv)
        # glass
        self.oquad((u0, d, v0), (u1, d, v0), (u1, d, v1), (u0, d, v1), (0, 1, 0), glass)
        fw = frame_w; fd = d + .035
        # frame (outer rectangle) as 4 thin boxes, front faces only
        self.box((u0, d, v0), (u1, fd, v0 + fw), frame, faces="yZ" if False else "Yz")
        self.box((u0, d, v1 - fw), (u1, fd, v1), frame, faces="Yz")
        self.box((u0, d, v0), (u0 + fw, fd, v1), frame, faces="YX")
        self.box((u1 - fw, d, v0), (u1, fd, v1), frame, faces="Yx")
        for k in range(1, mullions + 1):
            x = u0 + (u1 - u0) * k / (mullions + 1)
            self.box((x - fw / 2, d, v0), (x + fw / 2, fd, v1), frame, faces="YxX")
        for k in range(1, transoms + 1):
            z = v0 + (v1 - v0) * k / (transoms + 1)
            self.box((u0, d, z - fw / 2), (u1, fd, z + fw / 2), frame, faces="YzZ")
        if sill:
            self.box((u0 - .06, w - .02, v0 - .08), (u1 + .06, w + .07, v0), KEY_TRIM, faces="YxXZz")

    def railing_glass(self, u0, u1, v, w, h=1.05):
        self.box((u0, w - .03, v), (u1, w, v + h), GLASS, faces="yY")
        self.box((u0, w - .05, v + h), (u1, w + .02, v + h + .05), METAL, faces="yYZ")
        for x in (u0 + .03, u1 - .03):
            self.box((x - .025, w - .05, v), (x + .025, w + .01, v + h), METAL, faces="yYxX")

    def railing_bars(self, u0, u1, v, w, h=1.05, color=METAL, step=.14):
        self.box((u0, w - .04, v + h - .05), (u1, w + .01, v + h), color, faces="yYZ")
        self.box((u0, w - .04, v + .08), (u1, w + .01, v + .12), color, faces="yYZ")
        n = max(2, int((u1 - u0) / step))
        for i in range(n + 1):
            x = u0 + (u1 - u0) * i / n
            self.box((x - .012, w - .03, v + .08), (x + .012, w, v + h - .05), color, faces="YxX")

    def mashrabiya(self, u0, u1, v0, v1, w, color=MASH, cell=.22, bar=.035):
        """Lattice screen (geometric grid) standing proud of the facade."""
        self.box((u0 - .05, w, v0 - .05), (u1 + .05, w + .06, v1 + .05), color, faces="yYxXzZ" if False else "YxXzZ")  # frame back plate edges
        nu, nv = max(2, int((u1 - u0) / cell)), max(2, int((v1 - v0) / cell))
        for i in range(nu + 1):
            x = u0 + (u1 - u0) * i / nu
            self.box((x - bar / 2, w + .06, v0), (x + bar / 2, w + .1, v1), color, faces="YxX")
        for j in range(nv + 1):
            z = v0 + (v1 - v0) * j / nv
            self.box((u0, w + .06, z - bar / 2), (u1, w + .1, z + bar / 2), color, faces="YzZ")

    def louvres(self, u0, u1, v0, v1, w, n, color=KEY_ACCENT, depth=.25):
        for i in range(n):
            z = v0 + (v1 - v0) * (i + .5) / n
            self.box((u0, w, z - .03), (u1, w + depth, z + .03), color, faces="YzZxX")

    def merlons(self, x0, x1, y, z, outward, color, step=.6, h=.45):
        """Stepped/triangular crenellations (shurrafat) along a parapet top; outward: +1 or -1 in y of the frame."""
        n = max(1, int((x1 - x0) / step))
        for i in range(n):
            a = x0 + (x1 - x0) * i / n + .08; b = x0 + (x1 - x0) * (i + 1) / n - .08; m = (a + b) / 2
            t = .18
            for yy in (y, y - t * outward):
                pass
            # simple prism: triangle front & back + two slopes
            f1 = (a, y, z); f2 = (b, y, z); f3 = (m, y, z + h)
            b1 = (a, y - t * outward, z); b2 = (b, y - t * outward, z); b3 = (m, y - t * outward, z + h)
            self.opoly([f1, f2, f3], (0, outward, 0), color); self.opoly([b2, b1, b3], (0, -outward, 0), color)
            self.oquad(f2, b2, b3, f3, (1, 0, .5), color); self.oquad(b1, f1, f3, b3, (-1, 0, .5), color)

    def sail(self, corners, color=FABRIC, sag=.25, n=4):
        """Tensile shade sail between 4 corners with a gentle sag."""
        a, b, c, d = [Vector(x) for x in corners]
        grid = []
        for i in range(n + 1):
            row = []
            for j in range(n + 1):
                s, t = i / n, j / n
                p = a.lerp(b, s).lerp(d.lerp(c, s), t)
                p.z -= sag * 4 * s * (1 - s) * 4 * t * (1 - t) / 4
                row.append(p)
            grid.append(row)
        for i in range(n):
            for j in range(n):
                q = (tuple(grid[i][j]), tuple(grid[i + 1][j]), tuple(grid[i + 1][j + 1]), tuple(grid[i][j + 1]))
                self.oquad(*q, (0, 0, 1), color); self.oquad(*q, (0, 0, -1), color)   # two-sided fabric

    # ---- finish
    def to_object(self, collection=None, smooth_angle=40):
        bm = self.bm
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=.0005)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces) if False else None
        me = bpy.data.meshes.new(self.name)
        bm.to_mesh(me); bm.free()
        ob = bpy.data.objects.new(self.name, me)
        (collection or bpy.context.scene.collection).objects.link(ob)
        try:
            me.shade_flat()
        except Exception:
            pass
        return ob


def clear_kit(prefix=("AD_",)):
    for ob in list(bpy.data.objects):
        if ob.name.startswith(prefix): bpy.data.objects.remove(ob, do_unlink=True)
    for me in list(bpy.data.meshes):
        if me.users == 0: bpy.data.meshes.remove(me)


def kit_collection(name="AbuDhabiKit"):
    col = bpy.data.collections.get(name)
    if not col:
        col = bpy.data.collections.new(name); bpy.context.scene.collection.children.link(col)
    return col

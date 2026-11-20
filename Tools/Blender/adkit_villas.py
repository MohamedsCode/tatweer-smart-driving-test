# Abu Dhabi kit - villas and compound pieces. Front faces -Y. Uses adkit_core (exec'd first).
import math

FF = 4.2      # ground storey
SF = 3.7      # first storey


def facade(B, origin, side, length, height, holes, color=KEY_WALL):
    B.push(Builder.facade_matrix(origin, side))
    B.wall(0, length, 0, height, holes, color)
    B.pop()


def windows_on(B, origin, side, specs):
    """specs: list of (u0,u1,v0,v1, kind) kind in: 'win','tall','door','mash'"""
    B.push(Builder.facade_matrix(origin, side))
    for (u0, u1, v0, v1, kind) in specs:
        if kind == "door":
            B.window(u0, u1, v0, v1, depth=.35, frame=WOOD, mullions=1, transoms=0, sill=False, glass=WOOD, reveal=KEY_ACCENT, frame_w=.08)
        elif kind == "glazed":
            B.window(u0, u1, v0, v1, depth=.25, frame=FRAME, mullions=2, transoms=1, sill=False)
        else:
            B.window(u0, u1, v0, v1, depth=.24, frame=FRAME, mullions=1 if (u1 - u0) > 1.1 else 0, transoms=1 if kind == "tall" else 0)
            if kind == "mash":
                B.mashrabiya(u0 + .05, u1 - .05, v0 + .05, v1 - .05, .02)
            # arched head trim (pointed): a shallow raised band above the window
            m = (u0 + u1) / 2
            B.opoly([(u0 - .12, .02, v1 + .05), (u1 + .12, .02, v1 + .05), (m, .02, v1 + .42)], (0, 1, 0), KEY_TRIM)
    B.pop()


def band(B, x0, x1, y0, y1, z, h, color=KEY_TRIM, out=.12, inset=.25):
    """Projecting cornice band around a rectangle (x0..x1, y0..y1) at height z: a perimeter ring (no hidden slab
    faces spanning the footprint) that overlaps 'inset' into the walls."""
    X0, X1, Y0, Y1 = x0 - out, x1 + out, y0 - out, y1 + out
    B.box((X0, Y0, z), (X1, y0 + inset, z + h), color, faces="yxXzZ")
    B.box((X0, y1 - inset, z), (X1, Y1, z + h), color, faces="YxXzZ")
    B.box((X0, y0 + inset, z), (x0 + inset, y1 - inset, z + h), color, faces="xzZ")
    B.box((x1 - inset, y0 + inset, z), (X1, y1 - inset, z + h), color, faces="XzZ")


def parapet_ring(B, x0, x1, y0, y1, z, h, color, merlons=False, thick=.22):
    B.box((x0, y0, z), (x1, y0 + thick, z + h), color, faces="yYZ")
    B.box((x0, y1 - thick, z), (x1, y1, z + h), color, faces="yYZ")
    B.box((x0, y0, z), (x0 + thick, y1, z + h), color, faces="xXZ")
    B.box((x1 - thick, y0, z), (x1, y1, z + h), color, faces="xXZ")
    if merlons:
        B.merlons(x0 + .2, x1 - .2, y0, z + h, -1, color)
        B.merlons(x0 + .2, x1 - .2, y1, z + h, 1, color)


def roof_kit(B, x0, x1, y0, y1, z, seed, stair=True, pad=.42):
    r = random.Random(seed)
    B.box((x0 - pad, y0 - pad, z), (x1 + pad, y1 + pad, z + .02), ROOF, faces="Z")     # reaches under the parapet: no gaps
    if stair:
        sx = r.uniform(x0 + 1.5, x1 - 5); sy = r.uniform(y0 + 1.5, y1 - 4.5)
        B.box((sx, sy, z), (sx + 3.4, sy + 3, z + 2.7), KEY_WALL, faces="xXyYZ")
        B.box((sx - .1, sy - .1, z + 2.7), (sx + 3.5, sy + 3.1, z + 2.9), KEY_TRIM, faces="xXyYZz")
        B.push(Builder.facade_matrix((sx + .9, sy, z), "front")); B.window(0, 1, 0, 2.1, depth=.08, frame=DOOR_DARK, mullions=0, sill=False, glass=DOOR_DARK); B.pop()
    for i in range(r.randint(1, 2)):
        tx = r.uniform(x0 + 1.2, x1 - 1.2); ty = r.uniform(y0 + 1.2, y1 - 1.2)
        B.cyl((tx, ty, z), .55, 1.25, TANK, seg=10)
    for i in range(r.randint(2, 4)):
        ax = r.uniform(x0 + 1, x1 - 2); ay = r.uniform(y0 + 1, y1 - 2)
        B.box((ax, ay, z), (ax + .9, ay + .7, z + .75), AC, faces="xXyYZ")
        B.box((ax + .1, ay - .01, z + .1), (ax + .8, ay, z + .65), METAL, faces="y")


# ---------------------------------------------------------------- Emirati villa (traditional-influenced), G+1
def villa_emirati(name, seed=1, wing=True, tower=True, lod=0):
    B = Builder(name)
    W, D = 19.0, 13.0                         # main mass footprint
    x0, x1, y0, y1 = -W / 2, W / 2, -D / 2, D / 2
    H1, H2 = FF, FF + SF
    # plinth (stone)
    B.box((x0 - .08, y0 - .08, 0), (x1 + .08, y1 + .08, .55), KEY_ACCENT, faces="xXyYZ")
    if lod == 0:
        # facades with openings
        pu = 6.0                               # portico width (centre front)
        front = [(1.4, 3.0, 1.0, 3.2, "win"), (3.9, 5.5, 1.0, 3.2, "win"), (W - 5.5, W - 3.9, 1.0, 3.2, "win"), (W - 3.0, W - 1.4, 1.0, 3.2, "win"),
                 (1.4, 3.0, H1 + .7, H1 + 2.8, "mash"), (3.9, 5.5, H1 + .7, H1 + 2.8, "win"), (W / 2 - 1.1, W / 2 + 1.1, H1 + .6, H1 + 2.9, "tall"),
                 (W - 5.5, W - 3.9, H1 + .7, H1 + 2.8, "win"), (W - 3.0, W - 1.4, H1 + .7, H1 + 2.8, "mash")]
        holes = [(a, b, c, d) for a, b, c, d, k in front]
        holes.append((W / 2 - pu / 2 + .6, W / 2 + pu / 2 - .6, .55, H1 - .4))   # behind the portico (hidden opening -> recessed door wall)
        facade(B, (x0, y0, .55), "front", W, H2 + .3 - .55, [(a, b, c - .55, d - .55) for a, b, c, d in holes])
        windows_on(B, (x0, y0, .55), "front", [(a, b, c - .55, d - .55, k) for a, b, c, d, k in front])
        # entrance recess with a timber double door
        B.push(Builder.facade_matrix((x0, y0, 0), "front"))
        u0, u1 = W / 2 - pu / 2 + .6, W / 2 + pu / 2 - .6
        B.oquad((u0, -.6, .55), (u1, -.6, .55), (u1, -.6, H1 - .4), (u0, -.6, H1 - .4), (0, 1, 0), KEY_WALL)
        B.oquad((u0, 0, .55), (u0, -.6, .55), (u0, -.6, H1 - .4), (u0, 0, H1 - .4), (1, 0, 0), KEY_TRIM)
        B.oquad((u1, -.6, .55), (u1, 0, .55), (u1, 0, H1 - .4), (u1, -.6, H1 - .4), (-1, 0, 0), KEY_TRIM)
        B.oquad((u0, -.6, H1 - .4), (u1, -.6, H1 - .4), (u1, 0, H1 - .4), (u0, 0, H1 - .4), (0, 0, -1), KEY_TRIM)
        B.push(Matrix.Translation((0, -.6, 0)))
        B.wall(u0, u1, .55, H1 - .4, [(W / 2 - 1.1, W / 2 + 1.1, .55, 3.4)], KEY_WALL)
        B.window(W / 2 - 1.1, W / 2 + 1.1, .55, 3.4, depth=.12, frame=WOOD, mullions=1, sill=False, glass=WOOD, reveal=KEY_ACCENT, frame_w=.1)
        B.pop(); B.pop()
        # sides and back
        side_specs = [(2.0, 3.6, 1.0, 3.2, "win"), (D - 3.6, D - 2.0, 1.0, 3.2, "win"), (2.0, 3.6, H1 + .7, H1 + 2.8, "win"), (D - 3.6, D - 2.0, H1 + .7, H1 + 2.8, "mash")]
        for side, org, L in (("left", (x0, y1, .55), D), ("right", (x1, y0, .55), D)):
            facade(B, org, side, L, H2 + .3 - .55, [(a, b, c - .55, d - .55) for a, b, c, d, k in side_specs])
            windows_on(B, org, side, [(a, b, c - .55, d - .55, k) for a, b, c, d, k in side_specs])
        back_specs = [(2.0, 4.0, 1.0, 3.2, "win"), (W / 2 - 1.5, W / 2 + 1.5, .55, 3.0, "glazed"), (W - 4.0, W - 2.0, 1.0, 3.2, "win"),
                      (2.0, 4.0, H1 + .7, H1 + 2.8, "win"), (W - 4.0, W - 2.0, H1 + .7, H1 + 2.8, "win")]
        facade(B, (x1, y1, .55), "back", W, H2 + .3 - .55, [(a, b, max(0, c - .55), d - .55) for a, b, c, d, k in back_specs])
        windows_on(B, (x1, y1, .55), "back", [(a, b, max(0, c - .55), d - .55, k) for a, b, c, d, k in back_specs])
        # portico: piers + pointed arch + flat roof with crenellations
        px0, px1, py0 = -pu / 2, pu / 2, y0 - 2.4
        for px in (px0, px1 - .8):
            B.box((px, py0, 0), (px + .8, y0, H1 + .9), KEY_WALL, bevel=.06)
            B.box((px - .06, py0 - .06, 0), (px + .86, y0, .7), KEY_ACCENT, faces="xXyZ")
        B.box((px0, py0, H1 + .9), (px1, y0, H1 + 1.5), KEY_WALL, faces="xXyZz")
        B.box((px0 - .1, py0 - .1, H1 + 1.5), (px1 + .1, y0, H1 + 1.65), KEY_TRIM, faces="xXyZz")
        # arch face (pointed arch spandrel)
        B.push(Builder.facade_matrix((px0 + .8, py0, 0), "front"))
        span = pu - 1.6; top = H1 + .9; spring = H1 - .9
        segs = 8
        pts_l, pts_r = [], []
        for i in range(segs + 1):
            t = i / segs
            ang = t * math.pi / 2
            pts_l.append((span / 2 - span / 2 * math.cos(ang) * 1.0, -.001, spring + (top - .25 - spring) * math.sin(ang)))
        for i in range(segs):
            (a, _, za), (b, _, zb) = pts_l[i], pts_l[i + 1]
            B.oquad((a, 0, za), (b, 0, zb), (b, 0, top), (a, 0, top), (0, 1, 0), KEY_WALL)
            B.oquad((span - b, 0, zb), (span - a, 0, za), (span - a, 0, top), (span - b, 0, top), (0, 1, 0), KEY_WALL)
            # arch soffit
            B.oquad((a, 0, za), (b, 0, zb), (b, -2.4, zb), (a, -2.4, za), (0, 0, -1), KEY_TRIM)
            B.oquad((span - b, 0, zb), (span - a, 0, za), (span - a, -2.4, za), (span - b, -2.4, zb), (0, 0, -1), KEY_TRIM)
        B.pop()
        parapet_ring(B, px0, px1, py0, y0 + .2, H1 + 1.65, .5, KEY_WALL, merlons=True)
    else:
        # LOD1: simple mass with flat dark window panels
        B.box((x0, y0, .55), (x1, y1, H2 + .3), KEY_WALL, faces="xXyYZ")
        for z0 in (1.0, H1 + .7):
            for u in (1.4, 3.9, W - 5.5, W - 3.0):
                B.box((x0 + u, y0 - .02, z0), (x0 + u + 1.6, y0, z0 + 2.1), GLASS_DARK, faces="y")
        B.box((-3, y0 - 2.4, 0), (3, y0, H1 + 1.65), KEY_WALL, faces="xXyZ")
    # cornices
    band(B, x0, x1, y0, y1, H1 - .1, .25, KEY_TRIM, .1)
    band(B, x0, x1, y0, y1, H2 + .3, .28, KEY_TRIM, .14)
    parapet_ring(B, x0 - .14, x1 + .14, y0 - .14, y1 + .14, H2 + .58, .75, KEY_WALL, merlons=(lod == 0))
    if lod == 0:
        roof_kit(B, x0 + .3, x1 - .3, y0 + .3, y1 - .3, H2 + .58, seed)                   # at the cornice top: no slot
    if tower:
        # wind-tower (barjeel) motif on the front-left corner
        tx0, ty0 = x0 + .6, y0 + .6
        B.box((tx0, ty0, H2 + .3), (tx0 + 2.6, ty0 + 2.6, H2 + 3.6), KEY_WALL, faces="xXyYZ")
        B.box((tx0 - .12, ty0 - .12, H2 + 3.6), (tx0 + 2.72, ty0 + 2.72, H2 + 3.8), KEY_TRIM, faces="xXyYZz")
        if lod == 0:
            for side, org in (("front", (tx0, ty0, H2 + .3)), ("left", (tx0, ty0 + 2.6, H2 + .3))):
                B.push(Builder.facade_matrix(org, side))
                for k in range(3):
                    u = .45 + k * .7
                    B.box((u, -.12, .9), (u + .28, 0, 3.0), KEY_TRIM, faces="yYxXZ")    # projecting fins = barjeel slots
                B.pop()
            B.merlons(tx0, tx0 + 2.6, ty0 - .12, H2 + 3.8, -1, KEY_WALL, step=.65, h=.35)
    if wing:
        # single-storey majlis wing on the right
        wx0, wx1, wy0, wy1 = x1, x1 + 7.5, y0 + 1.2, y1 - .5
        B.box((wx0, wy0, 0), (wx1, wy1, .55), KEY_ACCENT, faces="XyYZ")
        if lod == 0:
            specs = [(1.0, 2.7, 1.0, 3.3, "win"), (3.3, 5.0, 1.0, 3.3, "win"), (5.6, 6.9, 1.0, 3.3, "mash")]
            facade(B, (wx0, wy0, .55), "front", wx1 - wx0, FF - .55, [(a, b, c - .55, d - .55) for a, b, c, d, k in specs])
            windows_on(B, (wx0, wy0, .55), "front", [(a, b, c - .55, d - .55, k) for a, b, c, d, k in specs])
            facade(B, (wx1, wy0, .55), "right", wy1 - wy0, FF - .55, [(2.0, 3.6, .45, 2.7)])
            windows_on(B, (wx1, wy0, .55), "right", [(2.0, 3.6, .45, 2.7, "win")])
            facade(B, (wx1, wy1, .55), "back", wx1 - wx0, FF - .55, [])
        else:
            B.box((wx0, wy0, .55), (wx1, wy1, FF), KEY_WALL, faces="XyYZ")
        band(B, wx0, wx1, wy0, wy1, FF - .05, .25, KEY_TRIM, .1)
        parapet_ring(B, wx0, wx1 + .1, wy0 - .1, wy1 + .1, FF + .2, .6, KEY_WALL, merlons=(lod == 0))
        B.box((wx0, wy0, FF + .2), (wx1, wy1, FF + .22), ROOF, faces="Z")
    return B


# ---------------------------------------------------------------- contemporary Arabic family villa (Khalifa City style):
# stone-clad base with a round-arched ground-floor loggia, screened first-floor balcony, slim parapet, vertical windows.
def villa_contemporary(name, seed=1, lod=0):
    r = random.Random(seed)
    B = Builder(name)
    W, D = 20.0, 14.0
    x0, x1, y0, y1 = -W / 2, W / 2, -D / 2, D / 2
    H1, H2 = 4.0, 4.0 + 3.6
    B.box((x0 - .06, y0 - 3.2, 0), (x1 + .06, y1 + .06, .45), KEY_ACCENT, faces="xXyYZ")       # stone terrace / plinth
    loggia_w = 11.0; lx0 = -loggia_w / 2
    if lod == 0:
        # ground floor: recessed glazed wall behind a loggia of round arches; side rooms with tall windows
        front = [(1.2, 2.6, .9, 3.4, "tall"), (W - 2.6, W - 1.2, .9, 3.4, "tall")]
        holes = [(a, b, c - .45, d - .45) for a, b, c, d, k in front] + [(lx0 - x0, lx0 - x0 + loggia_w, 0, H1 - .45)]
        facade(B, (x0, y0, .45), "front", W, H1 - .45, holes)
        windows_on(B, (x0, y0, .45), "front", [(a, b, c - .45, d - .45, k) for a, b, c, d, k in front])
        # recessed glazed wall
        B.push(Builder.facade_matrix((lx0, y0 + 2.6, .45), "front"))
        B.wall(0, loggia_w, 0, H1 - .45, [(.6, loggia_w - .6, 0, 3.0)], KEY_WALL)
        B.window(.6, loggia_w - .6, 0, 3.0, depth=.12, frame=FRAME, mullions=5, transoms=0, sill=False)
        B.pop()
        # loggia ceiling + side returns
        B.oquad((lx0, y0, H1), (lx0 + loggia_w, y0, H1), (lx0 + loggia_w, y0 + 2.6, H1), (lx0, y0 + 2.6, H1), (0, 0, -1), KEY_TRIM)
        B.oquad((lx0, y0, .45), (lx0, y0 + 2.6, .45), (lx0, y0 + 2.6, H1), (lx0, y0, H1), (1, 0, 0), KEY_WALL)
        B.oquad((lx0 + loggia_w, y0 + 2.6, .45), (lx0 + loggia_w, y0, .45), (lx0 + loggia_w, y0, H1), (lx0 + loggia_w, y0 + 2.6, H1), (-1, 0, 0), KEY_WALL)
        # arcade: 4 round arches on slender piers
        n = 4; span = loggia_w / n
        B.push(Builder.facade_matrix((lx0, y0, 0), "front"))
        for i in range(n):
            a0, a1 = i * span + .22, (i + 1) * span - .22
            m = (a0 + a1) / 2; rad = (a1 - a0) / 2; spring = H1 - .35 - rad
            seg = 8
            for k in range(seg):
                t0, t1 = math.pi * k / seg, math.pi * (k + 1) / seg
                p0 = (m - rad * math.cos(t0), 0, spring + rad * math.sin(t0)); p1 = (m - rad * math.cos(t1), 0, spring + rad * math.sin(t1))
                B.oquad(p0, p1, (p1[0], 0, H1 + .05), (p0[0], 0, H1 + .05), (0, 1, 0), KEY_WALL)
                B.oquad(p0, p1, (p1[0], -.45, p1[2]), (p0[0], -.45, p0[2]), (0, 0, -1), KEY_TRIM)     # intrados
            B.box((i * span - .22 if i else 0, -.45, .45), (i * span + .22 if i else .22, 0, spring + .02), KEY_WALL, faces="YxXyZ")
            if i: B.box((i * span - .22, -.45, spring), (i * span + .22, 0, H1), KEY_WALL, faces="xX")   # close the gap between arches
        B.box((loggia_w - .22, -.45, .45), (loggia_w, 0, H1 - .35), KEY_WALL, faces="YxXyZ")
        B.pop()
        # first floor: vertical slot windows + a screened balcony over the loggia
        ff = [(1.0, 1.9, .7, 3.0, "tall"), (2.6, 3.5, .7, 3.0, "tall"), (W - 3.5, W - 2.6, .7, 3.0, "tall"), (W - 1.9, W - 1.0, .7, 3.0, "tall"),
              (lx0 - x0 + 1.0, lx0 - x0 + loggia_w - 1.0, 0, 2.9, "glazed")]
        facade(B, (x0, y0, H1 + .3), "front", W, H2 - H1 - .3, [(a, b, c, d) for a, b, c, d, k in ff])
        windows_on(B, (x0, y0, H1 + .3), "front", [(a, b, c, d, k) for a, b, c, d, k in ff])
        B.push(Builder.facade_matrix((x0, y0, H1 + .3), "front"))
        B.railing_bars(lx0 - x0 + .8, lx0 - x0 + loggia_w - .8, 0, 1.0, h=1.1, color=FRAME, step=.12)
        B.mashrabiya(lx0 - x0 + .9, lx0 - x0 + 2.6, 1.3, 2.9, .9, MASH)
        B.mashrabiya(lx0 - x0 + loggia_w - 2.6, lx0 - x0 + loggia_w - .9, 1.3, 2.9, .9, MASH)
        B.pop()
        B.box((lx0 + .6, y0 - 1.1, H1), (lx0 + loggia_w - .6, y0, H1 + .3), KEY_TRIM, faces="xXyZz")      # balcony slab lip
        sides = [(3.0, 4.6, 1.0, 3.3, "win"), (D - 4.6, D - 3.0, 1.0, 3.3, "win"), (5.0, 9.0, H1 + .9, H1 + 3.0, "win")]
        for side, org, L in (("left", (x0, y1, .45), D), ("right", (x1, y0, .45), D)):
            facade(B, org, side, L, H2 - .45, [(a, b, c - .45, d - .45) for a, b, c, d, k in sides])
            windows_on(B, org, side, [(a, b, c - .45, d - .45, k) for a, b, c, d, k in sides])
        back = [(2.0, 8.0, .45, 3.3, "glazed"), (12.0, 14.0, 1.0, 3.3, "win"), (3.0, 5.0, H1 + .9, H1 + 3.0, "win"), (W - 5.0, W - 3.0, H1 + .9, H1 + 3.0, "win")]
        facade(B, (x1, y1, .45), "back", W, H2 - .45, [(a, b, max(0, c - .45), d - .45) for a, b, c, d, k in back])
        windows_on(B, (x1, y1, .45), "back", [(a, b, max(0, c - .45), d - .45, k) for a, b, c, d, k in back])
        # stone cladding piers at the corners
        for x in (x0 - .08, x1 - .62):
            B.box((x, y0 - .08, .45), (x + .7, y0 + .4, H2), KEY_ACCENT, faces="xXyZ")
    else:
        B.box((x0, y0, .45), (x1, y1, H2), KEY_WALL, faces="xXyY")
        B.box((lx0, y0 - .02, .45), (lx0 + loggia_w, y0, H1), GLASS_DARK, faces="y")
    band(B, x0, x1, y0, y1, H1, .3, KEY_TRIM, .1)
    band(B, x0, x1, y0, y1, H2, .25, KEY_TRIM, .16)
    parapet_ring(B, x0 - .16, x1 + .16, y0 - .16, y1 + .16, H2 + .25, .55, KEY_WALL)
    B.box((x0 - .22, y0 - .22, H2 + .8), (x1 + .22, y1 + .22, H2 + .9), KEY_TRIM, faces="xXyYZz") if lod == 1 else None
    if lod == 0: roof_kit(B, x0 + .4, x1 - .4, y0 + .4, y1 - .4, H2 + .25, seed)
    else: B.box((x0, y0, H2 + .25), (x1, y1, H2 + .27), ROOF, faces="Z")
    return B

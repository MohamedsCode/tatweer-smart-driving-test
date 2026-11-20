# Abu Dhabi kit - major landmarks: heritage fort, leaning glass tower, grand mosque. Front faces -Y, ground Z = 0.
import math

GOLD = (0.86, 0.70, 0.36)
MARBLE = (0.95, 0.94, 0.92)
SANDGOLD = (0.88, 0.80, 0.62)


def onion(r, h, n=8):
    """Onion-dome profile: bulges slightly past the drum radius, then rises to a point."""
    pts = []
    for i in range(n + 1):
        t = i / n
        rr = r * (1.0 + .12 * math.sin(t * math.pi * 1.2)) * math.cos(t * math.pi / 2) ** 1.15
        pts.append((max(0.0, rr), h * t))
    pts[-1] = (0.0, h)
    return pts


def finial(B, c, h, gold=GOLD):
    cx, cy, cz = c
    B.cyl((cx, cy, cz), .12 * h / 2, h * .55, gold, seg=6)
    B.lathe((cx, cy, cz + h * .55), [(0.0, 0), (.16 * h, .09 * h), (.15 * h, .2 * h), (0.0, .3 * h)], gold, seg=8, cap=False)
    B.box((cx - .015 * h, cy - .015 * h, cz + h * .85), (cx + .015 * h, cy + .015 * h, cz + h), gold, faces="xXyYZ")


# ---------------------------------------------------------------- heritage fort (coral-stone enclosure, round + square towers)
def fort(name, S=40.0, lod=0):
    B = Builder(name)
    h, t = 9.0, 1.6
    W = KEY_WALL
    x0, x1, y0, y1 = -S / 2, S / 2, -S / 2, S / 2
    g0, g1 = S / 2 - 2.6, S / 2 + 2.6
    # outer faces, wall walk and crenellated parapet
    for side, org in (("front", (x0, y0, 0)), ("back", (x1, y1, 0)), ("left", (x0, y1, 0)), ("right", (x1, y0, 0))):
        B.push(Builder.facade_matrix(org, side))
        B.wall(0, S, 0, h, [(g0, g1, 0, 5.4)] if side == "front" else [], W)
        B.box((0, -t, h - .9), (S, 0, h - .8), KEY_TRIM, faces="Z")
        B.box((0, -.55, h - .8), (S, 0, h + .9), W, faces="yYZ")
        if lod == 0:
            B.merlons(.3, S - .3, 0, h + .9, 1, W, step=.9, h=.55)
            n = int(S / 4)
            for k in range(1, n):
                u = k * S / n
                if side == "front" and abs(u - S / 2) < 4: continue
                B.box((u - .09, -.05, 5.6), (u + .09, 0, 7.4), DOOR_DARK, faces="Y")               # arrow slits
                B.box((u - .35, 0, 0), (u + .35, .25, h), W, faces="YxX")                         # buttress strips
        B.pop()
    # courtyard-side faces of the walls
    for side, org in (("back", (x1 - t, y0 + t, 0)), ("front", (x0 + t, y1 - t, 0)), ("right", (x0 + t, y0 + t, 0)), ("left", (x1 - t, y1 - t, 0))):
        L = S - 2 * t
        B.push(Builder.facade_matrix(org, side))
        B.wall(0, L, 0, h - .9, [(L / 2 - 2.6, L / 2 + 2.6, 0, 5.4)] if side == "back" else [], KEY_TRIM)
        B.pop()
    # gate passage with a studded timber gate
    B.push(Builder.facade_matrix((x0, y0, 0), "front"))
    B.oquad((g0, 0, 0), (g0, -t, 0), (g0, -t, 5.4), (g0, 0, 5.4), (1, 0, 0), KEY_TRIM)
    B.oquad((g1, -t, 0), (g1, 0, 0), (g1, 0, 5.4), (g1, -t, 5.4), (-1, 0, 0), KEY_TRIM)
    B.oquad((g0, -t, 5.4), (g1, -t, 5.4), (g1, 0, 5.4), (g0, 0, 5.4), (0, 0, -1), KEY_TRIM)
    B.box((g0 + .2, -.7, 0), (g1 - .2, -.6, 5.2), WOOD, faces="Y")
    if lod == 0:
        for k in range(7):
            u = g0 + .5 + k * (g1 - g0 - 1) / 6
            for z in (1.2, 2.6, 4.0):
                B.box((u - .06, -.6, z - .06), (u + .06, -.55, z + .06), (0.62, 0.50, 0.30), faces="Y")
    B.pop()
    # projecting gatehouse (two piers + lintel block + crenellations)
    gx0, gx1 = -5.4, 5.4
    B.box((gx0, y0 - 2.2, 0), (gx0 + 2.6, y0, h + 2.4), W, bevel=.12)
    B.box((gx1 - 2.6, y0 - 2.2, 0), (gx1, y0, h + 2.4), W, bevel=.12)
    B.box((gx0 + 2.6, y0 - 2.2, 6.0), (gx1 - 2.6, y0, h + 2.4), W, faces="yzZ")
    B.box((gx0 - .15, y0 - 2.35, h + 2.4), (gx1 + .15, y0 + .1, h + 2.7), KEY_TRIM, faces="xXyYZz")
    if lod == 0:
        B.merlons(gx0, gx1, y0 - 2.35, h + 2.7, -1, W, step=.9, h=.55)
    # corner towers: round at the front, square at the back
    for (cx, cy, rnd) in ((x0, y0, True), (x1, y0, True), (x0, y1, False), (x1, y1, False)):
        if rnd:
            R, H = 4.2, 15.0
            sg = 24 if lod == 0 else 12
            B.lathe((cx, cy, 0), [(R * 1.12, 0), (R * 1.02, 2.0), (R, H)], W, seg=sg, cap=False)
            B.cyl((cx, cy, H), R + .25, .5, KEY_TRIM, seg=sg)
            if lod == 0:
                for k in range(12):
                    a = 2 * math.pi * k / 12; ca, sa = math.cos(a), math.sin(a)
                    B.box((cx + ca * R - .35, cy + sa * R - .35, H + .5), (cx + ca * R + .35, cy + sa * R + .35, H + 1.3), W, faces="xXyYZ")
                for k in range(4):
                    a = 2 * math.pi * k / 4 + .4; ca, sa = math.cos(a), math.sin(a)
                    B.box((cx + ca * (R + .02) - .1, cy + sa * (R + .02) - .1, 9), (cx + ca * (R + .02) + .1, cy + sa * (R + .02) + .1, 11), DOOR_DARK, faces="xXyY")
        else:
            T2, H = 3.2, 13.0
            B.box((cx - T2, cy - T2, 0), (cx + T2, cy + T2, H), W, bevel=.15)
            B.box((cx - T2 - .2, cy - T2 - .2, H), (cx + T2 + .2, cy + T2 + .2, H + .4), KEY_TRIM, faces="xXyYZz")
            if lod == 0:
                for sg2 in (-1, 1):
                    B.merlons(cx - T2, cx + T2, cy + sg2 * (T2 + .2), H + .4, sg2, W, step=.8, h=.5)
    return B


# ---------------------------------------------------------------- leaning glass tower (diagrid skin, progressive lean)
def leaning_tower(name, lod=0):
    B = Builder(name)
    A, Bm = 14.0, 11.0
    fh, floors, lean_from, lean = 4.4, 34, 12, .62
    seg = 28 if lod == 0 else 14
    step = 2 if lod == 0 else 6

    def off(k): return max(0, k - lean_from) * lean

    def ring(k):
        return [(off(k) + A * math.cos(2 * math.pi * i / seg), -1.5 + Bm * math.sin(2 * math.pi * i / seg), k * fh) for i in range(seg)]

    ks = list(range(0, floors + 1, step))
    if ks[-1] != floors: ks.append(floors)
    for a, b in zip(ks, ks[1:]):
        ra, rb = ring(a), ring(b)
        for i in range(seg):
            j = (i + 1) % seg
            out = Vector(((ra[i][0] + ra[j][0]) / 2 - off(a), (ra[i][1] + ra[j][1]) / 2 + 1.5, 0)).normalized()
            B.oquad(ra[i], ra[j], rb[j], rb[i], tuple(out), GLASS)
            if lod == 0:
                p0, p1 = (ra[i], rb[j]) if ((a // step) + i) % 2 == 0 else (ra[j], rb[i])
                d = Vector(p1) - Vector(p0); w = d.cross(out).normalized() * .22
                q0, q1 = Vector(p0) + out * .15, Vector(p1) + out * .15
                B.oquad(tuple(q0 - w), tuple(q1 - w), tuple(q1 + w), tuple(q0 + w), tuple(out), FRAME_WHITE)
        if lod == 0:
            for i in range(seg):
                j = (i + 1) % seg
                ca = Vector((rb[i][0] - off(b), rb[i][1] + 1.5, 0)).normalized() * .12
                cb = Vector((rb[j][0] - off(b), rb[j][1] + 1.5, 0)).normalized() * .12
                pa, pb = Vector(rb[i]) + ca, Vector(rb[j]) + cb
                dz = Vector((0, 0, .2))
                B.oquad(tuple(pa - dz), tuple(pb - dz), tuple(pb + dz), tuple(pa + dz), tuple(ca), FRAME_WHITE)
    B.opoly(ring(floors), (0, 0, 1), ROOF)
    # podium and a sweeping entrance canopy
    B.box((-22, -20, 0), (22, 14, .5), STONE, faces="xXyYZ")
    if lod == 0:
        B.sail([(-16, -20, 7.5), (16, -20, 7.5), (14, -9, 5.0), (-14, -9, 5.0)], FRAME_WHITE, sag=-.6, n=6)
        for x in (-12, 0, 12):
            B.box((x - .2, -18.5, .5), (x + .2, -18.1, 7.0), METAL, faces="xXyY")
    return B


# ---------------------------------------------------------------- grand mosque (white marble, domes, four minarets, arcaded courtyard)
def grand_mosque(name, lod=0):
    B = Builder(name)
    PW, PD = 170.0, 130.0
    B.box((-PW / 2, -PD / 2, 0), (PW / 2, PD / 2, 1.4), MARBLE, faces="xXyYZ")
    seg = 24 if lod == 0 else 12
    ah = 9.0

    def arcade(org, side, L, depth=6.0):
        B.push(Builder.facade_matrix(org, side))
        if lod == 0:
            B.box((0, -.6, 1.4), (L, 0, 1.4 + ah), MARBLE, faces="yY")                        # outer wall (both faces)
            B.box((0, -depth, 1.4 + ah - .02), (L, 0, 1.4 + ah), MARBLE, faces="Zz")           # roof + arcade ceiling
        n = int(L / 6.0); bay = L / n
        if lod == 0:
            for i in range(n):
                a0, a1 = i * bay + .5, (i + 1) * bay - .5
                m = (a0 + a1) / 2; rad = (a1 - a0) / 2
                spring = 1.4 + ah - 2.4 - rad
                pts = []
                for k in range(9):
                    tt = math.pi * k / 8
                    pts.append((m - rad * math.cos(tt), spring + rad * math.sin(tt) * (1.3 - .3 * abs(math.cos(tt)))))
                for k in range(8):
                    (pa, za), (pb, zb) = pts[k], pts[k + 1]
                    B.oquad((pa, -depth, za), (pb, -depth, zb), (pb, -depth, 1.4 + ah), (pa, -depth, 1.4 + ah), (0, -1, 0), MARBLE)
                    B.oquad((pa, -depth, za), (pb, -depth, zb), (pb, -depth + .8, zb), (pa, -depth + .8, za), (0, 0, -1), MARBLE)
                B.box((i * bay - .5 if i else 0, -depth - .1, 1.4), (i * bay + .5 if i else .5, -depth + .9, spring + .05), MARBLE, faces="yxXZ")
                B.dome((m, -depth / 2, 1.4 + ah + .5), 2.3, MARBLE, seg=10, rings=4, squash=1.1)
            B.box((L - .5, -depth - .1, 1.4), (L, -depth + .9, 1.4 + ah - 2.4), MARBLE, faces="yxXZ")
        else:
            B.box((0, -depth, 1.4), (L, 0, 1.4 + ah), MARBLE, faces="yYZ")
        B.box((-.1, -depth - .3, 1.4 + ah), (L + .1, .2, 1.4 + ah + .5), SANDGOLD, faces="yYZz")
        B.pop()

    arcade((-PW / 2, -PD / 2, 0), "front", PW)
    arcade((-PW / 2, PD / 2 - 40, 0), "left", PD - 40)
    arcade((PW / 2, -PD / 2, 0), "right", PD - 40)
    # prayer hall at the back
    hx0, hx1, hy0, hy1 = -PW / 2 + 15, PW / 2 - 15, PD / 2 - 40, PD / 2 - 4
    B.box((hx0, hy0, 1.4), (hx1, hy1, 19.4), MARBLE, faces="xXyY")
    if lod == 0:
        B.push(Builder.facade_matrix((hx0, hy0, 1.4), "front"))
        L = hx1 - hx0; n = int(L / 7)
        for i in range(n):
            u0, u1 = i * L / n + 1.2, (i + 1) * L / n - 1.2
            B.box((u0, .0, 2.0), (u1, .02, 13.0), GLASS_DARK, faces="Y")
            B.box((u0 - .25, 0, 2.0), (u0, .45, 13.0), GOLD, faces="YxX"); B.box((u1, 0, 2.0), (u1 + .25, .45, 13.0), GOLD, faces="YxX")
            m = (u0 + u1) / 2
            B.opoly([(u0 - .3, .03, 13.0), (u1 + .3, .03, 13.0), (m, .03, 15.4)], (0, 1, 0), SANDGOLD)
        B.pop()
    band(B, hx0, hx1, hy0, hy1, 19.4, .8, SANDGOLD, .3)
    B.box((hx0, hy0, 20.18), (hx1, hy1, 20.2), MARBLE, faces="Z")
    cy0 = (hy0 + hy1) / 2
    big = seg * 2 if lod == 0 else seg
    B.cyl((0, cy0, 20.2), 15, 5.0, MARBLE, seg=big, caps=False)
    B.lathe((0, cy0, 25.2), onion(15.5, 19.0, 10 if lod == 0 else 5), MARBLE, seg=big, cap=False)
    finial(B, (0, cy0, 44.2), 6.0)
    for x, r, hgt in ((-38, 9, 13), (38, 9, 13), (-58, 5, 8), (-20, 5, 8), (20, 5, 8), (58, 5, 8)):
        y = cy0 + (0 if r == 9 else -10)
        dz = 2.5 if r == 9 else 1.5
        B.cyl((x, y, 20.2), r, dz, MARBLE, seg=seg, caps=False)
        B.lathe((x, y, 20.2 + dz), onion(r * 1.03, hgt, 8 if lod == 0 else 4), MARBLE, seg=seg, cap=False)
        finial(B, (x, y, 20.2 + dz + hgt), 3.0 if r == 9 else 2.0)
    # four corner minarets: square base, octagonal shaft, round stages with gold-sand balconies, gold onion cap
    for sx in (-1, 1):
        for sy in (-1, 1):
            mx, my = sx * (PW / 2 - 4), sy * (PD / 2 - 4)
            B.box((mx - 3.2, my - 3.2, 1.4), (mx + 3.2, my + 3.2, 24), MARBLE, bevel=.3)
            B.lathe((mx, my, 24), [(3.1, 0), (2.7, 22)], MARBLE, seg=8, cap=False)
            B.cyl((mx, my, 46), 3.6, .7, SANDGOLD, seg=12)
            B.lathe((mx, my, 46.7), [(2.4, 0), (2.1, 20)], MARBLE, seg=12 if lod == 0 else 8, cap=False)
            B.cyl((mx, my, 66.7), 3.0, .6, SANDGOLD, seg=12)
            B.lathe((mx, my, 67.3), [(1.8, 0), (1.6, 8)], MARBLE, seg=12 if lod == 0 else 8, cap=False)
            B.lathe((mx, my, 75.3), onion(1.9, 4.5, 6), GOLD, seg=12 if lod == 0 else 8, cap=False)
            finial(B, (mx, my, 79.8), 2.4)
    return B

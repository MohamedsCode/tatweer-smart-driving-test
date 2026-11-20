# Abu Dhabi kit - landmarks and civic buildings. Front faces -Y, ground at Z = 0.
import math


# ---------------------------------------------------------------- round headquarters: lens-shaped glass disc on edge
def round_hq(name, R=50.0, T=11.0, bulge=3.0, lod=0):
    """A disc standing on its edge (axis = Y, faces looking at the street) on a stone podium. Each face is a shallow
    lens (bulge at the centre) clad in glass with a raised diamond diagrid; the curved rim shows the floor plates."""
    B = Builder(name)
    cz = R + 2.0                                   # disc centre height (sits into the podium)
    seg = 64 if lod == 0 else 28
    rings = 7 if lod == 0 else 2

    def face_point(rr, a, side):
        """Point on the lens face: side -1 (front, -Y) or +1 (back). rr in [0, R]."""
        h = T + bulge * (1 - (rr / R) ** 2)
        return (rr * math.cos(a), side * h, cz + rr * math.sin(a))

    for side in (-1, 1):
        hint = (0, side, 0)
        for j in range(rings):
            r0, r1 = R * j / rings, R * (j + 1) / rings
            for i in range(seg):
                a0, a1 = 2 * math.pi * i / seg, 2 * math.pi * (i + 1) / seg
                if j == 0:
                    B.opoly([face_point(0, 0, side), face_point(r1, a0, side), face_point(r1, a1, side)], hint, GLASS)
                else:
                    B.oquad(face_point(r0, a0, side), face_point(r1, a0, side), face_point(r1, a1, side), face_point(r0, a1, side), hint, GLASS)
        if lod == 0:
            # diamond diagrid: two families of parallel lines at +-50 deg, clipped to the circle, raised 0.25 m
            spacing = 7.0
            for fam in (1, -1):
                ang = math.radians(50) * fam
                d = (math.cos(ang), math.sin(ang)); nrm = (-d[1], d[0])
                k = -R
                while k <= R:
                    # line: p = nrm * k + d * t, inside circle |p| < R
                    if abs(k) < R - .5:
                        half = math.sqrt(R * R - k * k)
                        steps = max(2, int(2 * half / 4.0))
                        prev = None
                        for s in range(steps + 1):
                            t = -half + 2 * half * s / steps
                            x = nrm[0] * k + d[0] * t; z = nrm[1] * k + d[1] * t
                            rr = min(R, math.hypot(x, z)); a = math.atan2(z, x)
                            px, py, pz = face_point(rr, a, side)
                            cur = (px, py + side * .25, pz)
                            if prev:
                                # flat strip (0.45 m wide) facing out of the face
                                ex = (cur[0] - prev[0], cur[2] - prev[2]); L = math.hypot(*ex) or 1
                                ox, oz = -ex[1] / L * .22, ex[0] / L * .22
                                B.oquad((prev[0] + ox, prev[1], prev[2] + oz), (cur[0] + ox, cur[1], cur[2] + oz), (cur[0] - ox, cur[1], cur[2] - oz), (prev[0] - ox, prev[1], prev[2] - oz), hint, FRAME_WHITE)
                                B.oquad((prev[0] + ox, prev[1] - side * .25, prev[2] + oz), (cur[0] + ox, cur[1] - side * .25, cur[2] + oz), (cur[0] + ox, cur[1], cur[2] + oz), (prev[0] + ox, prev[1], prev[2] + oz), (ox, 0, oz), FRAME_WHITE)
                                B.oquad((prev[0] - ox, prev[1], prev[2] - oz), (cur[0] - ox, cur[1], cur[2] - oz), (cur[0] - ox, cur[1] - side * .25, cur[2] - oz), (prev[0] - ox, prev[1] - side * .25, prev[2] - oz), (-ox, 0, -oz), FRAME_WHITE)
                            prev = cur
                    k += spacing
    # rim: curved edge with floor-plate bands
    floors = 8 if lod == 0 else 1          # a few strong bands read well; dense bands shimmer (moire) in VR
    for i in range(seg):
        a0, a1 = 2 * math.pi * i / seg, 2 * math.pi * (i + 1) / seg
        p0 = (R * math.cos(a0), cz + R * math.sin(a0)); p1 = (R * math.cos(a1), cz + R * math.sin(a1))
        out = (math.cos((a0 + a1) / 2), 0, math.sin((a0 + a1) / 2))
        B.oquad((p0[0], -T, p0[1]), (p1[0], -T, p1[1]), (p1[0], T, p1[1]), (p0[0], T, p0[1]), out, GLASS_DARK)
        if lod == 0:
            for f in range(1, floors):
                y = -T + 2 * T * f / floors
                o = .18
                B.oquad((p0[0] + out[0] * o, y - .15, p0[1] + out[2] * o), (p1[0] + out[0] * o, y - .15, p1[1] + out[2] * o),
                        (p1[0] + out[0] * o, y + .15, p1[1] + out[2] * o), (p0[0] + out[0] * o, y + .15, p0[1] + out[2] * o), out, FRAME_WHITE)
            # rim edge frames where the faces meet the rim
            for sgn in (-1, 1):
                y = sgn * T
                B.oquad((p0[0], y, p0[1]), (p1[0], y, p1[1]), (p1[0] + out[0] * .4, y, p1[1] + out[2] * .4), (p0[0] + out[0] * .4, y, p0[1] + out[2] * .4), (0, sgn, 0), FRAME_WHITE)
    # podium (stone, glazed lobby) the disc stands in
    PW, PD, PH = 64.0, 34.0, 6.0
    B.box((-PW / 2, -PD / 2, 0), (PW / 2, PD / 2, .4), STONE, faces="xXyYZ")
    if lod == 0:
        punched(B, (-PW / 2, -PD / 2, .4), "front", PW, PH - .4, [(4, 24, .3, 4.8, "glazed"), (PW - 24, PW - 4, .3, 4.8, "glazed"), (28, PW - 28, .3, 4.8, "door")], KEY_ACCENT)
        for side, org, L in (("left", (-PW / 2, PD / 2, .4), PD), ("right", (PW / 2, -PD / 2, .4), PD), ("back", (PW / 2, PD / 2, .4), PW)):
            punched(B, org, side, L, PH - .4, [(3, L - 3, .3, 4.8, "glazed")], KEY_ACCENT)
        B.box((-10, -PD / 2 - 7, 5.2), (10, -PD / 2, 5.8), FRAME_WHITE, faces="xXyZz")       # entrance canopy
        for x in (-9.5, 9.0):
            B.box((x, -PD / 2 - 6.8, .4), (x + .5, -PD / 2 - 6.3, 5.2), METAL, faces="xXyY")
    else:
        B.box((-PW / 2, -PD / 2, .4), (PW / 2, PD / 2, PH), KEY_ACCENT, faces="xXyY")
    band(B, -PW / 2, PW / 2, -PD / 2, PD / 2, PH - .1, .5, KEY_TRIM, .3)
    B.box((-PW / 2, -PD / 2, PH + .4), (PW / 2, PD / 2, PH + .42), ROOF, faces="Z")
    return B


# ---------------------------------------------------------------- neighbourhood mosque (DMT proportions, ~250 worshippers)
def mosque(name, seed=1, dome=False, lod=0):
    B = Builder(name)
    HW, HD, HH = 16.0, 12.0, 7.8                 # prayer hall; qibla wall at the back (+Y)
    x0, x1, y0, y1 = -HW / 2, HW / 2, -HD / 2, HD / 2
    B.box((-14, -22, 0), (14, y1 + 3, .3), STONE, faces="xXyYZ")                                   # sahan / platform
    if lod == 0:
        wins = [(1.4 + i * 3.4, 1.4 + i * 3.4 + 1.6, 2.2, 5.6, "tall") for i in range(4)]
        for side, org, L in (("left", (x0, y1, .3), HD), ("right", (x1, y0, .3), HD)):
            specs = [(1.6 + i * 3.4, 1.6 + i * 3.4 + 1.5, 2.2, 5.6, "tall") for i in range(3)]
            facade(B, org, side, L, HH - .3, [(a, b, c, d) for a, b, c, d, k in specs])
            windows_on(B, org, side, specs)
        facade(B, (x0, y0, .3), "front", HW, HH - .3, [(a, b, c, d) for a, b, c, d, k in wins] + [(HW / 2 - 1.2, HW / 2 + 1.2, 0, 3.6)])
        windows_on(B, (x0, y0, .3), "front", wins + [(HW / 2 - 1.2, HW / 2 + 1.2, 0, 3.6, "door")])
        facade(B, (x1, y1, .3), "back", HW, HH - .3, [])
        # projecting mihrab bay on the qibla wall
        B.box((-2.2, y1, .3), (2.2, y1 + 2.0, 6.2), KEY_WALL, faces="xXYZ")
        B.box((-2.4, y1 - .1, 6.2), (2.4, y1 + 2.2, 6.6), KEY_TRIM, faces="xXYZz")
        # riwaq: colonnade along the front (columns every 4 m) under a flat roof
        for i in range(5):
            x = x0 + i * 4.0
            B.box((x - .3, y0 - 4.2, .3), (x + .3, y0 - 3.6, 4.4), KEY_TRIM, bevel=.05)
            if i < 4:
                B.push(Builder.facade_matrix((x + .3, y0 - 4.2, 0), "front"))
                m = 1.7; rad = 1.7
                for k in range(8):
                    t0, t1 = math.pi * k / 8, math.pi * (k + 1) / 8
                    p0 = (m - rad * math.cos(t0), 0, 2.7 + rad * math.sin(t0) * .85); p1 = (m - rad * math.cos(t1), 0, 2.7 + rad * math.sin(t1) * .85)
                    B.oquad(p0, p1, (p1[0], 0, 4.4), (p0[0], 0, 4.4), (0, 1, 0), KEY_WALL)
                B.pop()
        B.box((x0 - .3, y0 - 4.2, 4.4), (x1 + .3, y0, 5.1), KEY_WALL, faces="xXyZz")
        B.oquad((x0 - .3, y0 - 4.2, 4.4), (x1 + .3, y0 - 4.2, 4.4), (x1 + .3, y0, 4.4), (x0 - .3, y0, 4.4), (0, 0, -1), KEY_TRIM)
        B.merlons(x0 - .2, x1 + .2, y0 - 4.2, 5.1, -1, KEY_WALL, step=.7, h=.4)
    else:
        B.box((x0, y0, .3), (x1, y1, HH), KEY_WALL, faces="xXyY")
        B.box((x0, y0 - 4.2, .3), (x1, y0, 5.1), KEY_WALL, faces="xXyZ")
    band(B, x0, x1, y0, y1, HH - .2, .4, KEY_TRIM, .15)
    parapet_ring(B, x0 - .15, x1 + .15, y0 - .15, y1 + .15, HH + .2, .9, KEY_WALL, merlons=(lod == 0))
    B.box((x0, y0, HH + .2), (x1, y1, HH + .22), ROOF, faces="Z")
    if dome:
        B.cyl((0, 0, HH + .2), 4.2, 1.2, KEY_WALL, seg=24 if lod == 0 else 12, caps=False)
        B.dome((0, 0, HH + 1.4), 4.2, KEY_TRIM, seg=24 if lod == 0 else 12, rings=6 if lod == 0 else 3)
    # freestanding square minaret at the front-right corner of the sahan: shaft, balcony, lantern, cap
    mx, my = 11.0, -18.0
    B.box((mx - 2.1, my - 2.1, .3), (mx + 2.1, my + 2.1, 9.5), KEY_WALL, bevel=.08)
    B.box((mx - 2.5, my - 2.5, 9.5), (mx + 2.5, my + 2.5, 10.1), KEY_TRIM, faces="xXyYZz")
    B.box((mx - 1.6, my - 1.6, 10.1), (mx + 1.6, my + 1.6, 13.4), KEY_WALL, faces="xXyYZ")
    if lod == 0:
        for side, org in (("front", (mx - 1.6, my - 1.6, 10.1)), ("back", (mx + 1.6, my + 1.6, 10.1)), ("left", (mx - 1.6, my + 1.6, 10.1)), ("right", (mx + 1.6, my - 1.6, 10.1))):
            B.push(Builder.facade_matrix(org, side)); B.box((.9, -.15, .5), (2.3, 0, 2.8), GLASS_DARK, faces="Y"); B.pop()
        B.merlons(mx - 2.4, mx + 2.4, my - 2.5, 10.1, -1, KEY_WALL, step=.6, h=.35)
    B.box((mx - 1.8, my - 1.8, 13.4), (mx + 1.8, my + 1.8, 13.8), KEY_TRIM, faces="xXyYZz")
    B.cyl((mx, my, 13.8), 1.0, .6, KEY_WALL, seg=12)
    B.dome((mx, my, 14.4), 1.0, KEY_TRIM, seg=12, rings=4, squash=1.1)
    B.cyl((mx, my, 15.4), .05, .9, (0.78, 0.66, 0.36), seg=6)
    # sahan boundary wall with an entrance portal
    wz = -22.0
    B.box((-14, wz, 0), (-3, wz + .3, 2.4), KEY_WALL, faces="yYZx")
    B.box((3, wz, 0), (14, wz + .3, 2.4), KEY_WALL, faces="yYZX")
    B.box((-3, wz - .3, 0), (-2.2, wz + .6, 4.6), KEY_TRIM, bevel=.05); B.box((2.2, wz - .3, 0), (3, wz + .6, 4.6), KEY_TRIM, bevel=.05)
    B.box((-3, wz - .3, 3.6), (3, wz + .6, 4.6), KEY_TRIM, faces="yYZz")
    for x in (-14, 14):
        B.box((x - .15, wz, 0), (x + .15, y0 - 4.5, 2.4), KEY_WALL, faces="xXZ")
    return B


# ---------------------------------------------------------------- petrol station (generic, unbranded): canopy over pumps + kiosk
def petrol_station(name, lod=0):
    B = Builder(name)
    B.box((-22, -18, 0), (22, 18, .15), CONCRETE, faces="Z")
    for x in (-9, 0, 9):
        B.box((x - .5, -3.5, .15), (x + .5, -2.5, 1.9), METAL, faces="xXyYZ")          # pumps
        B.box((x - .5, 2.5, .15), (x + .5, 3.5, 1.9), METAL, faces="xXyYZ")
        B.box((x - .25, -.25, .15), (x + .25, .25, 5.4), KEY_TRIM, faces="xXyY")        # canopy columns
    B.box((-15, -6, 5.4), (15, 6, 6.6), KEY_ACCENT, faces="xXyYZz")                     # canopy fascia (accent colour)
    if lod == 0:
        B.box((-15.05, -6.05, 5.5), (15.05, 6.05, 5.7), FRAME_WHITE, faces="xXyY")
        B.oquad((-14.8, -5.8, 5.39), (14.8, -5.8, 5.39), (14.8, 5.8, 5.39), (-14.8, 5.8, 5.39), (0, 0, -1), FRAME_WHITE, gloss=.15)
    # kiosk shop at the back
    punched(B, (-10, 10, .15), "front", 20, 4.2, [(1.5, 12, .2, 3.2, "glazed"), (14, 16.5, .2, 2.8, "door")] if lod == 0 else [], KEY_WALL)
    for side, org, L in (("left", (-10, 17, .15), 7), ("right", (10, 10, .15), 7), ("back", (10, 17, .15), 20)):
        facade(B, org, side, L, 4.2, [])
    band(B, -10, 10, 10, 17, 4.2, .6, KEY_ACCENT, .2)
    B.box((-10, 10, 4.8), (10, 17, 4.82), ROOF, faces="Z")
    return B

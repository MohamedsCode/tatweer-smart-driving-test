# Abu Dhabi kit - modern villas, compound pieces, stackable apartment / office modules, shopping parade, furniture.
# Front faces -Y, centred on X, ground at Z = 0. Stackable modules: base (0..h), floor (0..FLOOR), roof (0..h) are
# stacked by Unity.
FLOOR = 3.3


def punched(B, origin, side, length, height, specs, color=KEY_WALL):
    facade(B, origin, side, length, height, [(a, b, c, d) for a, b, c, d, k in specs], color)
    B.push(Builder.facade_matrix(origin, side))
    for (u0, u1, v0, v1, kind) in specs:
        if kind == "glazed":
            B.window(u0, u1, v0, v1, depth=.2, frame=FRAME, mullions=max(1, int((u1 - u0) / 1.3)), transoms=0, sill=False)
        elif kind == "door":
            B.window(u0, u1, v0, v1, depth=.3, frame=FRAME, mullions=1, sill=False, glass=GLASS_DARK)
        elif kind == "mash":
            B.window(u0, u1, v0, v1, depth=.22, frame=FRAME, mullions=1)
            B.mashrabiya(u0 + .04, u1 - .04, v0 + .04, v1 - .04, .02)
        else:
            B.window(u0, u1, v0, v1, depth=.22, frame=FRAME, mullions=1 if (u1 - u0) > 1.2 else 0)
    B.pop()


# ---------------------------------------------------------------- modern villa (cubic, louvres, stone, big glazing)
def villa_modern(name, seed=1, lod=0):
    r = random.Random(seed)
    B = Builder(name)
    # ground volume and cantilevered first-floor volume, offset
    gx0, gx1, gy0, gy1 = -9.5, 9.5, -6.5, 6.5
    fx0, fx1, fy0, fy1 = -10.5, 6.0, -7.6, 6.0
    H1, H2 = 3.9, 3.9 + 3.6
    B.box((gx0 - .05, gy0 - .05, 0), (gx1 + .05, gy1 + .05, .3), CONCRETE, faces="xXyYZ")
    if lod == 0:
        gspec = [(1.2, 6.6, .3, 3.3, "glazed"), (8.2, 9.8, .3, 2.7, "door"), (11.6, 17.6, .3, 3.3, "glazed")]
        punched(B, (gx0, gy0, .0), "front", gx1 - gx0, H1, [(a, b, c, d, k) for a, b, c, d, k in gspec])
        punched(B, (gx0, gy1, 0), "left", gy1 - gy0, H1, [(3.0, 6.0, 1.0, 3.0, "win")])
        punched(B, (gx1, gy0, 0), "right", gy1 - gy0, H1, [(4.0, 9.0, .3, 3.3, "glazed")])
        punched(B, (gx1, gy1, 0), "back", gx1 - gx0, H1, [(2.0, 9.0, .3, 3.3, "glazed"), (12.0, 15.0, 1.0, 3.0, "win")])
    else:
        B.box((gx0, gy0, .3), (gx1, gy1, H1), KEY_WALL, faces="xXyY")
        B.box((gx0 + 1.2, gy0 - .02, .3), (gx0 + 6.6, gy0, 3.3), GLASS_DARK, faces="y")
    # slab between floors (white band, slightly proud)
    B.box((fx0 - .1, fy0 - .1, H1 - .05), (gx1 + .1, max(fy1, gy1) + .1, H1 + .35), KEY_TRIM, faces="xXyYz")
    # first floor: stone-clad box with a long ribbon window and louvre screen
    if lod == 0:
        fspec = [(1.5, 9.5, H1 + .9 - H1, H1 + 2.9 - H1, "glazed"), (11.0, 15.5, .9, 2.9, "win")]
        punched(B, (fx0, fy0, H1 + .35), "front", fx1 - fx0, H2 - H1 - .35, fspec, KEY_ACCENT)
        B.push(Builder.facade_matrix((fx0, fy0, H1 + .35), "front"))
        B.louvres(1.3, 9.7, .7, 3.1, .02, 9, KEY_TRIM, depth=.18)
        B.pop()
        punched(B, (fx0, fy1, H1 + .35), "left", fy1 - fy0, H2 - H1 - .35, [(4.0, 7.0, .9, 2.9, "win")], KEY_ACCENT)
        punched(B, (fx1, fy0, H1 + .35), "right", fy1 - fy0, H2 - H1 - .35, [(3.0, 9.0, .3, 2.9, "glazed")], KEY_WALL)
        punched(B, (fx1, fy1, H1 + .35), "back", fx1 - fx0, H2 - H1 - .35, [(2.0, 6.0, .9, 2.9, "win"), (9.0, 14.0, .3, 2.9, "glazed")], KEY_WALL)
        # underside of the cantilever
        B.oquad((fx0, fy0, H1 - .05), (gx0, fy0, H1 - .05), (gx0, fy1, H1 - .05), (fx0, fy1, H1 - .05), (0, 0, -1), KEY_TRIM)
        B.oquad((gx0, fy0, H1 - .05), (gx1, fy0, H1 - .05), (gx1, gy0, H1 - .05), (gx0, gy0, H1 - .05), (0, 0, -1), KEY_TRIM)
        # terrace over the ground floor's uncovered part, with glass railing
        B.box((fx1, gy0, H1 + .35), (gx1, gy1, H1 + .37), ROOF, faces="Z")
        B.push(Builder.facade_matrix((fx1, gy0, H1 + .35), "front")); B.railing_glass(0, gx1 - fx1, 0, 0); B.pop()
        B.push(Builder.facade_matrix((gx1, gy0, H1 + .35), "right")); B.railing_glass(0, gy1 - gy0, 0, 0); B.pop()
    else:
        B.box((fx0, fy0, H1 + .35), (fx1, fy1, H2), KEY_ACCENT, faces="xXyY")
        B.box((fx0 + 1.5, fy0 - .02, H1 + 1.25), (fx0 + 9.5, fy0, H1 + 3.25), GLASS_DARK, faces="y")
    # roof slab with a thin overhang + parapet
    B.box((fx0 - .3, fy0 - .3, H2), (fx1 + .3, fy1 + .3, H2 + .3), KEY_TRIM, faces="xXyYzZ")
    if lod == 0:
        roof_kit(B, fx0 + .4, fx1 - .4, fy0 + .4, fy1 - .4, H2 + .3, seed, stair=False)
        # vertical feature fin
        B.box((gx1 - .4, gy0 - .5, 0), (gx1 + .1, gy0 + .3, H1 + .35), KEY_ACCENT, faces="xXyYZ")
    return B


# ---------------------------------------------------------------- compound wall pieces
def wall_segment(name, length=3.0, h=2.6, lod=0):
    B = Builder(name)
    B.box((-length / 2, -.12, 0), (length / 2, .12, h), KEY_WALL, faces="yYZ")
    B.box((-length / 2 - .02, -.18, h), (length / 2 + .02, .18, h + .12), KEY_TRIM, faces="yYZz")
    if lod == 0:
        B.box((-length / 2, -.2, 0), (-length / 2 + .45, .2, h + .25), KEY_WALL, faces="xXyYZ")       # pilaster
        B.box((-length / 2 - .05, -.25, h + .25), (-length / 2 + .5, .25, h + .38), KEY_TRIM, faces="xXyYZz")
        B.box((-length / 2 + .7, -.16, .0), (length / 2 - .2, -.12, .35), KEY_ACCENT, faces="yZ")       # stone base strip
    return B


def gate(name, width=6.0, h=2.6, lod=0):
    B = Builder(name)
    for x in (-width / 2 - .5, width / 2):
        B.box((x, -.3, 0), (x + .5, .3, h + .9), KEY_WALL, bevel=.04)
        B.box((x - .06, -.36, h + .9), (x + .56, .36, h + 1.05), KEY_TRIM, faces="xXyYZz")
        if lod == 0:
            B.box((x + .1, -.1, h + 1.05), (x + .4, .2, h + 1.5), FRAME, faces="xXyYZ")              # lantern
            B.box((x + .14, -.11, h + 1.12), (x + .36, -.1, h + 1.42), (0.95, 0.85, 0.6), faces="y")
    # metal gate leaves (dark bronze panels with bars)
    B.box((-width / 2, -.05, .05), (width / 2, .05, h - .1), DOOR_DARK, faces="yY")
    if lod == 0:
        for i in range(1, 12):
            x = -width / 2 + width * i / 12
            B.box((x - .03, -.09, .1), (x + .03, -.05, h - .15), FRAME, faces="y")
        B.box((-width / 2, -.09, h - .4), (width / 2, -.05, h - .3), (0.62, 0.50, 0.30), faces="y")   # brass band
    return B


def carport(name, w=6.4, d=5.6, h=2.9, lod=0):
    B = Builder(name)
    for x in (-w / 2, w / 2):
        for y in (-d / 2, d / 2):
            B.box((x - .06, y - .06, 0), (x + .06, y + .06, h + (.4 if y < 0 else 0)), METAL, faces="xXyY")
    B.sail([(-w / 2, -d / 2, h + .4), (w / 2, -d / 2, h + .4), (w / 2, d / 2, h), (-w / 2, d / 2, h)], FABRIC, sag=.2, n=4 if lod == 0 else 1)
    return B


# ---------------------------------------------------------------- stackable apartment modules (width W, depth D)
def apt_base(name, W=24.0, D=16.0, shops=False, lod=0):
    B = Builder(name)
    H = 4.6 if shops else 4.0
    x0, x1, y0, y1 = -W / 2, W / 2, -D / 2, D / 2
    B.box((x0 - .1, y0 - .1, 0), (x1 + .1, y1 + .1, .25), CONCRETE, faces="xXyYZ")
    n = max(3, int(W / 4.0))
    bay = W / n
    if lod == 0:
        if shops:
            specs = []
            for i in range(n):
                u0 = i * bay + .35; u1 = (i + 1) * bay - .35
                specs.append((u0, u1, .25, 3.3, "glazed"))
            punched(B, (x0, y0, 0), "front", W, H, specs, KEY_ACCENT)
            B.push(Builder.facade_matrix((x0, y0, 0), "front"))
            for i in range(n):
                u0 = i * bay + .35; u1 = (i + 1) * bay - .35
                B.box((u0 - .2, 0, 3.45), (u1 + .2, .25, 4.2), KEY_ACCENT, faces="YzZxX")          # sign band (repainted per shop)
                B.box((u0 + .3, .25, 3.6), (u1 - .3, .27, 4.05), FABRIC, faces="Y")                # sign face
                B.box((u0 - .1, 0, 3.32), (u1 + .1, 1.4, 3.42), FRAME, faces="ZzYxX")             # canopy
            B.pop()
        else:
            # lobby + covered parking between columns (pilotis)
            lob0, lob1 = W / 2 - 3.5, W / 2 + 3.5
            punched(B, (x0, y0 + 1.2, 0), "front", W, H, [(lob0, lob1, .25, 3.3, "glazed")], KEY_ACCENT)
            for i in range(n + 1):
                x = x0 + i * bay
                B.box((x - .3, y0, .25), (x + .3, y0 + .6, H), KEY_TRIM, faces="xXyY")
            B.oquad((x0, y0, H - .02), (x1, y0, H - .02), (x1, y0 + 1.2, H - .02), (x0, y0 + 1.2, H - .02), (0, 0, -1), KEY_TRIM)
            B.push(Builder.facade_matrix((0, y0, 0), "front"))
            B.box((-3.2, -2.2, 3.3), (3.2, 0, 3.55), KEY_TRIM, faces="xXyZz")                         # entrance canopy
            B.pop()
        for side, org, L in (("left", (x0, y1, 0), D), ("right", (x1, y0, 0), D)):
            punched(B, org, side, L, H, [(D / 2 - 1.2, D / 2 + 1.2, 1.0, 3.0, "win")], KEY_ACCENT if shops else KEY_WALL)
        punched(B, (x1, y1, 0), "back", W, H, [(2.0, 4.0, 1.0, 3.0, "win"), (W - 4.0, W - 2.0, 1.0, 3.0, "win")], KEY_WALL)
    else:
        B.box((x0, y0, .25), (x1, y1, H), KEY_ACCENT if shops else KEY_WALL, faces="xXyY")
        B.box((x0 + .5, y0 - .02, .5), (x1 - .5, y0, 3.3), GLASS_DARK, faces="y")
    band(B, x0, x1, y0, y1, H - .05, .35, KEY_TRIM, .15)
    B.box((x0, y0, H + .29), (x1, y1, H + .3), KEY_TRIM, faces="Z") if lod == 1 else None
    return B


def apt_floor(name, W=24.0, D=16.0, style="A", lod=0):
    B = Builder(name)
    x0, x1, y0, y1 = -W / 2, W / 2, -D / 2, D / 2
    H = FLOOR
    n = max(3, int(W / 4.0)); bay = W / n
    if lod == 0:
        specs = []
        for i in range(n):
            if style == "A" and i % 2 == 1:
                specs.append((i * bay + .5, (i + 1) * bay - .5, 0, 2.6, "door"))      # balcony door
            elif style == "B" and i % 3 == 1:
                specs.append((i * bay + .6, (i + 1) * bay - .6, .6, 2.6, "mash"))
            else:
                specs.append((i * bay + .7, (i + 1) * bay - .7, .8, 2.6, "win"))
        punched(B, (x0, y0, 0), "front", W, H, specs)
        B.push(Builder.facade_matrix((x0, y0, 0), "front"))
        for i in range(n):
            if style == "A" and i % 2 == 1:
                u0, u1 = i * bay + .15, (i + 1) * bay - .15
                B.box((u0, 0, -.05), (u1, 1.4, .15), KEY_TRIM, faces="YxXZz")                  # balcony slab
                B.railing_glass(u0 + .05, u1 - .05, .15, 1.38)
                B.box((u0, 0, .15), (u0 + .12, 1.4, H - .1), KEY_WALL, faces="xXY")          # side walls
                B.box((u1 - .12, 0, .15), (u1, 1.4, H - .1), KEY_WALL, faces="xXY")
            if style == "B":
                B.box((i * bay + bay / 2 - .45, 0, .2), (i * bay + bay / 2 + .45, .6, .75), AC, faces="YxXZ") if i % 3 == 0 else None
        # vertical pilasters between bays (rhythm)
        for i in range(n + 1):
            u = i * bay
            B.box((u - .18, 0, 0), (u + .18, .12, H), KEY_TRIM, faces="YxX")
        B.pop()
        side_specs = [(D / 2 - 2.5, D / 2 - 1.0, .8, 2.6, "win"), (D / 2 + 1.0, D / 2 + 2.5, .8, 2.6, "win")]
        punched(B, (x0, y1, 0), "left", D, H, side_specs)
        punched(B, (x1, y0, 0), "right", D, H, side_specs)
        punched(B, (x1, y1, 0), "back", W, H, [(i * bay + .8, (i + 1) * bay - .8, .8, 2.6, "win") for i in range(n)])
    else:
        B.box((x0, y0, 0), (x1, y1, H), KEY_WALL, faces="xXyY")
        for i in range(n):
            B.box((x0 + i * bay + .7, y0 - .02, .8), (x0 + (i + 1) * bay - .7, y0, 2.6), GLASS_DARK, faces="y")
    # floor band
    B.box((x0 - .06, y0 - .06, H - .12), (x1 + .06, y1 + .06, H), KEY_TRIM, faces="xXyY")
    return B


def apt_roof(name, W=24.0, D=16.0, seed=1, lod=0):
    B = Builder(name)
    x0, x1, y0, y1 = -W / 2, W / 2, -D / 2, D / 2
    band(B, x0, x1, y0, y1, 0, .35, KEY_TRIM, .2)
    parapet_ring(B, x0 - .2, x1 + .2, y0 - .2, y1 + .2, .35, .9, KEY_WALL, merlons=False)
    B.box((x0 - .28, y0 - .28, 1.25), (x1 + .28, y1 + .28, 1.38), KEY_TRIM, faces="xXyYZz")
    if lod == 0:
        roof_kit(B, x0 + .5, x1 - .5, y0 + .5, y1 - .5, .35, seed)
        # crown: decorative screen on the stair core side
        B.push(Builder.facade_matrix((-3, y0 + 2, .35), "front"))
        B.mashrabiya(0, 6, 1.2, 3.4, 0, KEY_ACCENT, cell=.4, bar=.06)
        B.pop()
    else:
        B.box((x0, y0, .35), (x1, y1, .37), ROOF, faces="Z")
    return B


# ---------------------------------------------------------------- office modules (glass + stone fins)
def office_base(name, W=30.0, D=22.0, lod=0):
    B = Builder(name)
    H = 5.0
    x0, x1, y0, y1 = -W / 2, W / 2, -D / 2, D / 2
    B.box((x0 - .1, y0 - .1, 0), (x1 + .1, y1 + .1, .3), STONE, faces="xXyYZ")
    if lod == 0:
        punched(B, (x0, y0, 0), "front", W, H, [(2, W - 2, .3, 4.4, "glazed")], KEY_ACCENT)
        for side, org, L in (("left", (x0, y1, 0), D), ("right", (x1, y0, 0), D), ("back", (x1, y1, 0), W)):
            punched(B, org, side, L, H, [(2, L - 2, .3, 4.4, "glazed")], KEY_ACCENT)
        B.push(Builder.facade_matrix((0, y0, 0), "front"))
        B.box((-4, -3, 4.4), (4, 0, 4.8), KEY_TRIM, faces="xXyZz")       # entrance canopy
        for x in (-3.8, 3.5):
            B.box((x, -3, .3), (x + .3, -2.7, 4.4), METAL, faces="xXyY")
        B.pop()
    else:
        B.box((x0, y0, .3), (x1, y1, H), GLASS_DARK, faces="xXyY")
    band(B, x0, x1, y0, y1, H - .2, .5, KEY_TRIM, .3)
    return B


def office_floor(name, W=30.0, D=22.0, lod=0):
    B = Builder(name)
    H = 3.8
    x0, x1, y0, y1 = -W / 2, W / 2, -D / 2, D / 2
    if lod == 0:
        for side, org, L in (("front", (x0, y0, 0), W), ("left", (x0, y1, 0), D), ("right", (x1, y0, 0), D), ("back", (x1, y1, 0), W)):
            punched(B, org, side, L, H, [(.6, L - .6, .9, H - .3, "glazed")], KEY_WALL)
            B.push(Builder.facade_matrix(org, side))
            n = int(L / 1.5)
            for i in range(1, n):
                u = L * i / n
                B.box((u - .09, 0, .0), (u + .09, .45, H), KEY_ACCENT, faces="YxX")        # vertical stone fins
            B.pop()
    else:
        B.box((x0, y0, 0), (x1, y1, H), GLASS_DARK, faces="xXyY")
    B.box((x0 - .08, y0 - .08, 0), (x1 + .08, y1 + .08, .9), KEY_WALL, faces="xXyY")         # spandrel band
    return B


def office_roof(name, W=30.0, D=22.0, seed=1, lod=0):
    B = Builder(name)
    x0, x1, y0, y1 = -W / 2, W / 2, -D / 2, D / 2
    band(B, x0, x1, y0, y1, 0, .5, KEY_TRIM, .3)
    parapet_ring(B, x0 - .3, x1 + .3, y0 - .3, y1 + .3, .5, 1.1, KEY_WALL)
    if lod == 0:
        roof_kit(B, x0 + 1, x1 - 1, y0 + 1, y1 - 1, .5, seed)
        # plant-room crown with louvres
        B.box((-6, -4, .5), (6, 4, 4.0), KEY_WALL, faces="xXyYZ")
        B.push(Builder.facade_matrix((-6, -4, .5), "front")); B.louvres(.5, 11.5, .5, 3.2, 0, 10, KEY_ACCENT, depth=.15); B.pop()
    else:
        B.box((x0, y0, .5), (x1, y1, .52), ROOF, faces="Z")
    return B


# ---------------------------------------------------------------- neighbourhood shopping parade (12 m bay, single storey + arcade)
def parade_bay(name, W=12.0, D=14.0, lod=0):
    B = Builder(name)
    H = 5.2
    x0, x1, y0, y1 = -W / 2, W / 2, -D / 2, D / 2
    B.box((x0, y0 - 3.0, 0), (x1, y1, .2), CONCRETE, faces="yZ")                               # shaded walkway floor
    if lod == 0:
        specs = [(i * 4 + .4, i * 4 + 3.6, .2, 3.4, "glazed") for i in range(3)]
        punched(B, (x0, y0, 0), "front", W, H, specs, KEY_WALL)
        B.push(Builder.facade_matrix((x0, y0, 0), "front"))
        for i in range(3):
            u0, u1 = i * 4 + .2, i * 4 + 3.8
            B.box((u0, 0, 3.6), (u1, .2, 4.4), KEY_ACCENT, faces="YzZxX")                 # sign band
            B.box((u0 + .3, .2, 3.7), (u1 - .3, .22, 4.3), FABRIC, faces="Y")
        B.pop()
        # arcade: columns + roof slab over the walkway
        for i in range(4):
            x = x0 + i * 4
            B.box((x - .25, y0 - 3.0, .2), (x + .25, y0 - 2.5, 4.6), KEY_TRIM, bevel=.05)
        B.box((x0, y0 - 3.2, 4.6), (x1, y0, 5.2), KEY_TRIM, faces="yZz")
        B.oquad((x0, y0 - 3.2, 4.6), (x1, y0 - 3.2, 4.6), (x1, y0, 4.6), (x0, y0, 4.6), (0, 0, -1), KEY_TRIM)
    else:
        B.box((x0, y0, .2), (x1, y1, H), KEY_WALL, faces="yY")
        B.box((x0, y0 - 3.2, 4.6), (x1, y0, 5.2), KEY_TRIM, faces="yZz")
    B.box((x0, y0, H), (x1, y1, H + .9), KEY_WALL, faces="yYZ")                               # parapet / sign zone
    B.box((x0, y0 - .1, H + .9), (x1, y1 + .1, H + 1.05), KEY_TRIM, faces="yYZz")
    B.box((x0, y0, H), (x1, y1, H + .02), ROOF, faces="Z")
    return B


def parade_end(name, D=14.0, lod=0):
    B = Builder(name)
    B.box((-.2, -D / 2 - 3.2, 0), (.2, D / 2, 6.25), KEY_WALL, faces="xXyYZ")
    return B


# ---------------------------------------------------------------- street furniture
def streetlight(name, h=10.0, lod=0):
    """Abu Dhabi boulevard light: tapered octagonal pole, twin curved arms with slim luminaires."""
    B = Builder(name)
    B.cyl((0, 0, 0), .26, .8, CONCRETE, seg=8)
    seg = 6 if lod == 0 else 4
    B.cyl((0, 0, .8), .12, h - .8, METAL, seg=seg, caps=False)
    for s in (-1, 1):
        B.box((0, -.04, h - .5), (s * 1.6 if s > 0 else -1.6, .04, h - .4), METAL, faces="yYZz") if s > 0 else B.box((-1.6, -.04, h - .5), (0, .04, h - .4), METAL, faces="yYZz")
        lx = s * 1.6
        B.box((lx - .45 if s > 0 else lx - .2, -.16, h - .62), (lx + .2 if s > 0 else lx + .45, .16, h - .45), METAL, faces="xXyYZ")
        B.box((lx - .4 if s > 0 else lx - .15, -.13, h - .63), (lx + .15 if s > 0 else lx + .4, .13, h - .62), (0.98, 0.96, 0.88), faces="z", gloss=.1)
    return B


def bus_shelter(name, lod=0):
    """Enclosed, air-conditioned Abu Dhabi style shelter: glass box with a metal roof canopy and an AC unit."""
    B = Builder(name)
    W, D, H = 6.0, 2.2, 2.7
    B.box((-W / 2 - .2, -D / 2 - .3, 0), (W / 2 + .2, D / 2 + .2, .15), CONCRETE, faces="xXyYZ")
    if lod == 0:
        for x in (-W / 2, -W / 4, 0, W / 4, W / 2):
            for y in (-D / 2, D / 2):
                B.box((x - .05, y - .05, .15), (x + .05, y + .05, H), METAL, faces="xXyY")
        B.box((-W / 2, -D / 2, .15), (W / 2 - 1.5, -D / 2 + .02, H), GLASS, faces="yY")
        B.box((-W / 2, D / 2 - .02, .15), (W / 2, D / 2, H), GLASS, faces="yY")
        B.box((-W / 2, -D / 2, .15), (-W / 2 + .02, D / 2, H), GLASS, faces="xX")
        B.box((W / 2 - .02, -D / 2, .15), (W / 2, D / 2, H), GLASS, faces="xX")
        B.box((W / 2 - 1.5, -D / 2 - .02, .15), (W / 2 - .2, -D / 2, 2.3), DOOR_DARK, faces="y")
        B.box((-2.4, D / 2 - .5, .15), (1.0, D / 2 - .1, .6), METAL, faces="xXyYZ")              # bench
    else:
        B.box((-W / 2, -D / 2, .15), (W / 2, D / 2, H), GLASS, faces="xXyY")
    B.box((-W / 2 - .3, -D / 2 - .4, H), (W / 2 + .3, D / 2 + .3, H + .25), KEY_ACCENT, faces="xXyYZz")
    B.box((W / 2 - 1.4, -.5, H + .25), (W / 2 - .3, .5, H + .8), AC, faces="xXyYZ")
    return B


def bench(name, lod=0):
    B = Builder(name)
    B.box((-.9, -.25, .42), (.9, .25, .48), WOOD, faces="xXyYZ")
    B.box((-.9, .18, .48), (.9, .24, .9), WOOD, faces="xXyYZ")
    for x in (-.75, .65):
        B.box((x, -.22, 0), (x + .1, .22, .42), METAL, faces="xXyY")
    return B


def bollard(name, lod=0):
    B = Builder(name); B.cyl((0, 0, 0), .1, .9, METAL, seg=8); B.cyl((0, 0, .75), .105, .06, (0.9, 0.9, 0.9), seg=8, caps=False); return B


def bin_(name, lod=0):
    B = Builder(name); B.cyl((0, 0, 0), .28, .95, (0.30, 0.38, 0.33), seg=10); return B


def utility_cabinet(name, lod=0):
    B = Builder(name); B.box((-.6, -.25, 0), (.6, .25, 1.4), (0.78, 0.79, 0.76), faces="xXyYZ")
    B.box((-.55, -.26, .1), (-.02, -.25, 1.3), (0.72, 0.73, 0.70), faces="y"); B.box((.02, -.26, .1), (.55, -.25, 1.3), (0.72, 0.73, 0.70), faces="y")
    return B

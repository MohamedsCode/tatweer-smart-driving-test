# Road sign kit - 2D layout generator (runs OUTSIDE Blender, in a venv with fonttools + uharfbuzz + shapely).
#
#   python -m venv shapevenv && shapevenv/Scripts/python -m pip install fonttools uharfbuzz shapely   (tested: 4.68 / 0.57 / 2.2)
#   shapevenv/Scripts/python Tools/Blender/signkit_layout.py      -> ArtSource/Blender/SignKit_layout.json
#
# Text is shaped with HarfBuzz (full OpenType shaping: Arabic joining forms, lam-alef ligatures, kerning, RTL),
# outlines come straight from the font files via fontTools, are flattened, unioned and simplified with shapely and
# triangulated with a constrained Delaunay triangulation (no Steiner points, so shared edges stay watertight).
# Blender then only extrudes the triangles/rings (signkit_build.py). Sign coordinates: u = right, v = up, metres,
# seen from the front. Fonts (SIL OFL 1.1): Overpass Bold/ExtraBold (Red Hat), Noto Kufi Arabic Bold (Noto project).
import json, math, os, sys
import uharfbuzz as hb
from fontTools.ttLib import TTFont
from fontTools.pens.basePen import BasePen
from shapely.geometry import Polygon, MultiPolygon, LineString, Point, box
from shapely.geometry.polygon import orient
from shapely.ops import unary_union
from shapely import affinity
import shapely

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
FONTS = os.path.join(ROOT, "ArtSource", "Fonts")
OUT = os.path.join(ROOT, "ArtSource", "Blender", "SignKit_layout.json")

# ---------------------------------------------------------------- colours (sRGB 0..1) and gloss (vertex alpha)
RED = (200 / 255, 16 / 255, 46 / 255)
BLUE = (0.0, 82 / 255, 165 / 255)
GREEN = (0.0, 103 / 255, 71 / 255)
WHITE = (0.95, 0.95, 0.94)
BLACK = (0.05, 0.05, 0.055)
G_FACE, G_RETRO = .35, .60
RAISE_BORDER, RAISE_LEGEND = .001, .0015


# ---------------------------------------------------------------- font outlines
class FlatPen(BasePen):
    """Flattens quadratic/cubic segments adaptively (max deviation ~tol font units, at most 6 steps per segment)."""

    def __init__(self, glyphset, tol):
        super().__init__(glyphset); self.tol = tol; self.contours = []; self.cur = []

    def _moveTo(self, p): self.cur = [p]
    def _lineTo(self, p): self.cur.append(p)

    def _steps(self, dev): return max(1, min(6, math.ceil(math.sqrt(max(dev, 1e-9) / self.tol))))

    def _qCurveToOne(self, p1, p2):
        p0 = self.cur[-1]
        dev = math.hypot(p0[0] - 2 * p1[0] + p2[0], p0[1] - 2 * p1[1] + p2[1]) / 4
        n = self._steps(dev)
        for i in range(1, n + 1):
            t = i / n; a = (1 - t) ** 2; b = 2 * (1 - t) * t; c = t * t
            self.cur.append((a * p0[0] + b * p1[0] + c * p2[0], a * p0[1] + b * p1[1] + c * p2[1]))

    def _curveToOne(self, p1, p2, p3):
        p0 = self.cur[-1]
        dev = max(math.hypot(p0[0] - 2 * p1[0] + p2[0], p0[1] - 2 * p1[1] + p2[1]), math.hypot(p1[0] - 2 * p2[0] + p3[0], p1[1] - 2 * p2[1] + p3[1])) * .75
        n = self._steps(dev)
        for i in range(1, n + 1):
            t = i / n; mt = 1 - t
            self.cur.append((mt ** 3 * p0[0] + 3 * mt * mt * t * p1[0] + 3 * mt * t * t * p2[0] + t ** 3 * p3[0],
                             mt ** 3 * p0[1] + 3 * mt * mt * t * p1[1] + 3 * mt * t * t * p2[1] + t ** 3 * p3[1]))

    def _closePath(self):
        if len(self.cur) >= 3: self.contours.append(self.cur)
        self.cur = []

    _endPath = _closePath


class Font:
    def __init__(self, fname):
        self.path = os.path.join(FONTS, fname)
        self.tt = TTFont(self.path)
        self.upem = self.tt["head"].unitsPerEm
        self.gs = self.tt.getGlyphSet()
        self.order = self.tt.getGlyphOrder()
        blob = hb.Blob.from_file_path(self.path)
        self.hbfont = hb.Font(hb.Face(blob))
        self.cap = getattr(self.tt["OS/2"], "sCapHeight", 0) or .7 * self.upem
        self.cache = {}

    def glyph_geom(self, gid, tol):
        if gid in self.cache: return self.cache[gid]
        pen = FlatPen(self.gs, tol)
        self.gs[self.order[gid]].draw(pen)
        rings = [Polygon(c) for c in pen.contours]
        rings = [(r, r.exterior.is_ccw) for r in rings if r.area > 1e-6]
        if not rings: self.cache[gid] = None; return None
        big = max(rings, key=lambda x: x[0].area)
        outers = [r.buffer(0) for r, ccw in rings if ccw == big[1]]
        holes = [r.buffer(0) for r, ccw in rings if ccw != big[1]]
        g = unary_union(outers)
        if holes: g = g.difference(unary_union(holes))
        self.cache[gid] = g
        return g

    def shape(self, text, direction=None, script=None, lang=None):
        buf = hb.Buffer(); buf.add_str(text); buf.guess_segment_properties()
        if direction: buf.direction = direction
        if script: buf.script = script
        if lang: buf.language = lang
        hb.shape(self.hbfont, buf, {"kern": True, "liga": True})
        out, x = [], 0
        for info, pos in zip(buf.glyph_infos, buf.glyph_positions):
            out.append((info.codepoint, x + pos.x_offset, pos.y_offset)); x += pos.x_advance
        return out, x


def text_geom(font, text, scale_ref, size, direction=None, xscale=1.0, tol_em=.0018, simplify=.0003):
    """Shaped text as a shapely geometry in metres, baseline at v = 0, starting at u = 0.
    scale_ref: font units that should map to 'size' metres (cap height, alef height, ...)."""
    glyphs, adv = font.shape(text, direction)
    s = size / scale_ref
    parts = []
    for gid, x, y in glyphs:
        g = font.glyph_geom(gid, font.upem * tol_em)
        if g is None or g.is_empty: continue
        parts.append(affinity.translate(g, x, y))
    geom = unary_union(parts)
    geom = affinity.scale(geom, s * xscale, s, origin=(0, 0))
    geom = geom.simplify(simplify, preserve_topology=True).buffer(0)
    return geom


def gid_of(font, ch):
    name = font.tt.getBestCmap()[ord(ch)]
    return font.order.index(name)


def ref_height(font, ch):
    g = font.glyph_geom(gid_of(font, ch), font.upem * .002)
    return g.bounds[3] - max(0.0, g.bounds[1]) if g.bounds[1] > -1 else g.bounds[3] - g.bounds[1]


def place(geom, cx=None, x0=None, x1=None, base=0.0):
    """Move text geometry: horizontally centred on cx (by visual bbox) or left-aligned at x0 / right-aligned at x1;
    baseline to v = base."""
    b = geom.bounds
    if cx is not None: dx = cx - (b[0] + b[2]) / 2
    elif x0 is not None: dx = x0 - b[0]
    else: dx = x1 - b[2]
    return affinity.translate(geom, dx, base)


# ---------------------------------------------------------------- parametric outlines (same vertex count at any inset d)
def octagon(R0, d):
    R = R0 - d / math.cos(math.pi / 8)
    return [(R * math.cos(math.radians(22.5 + 45 * k)), R * math.sin(math.radians(22.5 + 45 * k))) for k in range(8)]


def circle(R0, d, n=64, cx=0.0, cy=0.0):
    R = R0 - d
    return [(cx + R * math.cos(2 * math.pi * k / n), cy + R * math.sin(2 * math.pi * k / n)) for k in range(n)]


def rrect(w, h, r, d, nc=6, cx=0.0, cy=0.0):
    """Rounded rectangle, CCW, nc segments per corner (nc + 1 points per corner)."""
    hw, hh, rr = w / 2 - d, h / 2 - d, max(r - d, .0015)
    pts = []
    for (sx, sy, a0) in ((1, -1, -90), (1, 1, 0), (-1, 1, 90), (-1, -1, 180)):
        ccx, ccy = cx + sx * (hw - rr), cy + sy * (hh - rr)
        for i in range(nc + 1):
            a = math.radians(a0 + 90 * i / nc)
            pts.append((ccx + rr * math.cos(a), ccy + rr * math.sin(a)))
    return pts


def arrow(L, s, hw, hl, angle_deg, cx, cy):
    """Highway arrow pointing up before rotation (angle 0 = up, -90 = right, 90 = left)."""
    p = [(-s / 2, -L / 2), (s / 2, -L / 2), (s / 2, L / 2 - hl), (hw / 2, L / 2 - hl), (0, L / 2), (-hw / 2, L / 2 - hl), (-s / 2, L / 2 - hl)]
    g = Polygon(p)
    g = affinity.rotate(g, angle_deg, origin=(0, 0))
    return affinity.translate(g, cx, cy)


# ---------------------------------------------------------------- layer packing
def polys(g):
    if g is None or g.is_empty: return []
    if isinstance(g, Polygon): return [g]
    if isinstance(g, MultiPolygon): return list(g.geoms)
    return [x for x in getattr(g, "geoms", []) if isinstance(x, Polygon)]


def rnd(p): return [round(p[0], 6), round(p[1], 6)]


def layer(geom, color, gloss, base=0.0, raise_=0.0, walls=True, hole_walls=True, splits=()):
    """One flat region of the sign face. base = height of its foot above the plate face, raise_ = its own height;
    walls are emitted for rings (exterior + holes unless hole_walls=False), split at the given heights above base
    so that they share vertices with a neighbouring layer that stops part-way up."""
    tris, rings = [], []
    for p in polys(geom):
        p = orient(p, 1.0)
        for t in shapely.constrained_delaunay_triangles(p).geoms:
            if t.area < 1e-12: continue
            t = orient(t, 1.0)
            tris.append([rnd(c) for c in list(t.exterior.coords)[:3]])
        if raise_ > 0 and walls:
            rings.append([rnd(c) for c in list(p.exterior.coords)[:-1]])
            if hole_walls:
                for h in p.interiors: rings.append([rnd(c) for c in list(h.coords)[:-1]])
    return {"color": list(color), "gloss": gloss, "base": base, "raise": raise_, "tris": tris, "rings": rings, "splits": list(splits)}


def count(L):
    return sum(len(l["tris"]) + 2 * sum(len(r) for r in l["rings"]) for l in L)


# ---------------------------------------------------------------- fonts
EN = Font("Overpass-Bold.ttf")
EN_X = Font("Overpass-ExtraBold.ttf")
AR = Font("NotoKufiArabic-Bold.ttf")
AR_BLACK = Font("NotoKufiArabic-Black.ttf")
ALEF = ref_height(AR, "ا")
AR_DIGIT = ref_height(AR, "١")       # ARABIC-INDIC DIGIT ONE: full digit height
EN_DIGIT = ref_height(EN, "0")
EN_DIGIT_X = ref_height(EN_X, "0")
TEXT_LOG = {}


def ar_text(t, size, **kw):
    g = text_geom(AR, t, ALEF, size, direction="rtl", **kw)
    TEXT_LOG[t] = {"font": "NotoKufiArabic-Bold", "glyphs": [AR.order[gid] for gid, _, _ in AR.shape(t, "rtl")[0]]}
    return g


def ar_digits(t, size):
    # Arabic-Indic digits run left-to-right like Western digits: force LTR so HarfBuzz does not reverse them.
    g = text_geom(AR_BLACK, t, ref_height(AR_BLACK, "١"), size, direction="ltr")
    TEXT_LOG[t] = {"font": "NotoKufiArabic-Black", "glyphs": [AR_BLACK.order[gid] for gid, _, _ in AR_BLACK.shape(t, "ltr")[0]]}
    return g


# ---------------------------------------------------------------- pole signs
CH = .004          # plate edge chamfer


def stop_sign():
    R0 = .45
    face = octagon(R0, CH)
    b_out, b_in = Polygon(octagon(R0, .013)), Polygon(octagon(R0, .047))
    ar = ar_text("قف", .225)                       # قف (size = alef height of the font)
    en = text_geom(EN_X, "STOP", EN_X.cap, .150, xscale=.86)
    # Arabic above, STOP below; block centred on the plate
    arb, enb = ar.bounds, en.bounds
    gap = .055
    total = (arb[3] - arb[1]) + gap + .150
    top = total / 2
    ar = place(ar, cx=0, base=top - arb[3])
    en = place(en, cx=0, base=-total / 2)
    legend = unary_union([ar, en])
    L = [layer(Polygon(face).difference(b_out), RED, G_FACE),
         layer(b_out.difference(b_in), WHITE, G_RETRO, 0, RAISE_BORDER),
         layer(b_in.difference(legend), RED, G_FACE),
         layer(legend, WHITE, G_RETRO, 0, RAISE_LEGEND)]
    return {"name": "SIGN_Stop", "kind": "pole", "outline": "octagon", "R0": R0, "edge_color": list(RED), "edge_gloss": G_FACE,
            "face": [rnd(p) for p in face], "layers": L, "clamp_z": .22,
            "info": {"legend_w": legend.bounds[2] - legend.bounds[0], "legend_h": legend.bounds[3] - legend.bounds[1]}}


AR_DIGITS = {"6": "٦", "7": "٧", "8": "٨", "0": "٠"}


def speed_sign(n):
    R0 = .45
    face = circle(R0, CH)
    inner = Polygon(circle(R0, .09))
    num = text_geom(EN_X, str(n), EN_DIGIT_X, .30, xscale=.90)
    num = place(num, cx=0, base=-.075)
    ard = ar_digits("".join(AR_DIGITS[c] for c in str(n)), .10)
    ard = place(ard, cx=0, base=-.235)
    legend = unary_union([num, ard])
    L = [layer(Polygon(face).difference(inner), RED, G_FACE),
         layer(inner.difference(legend), WHITE, G_RETRO),
         layer(legend, BLACK, G_FACE, 0, RAISE_LEGEND)]
    return {"name": f"SIGN_Speed_{n}", "kind": "pole", "outline": "circle", "R0": R0, "edge_color": list(RED), "edge_gloss": G_FACE,
            "face": [rnd(p) for p in face], "layers": L, "clamp_z": .22,
            "info": {"num_w": num.bounds[2] - num.bounds[0], "num_h": num.bounds[3] - num.bounds[1], "ar_h": ard.bounds[3] - ard.bounds[1]}}


def pedestrian(scale, ox, oy):
    """Walking pedestrian (facing right), unit height ~1 from sole to crown, as a union of round-capped strokes."""
    w_leg, w_arm = .145, .102
    head = Point(.085, .925).buffer(.093, quad_segs=6)
    torso = Polygon([(-.09, .46), (.05, .46), (.125, .715), (-.035, .735)]).buffer(.052, quad_segs=3)
    front_leg = LineString([(-.01, .47), (.12, .25), (.22, .045)]).buffer(w_leg / 2, quad_segs=3)
    front_foot = LineString([(.21, .038), (.315, .038)]).buffer(.04, quad_segs=3)
    back_leg = LineString([(-.045, .47), (-.09, .25), (-.22, .085)]).buffer(w_leg / 2, quad_segs=3)
    back_foot = LineString([(-.235, .063), (-.305, .012)]).buffer(.038, quad_segs=3)
    arm_f = LineString([(.07, .70), (.175, .56), (.255, .455)]).buffer(w_arm / 2, quad_segs=3)
    arm_b = LineString([(.02, .70), (-.08, .565), (-.19, .48)]).buffer(w_arm / 2, quad_segs=3)
    g = unary_union([head, torso, front_leg, front_foot, back_leg, back_foot, arm_f, arm_b])
    g = g.simplify(.004, preserve_topology=True)
    return affinity.translate(affinity.scale(g, scale, scale, origin=(0, 0)), ox, oy)


def ped_crossing():
    W, R = .70, .035
    face = rrect(W, W, R, CH, nc=6)
    b_out = Polygon(rrect(W, W, .032, .016, nc=6))
    b_in = Polygon(rrect(W, W, .022, .036, nc=5))
    # white triangle (apex up) with rounded corners
    apex, base_v, half = .245, -.235, .283
    tri = Polygon([(-half, base_v), (half, base_v), (0, apex)]).buffer(-.022, join_style="mitre").buffer(.022, quad_segs=4)
    fig = pedestrian(.268, -.005, -.158)
    stripes = []
    for i in range(5):
        x = -.16 + i * .08
        stripes.append(Polygon([(x - .028, -.205), (x + .022, -.205), (x + .030, -.168), (x - .020, -.168)]))
    picto = unary_union([fig] + stripes)
    L = [layer(Polygon(face).difference(b_out), BLUE, G_FACE),
         layer(b_out.difference(b_in), WHITE, G_RETRO, 0, RAISE_BORDER),
         layer(b_in.difference(tri), BLUE, G_FACE),
         layer(tri.difference(picto), WHITE, G_RETRO, 0, RAISE_BORDER, hole_walls=False),
         layer(picto, BLACK, G_FACE, RAISE_BORDER, RAISE_LEGEND)]   # pictogram stands on the triangle
    return {"name": "SIGN_PedCrossing", "kind": "pole", "outline": "rrect", "W": W, "R": R, "edge_color": list(BLUE), "edge_gloss": G_FACE,
            "face": [rnd(p) for p in face], "layers": L, "clamp_z": .19}


# ---------------------------------------------------------------- wayfinding boards
BW, BH, BR = 6.0, 2.0, .08
BCH = .005
EN_CAP, AR_ALEF = .245, .26


def entry(ar, en, cx, top):
    """Arabic line above English line, both centred on cx; 'top' = top of the Arabic glyphs. Returns geom, bottom."""
    a = ar_text(ar, AR_ALEF)
    e = text_geom(EN, en, EN.cap, EN_CAP)
    ab = a.bounds
    a = place(a, cx=cx, base=top - ab[3])
    a_bottom = top - ab[3] + ab[1]
    e_base = a_bottom - .07 - EN_CAP
    e = place(e, cx=cx, base=e_base)
    return unary_union([a, e]), e.bounds[1], a, e


def entry_height(ar, en):
    a = ar_text(ar, AR_ALEF); ab = a.bounds
    e = text_geom(EN, en, EN.cap, EN_CAP); eb = e.bounds
    return (ab[3] - ab[1]) + .07 + EN_CAP - eb[1], ab, eb


def board_frame(divider=None):
    face = rrect(BW, BH, BR, BCH, nc=6)
    b_out = Polygon(rrect(BW, BH, .065, .040, nc=6))
    b_in = Polygon(rrect(BW, BH, .030, .080, nc=4))
    border = b_out.difference(b_in)
    if divider is not None:
        border = unary_union([border, box(-BW / 2 + .06, divider - .0175, BW / 2 - .06, divider + .0175)])
    return face, b_out, b_in, border


def way_corniche():
    face, b_out, b_in, border = board_frame(divider=0.0)
    # top half: up arrow at the left, text centred in the remaining width
    up = arrow(.64, .14, .46, .27, 0, -2.40, .455)
    h1, _, _ = entry_height("الكورنيش", "Corniche")
    g1, _, _, _ = entry("الكورنيش", "Corniche", .25, .455 + h1 / 2)
    # bottom half: right arrow at the right
    rt = arrow(.64, .14, .46, .27, -90, 2.36, -.455)
    h2, _, _ = entry_height("مركز المدينة", "City Centre")
    g2, _, _, _ = entry("مركز المدينة", "City Centre", -.25, -.455 + h2 / 2)
    legend = unary_union([up, rt, g1, g2])
    field = Polygon(face).difference(b_out)
    inner = b_in.difference(legend)
    # the divider splits b_in: remove it from the green field
    inner = inner.difference(border)
    L = [layer(field, GREEN, G_FACE),
         layer(border, WHITE, G_RETRO, 0, RAISE_BORDER),
         layer(inner, GREEN, G_FACE),
         layer(legend, WHITE, G_RETRO, 0, RAISE_LEGEND)]
    return {"name": "SIGN_Way_Corniche", "kind": "board", "edge_color": list(GREEN), "edge_gloss": G_FACE,
            "face": [rnd(p) for p in face], "layers": L,
            "info": {"entry_h": [h1, h2], "legend_bounds": legend.bounds}}


def way_waterfront():
    face, b_out, b_in, border = board_frame()
    lf = arrow(.86, .17, .60, .36, 90, -2.28, 0.0)
    a1, e1 = "الواجهة البحرية", "Waterfront"     # الواجهة البحرية
    a2, e2 = "المساكن", "Residences"                                                # المساكن
    h1, _, _ = entry_height(a1, e1)
    h2, _, _ = entry_height(a2, e2)
    gap = .11
    tot = h1 + gap + h2
    cx = .30
    g1, bot1, _, _ = entry(a1, e1, cx, tot / 2)
    g2, bot2, _, _ = entry(a2, e2, cx, tot / 2 - h1 - gap)
    legend = unary_union([lf, g1, g2])
    L = [layer(Polygon(face).difference(b_out), GREEN, G_FACE),
         layer(border, WHITE, G_RETRO, 0, RAISE_BORDER),
         layer(b_in.difference(legend), GREEN, G_FACE),
         layer(legend, WHITE, G_RETRO, 0, RAISE_LEGEND)]
    return {"name": "SIGN_Way_Waterfront", "kind": "board", "edge_color": list(GREEN), "edge_gloss": G_FACE,
            "face": [rnd(p) for p in face], "layers": L,
            "info": {"entry_h": [h1, h2], "legend_bounds": legend.bounds}}


if __name__ == "__main__":
    signs = [stop_sign(), speed_sign(60), speed_sign(70), speed_sign(80), ped_crossing(), way_corniche(), way_waterfront()]
    for s in signs:
        print(s["name"], "face/legend tris ~", count(s["layers"]), s.get("info", ""))
    print("Arabic shaping (HarfBuzz glyph names, visual order):")
    for k, v in TEXT_LOG.items(): print(" ", k.encode("unicode_escape").decode(), v["glyphs"])
    with open(OUT, "w", encoding="utf-8") as f:
        json.dump({"signs": signs, "fonts": {"en": "Overpass Bold / ExtraBold (SIL OFL 1.1)", "ar": "Noto Kufi Arabic Bold (SIL OFL 1.1)"}}, f)
    print("wrote", OUT)

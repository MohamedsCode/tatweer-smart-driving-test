# Composes the CC0 foliage atlas (2048x2048 RGBA) used by Tatweer/FoliageCards, from files in the AssetStaging folder.
# Output: Assets/Driving/World/CC0/WB_FoliageAtlas.png + region manifest printed (pixel rects, image origin top-left).
import os, sys
from PIL import Image, ImageOps, ImageEnhance

R = "C:/Users/Mohamed Hussien/AssetStaging/"
T = R + "oga-3td-tropical-v2/extracted/Tropical_Environment_Pack_v2.0_Ready/Tropical Rain Forest_Source v2.0/game/art/shapes/trees/Palms/"
A = R + "oga-3td-africa-savanna-v1/extracted/African_Savanna_Source v1.0_Ready/game/art/shapes/trees/"
OUT = "c:/UnityProjects/VRRR/Assets/Driving/World/CC0/WB_FoliageAtlas.png"
OLD = "c:/UnityProjects/VRRR/Assets/Driving/World/WB_LeafCards.png"
S = 2048
atlas = Image.new("RGBA", (S, S), (0, 0, 0, 0))

def load(p):
    return Image.open(p).convert("RGBA")

def bbox(im, thr=24):
    a = im.split()[3].point(lambda v: 255 if v > thr else 0)
    return a.getbbox()

def crop_alpha(im, pad=4):
    b = bbox(im)
    if not b: return im
    x0, y0, x1, y1 = b
    return im.crop((max(0, x0 - pad), max(0, y0 - pad), min(im.width, x1 + pad), min(im.height, y1 + pad)))

def place_stretch(im, rect):
    x, y, w, h = rect
    atlas.alpha_composite(im.resize((w, h), Image.LANCZOS), (x, y))

def place_fit(im, rect, anchor_bottom=False):
    x, y, w, h = rect
    s = min(w / im.width, h / im.height)
    r = im.resize((max(1, int(im.width * s)), max(1, int(im.height * s))), Image.LANCZOS)
    ox = x + (w - r.width) // 2
    oy = y + (h - r.height) if anchor_bottom else y + (h - r.height) // 2
    atlas.alpha_composite(r, (ox, oy))

def opaque(im):
    im = im.copy(); im.putalpha(255); return im

regions = {}
def reg(name, rect): regions[name] = rect; return rect

# palm fronds: base at the bottom of the region (v = 0 at the frond base)
fr = crop_alpha(load(T + "Palm05.png"))
fr = ImageEnhance.Color(fr).enhance(.78)                    # date palms are glaucous: less saturated than this tropical frond
place_stretch(fr, reg("frond", (0, 0, 256, 1024)))
dead = crop_alpha(load(T + "DriPalm02.png"))
place_stretch(dead, reg("deadFrond", (256, 0, 256, 1024)))
# palm trunk: the diamond leaf-base half of the Nobiax palm atlas (tileable)
nob = load(R + "oga-nobiax-palm-treez-v3/extracted/diffuse.tga")
trunk = opaque(nob.crop((0, 0, nob.width // 2, nob.height)))
place_stretch(trunk, reg("trunk", (512, 0, 512, 1024)))
# legacy procedural leaf cluster (grayscale, tinted by vertex colour)
if os.path.exists(OLD):
    place_stretch(load(OLD), reg("generic", (1024, 0, 512, 512)))
# grass blades (colour + separate opacity map)
gc = Image.open(R + "ambientcg-Foliage001/extracted/Foliage001_1K-PNG_Color.png").convert("RGB")
go = Image.open(R + "ambientcg-Foliage001/extracted/Foliage001_1K-PNG_Opacity.png").convert("L")
gc.putalpha(go)
place_stretch(gc, reg("grass", (1536, 0, 512, 512)))
# shade trees
place_fit(crop_alpha(load(A + "umbrellaAcacia_01/3td_AcaciaBranch_03.png")), reg("ghaf", (1024, 512, 512, 512)))
place_fit(crop_alpha(load(A + "africanMohogany_01/3td_AfricaBranch_01.png")), reg("neem", (1536, 512, 512, 512)))
# hedge: the largest fully-covered square of the Nobiax hedge tile
hd = load(R + "oga-nobiax-free-hedges/extracted/Long/diffuse.tga")
best = None
alpha = hd.split()[3]
for sz in (384, 320, 256, 192):
    for yy in range(0, hd.height - sz + 1, 16):
        for xx in range(0, hd.width - sz + 1, 16):
            if alpha.crop((xx, yy, xx + sz, yy + sz)).getextrema()[0] > 200: best = (xx, yy, sz); break
        if best: break
    if best: break
bx, by, bs = best if best else (0, 0, 256)
place_stretch(opaque(hd.crop((bx, by, bx + bs, by + bs))), reg("hedge", (0, 1024, 512, 512)))
# shrubs
b05 = load(R + "oga-nobiax-bushes/extracted/05/diffuse.tga")
place_fit(crop_alpha(b05.crop((b05.width // 2, 0, b05.width, b05.height))), reg("shrub", (512, 1024, 512, 512)))
b03 = load(R + "oga-nobiax-bushes/extracted/03/diffuse.tga")
place_fit(crop_alpha(b03.crop((b03.width // 2, b03.height // 2, b03.width, b03.height))), reg("bougainvilleaLeaf", (1024, 1024, 512, 512)))
flower = crop_alpha(b03.crop((b03.width // 2, 0, b03.width, b03.height // 2)))
fl = ImageOps.grayscale(flower.convert("RGB")); fl = ImageOps.autocontrast(fl, cutoff=2)
fl = fl.point(lambda v: int(140 + v * 115 / 255))         # bright neutral petals: the vertex colour gives the hue
flower = Image.merge("RGBA", (fl, fl, fl, flower.split()[3]))
place_fit(flower, reg("flower", (1536, 1024, 512, 512)))
b04 = load(R + "oga-nobiax-bushes/extracted/04/diffuse.tga")
place_fit(crop_alpha(b04.crop((0, 0, b04.width // 2, b04.height))), reg("oleander", (0, 1536, 512, 512)))
# lawn tile (opaque)
lawn = Image.open(R + "ambientcg-Grass005/extracted/Grass005_1K-JPG_Color.jpg").convert("RGBA")
place_stretch(lawn, reg("lawn", (512, 1536, 512, 512)))

# Transparent texels take the AVERAGE colour of their region's visible leaves, so mip-mapping (and the
# alpha-to-coverage fade in the distance) blends towards the leaf colour instead of a white / black halo.
from PIL import ImageStat
final = atlas.copy()
for name, (x, y, w, h) in regions.items():
    tile = atlas.crop((x, y, x + w, y + h))
    a = tile.split()[3]
    mask = a.point(lambda v: 255 if v > 128 else 0)
    if mask.getbbox() is None: continue
    mean = tuple(int(c) for c in ImageStat.Stat(tile.convert("RGB"), mask).mean)
    fill = Image.new("RGB", tile.size, mean)
    rgb = Image.composite(tile.convert("RGB"), fill, a.point(lambda v: 255 if v > 8 else 0))
    rgb.putalpha(a)
    final.paste(rgb, (x, y))
os.makedirs(os.path.dirname(OUT), exist_ok=True)
final.save(OUT)
for k, (x, y, w, h) in regions.items():
    # UV rect (Unity, origin bottom-left): u0, v0, du, dv
    print(f'{k}: new Rect({x / S:.6f}f, {1 - (y + h) / S:.6f}f, {w / S:.6f}f, {h / S:.6f}f)')
print("hedge crop", best)

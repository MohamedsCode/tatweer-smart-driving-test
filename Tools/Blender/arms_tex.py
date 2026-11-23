# Driver arms - self-authored textures.
#  Skin  : procedural shader (vertex masks: nail / knuckle / palm) baked on the CPU (Cycles) to 1024^2 base colour,
#          tangent normal and roughness; hand self-AO multiplied into the base colour.
#  Sleeve: tileable knit generated with numpy (512^2, one tile = TILE metres of fabric).
# Needs arms_core.py exec'd first.
import bpy, bmesh, math, os
import numpy as np
from mathutils import Vector

TEX_DIR = ROOT + "Assets/Driving/Characters/DriverArms/Textures/"
SKIN_RES = 1024
SLEEVE_RES = 512


def sstep(a, b, x):
    t = min(1.0, max(0.0, (x - a) / (b - a)))
    return t * t * (3 - 2 * t)


def skin_masks(hand, sol):
    """R nail, G knuckle, B palm side, A nail free edge -> point colour attribute SkinMask"""
    me = hand.data
    names = {g.index: g.name for g in hand.vertex_groups}
    segs = {}
    for fname, chain in sol["fingers"].items():
        for j, s in enumerate(chain):
            segs["%s%d.L" % (fname, j + 1)] = (fname, j, s)
    fd = dict(FINGERS)
    joints = []      # dorsal knuckle points
    for fname, chain in sol["fingers"].items():
        for j, s in enumerate(chain):
            if fname == "Thumb" and j == 0:
                continue
            hh = (fd[fname]["h"][j] if fname != "Thumb" else THUMB["h"][j])
            joints.append(s["o"] + s["z"] * hh * (1.25 if j == 0 else 1.0))
    attr = me.color_attributes.get("SkinMask") or me.color_attributes.new("SkinMask", "FLOAT_COLOR", "POINT")
    cols = []
    for v in me.vertices:
        p = v.co
        best = max(v.groups, key=lambda g: g.weight) if len(v.groups) else None
        gname = names[best.group] if best else ""
        r = g_ = b = a = 0.0
        # palm side: normal facing away from the dorsal axis of its bone
        if gname in segs:
            z = segs[gname][2]["z"]
        else:
            z = sol["Zh"]
        b = sstep(0.05, 0.55, -v.normal.dot(z))
        if gname in segs and segs[gname][1] == 2:
            fname, j, s = segs[gname]
            ws = (fd[fname]["w"] if fname != "Thumb" else THUMB["w"])[2]
            hs = (fd[fname]["h"] if fname != "Thumb" else THUMB["h"])[2]
            q = p - s["o"]
            t = q.dot(s["y"]) / s["L"]
            lat = abs(q.dot(s["x"]))
            dor = q.dot(s["z"])
            r = sstep(0.30, 0.45, t) * sstep(0.20 * hs, 0.55 * hs, dor) * (1 - sstep(0.62 * ws, 0.85 * ws, lat))
            a = r * sstep(1.02, 1.14, t)
        dmin = min((p - jp).length for jp in joints)
        g_ = math.exp(-(dmin / 0.0075) ** 2) * (1 - b)
        cols.append((r, g_, b, a))
    flat = [c for col in cols for c in col]
    attr.data.foreach_set("color", flat)
    return attr


def _img(name, res, noncolor, path):
    im = bpy.data.images.get(name)
    if im:
        bpy.data.images.remove(im)
    im = bpy.data.images.new(name, res, res, alpha=False, float_buffer=False)
    im.colorspace_settings.name = "Non-Color" if noncolor else "sRGB"
    im.filepath_raw = path
    im.file_format = "PNG"
    return im


def skin_bake_material(images):
    m = bpy.data.materials.get("DA_SkinBake") or bpy.data.materials.new("DA_SkinBake")
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    N_ = nt.nodes.new
    L_ = nt.links.new
    out = N_("ShaderNodeOutputMaterial")
    tc = N_("ShaderNodeTexCoord")
    att = N_("ShaderNodeAttribute"); att.attribute_name = "SkinMask"; att.attribute_type = "GEOMETRY"
    sep = N_("ShaderNodeSeparateColor")
    L_(att.outputs["Color"], sep.inputs[0])

    def noise(scale, detail=3.0, rough=0.5):
        n = N_("ShaderNodeTexNoise")
        n.inputs["Scale"].default_value = scale
        n.inputs["Detail"].default_value = detail
        n.inputs["Roughness"].default_value = rough
        L_(tc.outputs["Object"], n.inputs["Vector"])
        return n

    def mix(a, b, fac, blend="MIX"):
        mx = N_("ShaderNodeMix"); mx.data_type = "RGBA"; mx.blend_type = blend
        for src, dst in ((fac, mx.inputs[0]), (a, mx.inputs[6]), (b, mx.inputs[7])):
            if isinstance(src, (int, float)):
                dst.default_value = src
            elif isinstance(src, tuple):
                dst.default_value = src
            else:
                L_(src, dst)
        return mx.outputs[2]

    def mathn(op, a, b):
        mn = N_("ShaderNodeMath"); mn.operation = op
        for src, dst in ((a, mn.inputs[0]), (b, mn.inputs[1])):
            if isinstance(src, (int, float)):
                dst.default_value = src
            else:
                L_(src, dst)
        return mn.outputs[0]
    big = noise(18.0, 3.0, 0.55)
    mid = noise(95.0, 4.0, 0.6)
    fine = noise(900.0, 2.0, 0.5)
    # base colour (linear)
    skin_a = (0.540, 0.300, 0.200, 1)
    skin_b = (0.600, 0.315, 0.205, 1)
    c = mix(skin_a, skin_b, big.outputs["Fac"])
    c = mix(c, (0.47, 0.26, 0.18, 1), mathn("MULTIPLY", mathn("SUBTRACT", mid.outputs["Fac"], 0.42), 0.9))
    c = mix(c, (0.68, 0.43, 0.33, 1), mathn("MULTIPLY", sep.outputs[2], 0.75))     # palms lighter, pinker
    c = mix(c, (0.52, 0.245, 0.175, 1), mathn("MULTIPLY", sep.outputs[1], 0.65))    # knuckles redder
    c = mix(c, (0.66, 0.43, 0.38, 1), sep.outputs[0])                              # nail bed
    c = mix(c, (0.82, 0.72, 0.64, 1), att.outputs["Alpha"])                        # free edge
    em_col = N_("ShaderNodeEmission")
    L_(c, em_col.inputs["Color"])
    # roughness
    r = mathn("ADD", 0.53, mathn("MULTIPLY", mathn("SUBTRACT", mid.outputs["Fac"], 0.5), 0.12))
    r = mathn("ADD", r, mathn("MULTIPLY", sep.outputs[2], 0.06))
    r = mathn("ADD", r, mathn("MULTIPLY", sep.outputs[1], 0.04))
    r = mathn("SUBTRACT", r, mathn("MULTIPLY", sep.outputs[0], 0.24))
    em_r = N_("ShaderNodeEmission")
    L_(r, em_r.inputs["Color"])
    # normal: pores + soft skin undulation, weaker on nails
    h = mathn("ADD", mathn("MULTIPLY", fine.outputs["Fac"], 1.0), mathn("MULTIPLY", mid.outputs["Fac"], 0.35))
    bump = N_("ShaderNodeBump")
    bump.inputs["Distance"].default_value = 0.00025
    L_(h, bump.inputs["Height"])
    L_(mathn("SUBTRACT", 0.30, mathn("MULTIPLY", sep.outputs[0], 0.25)), bump.inputs["Strength"])
    bsdf = N_("ShaderNodeBsdfPrincipled")
    L_(bump.outputs["Normal"], bsdf.inputs["Normal"])
    nodes_img = {}
    for key, im in images.items():
        n = N_("ShaderNodeTexImage"); n.image = im; nodes_img[key] = n
    return m, out, em_col, em_r, bsdf, nodes_img


def bake_skin(sc, hand, sol):
    os.makedirs(TEX_DIR, exist_ok=True)
    skin_masks(hand, sol)
    ims = {"col": _img("DriverArms_Skin_BaseColor", SKIN_RES, False, TEX_DIR + "DriverArms_Skin_BaseColor.png"),
           "nrm": _img("DriverArms_Skin_Normal", SKIN_RES, True, TEX_DIR + "DriverArms_Skin_Normal.png"),
           "rgh": _img("DriverArms_Skin_Roughness", SKIN_RES, True, TEX_DIR + "DriverArms_Skin_Roughness.png"),
           "ao": _img("DA_Skin_AO_tmp", SKIN_RES, True, TEX_DIR + "ao_tmp.png")}
    m, out, em_col, em_r, bsdf, nimg = skin_bake_material(ims)
    hand.data.materials.clear()
    hand.data.materials.append(m)
    w = bpy.data.worlds.get("DA_World") or bpy.data.worlds.new("DA_World")
    sc.world = w
    sc.render.engine = "CYCLES"
    sc.cycles.device = "CPU"
    sc.render.bake.margin = 12
    vl = sc.view_layers[0]
    win = bpy.context.window
    old = win.scene
    win.scene = sc
    lk = m.node_tree.links
    try:
        for o in vl.objects:
            o.select_set(False)
        hand.select_set(True)
        vl.objects.active = hand
        for key, typ, src, spp in (("col", "EMIT", em_col, 1), ("rgh", "EMIT", em_r, 1), ("nrm", "NORMAL", bsdf, 4),
                                   ("ao", "AO", bsdf, 48)):
            for l in list(out.inputs["Surface"].links):
                lk.remove(l)
            lk.new(src.outputs[0], out.inputs["Surface"])
            m.node_tree.nodes.active = nimg[key]
            sc.cycles.samples = spp
            with bpy.context.temp_override(window=win, scene=sc, view_layer=vl, active_object=hand, object=hand,
                                           selected_objects=[hand]):
                bpy.ops.object.bake(type=typ, normal_space="TANGENT", use_clear=True, margin=12)
    finally:
        win.scene = old
    # AO into the base colour (soft), then save
    col = np.empty(SKIN_RES * SKIN_RES * 4, dtype=np.float32)
    ims["col"].pixels.foreach_get(col)
    ao = np.empty_like(col)
    ims["ao"].pixels.foreach_get(ao)
    col = col.reshape(-1, 4)
    a = ao.reshape(-1, 4)[:, :1]
    mul = 1.0 - 0.55 * (1.0 - np.clip(a, 0, 1))
    col[:, :3] *= mul
    ims["col"].pixels.foreach_set(col.ravel())
    for k in ("col", "nrm", "rgh"):
        ims[k].save()
    bpy.data.images.remove(ims["ao"])
    return {k: ims[k] for k in ("col", "nrm", "rgh")}


# ------------------------------------------------------------------ sleeve knit (numpy, tileable)
def _periodic_noise(n, scale_px, rng):
    f = np.fft.fftfreq(n)
    fx, fy = np.meshgrid(f, f)
    k = np.sqrt(fx * fx + fy * fy)
    spec = np.exp(-(k * scale_px) ** 2) * (k > 0)
    z = np.fft.ifft2(np.fft.fft2(rng.standard_normal((n, n))) * spec).real
    z -= z.min()
    return z / (z.max() + 1e-9)


def sleeve_textures():
    os.makedirs(TEX_DIR, exist_ok=True)
    n = SLEEVE_RES
    rng = np.random.default_rng(7)
    cols, rows = 24, 32                       # stitches per tile (TILE = 0.06 m)
    v, u = np.mgrid[0:n, 0:n] / float(n)      # row index = v (Blender images start at the bottom)
    cu, cv = u * cols, v * rows
    fu = cu - np.floor(cu) - 0.5
    fv = cv - np.floor(cv) - 0.5
    jit = _periodic_noise(n, 3.0, rng) - 0.5
    legL = np.abs((fu + 0.24) + 0.42 * fv + 0.04 * jit)
    legR = np.abs((fu - 0.24) - 0.42 * fv + 0.04 * jit)
    h = np.maximum(np.exp(-(legL / 0.20) ** 2), np.exp(-(legR / 0.20) ** 2))
    h *= 0.75 + 0.25 * np.cos(np.pi * fv)                     # rounded loops
    fib = _periodic_noise(n, 1.2, rng)
    h = h * 0.85 + 0.15 * fib
    hea = _periodic_noise(n, 18.0, rng)
    hea2 = _periodic_noise(n, 4.0, rng)
    base = np.array([0.031, 0.037, 0.055])                  # linear navy-charcoal
    col = base[None, None, :] * (0.80 + 0.32 * h[..., None]) * (0.90 + 0.18 * hea[..., None]) * (0.95 + 0.1 * hea2[..., None])
    col[..., 0] *= 1.0 + 0.10 * (hea2 - 0.5)
    srgb = np.where(col <= 0.0031308, col * 12.92, 1.055 * np.power(np.clip(col, 0, None), 1 / 2.4) - 0.055)
    k = 1.5
    dx = (np.roll(h, -1, axis=1) - np.roll(h, 1, axis=1)) * 0.5 * k
    dy = (np.roll(h, -1, axis=0) - np.roll(h, 1, axis=0)) * 0.5 * k
    nrm = np.dstack([-dx, -dy, np.ones_like(h)])
    nrm /= np.linalg.norm(nrm, axis=2, keepdims=True)
    nrm = nrm * 0.5 + 0.5
    rgh = 0.80 + 0.08 * (1 - h) + 0.04 * (hea - 0.5)
    out = {}
    for name, arr, nc in (("DriverArms_Sleeve_BaseColor", srgb, False), ("DriverArms_Sleeve_Normal", nrm, True),
                          ("DriverArms_Sleeve_Roughness", np.dstack([rgh] * 3), True)):
        im = _img(name, n, nc, TEX_DIR + name + ".png")
        if not nc:
            im.colorspace_settings.name = "Non-Color"      # values are already sRGB-encoded; store as-is
        px = np.dstack([arr, np.ones((n, n))]).astype(np.float32).ravel()
        im.pixels.foreach_set(px)
        im.save()
        if not nc:
            im.colorspace_settings.name = "sRGB"
        out[name] = im
    return out


def final_material(name, col, nrm, rgh, uv_scale=None):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs[0], out.inputs["Surface"])
    tc = nt.nodes.new("ShaderNodeTexImage"); tc.image = col
    tr = nt.nodes.new("ShaderNodeTexImage"); tr.image = rgh
    tn = nt.nodes.new("ShaderNodeTexImage"); tn.image = nrm
    nm = nt.nodes.new("ShaderNodeNormalMap")
    nt.links.new(tc.outputs["Color"], bsdf.inputs["Base Color"])
    nt.links.new(tr.outputs["Color"], bsdf.inputs["Roughness"])
    nt.links.new(tn.outputs["Color"], nm.inputs["Color"])
    nt.links.new(nm.outputs["Normal"], bsdf.inputs["Normal"])
    bsdf.inputs["Metallic"].default_value = 0.0
    try:
        bsdf.inputs["IOR"].default_value = 1.4
    except Exception:
        pass
    return m


def reload_or_load(name, path, noncolor):
    im = bpy.data.images.get(name)
    if im is None:
        im = bpy.data.images.load(path)
        im.name = name
    im.colorspace_settings.name = "Non-Color" if noncolor else "sRGB"
    return im


def metallic_smoothness(rough_img, name):
    """Unity URP Lit 'Metallic Map' layout: RGB metallic (0), A smoothness (1 - roughness)"""
    w, h = rough_img.size
    px = np.empty(w * h * 4, dtype=np.float32)
    rough_img.pixels.foreach_get(px)
    r = px.reshape(-1, 4)[:, 0]
    out = np.zeros((w * h, 4), dtype=np.float32)
    out[:, 3] = 1.0 - r
    im = bpy.data.images.get(name)
    if im:
        bpy.data.images.remove(im)
    im = bpy.data.images.new(name, w, h, alpha=True, float_buffer=False)
    im.colorspace_settings.name = "Non-Color"
    im.alpha_mode = "STRAIGHT"
    im.filepath_raw = TEX_DIR + name + ".png"
    im.file_format = "PNG"
    im.pixels.foreach_set(out.ravel())
    im.save()
    bpy.data.images.remove(im)      # Unity-only helper, not used by the Blender materials

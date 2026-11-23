# Driver arms - full build in the running Blender session, in its own scene "DriverArms" (other scenes untouched).
# Run: python bl.py py Tools/Blender/arms_build.py      (then arms_export.py, arms_preview.py)
import bpy, bmesh, math, os
from mathutils import Vector, Matrix

ARMS_STAGE = "build"
_T = "c:/UnityProjects/VRRR/Tools/Blender/"
exec(open(_T + "arms_core.py", encoding="utf-8").read(), globals())
exec(open(_T + "arms_mesh.py", encoding="utf-8").read(), globals())
exec(open(_T + "arms_rig.py", encoding="utf-8").read(), globals())
exec(open(_T + "arms_tex.py", encoding="utf-8").read(), globals())
SCENE = "DriverArms"
STOP_AFTER = globals().get("ARMS_STOP_AFTER", "all")


def get_scene():
    sc = bpy.data.scenes.get(SCENE) or bpy.data.scenes.new(SCENE)
    sc.unit_settings.system = "METRIC"
    sc.unit_settings.scale_length = 1.0
    for ob in list(sc.collection.objects):
        bpy.data.objects.remove(ob, do_unlink=True)
    for coll in (bpy.data.meshes, bpy.data.armatures):
        for d in list(coll):
            if d.users == 0:
                coll.remove(d)
    return sc


def helper_wheel(sc):
    """reference rim (not exported): torus R_RIM / R_TUBE around the wheel axis N at C"""
    seg, sides = 96, 16
    vs, fs = [], []
    X = Vector((1, 0, 0))
    for i in range(seg):
        a = 2 * math.pi * i / seg
        radial = X * math.cos(a) + U * math.sin(a)
        for j in range(sides):
            b = 2 * math.pi * j / sides
            vs.append(C + radial * (R_RIM + R_TUBE * math.cos(b)) + N * (R_TUBE * math.sin(b)))
    for i in range(seg):
        for j in range(sides):
            i2, j2 = (i + 1) % seg, (j + 1) % sides
            fs.append((i * sides + j, i2 * sides + j, i2 * sides + j2, i * sides + j2))
    me = bpy.data.meshes.new("HELPER_RefWheel")
    me.from_pydata([tuple(v) for v in vs], [], fs)
    for p in me.polygons:
        p.use_smooth = True
    ob = bpy.data.objects.new("HELPER_RefWheel", me)
    sc.collection.objects.link(ob)
    ob.hide_render = False
    return ob


def push_clear(ob, margin):
    """move any skin vertex closer than R_TUBE+margin to the rim centre circle back out to that distance"""
    mw = ob.matrix_world
    inv = mw.inverted()
    moved, worst = 0, 1.0
    for v in ob.data.vertices:
        p = mw @ v.co
        for side in (1, -1):
            pp = p if side == 1 else mirror_v(p)
            q = rim_point(pp)
            d = (pp - q).length
            worst = min(worst, d - R_TUBE)
            if d < R_TUBE + margin:
                np_ = q + (pp - q).normalized() * (R_TUBE + margin)
                if side == -1:
                    np_ = mirror_v(np_)
                v.co = inv @ np_
                moved += 1
    return moved, worst


def build_geometry(sc):
    sol = solve()
    cage = build_hand_cage(sol)
    k = pack_uvs(cage)
    hand = cage_to_object(cage, "DA_Hand_L", sc)
    recalc_outward(hand)
    ncage = len(hand.data.polygons)
    apply_subsurf(hand, sc, 1)
    for p in hand.data.polygons:
        p.use_smooth = True
    moved, worst = push_clear(hand, CLEAR)
    sleeve, sinfo = sleeve_object(sol, "DA_Sleeve_L", sc)
    for p in sleeve.data.polygons:
        p.use_smooth = True
    return sol, hand, sleeve, dict(cage_quads=ncage, uv_scale=k, pushed=moved, worst_before=worst, **sinfo)


def gap_report(hand):
    """per bone: closest skin to the rim surface (mm) - must be >= clearance, distal segments should hug the rim"""
    names = {g.index: g.name for g in hand.vertex_groups}
    best = {}
    for v in hand.data.vertices:
        if not v.groups:
            continue
        g = max(v.groups, key=lambda x: x.weight)
        n = names[g.group]
        d = rim_dist(hand.matrix_world @ v.co) - R_TUBE
        best[n] = min(best.get(n, 9), d)
    keys = [k for k in sorted(best) if k[:-2].rstrip("123") in ("Thumb", "Index", "Middle", "Ring", "Pinky", "Hand")]
    return "rim gaps mm: " + " ".join("%s=%.1f" % (k[:-2], best[k] * 1000) for k in keys)


def tri_count(me):
    return sum(len(p.vertices) - 2 for p in me.polygons)


def run():
    import time
    t0 = time.time()
    sc = get_scene()
    sol, hand, sleeve, ginfo = build_geometry(sc)
    out = [report(sol), "geometry: %s" % ginfo, gap_report(hand),
           "tris hand %d sleeve %d" % (tri_count(hand.data), tri_count(sleeve.data))]
    if STOP_AFTER == "geometry":
        helper_wheel(sc)
        return "\n".join(out)
    if globals().get("ARMS_SKIP_BAKE"):
        skin = {"col": reload_or_load("DriverArms_Skin_BaseColor", TEX_DIR + "DriverArms_Skin_BaseColor.png", False),
                "nrm": reload_or_load("DriverArms_Skin_Normal", TEX_DIR + "DriverArms_Skin_Normal.png", True),
                "rgh": reload_or_load("DriverArms_Skin_Roughness", TEX_DIR + "DriverArms_Skin_Roughness.png", True)}
    else:
        skin = bake_skin(sc, hand, sol)
    a = hand.data.color_attributes.get("SkinMask")
    if a:
        hand.data.color_attributes.remove(a)
    t1 = time.time()
    slv = sleeve_textures()
    mats = {"skin": final_material("DriverArms_Skin", skin["col"], skin["nrm"], skin["rgh"]),
            "sleeve": final_material("DriverArms_Sleeve", slv["DriverArms_Sleeve_BaseColor"],
                                     slv["DriverArms_Sleeve_Normal"], slv["DriverArms_Sleeve_Roughness"])}
    for im in list(skin.values()) + list(slv.values()):
        im.reload()
    metallic_smoothness(skin["rgh"], "DriverArms_Skin_MetallicSmoothness")
    metallic_smoothness(slv["DriverArms_Sleeve_Roughness"], "DriverArms_Sleeve_MetallicSmoothness")
    arm = build_armature(sc, sol)
    obL = assemble_side(sc, hand, sleeve, sol, mats)
    normalise_weights(obL)
    obR = mirror_side(sc, obL)
    skin_to(arm, obL)
    skin_to(arm, obR)
    helper_wheel(sc)
    out.append("bake %.1fs, rest %.1fs" % (t1 - t0, time.time() - t1))
    out.append("tris L %d R %d, bones %d" % (tri_count(obL.data), tri_count(obR.data), len(arm.data.bones)))
    return "\n".join(out)


print(run())

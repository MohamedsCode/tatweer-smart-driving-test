# Driver arms - armature, mesh assembly (hand + sleeve -> one object per side), mirroring, skinning setup.
# Needs arms_core.py + arms_mesh.py exec'd first.
import bpy, bmesh, math
from mathutils import Vector, Matrix

RIG = "DriverArmsRig"
FINGER_ORDER = ["Thumb", "Index", "Middle", "Ring", "Pinky"]


def bone_specs(sol):
    """left-side bones: name -> (head, tail, z_axis, parent, connected, deform)"""
    S, E, W, G = sol["S"], sol["E"], sol["W"], sol["G"]
    hinge = sol["hinge"]
    sp = {}
    sp["Shoulder"] = (S, S + Vector((0, 0, 0.06)), Vector((0, -1, 0)), None, False, True)
    ya = (E - S).normalized()
    sp["UpperArm"] = (S, E, hinge.cross(ya), "Shoulder", False, True)
    yf = (W - E).normalized()
    sp["Forearm"] = (E, W, hinge.cross(yf), "UpperArm", True, True)
    sp["Hand"] = (W, W + sol["Yh"] * HAND_LEN, sol["Zh"], "Forearm", True, True)
    for name in FINGER_ORDER:
        segs = sol["fingers"][name]
        for j, s in enumerate(segs):
            parent = "Hand" if j == 0 else "%s%d" % (name, j)
            sp["%s%d" % (name, j + 1)] = (s["o"], s["o"] + s["y"] * s["L"], s["z"], parent, j > 0, True)
    sp["GripSocket"] = (G, G + U * 0.03, O_L.copy(), "Hand", False, False)
    return sp


def build_armature(sc, sol):
    arm_d = bpy.data.armatures.get(RIG)
    if arm_d:
        bpy.data.armatures.remove(arm_d)
    arm_d = bpy.data.armatures.new(RIG)
    arm_d.display_type = "STICK"
    arm = bpy.data.objects.new(RIG, arm_d)
    sc.collection.objects.link(arm)
    arm.show_in_front = True
    vl = sc.view_layers[0]
    specs = bone_specs(sol)
    win = bpy.context.window
    old = win.scene
    win.scene = sc
    try:
        for o in vl.objects:
            o.select_set(False)
        vl.objects.active = arm
        arm.select_set(True)
        with bpy.context.temp_override(window=win, scene=sc, view_layer=vl, active_object=arm, object=arm):
            bpy.ops.object.mode_set(mode="EDIT")
            eb = arm_d.edit_bones
            for side in ("L", "R"):
                for name, (h, t, z, par, con, dfm) in specs.items():
                    if side == "R":
                        h, t, z = mirror_v(h), mirror_v(t), mirror_v(z)
                    b = eb.new("%s.%s" % (name, side))
                    b.head, b.tail = h, t
                    b.align_roll(z)
                    b.use_deform = dfm
                for name, (h, t, z, par, con, dfm) in specs.items():
                    if par:
                        b = eb["%s.%s" % (name, side)]
                        b.parent = eb["%s.%s" % (par, side)]
                        b.use_connect = con
            bpy.ops.object.mode_set(mode="OBJECT")
    finally:
        win.scene = old
    return arm


def assemble_side(sc, hand, sleeve, sol, mats):
    """join hand + sleeve into DriverArm.L (origin at the shoulder joint)"""
    hand.data.materials.clear()
    hand.data.materials.append(mats["skin"])
    sleeve.data.materials.clear()
    sleeve.data.materials.append(mats["sleeve"])
    for p in sleeve.data.polygons:
        p.material_index = 0
    vl = sc.view_layers[0]
    win = bpy.context.window
    old = win.scene
    win.scene = sc
    try:
        for o in vl.objects:
            o.select_set(False)
        hand.select_set(True)
        sleeve.select_set(True)
        vl.objects.active = hand
        with bpy.context.temp_override(window=win, scene=sc, view_layer=vl, active_object=hand, object=hand,
                                       selected_objects=[hand, sleeve], selected_editable_objects=[hand, sleeve]):
            bpy.ops.object.join()
    finally:
        win.scene = old
    ob = hand
    ob.name = "DriverArm.L"
    ob.data.name = "DriverArm.L"
    S = sol["S"]
    ob.data.transform(Matrix.Translation(-S))
    ob.location = S
    return ob


def mirror_side(sc, obL):
    me = obL.data.copy()
    me.name = "DriverArm.R"
    me.transform(Matrix.Scale(-1.0, 4, Vector((1, 0, 0))))
    bm = bmesh.new()
    bm.from_mesh(me)
    bmesh.ops.reverse_faces(bm, faces=bm.faces)
    bm.to_mesh(me)
    bm.free()
    obR = bpy.data.objects.new("DriverArm.R", me)
    sc.collection.objects.link(obR)
    # vertex-group names live on the (copied) mesh: rename them in place, keep the weights
    if len(obR.vertex_groups) == 0:
        for g in obL.vertex_groups:
            obR.vertex_groups.new(name=g.name)
    for g in obR.vertex_groups:
        if g.name.endswith(".L"):
            g.name = g.name[:-2] + ".R"
    assert len(obR.vertex_groups) == len(obL.vertex_groups)
    obR.location = mirror_v(obL.location)
    return obR


def skin_to(arm, ob):
    ob.parent = arm
    ob.matrix_parent_inverse = Matrix.Identity(4)
    for m in list(ob.modifiers):
        ob.modifiers.remove(m)
    md = ob.modifiers.new("Armature", "ARMATURE")
    md.object = arm
    md.use_vertex_groups = True
    md.use_deform_preserve_volume = False      # Unity skins linearly: preview what Unity will show


def normalise_weights(ob, limit=4):
    vg = ob.vertex_groups
    for v in ob.data.vertices:
        gs = sorted(((g.weight, g.group) for g in v.groups if g.weight > 1e-4), reverse=True)[:limit]
        tot = sum(w for w, _ in gs) or 1.0
        keep = {gi for _, gi in gs}
        for g in list(v.groups):
            if g.group not in keep:
                vg[g.group].remove([v.index])
        for w, gi in gs:
            vg[gi].add([v.index], w / tot, "REPLACE")

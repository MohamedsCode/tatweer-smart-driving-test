# Driver arms - shared constants + rest-pose (grip) solve.  Executed inside Blender by the other arms_*.py stages.
# Blender world: Z up, driver faces -Y (character convention: driver's left = +X).  Armature origin = midpoint of the
# shoulder joints.  Everything is solved for the LEFT side; the right side is the exact X mirror.
import math
from mathutils import Vector, Matrix, Quaternion

ROOT = "c:/UnityProjects/VRRR/"
TOOLS = ROOT + "Tools/Blender/"

# ---------------- reference wheel (re-measure in the car, then rebuild) ----------------
R_RIM = 0.185            # rim centreline radius (m)
R_TUBE = 0.016           # rim tube radius (m)
WHEEL_TILT_DEG = 22.0    # wheel axis above horizontal: the rim top leans toward the dashboard
CLEAR = 0.0015           # skin-to-rim clearance

# ---------------- body placement (shoulders relative to the wheel) ----------------
SHOULDER_HALF = 0.20     # half the shoulder-joint spacing (0.40 m apart)
SHOULDER_BACK = 0.50     # shoulder joints behind the wheel centre (horizontal, toward the driver)
SHOULDER_UP = 0.20       # shoulder joints above the wheel centre
L_UPPER, L_FORE = 0.30, 0.26
ELBOW_POLE = Vector((0.20, 0.10, -1.0))   # left elbow hangs down and a little outward

# ---------------- grip ----------------
PALM_THETA_DEG = 5.0     # where the palm sits around the tube: 0 = outer face, 90 = driver face
GRIP_SLOPE = 0.50        # obliquity of the rim across the palm (power grip)
GRIP_X0, GRIP_Y0 = -0.004, 0.060   # hand-local point (between the four fingers) where the socket sits
PALM_SKIN = 0.0135       # palmar skin depth below the metacarpal plane at the grip

C = Vector((0.0, -SHOULDER_BACK, -SHOULDER_UP))                       # wheel centre
TILT = math.radians(WHEEL_TILT_DEG)
N = Vector((0.0, math.cos(TILT), math.sin(TILT)))                    # wheel axis, pointing at the driver
U = Vector((0.0, -math.sin(TILT), math.cos(TILT)))                   # in-plane "up" (toward 12 o'clock)
O_L = Vector((1.0, 0.0, 0.0))                                         # radial out at 9 o'clock (driver's left)

# ---------------- hand (LEFT, hand-local: origin wrist joint, +Y fingers, +Z back of hand, +X thumb side) -------
# w/h = half width / half palmar depth of the finished finger section per phalanx
FINGERS = [
    ("Pinky",  dict(mcp=(-0.0310, 0.0750, -0.0030), splay=-10.0, L=(0.034, 0.021, 0.018),
                    w=(0.0080, 0.0072, 0.0066), h=(0.0074, 0.0066, 0.0060))),
    ("Ring",   dict(mcp=(-0.0145, 0.0840, 0.0000), splay=-4.5, L=(0.044, 0.027, 0.020),
                    w=(0.0090, 0.0082, 0.0074), h=(0.0083, 0.0074, 0.0066))),
    ("Middle", dict(mcp=(0.0040, 0.0880, 0.0020), splay=0.0, L=(0.047, 0.029, 0.021),
                    w=(0.0096, 0.0086, 0.0078), h=(0.0088, 0.0078, 0.0069))),
    ("Index",  dict(mcp=(0.0230, 0.0840, 0.0000), splay=4.5, L=(0.043, 0.025, 0.019),
                    w=(0.0093, 0.0084, 0.0076), h=(0.0086, 0.0076, 0.0068))),
]
THUMB = dict(cmc=(0.0215, 0.0170, -0.0120), L=(0.042, 0.031, 0.025),
             w=(0.0130, 0.0110, 0.0098), h=(0.0115, 0.0098, 0.0086))
HAND_LEN = 0.088          # hand bone: wrist joint -> middle knuckle
MAXFLEX = (math.radians(88), math.radians(105), math.radians(80))
TIP_EXT = 0.0045          # flesh beyond the distal bone end


def rim_point(p):
    """closest point on the rim centre circle"""
    v = p - C
    q = v - v.dot(N) * N
    l = q.length
    if l < 1e-9:
        return C + O_L * R_RIM
    return C + q * (R_RIM / l)


def rim_dist(p):
    return (p - rim_point(p)).length


def frame_matrix(x, y, z):
    return Matrix((x, y, z)).transposed()   # columns


def mirror_v(v):
    return Vector((-v.x, v.y, v.z))


def solve_chain(origin, x, y, z, lens, hs, maxflex, tip_ext):
    """greedy wrap: each phalanx flexes as far as it can without coming closer than the clearance to the rim tube"""
    segs, p = [], origin.copy()
    for j, L in enumerate(lens):
        thr = R_TUBE + hs[j] + CLEAR
        ext = tip_ext if j == len(lens) - 1 else 0.0

        def ok(th, p=p, y=y, L=L, ext=ext, thr=thr):
            yy = Quaternion(x, -th) @ y
            for k in range(1, 15):
                t = 0.10 + 0.90 * k / 14.0
                if rim_dist(p + yy * ((L + ext) * t)) < thr:
                    return False
            return True
        lo, hi = 0.0, maxflex[j]
        if ok(hi):
            th = hi
        elif not ok(lo):
            th = 0.0
        else:
            for _ in range(32):
                mid = 0.5 * (lo + hi)
                if ok(mid):
                    lo = mid
                else:
                    hi = mid
            th = lo
        q = Quaternion(x, -th)
        y = (q @ y).normalized()
        z = (q @ z).normalized()
        segs.append(dict(o=p.copy(), x=x.copy(), y=y.copy(), z=z.copy(), L=L, flex=math.degrees(th),
                         gap=min(rim_dist(p + y * ((L + ext) * (0.1 + 0.9 * k / 14.0))) for k in range(1, 15)) - thr))
        p = p + y * L
    return segs


def solve_thumb(W, Rh, ref_index):
    """thumb lies along the rim (pointing toward 12 o'clock) on the driver-side face; constructive grid search"""
    t = THUMB
    cmc = W + Rh @ Vector(t["cmc"])
    L1, L2, L3 = t["L"]
    G = C + O_L * R_RIM

    def surf(s, psi, d):
        a = s / R_RIM
        radial = O_L * math.cos(a) + U * math.sin(a)
        q = C + radial * R_RIM
        return q + d * (radial * math.cos(psi) + N * math.sin(psi))
    best = None
    d2 = R_TUBE + t["h"][1] + CLEAR - 0.0014   # finished section is thinner than h (subdivision)
    d3 = R_TUBE + t["h"][2] + CLEAR - 0.0012
    for psi_d in range(40, 136, 4):
        psi = math.radians(psi_d)
        for k in range(0, 49):
            s_ip = 0.010 + 0.0015 * k
            ip = surf(s_ip, psi, d2)
            # tip one distal length further up the rim
            lo, hi = s_ip, s_ip + 0.06
            for _ in range(30):
                mid = 0.5 * (lo + hi)
                if (surf(mid, psi, d3) - ip).length < L3:
                    lo = mid
                else:
                    hi = mid
            tip = surf(lo, psi, d3)
            dv = ip - cmc
            dl = dv.length
            if dl >= L1 + L2 - 1e-4 or dl <= abs(L1 - L2):
                continue
            e = dv / dl
            a = (L1 * L1 - L2 * L2 + dl * dl) / (2 * dl)
            h = math.sqrt(max(0.0, L1 * L1 - a * a))
            ref = Vector((0, 0, 1)) if abs(e.z) < 0.9 else Vector((1, 0, 0))
            b1 = e.cross(ref).normalized()
            b2 = e.cross(b1)
            for j in range(48):
                ang = 2 * math.pi * j / 48
                mcp = cmc + e * a + h * (b1 * math.cos(ang) + b2 * math.sin(ang))
                y1 = (mcp - cmc).normalized()
                y2 = (ip - mcp).normalized()
                y3 = (tip - ip).normalized()
                pen = 0.0
                for seg, (p0, p1, hh) in enumerate(((cmc, mcp, t["h"][0] + 0.002), (mcp, ip, t["h"][1]),
                                                    (ip, tip + y3 * TIP_EXT, t["h"][2]))):
                    for kk in range(1, 9):
                        pp = p0.lerp(p1, kk / 8.0)
                        g = rim_dist(pp) - (R_TUBE + hh + CLEAR)
                        if g < 0:
                            pen += -g
                mcp_flex = math.degrees(y1.angle(y2))
                ip_flex = math.degrees(y2.angle(y3))
                # thumb1 should leave the palm on the palmar/radial side, i.e. not swing over the back of the hand
                zh = Rh @ Vector((0, 0, 1))
                xh = Rh @ Vector((1, 0, 0))
                back = max(0.0, y1.dot(zh))
                inward = max(0.0, -y1.dot(xh))
                clash = max(0.0, 0.020 - (mcp - ref_index).length)
                cost = (abs(mcp_flex - 22.0) + 0.6 * abs(ip_flex - 12.0) + 4000.0 * pen + 60.0 * back
                        + 40.0 * inward + 3000.0 * clash + 0.15 * abs(psi_d - 88))
                if best is None or cost < best[0]:
                    best = (cost, dict(cmc=cmc, mcp=mcp, ip=ip, tip=tip, psi=psi_d, s_ip=s_ip,
                                       mcp_flex=mcp_flex, ip_flex=ip_flex, pen=pen))
    b = best[1]
    pts = [b["cmc"], b["mcp"], b["ip"], b["tip"]]
    segs = []
    for j in range(3):
        y = (pts[j + 1] - pts[j]).normalized()
        mid = pts[j].lerp(pts[j + 1], 0.5)
        away = mid - rim_point(mid)
        z = (away - away.dot(y) * y).normalized()
        if j == 0:   # metacarpal: dorsal = blend of the hand back and "away from the rim"
            zh = Rh @ Vector((0, 0, 1))
            z = (z + zh * 0.6)
            z = (z - z.dot(y) * y).normalized()
        x = y.cross(z).normalized()
        segs.append(dict(o=pts[j].copy(), x=x, y=y, z=z, L=(pts[j + 1] - pts[j]).length, flex=0.0,
                         gap=0.0))
    segs[1]["flex"], segs[2]["flex"] = b["mcp_flex"], b["ip_flex"]
    return segs, b


def solve():
    """returns the left-side rest pose: joints, frames, phalanx chains, socket"""
    th = math.radians(PALM_THETA_DEG)
    G = C + O_L * R_RIM
    p_w = O_L * math.cos(th) + N * math.sin(th)          # tube centre -> palm direction
    a_h = Vector((1.0, GRIP_SLOPE, 0.0)).normalized()   # tube direction in hand space (thumb side end)
    z_h = Vector((0.0, 0.0, 1.0))
    A = Matrix((a_h, z_h, a_h.cross(z_h))).transposed()
    B = Matrix((U, p_w, U.cross(p_w))).transposed()
    Rh = B @ A.transposed()
    P0 = Vector((GRIP_X0, GRIP_Y0, -(PALM_SKIN + CLEAR + R_TUBE)))
    W = G - Rh @ P0
    S = Vector((SHOULDER_HALF, 0.0, 0.0))
    d = W - S
    dl = d.length
    a = (L_UPPER ** 2 - L_FORE ** 2 + dl ** 2) / (2 * dl)
    h = math.sqrt(max(0.0, L_UPPER ** 2 - a * a))
    e = d / dl
    pole = ELBOW_POLE - ELBOW_POLE.dot(e) * e
    pole.normalize()
    E = S + e * a + pole * h
    Xh, Yh, Zh = Rh.col[0].copy(), Rh.col[1].copy(), Rh.col[2].copy()
    f = (W - E).normalized()
    fingers = {}
    for name, fd in FINGERS:
        o = W + Rh @ Vector(fd["mcp"])
        rz = Matrix.Rotation(math.radians(fd["splay"]), 3, "Z")
        x = Rh @ (rz @ Vector((1, 0, 0)))
        y = Rh @ (rz @ Vector((0, 1, 0)))
        fingers[name] = solve_chain(o, x, y, Zh.copy(), fd["L"], fd["h"], MAXFLEX, TIP_EXT)
    thumb, tinfo = solve_thumb(W, Rh, fingers["Index"][0]["o"])
    fingers["Thumb"] = thumb
    hinge = (E - S).cross(W - E).normalized()
    info = dict(
        elbow_interior=math.degrees((S - E).angle(W - E)),
        wrist_ext=math.degrees(math.atan2(-f.dot(Zh), f.dot(Yh))),      # + = extension (hand bent back)
        wrist_uln=math.degrees(math.atan2(f.dot(Xh), f.dot(Yh))),       # + = ulnar deviation
        reach=dl, thumb=tinfo)
    return dict(S=S, E=E, W=W, Rh=Rh, Xh=Xh, Yh=Yh, Zh=Zh, f=f, hinge=hinge, G=G, fingers=fingers, info=info)


def report(sol):
    i = sol["info"]
    lines = ["elbow interior %.1f deg, reach %.3f, wrist extension %.1f, ulnar dev %.1f" % (
        i["elbow_interior"], i["reach"], i["wrist_ext"], i["wrist_uln"])]
    for n, segs in sol["fingers"].items():
        lines.append("%-6s flex %s gaps(mm) %s" % (n, " ".join("%5.1f" % s["flex"] for s in segs),
                                                  " ".join("%5.1f" % (s["gap"] * 1000) for s in segs)))
    t = i["thumb"]
    lines.append("thumb psi %d s_ip %.3f mcp %.1f ip %.1f pen %.4f" % (t["psi"], t["s_ip"], t["mcp_flex"],
                                                                       t["ip_flex"], t["pen"]))
    lines.append("S %s E %s W %s G %s" % (tuple(round(v, 3) for v in sol["S"]), tuple(round(v, 3) for v in sol["E"]),
                                          tuple(round(v, 3) for v in sol["W"]), tuple(round(v, 3) for v in sol["G"])))
    return "\n".join(lines)


if __name__ == "__main__" and globals().get("ARMS_STAGE") is None:
    print(report(solve()))

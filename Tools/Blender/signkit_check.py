# Road sign kit - mesh sanity checks (degenerate faces, loose geometry, front-facing normals, non-manifold edges).
import bpy, bmesh

rep = []
for ob in sorted([o for o in bpy.data.objects if o.name.startswith("SIGN_")], key=lambda o: o.name):
    bm = bmesh.new(); bm.from_mesh(ob.data)
    board = "Way" in ob.name
    yF = -.075 if board else -.02
    degen = sum(1 for f in bm.faces if f.calc_area() < 1e-9)
    loose_v = sum(1 for v in bm.verts if not v.link_faces)
    wrong = 0
    for f in bm.faces:
        c = f.calc_center_median()
        if c.y < yF + 1e-4 and c.z > -1.0 and abs(f.normal.y) > .5 and f.normal.y > 0: wrong += 1      # face-side caps must face -Y
        if (not board) and c.y > 1e-4 and abs(f.normal.y) > .9 and abs(c.x) > .2 and f.normal.y < 0: wrong += 1
    nonman = sum(1 for e in bm.edges if not e.is_manifold)
    front_nonman = sum(1 for e in bm.edges if not e.is_manifold and all(v.co.y <= yF + 1e-5 and v.co.z > -1.0 + 1e-4 for v in e.verts))
    rep.append(f"{ob.name}: tris {len(bm.faces)}, degenerate {degen}, loose verts {loose_v}, wrong-facing {wrong}, "
               f"non-manifold edges {nonman} (on the legend face {front_nonman})")
    bm.free()
print("\n".join(rep))

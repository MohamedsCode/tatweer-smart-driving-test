using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DesertDrive;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

// Phase 7: environment / vehicle fixes.
public static partial class WorldBuilder
{
    static string QaOp5(string op)
    {
        switch (op)
        {
            case "qa-seat-probe": return QaSeat(false);
            case "qa-seat-move": return QaSeat(true);
            default: return null;
        }
    }

    // Driver's seat volume (car-local): seat column centred on the steering column, cushion to headrest.
    static readonly Bounds DriverSeatBox = new Bounds(new Vector3(-.52f, 1.17f, .0f), new Vector3(.66f, 1.44f, .8f));   // search volume (reporting)
    // Seatback, headrest, headrest posts, inboard trim: whole pieces inside the seat column (excludes door trim at x < -0.80).
    static readonly Bounds SeatBackColumn = new Bounds(new Vector3(-.52f, 1.22f, -.03f), new Vector3(.56f, 1.34f, .62f));
    const float SeatShiftBack = .38f;   // metres toward the rear (-Z)

    // The seat is merged into the model's combined meshes. Find whole connected pieces (shared vertices)
    // lying inside the driver's seat volume, and translate only those vertices backward.
    static string QaSeat(bool apply)
    {
        var sim = (DrivingSimulator)FindDriver();
        var root = sim.transform; var model = root.Find(ModelName);
        var sb = new StringBuilder();
        Vector3 eye = sim.head.parent.localPosition;
        sb.AppendLine($"Eye (camera origin) {eye.ToString("F3")} car-local; seat box centre {DriverSeatBox.center.ToString("F2")} size {DriverSeatBox.size.ToString("F2")}");
        int movedPieces = 0, movedVerts = 0;
        var seatTrisWorld = new List<Vector3>();   // seat triangles (world, after the move when applying) for the clearance test
        foreach (var mf in model.GetComponentsInChildren<MeshFilter>(true))
        {
            var mesh = mf.sharedMesh; var mr = mf.GetComponent<MeshRenderer>(); if (!mesh || !mr) continue;
            var m2r = root.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            var r2m = m2r.inverse;
            var v = mesh.vertices;
            var lv = v.Select(p => m2r.MultiplyPoint3x4(p)).ToArray();
            // union-find over vertices; also weld coincident positions so split normals/UV seams join
            var parent = Enumerable.Range(0, v.Length).ToArray();
            int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            void Union(int a, int b) { a = Find(a); b = Find(b); if (a != b) parent[a] = b; }
            var weld = new Dictionary<Vector3Int, int>();
            for (int i = 0; i < v.Length; i++)
            {
                var k = new Vector3Int(Mathf.RoundToInt(lv[i].x * 2000), Mathf.RoundToInt(lv[i].y * 2000), Mathf.RoundToInt(lv[i].z * 2000));
                if (weld.TryGetValue(k, out int j)) Union(i, j); else weld[k] = i;
            }
            var triSub = new List<(int a, int b, int c, int sub)>();
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var idx = mesh.GetIndices(s);
                for (int t = 0; t < idx.Length; t += 3) { Union(idx[t], idx[t + 1]); Union(idx[t], idx[t + 2]); triSub.Add((idx[t], idx[t + 1], idx[t + 2], s)); }
            }
            var comps = new Dictionary<int, List<int>>();
            for (int i = 0; i < v.Length; i++) { int r = Find(i); if (!comps.TryGetValue(r, out var l)) comps[r] = l = new List<int>(); l.Add(i); }
            var triCount = new Dictionary<int, int>(); var subOf = new Dictionary<int, HashSet<string>>();
            foreach (var t in triSub)
            {
                int r = Find(t.a); triCount[r] = triCount.TryGetValue(r, out int n) ? n + 1 : 1;
                if (!subOf.TryGetValue(r, out var hs)) subOf[r] = hs = new HashSet<string>();
                hs.Add(mr.sharedMaterials[Mathf.Min(t.sub, mr.sharedMaterials.Length - 1)].name.Replace("Patrol ", ""));
            }
            var moveSet = new HashSet<int>();
            foreach (var kv in comps)
            {
                if (!triCount.ContainsKey(kv.Key)) continue;
                var b = new Bounds(lv[kv.Value[0]], Vector3.zero); foreach (int i in kv.Value) b.Encapsulate(lv[i]);
                int inside = kv.Value.Count(i => DriverSeatBox.Contains(lv[i]));
                float frac = inside / (float)kv.Value.Count;
                if (frac < .2f || triCount[kv.Key] < 4) continue;
                // Seat envelope: x -0.87..-0.19 (inboard of the door trim), y 0.6..1.9, z -0.22..0.65.
                // Parts above cushion height (backrest, headrest) must lie behind z 0.2 (excludes column/dash parts);
                // pieces entirely at the door side (max x < -0.77: door panel, belt, pillar trim) stay with the body.
                bool inEnvelope = b.min.x > -.87f && b.max.x < -.19f && b.min.y > .6f && b.max.y < 1.9f && b.min.z > -.22f && b.max.z < .65f;
                bool upperOk = b.max.y <= 1.1f || b.max.z < .2f;
                bool doorSide = b.max.x < -.77f;
                bool seat = inEnvelope && upperOk && !doorSide && kv.Value.Count < 2000;
                sb.AppendLine($"{(seat ? "SEAT " : "     ")}{mf.name} piece: {triCount[kv.Key]} tris, {kv.Value.Count} verts, {frac * 100:0}% inside, bounds min {b.min.ToString("F2")} max {b.max.ToString("F2")} [{string.Join(",", subOf[kv.Key])}]");
                if (seat) foreach (int i in kv.Value) moveSet.Add(i);
            }
            Vector3 shift = apply ? new Vector3(0, 0, -SeatShiftBack) : Vector3.zero;
            foreach (var t in triSub)
                if (moveSet.Contains(t.a))
                    foreach (int i in new[] { t.a, t.b, t.c }) seatTrisWorld.Add(root.TransformPoint(lv[i] + shift));
            if (!apply || moveSet.Count == 0) continue;
            var mesh2 = Object.Instantiate(mesh); mesh2.name = mesh.name.Replace("(Clone)", "");
            var nv = mesh2.vertices;
            foreach (int i in moveSet) nv[i] = r2m.MultiplyPoint3x4(lv[i] + new Vector3(0, 0, -SeatShiftBack));
            mesh2.vertices = nv; mesh2.RecalculateBounds();
            string path = VehicleFolder + "/Processed/" + mf.name.Replace('#', '_').Replace(' ', '_') + "_seat.asset";
            AssetDatabase.DeleteAsset(path); AssetDatabase.CreateAsset(mesh2, path);
            mf.sharedMesh = mesh2;
            movedVerts += moveSet.Count; movedPieces++;
        }
        // Head clearance: a 0.10 m head sphere at the eye moved back 0..0.30 m, leaning +-6 cm sideways / +-5 cm up-down.
        var probe = new GameObject("seat clearance probe");
        var pm = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        pm.SetVertices(seatTrisWorld); pm.SetTriangles(Enumerable.Range(0, seatTrisWorld.Count).ToArray(), 0);
        var mc = probe.AddComponent<MeshCollider>(); mc.sharedMesh = pm;
        Physics.SyncTransforms();
        float clearBack = -1;
        for (float d = 0; d <= .301f; d += .025f)
        {
            bool hit = false;
            foreach (var o in new[] { Vector3.zero, new Vector3(.06f, 0, 0), new Vector3(-.06f, 0, 0), new Vector3(0, .05f, 0), new Vector3(0, -.05f, 0) })
            {
                Vector3 c = root.TransformPoint(eye + o + new Vector3(0, 0, -d));
                foreach (var h in Physics.OverlapSphere(c, .10f)) if (h == mc) hit = true;
            }
            if (hit) break;
            clearBack = d;
        }
        Object.DestroyImmediate(probe);
        sb.AppendLine(clearBack < 0 ? "Head sphere already intersects the seat at the resting eye position."
                                    : $"Head (0.10 m sphere, +-6 cm lean) can move back {clearBack * 100:0} cm before touching the seat{(clearBack >= .3f ? " (or more)" : "")}.");
        if (apply)
        {
            sb.AppendLine($"Moved driver seat pieces back {SeatShiftBack:0.00} m ({movedVerts} vertices in {movedPieces} meshes). Camera, wheel, dashboard and mirrors untouched.");
            SaveSceneNow();
            File.WriteAllText(QaDir + "/seat-move.txt", sb.ToString());
        }
        return sb.ToString();
    }
}

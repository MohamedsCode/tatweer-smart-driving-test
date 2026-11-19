using System.Collections.Generic;
using System.Linq;
using System.Text;
using Tatweer;
using Tatweer.RoadRules;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// Widens the two-lane collector roads (inner ring + connectors) to three lanes per direction, in place.
// A displacement field pushes everything beyond each widened road's edge outward by W (full up to FlatOut metres
// beyond the old edge, fading to zero by FadeOut). Ground strips (asphalt, kerbs, footways, lawns) are stretched
// per vertex; anything else (buildings, palms, lamps, signals, signs, furniture) moves rigidly by the displacement at
// its centre - including pieces merged into combined meshes, which are found as connected clusters - so nothing
// shears. Structures spanning a road are stretched. Road data, junction radii, crossings, stop lines, solid zones and
// route points are updated to match; stop lines and zebras on widened roads are repainted at full width.
public static partial class WorldBuilder
{
    const float WidenBy = 3f, FlatOut = 6f, FadeOut = 18f;

    class WSeg { public RoadSegment s; public float hw; public Bounds box; }
    static List<WSeg> wsegs;

    static string QaWidenCollectors()
    {
        var log = new StringBuilder();
        var net = Object.FindFirstObjectByType<RoadNetwork>(); var d = net.data;
        wsegs = new List<WSeg>();
        foreach (var s in d.segments)
            if (s.edgeLineOffset - s.medianHalfWidth < 9f)
            {
                var b = new Bounds(s.points[0], Vector3.zero); foreach (var p in s.points) b.Encapsulate(p);
                b.Expand(new Vector3((s.halfWidth + FadeOut + 2) * 2, 400, (s.halfWidth + FadeOut + 2) * 2));
                wsegs.Add(new WSeg { s = s, hw = s.halfWidth, box = b });
            }
        if (wsegs.Count == 0) return "No two-lane roads left to widen.";
        log.AppendLine($"Widening {wsegs.Count} collector segments by {WidenBy} m per side.");

        var sim = Object.FindFirstObjectByType<DrivingSimulator>();
        var skipRoots = new List<Transform>();
        if (sim) skipRoots.Add(sim.transform);
        foreach (var n in new[] { "XR Experience", "Intro" }) { var g = GameObject.Find(n); if (g) skipRoots.Add(g.transform); }
        bool Skipped(Transform t) { foreach (var r in skipRoots) if (t == r || t.IsChildOf(r)) return true; return false; }

        // ---- 1. rigid objects (small, or shared meshes): move the top-most one by D(centre)
        var all = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(t => !Skipped(t)).ToList();
        var meshUse = new Dictionary<Mesh, int>();
        foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None)) if (mf.sharedMesh) { meshUse.TryGetValue(mf.sharedMesh, out int c); meshUse[mf.sharedMesh] = c + 1; }
        var rigid = new HashSet<Transform>();
        var vertexWise = new List<MeshFilter>();
        foreach (var t in all)
        {
            var r = t.GetComponent<Renderer>(); var col = t.GetComponent<Collider>(); var light = t.GetComponent<Light>();
            if (!r && !col && !light && !t.GetComponent<TrafficLightController>()) continue;
            var mf = t.GetComponent<MeshFilter>();
            Bounds bb = r ? r.bounds : col ? col.bounds : new Bounds(t.position, Vector3.one);
            float extent = Mathf.Max(bb.size.x, bb.size.z);
            bool shared = mf && mf.sharedMesh && meshUse[mf.sharedMesh] > 1;
            if (mf && mf.sharedMesh && extent >= 25f && !shared) vertexWise.Add(mf);
            else rigid.Add(t);
        }
        // only the top-most rigid object of each hierarchy moves (children follow)
        var rigidRoots = rigid.Where(t => { for (var p = t.parent; p; p = p.parent) if (rigid.Contains(p)) return false; return true; }).ToList();
        int movedObjects = 0;
        foreach (var t in rigidRoots)
        {
            var r = t.GetComponent<Renderer>(); var col = t.GetComponent<Collider>();
            Vector3 c = r ? r.bounds.center : col ? col.bounds.center : t.position;
            Vector3 dsp = Disp(c);
            if (dsp.sqrMagnitude < 1e-4f) continue;
            Undo.RecordObject(t, "Widen"); t.position += dsp; movedObjects++;
        }

        // ---- 2. large unique meshes: connected clusters, rigid unless they are ground strips / span a road
        int stretched = 0, rigidClusters = 0, meshesEdited = 0;
        foreach (var mf in vertexWise)
        {
            if (mf.name == LaneMarkingsName) continue;
            bool paint = mf.name.Contains("markings") || mf.name.Contains("Markings");
            var mesh = mf.sharedMesh; var tr = mf.transform;
            var v = mesh.vertices; var tris = mesh.triangles;
            var w = new Vector3[v.Length]; for (int i = 0; i < v.Length; i++) w[i] = tr.TransformPoint(v[i]);
            bool any = false; for (int i = 0; i < w.Length && !any; i += 17) foreach (var ws in wsegs) if (ws.box.Contains(w[i])) { any = true; break; }
            if (!any) { var rr = mf.GetComponent<Renderer>(); any = rr && wsegs.Any(ws => ws.box.Intersects(rr.bounds)); }
            if (!any) continue;
            // union-find over shared vertex indices
            var parent = Enumerable.Range(0, v.Length).ToArray();
            int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            for (int i = 0; i < tris.Length; i += 3) { int a = Find(tris[i]), b = Find(tris[i + 1]), c = Find(tris[i + 2]); parent[b] = a; parent[Find(c)] = a; }
            // merge touching clusters (separate boxes of one building) by overlapping bounds
            var cb = new Dictionary<int, Bounds>();
            for (int i = 0; i < v.Length; i++) { int r = Find(i); if (cb.TryGetValue(r, out var bb)) { bb.Encapsulate(w[i]); cb[r] = bb; } else cb[r] = new Bounds(w[i], Vector3.zero); }
            var keys = cb.Keys.ToList();
            var grid = new Dictionary<long, List<int>>();
            long Cell(int x, int z) => ((long)x << 32) ^ (uint)z;
            foreach (var k in keys)
            {
                var bb = cb[k]; bb.Expand(.3f);
                if (Mathf.Max(bb.size.x, bb.size.z) > 40f) continue;          // ground strips etc. are not merged
                for (int gx = Mathf.FloorToInt(bb.min.x / 8); gx <= Mathf.FloorToInt(bb.max.x / 8); gx++)
                    for (int gz = Mathf.FloorToInt(bb.min.z / 8); gz <= Mathf.FloorToInt(bb.max.z / 8); gz++)
                    {
                        long key = Cell(gx, gz);
                        if (!grid.TryGetValue(key, out var lst)) grid[key] = lst = new List<int>();
                        foreach (var o in lst) { var ob = cb[o]; ob.Expand(.3f); if (ob.Intersects(bb)) { int ra = Find(k), rb = Find(o); if (ra != rb) parent[rb] = ra; } }
                        lst.Add(k);
                    }
            }
            var cl = new Dictionary<int, Bounds>();
            for (int i = 0; i < v.Length; i++) { int r = Find(i); if (cl.TryGetValue(r, out var bb)) { bb.Encapsulate(w[i]); cl[r] = bb; } else cl[r] = new Bounds(w[i], Vector3.zero); }
            var clDisp = new Dictionary<int, Vector3>(); var clVertexWise = new HashSet<int>();
            foreach (var kv in cl)
            {
                var bb = kv.Value;
                bool groundStrip = bb.size.y < 1.2f && Mathf.Max(bb.size.x, bb.size.z) > 6f;
                bool big = Mathf.Max(bb.size.x, bb.size.z) > 40f;
                if (!paint && (groundStrip || big || SpansRoad(bb))) { clVertexWise.Add(kv.Key); stretched++; }
                else { clDisp[kv.Key] = Disp(bb.center); rigidClusters++; }
            }
            bool changed = false;
            for (int i = 0; i < v.Length; i++)
            {
                int r = Find(i);
                Vector3 dsp = clVertexWise.Contains(r) ? Disp(w[i]) : clDisp[r];
                if (dsp.sqrMagnitude < 1e-6f) continue;
                v[i] = tr.InverseTransformPoint(w[i] + dsp); changed = true;
            }
            if (!changed) continue;
            mesh.vertices = v; mesh.RecalculateBounds(); EditorUtility.SetDirty(mesh); meshesEdited++;
            var mc = mf.GetComponent<MeshCollider>(); if (mc && mc.sharedMesh == mesh) { mc.sharedMesh = null; mc.sharedMesh = mesh; }
        }
        log.AppendLine($"Moved {movedObjects} rigid objects; edited {meshesEdited} combined meshes ({rigidClusters} rigid clusters, {stretched} stretched strips).");

        // ---- 3. data
        foreach (var ap in d.approaches) { var np = ap.stopPoint + Disp(ap.stopPoint); ap.stopPoint = np; if (Project(d.segments[ap.segment], np, out float al, out _)) ap.stopAlong = al; }
        foreach (var cr in d.crossings) { var nc = cr.center + Disp(cr.center); cr.center = nc; if (Project(d.segments[cr.segment], nc, out float al, out _)) cr.along = al; }
        var widenedNodes = new HashSet<int>();
        foreach (var ws in wsegs)
        {
            var s = ws.s;
            s.halfWidth += WidenBy; s.edgeLineOffset += WidenBy; s.lanesPerDirection = 3; s.laneDividerOffset = s.LaneBoundary(2);
            widenedNodes.Add(s.nodeA); widenedNodes.Add(s.nodeB);
        }
        foreach (var n in widenedNodes) d.nodes[n].junctionRadius += WidenBy;
        for (int ai = 0; ai < d.approaches.Length; ai++)
        {
            var ap = d.approaches[ai]; var s = d.segments[ap.segment];
            if (wsegs.Any(x => x.s == s)) ap.carriageWidth = s.halfWidth - .45f;
            if (ap.node < 0) continue;
            float fromNode = ap.node == s.nodeA ? ap.stopAlong : s.length - ap.stopAlong;
            if (ap.node == s.nodeA) s.solidZoneFromA = fromNode + 15f; else s.solidZoneFromB = fromNode + 15f;
        }
        foreach (var cr in d.crossings) if (wsegs.Any(x => x.s == d.segments[cr.segment])) cr.halfLength += WidenBy;
        foreach (var co in Object.FindObjectsByType<IntersectionSignalCoordinator>(FindObjectsSortMode.None))
            if (co.approaches != null && co.approaches.Length > 0) co.crossingLength = co.approaches.Max(a => d.segments[d.approaches[a].segment].halfWidth) * 2;
        EditorUtility.SetDirty(d);
        var im = Object.FindFirstObjectByType<InstructionManager>();
        if (im && im.route)
        {
            foreach (var st in im.route.steps) { st.destination += Disp(st.destination); st.resumePosition += Disp(st.resumePosition); }
            EditorUtility.SetDirty(im.route);
        }

        // ---- 4. stop lines + zebras at full width on widened roads (old ones stripped)
        var rulesRoot = GameObject.Find(RulesRootName).transform;
        var marks = rulesRoot.Find("Road markings").GetComponent<MeshFilter>();
        var wideSegIdx = new HashSet<int>(Enumerable.Range(0, d.segments.Length).Where(i => wsegs.Any(x => x.s == d.segments[i])));
        int stripped = StripTriangles(marks, (c, col, maxEdge) =>
        {
            if (col.r < 200 || col.b < 190) return false;
            foreach (var cr in d.crossings)
                if (wideSegIdx.Contains(cr.segment) && Mathf.Abs(Vector3.Dot(c - cr.center, cr.roadDir)) < cr.width * .5f + .6f && Mathf.Abs(Vector3.Dot(c - cr.center, cr.acrossDir)) < cr.halfLength + 2f) return true;
            foreach (var ap in d.approaches)
                if (wideSegIdx.Contains(ap.segment) && Mathf.Abs(Vector3.Dot(c - ap.stopPoint, ap.travelDir) - .225f) < .9f && Vector3.Dot(c - ap.stopPoint, ap.rightDir) > -.5f && Vector3.Dot(c - ap.stopPoint, ap.rightDir) < ap.carriageWidth + .5f) return true;
            return false;
        });
        var mbW = new MB();
        foreach (var cr in d.crossings) if (wideSegIdx.Contains(cr.segment)) Zebra(mbW, cr);
        foreach (var ap in d.approaches)
            if (wideSegIdx.Contains(ap.segment))
                FlatStrip(mbW, ap.stopPoint + ap.rightDir * (ap.carriageWidth * .5f) - ap.travelDir * .225f, ap.travelDir, ap.rightDir, .225f, ap.carriageWidth * .5f, MarkWhite);
        var oldW = rulesRoot.Find("Widened road markings"); if (oldW) Object.DestroyImmediate(oldW.gameObject);
        var wm = new Mesh { name = "Widened road markings" };
        wm.SetVertices(mbW.V); wm.SetNormals(mbW.N); wm.SetColors(mbW.C); wm.SetTriangles(mbW.T, 0); wm.RecalculateBounds();
        AssetDatabase.DeleteAsset("Assets/Driving/RoadRules/Meshes/WidenedMarkings.asset"); AssetDatabase.CreateAsset(wm, "Assets/Driving/RoadRules/Meshes/WidenedMarkings.asset");
        var wgo = new GameObject("Widened road markings"); wgo.transform.SetParent(rulesRoot, false);
        wgo.AddComponent<MeshFilter>().sharedMesh = wm; var wr = wgo.AddComponent<MeshRenderer>(); wr.sharedMaterial = marks.GetComponent<MeshRenderer>().sharedMaterial; wr.shadowCastingMode = ShadowCastingMode.Off; wgo.isStatic = true;
        log.AppendLine($"Repainted {d.crossings.Count(c => wideSegIdx.Contains(c.segment))} crossings and {d.approaches.Count(a => wideSegIdx.Contains(a.segment))} stop lines at full width ({stripped} old triangles removed).");

        AssetDatabase.SaveAssets(); SaveSceneNow();
        return log.ToString();
    }

    // Outward displacement at a world point (sum over crossing roads, max over collinear continuations).
    static Vector3 Disp(Vector3 p)
    {
        var parts = new List<Vector3>();
        foreach (var ws in wsegs)
        {
            if (!ws.box.Contains(p)) continue;
            if (!Project(ws.s, p, out float along, out float lat)) continue;
            float a = Mathf.Abs(lat), over = a - ws.hw;
            if (over < -.6f || over > FadeOut) continue;
            float f = over <= FlatOut ? 1f : 1f - (over - FlatOut) / (FadeOut - FlatOut);
            Vector3 c = SegPoint(ws.s, along, out var tan); Vector3 right = Vector3.Cross(Vector3.up, tan).normalized;
            parts.Add(right * Mathf.Sign(lat) * WidenBy * f);
        }
        Vector3 sum = Vector3.zero; var used = new bool[parts.Count];
        for (int i = 0; i < parts.Count; i++)
        {
            if (used[i]) continue; Vector3 best = parts[i];
            for (int j = i + 1; j < parts.Count; j++)
                if (!used[j] && parts[i].sqrMagnitude > 0 && parts[j].sqrMagnitude > 0 && Vector3.Dot(parts[i].normalized, parts[j].normalized) > .7f) { used[j] = true; if (parts[j].sqrMagnitude > best.sqrMagnitude) best = parts[j]; }
            sum += best;
        }
        sum.y = 0; return sum;
    }

    // A cluster that reaches both sides of a widened road (e.g. a gateway) is stretched rather than moved.
    static bool SpansRoad(Bounds b)
    {
        foreach (var ws in wsegs)
        {
            if (!ws.box.Intersects(b)) continue;
            bool neg = false, pos = false;
            foreach (var corner in new[] { new Vector3(b.min.x, 0, b.min.z), new Vector3(b.max.x, 0, b.min.z), new Vector3(b.min.x, 0, b.max.z), new Vector3(b.max.x, 0, b.max.z) })
                if (Project(ws.s, corner, out _, out float lat)) { if (lat < -(ws.hw - 1)) neg = true; if (lat > ws.hw - 1) pos = true; }
            if (neg && pos) return true;
        }
        return false;
    }

    // Follow-ups after widening: gameplay-only sign anchors (no renderer) moved to the kerb, and junction zebras whose
    // ends now fall on a crossing carriageway (oblique T-junctions) moved further out with their stop line and sign.
    static string QaWidenFixups()
    {
        var log = new StringBuilder();
        var net = Object.FindFirstObjectByType<RoadNetwork>(); var d = net.data;
        int signs = 0;
        foreach (var sl in Object.FindObjectsByType<SpeedLimitSign>(FindObjectsSortMode.None))
            for (int si = 0; si < d.segments.Length; si++)
                if (Project(d.segments[si], sl.transform.position, out float al, out float lat) && Mathf.Abs(lat) < d.segments[si].halfWidth + .3f)
                {
                    SegPoint(d.segments[si], al, out var tan); Vector3 right = Vector3.Cross(Vector3.up, tan).normalized;
                    float target = d.segments[si].halfWidth + 1.6f;
                    Undo.RecordObject(sl.transform, "Sign"); sl.transform.position += right * Mathf.Sign(lat) * (target - Mathf.Abs(lat)); signs++; break;
                }
        log.AppendLine($"Speed-limit sign anchors moved to the kerb: {signs}.");

        var rulesRoot = GameObject.Find(RulesRootName).transform;
        var wideMarks = rulesRoot.Find("Widened road markings").GetComponent<MeshFilter>();
        var furniture = rulesRoot.Find("Signal poles and sign plates").GetComponent<MeshFilter>();
        int movedCr = 0;
        for (int ci = 0; ci < d.crossings.Length; ci++)
        {
            var cr = d.crossings[ci]; if (cr.node < 0) continue;
            var s = d.segments[cr.segment];
            bool EndsClear(Vector3 c) { foreach (float sg in new[] { -1f, 1f }) if (OnAnyAsphaltData(d, cr.segment, c + cr.acrossDir * sg * (cr.halfLength + 1.2f))) return false; return true; }
            if (EndsClear(cr.center)) continue;
            float dirAway = cr.node == s.nodeA ? 1f : -1f;          // along-segment direction away from the node
            float shift = 0; Vector3 c2 = cr.center;
            while (shift < 8f && !EndsClear(c2)) { shift += .5f; c2 = SegPoint(s, cr.along + dirAway * shift, out _); }
            Vector3 delta = c2 - cr.center; delta.y = 0;
            Vector3 oldCenter = cr.center;
            // strip old zebra from the widened-markings mesh, move data, repaint later
            StripTriangles(wideMarks, (c, col, me) => Mathf.Abs(Vector3.Dot(c - oldCenter, cr.roadDir)) < cr.width * .5f + .3f && Mathf.Abs(Vector3.Dot(c - oldCenter, cr.acrossDir)) < cr.halfLength + 1f);
            cr.center = c2; cr.along += dirAway * shift;
            // the stop line of the inbound approach on this arm moves by the same amount, with its sign
            foreach (var ap in d.approaches)
                if (ap.segment == cr.segment && ap.node == cr.node)
                {
                    Vector3 oldStop = ap.stopPoint;
                    StripTriangles(wideMarks, (c, col, me) => Mathf.Abs(Vector3.Dot(c - oldStop, ap.travelDir) - .225f) < .9f && Vector3.Dot(c - oldStop, ap.rightDir) > -.5f && Vector3.Dot(c - oldStop, ap.rightDir) < ap.carriageWidth + .5f);
                    ap.stopPoint += delta; ap.stopAlong += dirAway * shift;
                    float fromNode = ap.node == s.nodeA ? ap.stopAlong : s.length - ap.stopAlong;
                    if (ap.node == s.nodeA) s.solidZoneFromA = fromNode + 15f; else s.solidZoneFromB = fromNode + 15f;
                    Vector3 signAt = oldStop + ap.rightDir * (ap.carriageWidth + 1.65f);
                    var fm = furniture.sharedMesh; var fv = fm.vertices; var ft = furniture.transform;
                    for (int k = 0; k < fv.Length; k++) { var w = ft.TransformPoint(fv[k]); if (new Vector2(w.x - signAt.x, w.z - signAt.z).magnitude < 1.4f) fv[k] = ft.InverseTransformPoint(w + delta); }
                    fm.vertices = fv; fm.RecalculateBounds(); EditorUtility.SetDirty(fm);
                    var b = new MB();
                    FlatStrip(b, ap.stopPoint + ap.rightDir * (ap.carriageWidth * .5f) - ap.travelDir * .225f, ap.travelDir, ap.rightDir, .225f, ap.carriageWidth * .5f, MarkWhite);
                    AppendMesh(wideMarks, b);
                }
            var z = new MB(); Zebra(z, cr); AppendMesh(wideMarks, z);
            movedCr++;
            log.AppendLine($"  crossing {ci} on {s.name} moved {shift:0.0} m further from junction {cr.node}");
        }
        EditorUtility.SetDirty(d); AssetDatabase.SaveAssets(); SaveSceneNow();
        log.Insert(0, $"Junction crossings moved clear of crossing carriageways: {movedCr}." + System.Environment.NewLine);
        return log.ToString();
    }

    static bool OnAnyAsphaltData(RoadNetworkData d, int ownSeg, Vector3 p)
    {
        for (int i = 0; i < d.segments.Length; i++)
            if (i != ownSeg && Project(d.segments[i], p, out _, out float lat) && Mathf.Abs(lat) < d.segments[i].halfWidth + .6f) return true;
        return false;
    }

    static void AppendMesh(MeshFilter mf, MB b)
    {
        var m = mf.sharedMesh; var tr = mf.transform;
        var v = new List<Vector3>(m.vertices); var n = new List<Vector3>(m.normals); var c = new List<Color32>(m.colors32); var t = new List<int>(m.triangles);
        int o = v.Count;
        for (int i = 0; i < b.V.Count; i++) { v.Add(tr.InverseTransformPoint(b.V[i])); n.Add(b.N[i]); c.Add(b.C[i]); }
        foreach (var k in b.T) t.Add(o + k);
        m.indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        m.SetVertices(v); m.SetNormals(n); m.SetColors(c); m.SetTriangles(t, 0); m.RecalculateBounds(); EditorUtility.SetDirty(m);
    }

    // Re-centres every crossing on its road's centreline (directions re-derived) and repaints any zebra or stop line
    // that moved, removing the stale copies from both marking meshes.
    static string QaCrossingRecenter()
    {
        var d = Object.FindFirstObjectByType<RoadNetwork>().data;
        var rulesRoot = GameObject.Find(RulesRootName).transform;
        var marks = rulesRoot.Find("Road markings").GetComponent<MeshFilter>();
        var wide = rulesRoot.Find("Widened road markings").GetComponent<MeshFilter>();
        int recentred = 0, repainted = 0;
        var touchedApproaches = new HashSet<int>();
        for (int ci = 0; ci < d.crossings.Length; ci++)
        {
            var cr = d.crossings[ci]; var s = d.segments[cr.segment];
            Vector3 c = SegPoint(s, cr.along, out var tan); c.y = cr.center.y; tan.y = 0; tan.Normalize();
            bool moved = (c - cr.center).magnitude > .15f || Vector3.Angle(tan, cr.roadDir) > 3f;
            bool doubled = ci == 11 || ci == 21;
            if (!moved && !doubled) continue;
            Vector3 oc = cr.center; Vector3 ord = cr.roadDir, oad = cr.acrossDir; float hl = cr.halfLength, wdt = cr.width;
            bool Old(Vector3 p, Color32 col) => col.r > 200 && col.b > 190 && Mathf.Abs(Vector3.Dot(p - oc, ord)) < wdt * .5f + 1.2f && Mathf.Abs(Vector3.Dot(p - oc, oad)) < hl + 2f;
            StripTriangles(marks, (p, col, me) => Old(p, col)); StripTriangles(wide, (p, col, me) => Old(p, col));
            cr.center = c; cr.roadDir = tan; cr.acrossDir = Vector3.Cross(Vector3.up, tan);
            var z = new MB(); Zebra(z, cr); AppendMesh(wide, z);
            if (moved) recentred++; repainted++;
            for (int ai = 0; ai < d.approaches.Length; ai++) if (d.approaches[ai].segment == cr.segment && d.approaches[ai].node == cr.node && cr.node >= 0) touchedApproaches.Add(ai);
        }
        foreach (int ai in touchedApproaches)
        {
            var ap = d.approaches[ai];
            Vector3 sp = ap.stopPoint;
            System.Func<Vector3, Color32, float, bool> stale = (p, col, me) => col.r > 200 && col.b > 190 && Mathf.Abs(Vector3.Dot(p - sp, ap.travelDir)) < 1.3f && Vector3.Dot(p - sp, ap.rightDir) > -.5f && Vector3.Dot(p - sp, ap.rightDir) < ap.carriageWidth + .5f && me > 2f;
            StripTriangles(marks, stale); StripTriangles(wide, stale);
            var b = new MB();
            FlatStrip(b, ap.stopPoint + ap.rightDir * (ap.carriageWidth * .5f) - ap.travelDir * .225f, ap.travelDir, ap.rightDir, .225f, ap.carriageWidth * .5f, MarkWhite);
            AppendMesh(wide, b);
        }
        EditorUtility.SetDirty(d); AssetDatabase.SaveAssets(); SaveSceneNow();
        return $"Crossings re-centred: {recentred}; zebras repainted: {repainted}; stop lines repainted: {touchedApproaches.Count}.";
    }
}

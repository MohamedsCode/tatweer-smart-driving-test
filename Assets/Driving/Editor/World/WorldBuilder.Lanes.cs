using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Tatweer;
using Tatweer.RoadRules;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// Lane configuration and complete lane markings (UAE practice, right-hand traffic).
//  - Arterials / boulevards (10 m carriageway per direction): 3 lanes of ~3.2 m. Collectors (6.5 m): 2 lanes of 3.25 m.
//  - White solid edge line on the kerb side, yellow solid line along the median edge.
//  - Broken white lane dividers (3 m paint / 6 m gap), solid for the last 15 m before a controlled stop line.
//  - Turn arrows in every inbound lane: left turns from the median-side lane, right turns from the kerb lane.
// Replaces the legacy lane dashes / edge lines (city build) and the single-divider approach paint (road-rules build).
// Stop lines, zebras, centre lines, signals and crossings are left untouched.
public static partial class WorldBuilder
{
    const string LaneMarkingsName = "Lane markings";
    const string LaneMeshPath = "Assets/Driving/RoadRules/Meshes/LaneMarkings.asset";

    static string QaLaneMarkings()
    {
        var log = new StringBuilder();
        var net = Object.FindFirstObjectByType<RoadNetwork>();
        if (!net || !net.data) return "RoadNetwork not found.";
        var d = net.data;
        var rulesRoot = GameObject.Find(RulesRootName);
        if (!rulesRoot) return "Road rules root not found.";

        // ---- 1. lane configuration
        int three = 0, two = 0;
        foreach (var s in d.segments)
        {
            float carriage = s.edgeLineOffset - s.medianHalfWidth;
            s.lanesPerDirection = carriage >= 9f ? 3 : 2;
            if (s.lanesPerDirection == 3) three++; else two++;
            s.laneDividerOffset = s.LaneBoundary(s.Lanes - 1);
        }
        EditorUtility.SetDirty(d);
        log.AppendLine($"Lanes: {three} segments with 3 lanes per direction (lane width {d.segments.First(s => s.Lanes == 3).LaneWidth:0.00} m), {two} with 2 lanes ({d.segments.First(s => s.Lanes == 2).LaneWidth:0.00} m).");

        // ---- 2. remove legacy paint
        var city = GameObject.Find("ABU DHABI / curated city");
        int legacy = 0;
        if (city)
            foreach (var mf in city.GetComponentsInChildren<MeshFilter>(true).Where(f => f.name.StartsWith("Road detail combined") && (f.name.Contains("LaneWhite") || f.name.Contains("Champagne"))))
                legacy += StripTriangles(mf, (c, col, maxEdge) => c.y < .16f && OnCarriageway(d, c, out _, out _, out _, -.05f));
        int approachPaint = 0;
        var oldMarkings = rulesRoot.transform.Find("Road markings");
        if (oldMarkings)
            approachPaint = StripTriangles(oldMarkings.GetComponent<MeshFilter>(), (c, col, maxEdge) =>
            {
                if (maxEdge > 3.6f || col.r < 200 || col.b < 190) return false;         // white, small (dividers, arrows)
                foreach (var ap in d.approaches)
                {
                    if (ap.node < 0) continue;
                    var s = d.segments[ap.segment];
                    if (!Project(s, c, out float along, out float lat)) continue;
                    float up = ap.travelAToB ? ap.stopAlong - along : along - ap.stopAlong;        // metres upstream of the stop line
                    float side = ap.travelAToB ? lat : -lat;                                     // to the right of travel
                    if (up > .3f && up < 16f && side > s.medianHalfWidth - .2f && side < s.edgeLineOffset - .1f) return true;
                }
                return false;
            });
        log.AppendLine($"Removed legacy paint: {legacy} triangles of old dashes / edge lines, {approachPaint} triangles of single-divider approach lines and arrows.");

        // ---- 3. new markings
        var b = new MB();
        int dashes = 0, solidM = 0, arrowsN = 0;
        Color white = MarkWhite, yellow = MarkYellow;
        for (int si = 0; si < d.segments.Length; si++)
        {
            var s = d.segments[si];
            foreach (bool aToB in new[] { true, false })
            {
                // usable range for this direction: from the junction mouth / stop line at each end
                float start = EndClear(d, s, si, aToB, true), end = s.length - EndClear(d, s, si, aToB, false);
                if (end - start < 4) continue;
                float solidFromEnd = aToB ? s.solidZoneFromB : s.solidZoneFromA;      // solid zone before the stop line ahead
                for (float x = start; x < end; x += 1f)
                {
                    float x1 = Mathf.Min(x + 1f, end);
                    if (InCrossing(d, si, aToB ? (x + x1) * .5f : s.length - (x + x1) * .5f)) continue;
                    // edge line (kerb side) and yellow line along the median edge (raised or painted median)
                    if (Clear(d, si, s, aToB, x, x1, s.edgeLineOffset)) Strip(b, s, aToB, x, x1, s.edgeLineOffset, .075f, white);
                    if (Clear(d, si, s, aToB, x, x1, s.medianHalfWidth + .18f, true)) Strip(b, s, aToB, x, x1, s.medianHalfWidth + .18f, .07f, yellow);
                    // lane dividers
                    bool solid = solidFromEnd > 0 && s.length - x1 < solidFromEnd;
                    for (int k = 1; k < s.Lanes; k++)
                    {
                        if (!Clear(d, si, s, aToB, x, x1, s.LaneBoundary(k))) continue;
                        if (solid) { Strip(b, s, aToB, x, x1, s.LaneBoundary(k), .065f, white); solidM++; }
                        else if (Mathf.Repeat(x - start, 9f) < 3f) { Strip(b, s, aToB, x, x1, s.LaneBoundary(k), .065f, white); dashes++; }
                    }
                }
            }
        }
        // turn arrows per inbound lane at signalised / stop-controlled junction approaches
        foreach (var ap in d.approaches)
        {
            if (ap.node < 0) continue;
            var s = d.segments[ap.segment];
            var mv = (ap.movements ?? "").Split(',');
            bool L = mv.Contains("L"), S = mv.Contains("S"), R = mv.Contains("R");
            float along = ap.travelAToB ? ap.stopAlong - 7f : ap.stopAlong + 7f;
            Vector3 c = SegPoint(s, along, out var tan);
            Vector3 dir = ap.travelAToB ? tan : -tan; dir.y = 0; dir.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, dir);
            for (int i = 0; i < s.Lanes; i++)
            {
                LaneMoves(i, s.Lanes, L, S, R, out bool l, out bool st, out bool r);
                LaneArrow(b, c + right * s.LaneCentre(i), dir, l, st, r);
                arrowsN++;
            }
        }
        var oldLane = rulesRoot.transform.Find(LaneMarkingsName);
        if (oldLane) Object.DestroyImmediate(oldLane.gameObject);
        var mesh = new Mesh { name = LaneMarkingsName, indexFormat = b.V.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        mesh.SetVertices(b.V); mesh.SetNormals(b.N); mesh.SetColors(b.C); mesh.SetTriangles(b.T, 0); mesh.RecalculateBounds();
        AssetDatabase.DeleteAsset(LaneMeshPath);
        AssetDatabase.CreateAsset(mesh, LaneMeshPath);
        var go = new GameObject(LaneMarkingsName); go.transform.SetParent(rulesRoot.transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = oldMarkings ? oldMarkings.GetComponent<MeshRenderer>().sharedMaterial : AssetDatabase.LoadAssetAtPath<Material>(Folder + "/WB_RoadFurniture.mat");
        mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = true;
        go.isStatic = true;
        log.AppendLine($"New markings: {dashes} m of broken dividers, {solidM} m of solid approach dividers, {arrowsN} lane arrows; {b.V.Count} vertices.");

        // ---- 4. keep the player's start pose in the middle of a lane
        var sim = Object.FindFirstObjectByType<DrivingSimulator>();
        if (sim && sim.vehicle)
        {
            var p = sim.vehicle.position;
            int bestSeg = -1; float bestAlong = 0, bestLat = 0, bestAbs = float.MaxValue;
            for (int si = 0; si < d.segments.Length; si++)
                if (Project(d.segments[si], p, out float al, out float lt) && Mathf.Abs(lt) < bestAbs && Mathf.Abs(lt) < d.segments[si].halfWidth) { bestAbs = Mathf.Abs(lt); bestSeg = si; bestAlong = al; bestLat = lt; }
            if (bestSeg >= 0)
            {
                var s = d.segments[bestSeg];
                float side = Mathf.Sign(bestLat);
                float target = s.LaneCentre(s.LaneIndex(Mathf.Abs(bestLat)));
                Vector3 c = SegPoint(s, bestAlong, out var tan);
                Vector3 newPos = c + Vector3.Cross(Vector3.up, tan) * side * target; newPos.y = p.y;
                Undo.RecordObject(sim.vehicle.transform, "Lane start");
                sim.vehicle.transform.position = newPos;
                log.AppendLine($"Start pose moved from lateral {Mathf.Abs(bestLat):0.00} m to lane centre {target:0.00} m on {s.name}.");
            }
        }
        // ---- 5. instruction resume poses (used for restarts / recovery) also go to lane centres
        var im = Object.FindFirstObjectByType<InstructionManager>();
        if (im && im.route)
        {
            int moved = 0;
            foreach (var step in im.route.steps)
                if (SnapToLane(d, step.resumePosition, out var snapped) && (snapped - step.resumePosition).sqrMagnitude > .01f) { step.resumePosition = snapped; moved++; }
            EditorUtility.SetDirty(im.route);
            log.AppendLine($"Instruction resume poses snapped to lane centres: {moved} of {im.route.steps.Length}.");
        }
        AssetDatabase.SaveAssets();
        SaveSceneNow();
        return log.ToString();
    }

    // Nearest lane centre on the same side of the road (keeps the height).
    static bool SnapToLane(RoadNetworkData d, Vector3 p, out Vector3 snapped)
    {
        snapped = p; int best = -1; float bestAbs = float.MaxValue, bestAlong = 0, bestLat = 0;
        for (int si = 0; si < d.segments.Length; si++)
            if (Project(d.segments[si], p, out float al, out float lt) && Mathf.Abs(lt) < d.segments[si].halfWidth && Mathf.Abs(lt) < bestAbs) { bestAbs = Mathf.Abs(lt); best = si; bestAlong = al; bestLat = lt; }
        if (best < 0) return false;
        var s = d.segments[best];
        float target = s.LaneCentre(s.LaneIndex(Mathf.Abs(bestLat)));
        Vector3 c = SegPoint(s, bestAlong, out var tan);
        snapped = c + Vector3.Cross(Vector3.up, tan).normalized * Mathf.Sign(bestLat) * target; snapped.y = p.y;
        return true;
    }

    // Lane movement assignment (right-hand traffic): left turns from the median-side lane, right turns from the kerb lane.
    static void LaneMoves(int i, int lanes, bool L, bool S, bool R, out bool l, out bool s, out bool r)
    {
        l = s = r = false;
        if (lanes == 1) { l = L; s = S; r = R; }
        else if (i == 0)                       // median-side lane
        {
            l = L;
            s = lanes == 2 ? S && (L || !R) : S && !L;
            if (!l && !s) r = R;
        }
        else if (i == lanes - 1)               // kerb lane
        {
            r = R;
            s = lanes == 2 ? S && (R || !L) : S && !R;
            if (!r && !s) l = L;
        }
        else { s = S; if (!S) { l = L; r = R && !L; } }   // middle lane: straight on
        if (!l && !s && !r) s = true;
    }

    // Distance kept clear at a segment end for one direction: up to the stop line (inbound) or the far side of the
    // junction mouth / crosswalk (outbound).
    static float EndClear(RoadNetworkData d, RoadSegment s, int si, bool aToB, bool atStartOfTravel)
    {
        int node = atStartOfTravel == aToB ? s.nodeA : s.nodeB;      // which end of the segment we are measuring
        bool endIsA = node == s.nodeA;
        float clear = .5f;          // bends / through roads: paint continues; crossing carriageways are skipped by Clear()
        // inbound end with a stop line: stop exactly there
        if (!atStartOfTravel)
            foreach (var ap in d.approaches)
                if (ap.segment == si && ap.node == node && ap.travelAToB == aToB)
                    return (endIsA ? ap.stopAlong : s.length - ap.stopAlong) + .3f;
        // keep off any crosswalk at this end
        foreach (var cr in d.crossings)
            if (cr.segment == si && cr.node == node)
            {
                float far = (endIsA ? cr.along : s.length - cr.along) + cr.width * .5f + .5f;
                clear = Mathf.Max(clear, far);
            }
        return clear;
    }

    // Any crossing (junction or mid-block) on this segment interrupts lane paint.
    static bool InCrossing(RoadNetworkData d, int si, float segAlong)
    {
        foreach (var cr in d.crossings)
            if (cr.segment == si && Mathf.Abs(segAlong - cr.along) < cr.width * .5f + .4f) return true;
        return false;
    }

    // False where the paint would lie on another road's carriageway (junction boxes, side-road mouths).
    static bool Clear(RoadNetworkData d, int si, RoadSegment s, bool aToB, float x0, float x1, float lateral, bool centreLine = false)
    {
        float xm = (x0 + x1) * .5f, a = aToB ? xm : s.length - xm;
        Vector3 c = SegPoint(s, a, out var tan); Vector3 dir = aToB ? tan : -tan;
        Vector3 p = c + Vector3.Cross(Vector3.up, dir).normalized * lateral;
        bool nearJunction = false;
        for (int n = 0; n < d.nodes.Length; n++)
        {
            if ((d.nodes[n].position - p).sqrMagnitude > 45f * 45f) continue;
            int degree = 0; foreach (var o in d.segments) if (o.nodeA == n || o.nodeB == n) degree++;
            if (degree < 3) continue;
            nearJunction = true;
            // centre lines open across the whole junction mouth (turning traffic crosses them)
            if (centreLine)
            {
                float side = 0;
                foreach (var o in d.segments)
                {
                    if (o == s || (o.nodeA != n && o.nodeB != n)) continue;
                    if (EndTangent(o, n) is Vector3 to && EndTangent(s, n) is Vector3 ts && Vector3.Dot(to, ts) < -.8f) continue;
                    side = Mathf.Max(side, o.halfWidth);
                }
                Vector3 q = p - d.nodes[n].position; q.y = 0;
                if (side > 0 && q.magnitude < side + 2.5f) return false;
            }
        }
        if (!nearJunction) return true;
        for (int i = 0; i < d.segments.Length; i++)
        {
            if (i == si) continue;
            var o = d.segments[i];
            if (o.nodeA != s.nodeA && o.nodeA != s.nodeB && o.nodeB != s.nodeA && o.nodeB != s.nodeB) continue;   // only roads meeting this one
            int shared = o.nodeA == s.nodeA || o.nodeB == s.nodeA ? s.nodeA : s.nodeB;
            if (EndTangent(o, shared) is Vector3 to && EndTangent(s, shared) is Vector3 ts && Vector3.Dot(to, ts) < -.8f) continue;   // straight continuation of this road
            if (Project(o, p, out _, out float lat) && Mathf.Abs(lat) < o.halfWidth + .3f) return false;
        }
        return true;
    }

    // Unit direction pointing away from 'node' at that end of the segment.
    static Vector3? EndTangent(RoadSegment s, int node)
    {
        if (s.points.Length < 2) return null;
        Vector3 t = s.nodeA == node ? s.points[Mathf.Min(3, s.points.Length - 1)] - s.points[0] : s.points[Mathf.Max(0, s.points.Length - 4)] - s.points[s.points.Length - 1];
        t.y = 0; return t.normalized;
    }

    // Strip of paint between distances x0..x1 measured along the direction of travel, at a lateral offset to the
    // right of travel. Mid-block crossings on the segment interrupt the paint.
    static void Strip(MB b, RoadSegment s, bool aToB, float x0, float x1, float lateral, float halfW, Color col)
    {
        float a0 = aToB ? x0 : s.length - x0, a1 = aToB ? x1 : s.length - x1;
        Vector3 p0 = SegPoint(s, a0, out var t0), p1 = SegPoint(s, a1, out var t1);
        Vector3 d0 = aToB ? t0 : -t0, d1 = aToB ? t1 : -t1;
        Vector3 r0 = Vector3.Cross(Vector3.up, d0).normalized, r1 = Vector3.Cross(Vector3.up, d1).normalized;
        Vector3 c0 = p0 + r0 * lateral, c1 = p1 + r1 * lateral;
        c0.y = c1.y = .08f;
        b.Quad(c0 - r0 * halfW, c1 - r1 * halfW, c1 + r1 * halfW, c0 + r0 * halfW, col, .25f);
    }

    // Nearest point on a segment's centreline: distance along and signed lateral offset (+ = right of A->B).
    static bool Project(RoadSegment s, Vector3 p, out float along, out float lateral)
    {
        along = 0; lateral = 0; float best = float.MaxValue; p.y = 0;
        for (int i = 1; i < s.points.Length; i++)
        {
            Vector3 a = s.points[i - 1], c = s.points[i]; a.y = c.y = 0;
            Vector3 ab = c - a; float len2 = ab.sqrMagnitude; if (len2 < 1e-6f) continue;
            float f = Mathf.Clamp01(Vector3.Dot(p - a, ab) / len2);
            Vector3 q = a + ab * f; float dist = (p - q).sqrMagnitude;
            if (dist < best)
            {
                best = dist; along = s.along[i - 1] + f * Mathf.Sqrt(len2);
                lateral = Vector3.Dot(p - q, Vector3.Cross(Vector3.up, ab.normalized));
            }
        }
        return best < 30f * 30f && along > .5f && along < s.length - .5f;
    }

    static bool OnCarriageway(RoadNetworkData d, Vector3 p, out int seg, out float along, out float lat, float margin)
    {
        seg = -1; along = 0; lat = 0;
        for (int i = 0; i < d.segments.Length; i++)
            if (Project(d.segments[i], p, out along, out lat) && Mathf.Abs(lat) < d.segments[i].halfWidth + margin) { seg = i; return true; }
        return false;
    }

    // Removes triangles matching the predicate (centroid, vertex colour, longest edge). Returns the number removed.
    static int StripTriangles(MeshFilter mf, System.Func<Vector3, Color32, float, bool> remove)
    {
        if (!mf || !mf.sharedMesh) return 0;
        var mesh = mf.sharedMesh;
        var v = mesh.vertices; var t = mesh.triangles; var cols = mesh.colors32;
        var tr = mf.transform; var keep = new List<int>(t.Length); int removed = 0;
        for (int i = 0; i < t.Length; i += 3)
        {
            Vector3 a = tr.TransformPoint(v[t[i]]), b = tr.TransformPoint(v[t[i + 1]]), c = tr.TransformPoint(v[t[i + 2]]);
            float maxEdge = Mathf.Max(Vector3.Distance(a, b), Vector3.Distance(b, c), Vector3.Distance(c, a));
            Color32 col = cols.Length == v.Length ? cols[t[i]] : new Color32(255, 255, 255, 255);
            if (remove((a + b + c) / 3, col, maxEdge)) removed++;
            else { keep.Add(t[i]); keep.Add(t[i + 1]); keep.Add(t[i + 2]); }
        }
        if (removed == 0) return 0;
        mesh.triangles = keep.ToArray(); mesh.RecalculateBounds();
        EditorUtility.SetDirty(mesh);
        return removed;
    }

    // Review captures for the road layout: top-down junctions plus driver / elevated street views.
    static string QaRoadCapture()
    {
        var net = Object.FindFirstObjectByType<RoadNetwork>(); var d = net.data;
        Directory.CreateDirectory("Artifacts/Roads");
        var sim = Object.FindFirstObjectByType<DrivingSimulator>();
        var shots = new List<(string, Vector3, Vector3, bool, float)>();
        foreach (int n in new[] { 20, 14, 1 })
        {
            if (n >= d.nodes.Length) continue;
            Vector3 c = d.nodes[n].position;
            shots.Add(($"junction-{n}-top", c + Vector3.up * 60, c, true, 34f));
            shots.Add(($"junction-{n}-oblique", c + new Vector3(-30, 22, -38), c, false, 55f));
        }
        if (sim && sim.vehicle)
        {
            Vector3 eye = sim.head ? sim.head.position : sim.vehicle.position + Vector3.up * 1.6f;
            Vector3 fwd = sim.vehicle.transform.forward; fwd.y = 0; fwd.Normalize();
            shots.Add(("driver-start", eye, eye + fwd * 50 - Vector3.up * 2.5f, false, 80f));
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            Vector3 kerbEye = sim.vehicle.position + right * 8.5f + Vector3.up * 1.7f;
            shots.Add(("ground-close", kerbEye, kerbEye + fwd * 12 + right * 2 - Vector3.up * 1.6f, false, 70f));
            shots.Add(("road-close", eye + Vector3.up * .2f, eye + fwd * 9 - Vector3.up * 1.4f, false, 70f));
            shots.Add(("street-elevated", sim.vehicle.position + new Vector3(-14, 9, -18), sim.vehicle.position + sim.vehicle.transform.forward * 60, false, 60f));
        }
        var sb = new StringBuilder();
        foreach (var (name, pos, target, top, size) in shots)
        {
            var go = new GameObject("Road review camera"); var cam = go.AddComponent<Camera>();
            cam.transform.position = pos;
            if (top) cam.transform.rotation = Quaternion.Euler(90, 0, 0); else cam.transform.LookAt(target);
            cam.orthographic = top; cam.orthographicSize = size; cam.fieldOfView = top ? 60 : size;
            cam.farClipPlane = 2500; cam.nearClipPlane = .1f; cam.clearFlags = CameraClearFlags.Skybox;
            var rt = new RenderTexture(1600, 1000, 24) { antiAliasing = 4 };
            cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1600, 1000, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1600, 1000), 0, 0); tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes($"Artifacts/Roads/{name}.png", tex.EncodeToPNG());
            Object.DestroyImmediate(tex); rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(go);
            sb.AppendLine("Artifacts/Roads/" + name + ".png");
        }
        return sb.ToString();
    }
}

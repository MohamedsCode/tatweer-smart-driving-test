using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DesertDrive.RoadRules;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

// Editor validation of every traffic-control object against the road geometry and metadata.
public static partial class WorldBuilder
{
    [MenuItem("Desert Drive/Road Rules/Validate Road Rules")]
    static void MenuRulesValidate() => Debug.Log(RulesValidate());

    static string RulesValidate()
    {
        var data = AssetDatabase.LoadAssetAtPath<RoadNetworkData>(RulesFolder + "/RoadNetwork.asset");
        if (!data) return "RoadNetwork.asset missing - run rules-build first.";
        var sb = new StringBuilder();
        int fails = 0;
        void Check(string name, List<string> problems)
        {
            sb.AppendLine($"| {(problems.Count == 0 ? "PASS" : "FAIL")} | {name} | {(problems.Count == 0 ? "-" : string.Join("<br>", problems.Take(12)) + (problems.Count > 12 ? $"<br>... +{problems.Count - 12} more" : ""))} |");
            if (problems.Count > 0) fails++;
        }
        float OnAnyAsphalt(Vector3 p) => data.segments.Min(s => DistToSegmentAsphalt(s, p));
        sb.AppendLine("# Road-rules validation report\n");
        sb.AppendLine("| Result | Check | Details |\n|---|---|---|");

        // 1. Lane geometry connectivity.
        var probs = new List<string>();
        for (int i = 0; i < data.segments.Length; i++)
        {
            var s = data.segments[i];
            if (Vector3.Distance(s.points[0], data.nodes[s.nodeA].position) > 2) probs.Add($"{s.name} start not at node {s.nodeA}");
            if (Vector3.Distance(s.points[s.points.Length - 1], data.nodes[s.nodeB].position) > 2) probs.Add($"{s.name} end not at node {s.nodeB}");
            if (s.laneDividerOffset <= s.medianHalfWidth || s.edgeLineOffset <= s.laneDividerOffset) probs.Add($"{s.name} lane boundaries out of order");
        }
        var seen = new HashSet<int> { 0 }; var q = new Queue<int>(); q.Enqueue(0);
        while (q.Count > 0) { int n = q.Dequeue(); foreach (int si in data.nodes[n].segments) { var s = data.segments[si]; foreach (int m in new[] { s.nodeA, s.nodeB }) if (seen.Add(m)) q.Enqueue(m); } }
        if (seen.Count != data.nodes.Length) probs.Add($"Only {seen.Count}/{data.nodes.Length} nodes reachable");
        Check("Lane geometry connected (segments meet nodes, all nodes reachable, lane boundaries ordered)", probs);

        // 2. Crossings connect to footways on both sides and are not placed across complex/high-speed roads.
        probs = new List<string>();
        for (int i = 0; i < data.crossings.Length; i++)
        {
            var c = data.crossings[i]; var s = data.segments[c.segment];
            if (s.type == RoadType.PerimeterArterial) probs.Add($"Crossing {i} on the 60 km/h perimeter");
            int footFrom = Mathf.Min(5, s.along.Length - 1), footTo = Mathf.Max(0, s.along.Length - 6);
            bool onFootway = c.along >= s.along[footFrom] && c.along <= s.along[footTo];
            bool padded = c.node >= 0; // junction pads are generated for every junction crossing
            if (!onFootway && !padded) probs.Add($"Crossing {i} ends are not on a footway");
            foreach (float sg in new[] { -1f, 1f })
            {
                Vector3 end = c.center + c.acrossDir * sg * (c.halfLength + 1.2f);
                if (OnAnyAsphalt(end) < .1f) probs.Add($"Crossing {i} end lands on another carriageway");
            }
            if (c.node < 0 && data.nodes.Any(n => n.junctionRadius > 0 && Vector3.Distance(n.position, c.center) < n.junctionRadius + 20)) probs.Add($"Mid-block crossing {i} too close to a junction");
            if (string.IsNullOrEmpty(c.reason)) probs.Add($"Crossing {i} has no documented reason");
        }
        for (int i = 0; i < data.crossings.Length; i++)
            for (int j = i + 1; j < data.crossings.Length; j++)
                if (Vector3.Distance(data.crossings[i].center, data.crossings[j].center) < 6) probs.Add($"Crossings {i} and {j} overlap");
        Check("Pedestrian crossings connect footways, avoid the 60 km/h perimeter and junction interiors, no duplicates", probs);

        // 3. Signals control real approaches and face them.
        probs = new List<string>();
        var coords = Object.FindObjectsByType<IntersectionSignalCoordinator>(FindObjectsSortMode.None);
        foreach (var co in coords)
        {
            if (co.approaches == null || co.approaches.Length == 0) probs.Add($"{co.name}: no approaches");
            foreach (int a in co.approaches) if (data.approaches[a].control != ApproachControl.Signal) probs.Add($"{co.name}: approach {a} is not signal-controlled");
            foreach (int a in co.approaches) if (!co.heads.Any(h => h && h.approach == a)) probs.Add($"{co.name}: approach {a} has no signal head");
        }
        foreach (var h in Object.FindObjectsByType<TrafficLightController>(FindObjectsSortMode.None))
        {
            var ap = data.approaches[h.approach];
            if (Vector3.Dot(h.transform.forward, ap.travelDir) < .9f) probs.Add($"{h.transform.parent.name}/{h.name} does not face approaching traffic");
            if (!coords.Any(c => c.heads.Contains(h))) probs.Add($"{h.name} not driven by any coordinator");
        }
        Check("Traffic lights have controlled approaches, heads per approach, heads face approaching traffic", probs);

        // 4. Stop lines and stop signs.
        probs = new List<string>();
        foreach (var ap in data.approaches)
        {
            var s = data.segments[ap.segment];
            Vector3 mid = ap.stopPoint + ap.rightDir * ap.carriageWidth * .5f;
            if (DistToSegmentAsphalt(s, mid) > -.5f) probs.Add($"Stop line on {s.name} not on its carriageway");
            // Inbound lanes must be on the right of the direction of travel.
            SegPoint(s, ap.stopAlong, out var tan);
            float lateral = Vector3.Dot(mid - SegPoint(s, ap.stopAlong, out _), Vector3.Cross(Vector3.up, tan));
            if (lateral * (ap.travelAToB ? 1 : -1) <= 0) probs.Add($"Stop line on {s.name} is on the opposing carriageway");
            if (Vector3.Dot(ap.travelDir, ap.travelAToB ? tan : -tan) < .95f) probs.Add($"Approach on {s.name} direction inconsistent with segment");
        }
        var stops = Object.FindObjectsByType<StopSignController>(FindObjectsSortMode.None);
        foreach (var st in stops) if (data.approaches[st.approach].control != ApproachControl.Stop) probs.Add($"Stop controller {st.name} bound to a non-stop approach");
        if (stops.Length != data.approaches.Count(a => a.control == ApproachControl.Stop)) probs.Add("Stop approaches and stop controllers do not match one-to-one");
        foreach (var g in data.approaches.GroupBy(a => a.segment + "_" + a.travelAToB + "_" + a.node)) if (g.Count() > 1 && g.First().node >= 0) probs.Add($"Duplicate control on {data.segments[g.First().segment].name}");
        Check("Stop signs/lines: valid stop line on own (right-hand) carriageway, one controller per stop approach, no duplicates", probs);

        // 5. Speed limits: signs match metadata, no conflicting values, face traffic, not on the carriageway.
        probs = new List<string>();
        var signs = Object.FindObjectsByType<SpeedLimitSign>(FindObjectsSortMode.None);
        foreach (var sg in signs)
        {
            var s = data.segments[sg.segment];
            if (sg.speedLimitKmh != s.speedLimitKmh) probs.Add($"{sg.name} shows {sg.speedLimitKmh} but {s.name} is {s.speedLimitKmh}");
            var text = sg.GetComponentsInChildren<TextMesh>().FirstOrDefault();
            if (text && text.text != sg.speedLimitKmh.ToString()) probs.Add($"{sg.name} legend '{text.text}' differs from its value");
            SegPoint(s, 0, out _);
            var loc = NearestAlong(s, sg.transform.position, out var tan);
            Vector3 travel = sg.travelAToB ? tan : -tan;
            if (text && Vector3.Dot(text.transform.forward, travel) < .9f) probs.Add($"{sg.name} on {s.name} not facing approaching traffic");
            if (OnAnyAsphalt(sg.transform.position) < .2f) probs.Add($"{sg.name} stands on a carriageway");
        }
        foreach (var g in signs.GroupBy(x => x.segment + "_" + x.travelAToB)) if (g.Select(x => x.speedLimitKmh).Distinct().Count() > 1) probs.Add($"Conflicting limits on segment {g.Key}");
        foreach (var s in data.segments) foreach (bool dir in new[] { true, false }) if (!signs.Any(x => data.segments[x.segment] == s && x.travelAToB == dir)) probs.Add($"{s.name} ({(dir ? "A->B" : "B->A")}) has no speed sign");
        for (int i = 0; i < signs.Length; i++) for (int j = i + 1; j < signs.Length; j++) if (Vector3.Distance(signs[i].transform.position, signs[j].transform.position) < 2.5f) probs.Add($"Speed signs overlap at {signs[i].transform.position}");
        Check("Speed-limit signs match metadata, face traffic, cover every segment/direction, no conflicts or overlaps", probs);

        // 6. Turn arrows match movements; markings consistent with lane directions.
        probs = new List<string>();
        foreach (var ap in data.approaches.Where(a => a.node >= 0))
        {
            if (string.IsNullOrEmpty(ap.movements)) probs.Add($"Approach on {data.segments[ap.segment].name} has no movements");
            var node = data.nodes[ap.node];
            int degree = node.segments.Length;
            if (ap.movements.Split(',').Length > degree - 1) probs.Add($"Approach on {data.segments[ap.segment].name} lists more movements than exits");
        }
        foreach (var s in data.segments) if (s.solidZoneFromA < 0 || s.solidZoneFromB < 0 || s.solidZoneFromA + s.solidZoneFromB > s.length) probs.Add($"{s.name} solid-line zones invalid");
        Check("Turn arrows/movements consistent with junction exits; solid approach lines valid", probs);

        // 7. Junction controls are logical.
        probs = new List<string>();
        for (int n = 0; n < data.nodes.Length; n++)
        {
            var node = data.nodes[n]; int deg = node.segments.Length;
            if (deg >= 4 && node.control != NodeControl.Signal) probs.Add($"Node {n} (4-way) is not signalised");
            if (deg == 2 && node.control != NodeControl.None) probs.Add($"Node {n} is a plain bend but has a control");
            if (deg == 3 && data.approaches.Count(a => a.node == n && a.control == ApproachControl.Stop) != 1) probs.Add($"T-junction {n} should have exactly one stop-controlled (minor) approach");
        }
        Check("Junction control matches junction type (4-way signals, T minor-arm stop, no controls at plain bends)", probs);

        // 8. Visibility: no new pole within the carriageway or within 1 m of a stop line's lanes.
        probs = new List<string>();
        var root = GameObject.Find(RulesRootName);
        if (root)
            foreach (var t in root.GetComponentsInChildren<Transform>().Where(t => t.GetComponent<TrafficLightController>() || t.GetComponent<PedestrianSignalController>()))
            {
                Vector3 p = t.position; p.y = 0;
                bool overhead = t.position.y > 4.5f;
                if (!overhead && OnAnyAsphalt(p) < .15f && !data.crossings.Any(c => c.hasMedianRefuge && Vector3.Distance(c.center, p) < 6)) probs.Add($"{t.parent.name}/{t.name} stands on a carriageway");
            }
        Check("Signal poles do not stand on carriageways (overhead heads and median refuges excepted)", probs);

        sb.Insert(0, $"Generated {System.DateTime.Now:yyyy-MM-dd HH:mm}. {fails} failing check(s).\n\n");
        sb.AppendLine($"\nCounts: segments {data.segments.Length}, nodes {data.nodes.Length}, approaches {data.approaches.Length}, crossings {data.crossings.Length}, speed signs {signs.Length}, stop controllers {stops.Length}, signal coordinators {coords.Length}.");
        sb.AppendLine("\n## Assumptions\n" + data.assumptions);
        Directory.CreateDirectory(RulesReviewDir);
        File.WriteAllText(RulesReviewDir + "/validation-report.md", sb.ToString());
        return sb.ToString();
    }

    static float NearestAlong(RoadSegment s, Vector3 p, out Vector3 tan)
    {
        float best = float.MaxValue, along = 0; tan = Vector3.forward; p.y = 0;
        for (int i = 1; i < s.points.Length; i++)
        {
            Vector3 a = s.points[i - 1], b = s.points[i], ab = b - a;
            float f = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
            float d = Vector3.Distance(p, a + ab * f);
            if (d < best) { best = d; along = s.along[i - 1] + f * ab.magnitude; tan = ab.normalized; }
        }
        return along;
    }

    static string RulesCapture()
    {
        var data = AssetDatabase.LoadAssetAtPath<RoadNetworkData>(RulesFolder + "/RoadNetwork.asset");
        Directory.CreateDirectory(RulesReviewDir);
        void ApproachShot(string name, Approach ap, float back, float h = 1.95f)
        {
            Vector3 eye = ap.stopPoint + ap.rightDir * ap.carriageWidth * .3f - ap.travelDir * back + Vector3.up * h;
            Shot("../RoadRules/" + name, eye, eye + ap.travelDir * 40 - Vector3.up * 1.2f, 75);
        }
        var sig = data.approaches.First(a => a.node == 20);
        ApproachShot("01-signal-approach-center", sig, 45);
        ApproachShot("02-signal-at-stopline", sig, 6);
        var stop = data.approaches.First(a => a.control == ApproachControl.Stop);
        ApproachShot("03-stop-approach", stop, 30);
        ApproachShot("04-stop-at-line", stop, 5);
        var zebra = data.crossings.First(c => c.type == CrossingType.Zebra && c.node < 0);
        Vector3 ze = zebra.center - zebra.roadDir * 35 + zebra.acrossDir * zebra.halfLength * .6f + Vector3.up * 1.95f;
        Shot("../RoadRules/05-zebra-midblock", ze, zebra.center + Vector3.up * .5f, 70);
        var mid = data.crossings.First(c => c.type == CrossingType.MidblockSignal);
        Vector3 me = mid.center - mid.roadDir * 35 + mid.acrossDir * mid.halfLength * .6f + Vector3.up * 1.95f;
        Shot("../RoadRules/06-midblock-signal", me, mid.center + Vector3.up * 1.5f, 70);
        var n20 = data.nodes[20].position;
        Shot("../RoadRules/07-junction-aerial", n20 + new Vector3(32, 38, -32), n20, 60);
        var tn = data.nodes[data.approaches.First(a => a.control == ApproachControl.Stop).node].position;
        Shot("../RoadRules/08-t-junction-aerial", tn + new Vector3(28, 34, -28), tn, 60);
        var cam = Camera.main;
        Shot("../RoadRules/09-cockpit", cam.transform.position, cam.transform.position + FindDriver().transform.forward * 1 + Vector3.down * .62f, 60);
        return "Captured road-rules views in " + RulesReviewDir;
    }
}

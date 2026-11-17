using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using DesertDrive;
using DesertDrive.RoadRules;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// Builds the functional road-safety layer from the existing road meshes:
// road metadata, signals, stop control, speed zones, lane geometry, pedestrian crossings and pedestrians.
public static partial class WorldBuilder
{
    const string RulesFolder = "Assets/Driving/RoadRules";
    const string RulesRootName = "ROAD RULES / traffic control";
    const string RulesReviewDir = "Artifacts/RoadRules";
    static readonly Color MarkWhite = new Color(.93f, .93f, .9f), MarkYellow = new Color(.95f, .76f, .12f);
    static readonly Color PoleGrey = new Color(.55f, .57f, .58f), HousingBlack = new Color(.06f, .065f, .07f);

    class Arm
    {
        public int seg; public bool atA; public RoadSegment s;
        public float stop, cwNear, cwFar, clear; public bool crosswalk; public ApproachControl control; public int approach = -1;
        public float Along(float d) => atA ? d : s.length - d;
    }

    static RoadNetworkData rulesData;

    static Vector3 SegPoint(RoadSegment s, float along, out Vector3 tan)
    {
        along = Mathf.Clamp(along, 0, s.length);
        int i = 1;
        while (i < s.along.Length - 1 && s.along[i] < along) i++;
        float span = s.along[i] - s.along[i - 1];
        float f = span > 1e-4f ? (along - s.along[i - 1]) / span : 0;
        tan = (s.points[i] - s.points[i - 1]).normalized;
        return Vector3.Lerp(s.points[i - 1], s.points[i], f);
    }

    // Arm frame: outward direction u (away from the node), v = right of u. Inbound traffic uses the -v side.
    static void ArmFrame(Arm a, float d, out Vector3 c, out Vector3 u, out Vector3 v)
    {
        c = SegPoint(a.s, a.Along(d), out var tan);
        u = a.atA ? tan : -tan;
        v = Vector3.Cross(Vector3.up, u);
    }

    static float DistToSegmentAsphalt(RoadSegment s, Vector3 p)
    {
        float best = float.MaxValue; p.y = 0;
        for (int i = 1; i < s.points.Length; i++)
        {
            Vector3 a = s.points[i - 1], b = s.points[i], ab = b - a;
            float f = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
            best = Mathf.Min(best, Vector3.Distance(p, a + ab * f) - s.halfWidth);
        }
        return best;
    }

    static string RulesBuild()
    {
        var log = new StringBuilder();
        if (EditorSceneManager.GetActiveScene().path != "Assets/Driving/DrivingCity.unity") throw new InvalidOperationException("Open DrivingCity first.");
        EnsureFolder(RulesFolder); EnsureFolder(RulesFolder + "/Meshes"); EnsureFolder(RulesFolder + "/Materials");
        Directory.CreateDirectory(RulesReviewDir);
        var sim = (DrivingSimulator)FindDriver();
        var city = GameObject.Find(CityRootName);

        // ---------------------------------------------------------------- 1. road metadata from the asphalt meshes
        var segs = new List<RoadSegment>();
        var nodePos = new Dictionary<int, Vector3>();
        foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None).Where(m => m.name.StartsWith("Asphalt /")).OrderBy(m => m.name))
        {
            var m = Regex.Match(mf.name, @"Asphalt / (\d+) to (\d+)");
            if (!m.Success) continue;
            var vs = mf.sharedMesh.vertices;
            var pts = new List<Vector3>(); float hw = 0;
            for (int i = 0; i + 1 < vs.Length; i += 2)
            {
                Vector3 l = mf.transform.TransformPoint(vs[i]), r = mf.transform.TransformPoint(vs[i + 1]);
                Vector3 c = (l + r) * .5f; c.y = 0; pts.Add(c); hw = Mathf.Max(hw, Vector3.Distance(l, r) * .5f);
            }
            var acc = new float[pts.Count];
            for (int i = 1; i < pts.Count; i++) acc[i] = acc[i - 1] + Vector3.Distance(pts[i], pts[i - 1]);
            int a = int.Parse(m.Groups[1].Value), b = int.Parse(m.Groups[2].Value);
            var s = new RoadSegment
            {
                name = mf.name.Replace("Asphalt / ", "Road "), nodeA = a, nodeB = b, points = pts.ToArray(), along = acc, length = acc[acc.Length - 1],
                halfWidth = hw, laneDividerOffset = hw / 2, edgeLineOffset = hw - .5f, medianHalfWidth = 1f, lanesPerDirection = 2,
                medianStart = pts.Count > 16 ? acc[7] : float.MaxValue, medianEnd = pts.Count > 16 ? acc[pts.Count - 8] : float.MinValue,
            };
            bool outer(int n) => n < 12; bool inner(int n) => n >= 12 && n < 20;
            // Simulator speed zones (gameplay requirement: no configured limit below 60 km/h; not real Abu Dhabi values).
            if (outer(a) && outer(b)) { s.type = RoadType.PerimeterArterial; s.speedLimitKmh = 80; }
            else if (inner(a) && inner(b)) { s.type = RoadType.UrbanCollector; s.speedLimitKmh = 70; }
            else if (a == 20 || b == 20) { s.type = RoadType.DowntownBoulevard; s.speedLimitKmh = 60; }
            else { s.type = RoadType.LocalDistributor; s.speedLimitKmh = 60; }
            segs.Add(s);
            nodePos[a] = pts[0]; nodePos[b] = pts[pts.Count - 1];
        }
        int nodeCount = nodePos.Keys.Max() + 1;
        var nodes = new RoadNode[nodeCount];
        var arms = new List<Arm>[nodeCount];
        for (int n = 0; n < nodeCount; n++)
        {
            arms[n] = new List<Arm>();
            for (int i = 0; i < segs.Count; i++)
            {
                if (segs[i].nodeA == n) arms[n].Add(new Arm { seg = i, atA = true, s = segs[i] });
                if (segs[i].nodeB == n) arms[n].Add(new Arm { seg = i, atA = false, s = segs[i] });
            }
            nodes[n] = new RoadNode { position = nodePos.TryGetValue(n, out var p) ? p : Vector3.zero, segments = arms[n].Select(x => x.seg).ToArray() };
            int deg = arms[n].Count;
            nodes[n].control = deg >= 4 ? NodeControl.Signal : deg == 3 ? NodeControl.StopOnMinor : NodeControl.None;
        }

        // ---------------------------------------------------------------- 2. junction geometry, controls, stop lines
        var approaches = new List<Approach>();
        var crossings = new List<Crossing>();
        for (int n = 0; n < nodeCount; n++)
        {
            var node = nodes[n];
            if (node.control == NodeControl.None) continue;
            foreach (var arm in arms[n])
            {
                float maxOther = arms[n].Where(o => o != arm).Max(o => o.s.halfWidth);
                // Distance from the node where this arm's kerbs and footways are clear of the crossing roads.
                arm.clear = 6;
                for (float d = 6; d < 45; d += .5f)
                {
                    bool ok = true;
                    ArmFrame(arm, d, out var c, out var u, out var v);
                    foreach (float lat in new[] { arm.s.halfWidth + .3f, arm.s.halfWidth + 4.2f })
                        foreach (float sg in new[] { -1f, 1f })
                            foreach (var o in arms[n]) if (o.seg != arm.seg && DistToSegmentAsphalt(o.s, c + v * lat * sg) < .4f) ok = false;
                    if (ok) { arm.clear = d; break; }
                }
                bool minorArm = arm.s.type == RoadType.LocalDistributor || (arm.s.type == RoadType.DowntownBoulevard && node.control == NodeControl.StopOnMinor);
                arm.control = node.control == NodeControl.Signal ? ApproachControl.Signal : node.control == NodeControl.StopOnMinor && minorArm ? ApproachControl.Stop : ApproachControl.None;
                arm.crosswalk = node.control == NodeControl.Signal || arm.control == ApproachControl.Stop;
                arm.cwNear = Mathf.Max(arm.clear, maxOther + 2f);
                arm.cwFar = arm.cwNear + 4f;
                arm.stop = arm.crosswalk ? arm.cwFar + 1.5f : Mathf.Max(arm.clear, maxOther + 2f) + 1f;
            }
            float jr = 0;
            foreach (var arm in arms[n]) jr = Mathf.Max(jr, (arm.control != ApproachControl.None ? arm.stop : arm.cwNear) + 2f);
            node.junctionRadius = jr;
        }

        for (int n = 0; n < nodeCount; n++)
        {
            foreach (var arm in arms[n])
            {
                if (arm.control == ApproachControl.None) continue;
                ArmFrame(arm, arm.stop, out var c, out var u, out var v);
                var ap = new Approach
                {
                    node = n, segment = arm.seg, travelAToB = !arm.atA, control = arm.control,
                    travelDir = -u, rightDir = -v, stopPoint = c - v * .15f, carriageWidth = arm.s.halfWidth - .45f,
                    stopAlong = arm.Along(arm.stop), speedLimitKmh = arm.s.speedLimitKmh,
                };
                // Allowed movements from this approach (signed angle: positive = right turn).
                var moves = new List<string>();
                foreach (var o in arms[n])
                {
                    if (o == arm) continue;
                    ArmFrame(o, 15, out _, out var uo, out _);
                    float ang = Vector3.SignedAngle(-u, uo, Vector3.up);
                    moves.Add(ang > 35 ? "R" : ang < -35 ? "L" : "S");
                }
                ap.movements = string.Join(",", moves.Distinct().OrderBy(x => x));
                arm.approach = approaches.Count;
                approaches.Add(ap);
                float solid = arm.stop + 15f;
                if (arm.atA) arm.s.solidZoneFromA = solid; else arm.s.solidZoneFromB = solid;
            }
            foreach (var arm in arms[n].Where(a => a.crosswalk))
            {
                float mid = (arm.cwNear + arm.cwFar) * .5f;
                var c = SegPoint(arm.s, arm.Along(mid), out var tan);
                crossings.Add(new Crossing
                {
                    type = nodes[n].control == NodeControl.Signal ? CrossingType.JunctionSignal : CrossingType.Zebra,
                    segment = arm.seg, node = n, along = arm.Along(mid), center = c, roadDir = tan, acrossDir = Vector3.Cross(Vector3.up, tan),
                    halfLength = arm.s.halfWidth, width = 4f, hasMedianRefuge = false,
                    reason = nodes[n].control == NodeControl.Signal ? "Signalised junction arm: footways on all corners connect across every arm"
                                                                     : "Minor-road arm at a stop-controlled junction: traffic is already stopping here",
                    approaches = nodes[n].control == NodeControl.Signal ? arms[n].Where(a => a.approach >= 0).Select(a => a.approach).ToArray() : new int[0],
                });
            }
        }

        // ---------------------------------------------------------------- 3. mid-block crossings on lower-speed roads
        for (int i = 0; i < segs.Count; i++)
        {
            var s = segs[i];
            if (s.type == RoadType.PerimeterArterial || s.length < 150) continue; // no at-grade crossings on the 80 km/h perimeter
            float ra = nodes[s.nodeA].junctionRadius, rb = nodes[s.nodeB].junctionRadius;
            var lampAlong = new List<float>();
            for (int k = 7; k < s.points.Length - 7; k += 9) lampAlong.Add(s.along[k]);
            float best = -1, bestScore = -1;
            for (int k = -8; k <= 8; k++)
            {
                float t = s.length * .5f + k * 1.5f;
                if (t < ra + 40 || t > s.length - rb - 40) continue;
                float clearLamp = lampAlong.Count == 0 ? 99 : lampAlong.Min(l => Mathf.Abs(l - t));
                float score = Mathf.Min(clearLamp, 6) - Mathf.Abs(k) * .01f;
                if (score > bestScore) { bestScore = score; best = t; }
            }
            if (best < 0 || bestScore < 4) continue;
            var c = SegPoint(s, best, out var tan);
            bool signal = s.type != RoadType.LocalDistributor;
            var cr = new Crossing
            {
                type = signal ? CrossingType.MidblockSignal : CrossingType.Zebra, segment = i, along = best, center = c, roadDir = tan,
                acrossDir = Vector3.Cross(Vector3.up, tan), halfLength = s.halfWidth, width = 4f,
                hasMedianRefuge = best > s.medianStart && best < s.medianEnd, medianHalfWidth = s.medianHalfWidth,
                reason = s.type == RoadType.DowntownBoulevard ? "Downtown shops and bus stop on both footways (signal-controlled, 60 km/h zone)"
                       : s.type == RoadType.UrbanCollector ? "Bus stop linking neighbourhoods across the inner ring (signal-controlled, 70 km/h zone)"
                       : "Residential desire line between neighbourhoods, mosque and park (zebra on a 60 km/h local road with median refuge)",
            };
            if (signal)
            {
                var ids = new List<int>();
                foreach (bool aToB in new[] { true, false })
                {
                    float sa = aToB ? best - 3.5f : best + 3.5f;
                    var p = SegPoint(s, sa, out var tn);
                    Vector3 travel = aToB ? tn : -tn, right = Vector3.Cross(Vector3.up, travel);
                    float med = cr.hasMedianRefuge ? s.medianHalfWidth : .15f;
                    ids.Add(approaches.Count);
                    approaches.Add(new Approach { node = -1, crossing = crossings.Count, segment = i, travelAToB = aToB, control = ApproachControl.Signal, travelDir = travel, rightDir = right, stopPoint = p + right * med, carriageWidth = s.halfWidth - .45f - med, stopAlong = sa, speedLimitKmh = s.speedLimitKmh, movements = "S" });
                }
                cr.approaches = ids.ToArray();
            }
            else cr.approaches = new int[0];
            crossings.Add(cr);
        }

        // ---------------------------------------------------------------- 4. data asset
        string dataPath = RulesFolder + "/RoadNetwork.asset";
        rulesData = AssetDatabase.LoadAssetAtPath<RoadNetworkData>(dataPath);
        if (!rulesData) { rulesData = ScriptableObject.CreateInstance<RoadNetworkData>(); AssetDatabase.CreateAsset(rulesData, dataPath); }
        rulesData.segments = segs.ToArray(); rulesData.nodes = nodes; rulesData.approaches = approaches.ToArray(); rulesData.crossings = crossings.ToArray();
        rulesData.assumptions = RulesAssumptions;
        EditorUtility.SetDirty(rulesData);
        string cfgPath = RulesFolder + "/RoadRulesConfig.asset";
        var cfg = AssetDatabase.LoadAssetAtPath<RoadRulesConfig>(cfgPath);
        if (!cfg) { cfg = ScriptableObject.CreateInstance<RoadRulesConfig>(); AssetDatabase.CreateAsset(cfg, cfgPath); }

        // ---------------------------------------------------------------- 5. remove decorative/misplaced legacy controls
        int removedSignals = 0;
        foreach (Transform t in city.transform.Cast<Transform>().ToArray())
            if (t.name == "Signal pole" || t.name == "Traffic signal" || t.name == "Signal green") { Object.DestroyImmediate(t.gameObject); removedSignals++; }
        int removedZebra = RemoveLegacyZebras(city, nodePos.Values.ToList());
        log.AppendLine($"Removed {removedSignals} decorative signal parts (all permanently green, one per node incl. plain bends) and {removedZebra} legacy zebra triangles (fixed world orientation, not aligned to roads).");

        // ---------------------------------------------------------------- 6. scene objects
        var old = GameObject.Find(RulesRootName);
        if (old) Object.DestroyImmediate(old);
        if (AssetDatabase.IsValidFolder(RulesFolder + "/Meshes")) AssetDatabase.DeleteAsset(RulesFolder + "/Meshes");
        EnsureFolder(RulesFolder + "/Meshes");
        var root = new GameObject(RulesRootName).transform;
        var furnitureMat = CityMaterial("WB_RoadFurniture", null, 0, 1, 0, CullMode.Back);
        var lampMats = LampMaterials();
        var pavers = AssetDatabase.LoadAssetAtPath<Material>(Folder + "/WB_SidewalkPavers.mat");

        var markings = new MB(); var furniture = new MB();
        var padsMesh = new List<Vector3>(); var padsUv = new List<Vector2>(); var padsTri = new List<int>(); var padsCol = new List<Color32>();

        // Junction approaches.
        var coordinatorByNode = new Dictionary<int, IntersectionSignalCoordinator>();
        int signalHeads = 0, stopSigns = 0, arrows = 0;
        for (int n = 0; n < nodeCount; n++)
        {
            if (nodes[n].control == NodeControl.None) continue;
            var group = new GameObject($"Junction {n} ({nodes[n].control})").transform;
            group.SetParent(root, false);
            IntersectionSignalCoordinator coord = null;
            if (nodes[n].control == NodeControl.Signal)
            {
                coord = group.gameObject.AddComponent<IntersectionSignalCoordinator>();
                coord.node = n;
                var ordered = arms[n].Where(a => a.approach >= 0).OrderBy(a => { ArmFrame(a, 10, out _, out var u, out _); return Mathf.Atan2(u.z, u.x); }).ToList();
                coord.approaches = ordered.Select(a => a.approach).ToArray();
                coord.crossingLength = arms[n].Max(a => a.s.halfWidth) * 2;
                coordinatorByNode[n] = coord;
                nodes[n].signalCoordinator = n;
            }
            var heads = new List<TrafficLightController>();
            foreach (var arm in arms[n])
            {
                ArmFrame(arm, arm.stop, out var c, out var u, out var v);
                float hw = arm.s.halfWidth;
                if (arm.control != ApproachControl.None)
                {
                    var ap = approaches[arm.approach];
                    // Stop line across the inbound carriageway.
                    FlatStrip(markings, ap.stopPoint + ap.rightDir * (ap.carriageWidth * .5f) + u * .225f, -u, ap.rightDir, .225f, ap.carriageWidth * .5f, MarkWhite);
                    // Solid lane line and solid centre line on the approach.
                    float medianD = arm.atA ? arm.s.medianStart : arm.s.length - arm.s.medianEnd;
                    for (float d = arm.stop; d < arm.stop + 15; d += 1f)
                    {
                        ArmFrame(arm, d + .5f, out var cc, out var uu, out var vv);
                        FlatStrip(markings, cc - vv * arm.s.laneDividerOffset, uu, -vv, .5f, .075f, MarkWhite);
                    }
                    for (float d = arm.crosswalk ? arm.cwFar + .3f : arm.stop; d < Mathf.Min(medianD, 60); d += 1f)
                    {
                        ArmFrame(arm, d + .5f, out var cc, out var uu, out var vv);
                        FlatStrip(markings, cc, uu, vv, .5f, .09f, MarkYellow);
                    }
                    // Turn arrows in each inbound lane, matching the movements available at this junction.
                    ArmFrame(arm, arm.stop + 7, out var ac, out var au, out var av);
                    var mv = ap.movements.Split(',');
                    bool L = mv.Contains("L"), S = mv.Contains("S"), R = mv.Contains("R");
                    LaneArrow(markings, ac - av * (arm.s.laneDividerOffset * .5f + .5f), -au, L, S && (L || !R), false);
                    LaneArrow(markings, ac - av * (arm.s.laneDividerOffset * 1.5f - .25f), -au, false, S && (R || !L), R || (!L && !S));
                    arrows += 2;

                    Vector3 kerb = c - v * (hw + 1.2f);
                    if (arm.control == ApproachControl.Signal)
                    {
                        // Near-side pole with a head, and a cantilever arm over the inbound lanes with a second head.
                        furniture.Cyl(kerb, 6.4f, .13f, .11f, 10, PoleGrey, .4f, true);
                        Vector3 armEnd = c - v * (hw * .45f);
                        furniture.Beam(kerb + Vector3.up * 6.1f, armEnd + Vector3.up * 6.1f, .14f, .14f, PoleGrey, .4f);
                        heads.Add(SignalHead(group, kerb + Vector3.up * 3.1f - u * .25f, u, arm.approach, furniture, lampMats, "Near-side head"));
                        heads.Add(SignalHead(group, armEnd + Vector3.up * 5.45f, u, arm.approach, furniture, lampMats, "Overhead head"));
                        signalHeads += 2;
                    }
                    else
                    {
                        StopSign(group, kerb - u * .2f, -u, furniture);
                        var sc = group.gameObject.AddComponent<StopSignController>();
                        sc.approach = arm.approach;
                        stopSigns++;
                    }
                }
                if (arm.crosswalk)
                {
                    var cw = crossings.First(x => x.node == n && x.segment == arm.seg);
                    Zebra(markings, cw);
                    // Footway pads from the crossing to where the existing footway begins.
                    float footStart = arm.atA ? arm.s.along[Mathf.Min(5, arm.s.along.Length - 1)] : arm.s.length - arm.s.along[Mathf.Max(0, arm.s.along.Length - 6)];
                    foreach (float sg in new[] { -1f, 1f }) Pad(padsMesh, padsUv, padsTri, padsCol, arm, sg, arm.cwNear - .8f, footStart + .6f);
                }
            }
            if (coord) coord.heads = heads.ToArray();
        }

        // Crossings: pedestrian signals, mid-block signals, warning signs, pedestrians.
        var pedMeshes = PedestrianMeshes(furnitureMat);
        int pedCount = 0, midSignals = 0, zebraSigns = 0;
        for (int i = 0; i < crossings.Count; i++)
        {
            var cr = crossings[i];
            var g = new GameObject($"Crossing {i} ({cr.type})").transform;
            g.SetParent(root, false);
            IntersectionSignalCoordinator coord = null;
            if (cr.type == CrossingType.MidblockSignal)
            {
                Zebra(markings, cr);
                coord = g.gameObject.AddComponent<IntersectionSignalCoordinator>();
                coord.midblock = true; coord.approaches = cr.approaches; coord.crossings = new[] { i };
                coord.crossingLength = cr.halfLength * 2;
                var hs = new List<TrafficLightController>();
                foreach (int ai in cr.approaches)
                {
                    var ap = approaches[ai];
                    FlatStrip(markings, ap.stopPoint + ap.rightDir * (ap.carriageWidth * .5f) - ap.travelDir * .225f, ap.travelDir, ap.rightDir, .225f, ap.carriageWidth * .5f, MarkWhite);
                    Vector3 kerb = ap.stopPoint + ap.rightDir * (ap.carriageWidth + 1.6f) + ap.travelDir * 1.5f;
                    furniture.Cyl(kerb, 3.6f, .1f, .09f, 8, PoleGrey, .4f, true);
                    hs.Add(SignalHead(g, kerb + Vector3.up * 3.0f, ap.travelDir * -1, ai, furniture, lampMats, "Near-side head"));
                    if (cr.hasMedianRefuge)
                    {
                        Vector3 med = ap.stopPoint - ap.rightDir * .5f + ap.travelDir * 1.5f;
                        furniture.Cyl(med + Vector3.up * .2f, 3.4f, .09f, .08f, 8, PoleGrey, .4f, true);
                        hs.Add(SignalHead(g, med + Vector3.up * 3.0f, ap.travelDir * -1, ai, furniture, lampMats, "Median head"));
                    }
                    midSignals++;
                }
                coord.heads = hs.ToArray();
            }
            else if (cr.type == CrossingType.JunctionSignal) coord = coordinatorByNode[cr.node];
            if (cr.type == CrossingType.Zebra && cr.node < 0)
            {
                Zebra(markings, cr);
                foreach (float sg in new[] { 1f, -1f })
                {
                    // Pedestrian-crossing warning sign facing each direction of approaching traffic.
                    Vector3 travel = cr.roadDir * sg, right = Vector3.Cross(Vector3.up, travel);
                    Vector3 p = cr.center - travel * 30 + right * (cr.halfLength + 1.2f);
                    CrossingSign(g, p, travel, furniture); zebraSigns++;
                }
            }
            if (coord != null && cr.type != CrossingType.Zebra)
            {
                var ph = new List<PedestrianSignalController>(coord.pedHeads ?? new PedestrianSignalController[0]);
                foreach (float sg in new[] { -1f, 1f })
                {
                    Vector3 basePos = cr.center + cr.acrossDir * sg * (cr.halfLength + .7f) + cr.roadDir * (cr.width * .5f + .4f);
                    furniture.Cyl(basePos + Vector3.up * .18f, 2.9f, .07f, .06f, 8, PoleGrey, .4f, true);
                    ph.Add(PedHead(g, basePos + Vector3.up * 2.75f, -cr.acrossDir * sg, furniture, lampMats));
                }
                coord.pedHeads = ph.ToArray();
                var cl = coord.crossings == null ? new List<int>() : coord.crossings.ToList();
                if (!cl.Contains(i)) cl.Add(i);
                coord.crossings = cl.ToArray();
            }
            // Pedestrians.
            var pc = g.gameObject.AddComponent<PedestrianCrossingController>();
            pc.crossing = i; pc.signal = coord;
            int agents = cr.type == CrossingType.MidblockSignal ? 2 : 1;
            var list = new List<PedestrianAgent>();
            for (int k = 0; k < agents; k++)
            {
                var ag = MakePedestrian(g, pedMeshes, (i * 3 + k) % pedMeshes.Count, furnitureMat);
                float side = k % 2 == 0 ? -1 : 1;
                ag.transform.position = cr.center + cr.acrossDir * side * (cr.halfLength + 1.3f) + Vector3.up * .18f;
                ag.transform.rotation = Quaternion.LookRotation(-cr.acrossDir * side, Vector3.up);
                ag.gameObject.SetActive(false); // activated near the player at runtime
                list.Add(ag); pedCount++;
            }
            pc.agents = list.ToArray();
        }

        // Speed-limit signs: after every junction/start of segment, each direction, repeated every ~250 m.
        int speedSigns = 0;
        var sr = new GameObject("Speed limit signs").transform; sr.SetParent(root, false);
        for (int i = 0; i < segs.Count; i++)
        {
            var s = segs[i];
            foreach (bool aToB in new[] { true, false })
            {
                float rStart = nodes[aToB ? s.nodeA : s.nodeB].junctionRadius, rEnd = nodes[aToB ? s.nodeB : s.nodeA].junctionRadius;
                for (float d = rStart + 14; d < s.length - rEnd - 35; d += 250)
                {
                    float along = aToB ? d : s.length - d;
                    // Keep clear of lamps (at kerb+2 m) and crossings.
                    for (int tries = 0; tries < 8; tries++)
                    {
                        bool clash = false;
                        for (int k = 7; k < s.points.Length - 7; k += 9) if (Mathf.Abs(s.along[k] - along) < 3f) clash = true;
                        foreach (var cr in crossings) if (cr.segment == i && Mathf.Abs(cr.along - along) < 12) clash = true;
                        if (!clash) break;
                        along += aToB ? 3 : -3;
                    }
                    var p = SegPoint(s, along, out var tan);
                    Vector3 travel = aToB ? tan : -tan, right = Vector3.Cross(Vector3.up, travel);
                    var sign = SpeedSign(sr, p + right * (s.halfWidth + 1.0f), travel, s.speedLimitKmh, furniture);
                    var meta = sign.AddComponent<SpeedLimitSign>();
                    meta.speedLimitKmh = s.speedLimitKmh; meta.segment = i; meta.travelAToB = aToB;
                    speedSigns++;
                }
            }
        }

        // Static combined meshes.
        SaveStatic(root, "Road markings", markings, furnitureMat, ShadowCastingMode.Off);
        SaveStatic(root, "Signal poles and sign plates", furniture, furnitureMat, ShadowCastingMode.On);
        if (padsMesh.Count > 0 && pavers)
        {
            var pm = new Mesh { name = "Junction footway pads", indexFormat = IndexFormat.UInt32 };
            pm.SetVertices(padsMesh); pm.SetUVs(0, padsUv); pm.SetTriangles(padsTri, 0); pm.RecalculateNormals(); pm.RecalculateBounds();
            AssetDatabase.CreateAsset(pm, RulesFolder + "/Meshes/JunctionPads.asset");
            var go = new GameObject("Junction footway pads"); go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = pm; go.AddComponent<MeshRenderer>().sharedMaterial = pavers;
            go.isStatic = true;
        }

        // ---------------------------------------------------------------- 7. runtime managers and cockpit integration
        var mgr = new GameObject("Road Rules Manager"); mgr.transform.SetParent(root, false);
        var net = mgr.AddComponent<RoadNetwork>(); net.data = rulesData; net.config = cfg; net.simulator = sim;
        mgr.AddComponent<DrivingViolationManager>().simulator = sim;
        var ins = mgr.AddComponent<InstructorWarningManager>(); ins.simulator = sim;
        var voice = mgr.AddComponent<AudioSource>(); voice.playOnAwake = false; voice.spatialBlend = 0; ins.voice = voice;
        var speed = mgr.AddComponent<SpeedWarningController>();
        mgr.AddComponent<LaneDisciplineMonitor>();
        var dash = sim.GetComponentInChildren<PatrolDashboard>(true);
        speed.dashboard = dash;
        // Speed limit and warnings are shown in the XR HUD (VRHud), not on the cluster.
        sim.maxSpeed = cfg.vehicleMaxSpeedKmh;
        EditorUtility.SetDirty(sim);

        EditorUtility.SetDirty(rulesData);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());

        log.AppendLine($"Segments {segs.Count} (perimeter 80, inner ring 70, boulevards 60, local 60 km/h; minimum 60 by design), nodes {nodeCount}");
        log.AppendLine($"Signalised junctions {nodes.Count(x => x.control == NodeControl.Signal)}, stop-controlled T junctions {nodes.Count(x => x.control == NodeControl.StopOnMinor)}, uncontrolled bends {nodes.Count(x => x.control == NodeControl.None)}");
        log.AppendLine($"Approaches {approaches.Count} (signal {approaches.Count(a => a.control == ApproachControl.Signal)}, stop {approaches.Count(a => a.control == ApproachControl.Stop)}); signal heads {signalHeads}; stop signs {stopSigns}; turn arrows {arrows}");
        log.AppendLine($"Crossings {crossings.Count}: junction-signal {crossings.Count(c => c.type == CrossingType.JunctionSignal)}, mid-block signal {crossings.Count(c => c.type == CrossingType.MidblockSignal)}, zebra {crossings.Count(c => c.type == CrossingType.Zebra)}; pedestrians {pedCount}; zebra warning signs {zebraSigns}");
        log.AppendLine($"Speed-limit signs {speedSigns}; vehicle max speed raised to {cfg.vehicleMaxSpeedKmh} km/h");
        File.WriteAllText(RulesReviewDir + "/build-report.txt", log.ToString());
        return log.ToString();
    }

    const string RulesAssumptions =
@"VERIFIED (reported by Abu Dhabi Police / federal law coverage): posted speed limit is the enforced limit in Abu Dhabi (20 km/h buffer removed Aug 2018);
drivers must give way to pedestrians at designated crossings (Dh500, 6 black points); residential limits 20-40 km/h, school zones 30 km/h.
GUIDANCE (driver-training material, not statute): amber = stop if it is safe to do so; STOP sign = complete stop at the line, then proceed when clear.
DESIGN ASSUMPTIONS (training scenario, not claimed as actual Abu Dhabi values): simplified simulator speed zones per road class, minimum 60 km/h
(perimeter 80, inner ring 70, downtown boulevards 60, local distributors 60); split-phase signals (one approach at a time) with vehicle actuation and an exclusive pedestrian
phase; amber 3.0/3.5/4.0 s for 40/50/60 km/h; all-red 2 s; no turn on red (unverified for the UAE, so every signalled movement waits for green);
stop signs on minor arms of T junctions; mid-block crossings signalised on boulevards/inner ring and zebra only on local roads;
no at-grade crossings on the perimeter; player-aware signals (gameplay): a waiting player is served within 5 s unless pedestrians are crossing; penalty points are educational values, not official UAE test weights.";

    // ---------------------------------------------------------------- geometry helpers
    static void FlatStrip(MB b, Vector3 c, Vector3 fwd, Vector3 right, float halfLen, float halfWid, Color col, float y = .078f)
    {
        fwd.y = 0; fwd.Normalize();
        right = Vector3.Cross(Vector3.up, fwd); // always derive: keeps the quad facing up whatever the caller passes
        c.y = y;
        b.Quad(c - right * halfWid - fwd * halfLen, c - right * halfWid + fwd * halfLen, c + right * halfWid + fwd * halfLen, c + right * halfWid - fwd * halfLen, col, .25f);
    }

    static void FlatTri(MB b, Vector3 p0, Vector3 p1, Vector3 p2, Color col)
    {
        p0.y = p1.y = p2.y = .078f;
        if (Vector3.Cross(p1 - p0, p2 - p0).y < 0) { var t = p1; p1 = p2; p2 = t; }
        b.Tri(p0, p1, p2, col, .25f);
    }

    // Lane arrow at 'c' pointing along 'dir' (direction of travel). Straight, left and/or right heads.
    static void LaneArrow(MB b, Vector3 c, Vector3 dir, bool left, bool straight, bool right)
    {
        dir.y = 0; dir.Normalize();
        Vector3 r = Vector3.Cross(Vector3.up, dir);
        FlatStrip(b, c, dir, r, 1.6f, .1f, MarkWhite);
        Vector3 tip = c + dir * 1.6f;
        if (straight || (!left && !right))
        {
            FlatStrip(b, tip + dir * .4f, dir, r, .4f, .1f, MarkWhite);
            FlatTri(b, tip + dir * 1.9f, tip + dir * .8f - r * .35f, tip + dir * .8f + r * .35f, MarkWhite);
        }
        foreach (var (on, sg) in new[] { (left, -1f), (right, 1f) })
        {
            if (!on) continue;
            Vector3 bend = c + dir * .9f;
            FlatStrip(b, bend + r * sg * .45f, r * sg, dir, .45f, .1f, MarkWhite);
            Vector3 head = bend + r * sg * .9f;
            FlatTri(b, head + r * sg * .8f, head + dir * .35f, head - dir * .35f, MarkWhite);
        }
    }

    // Zebra: bars parallel to the road across the carriageways (skipping a raised median refuge).
    static void Zebra(MB b, Crossing cr)
    {
        for (float s = -cr.halfLength + .55f; s < cr.halfLength - .3f; s += 1f)
        {
            if (cr.hasMedianRefuge && Mathf.Abs(s) < cr.medianHalfWidth + .2f) continue;
            FlatStrip(b, cr.center + cr.acrossDir * s, cr.roadDir, cr.acrossDir, cr.width * .5f, .25f, MarkWhite, .079f);
        }
    }

    static void Pad(List<Vector3> v, List<Vector2> uv, List<int> t, List<Color32> col, Arm arm, float side, float d0, float d1)
    {
        if (d1 <= d0 + .5f) return;
        float hw = arm.s.halfWidth, top = .18f;
        int start = v.Count, steps = Mathf.CeilToInt(d1 - d0);
        for (int i = 0; i <= steps; i++)
        {
            float d = Mathf.Lerp(d0, d1, i / (float)steps);
            ArmFrame(arm, d, out var c, out _, out var vv);
            Vector3 inner = c + vv * side * hw, outer = c + vv * side * (hw + 4.2f);
            v.Add(new Vector3(inner.x, top, inner.z)); v.Add(new Vector3(outer.x, top, outer.z)); v.Add(new Vector3(inner.x, .04f, inner.z));
            uv.Add(new Vector2(hw / 3, d / 3)); uv.Add(new Vector2((hw + 4.2f) / 3, d / 3)); uv.Add(new Vector2(hw / 3, d / 3 - .05f));
            if (i == 0) continue;
            int a = start + (i - 1) * 3, b = start + i * 3;
            // Top (facing up) and kerb face (facing the road); winding chosen by side.
            if (side > 0) { t.AddRange(new[] { a, b, b + 1, a, b + 1, a + 1 }); t.AddRange(new[] { a + 2, b + 2, b, a + 2, b, a }); }
            else { t.AddRange(new[] { a, b + 1, b, a, a + 1, b + 1 }); t.AddRange(new[] { a + 2, b, b + 2, a + 2, a, b }); }
        }
    }

    static Dictionary<string, Material> LampMaterials()
    {
        var d = new Dictionary<string, Material>();
        void M(string key, Color c)
        {
            string path = RulesFolder + "/Materials/Lamp " + key + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Unlit")); AssetDatabase.CreateAsset(m, path); }
            m.SetColor("_BaseColor", c); m.enableInstancing = true; EditorUtility.SetDirty(m);
            d[key] = m;
        }
        M("RedOn", new Color(1f, .1f, .06f)); M("RedOff", new Color(.16f, .03f, .03f));
        M("AmberOn", new Color(1f, .6f, .05f)); M("AmberOff", new Color(.18f, .11f, .02f));
        M("GreenOn", new Color(.15f, 1f, .5f)); M("GreenOff", new Color(.02f, .13f, .07f));
        M("Black", new Color(.03f, .03f, .035f));
        return d;
    }

    static int meshSerial;
    static Mesh SaveMesh(MB b, string name, List<int>[] submeshes = null)
    {
        var m = new Mesh { name = name, indexFormat = b.V.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        m.SetVertices(b.V); m.SetNormals(b.N); m.SetColors(b.C);
        if (submeshes == null) m.SetTriangles(b.T, 0);
        else { m.subMeshCount = submeshes.Length; for (int i = 0; i < submeshes.Length; i++) m.SetTriangles(submeshes[i], i); }
        m.RecalculateBounds();
        AssetDatabase.CreateAsset(m, $"{RulesFolder}/Meshes/{meshSerial++:000}_{name.Replace(' ', '_').Replace('/', '_')}.asset");
        return m;
    }

    static void SaveStatic(Transform root, string name, MB b, Material mat, ShadowCastingMode shadows)
    {
        if (b.V.Count == 0) return;
        var go = new GameObject(name); go.transform.SetParent(root, false);
        go.AddComponent<MeshFilter>().sharedMesh = SaveMesh(b, name);
        var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.shadowCastingMode = shadows;
        go.isStatic = true;
    }

    // 3-aspect head facing 'facing' (towards approaching drivers). Housing goes into the static furniture mesh.
    static TrafficLightController SignalHead(Transform parent, Vector3 pos, Vector3 facing, int approach, MB furniture, Dictionary<string, Material> mats, string name)
    {
        facing.y = 0; facing.Normalize();
        var rot = Quaternion.LookRotation(-facing, Vector3.up); // local -Z faces drivers
        furniture.M = Matrix4x4.TRS(pos, rot, Vector3.one);
        furniture.Box(Vector3.zero, new Vector3(.36f, 1.0f, .26f), HousingBlack, .3f, 63);
        furniture.Box(new Vector3(0, 0, .02f), new Vector3(.62f, 1.25f, .03f), HousingBlack, .2f, 63); // backboard
        for (int i = 0; i < 3; i++) furniture.Box(new Vector3(0, .38f - i * .3f, -.2f), new Vector3(.3f, .02f, .14f), HousingBlack, .3f, 63); // visors
        furniture.M = Matrix4x4.identity;
        var lamps = new MB();
        var subs = new List<int>[3];
        for (int i = 0; i < 3; i++)
        {
            int t0 = lamps.T.Count;
            Disc(lamps, new Vector3(0, .3f - i * .3f, -.135f), .11f, Color.white);
            subs[i] = lamps.T.GetRange(t0, lamps.T.Count - t0);
        }
        var go = new GameObject(name); go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(pos, rot);
        go.AddComponent<MeshFilter>().sharedMesh = SaveMesh(lamps, "Signal lamps", subs);
        var mr = go.AddComponent<MeshRenderer>(); mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.sharedMaterials = new[] { mats["RedOff"], mats["AmberOff"], mats["GreenOff"] };
        var tl = go.AddComponent<TrafficLightController>();
        tl.approach = approach; tl.lamps = mr;
        tl.redOn = mats["RedOn"]; tl.redOff = mats["RedOff"]; tl.amberOn = mats["AmberOn"]; tl.amberOff = mats["AmberOff"]; tl.greenOn = mats["GreenOn"]; tl.greenOff = mats["GreenOff"];
        return tl;
    }

    // Disc in the local XY plane facing -Z (or +Z when back = true).
    static void Disc(MB b, Vector3 c, float r, Color col, int n = 14, bool back = false)
    {
        for (int i = 0; i < n; i++)
        {
            float a0 = i * Mathf.PI * 2 / n, a1 = (i + 1) * Mathf.PI * 2 / n;
            Vector3 p0 = c + new Vector3(Mathf.Cos(a0), Mathf.Sin(a0), 0) * r, p1 = c + new Vector3(Mathf.Cos(a1), Mathf.Sin(a1), 0) * r;
            if (back) b.Tri(c, p0, p1, col); else b.Tri(c, p1, p0, col);
        }
    }

    static PedestrianSignalController PedHead(Transform parent, Vector3 pos, Vector3 facing, MB furniture, Dictionary<string, Material> mats)
    {
        facing.y = 0; facing.Normalize();
        var rot = Quaternion.LookRotation(-facing, Vector3.up);
        furniture.M = Matrix4x4.TRS(pos, rot, Vector3.one);
        furniture.Box(Vector3.zero, new Vector3(.32f, .62f, .2f), HousingBlack, .3f, 63);
        furniture.M = Matrix4x4.identity;
        var lamps = new MB(); var subs = new List<int>[2];
        // Standing figure (top) and walking figure (bottom), drawn as simple pictograms.
        for (int i = 0; i < 2; i++)
        {
            int t0 = lamps.T.Count;
            float y = i == 0 ? .15f : -.15f, z = -.105f;
            Disc(lamps, new Vector3(0, y + .085f, z), .025f, Color.white, 8);
            lamps.Rect(-.03f, y - .02f, .03f, y + .06f, z, Color.white);
            if (i == 0) { lamps.Rect(-.03f, y - .1f, -.008f, y - .02f, z, Color.white); lamps.Rect(.008f, y - .1f, .03f, y - .02f, z, Color.white); }
            else
            {
                lamps.Quad(new Vector3(-.055f, y - .1f, z), new Vector3(-.01f, y - .02f, z), new Vector3(.01f, y - .02f, z), new Vector3(-.035f, y - .1f, z), Color.white);
                lamps.Quad(new Vector3(.035f, y - .1f, z), new Vector3(-.01f, y - .02f, z), new Vector3(.01f, y - .02f, z), new Vector3(.055f, y - .1f, z), Color.white);
            }
            subs[i] = lamps.T.GetRange(t0, lamps.T.Count - t0);
        }
        var go = new GameObject("Pedestrian signal"); go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(pos, rot);
        go.AddComponent<MeshFilter>().sharedMesh = SaveMesh(lamps, "Pedestrian lamps", subs);
        var mr = go.AddComponent<MeshRenderer>(); mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.sharedMaterials = new[] { mats["RedOn"], mats["GreenOff"] };
        var ps = go.AddComponent<PedestrianSignalController>();
        ps.lamps = mr; ps.redOn = mats["RedOn"]; ps.redOff = mats["RedOff"]; ps.greenOn = mats["GreenOn"]; ps.greenOff = mats["GreenOff"];
        return ps;
    }

    static void SignPlate(MB f, Vector3 pos, Vector3 travel, float height, Action<MB> face)
    {
        travel.y = 0; travel.Normalize();
        f.Cyl(new Vector3(pos.x, .18f, pos.z), height, .045f, .04f, 8, PoleGrey, .4f, true);
        var rot = Quaternion.LookRotation(travel, Vector3.up); // local -Z faces approaching drivers
        f.M = Matrix4x4.TRS(new Vector3(pos.x, height + .18f, pos.z), rot, Vector3.one);
        face(f);
        f.M = Matrix4x4.identity;
    }

    static GameObject SignText(Transform parent, Vector3 pos, Vector3 travel, float y, string text, Color col, float size, float lift)
    {
        var go = new GameObject("Sign text " + text);
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(new Vector3(pos.x, y, pos.z) - travel.normalized * lift, Quaternion.LookRotation(travel, Vector3.up));
        var tm = go.AddComponent<TextMesh>();
        tm.text = text; tm.fontSize = 64; tm.characterSize = size; tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center; tm.color = col; tm.fontStyle = FontStyle.Bold;
        return go;
    }

    static void LodText(GameObject holder, params GameObject[] texts)
    {
        var lod = holder.AddComponent<LODGroup>();
        // Legend stays readable to ~60 m (Quest FOV); beyond that only the plate is drawn.
        lod.SetLODs(new[] { new LOD(1f / (60f * 2.22f), texts.Select(t => (Renderer)t.GetComponent<MeshRenderer>()).ToArray()) });
        lod.RecalculateBounds();
        lod.size = 1f;
    }

    static void StopSign(Transform parent, Vector3 pos, Vector3 travel, MB f)
    {
        SignPlate(f, pos, travel, 2.1f, b =>
        {
            for (int i = 0; i < 8; i++)
            {
                float a0 = (i + .5f) * Mathf.PI / 4, a1 = (i + 1.5f) * Mathf.PI / 4;
                b.Tri(new Vector3(0, 0, -.02f), new Vector3(Mathf.Cos(a1), Mathf.Sin(a1), 0) * .45f + new Vector3(0, 0, -.02f), new Vector3(Mathf.Cos(a0), Mathf.Sin(a0), 0) * .45f + new Vector3(0, 0, -.02f), new Color(.97f, .97f, .97f), .3f);
                b.Tri(new Vector3(0, 0, -.025f), new Vector3(Mathf.Cos(a1), Mathf.Sin(a1), 0) * .41f + new Vector3(0, 0, -.025f), new Vector3(Mathf.Cos(a0), Mathf.Sin(a0), 0) * .41f + new Vector3(0, 0, -.025f), new Color(.75f, .05f, .07f), .3f);
            }
            b.Box(Vector3.zero, new Vector3(.9f, .9f, .02f), new Color(.5f, .5f, .5f), .2f, 2);
            StrokeText(b, "STOP", new Vector3(0, .085f, -.032f), .17f, .021f, new Color(.98f, .98f, .98f), false);
        });
        var holder = new GameObject("Stop sign"); holder.transform.SetParent(parent, false); holder.transform.position = pos;
        // Arabic legend as on UAE stop signs (pre-shaped presentation forms, readable to ~60 m); English legend is baked into the plate.
        var ar = SignText(holder.transform, pos, travel, 2.13f, "ﻒﻗ", Color.white, .02f, .04f);
        LodText(holder, ar);
    }

    static GameObject SpeedSign(Transform parent, Vector3 pos, Vector3 travel, int limit, MB f)
    {
        SignPlate(f, pos, travel, 2.3f, b =>
        {
            Disc(b, new Vector3(0, 0, -.02f), .45f, new Color(.78f, .06f, .08f), 24);
            Disc(b, new Vector3(0, 0, -.025f), .355f, new Color(.97f, .97f, .97f), 24);
            Disc(b, new Vector3(0, 0, .0f), .45f, new Color(.5f, .5f, .5f), 12, true); // rear face
            // Legend baked into the plate geometry (always visible at any distance, no extra draw calls):
            // Western digits with Arabic-Indic digits underneath, as on UAE speed-limit signs.
            string digits = limit.ToString();
            float h = digits.Length > 2 ? .24f : .29f;
            StrokeText(b, digits, new Vector3(0, .07f, -.032f), h, h * .115f, new Color(.04f, .04f, .04f), false);
            StrokeText(b, digits, new Vector3(0, -.205f, -.032f), .1f, .0125f, new Color(.04f, .04f, .04f), true);
        });
        var holder = new GameObject($"Speed limit {limit}"); holder.transform.SetParent(parent, false); holder.transform.position = pos;
        return holder;
    }

    // Blue square sign with a white triangle and pedestrian pictogram (pedestrian crossing ahead).
    static void CrossingSign(Transform parent, Vector3 pos, Vector3 travel, MB f)
    {
        SignPlate(f, pos, travel, 2.2f, b =>
        {
            b.Rect(-.35f, -.35f, .35f, .35f, -.02f, new Color(.05f, .3f, .7f), .3f);
            b.Tri(new Vector3(0, .27f, -.025f), new Vector3(.27f, -.22f, -.025f), new Vector3(-.27f, -.22f, -.025f), new Color(.97f, .97f, .97f), .3f);
            Disc(b, new Vector3(0, .1f, -.03f), .035f, new Color(.05f, .05f, .05f), 8);
            b.Rect(-.025f, -.12f, .025f, .06f, -.03f, new Color(.05f, .05f, .05f));
            for (int i = 0; i < 3; i++) b.Rect(-.2f + i * .14f, -.2f, -.12f + i * .14f, -.16f, -.03f, new Color(.05f, .05f, .05f));
            b.Box(Vector3.zero, new Vector3(.7f, .7f, .02f), new Color(.5f, .5f, .5f), .2f, 2);
        });
    }

    // Low-poly pedestrian bodies: Emirati kandura, abaya, casual and work clothing; shared meshes.
    class PedMesh { public Mesh body, leg, arm, skirt; }
    static List<PedMesh> PedestrianMeshes(Material mat)
    {
        var styles = new[]
        {
            (new Color(.96f, .96f, .94f), new Color(.96f, .96f, .94f), new Color(.62f, .45f, .32f), new Color(.95f, .95f, .95f), true),   // kandura + ghutra
            (new Color(.05f, .05f, .06f), new Color(.05f, .05f, .06f), new Color(.70f, .52f, .40f), new Color(.05f, .05f, .06f), true),   // abaya + shayla
            (new Color(.20f, .35f, .62f), new Color(.18f, .18f, .22f), new Color(.55f, .38f, .26f), new Color(.12f, .1f, .08f), false),  // casual
            (new Color(.85f, .45f, .15f), new Color(.25f, .3f, .38f), new Color(.45f, .3f, .2f), new Color(.12f, .1f, .08f), false),    // high-vis work
            (new Color(.9f, .85f, .75f), new Color(.45f, .38f, .3f), new Color(.75f, .58f, .45f), new Color(.35f, .25f, .15f), false),  // light shirt
            (new Color(.55f, .12f, .18f), new Color(.15f, .15f, .18f), new Color(.6f, .44f, .32f), new Color(.08f, .08f, .08f), false),
        };
        var list = new List<PedMesh>();
        foreach (var (top, legs, skin, hair, robe) in styles)
        {
            var b = new MB();
            // Robed styles: upper robe only (hip to shoulder); the skirt is a separate cloth mesh with GPU sway.
            b.Box(new Vector3(0, robe ? 1.215f : 1.22f, 0), new Vector3(.42f, robe ? .53f : .52f, .25f), top, .1f, 63);
            b.Blob(new Vector3(0, 1.62f, 0), new Vector3(.11f, .13f, .12f), 8, 5, skin, skin, new WorldBuilder.Rng(3), 0);
            b.Dome(new Vector3(0, 1.66f, 0), .125f, robe ? 1.1f : .7f, 8, 3, hair);
            var leg = new MB();
            if (robe)
            {   // feet and sandals only: the robe reaches the ankles, so there is no shin geometry to poke through it
                leg.Box(new Vector3(0, -.80f, .01f), new Vector3(.075f, .08f, .08f), skin, .05f, 63);
                leg.Box(new Vector3(0, -.865f, .045f), new Vector3(.11f, .05f, .25f), new Color(.32f, .22f, .14f), .15f, 63);
            }
            else
            {
                leg.Box(new Vector3(0, -.42f, 0), new Vector3(.14f, .84f, .16f), legs, .05f, 63);
                leg.Box(new Vector3(0, -.86f, .04f), new Vector3(.13f, .07f, .26f), new Color(.1f, .08f, .07f), .1f, 63);
            }
            var arm = new MB(); arm.Box(new Vector3(0, -.3f, 0), new Vector3(.1f, .6f, .11f), robe ? top : skin, .05f, 63);
            list.Add(new PedMesh { body = SaveMesh(b, "Pedestrian body"), leg = SaveMesh(leg, "Pedestrian leg"), arm = SaveMesh(arm, "Pedestrian arm"), skirt = robe ? RobeSkirt(top) : null });
        }
        return list;
    }

    static PedestrianAgent MakePedestrian(Transform parent, List<PedMesh> meshes, int style, Material mat)
    {
        var pm = meshes[style];
        var go = new GameObject("Pedestrian"); go.transform.SetParent(parent, false);
        Transform Part(string name, Mesh m, Vector3 pos)
        {
            var t = new GameObject(name).transform; t.SetParent(go.transform, false); t.localPosition = pos;
            t.gameObject.AddComponent<MeshFilter>().sharedMesh = m;
            var mr = t.gameObject.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.Off;
            return t;
        }
        var bodyT = Part("Body", pm.body, Vector3.zero);
        var agent = go.AddComponent<PedestrianAgent>();
        agent.body = bodyT;
        agent.legL = Part("Leg L", pm.leg, new Vector3(-.1f, .9f, 0)); agent.legR = Part("Leg R", pm.leg, new Vector3(.1f, .9f, 0));
        if (pm.skirt)
        {
            var sk = Part("Robe skirt", pm.skirt, Vector3.zero);
            var mr = sk.GetComponent<MeshRenderer>(); mr.sharedMaterial = ClothMaterial(); mr.shadowCastingMode = ShadowCastingMode.On;
            agent.skirt = mr; agent.legSwingDeg = 20f; agent.stride = 7.6f;
        }
        agent.armL = Part("Arm L", pm.arm, new Vector3(-.27f, 1.45f, 0)); agent.armR = Part("Arm R", pm.arm, new Vector3(.27f, 1.45f, 0));
        return agent;
    }

    // Legacy zebras were 11 bars at node + (x, 0, 14) in world axes regardless of road direction.
    static int RemoveLegacyZebras(GameObject city, List<Vector3> nodePositions)
    {
        int removed = 0;
        foreach (var mf in city.GetComponentsInChildren<MeshFilter>(true).Where(f => f.name.StartsWith("Road detail combined") && f.name.Contains("LaneWhite")))
        {
            var mesh = mf.sharedMesh; if (!mesh) continue;
            var v = mesh.vertices; var t = mesh.triangles; var keep = new List<int>(t.Length);
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 c = (v[t[i]] + v[t[i + 1]] + v[t[i + 2]]) / 3;
                bool zebra = c.y > .05f && c.y < .1f && nodePositions.Any(n => Mathf.Abs(c.x - n.x) < 6.3f && Mathf.Abs(c.z - (n.z + 14)) < 1.55f);
                if (zebra) removed++; else { keep.Add(t[i]); keep.Add(t[i + 1]); keep.Add(t[i + 2]); }
            }
            if (keep.Count == t.Length) continue;
            mesh.triangles = keep.ToArray();
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
        }
        return removed;
    }

    // Speed-limit roundel + overspeed lamp on the cluster, and an instructor subtitle line above it.
    static void CockpitRuleDisplays(DrivingSimulator sim, PatrolDashboard dash, InstructorWarningManager ins, Dictionary<string, Material> mats)
    {
        if (!dash) return;
        var cluster = dash.transform;
        foreach (var n in new[] { "Speed limit roundel", "Overspeed lamp", "Instructor subtitle", "Subtitle backing" })
        { var t = cluster.Find(n); if (t) Object.DestroyImmediate(t.gameObject); }
        var glow = AssetDatabase.LoadAssetAtPath<Material>(VehicleFolder + "/Materials/Cluster Backlit.mat");
        var rb = new MB();
        Disc(rb, Vector3.zero, .0135f, new Color(.85f, .08f, .08f), 20);
        Disc(rb, new Vector3(0, 0, -.0005f), .0105f, Color.white, 20);
        var roundel = new GameObject("Speed limit roundel"); roundel.transform.SetParent(cluster, false); roundel.transform.localPosition = new Vector3(0, .031f, -.004f);
        roundel.AddComponent<MeshFilter>().sharedMesh = SaveMesh(rb, "Cluster limit roundel");
        roundel.AddComponent<MeshRenderer>().sharedMaterial = glow;
        var tg = new GameObject("Limit value"); tg.transform.SetParent(roundel.transform, false); tg.transform.localPosition = new Vector3(0, 0, -.001f);
        var tm = tg.AddComponent<TextMesh>(); tm.fontSize = 64; tm.characterSize = .00105f; tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center; tm.color = new Color(.05f, .05f, .05f); tm.fontStyle = FontStyle.Bold; tm.text = "40";
        dash.limitText = tm; dash.limitRoundel = roundel;

        var lb = new MB(); Disc(lb, Vector3.zero, .0045f, Color.white, 12);
        var lamp = new GameObject("Overspeed lamp"); lamp.transform.SetParent(cluster, false); lamp.transform.localPosition = new Vector3(-.026f, .031f, -.004f);
        lamp.AddComponent<MeshFilter>().sharedMesh = SaveMesh(lb, "Cluster overspeed lamp");
        var lmr = lamp.AddComponent<MeshRenderer>(); lmr.sharedMaterial = mats["Black"];
        dash.overspeedLamp = lmr; dash.lampOff = mats["Black"]; dash.lampAmber = mats["AmberOn"]; dash.lampRed = mats["RedOn"];

        var back = new MB(); back.Rect(-.19f, -.017f, .19f, .017f, 0, new Color(.02f, .025f, .03f));
        var bg = new GameObject("Subtitle backing"); bg.transform.SetParent(cluster, false); bg.transform.localPosition = new Vector3(0, .105f, -.03f);
        bg.AddComponent<MeshFilter>().sharedMesh = SaveMesh(back, "Subtitle backing");
        var bmr = bg.AddComponent<MeshRenderer>(); bmr.sharedMaterial = glow; bmr.enabled = false;
        var st = new GameObject("Instructor subtitle"); st.transform.SetParent(cluster, false); st.transform.localPosition = new Vector3(0, .105f, -.031f);
        var stm = st.AddComponent<TextMesh>(); stm.fontSize = 64; stm.characterSize = .0013f; stm.anchor = TextAnchor.MiddleCenter; stm.alignment = TextAlignment.Center; stm.color = Color.white; stm.text = "";
        st.SetActive(false);
        ins.subtitle = stm; ins.subtitleBacking = bmr;
        EditorUtility.SetDirty(dash);
    }
}

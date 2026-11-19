using System.Collections.Generic;
using System.Linq;
using Tatweer.RoadRules;
using UnityEngine;

namespace Tatweer
{
    // Builds the few fixed AI traffic loops from the road network (lane polylines + junction curves + stop
    // lines) once at start and hands them to the TrafficCar instances. Loops use the inner ring and the
    // perimeter, which meet the scored route only at junctions (where signals and the cars' gap keeping apply).
    [DefaultExecutionOrder(-20)]
    public class TrafficManager : MonoBehaviour
    {
        [System.Serializable]
        public class Assignment { public TrafficCar car; public int loop; public bool reverse; [Range(0, 1)] public float start; public float cruiseKmh = 40; }
        public Assignment[] cars = new Assignment[0];
        public float laneFraction = .3f;     // 0 = median edge of the carriageway, 1 = kerb: AI keeps to the inner lane

        static readonly int[][] Loops =
        {
            new[] { 12, 13, 14, 15, 16, 17, 18, 19 },              // inner ring (collectors)
            new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11 },          // perimeter arterial
        };

        void Start()
        {
            var net = RoadNetwork.Instance;
            if (!net || !net.data) { enabled = false; return; }
            var coords = FindObjectsByType<IntersectionSignalCoordinator>(FindObjectsSortMode.None);
            foreach (var a in cars)
            {
                if (!a.car) continue;
                var nodes = Loops[a.loop].ToArray(); if (a.reverse) System.Array.Reverse(nodes);
                Build(net.data, coords, nodes, out var pts, out var along, out var gates, out var junctions);
                a.car.path = pts; a.car.pathAlong = along; a.car.gates = gates; a.car.junctions = junctions;
                a.car.startAlong = a.start * along[along.Count - 1];
                a.car.cruiseKmh = a.cruiseKmh;
            }
        }

        static int Seg(RoadNetworkData d, int a, int b) => System.Array.FindIndex(d.segments, s => (s.nodeA == a && s.nodeB == b) || (s.nodeA == b && s.nodeB == a));

        void Build(RoadNetworkData d, IntersectionSignalCoordinator[] coords, int[] nodes, out List<Vector3> pts, out List<float> along, out List<TrafficCar.Gate> gates, out List<TrafficCar.Junction> junctions)
        {
            pts = new List<Vector3>();
            var jIdx = new List<(int node, int entry, int exit)>();
            var segRanges = new List<(int seg, bool aToB, int from, int to)>();
            for (int i = 0; i < nodes.Length; i++)
            {
                int a = nodes[i], b = nodes[(i + 1) % nodes.Length];
                int si = Seg(d, a, b); if (si < 0) continue;
                var s = d.segments[si];
                bool aToB = s.nodeA == a;
                float r0 = Mathf.Max(d.nodes[a].junctionRadius, 4) + 1, r1 = Mathf.Max(d.nodes[b].junctionRadius, 4) + 1;
                var lane = new List<Vector3>();
                for (float x = r0; x <= s.length - r1 + .01f; x += 3f) lane.Add(LanePoint(s, aToB, x));
                if (lane.Count < 2) continue;
                int entry = pts.Count - 1;
                if (pts.Count > 0) AddCurve(pts, lane);
                int start = pts.Count;
                if (entry >= 0) jIdx.Add((a, entry, start));
                pts.AddRange(lane);
                segRanges.Add((si, aToB, start, pts.Count - 1));
            }
            if (pts.Count > 2)
            {
                var first = new List<Vector3>(pts.GetRange(0, Mathf.Min(3, pts.Count)));
                jIdx.Add((nodes[0], pts.Count - 1, -1));
                AddCurve(pts, first);                                     // close the loop through the first junction
                pts.RemoveAt(pts.Count - 1);
            }
            along = new List<float> { 0 };
            for (int i = 1; i < pts.Count; i++) along.Add(along[i - 1] + Vector3.Distance(pts[i - 1], pts[i]));
            along.Add(along[along.Count - 1] + Vector3.Distance(pts[pts.Count - 1], pts[0]));
            pts.Add(pts[0]);
            junctions = new List<TrafficCar.Junction>();
            foreach (var (node, entry, exit) in jIdx)
                junctions.Add(new TrafficCar.Junction { node = node, entryAlong = along[entry] - 4f, exitAlong = exit >= 0 ? along[exit] : along[along.Count - 1], centre = d.nodes[node].position, radius = Mathf.Max(8f, d.nodes[node].junctionRadius) });
            // signal stop lines on our direction of travel (junctions and mid-block pedestrian signals)
            gates = new List<TrafficCar.Gate>();
            for (int ai = 0; ai < d.approaches.Length; ai++)
            {
                var ap = d.approaches[ai];
                if (ap.control != ApproachControl.Signal) continue;
                foreach (var r in segRanges)
                {
                    if (r.seg != ap.segment || r.aToB != ap.travelAToB) continue;
                    int best = r.from; float bd = float.MaxValue;
                    for (int k = r.from; k <= r.to; k++) { float dd = (pts[k] - ap.stopPoint).sqrMagnitude; if (dd < bd) { bd = dd; best = k; } }
                    // stop line distance: project onto the lane direction
                    float a = along[best] + Vector3.Dot(ap.stopPoint - pts[best], ap.travelDir);
                    var co = coords.FirstOrDefault(c => c.approaches.Contains(ai));
                    if (co) gates.Add(new TrafficCar.Gate { along = a, approach = ai, coordinator = co });
                }
            }
        }

        Vector3 LanePoint(RoadSegment s, bool aToB, float dist)
        {
            float a = aToB ? dist : s.length - dist;
            int i = 1; while (i < s.along.Length - 1 && s.along[i] < a) i++;
            float f = Mathf.InverseLerp(s.along[i - 1], s.along[i], a);
            Vector3 tan = (s.points[i] - s.points[i - 1]).normalized; if (!aToB) tan = -tan;
            float lat = s.LaneCentre(0);                 // centre of the median-side lane (2 or 3 lanes per direction)
            Vector3 p = Vector3.Lerp(s.points[i - 1], s.points[i], f) + Vector3.Cross(Vector3.up, tan) * lat;
            p.y = .04f;
            return p;
        }

        static void AddCurve(List<Vector3> pts, List<Vector3> next)
        {
            Vector3 from = pts[pts.Count - 1], dirIn = (from - pts[pts.Count - 2]).normalized;
            Vector3 to = next[0], dirOut = (next[1] - next[0]).normalized;
            float d = Vector3.Distance(from, to);
            Vector3 c1 = from + dirIn * d * .4f, c2 = to - dirOut * d * .4f;
            for (int k = 1; k < 10; k++)
            {
                float t = k / 10f, u = 1 - t;
                pts.Add(u * u * u * from + 3 * u * u * t * c1 + 3 * u * t * t * c2 + t * t * t * to);
            }
        }
    }
}

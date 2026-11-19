using System.Collections.Generic;
using Tatweer.RoadRules;
using UnityEngine;

namespace Tatweer
{
    public enum NavIcon { None, TurnLeft, TurnRight, Straight, TrafficLight, Crossing, StopSign, Destination }

    // Navigation for the active instruction: which icon and short action to show, and the remaining distance to the
    // instruction's action point measured ALONG THE ROAD NETWORK (current segment, then shortest path through the
    // junction graph), not straight-line. Reads the real InstructionManager state, so it can never drift from the
    // assessment. Recomputed a few times per second; the display value is smoothed and rounded by the HUD.
    public static class NavigationGuide
    {
        public struct Info { public bool valid; public NavIcon icon; public string action; public float distance; public bool showDistance; }

        static float[] dist; static bool[] done;

        public static Info Current()
        {
            var info = new Info();
            var im = InstructionManager.Instance; var net = RoadNetwork.Instance;
            if (!im || !im.route || im.Current < 0 || im.PhaseName != "Active" || !net || !net.data) return info;
            var d = net.data; var step = im.route.steps[im.Current];
            info.valid = true;

            // target point on the network
            int tSeg = -1, tNode = -1; float tAlong = 0, nodeOffset = 0; Vector3 tPoint = Vector3.zero;
            switch (step.kind)
            {
                case InstructionKind.Turn:
                    tNode = step.node; tPoint = d.nodes[tNode].position; nodeOffset = d.nodes[tNode].junctionRadius;
                    info.icon = TurnIcon(step); info.action = info.icon == NavIcon.TurnLeft ? "Turn left" : info.icon == NavIcon.TurnRight ? "Turn right" : "Continue straight";
                    break;
                case InstructionKind.StopAtRedLight:
                case InstructionKind.StopSignTurn:
                {
                    var ap = d.approaches[step.approach]; tSeg = ap.segment; tAlong = ap.stopAlong; tPoint = ap.stopPoint;
                    if (step.kind == InstructionKind.StopSignTurn) { info.icon = NavIcon.StopSign; info.action = TurnIcon(step) == NavIcon.TurnLeft ? "Stop, then turn left" : TurnIcon(step) == NavIcon.TurnRight ? "Stop, then turn right" : "Stop sign"; }
                    else info.icon = NavIcon.TrafficLight;
                    break;
                }
                case InstructionKind.YieldAtCrossing:
                {
                    var cr = d.crossings[step.crossing]; tSeg = cr.segment; tAlong = cr.along; tPoint = cr.center;
                    info.icon = NavIcon.Crossing; info.action = "Give way to pedestrians";
                    break;
                }
                case InstructionKind.ReachDestination:
                    tPoint = step.destination; info.icon = NavIcon.Destination; info.action = "Stop at the destination";
                    foreach (int si in step.routeSegments ?? new int[0]) if (ProjectOn(d.segments[si], step.destination, out float al)) { tSeg = si; tAlong = al; break; }
                    break;
            }
            float metres = RouteDistance(d, net, tSeg, tAlong, tNode, tPoint) - nodeOffset;
            info.distance = Mathf.Max(0, metres);
            info.showDistance = info.distance > 3f;

            if (step.kind == InstructionKind.StopAtRedLight)
            {
                var co = FindCoordinator(step.approach);
                var st = co ? co.StateForApproach(step.approach) : SignalState.Red;
                bool stopped = net.Player.speedKmh < 2f;
                if (st == SignalState.Green) info.action = info.distance < 25f ? "Green: go when clear" : "Traffic light ahead";
                else if (stopped && info.distance < 12f) { info.action = "Wait for green"; info.showDistance = false; }
                else info.action = info.distance < 60f ? "Prepare to stop" : "Stop at the red light";
            }
            if (step.kind == InstructionKind.ReachDestination && Vector3.Distance(Flat(net.Player.position), Flat(step.destination)) < step.destinationRadius) { info.action = "You have arrived"; info.showDistance = false; }
            return info;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }

        static NavIcon TurnIcon(InstructionStep step)
        {
            string t = ((step.title ?? "") + " " + (step.prompt ?? "")).ToLowerInvariant();
            if (t.Contains("left")) return NavIcon.TurnLeft;
            if (t.Contains("right")) return NavIcon.TurnRight;
            return NavIcon.Straight;
        }

        static Dictionary<int, IntersectionSignalCoordinator> coordOf;
        static IntersectionSignalCoordinator FindCoordinator(int approach)
        {
            if (coordOf == null || coordOf.Count == 0)
            {
                coordOf = new Dictionary<int, IntersectionSignalCoordinator>();
                foreach (var co in Object.FindObjectsByType<IntersectionSignalCoordinator>(FindObjectsSortMode.None))
                    if (co.approaches != null) foreach (int a in co.approaches) coordOf[a] = co;
            }
            return coordOf.TryGetValue(approach, out var c) ? c : null;
        }

        // Remaining distance along the network from the car to a target on (segment, along) or at a node.
        static float RouteDistance(RoadNetworkData d, RoadNetwork net, int tSeg, float tAlong, int tNode, Vector3 tPoint)
        {
            var loc = net.PlayerLocation;
            if (!loc.valid || loc.segment < 0) return Vector3.Distance(Flat(net.Player.position), Flat(tPoint));
            var s = d.segments[loc.segment];
            bool towardB = Vector3.Dot(net.Player.forward, loc.tangent) >= 0;
            if (tSeg == loc.segment && (towardB ? tAlong >= loc.along - 1 : tAlong <= loc.along + 1)) return Mathf.Abs(tAlong - loc.along);
            // Dijkstra over junction nodes, starting from the node ahead of the car
            int n = d.nodes.Length;
            if (dist == null || dist.Length != n) { dist = new float[n]; done = new bool[n]; }
            for (int i = 0; i < n; i++) { dist[i] = float.MaxValue; done[i] = false; }
            int startNode = towardB ? s.nodeB : s.nodeA;
            dist[startNode] = towardB ? s.length - loc.along : loc.along;
            for (int iter = 0; iter < n; iter++)
            {
                int u = -1; float best = float.MaxValue;
                for (int i = 0; i < n; i++) if (!done[i] && dist[i] < best) { best = dist[i]; u = i; }
                if (u < 0) break; done[u] = true;
                foreach (var e in d.segments)
                {
                    int v = e.nodeA == u ? e.nodeB : e.nodeB == u ? e.nodeA : -1;
                    if (v < 0 || done[v]) continue;
                    if (dist[u] + e.length < dist[v]) dist[v] = dist[u] + e.length;
                }
            }
            if (tNode >= 0) return dist[tNode] < float.MaxValue ? dist[tNode] : Vector3.Distance(Flat(net.Player.position), Flat(tPoint));
            if (tSeg >= 0)
            {
                var ts = d.segments[tSeg];
                float viaA = dist[ts.nodeA] < float.MaxValue ? dist[ts.nodeA] + tAlong : float.MaxValue;
                float viaB = dist[ts.nodeB] < float.MaxValue ? dist[ts.nodeB] + ts.length - tAlong : float.MaxValue;
                float r = Mathf.Min(viaA, viaB);
                if (r < float.MaxValue) return r;
            }
            return Vector3.Distance(Flat(net.Player.position), Flat(tPoint));
        }

        static bool ProjectOn(RoadSegment s, Vector3 p, out float along)
        {
            along = 0; float best = float.MaxValue; p.y = 0;
            for (int i = 1; i < s.points.Length; i++)
            {
                Vector3 a = s.points[i - 1], b = s.points[i]; a.y = b.y = 0; Vector3 ab = b - a; float l2 = ab.sqrMagnitude; if (l2 < 1e-6f) continue;
                float f = Mathf.Clamp01(Vector3.Dot(p - a, ab) / l2); float dd = (p - (a + ab * f)).sqrMagnitude;
                if (dd < best) { best = dd; along = s.along[i - 1] + f * Mathf.Sqrt(l2); }
            }
            return best < 25f * 25f;
        }
    }
}

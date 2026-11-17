using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace DesertDrive.RoadRules
{
    public struct RoadLocation
    {
        public bool valid;
        public int segment;
        public float along;
        public float lateral;        // signed offset from the centreline, positive = right of the A->B tangent
        public Vector3 tangent;      // A->B direction at this point
        public bool inJunction;
        public int nearNode;
    }

    // Cached player-vehicle state shared by every rule monitor (one read per frame, no scene searches).
    public struct PlayerState
    {
        public Vector3 position, front, forward, right, velocity;
        public float speedKmh, speedMs;
        public int indicator;        // -1 left, 0 off, 1 right
        public float lastLeftIndicatorTime, lastRightIndicatorTime;
        public bool running, paused;
    }

    [DefaultExecutionOrder(-60)]
    public class RoadNetwork : MonoBehaviour
    {
        public static RoadNetwork Instance { get; private set; }
        public RoadNetworkData data;
        public RoadRulesConfig config;
        public DrivingSimulator simulator;

        public PlayerState Player;
        public RoadLocation PlayerLocation;
        public int CurrentSpeedLimit { get; private set; } = 40;

        const float Cell = 25f;
        readonly Dictionary<long, List<int>> grid = new Dictionary<long, List<int>>(); // packed (segment<<16 | sampleIndex)
        FieldInfo indicatorField, runningField, pausedField;

        void Awake()
        {
            Instance = this;
            if (!simulator) simulator = FindFirstObjectByType<DrivingSimulator>();
            var t = typeof(DrivingSimulator);
            const BindingFlags bf = BindingFlags.NonPublic | BindingFlags.Instance;
            indicatorField = t.GetField("indicator", bf);
            runningField = t.GetField("running", bf);
            pausedField = t.GetField("paused", bf);
            BuildGrid();
        }

        void BuildGrid()
        {
            grid.Clear();
            if (!data) return;
            for (int s = 0; s < data.segments.Length; s++)
            {
                var pts = data.segments[s].points;
                for (int i = 1; i < pts.Length; i++)
                {
                    float r = data.segments[s].halfWidth + 8;
                    Vector3 a = pts[i - 1], b = pts[i];
                    int x0 = Mathf.FloorToInt((Mathf.Min(a.x, b.x) - r) / Cell), x1 = Mathf.FloorToInt((Mathf.Max(a.x, b.x) + r) / Cell);
                    int z0 = Mathf.FloorToInt((Mathf.Min(a.z, b.z) - r) / Cell), z1 = Mathf.FloorToInt((Mathf.Max(a.z, b.z) + r) / Cell);
                    for (int x = x0; x <= x1; x++)
                        for (int z = z0; z <= z1; z++)
                        {
                            long key = ((long)x << 32) ^ (uint)z;
                            if (!grid.TryGetValue(key, out var list)) grid[key] = list = new List<int>();
                            list.Add((s << 16) | i);
                        }
                }
            }
        }

        public RoadLocation Locate(Vector3 p)
        {
            var loc = new RoadLocation { valid = false, nearNode = -1 };
            if (!data) return loc;
            long key = ((long)Mathf.FloorToInt(p.x / Cell) << 32) ^ (uint)Mathf.FloorToInt(p.z / Cell);
            if (!grid.TryGetValue(key, out var list)) return loc;
            float best = float.MaxValue;
            p.y = 0;
            foreach (int packed in list)
            {
                int s = packed >> 16, i = packed & 0xffff;
                var seg = data.segments[s];
                Vector3 a = seg.points[i - 1], b = seg.points[i];
                a.y = b.y = 0;
                Vector3 ab = b - a;
                float f = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
                Vector3 q = a + ab * f;
                float d = (p - q).magnitude - seg.halfWidth;
                if (d < best)
                {
                    best = d;
                    Vector3 tan = ab.normalized;
                    loc.valid = true;
                    loc.segment = s;
                    loc.along = seg.along[i - 1] + f * ab.magnitude;
                    loc.tangent = tan;
                    loc.lateral = Vector3.Dot(p - q, Vector3.Cross(Vector3.up, tan));
                }
            }
            if (!loc.valid) return loc;
            for (int n = 0; n < data.nodes.Length; n++)
            {
                var node = data.nodes[n];
                if (node.junctionRadius <= 0) continue;
                Vector3 np = node.position; np.y = 0;
                if ((np - p).sqrMagnitude < node.junctionRadius * node.junctionRadius) { loc.inJunction = true; loc.nearNode = n; break; }
            }
            return loc;
        }

        public float MedianHalfAt(RoadSegment seg, float along) =>
            along >= seg.medianStart && along <= seg.medianEnd ? seg.medianHalfWidth : 0.12f;

        void Update()
        {
            if (!simulator || !simulator.vehicle) return;
            var rb = simulator.vehicle;
            var t = rb.transform;
            Player.position = rb.position;
            Player.forward = Vector3.ProjectOnPlane(t.forward, Vector3.up).normalized;
            Player.right = Vector3.Cross(Vector3.up, Player.forward);
            Player.front = Player.position + Player.forward * (config ? config.vehicleHalfLength : 2.5f);
            Player.velocity = rb.linearVelocity;
            Player.speedMs = Vector3.ProjectOnPlane(rb.linearVelocity, Vector3.up).magnitude;
            Player.speedKmh = Player.speedMs * 3.6f;
            Player.indicator = indicatorField != null ? (int)indicatorField.GetValue(simulator) : 0;
            if (Player.indicator == -1) Player.lastLeftIndicatorTime = Time.time;
            if (Player.indicator == 1) Player.lastRightIndicatorTime = Time.time;
            Player.running = runningField != null && (bool)runningField.GetValue(simulator);
            Player.paused = pausedField != null && (bool)pausedField.GetValue(simulator);
            PlayerLocation = Locate(Player.position);
            if (PlayerLocation.valid && !PlayerLocation.inJunction)
                CurrentSpeedLimit = data.segments[PlayerLocation.segment].speedLimitKmh;
        }

        // Signed distance of the vehicle front past an approach stop line and its lateral position in the inbound lanes.
        public static void ApproachFrame(Approach a, Vector3 point, out float pastLine, out float lateral)
        {
            Vector3 d = point - a.stopPoint; d.y = 0;
            pastLine = Vector3.Dot(d, a.travelDir);
            lateral = Vector3.Dot(d, a.rightDir);
        }

        public bool PlayerInApproachLanes(Approach a, float lateralTolerance = 1.2f)
        {
            ApproachFrame(a, Player.front, out _, out float lat);
            return lat > -lateralTolerance && lat < a.carriageWidth + lateralTolerance && Vector3.Dot(Player.forward, a.travelDir) > 0.5f;
        }
    }
}

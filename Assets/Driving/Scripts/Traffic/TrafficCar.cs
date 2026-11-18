using System.Collections.Generic;
using DesertDrive.RoadRules;
using UnityEngine;

namespace DesertDrive
{
    // One lightweight AI car following a fixed lane loop (precomputed polyline). Kinematic movement, no
    // pathfinding. Obeys signals (incl. mid-block pedestrian signals) on its approaches, keeps a safe gap to
    // the player and to other AI cars, slows for bends. Simulates at reduced rate when far from the player.
    public class TrafficCar : MonoBehaviour
    {
        public float cruiseKmh = 40f;
        public List<Vector3> path = new List<Vector3>();
        public List<float> pathAlong = new List<float>();
        public List<Gate> gates = new List<Gate>();       // stop lines on the loop (signal approaches)
        public float startAlong;

        [System.Serializable]
        public struct Gate { public float along; public int approach; public IntersectionSignalCoordinator coordinator; }

        public float SpeedMs { get; private set; }
        public float Along => along;
        public float Length => length;
        float along, length, accum;
        Rigidbody body;
        static readonly List<TrafficCar> all = new List<TrafficCar>();
        public static IReadOnlyList<TrafficCar> All => all;
        AudioSource engine;

        void OnEnable() { all.Add(this); }
        void OnDisable() { all.Remove(this); }

        void Start()
        {
            length = pathAlong.Count > 0 ? pathAlong[pathAlong.Count - 1] : 0;
            along = startAlong;
            body = GetComponent<Rigidbody>();
            Place(along);
            engine = GetComponentInChildren<AudioSource>();
            DrivingSimulator.RestartListeners += ResetPose;
        }

        void OnDestroy() { DrivingSimulator.RestartListeners -= ResetPose; }

        void ResetPose() { along = startAlong; SpeedMs = 0; Place(along); }

        Vector3 PointAt(float a, out Vector3 tangent)
        {
            a = Mathf.Repeat(a, length);
            int lo = 0, hi = pathAlong.Count - 1;
            while (hi - lo > 1) { int mid = (lo + hi) / 2; if (pathAlong[mid] <= a) lo = mid; else hi = mid; }
            float f = Mathf.InverseLerp(pathAlong[lo], pathAlong[hi], a);
            tangent = (path[hi] - path[lo]).normalized;
            return Vector3.Lerp(path[lo], path[hi], f);
        }

        void Place(float a)
        {
            if (length <= 0) return;
            Vector3 p = PointAt(a, out var t);
            Vector3 p2 = PointAt(a + 2.5f, out _);
            Vector3 fwd = (p2 - p); fwd.y = 0;
            if (fwd.sqrMagnitude < 1e-4f) fwd = t;
            var rot = Quaternion.LookRotation(fwd.normalized, Vector3.up);
            if (body) { body.MovePosition(p); body.MoveRotation(rot); } else transform.SetPositionAndRotation(p, rot);
        }

        void FixedUpdate()
        {
            if (length <= 0) return;
            var net = RoadNetwork.Instance;
            Vector3 player = net ? net.Player.position : Vector3.zero;
            float dist = Vector3.Distance(player, transform.position);
            // reduced simulation detail far away
            accum += Time.fixedDeltaTime;
            int every = dist > 300 ? 4 : dist > 150 ? 2 : 1;
            if (Time.frameCount % every != 0 && dist > 150) return;
            float dt = accum; accum = 0;

            float target = cruiseKmh / 3.6f;
            // bends: look ahead and slow for sharp direction changes
            PointAt(along, out var t0); PointAt(along + 14f, out var t1);
            float bend = Vector3.Angle(t0, t1);
            if (bend > 20) target = Mathf.Min(target, Mathf.Lerp(cruiseKmh, 18f, Mathf.InverseLerp(20, 80, bend)) / 3.6f);
            // stop lines
            foreach (var g in gates)
            {
                float d = Mathf.Repeat(g.along - along, length);
                if (d > 60) continue;
                var st = g.coordinator ? g.coordinator.StateForApproach(g.approach) : SignalState.Green;
                if (st == SignalState.Green) continue;
                float need = SpeedMs * SpeedMs / (2 * 3.4f);
                if (st == SignalState.Amber && d < need) continue;            // too close to stop safely: proceed
                if (g.coordinator && d < 40) g.coordinator.RegisterVehicleDemand(g.approach);
                target = Mathf.Min(target, Mathf.Sqrt(2 * 2.5f * Mathf.Max(0, d - 3.5f)));
            }
            // safe gap to the player and to other AI cars ahead in our lane
            Vector3 fwd = transform.forward;
            float gapTarget = target;
            if (net)
            {
                Vector3 rel = player - transform.position; rel.y = 0;
                float ahead = Vector3.Dot(rel, fwd), side = Vector3.Dot(rel, transform.right);
                if (ahead > 0 && ahead < 40 && Mathf.Abs(side) < 2.4f) gapTarget = Mathf.Min(gapTarget, Mathf.Sqrt(2 * 3f * Mathf.Max(0, ahead - 8f)));
            }
            foreach (var o in all)
            {
                if (o == this) continue;
                Vector3 rel = o.transform.position - transform.position; rel.y = 0;
                float ahead = Vector3.Dot(rel, fwd), side = Vector3.Dot(rel, transform.right);
                if (ahead > 0 && ahead < 35 && Mathf.Abs(side) < 2.4f && Vector3.Dot(o.transform.forward, fwd) > .3f)
                    gapTarget = Mathf.Min(gapTarget, Mathf.Sqrt(2 * 3f * Mathf.Max(0, ahead - 8f)));
            }
            target = Mathf.Min(target, gapTarget);
            float accel = target > SpeedMs ? 1.8f : 4.5f;
            SpeedMs = Mathf.MoveTowards(SpeedMs, target, accel * dt);
            along = Mathf.Repeat(along + SpeedMs * dt, length);
            Place(along);
            if (engine) { engine.pitch = .8f + SpeedMs / 14f; engine.volume = .5f + SpeedMs / 30f; }
        }
    }
}

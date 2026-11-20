using System.Collections.Generic;
using Tatweer.RoadRules;
using UnityEngine;

namespace Tatweer
{
    // One lightweight AI car following a fixed lane loop (precomputed polyline). Kinematic movement, no pathfinding.
    // Road rules: stops for red, and for amber when it can; treats a light that is about to change for the player
    // as red; keeps a safe gap; slows for bends.
    // Player safety (never drive into the player, from any direction):
    //  1. predictive conflict check - its own path vs the player's predicted motion for the next few seconds;
    //  2. junction rule - never enters a junction the player is in or about to enter;
    //  3. awareness bubble - slows when the player is near and stops if closing;
    //  4. emergency stop - instant (kinematic) stop if contact is imminent.
    //  5. during the scored traffic-light / stop-sign instructions it holds back from those junctions.
    public class TrafficCar : MonoBehaviour
    {
        public float cruiseKmh = 40f;
        public List<Vector3> path = new List<Vector3>();
        public List<float> pathAlong = new List<float>();
        public List<Gate> gates = new List<Gate>();       // stop lines on the loop (signal approaches)
        public List<Junction> junctions = new List<Junction>();
        public float startAlong;
        public float halfLength = 2.4f, halfWidth = 1.0f;

        [System.Serializable]
        public struct Gate { public float along; public int approach; public IntersectionSignalCoordinator coordinator; }
        [System.Serializable]
        public struct Junction { public int node; public float entryAlong, exitAlong; public Vector3 centre; public float radius; }

        public float SpeedMs { get; private set; }
        public float Along => along;
        public float Length => length;
        public string HoldReason { get; private set; } = "";
        public int EmergencyStops { get; private set; }
        float along, length, accum;
        Rigidbody body;
        static readonly List<TrafficCar> all = new List<TrafficCar>();
        public static IReadOnlyList<TrafficCar> All => all;
        AudioSource engine; float enginePitch = 1f;
        const float PlayerHalfLength = 2.6f, PlayerHalfWidth = 1.05f;
        const float IdmA = 1.9f, IdmB = 2.6f, IdmS0 = 2f, IdmT = 1.2f;   // Intelligent Driver Model (GITEXVR values)

        void OnEnable() { all.Add(this); }
        void OnDisable() { all.Remove(this); }

        void Start()
        {
            length = pathAlong.Count > 0 ? pathAlong[pathAlong.Count - 1] : 0;
            along = startAlong;
            body = GetComponent<Rigidbody>();
            Place(along);
            engine = GetComponentInChildren<AudioSource>();
            if (engine)
            {
                // heard from inside a closed car: muffled, quieter, ducked under the instructor, and never eight
                // identical loops in phase
                if (!engine.GetComponent<AudioLowPassFilter>()) engine.gameObject.AddComponent<AudioLowPassFilter>().cutoffFrequency = 1500f;
                engine.minDistance = 2f; engine.maxDistance = 35f;
                enginePitch = Random.Range(.85f, 1.12f);
                if (engine.clip) engine.time = Random.Range(0f, engine.clip.length * .9f);
            }
            DrivingSimulator.RestartListeners += ResetPose;
        }

        void OnDestroy() { DrivingSimulator.RestartListeners -= ResetPose; }

        void ResetPose() { along = startAlong; SpeedMs = 0; Place(along); }

        public Vector3 PointAt(float a, out Vector3 tangent)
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

        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }

        void FixedUpdate()
        {
            if (length <= 0) return;
            var net = RoadNetwork.Instance;
            bool playerActive = net && net.simulator && net.simulator.vehicle;
            Vector3 pPos = playerActive ? Flat(net.Player.position) : new Vector3(1e6f, 0, 1e6f);
            Vector3 pVel = playerActive ? Flat(net.Player.velocity) : Vector3.zero;
            Vector3 pFwd = playerActive ? net.Player.forward : Vector3.forward;
            float dist = Vector3.Distance(pPos, Flat(transform.position));
            // reduced simulation detail far away (never near the player)
            accum += Time.fixedDeltaTime;
            int every = dist > 300 ? 4 : dist > 180 ? 2 : 1;
            if (every > 1 && Time.frameCount % every != 0) return;
            float dt = accum; accum = 0;
            HoldReason = "";

            float target = cruiseKmh / 3.6f;
            PointAt(along, out var t0); PointAt(along + 14f, out var t1);
            float bend = Vector3.Angle(t0, t1);
            if (bend > 20) target = Mathf.Min(target, Mathf.Lerp(cruiseKmh, 18f, Mathf.InverseLerp(20, 80, bend)) / 3.6f);

            // ---- traffic lights (incl. lights that are about to change in favour of the player)
            foreach (var g in gates)
            {
                float d = Mathf.Repeat(g.along - along, length);
                if (d > 70) continue;
                var co = g.coordinator;
                var st = co ? co.StateForApproach(g.approach) : SignalState.Green;
                bool changingForPlayer = co && co.PlayerRequestApproach >= 0 && co.PlayerRequestApproach != g.approach;
                if (st == SignalState.Green && !changingForPlayer) continue;
                float need = SpeedMs * SpeedMs / (2 * 3.4f);
                if (st != SignalState.Red && d < need) continue;                    // too close to stop safely: clear the junction
                if (co && d < 40) co.RegisterVehicleDemand(g.approach);
                target = Mathf.Min(target, StopSpeed(d - 3.5f, 2.5f)); HoldReason = "light";
            }

            // ---- junction rule + scored-instruction hold zones
            var im = InstructionManager.Instance;
            int holdNode = -1;
            if (im && im.route && im.Current >= 0)
            {
                var step = im.route.steps[im.Current];
                if (step.kind == InstructionKind.StopAtRedLight || step.kind == InstructionKind.StopSignTurn) holdNode = step.node;
            }
            foreach (var j in junctions)
            {
                float dEntry = Mathf.Repeat(j.entryAlong - along, length);
                bool inside = Mathf.Repeat(along - j.entryAlong, length) < Mathf.Repeat(j.exitAlong - j.entryAlong, length);
                if (inside || dEntry > 90) continue;
                bool hold = false;
                // the player is in the junction, or heading into it within ~5 s
                Vector3 rel = Flat(j.centre) - pPos;
                float pr = rel.magnitude, closing = Vector3.Dot(pVel, rel.normalized);
                if (pr < j.radius + 4f) hold = true;
                else if (closing > .5f && (pr - j.radius) / closing < 5f && pr < 80f) hold = true;
                // scored instruction at this junction while the player is close: keep well clear of it
                if (j.node == holdNode && pr < 160f && dEntry < 90f) hold = true;
                if (hold) { target = Mathf.Min(target, StopSpeed(dEntry - 6f, 2.5f)); HoldReason = "junction"; }
            }

            // ---- predictive conflict check against the player (any direction)
            if (playerActive && dist < 70f)
            {
                float tHorizon = 4f;
                float aiSpeed = Mathf.Max(SpeedMs, 2f);
                Vector3 pRight = Vector3.Cross(Vector3.up, pFwd);
                for (float tt = 0; tt <= tHorizon; tt += .25f)
                {
                    Vector3 aiP = Flat(PointAt(along + aiSpeed * tt, out var aiT));
                    aiT = Flat(aiT).normalized; Vector3 aiR = Vector3.Cross(Vector3.up, aiT);
                    Vector3 plP = pPos + pVel * tt;
                    Vector3 d = plP - aiP;
                    // player footprint projected on the AI car's axes
                    float plLon = Mathf.Abs(Vector3.Dot(pFwd, aiT)) * PlayerHalfLength + Mathf.Abs(Vector3.Dot(pRight, aiT)) * PlayerHalfWidth;
                    float plLat = Mathf.Abs(Vector3.Dot(pFwd, aiR)) * PlayerHalfLength + Mathf.Abs(Vector3.Dot(pRight, aiR)) * PlayerHalfWidth;
                    bool overlap = Mathf.Abs(Vector3.Dot(d, aiT)) < halfLength + plLon + 1.5f && Mathf.Abs(Vector3.Dot(d, aiR)) < halfWidth + plLat + .7f;
                    if (overlap)
                    {
                        float conflictAlong = aiSpeed * tt;
                        target = Mathf.Min(target, StopSpeed(conflictAlong - (halfLength + PlayerHalfLength + 3f), 3.5f));
                        HoldReason = "player path";
                        break;
                    }
                }
                // awareness bubble: slow down when the player is close in front or beside
                Vector3 relP = pPos - Flat(transform.position);
                float ahead = Vector3.Dot(relP, transform.forward);
                if (ahead > -2f && relP.magnitude < 14f && Mathf.Abs(Vector3.Dot(relP, transform.right)) < 4.5f) target = Mathf.Min(target, 2.5f);
                // emergency stop: contact imminent while moving toward the player
                bool imminent = ahead > 0 && Mathf.Abs(Vector3.Dot(relP, transform.right)) < halfWidth + PlayerHalfWidth + .8f && ahead < halfLength + PlayerHalfLength + 2.5f;
                if (imminent && SpeedMs > 0) { SpeedMs = 0; target = 0; EmergencyStops++; HoldReason = "emergency"; }
            }

            // ---- other AI cars: Intelligent Driver Model behind a same-direction leader (smooth 1.2 s time gap),
            // plus a hard stop for anything crossing close in front (any direction).
            float idmTarget = float.MaxValue;
            foreach (var o in all)
            {
                if (o == this) continue;
                Vector3 rel = Flat(o.transform.position - transform.position);
                if (rel.sqrMagnitude > 70 * 70) continue;
                float aheadO = Vector3.Dot(rel, transform.forward), sideO = Vector3.Dot(rel, transform.right);
                bool sameDir = Vector3.Dot(o.transform.forward, transform.forward) > .3f;
                if (aheadO > 0 && aheadO < 60 && Mathf.Abs(sideO) < 2.2f && sameDir)
                {
                    float gap = Mathf.Max(.1f, aheadO - halfLength - o.halfLength);
                    float vLead = o.SpeedMs * Mathf.Max(0, Vector3.Dot(o.transform.forward, transform.forward));
                    float v0 = Mathf.Max(1f, cruiseKmh / 3.6f), dv = SpeedMs - vLead;
                    float sStar = IdmS0 + Mathf.Max(0, SpeedMs * IdmT + SpeedMs * dv / (2 * Mathf.Sqrt(IdmA * IdmB)));
                    float acc = IdmA * (1 - Mathf.Pow(SpeedMs / v0, 4) - (sStar / gap) * (sStar / gap));
                    idmTarget = Mathf.Min(idmTarget, Mathf.Max(0, SpeedMs + Mathf.Max(acc, -8f) * Mathf.Max(dt, .02f) * 3f));
                    if (gap < IdmS0 * .6f) idmTarget = 0;
                }
                else if (aheadO > 0 && aheadO < 12 && Mathf.Abs(sideO) < 3f) target = Mathf.Min(target, StopSpeed(aheadO - 6f, 3f));
            }
            if (idmTarget < float.MaxValue) target = Mathf.Min(target, idmTarget);

            float accel = target > SpeedMs ? 1.8f : 5f;
            SpeedMs = Mathf.MoveTowards(SpeedMs, Mathf.Max(0, target), accel * dt);
            along = Mathf.Repeat(along + SpeedMs * dt, length);
            Place(along);
            if (engine)
            {
                float g = AmbientAudio.Instance ? AmbientAudio.Instance.TrafficGain : 1f;
                engine.pitch = enginePitch * (.8f + SpeedMs / 24f);
                engine.volume = (.10f + SpeedMs / 90f) * g;
            }
        }

        static float StopSpeed(float distance, float decel) => Mathf.Sqrt(2 * decel * Mathf.Max(0, distance));

        // Editor test: put the car at a distance along its loop with a given speed.
        public void TestPlace(float a, float speedMs)
        {
            along = Mathf.Repeat(a, length); SpeedMs = speedMs;
            Vector3 p = PointAt(along, out var t); Vector3 p2 = PointAt(along + 2.5f, out _);
            Vector3 f = Flat(p2 - p); if (f.sqrMagnitude < 1e-4f) f = t;
            var rot = Quaternion.LookRotation(f.normalized, Vector3.up);
            if (body) { body.position = p; body.rotation = rot; }
            transform.SetPositionAndRotation(p, rot);
        }

        // Editor test: true while within the junction band of the given node.
        public bool InsideJunction(int node)
        {
            foreach (var j in junctions)
                if (j.node == node && Mathf.Repeat(along - j.entryAlong, length) < Mathf.Repeat(j.exitAlong - j.entryAlong, length)) return true;
            return false;
        }
    }
}

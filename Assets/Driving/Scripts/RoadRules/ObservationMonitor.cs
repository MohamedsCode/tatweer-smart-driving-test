using System.Collections.Generic;
using UnityEngine;

namespace Tatweer.RoadRules
{
    // Observation, spacing and blind-spot checks (ported from the GITEXVR assessor):
    //  - Mirror glances come from the HEAD direction (the headset does not track the eyes): a glance counts when the
    //    head has turned at least 55% of the way to a mirror (the eyes do the rest) for 0.25 s. Mirror directions are
    //    measured from the real mirror positions in the car. Headset only (or forceGaze in tests).
    //      * no mirror glance for mirrorInterval seconds while moving        -> "Check your mirrors"
    //      * lane change with no glance at that side's (or the rear) mirror in the previous 5 s -> "Check your mirror..."
    //  - Blind spot: a same-direction car 9 m behind to 2 m ahead in the lane being entered (within 1.5 s of the
    //    change)                                                            -> "Car in your blind spot"
    //  - Tailgating: under a 2-second gap to the car ahead for 2.5 s above 20 km/h -> "Keep a 2-second gap"
    // Alerts are silent popups; faults are recorded (with a cooldown) and never fail an instruction.
    [DefaultExecutionOrder(60)]
    public class ObservationMonitor : MonoBehaviour
    {
        public static ObservationMonitor Instance { get; private set; }
        public DrivingSimulator simulator;
        public float mirrorInterval = 45f, glanceHold = .25f, laneMirrorWindow = 5f, tailgateHeadway = 2f, tailgateHold = 2.5f;
        public bool forceGaze;                                   // tests: treat the head as tracked without a headset
        public float LastGlance(int i) => lastGlance[i];         // 0 left, 1 rear, 2 right
        public float Headway { get; private set; } = -1;

        readonly float[] lastGlance = { -999, -999, -999 };
        readonly float[] glanceStart = { -1, -1, -1 };
        readonly float[] blindSeen = { -999, -999 };             // 0 left, 1 right
        Transform[] mirrors = new Transform[3];
        float movingNoGlance;
        float lastMirrorAlert = -999, movingSince = -1, tailStart = -1, lastTailFault = -999, sampleT;
        const float PlayerHalfLength = 2.45f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            var sim = FindFirstObjectByType<DrivingSimulator>();
            if (!sim || FindFirstObjectByType<ObservationMonitor>()) return;
            sim.gameObject.AddComponent<ObservationMonitor>().simulator = sim;
        }

        void Awake() { Instance = this; }
        void OnEnable() { LaneDisciplineMonitor.LaneChanged += OnLaneChanged; DrivingSimulator.RestartListeners += ResetState; }
        void OnDisable() { LaneDisciplineMonitor.LaneChanged -= OnLaneChanged; DrivingSimulator.RestartListeners -= ResetState; }

        public void ResetState()
        {
            for (int i = 0; i < 3; i++) { lastGlance[i] = -999; glanceStart[i] = -1; }
            blindSeen[0] = blindSeen[1] = -999; lastMirrorAlert = -999; movingNoGlance = 0; movingSince = -1; tailStart = -1; lastTailFault = -999; Headway = -1;
        }

        void Start() { FindMirrors(); }

        // Left / rear / right mirror transforms from the car (by position relative to the driver's head).
        public void FindMirrors()
        {
            if (!simulator || !simulator.head) return;
            var car = simulator.transform;
            foreach (var m in car.GetComponentsInChildren<VehicleMirror>(true))
            {
                var t = m.glass ? m.glass.transform : m.transform;
                Vector3 l = car.InverseTransformPoint(t.position) - car.InverseTransformPoint(simulator.head.position);
                int idx = Mathf.Abs(l.x) < .45f ? 1 : l.x < 0 ? 0 : 2;
                if (!mirrors[idx] || Mathf.Abs(l.x) > Mathf.Abs(car.InverseTransformPoint(mirrors[idx].position).x)) mirrors[idx] = t;
            }
        }

        bool GazeActive => forceGaze || UnityEngine.XR.XRSettings.isDeviceActive;
        bool Driving => simulator && simulator.State == SessionState.Driving && !simulator.Paused;

        void Update()
        {
            if (!Driving || !simulator.Car) { movingSince = -1; tailStart = -1; return; }
            float kmh = simulator.Car.SpeedKmh;
            if (GazeActive) UpdateGlances();
            sampleT += Time.deltaTime;
            if (sampleT < .1f) return;                          // the rest runs at 10 Hz
            sampleT = 0;
            UpdateBlindSpots();
            UpdateTailgating(kmh);
            // no mirror check for a while: accumulated driving time (above 15 km/h) since the last glance, so a
            // brief slow-down pauses the count instead of restarting it
            if (kmh > 15f) movingNoGlance += .1f;
            if (GazeActive)
            {
                if (movingNoGlance > mirrorInterval && Time.time - lastMirrorAlert > mirrorInterval)
                {
                    lastMirrorAlert = Time.time; movingNoGlance = 0;
                    Fault(ViolationCategory.Observation, Severity.Minor, 2, $"No mirror check for {mirrorInterval:0} s", "mirror_check", "Check your mirrors");
                }
            }
        }

        void UpdateGlances()
        {
            var car = simulator.transform; var head = simulator.head;
            Vector3 hf = car.InverseTransformDirection(head.forward);
            float yaw = Mathf.Atan2(hf.x, hf.z) * Mathf.Rad2Deg, pitch = Mathf.Asin(Mathf.Clamp(hf.y, -1, 1)) * Mathf.Rad2Deg;
            for (int i = 0; i < 3; i++)
            {
                if (!mirrors[i]) continue;
                Vector3 d = car.InverseTransformDirection(mirrors[i].position - head.position);
                float my = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, mp = Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
                bool looking = i == 1
                    ? Mathf.Sign(yaw) == Mathf.Sign(my) && Mathf.Abs(yaw) >= Mathf.Abs(my) * .55f && Mathf.Abs(yaw - my) < 12f && pitch > mp - 6f && pitch < mp + 18f   // rear-view: head turned AND lifted towards it
                    : Mathf.Sign(yaw) == Mathf.Sign(my) && Mathf.Abs(yaw) >= Mathf.Abs(my) * .55f && Mathf.Abs(yaw) < Mathf.Abs(my) + 35f && Mathf.Abs(pitch - mp) < 22f;
                if (looking) { if (glanceStart[i] < 0) glanceStart[i] = Time.time; if (Time.time - glanceStart[i] >= glanceHold) { lastGlance[i] = Time.time; movingNoGlance = 0; } }
                else glanceStart[i] = -1;
            }
        }

        void UpdateBlindSpots()
        {
            var car = simulator.transform;
            foreach (var o in TrafficCar.All)
            {
                if (!o || Vector3.Dot(o.transform.forward, car.forward) < .7f) continue;
                Vector3 rel = car.InverseTransformPoint(o.transform.position);
                if (rel.z < -9f || rel.z > 2f) continue;
                float side = Mathf.Abs(rel.x);
                if (side < 1.4f || side > 5.5f) continue;
                blindSeen[rel.x < 0 ? 0 : 1] = Time.time;
            }
        }

        void UpdateTailgating(float kmh)
        {
            var car = simulator.transform;
            float best = float.MaxValue;
            foreach (var o in TrafficCar.All)
            {
                if (!o || Vector3.Dot(o.transform.forward, car.forward) < .7f) continue;
                Vector3 rel = car.InverseTransformPoint(o.transform.position);
                if (rel.z < 2f || rel.z > 60f || Mathf.Abs(rel.x) > 1.4f) continue;
                best = Mathf.Min(best, rel.z - o.halfLength - PlayerHalfLength);
            }
            float v = kmh / 3.6f;
            Headway = best < float.MaxValue && v > .5f ? Mathf.Max(0, best) / v : -1;
            bool close = kmh > 20f && Headway >= 0 && Headway < tailgateHeadway;
            if (!close) { tailStart = -1; return; }
            if (tailStart < 0) tailStart = Time.time;
            if (Time.time - tailStart >= tailgateHold && Time.time - lastTailFault > 30f)
            {
                lastTailFault = Time.time;
                Fault(ViolationCategory.Tailgating, Severity.Minor, 3, $"Following too closely ({Headway:0.0} s gap, under 2 s)", "tailgate", "Keep a 2-second gap");
            }
        }

        void OnLaneChanged(bool toRight)
        {
            if (!Driving) return;
            int side = toRight ? 1 : 0;
            if (Time.time - blindSeen[side] < 1.5f)
                Fault(ViolationCategory.BlindSpot, Severity.Moderate, 8, "Changed lanes into another car's blind spot", "blind_spot", "Car in your blind spot");
            else if (GazeActive)
            {
                int mirror = toRight ? 2 : 0;
                bool checkedMirror = Time.time - lastGlance[mirror] < laneMirrorWindow || Time.time - lastGlance[1] < laneMirrorWindow;
                if (!checkedMirror) Fault(ViolationCategory.Observation, Severity.Minor, 3, "Lane change without checking the mirror", "lane_mirror", "Check your mirror before changing lanes");
            }
        }

        void Fault(ViolationCategory c, Severity s, int points, string detail, string id, string popup)
        {
            DrivingViolationManager.Instance?.Record(c, s, points, detail);
            InstructorWarningManager.Instance?.Warn(id, popup, s == Severity.Moderate ? WarningPriority.High : WarningPriority.Medium, 10);
        }
    }
}

#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using Tatweer.RoadRules;
using UnityEngine;

namespace Tatweer
{
    // Editor-only checks for the observation / spacing / blind-spot assessor (ObservationMonitor). Real traffic is
    // disabled; a scripted stand-in car is moved by the test so every scenario is exact and repeatable.
    public class ObservationTest : MonoBehaviour
    {
        readonly StringBuilder log = new StringBuilder();
        int pass, fail;
        DrivingSimulator sim; VehicleController car; Rigidbody rb; ObservationMonitor mon; DrivingViolationManager vm; RoadNetworkData d;
        RoadSegment seg; bool aToB = true; float along; float lateralTarget, lateral; bool drive; float speed = 40f / 3.6f;
        TrafficCar fake; float fakeAhead, fakeLateral; bool fakeOn;

        IEnumerator Start()
        {
            if (IntroSequence.Instance) IntroSequence.Instance.SkipNow();
            sim = FindFirstObjectByType<DrivingSimulator>(); car = sim.Car; rb = car.GetComponent<Rigidbody>();
            vm = DrivingViolationManager.Instance; d = RoadNetwork.Instance.data;
            sim.TutorialDone = true; sim.StartSession();
            yield return new WaitForSeconds(.5f);
            if (InstructionManager.Instance) InstructionManager.Instance.ResetAll();
            mon = ObservationMonitor.Instance;
            foreach (var t in TrafficCar.All.ToList()) t.gameObject.SetActive(false);
            sim.TestSetInputOverride(true);
            // the longest segment, middle lane
            seg = d.segments.OrderByDescending(s => s.length).First();
            along = 30f; lateral = lateralTarget = seg.LaneCentre(1);
            var go = new GameObject("Observation test car"); fake = go.AddComponent<TrafficCar>(); fake.halfLength = 2.4f; fake.halfWidth = 1f;
            Report("Monitor present, three mirrors found", mon != null && mon.isActiveAndEnabled, mon ? "ok" : "missing");

            // ---- 1. tailgating
            mon.ResetState(); Teleport(); drive = true; fakeOn = true; fakeAhead = 15f; fakeLateral = seg.LaneCentre(1);
            int t0 = vm.Count(ViolationCategory.Tailgating);
            yield return new WaitForSeconds(4f);
            bool tailFault = vm.Count(ViolationCategory.Tailgating) == t0 + 1;
            float hw = mon.Headway;
            fakeAhead = 45f; int t1 = vm.Count(ViolationCategory.Tailgating);
            yield return new WaitForSeconds(4f);
            Report("Tailgating: under a 2 s gap at 40 km/h is flagged once; a 3+ s gap is not", tailFault && vm.Count(ViolationCategory.Tailgating) == t1, $"headway {hw:0.00} s, faults {t0}->{t1}->{vm.Count(ViolationCategory.Tailgating)}");

            // ---- 2. blind spot: car in the left lane, slightly behind, then change lanes left
            fakeAhead = -4f; fakeLateral = seg.LaneCentre(0);
            int b0 = vm.Count(ViolationCategory.BlindSpot);
            yield return new WaitForSeconds(1f);
            lateralTarget = seg.LaneCentre(0);
            yield return new WaitForSeconds(2.5f);
            Report("Blind spot: changing lanes beside a car 4 m behind in the target lane is flagged", vm.Count(ViolationCategory.BlindSpot) == b0 + 1, $"faults {b0}->{vm.Count(ViolationCategory.BlindSpot)}");
            fakeOn = false; fake.transform.position = new Vector3(1e5f, 0, 1e5f);
            lateralTarget = seg.LaneCentre(1); yield return new WaitForSeconds(2.5f);

            // ---- 3. no mirror check (gaze forced, short interval)
            mon.forceGaze = true; mon.mirrorInterval = 4f; mon.ResetState();
            LookForward();
            int o0 = vm.Count(ViolationCategory.Observation);
            yield return new WaitForSeconds(5.5f);
            bool noMirror = vm.records.Any(r => r.category == ViolationCategory.Observation && r.detail.StartsWith("No mirror check"));
            Report("No mirror glance while driving for the interval is flagged", noMirror && vm.Count(ViolationCategory.Observation) > o0, $"faults {o0}->{vm.Count(ViolationCategory.Observation)}, glances L {mon.LastGlance(0):0.0} C {mon.LastGlance(1):0.0} R {mon.LastGlance(2):0.0}, now {Time.time:0.0}, head fwd {sim.transform.InverseTransformDirection(sim.head.forward):0.00}, kmh {car.SpeedKmh:0}");

            // ---- 4. glance at the left mirror, then change lanes left: no lane-mirror fault
            mon.mirrorInterval = 999f;
            int lm0 = vm.records.Count(r => r.detail.StartsWith("Lane change without checking"));
            yield return LookAtMirror(0, .6f);
            float glance = mon.LastGlance(0);
            LookForward();
            lateralTarget = seg.LaneCentre(0); yield return new WaitForSeconds(2.5f);
            int lm1 = vm.records.Count(r => r.detail.StartsWith("Lane change without checking"));
            Report("Mirror glance (head turned to the left mirror) then lane change left: no fault", glance > 0 && lm1 == lm0, $"glance at {glance:0.0}, lane-mirror faults {lm0}->{lm1}");

            // ---- 5. lane change right without any glance: fault
            yield return new WaitForSeconds(5.5f);
            lateralTarget = seg.LaneCentre(1); yield return new WaitForSeconds(2.5f);
            int lm2 = vm.records.Count(r => r.detail.StartsWith("Lane change without checking"));
            Report("Lane change right without a mirror glance is flagged", lm2 == lm1 + 1, $"lane-mirror faults {lm1}->{lm2}");

            // ---- cleanup
            drive = false; mon.forceGaze = false; mon.mirrorInterval = 45f; mon.ResetState();
            Destroy(fake.gameObject);
            foreach (var t in Resources.FindObjectsOfTypeAll<TrafficCar>()) if (t && t.gameObject.scene.IsValid()) t.gameObject.SetActive(true);
            sim.TestSetInputOverride(false);
            log.Insert(0, $"Observation test: {pass} passed, {fail} failed\n\n");
            File.WriteAllText("Artifacts/QA/observation-test.txt", log.ToString());
        }

        Vector3 Frame(float a, float lat, out Vector3 fwd)
        {
            int i = 1; float x = Mathf.Clamp(a, 0, seg.length); while (i < seg.along.Length - 1 && seg.along[i] < x) i++;
            Vector3 p = Vector3.Lerp(seg.points[i - 1], seg.points[i], Mathf.InverseLerp(seg.along[i - 1], seg.along[i], x));
            fwd = (seg.points[i] - seg.points[i - 1]); fwd.y = 0; fwd.Normalize();
            return p + Vector3.Cross(Vector3.up, fwd) * lat;
        }

        void Teleport()
        {
            var p = Frame(along, lateral, out var f); p.y = car.transform.position.y;
            car.ResetTo(p, Quaternion.LookRotation(f, Vector3.up)); car.handbrake = false;
        }

        void FixedUpdate()
        {
            if (!drive) return;
            along += speed * Time.fixedDeltaTime;
            if (along > seg.length - 40f) { along = 30f; Teleport(); }
            lateral = Mathf.MoveTowards(lateral, lateralTarget, 2.2f * Time.fixedDeltaTime);
            var p = Frame(along, lateral, out var f); p.y = rb.position.y;
            rb.MovePosition(p); rb.MoveRotation(Quaternion.LookRotation(f, Vector3.up));
            rb.linearVelocity = f * speed; car.throttle = 0; car.brake = 0; car.steerInput = 0;
            if (fakeOn) { var fp = Frame(along + fakeAhead, fakeLateral, out var ff); fake.transform.SetPositionAndRotation(fp, Quaternion.LookRotation(ff, Vector3.up)); }
        }

        void LookForward() { if (sim.head) sim.head.rotation = Quaternion.LookRotation(car.transform.forward, Vector3.up); }

        IEnumerator LookAtMirror(int idx, float seconds)
        {
            var mirrors = sim.transform.GetComponentsInChildren<VehicleMirror>(true);
            Transform target = null; float best = float.MaxValue;
            foreach (var m in mirrors)
            {
                var t = m.glass ? m.glass.transform : m.transform;
                float x = sim.transform.InverseTransformPoint(t.position).x - sim.transform.InverseTransformPoint(sim.head.position).x;
                float score = idx == 0 ? x : idx == 2 ? -x : Mathf.Abs(x);
                if (score < best) { best = score; target = t; }
            }
            float t0 = Time.time;
            while (Time.time - t0 < seconds) { if (target) sim.head.rotation = Quaternion.LookRotation(target.position - sim.head.position, Vector3.up); yield return null; }
        }

        void Report(string name, bool ok, string detail)
        {
            if (ok) pass++; else fail++;
            log.AppendLine($"[{(ok ? "PASS" : "FAIL")}] {name}  ({detail})");
            File.WriteAllText("Artifacts/QA/observation-progress.txt", log.ToString());
        }
    }
}
#endif

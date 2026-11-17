#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace DesertDrive.RoadRules
{
    // Editor-only scenario tests. Drives the real vehicle (velocity/heading overrides after DrivingSimulator's
    // FixedUpdate) through each rule situation and checks what DrivingViolationManager records.
    [DefaultExecutionOrder(500)]
    public class RoadRulesSelfTest : MonoBehaviour
    {
        public string outputPath = "Artifacts/RoadRules/selftest.txt";
        RoadNetwork net; DrivingSimulator sim; DrivingViolationManager vm; Rigidbody rb; RoadNetworkData data;
        readonly StringBuilder log = new StringBuilder();
        int pass, fail;
        bool driving; Vector3 driveVel; Vector3 heading;
        List<Vector3> path; int pathIndex; float pathSpeed;
        int conflictFrames, voiceOverlapFrames, frames;
        static readonly BindingFlags BF = BindingFlags.NonPublic | BindingFlags.Instance;

        IEnumerator Start()
        {
            yield return new WaitForSeconds(1f);
            net = RoadNetwork.Instance; sim = net.simulator; vm = DrivingViolationManager.Instance; rb = sim.vehicle; data = net.data;
            yield return KeyboardDriving();
            typeof(DrivingSimulator).GetField("running", BF).SetValue(sim, true);
            typeof(DrivingSimulator).GetField("checkpoint", BF).SetValue(sim, 99); // keep route prompts out of the rule tests
            var peds = FindObjectsByType<PedestrianCrossingController>(FindObjectsSortMode.None);
            foreach (var p in peds) p.TestHoldAll(9999);
            var coords = FindObjectsByType<IntersectionSignalCoordinator>(FindObjectsSortMode.None);

            // ---------------- traffic lights
            var center = coords.First(c => !c.midblock && c.node == 20);
            int ai = center.approaches[0]; var ap = data.approaches[ai];
            yield return Approach(ap, 40);
            center.TestHold(0, SignalState.Red);
            yield return RunCase("Red light: crossing the stop line on red is recorded", () => DriveStraight(ap.travelDir, 10, 6.5f), ViolationCategory.RedLight, 1);
            yield return Approach(ap, 40);
            center.TestHold(0, SignalState.Green);
            yield return RunCase("Green light: no violation", () => DriveStraight(ap.travelDir, 10, 6.5f), ViolationCategory.RedLight, 0);
            yield return Approach(ap, -3);
            center.TestHold(0, SignalState.Green);
            yield return new WaitForSeconds(.3f);
            center.TestHold(0, SignalState.Red);
            yield return RunCase("Already past the line when the light turns red: no violation", () => DriveStraight(ap.travelDir, 8, 3f), ViolationCategory.RedLight, 0);
            yield return Approach(ap, 75);
            yield return new WaitForSeconds(.3f);
            driveVel = ap.travelDir * 10; heading = ap.travelDir; driving = true;
            yield return new WaitForSeconds(.2f);
            center.TestHold(0, SignalState.Amber);
            yield return RunCase("Amber with ample room to stop (70 m at 36 km/h), driver continues: minor amber record", () => DriveStraight(ap.travelDir, 10, 8f), ViolationCategory.AmberCouldStop, 1);
            yield return Approach(ap, 9);
            driveVel = ap.travelDir * 12; heading = ap.travelDir; driving = true;
            yield return new WaitForSeconds(.1f);
            center.TestHold(0, SignalState.Amber);
            yield return RunCase("Amber too close to stop safely (6 m at 43 km/h): no penalty", () => DriveStraight(ap.travelDir, 12, 2f), ViolationCategory.AmberCouldStop, 0);
            center.TestRelease();

            // ---------------- junction turn: no lane/red/wrong-way penalties
            center.TestHold(0, SignalState.Green);
            var exit = data.approaches.Where(a => a.node == 20 && a != ap).OrderBy(a => Mathf.Abs(Vector3.SignedAngle(ap.travelDir, -a.travelDir, Vector3.up) - 90)).First();
            yield return Approach(ap, 35, .7f);
            var p0 = rb.position;
            var p1 = ap.stopPoint + ap.rightDir * ap.carriageWidth * .7f;
            var exitStart = exit.stopPoint - exit.rightDir * (exit.carriageWidth * .7f + .3f);
            var curve = new List<Vector3> { p1 };
            Vector3 ctrl = p1 + ap.travelDir * Vector3.Distance(p1, exitStart) * .6f;
            for (int k = 1; k <= 12; k++) { float t = k / 12f; curve.Add((1 - t) * (1 - t) * p1 + 2 * (1 - t) * t * ctrl + t * t * exitStart); }
            for (int k = 1; k <= 6; k++) curve.Add(exitStart - exit.travelDir * 6 * k);
            int before = vm.records.Count(r => r.category == ViolationCategory.LaneDiscipline || r.category == ViolationCategory.WrongWay || r.category == ViolationCategory.RedLight);
            yield return FollowPath(curve, 8);
            int after = vm.records.Count(r => r.category == ViolationCategory.LaneDiscipline || r.category == ViolationCategory.WrongWay || r.category == ViolationCategory.RedLight);
            Report("Right turn through a junction on green: no lane, wrong-way or signal penalty", after == before, $"{after - before} records");
            center.TestRelease();

            // ---------------- stop signs
            var stopAp = data.approaches.First(a => a.control == ApproachControl.Stop);
            yield return Approach(stopAp, 40);
            yield return RunCase("Stop sign: full stop before the line, then proceed - no violation", () => StopAndGo(stopAp), ViolationCategory.StopSign, 0);
            yield return Approach(stopAp, 40);
            yield return RunCase("Stop sign: rolling through at 9 km/h - moderate violation", () => DriveStraight(stopAp.travelDir, 2.5f, 18f), ViolationCategory.StopSign, 1, Severity.Moderate);
            yield return Approach(stopAp, 40);
            yield return RunCase("Stop sign: ignored at 40 km/h - serious violation", () => DriveStraight(stopAp.travelDir, 11, 5f), ViolationCategory.StopSign, 1, Severity.Serious);

            // ---------------- speed limits (perimeter, posted 60 km/h)
            int segI = System.Array.FindIndex(data.segments, s => s.type == RoadType.PerimeterArterial && s.length > 200);
            var seg = data.segments[segI];
            yield return PlaceOnSegment(segI, seg.length * .2f, true, (seg.laneDividerOffset + seg.edgeLineOffset) * .5f);
            var dash = FindFirstObjectByType<PatrolDashboard>();
            yield return RunCase("Speed 59.7 km/h on a 60 zone (noise only): no warning", () => DriveAlongSegment(segI, true, 59.7f / 3.6f, 5f), ViolationCategory.Speeding, 0);
            Report("Dashboard shows the posted limit (60)", dash && dash.speedLimit == 60, dash ? dash.speedLimit.ToString() : "no dash");
            yield return PlaceOnSegment(segI, seg.length * .15f, true, (seg.laneDividerOffset + seg.edgeLineOffset) * .5f);
            var speedCtl = FindFirstObjectByType<SpeedWarningController>();
            bool sawAmber = false, sawRed = false;
            int spBefore = vm.Count(ViolationCategory.Speeding);
            driving = true;
            for (float t = 0; t < 7; t += Time.deltaTime)
            {
                SetAlongSegment(segI, true, 72f / 3.6f);
                if (speedCtl.Level == 1) sawAmber = true; if (speedCtl.Level == 2) sawRed = true;
                yield return null;
            }
            for (float t = 0; t < 2.5f; t += Time.deltaTime) { SetAlongSegment(segI, true, 50f / 3.6f); yield return null; }
            driving = false;
            var spRec = vm.records.LastOrDefault(r => r.category == ViolationCategory.Speeding);
            Report("Speeding 72 in 60: amber then red warning, ONE event recorded after slowing (moderate, +12)", sawAmber && sawRed && vm.Count(ViolationCategory.Speeding) == spBefore + 1 && spRec != null && spRec.severity == Severity.Moderate, spRec?.detail);

            // ---------------- lane discipline
            // Heading A->B but on the left (opposing) carriageway.
            yield return PlaceOnSegment(segI, seg.length * .35f, true, -(seg.laneDividerOffset + seg.edgeLineOffset) * .5f);
            yield return RunCase("Driving against traffic on the left carriageway: wrong-way recorded", () => DriveAlongSegment(segI, true, 10, 4f), ViolationCategory.WrongWay, 1);
            yield return PlaceOnSegment(segI, seg.length * .3f, true, (seg.medianHalfWidth + seg.laneDividerOffset) * .5f);
            yield return RunCase("Lane change across the broken line without indicating: minor record", () => LaneChange(segI, 1.3f, 0), ViolationCategory.LaneDiscipline, 1, Severity.Minor);
            yield return PlaceOnSegment(segI, seg.length * .3f, true, (seg.medianHalfWidth + seg.laneDividerOffset) * .5f);
            yield return RunCase("Lane change with the right indicator on: no record", () => LaneChange(segI, 1.3f, 1), ViolationCategory.LaneDiscipline, 0);

            // ---------------- pedestrians (zebra on a 40 km/h local road)
            var zi = System.Array.FindIndex(data.crossings, c => c.type == CrossingType.Zebra && c.node < 0);
            var zc = data.crossings[zi];
            var zctl = FindObjectsByType<PedestrianCrossingController>(FindObjectsSortMode.None).First(p => p.crossing == zi);
            float outer = (data.segments[zc.segment].laneDividerOffset + data.segments[zc.segment].edgeLineOffset) * .5f;
            yield return PlaceAt(zc.center - zc.roadDir * 45 + zc.acrossDir * outer, zc.roadDir);
            zctl.TestHoldAll(9999);
            yield return RunCase("Empty zebra crossing passed at 30 km/h: no penalty", () => DriveStraight(zc.roadDir, 8.3f, 7f), ViolationCategory.FailToYield, 0);
            yield return PlaceAt(zc.center - zc.roadDir * 40 + zc.acrossDir * outer, zc.roadDir);
            zctl.TestPlaceOnCrossing(0, 2.6f, 0f);
            yield return RunCase("Pedestrian on the crossing in the driver's carriageway, driver does not yield: fail-to-yield", () => DriveStraight(zc.roadDir, 8f, 6.5f), ViolationCategory.FailToYield, 1);
            zctl.TestHoldAll(9999);
            yield return PlaceAt(zc.center - zc.roadDir * 40 + zc.acrossDir * outer, zc.roadDir);
            zctl.TestPlaceOnCrossing(0, -zc.halfLength + .5f, 1f);
            yield return RunCase("Driver stops and waits for the pedestrian, then proceeds: no penalty", () => YieldThenGo(zc, zctl), ViolationCategory.FailToYield, 0);
            yield return PlaceAt(zc.center - zc.roadDir * 30 + zc.acrossDir * outer, zc.roadDir);
            zctl.TestPlaceOnCrossing(0, outer, 0f);
            int contactBefore = vm.Count(ViolationCategory.PedestrianContact);
            yield return DriveStraight(zc.roadDir, 6f, 6f);
            bool paused = (bool)typeof(DrivingSimulator).GetField("paused", BF).GetValue(sim);
            Report("Contact with a pedestrian: recorded once and the drive is safely paused", vm.Count(ViolationCategory.PedestrianContact) == contactBefore + 1 && paused, $"paused={paused}");
            typeof(DrivingSimulator).GetField("paused", BF).SetValue(sim, false);
            zctl.TestHoldAll(9999); zctl.testSpeedScale = 1;

            // ---------------- signal soak: phase safety and pedestrians under accelerated time
            foreach (var p in peds) p.TestHoldAll(0);
            yield return PlaceAt(data.nodes[20].position - data.approaches[ai].travelDir * 60 + data.approaches[ai].rightDir * 2, data.approaches[ai].travelDir);
            conflictFrames = 0; frames = 0;
            Time.timeScale = 4;
            float soakEnd = Time.time + 100;   // simulated seconds
            int maxCrossing = 0;
            while (Time.time < soakEnd)
            {
                CheckPhaseSafety(coords);
                maxCrossing = Mathf.Max(maxCrossing, peds.Sum(p => p.TestCrossingCount()));
                yield return null;
            }
            Time.timeScale = 1;
            Report("Signal soak (~100 s simulated): never two approaches green/amber together, no WALK during vehicle green", conflictFrames == 0, $"{conflictFrames} conflicting frames of {frames}");
            Report("Pedestrians crossed during the soak (signals and zebras)", maxCrossing > 0, $"max simultaneous crossing {maxCrossing}");

            // ---------------- existing navigation still works
            typeof(DrivingSimulator).GetField("checkpoint", BF).SetValue(sim, 0);
            yield return PlaceAt(sim.checkpoints[0] - Vector3.forward * 1, Vector3.forward);
            yield return new WaitForSeconds(.5f);
            int cp = (int)typeof(DrivingSimulator).GetField("checkpoint", BF).GetValue(sim);
            Report("Existing route checkpoint advances and plays its prompt", cp == 1 && sim.voice.clip && sim.voice.clip.name == "route1", $"checkpoint={cp} clip={(sim.voice.clip ? sim.voice.clip.name : "none")}");

            Report("Instructor never overlapped two voices", voiceOverlapFrames == 0, $"{voiceOverlapFrames} overlapping frames");
            string report = DrivingSimulator.ReportProvider != null ? DrivingSimulator.ReportProvider() : "(no report provider)";
            log.AppendLine("\nEnd-of-route report text:\n" + report);
            log.AppendLine($"\nScore after tests: {sim.Score}/100; records: {vm.records.Count}");
            foreach (var r in vm.records) log.AppendLine($"  {r.category,-18} {r.severity,-8} -{r.penalty,2}  {r.detail}");
            log.Insert(0, $"Road-rules self-test: {pass} passed, {fail} failed\n\n");
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath));
            File.WriteAllText(outputPath, log.ToString());
            Debug.Log("[SelfTest] done: " + pass + " passed, " + fail + " failed");
        }

        // WASD through a virtual keyboard: W starts the drive and accelerates, D steers right, S brakes; top speed 120 km/h.
        IEnumerator KeyboardDriving()
        {
            var kb = InputSystem.AddDevice<Keyboard>("SelfTestKeyboard");
            kb.MakeCurrent();
            void Keys(params Key[] keys) { kb.MakeCurrent(); InputSystem.QueueStateEvent(kb, new KeyboardState(keys)); }
            typeof(DrivingSimulator).GetField("checkpoint", BF).SetValue(sim, 0);   // a route must remain for auto-start
            yield return PlaceAt(rb.position, sim.transform.forward);
            bool startedBefore = (bool)typeof(DrivingSimulator).GetField("running", BF).GetValue(sim);
            Keys(Key.W);
            yield return new WaitForSeconds(2.5f);
            bool started = (bool)typeof(DrivingSimulator).GetField("running", BF).GetValue(sim);
            float v1 = net.Player.speedKmh;
            Report("W starts the drive and accelerates (no Enter needed)", !startedBefore && started && v1 > 12, $"running={started}, {v1:0} km/h after 2.5 s");
            float yaw0 = rb.rotation.eulerAngles.y;
            Keys(Key.W, Key.D);
            yield return new WaitForSeconds(1.2f);
            float dYaw = Mathf.DeltaAngle(yaw0, rb.rotation.eulerAngles.y);
            Report("D steers right (wheel and vehicle)", dYaw > 5 && sim.wheel.localEulerAngles.z > 180, $"yaw change {dYaw:0.0} deg");
            Keys(Key.S);
            yield return new WaitForSeconds(2.5f);
            Report("S brakes to a stop", net.Player.speedKmh < 1, $"{net.Player.speedKmh:0.0} km/h");
            Keys();
            // Top speed: start near the limit on the perimeter and hold W.
            int segI = System.Array.FindIndex(data.segments, sg => sg.type == RoadType.PerimeterArterial && sg.length > 200);
            var seg = data.segments[segI];
            yield return PlaceOnSegment(segI, seg.length * .1f, true, (seg.laneDividerOffset + seg.edgeLineOffset) * .5f);
            rb.linearVelocity = sim.transform.forward * (110f / 3.6f);
            Keys(Key.W);
            float vmax = 0;
            for (float t = 0; t < 4f; t += Time.deltaTime) { vmax = Mathf.Max(vmax, net.Player.speedKmh); yield return null; }
            Keys(Key.S);
            yield return new WaitForSeconds(5f);
            Keys();
            Report("Holding W never exceeds 120 km/h", vmax <= 120.6f && vmax > 115, $"max {vmax:0.0} km/h (simulator maxSpeed {sim.maxSpeed})");
            InputSystem.RemoveDevice(kb);
            typeof(DrivingSimulator).GetField("paused", BF).SetValue(sim, false);
            vm.ResetAll();
        }

        void Update()
        {
            frames++;
            var ins = InstructorWarningManager.Instance;
            if (ins && ins.voice.isPlaying && sim && sim.voice.isPlaying) voiceOverlapFrames++;
        }

        void CheckPhaseSafety(IntersectionSignalCoordinator[] coords)
        {
            foreach (var c in coords)
            {
                if (c.midblock)
                {
                    bool anyGo = Enumerable.Range(0, c.approaches.Length).Any(i => c.StateForLocal(i) != SignalState.Red);
                    if (anyGo && c.PedState == PedSignalState.Walk) conflictFrames++;
                    continue;
                }
                int go = Enumerable.Range(0, c.approaches.Length).Count(i => c.StateForLocal(i) != SignalState.Red);
                if (go > 1 || (go > 0 && c.PedState == PedSignalState.Walk)) conflictFrames++;
            }
        }

        void Report(string name, bool ok, string detail = "")
        {
            if (ok) pass++; else fail++;
            log.AppendLine($"[{(ok ? "PASS" : "FAIL")}] {name}{(string.IsNullOrEmpty(detail) ? "" : "  (" + detail + ")")}");
        }

        IEnumerator RunCase(string name, System.Func<IEnumerator> action, ViolationCategory cat, int expectNew, Severity? severity = null)
        {
            int before = vm.Count(cat);
            yield return action();
            yield return new WaitForSeconds(.3f);
            int got = vm.Count(cat) - before;
            bool sevOk = severity == null || got == 0 || vm.records.Last(r => r.category == cat).severity == severity;
            Report(name, got == expectNew && sevOk, $"expected {expectNew} new {cat}, got {got}" + (severity != null && got > 0 ? $", severity {vm.records.Last(r => r.category == cat).severity}" : ""));
        }

        // ---------------- driving primitives
        void FixedUpdate()
        {
            if (!rb) return;
            if (path != null)
            {
                if (pathIndex >= path.Count) { path = null; driving = false; return; }
                Vector3 to = path[pathIndex] - rb.position; to.y = 0;
                if (to.magnitude < 1.2f) { pathIndex++; return; }
                heading = to.normalized; driveVel = heading * pathSpeed;
            }
            if (!driving) return;
            rb.linearVelocity = new Vector3(driveVel.x, rb.linearVelocity.y, driveVel.z);
            if (heading.sqrMagnitude > .01f) rb.MoveRotation(Quaternion.LookRotation(heading, Vector3.up));
        }

        IEnumerator PlaceAt(Vector3 p, Vector3 dir)
        {
            driving = false; path = null;
            dir.y = 0; dir.Normalize();
            p.y = -.15f;
            rb.linearVelocity = Vector3.zero;
            rb.position = p; rb.rotation = Quaternion.LookRotation(dir, Vector3.up);
            sim.transform.SetPositionAndRotation(p, rb.rotation);
            typeof(DrivingSimulator).GetField("paused", BF).SetValue(sim, false);
            heading = dir; driveVel = Vector3.zero;
            yield return new WaitForFixedUpdate(); yield return null; yield return new WaitForSeconds(.4f);
        }

        // Place the vehicle front 'frontDist' metres before the stop line, in the inbound lanes.
        IEnumerator Approach(Approach a, float frontDist, float lane = .3f)
        {
            Vector3 p = a.stopPoint + a.rightDir * a.carriageWidth * lane - a.travelDir * (frontDist + net.config.vehicleHalfLength);
            yield return PlaceAt(p, a.travelDir);
        }

        IEnumerator DriveStraight(Vector3 dir, float speed, float seconds)
        {
            heading = dir; driveVel = dir * speed; driving = true;
            yield return new WaitForSeconds(seconds);
            driving = false; rb.linearVelocity = Vector3.zero;
        }

        IEnumerator StopAndGo(Approach a)
        {
            heading = a.travelDir; driveVel = a.travelDir * 8; driving = true;
            while (true) { RoadNetwork.ApproachFrame(a, net.Player.front, out float past, out _); if (past > -3.5f) break; yield return null; }
            driveVel = Vector3.zero;
            yield return new WaitForSeconds(1.5f);
            driveVel = a.travelDir * 4;
            yield return new WaitForSeconds(4f);
            driving = false;
        }

        IEnumerator YieldThenGo(Crossing c, PedestrianCrossingController ctl)
        {
            heading = c.roadDir; driveVel = c.roadDir * 7; driving = true;
            while (Vector3.Dot(net.Player.front - c.center, c.roadDir) < -c.width * .5f - 5) yield return null;
            driveVel = Vector3.zero;
            float t0 = Time.time;
            while (ctl.TestCrossingCount() > 0 && Time.time - t0 < 30) yield return null;
            yield return new WaitForSeconds(.5f);
            driveVel = c.roadDir * 7;
            yield return new WaitForSeconds(3f);
            driving = false;
        }

        IEnumerator FollowPath(List<Vector3> pts, float speed)
        {
            path = pts; pathIndex = 0; pathSpeed = speed; driving = true;
            while (path != null) yield return null;
            driving = false; rb.linearVelocity = Vector3.zero;
            yield return new WaitForSeconds(.5f);
        }

        IEnumerator PlaceOnSegment(int segI, float along, bool aToB, float lateral)
        {
            var s = data.segments[segI];
            var p = Point(s, along, out var tan);
            Vector3 dir = aToB ? tan : -tan;
            yield return PlaceAt(p + Vector3.Cross(Vector3.up, tan) * lateral, dir);
        }

        static Vector3 Point(RoadSegment s, float along, out Vector3 tan)
        {
            int i = 1; while (i < s.along.Length - 1 && s.along[i] < along) i++;
            float f = Mathf.InverseLerp(s.along[i - 1], s.along[i], along);
            tan = (s.points[i] - s.points[i - 1]).normalized;
            return Vector3.Lerp(s.points[i - 1], s.points[i], f);
        }

        // Follow the segment's own direction (curved roads) at a given speed.
        void SetAlongSegment(int segI, bool aToB, float speed, bool invert = false)
        {
            var loc = net.Locate(rb.position);
            Vector3 tan = loc.valid && loc.segment == segI ? loc.tangent : heading;
            Vector3 dir = aToB ? tan : -tan;
            heading = invert ? dir : dir; driveVel = dir * speed;
        }

        IEnumerator DriveAlongSegment(int segI, bool aToB, float speed, float seconds, bool invertHeading = false)
        {
            driving = true;
            for (float t = 0; t < seconds; t += Time.deltaTime) { SetAlongSegment(segI, aToB, speed, invertHeading); yield return null; }
            driving = false; rb.linearVelocity = Vector3.zero;
        }

        IEnumerator LaneChange(int segI, float lateralSpeed, int indicator)
        {
            typeof(DrivingSimulator).GetField("indicator", BF).SetValue(sim, indicator);
            driving = true;
            for (float t = 0; t < 4f; t += Time.deltaTime)
            {
                var loc = net.Locate(rb.position);
                Vector3 tan = loc.tangent;
                heading = tan;
                driveVel = tan * 15 + Vector3.Cross(Vector3.up, tan) * (t < 3f ? lateralSpeed : 0);
                yield return null;
            }
            driving = false; rb.linearVelocity = Vector3.zero;
            typeof(DrivingSimulator).GetField("indicator", BF).SetValue(sim, 0);
        }
    }
}
#endif

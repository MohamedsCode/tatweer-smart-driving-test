#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Tatweer.RoadRules;
using UnityEngine;

namespace Tatweer
{
    // Editor-only end-to-end session test. An autopilot drives the REAL vehicle through its inputs along the
    // five-instruction route (pure pursuit + speed control), obeying or deliberately breaking rules per run:
    //   run 1: perfect drive (expect 5/5 Success), run 2: runs the red light (4/5 Success),
    //   run 3: wrong turn + rolls the stop sign (3/5 Unsuccessful, exercises off-route recovery).
    // Also: welcome / start / pause / restart / new-user flows, signal waits (<= 5 s) at every red stop,
    // signal phase safety every frame, multi-approach and stop-and-reverse signal checks, UI captures.
    [DefaultExecutionOrder(600)]
    public class SessionFlowTest : MonoBehaviour
    {
        DrivingSimulator sim; VehicleController car; Rigidbody rb; RoadNetwork net; RoadNetworkData data; InstructionManager im;
        readonly StringBuilder log = new StringBuilder();
        int pass, fail;
        readonly List<float> redWaits = new List<float>();
        readonly List<float> exemptWaits = new List<float>();   // pedestrians were crossing (documented safety exception)
        bool waitExempt, lastPassed;
        int conflictFrames, frames;
        IntersectionSignalCoordinator[] coords;

        enum Gate { None, Signal, StopSign, Zebra, Destination }
        class Leg { public List<Vector3> pts = new List<Vector3>(); public float cruise = 45; public Gate gate; public int approach = -1, crossing = -1; public Vector3 dest; public bool ignore, roll; }

        IEnumerator Start()
        {
            yield return new WaitForSeconds(1f);
            if (Tatweer.IntroSequence.Instance) Tatweer.IntroSequence.Instance.SkipNow();   // tests start from the welcome state
            yield return null;
            sim = FindFirstObjectByType<DrivingSimulator>(); car = sim.Car; rb = sim.vehicle; net = RoadNetwork.Instance; data = net.data; im = InstructionManager.Instance;
            coords = FindObjectsByType<IntersectionSignalCoordinator>(FindObjectsSortMode.None);
            Directory.CreateDirectory("Artifacts/QA/ui");

            // ---------------- welcome
            Report("Launch shows the welcome screen; car parked and not driving", sim.State == SessionState.Welcome && VRMenu.Instance.CurrentPanel == "Welcome" && car.handbrake && car.SpeedKmh < .1f, $"state {sim.State}, panel {VRMenu.Instance.CurrentPanel}");
            yield return Capture("01-welcome");

            // ---------------- run 1: perfect
            sim.TutorialDone = true;                      // the controller tutorial has its own test
            yield return Press("Start Driving");
            Report("Start Driving: session running, instruction 1 active after the intro", sim.State == SessionState.Driving && sim.Running, $"state {sim.State}");
            yield return WaitIntro();
            Report("Exactly five scored instructions; progress shows 'Instruction 1 of 5'", im.route.steps.Length == 5 && im.Current == 0, $"steps {im.route.steps.Length}, current {im.Current}");
            yield return Capture("02-driving-hud");
            yield return Drive(Route(false, false, false), true);
            yield return WaitResults();
            bool r1 = Summary(5, true, "Run 1 (perfect drive)");
            yield return Capture("05-results-success");

            // ---------------- restart
            yield return Press("Restart");
            yield return new WaitForSeconds(.4f);
            bool clean = im.Results.All(r => r == InstructionResult.Pending) && sim.Score == 100 && sim.Mistakes == 0 && DrivingViolationManager.Instance.records.Count == 0 && Flat(rb.position - StartPos).magnitude < .5f && car.SpeedKmh < .2f && sim.State == SessionState.Driving;
            Report("Restart clears the session (instructions, score, violations, car pose)", clean, $"results [{string.Join(",", im.Results)}], score {sim.Score}, records {DrivingViolationManager.Instance.records.Count}, pos {rb.position.ToString("F1")}");
            yield return WaitIntro();

            // ---------------- run 2: run the red light at the instructed signal (expect 4/5 -> Success)
            yield return Drive(Route(true, false, false), false);
            yield return WaitResults();
            Summary(4, true, "Run 2 (ran the red light)");
            yield return Capture("06-results-4of5");

            // ---------------- run 3: wrong turn + rolling stop (expect 3/5 -> Unsuccessful)
            yield return Press("Restart");
            yield return WaitIntro();
            yield return Drive(Route(false, true, true), false);
            yield return WaitResults();
            Summary(3, false, "Run 3 (wrong turn + rolled the stop sign)");
            Report("After the wrong turn the drive recovered (re-routing guidance or put back on the route)", sawReroute || im.Repositions >= 1, $"re-routed {sawReroute}, repositions {im.Repositions}");
            yield return Capture("07-results-unsuccessful");

            // ---------------- new user
            yield return Press("New User");
            yield return new WaitForSeconds(.4f);
            sim.TutorialDone = true;
            bool fresh = sim.State == SessionState.Welcome && VRMenu.Instance.CurrentPanel == "Welcome" && im.Results.All(r => r == InstructionResult.Pending) && sim.Score == 100 && DrivingViolationManager.Instance.records.Count == 0 && Flat(rb.position - StartPos).magnitude < .5f && !sim.Running;
            Report("New User returns to a fresh welcome state (no carry-over)", fresh, $"state {sim.State}, panel {VRMenu.Instance.CurrentPanel}, score {sim.Score}, records {DrivingViolationManager.Instance.records.Count}");
            yield return Press("Start Driving");
            yield return WaitIntro();
            Report("Next user can start independently", sim.State == SessionState.Driving && im.Current == 0, $"state {sim.State}, current {im.Current}");

            // ---------------- pause / resume
            Mark("before pause");
            sim.PauseSession();
            Mark($"PauseSession returned (timeScale {Time.timeScale}, panel {VRMenu.Instance.CurrentPanel})");
            yield return null;
            Mark("after one frame");
            Report("Pause: time stops, pause menu shown", Time.timeScale == 0 && VRMenu.Instance.CurrentPanel == "Pause", $"timeScale {Time.timeScale}, panel {VRMenu.Instance.CurrentPanel}");
            yield return Capture("08-pause-menu");
            yield return Press("Resume");
            Report("Resume: driving continues", Time.timeScale == 1 && sim.State == SessionState.Driving, $"timeScale {Time.timeScale}");

            // ---------------- signals: multiple intersections / approaches, stop and reverse
            im.ResetAll();
            yield return SignalChecks();

            Report("Red-light waits never exceeded 5 s (every stop at a red light in all runs)", redWaits.Count > 0 && redWaits.Max() <= 5.3f, $"{redWaits.Count} stops, waits [{string.Join(", ", redWaits.Select(w => w.ToString("0.0")))}] s; pedestrian-phase exceptions: [{string.Join(", ", exemptWaits.Select(w => w.ToString("0.0")))}]");
            Report("Signal phase safety: never two approaches green/amber together, no WALK during vehicle green", conflictFrames == 0, $"{conflictFrames} conflicting frames of {frames}");

            car.externalControl = false; sim.TestSetInputOverride(false);
            log.Insert(0, $"Session flow test: {pass} passed, {fail} failed\n\n");
            File.WriteAllText("Artifacts/QA/session-test.txt", log.ToString());
            Debug.Log("[SessionTest] done: " + pass + " passed, " + fail + " failed");
        }

        Vector3 StartPos => im.route.steps[0].resumePosition;

        void Update()
        {
            if (coords == null) return;
            frames++;
            foreach (var c in coords)
            {
                if (c.midblock) { if (Enumerable.Range(0, c.approaches.Length).Any(i => c.StateForLocal(i) != SignalState.Red) && c.PedState == PedSignalState.Walk) conflictFrames++; continue; }
                int go = Enumerable.Range(0, c.approaches.Length).Count(i => c.StateForLocal(i) != SignalState.Red);
                if (go > 1 || (go > 0 && c.PedState == PedSignalState.Walk)) conflictFrames++;
            }
        }

        IEnumerator Press(string label)
        {
            bool ok = VRMenu.Instance.TestPress(label);
            if (!ok) Report("Menu button '" + label + "' exists", false, "panel " + VRMenu.Instance.CurrentPanel);
            yield return new WaitForSecondsRealtime(.3f);
            sim.TestSetInputOverride(true);
        }

        IEnumerator WaitIntro()
        {
            sim.TestSetInputOverride(true);
            Pedals(0, 1, 0);
            float t = Time.time; while (im.Current < 0 && Time.time - t < 15) yield return null;
        }

        IEnumerator WaitResults()
        {
            Pedals(0, 1, 0);
            float t = Time.time; while ((sim.State != SessionState.Results || VRMenu.Instance.CurrentPanel != "Results") && Time.time - t < 40) yield return null;
            yield return new WaitForSeconds(2.5f);     // let the card's reveal animation finish
        }

        bool Summary(int expectOk, bool expectPass, string name)
        {
            int ok = im.Results.Count(r => r == InstructionResult.Successful), failed = im.Results.Count(r => r == InstructionResult.Failed);
            bool passed = ok >= im.route.passThreshold;
            bool good = sim.State == SessionState.Results && VRMenu.Instance.CurrentPanel == "Results" && ok == expectOk && ok + failed == 5 && passed == expectPass;
            var details = string.Join("; ", Enumerable.Range(0, 5).Select(i => $"{i + 1}:{im.Results[i]} ({im.Reasons[i]})"));
            Report($"{name}: {expectOk}/5 -> {(expectPass ? "Success" : "Unsuccessful")}", good, $"got {ok}/5 {(passed ? "Success" : "Unsuccessful")}, panel {VRMenu.Instance.CurrentPanel}; {details}");
            return good;
        }

        // ------------------------------------------------------------------ route construction
        bool sawReroute;
        void LateUpdate() { if (im && im.Rerouting) sawReroute = true; }

        List<Leg> Route(bool runRed, bool wrongTurn, bool rollStop)
        {
            var s = im.route.steps;
            int sStart = Seg(20, 18), sEast = Seg(20, 12), sLocal = Seg(12, 0), sPerim = Seg(0, 1), sNorth = Seg(20, 14);
            var legs = new List<Leg>();
            // 1: start -> central junction (signal, approach from the south)
            int aCentral = System.Array.FindIndex(data.approaches, a => a.node == 20 && a.segment == sStart);
            var l1 = new Leg { gate = Gate.Signal, approach = aCentral };
            l1.pts.AddRange(Lane(sStart, 18, Along(sStart, 18, rb.position), Len(sStart) - 22));
            legs.Add(l1);
            if (wrongTurn)
            {
                var w = new Leg { cruise = 30, gate = Gate.None };
                w.pts.AddRange(Lane(sNorth, 20, 22, 90));
                legs.Add(w);
            }
            // 2: right turn into the east boulevard, to the mid-block pedestrian signal
            int aMid = System.Array.FindIndex(data.approaches, a => a.node < 0 && a.segment == sEast && a.travelAToB == (data.segments[sEast].nodeA == 20));
            var l2 = new Leg { gate = Gate.Signal, approach = aMid };
            l2.pts.AddRange(Turn(l1.pts.Last(), Lane(sEast, 20, 22, 30)));
            l2.pts.AddRange(Lane(sEast, 20, 30, AlongPoint(sEast, 20, data.approaches[aMid].stopPoint) - 1));
            legs.Add(l2);
            // 3: to the east junction (instruction 2: scripted red)
            var l3 = new Leg { gate = Gate.Signal, approach = s[1].approach, ignore = runRed };
            l3.pts.AddRange(Lane(sEast, 20, AlongPoint(sEast, 20, data.approaches[aMid].stopPoint) + 1, Len(sEast) - 22));
            legs.Add(l3);
            // 4: straight across onto the local road, to the zebra (instruction 3)
            var zc = data.crossings[s[2].crossing];
            float zAlong = AlongPoint(sLocal, 12, zc.center);
            var l4 = new Leg { gate = Gate.Zebra, crossing = s[2].crossing, cruise = 50 };
            l4.pts.AddRange(Lane(sLocal, 12, 22, zAlong - 3));
            legs.Add(l4);
            // 5: to the stop sign (instruction 4)
            var l5 = new Leg { gate = Gate.StopSign, approach = s[3].approach, roll = rollStop };
            l5.pts.AddRange(Lane(sLocal, 12, zAlong + 3, Len(sLocal) - 22));
            legs.Add(l5);
            // 6: left turn onto the perimeter, to the destination (instruction 5)
            var l6 = new Leg { gate = Gate.Destination, dest = s[4].destination, cruise = 40 };
            l6.pts.AddRange(Turn(l5.pts.Last(), Lane(sPerim, 0, 22, 30)));
            l6.pts.AddRange(Lane(sPerim, 0, 30, 160, .85f));
            legs.Add(l6);
            return legs;
        }

        int Seg(int a, int b) => System.Array.FindIndex(data.segments, s => (s.nodeA == a && s.nodeB == b) || (s.nodeA == b && s.nodeB == a));
        float Len(int seg) => data.segments[seg].length;

        float AlongPoint(int seg, int fromNode, Vector3 p)
        {
            var s = data.segments[seg]; float best = 1e9f, at = 0;
            for (int i = 1; i < s.points.Length; i++)
            {
                Vector3 a = s.points[i - 1], b = s.points[i]; Vector3 ab = Flat(b - a);
                float f = Mathf.Clamp01(Vector3.Dot(Flat(p - a), ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
                float d = Flat(p - (a + ab * f)).magnitude;
                if (d < best) { best = d; at = s.along[i - 1] + f * ab.magnitude; }
            }
            return s.nodeA == fromNode ? at : s.length - at;
        }
        float Along(int seg, int fromNode, Vector3 p) => AlongPoint(seg, fromNode, p);

        List<Vector3> Lane(int seg, int fromNode, float d0, float d1, float frac = .5f)
        {
            var s = data.segments[seg]; var l = new List<Vector3>();
            bool aToB = s.nodeA == fromNode;
            for (float d = d0; d <= d1 + .01f; d += 3f)
            {
                float along = aToB ? d : s.length - d;
                int i = 1; while (i < s.along.Length - 1 && s.along[i] < along) i++;
                float f = Mathf.InverseLerp(s.along[i - 1], s.along[i], along);
                Vector3 tan = (s.points[i] - s.points[i - 1]).normalized; if (!aToB) tan = -tan;
                Vector3 p = Vector3.Lerp(s.points[i - 1], s.points[i], f) + Vector3.Cross(Vector3.up, tan) * Mathf.Lerp(s.laneDividerOffset, s.edgeLineOffset, frac);
                l.Add(Flat(p));
            }
            return l;
        }

        static List<Vector3> Turn(Vector3 from, List<Vector3> into)
        {
            var l = new List<Vector3>();
            Vector3 to = into[0], dirOut = (into[1] - into[0]).normalized;
            Vector3 ctrl = to - dirOut * Vector3.Distance(from, to) * .55f;
            for (int k = 1; k <= 10; k++) { float t = k / 10f; l.Add((1 - t) * (1 - t) * from + 2 * (1 - t) * t * ctrl + t * t * to); }
            l.AddRange(into.Skip(1));
            return l;
        }

        // ------------------------------------------------------------------ autopilot
        IEnumerator Drive(List<Leg> legs, bool captureSpeeding)
        {
            sim.TestSetInputOverride(true);
            int li = 0, pi = 0; Vector3 last = rb.position;
            bool speedingCaptured = !captureSpeeding;
            float tStart = Time.time;
            while (li < legs.Count && sim.State == SessionState.Driving && Time.time - tStart < 400)
            {
                // Teleport (off-route recovery): re-sync to the nearest path point of the remaining standard legs.
                if (Flat(rb.position - last).magnitude > 12f)
                {
                    float best = 1e9f;
                    for (int L = li; L < legs.Count; L++) for (int k = 0; k < legs[L].pts.Count; k++) { float d = Flat(legs[L].pts[k] - rb.position).magnitude; if (d < best && legs[L].cruise > 30) { best = d; li = L; pi = k; } }
                }
                last = rb.position;
                var leg = legs[li];
                float v = car.SpeedKmh / 3.6f;
                float look = Mathf.Max(5f, v * .9f);
                while (pi < leg.pts.Count - 1 && Flat(leg.pts[pi] - rb.position).magnitude < look) pi++;
                Vector3 target = leg.pts[pi];
                // steering (pure pursuit)
                Vector3 to = Flat(target - rb.position);
                float alpha = Vector3.SignedAngle(Flat(rb.transform.forward), to, Vector3.up) * Mathf.Deg2Rad;
                float delta = Mathf.Atan2(2 * car.wheelBase * Mathf.Sin(alpha), Mathf.Max(to.magnitude, 1f)) * Mathf.Rad2Deg;
                float lim = car.maxSteerDeg * Mathf.Max(1f / (1f + (v / car.highSpeedSteerRef) * (v / car.highSpeedSteerRef)), .18f);
                float steer = Mathf.Clamp(delta / lim, -1, 1);
                // speed target: cruise, slower in tight curvature, and the gate at the end of the leg
                float cruise = leg.cruise;
                if (captureSpeeding && li == 2 && !speedingCaptured) cruise = 74;    // 60 km/h zone: trigger the speeding warning once
                if (Mathf.Abs(alpha) > .35f) cruise = Mathf.Min(cruise, 22);
                float gateDist; bool block = GateBlocks(leg, out gateDist);
                float vt = cruise;
                if (block) vt = Mathf.Min(vt, Mathf.Sqrt(2 * 2.6f * Mathf.Max(0, gateDist - .3f)) * 3.6f);
                if (leg.gate == Gate.StopSign && leg.roll && gateDist < 25) vt = Mathf.Min(vt, 12);
                float err = vt - car.SpeedKmh;
                bool hold = block && gateDist < .6f;
                Pedals(hold ? 0 : Mathf.Clamp(err * .08f, 0, 1), hold ? 1 : Mathf.Clamp(-err * .07f, 0, 1), steer);

                if (!speedingCaptured && VRHud.Instance && net.Player.speedKmh > 66 && Time.time > 1)
                {
                    float t0 = Time.time; while (Time.time - t0 < 1.6f) { Pedals(.5f, 0, steer); yield return null; }
                    yield return Capture("03-overspeed-warning");
                    speedingCaptured = true;
                }

                // gate completion
                if (GateDone(leg, ref li)) { pi = 0; continue; }
                if (leg.gate == Gate.None && pi >= leg.pts.Count - 1) { Pedals(0, 1, 0); yield return null; continue; }   // wrong-turn leg: wait to be re-routed
                yield return null;
            }
            Pedals(0, 1, 0);
        }

        float redStopAt = -1; bool stopSignHeld; float stopSignStart;

        bool GateBlocks(Leg leg, out float dist)
        {
            dist = 999;
            switch (leg.gate)
            {
                case Gate.Signal:
                {
                    var a = data.approaches[leg.approach];
                    RoadNetwork.ApproachFrame(a, net.Player.front, out float past, out _);
                    dist = -past - 1.5f;
                    var co = coords.First(c => c.approaches.Contains(leg.approach));
                    var st = co.StateForApproach(leg.approach);
                    if (leg.ignore) return false;
                    if (st == SignalState.Green) { if (redStopAt >= 0) { redWaits.Add(Time.time - redStopAt); if (waitExempt) exemptWaits.Add(Time.time - redStopAt); redStopAt = -1; } return false; }
                    float v = car.SpeedKmh / 3.6f;
                    if (st == SignalState.Amber && dist < v * v / (2 * 3.4f)) return false;   // too close to stop safely
                    if (redStopAt < 0 && car.SpeedKmh < 1f && dist < 3) { redStopAt = Time.time; waitExempt = co.PedState != PedSignalState.DontWalk; }
                    return true;
                }
                case Gate.StopSign:
                {
                    var a = data.approaches[leg.approach];
                    RoadNetwork.ApproachFrame(a, net.Player.front, out float past, out _);
                    dist = -past - 1.5f;
                    if (leg.roll) return false;
                    if (!stopSignHeld && car.SpeedKmh < .5f && dist < 2) { stopSignHeld = true; stopSignStart = Time.time; }
                    return !(stopSignHeld && Time.time - stopSignStart > 1.5f);
                }
                case Gate.Zebra:
                {
                    var c = data.crossings[leg.crossing];
                    float along = Vector3.Dot(Flat(net.Player.front - c.center), c.roadDir);
                    dist = Mathf.Abs(along) - c.width * .5f - 3f;
                    var pc = PedestrianCrossingController.All.FirstOrDefault(p => p.crossing == leg.crossing);
                    return pc && pc.TestCrossingCount() > 0 && Vector3.Dot(Flat(net.Player.front - c.center), Flat(rb.transform.forward)) < 0;
                }
                case Gate.Destination:
                    dist = Vector3.Dot(Flat(leg.dest - rb.position), Flat(rb.transform.forward)) - .5f;
                    return true;
            }
            return false;
        }

        bool GateDone(Leg leg, ref int li)
        {
            bool done = false;
            switch (leg.gate)
            {
                case Gate.Signal:
                case Gate.StopSign:
                {
                    var a = data.approaches[leg.approach];
                    RoadNetwork.ApproachFrame(a, net.Player.front, out float past, out _);
                    done = past > 3;
                    if (done) stopSignHeld = false;
                    break;
                }
                case Gate.Zebra:
                {
                    var c = data.crossings[leg.crossing];
                    done = Vector3.Dot(Flat(net.Player.front - c.center), Flat(rb.transform.forward)) > c.width * .5f + 2;
                    break;
                }
                case Gate.Destination: done = false; break;
            }
            if (done) li++;
            return done;
        }

        void Pedals(float throttle, float brake, float steer) { car.throttle = throttle; car.brake = brake; car.steerInput = steer; }

        // ------------------------------------------------------------------ signal checks at several junctions
        IEnumerator SignalChecks()
        {
            var central = coords.First(c => !c.midblock && c.node == 20);
            var west = coords.First(c => !c.midblock && c.node == 16);
            int before = redWaits.Count; bool passedAll = true;
            foreach (var co in new[] { central, west })
                for (int k = 0; k < co.approaches.Length; k++)
                {
                    var a = data.approaches[co.approaches[k]];
                    yield return ApproachAndStop(a, co, false);
                    passedAll &= lastPassed;
                }
            // Player-aware lights usually turn green before the car reaches the line; any stop that does happen must be <= 5 s.
            Report("Repeated approaches at two signalised junctions (all 8 approaches): every approach passed, any wait <= 5 s", passedAll && redWaits.Skip(before).All(w => w <= 5.3f), $"{redWaits.Count - before} red stops, max {(redWaits.Count > before ? redWaits.Skip(before).Max() : 0):0.0} s, all approaches passed {passedAll}");
            // stop, reverse 12 m, come back: no stuck red, wait counted from the final stop
            var a0 = data.approaches[central.approaches[0]];
            int b2 = redWaits.Count;
            yield return ApproachAndStop(a0, central, true);
            Report("Stop, reverse and re-approach: light not stuck, car proceeds; any wait from the final stop <= 5 s", lastPassed && redWaits.Skip(b2).All(w => w <= 5.3f), $"passed line {lastPassed}, waits [{string.Join(", ", redWaits.Skip(b2).Select(w => w.ToString("0.0")))}]");
            // pedestrian phase already running when the player stops: still served within 5 s
            var mid = coords.FirstOrDefault(c => c.midblock && c.approaches.Any(x => data.approaches[x].segment == Seg(20, 12)));
            if (mid)
            {
                var ma = data.approaches[mid.approaches[0]];
                car.ResetTo(new Vector3(0, StartPos.y, 300), Quaternion.identity); car.handbrake = false;     // far away: pedestrians may call
                yield return new WaitForSeconds(.3f);
                mid.RequestPedestrian();
                float tw = Time.time; while (mid.PedState != PedSignalState.Walk && Time.time - tw < 30) yield return null;
                bool walkRunning = mid.PedState == PedSignalState.Walk;
                int bp = redWaits.Count;
                yield return ApproachAndStop(ma, mid, false, 22f);
                Report("Pedestrian phase running when the player stops: green within 5 s anyway (pedestrians hurry, yield rules still apply)", walkRunning && lastPassed && redWaits.Skip(bp).All(w => w <= 5.3f), $"walk was running {walkRunning}, waits [{string.Join(", ", redWaits.Skip(bp).Select(w => w.ToString("0.0")))}]");
            }
            // restart resets signal state (no scripted holds / latched requests carried over)
            central.ScriptRedForPlayer(central.approaches[1]);
            sim.RestartSession(); sim.TestSetInputOverride(true); im.ResetAll();
            yield return new WaitForSeconds(.3f);
            Report("Restart resets signal coordinators (no scripted red / latched request survives)", central.PlayerRequestApproach < 0 && central.PlayerWaitSeconds == 0, $"request {central.PlayerRequestApproach}");
        }

        IEnumerator ApproachAndStop(Approach a, IntersectionSignalCoordinator co, bool reverse, float startDist = 70f)
        {
            Vector3 p = a.stopPoint + a.rightDir * a.carriageWidth * .3f - a.travelDir * startDist;
            car.ResetTo(new Vector3(p.x, StartPos.y, p.z), Quaternion.LookRotation(a.travelDir, Vector3.up)); car.handbrake = false;
            yield return new WaitForSeconds(.3f);
            // wait (parked) until this approach is red so the stop is meaningful
            float t0 = Time.time; while (co.StateForApproach(System.Array.IndexOf(data.approaches, a)) == SignalState.Green && Time.time - t0 < 30) { Pedals(0, 1, 0); yield return null; }
            int ai = System.Array.IndexOf(data.approaches, a);
            var leg = new Leg { gate = Gate.Signal, approach = ai, cruise = 40 };
            for (int k = 0; k <= 40; k++) leg.pts.Add(Flat(p + a.travelDir * (k * 3f)));
            bool reversed = false; int li = 0; float tStart = Time.time;
            while (li == 0 && Time.time - tStart < 40)
            {
                float v = car.SpeedKmh / 3.6f;
                bool block = GateBlocks(leg, out float gd);
                if (reverse && !reversed && redStopAt >= 0 && Time.time - redStopAt > .8f && co.StateForApproach(ai) == SignalState.Red)
                {
                    // back up ~12 m (hold brake at standstill to engage reverse), then pull forward again
                    redStopAt = -1; reversed = true;
                    float tr = Time.time; while (Time.time - tr < 6 && Vector3.Dot(Flat(rb.position - p), a.travelDir) > startDist - 14) { Pedals(0, 1, 0); yield return null; }
                    Pedals(.4f, 0, 0); yield return new WaitForSeconds(1f);
                    continue;
                }
                float vt = block ? Mathf.Min(40, Mathf.Sqrt(2 * 2.6f * Mathf.Max(0, gd - .3f)) * 3.6f) : 40;
                float err = vt - car.SpeedKmh; bool hold = block && gd < .6f;
                Vector3 to = Flat(leg.pts[Mathf.Min(leg.pts.Count - 1, 2 + Mathf.RoundToInt(Vector3.Dot(Flat(rb.position - p), a.travelDir) / 3f))] - rb.position);
                float alpha = Vector3.SignedAngle(Flat(rb.transform.forward), to, Vector3.up) * Mathf.Deg2Rad;
                Pedals(hold ? 0 : Mathf.Clamp(err * .08f, 0, 1), hold ? 1 : Mathf.Clamp(-err * .07f, 0, 1), Mathf.Clamp(alpha * 1.5f, -1, 1));
                GateDone(leg, ref li);
                yield return null;
            }
            lastPassed = li > 0;
            Pedals(0, 1, 0);
            yield return new WaitForSeconds(.5f);
        }

        // ------------------------------------------------------------------ captures
        // Direct render (no WaitForEndOfFrame: it never fires while PlayModePump steps the editor).
        IEnumerator Capture(string name)
        {
            yield return null;
            var cam = Camera.main; if (!cam) yield break;
            var rt = new RenderTexture(1600, 1000, 24) { antiAliasing = 4 };
            var prevT = cam.targetTexture; float prevFov = cam.fieldOfView;
            cam.fieldOfView = 80; cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1600, 1000, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1600, 1000), 0, 0); tex.Apply();
            RenderTexture.active = null; cam.targetTexture = prevT; cam.fieldOfView = prevFov;
            File.WriteAllBytes("Artifacts/QA/ui/" + name + ".png", tex.EncodeToPNG());
            Destroy(tex); rt.Release(); Destroy(rt);
        }

        // progress marker (diagnostics only, not a check)
        void Mark(string what) => File.WriteAllText("Artifacts/QA/session-test-progress.txt", log.ToString() + $" [mark f{Time.frameCount} rt {Time.realtimeSinceStartup:0.0}] {what}");

        void Report(string name, bool ok, string detail)
        {
            if (ok) pass++; else fail++;
            log.AppendLine($"[{(ok ? "PASS" : "FAIL")}] {name}  ({detail})");
            File.WriteAllText("Artifacts/QA/session-test-progress.txt", log.ToString() + $" (t={Time.time:0}, state={sim?.State}, instr={im?.Current})");
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }
    }
}
#endif

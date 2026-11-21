#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Tatweer.RoadRules;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Tatweer
{
    // Editor-only edge-case regressions from the QA review (pause, lifecycle, held inputs, wheel wrap, stop zone,
    // timeouts, popup queueing, honest results, restart leaks, new-user reset). Deterministic: AI traffic off,
    // pedestrians held, inputs from a virtual keyboard (merged by DriverInput like controller input) or test hooks.
    [DefaultExecutionOrder(600)]
    public class EdgeCaseTest : MonoBehaviour
    {
        const BindingFlags BF = BindingFlags.NonPublic | BindingFlags.Instance;
        readonly StringBuilder log = new StringBuilder();
        int pass, fail;
        DrivingSimulator sim; VehicleController car; InstructionManager im; RoadNetwork net; DrivingViolationManager vm;
        Keyboard kb; Key[] held = new Key[0];
        List<TrafficCar> traffic;

        IEnumerator Start()
        {
            yield return new WaitForSeconds(1f);
            if (IntroSequence.Instance) IntroSequence.Instance.SkipNow();
            yield return null;
            sim = FindFirstObjectByType<DrivingSimulator>(); car = sim.Car; im = InstructionManager.Instance;
            net = RoadNetwork.Instance; vm = DrivingViolationManager.Instance;
            kb = InputSystem.AddDevice<Keyboard>("EdgeCaseKeyboard");
            traffic = TrafficCar.All.ToList(); foreach (var t in traffic) t.gameObject.SetActive(false);
            foreach (var p in FindObjectsByType<PedestrianCrossingController>(FindObjectsSortMode.None)) p.TestHoldAll(9999);
            sim.TutorialDone = true;
            Directory.CreateDirectory("Artifacts/QA");

            yield return Run(PauseFreezesInstruction());
            yield return Run(FocusLossPauses());
            yield return Run(ResumeIgnoresHeldTrigger());
            yield return Run(HeldButtonThroughTransition());
            yield return Run(PauseAndActivateSameFrame());
            yield return Run(WheelSingleHandOver180());
            yield return Run(StopShortOfLineAtScriptedRed());
            yield return Run(InstructionTimeout());
            yield return Run(HudKeepsOutcomeUnderHigherAlert());
            yield return Run(ResultsListViolations());
            yield return Run(RepeatedRestartsNoLeaks());
            yield return Run(NewUserResetsSteeringMode());
            yield return Run(StartupNoDrop());

            Keys(); InputSystem.RemoveDevice(kb); kb = null;
            foreach (var t in traffic) if (t) t.gameObject.SetActive(true);
            sim.TestSetInputOverride(false);
            log.Insert(0, $"Edge-case test: {pass} passed, {fail} failed\n\n");
            File.WriteAllText("Artifacts/QA/edge-case-test.txt", log.ToString());
            Debug.Log($"[EdgeCaseTest] done: {pass} passed, {fail} failed");
        }

        IEnumerator Run(IEnumerator scenario) { yield return scenario; Keys(); if (sim.State == SessionState.Paused) sim.ResumeSession(); yield return null; }

        // ---------------------------------------------------------------- scenarios
        IEnumerator PauseFreezesInstruction()
        {
            yield return BeginAt(0);
            var f = typeof(InstructionManager).GetField("stepStart", BF);
            float age0 = Time.time - (float)f.GetValue(im), t0 = Time.time;
            sim.PauseSession();
            yield return new WaitForSecondsRealtime(3f);
            float dt = Time.time - t0, age1 = Time.time - (float)f.GetValue(im);
            bool ok = sim.State == SessionState.Paused && dt < .05f && Mathf.Abs(age1 - age0) < .05f && im.Results[0] == InstructionResult.Pending;
            sim.ResumeSession();
            Report("Pause during an instruction freezes game time and the instruction timer (3 s real time)", ok, $"game dt {dt:0.00} s, step age {age0:0.00}->{age1:0.00} s, result {im.Results[0]}");
        }

        IEnumerator FocusLossPauses()
        {
            yield return BeginAt(0);
            sim.TestLifecycle(true); yield return null;
            bool paused = sim.State == SessionState.Paused && Time.timeScale == 0f && VRMenu.Instance.CurrentPanel == "Pause";
            yield return new WaitForSecondsRealtime(.5f);
            bool stays = sim.State == SessionState.Paused;
            Report("Focus lost (Quest menu / headset off / controller lost): the drive pauses and stays paused until Resume", paused && stays, $"paused {paused}, still paused after 0.5 s {stays}");
        }

        IEnumerator ResumeIgnoresHeldTrigger()
        {
            yield return BeginAt(0);
            sim.TestSetInputOverride(false);
            Keys(Key.S); yield return new WaitForSeconds(.6f);       // throttle armed earlier, car held on the brake
            sim.PauseSession(); yield return null;
            Keys(Key.W);                                             // the trigger that clicks "Resume" is still squeezed
            for (int i = 0; i < 60 && DriverInput.Instance.RightTrigger < .5f; i++) yield return null;   // registered as held
            VRMenu.Instance.TestPress("Resume");
            float vmax = 0;
            for (float t = 0; t < .6f; t += Time.deltaTime) { vmax = Mathf.Max(vmax, car.SpeedKmh); yield return null; }
            Keys(Key.S); yield return new WaitForSeconds(1f); Keys();
            Report("Resume clicked with the right trigger: the car does not move until the trigger is released", vmax < .3f, $"peak {vmax:0.0} km/h within 0.6 s of Resume");
        }

        IEnumerator HeldButtonThroughTransition()
        {
            sim.TestSetInputOverride(false);
            Keys(Key.Q);                                             // X held (it activated "Restart")
            for (int i = 0; i < 60 && !DriverInput.Instance.X; i++) yield return null;
            for (int i = 0; i < 3; i++) yield return null;
            sim.RestartSession();
            for (int i = 0; i < 8; i++) yield return null;
            int ind = sim.Indicator; Keys(); yield return null;
            Report("X held through Restart / Start Driving does not switch on the left indicator", ind == 0, $"indicator {ind}");
        }

        IEnumerator PauseAndActivateSameFrame()
        {
            yield return BeginAt(0);
            sim.TestSetInputOverride(false);
            Keys(Key.P, Key.Enter);                                  // B and A in the same frame
            for (int i = 0; i < 60 && !(DriverInput.Instance.B && DriverInput.Instance.A); i++) yield return null;
            yield return null; yield return null; yield return null;
            Keys(); yield return null;
            bool ok = sim.State == SessionState.Paused && VRMenu.Instance.CurrentPanel == "Pause";
            Report("B + A pressed together: the drive pauses and the pause menu stays (A is not taken as Resume)", ok, $"state {sim.State}, panel '{VRMenu.Instance.CurrentPanel}'");
        }

        IEnumerator WheelSingleHandOver180()
        {
            yield return BeginAt(0);
            sim.TestSetInputOverride(true); car.brake = 1;
            var grab = SteeringWheelGrab.Instance;
            if (!grab) { Report("One hand turns the wheel 195 deg without letting go: steering keeps winding", false, "no SteeringWheelGrab"); yield break; }
            var seq = new List<float>();
            for (float a = -90f; a <= 105f; a += 3f) { grab.TestGrab(true, a, true); yield return null; seq.Add(sim.PhysicalSteer ?? 0f); }
            for (int i = 0; i < 30; i++) { grab.TestGrab(true, 105f, true); yield return null; }
            float final = sim.PhysicalSteer ?? 0f, dir = Mathf.Sign(final), worstDrop = 0;
            for (int i = 1; i < seq.Count; i++) worstDrop = Mathf.Max(worstDrop, -(seq[i] - seq[i - 1]) * dir);   // any step against the winding direction
            grab.TestGrab(true, 105f, false); grab.TestEnd(); yield return null;
            Report("One hand turns the wheel 195 deg without letting go: steering winds to lock, never flips to the other side", Mathf.Abs(final) > .9f && worstDrop < .05f,
                $"largest reversal {worstDrop:0.00}, final {final:0.00} (lock {sim.steeringWheelLockDeg:0} deg)");
        }

        IEnumerator StopShortOfLineAtScriptedRed()
        {
            yield return BeginAt(1);
            sim.TestSetInputOverride(true);
            var st = im.route.steps[1]; var a = net.data.approaches[st.approach];
            var co = FindObjectsByType<IntersectionSignalCoordinator>(FindObjectsSortMode.None).First(c => c.approaches.Contains(st.approach));
            PlaceCar(a.stopPoint + a.rightDir * a.carriageWidth * .3f - a.travelDir * (27.5f + net.config.vehicleHalfLength), a.travelDir);
            float tw = Time.time;
            while (co.StateForApproach(st.approach) != SignalState.Green && Time.time - tw < 15) yield return null;
            float waited = Time.time - tw; bool green = co.StateForApproach(st.approach) == SignalState.Green;
            car.brake = 0; car.throttle = .35f;
            float td = Time.time;
            while (im.Results[1] == InstructionResult.Pending && Time.time - td < 15) yield return null;
            car.throttle = 0; car.brake = 1;
            Report("Instruction 2: full stop 27.5 m before the line on red, green given, driver proceeds -> Successful", green && im.Results[1] == InstructionResult.Successful, $"green {green} after {waited:0.0} s, result {im.Results[1]} ({im.Reasons[1]})");
        }

        IEnumerator InstructionTimeout()
        {
            yield return BeginAt(0);
            typeof(InstructionManager).GetField("stepStart", BF).SetValue(im, Time.time - im.route.steps[0].timeLimit - 1f);
            yield return null; yield return null;
            Report("Waiting indefinitely: the instruction fails on its time limit with a clear reason and the drive moves on", im.Results[0] == InstructionResult.Failed && (im.Reasons[0] ?? "").Contains("time ran out") && im.PhaseName == "Between", $"result {im.Results[0]} ({im.Reasons[0]}), phase {im.PhaseName}");
        }

        // One message per event (VRHud notifier): a critical rule alert and a lower-priority message in the same frame
        // show only the critical one, and the stale lower message never re-appears later. A failed step whose cause
        // the alert already explained adds no toast of its own.
        IEnumerator HudKeepsOutcomeUnderHigherAlert()
        {
            var hud = VRHud.Instance;
            hud.ClearAll(); hud.SetDrivingOverlayVisible(true);
            hud.Notify("tl_red_stop", "Red light. Stop", RoadRules.WarningPriority.High);
            hud.ShowWarning("Stale lower message", HudTone.Medium, 3.5f);
            string first = hud.CurrentAlertText;
            hud.StepResolved(false, "the car crossed the stop line on red.");
            bool staleSeen = false; float t0 = Time.time;
            while (Time.time - t0 < 8f) { if (hud.CurrentAlertText == "Stale lower message" || hud.CurrentAlertText == "Step missed") staleSeen = true; yield return null; }
            hud.ClearAll();
            Report("Two alerts in one frame: the critical one shows, the stale lower one and the explained step failure never appear", first == "Stop · red light" && !staleSeen, $"first '{first}', stale or duplicate shown {staleSeen}");
        }

        IEnumerator ResultsListViolations()
        {
            yield return BeginAt(0);
            vm.Record(ViolationCategory.RedLight, Severity.Serious, 20, "edge test: crossed the stop line on red");
            for (int i = 0; i < 5; i++) { im.TestResolve(true); im.TestSkipWaits(); if (i < 4) yield return WaitActive(i + 1); }
            float t0 = Time.time;
            while (VRMenu.Instance.CurrentPanel != "Results" && Time.time - t0 < 15f) { im.TestSkipWaits(); yield return null; }
            yield return new WaitForSeconds(2.5f);
            var texts = VRMenu.Instance.GetComponentsInChildren<TMP_Text>(true).Select(t => t.text).ToList();
            bool listed = texts.Any(t => t.Contains("Red light"));
            bool honest = !texts.Any(t => t.Contains("Every instruction completed safely"));
            Report("Results card after 5/5 with a serious red-light violation: violation listed, card does not say 'completed safely'", VRMenu.Instance.CurrentPanel == "Results" && listed && honest, $"panel {VRMenu.Instance.CurrentPanel}, listed {listed}, honest {honest}");
        }

        IEnumerator RepeatedRestartsNoLeaks()
        {
            var evt = typeof(DrivingSimulator).GetField("RestartListeners", BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Public);
            int Subs() => evt == null ? -1 : (evt.GetValue(null) as System.Delegate)?.GetInvocationList().Length ?? 0;
            int s0 = Subs();
            for (int i = 0; i < 10; i++) { sim.RestartSession(); yield return null; }
            yield return new WaitForSeconds(.5f);
            bool ok = Subs() == s0 && sim.State == SessionState.Driving && im.Current < 1 && vm.records.Count == 0;
            Report("10 rapid restarts: no duplicated restart listeners; session state clean", ok, $"RestartListeners {s0}->{Subs()}, state {sim.State}, step {im.Current}, records {vm.records.Count}");
        }

        IEnumerator NewUserResetsSteeringMode()
        {
            if (sim.Steering != SteeringMode.Tilt) sim.ToggleSteeringMode();
            sim.NewUser(); yield return null;
            var mode = sim.Steering;
            if (sim.Steering == SteeringMode.Tilt) sim.ToggleSteeringMode();
            sim.TutorialDone = true;
            Report("New User after the previous user chose tilt steering: thumbstick steering (what the tutorial teaches) is active", mode == SteeringMode.Thumbstick, $"mode after New User: {mode}");
        }

        IEnumerator StartupNoDrop()
        {
            yield return BeginAt(0);
            sim.TestSetInputOverride(true); car.brake = 1;
            float y0 = car.transform.position.y, dy = 0;
            for (float t = 0; t < 1.5f; t += Time.deltaTime) { dy = Mathf.Max(dy, Mathf.Abs(car.transform.position.y - y0)); yield return null; }
            Report("After a session start / reset the car sits at ride height: no drop or bounce", dy < .01f, $"max height change {dy * 1000:0} mm");
        }

        // ---------------------------------------------------------------- helpers
        void LateUpdate() { if (kb != null && kb.added) { kb.MakeCurrent(); InputSystem.QueueStateEvent(kb, new KeyboardState(held)); } }
        void Keys(params Key[] keys) { held = keys; if (kb != null) { kb.MakeCurrent(); InputSystem.QueueStateEvent(kb, new KeyboardState(keys)); } }

        IEnumerator BeginAt(int step)
        {
            Keys();
            if (sim.State == SessionState.Paused) sim.ResumeSession();
            sim.StartSession(); sim.TestSetInputOverride(true); car.throttle = 0; car.brake = 1;
            yield return WaitActive(0);
            for (int i = 0; i < step; i++) { im.TestResolve(true); im.TestSkipWaits(); yield return WaitActive(i + 1); }
        }

        IEnumerator WaitActive(int i)
        {
            float t = Time.time;
            while ((im.Current != i || im.PhaseName != "Active") && Time.time - t < 15f) { if (im.PhaseName != "Active") im.TestSkipWaits(); yield return null; }
        }

        void PlaceCar(Vector3 p, Vector3 fwd)
        {
            fwd.y = 0; fwd.Normalize(); p.y = car.transform.position.y;
            car.handbrake = false; car.ResetTo(p, Quaternion.LookRotation(fwd, Vector3.up)); car.throttle = 0; car.brake = 1;
        }

        void Report(string name, bool ok, string detail)
        {
            if (ok) pass++; else fail++;
            log.AppendLine($"[{(ok ? "PASS" : "FAIL")}] {name}  ({detail})");
            File.WriteAllText("Artifacts/QA/edge-case-progress.txt", log.ToString() + $" (t={Time.time:0}, state={sim?.State}, instr={im?.Current})");
        }
    }
}
#endif

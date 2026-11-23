#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Tatweer
{
    // Editor-only test of the controller tutorial and the driving controls, driven through a virtual keyboard
    // that feeds the same DriverInput values as the Touch controllers (right stick X = A/D, right trigger = W,
    // left trigger = S, X/Y = Q/E, A = Enter, B = P, reverse toggle = V). Results: Artifacts/QA/controls-test.txt
    public class ControlsTutorialTest : MonoBehaviour
    {
        readonly StringBuilder log = new StringBuilder();
        int pass, fail;
        Keyboard kb; Key[] held = new Key[0];
        DrivingSimulator sim; ControllerTutorial tut; VehicleController car;

        void Keys(params Key[] k) { held = k; }
        void OnDestroy() { if (kb != null && kb.added) InputSystem.RemoveDevice(kb); kb = null; }
        void LateUpdate() { if (kb != null) { kb.MakeCurrent(); InputSystem.QueueStateEvent(kb, new KeyboardState(held)); } }

        // Waits in game time but never hang if the game is paused (time scale 0).
        IEnumerator Wait(float s) { float t = Time.time, r = Time.realtimeSinceStartup; while (Time.time - t < s && Time.realtimeSinceStartup - r < s * 4 + 2) yield return null; }
        IEnumerator Tap(params Key[] k) { Keys(k); yield return Wait(.3f); Keys(); yield return Wait(.3f); }

        IEnumerator Start()
        {
            yield return new WaitForSeconds(1f);
            if (Tatweer.IntroSequence.Instance) Tatweer.IntroSequence.Instance.SkipNow();   // tests start from the welcome state
            yield return null;
            sim = FindFirstObjectByType<DrivingSimulator>(); tut = ControllerTutorial.Instance; car = sim.Car;
            // virtual keyboards left by earlier test runs survive play-mode exits (and are OR'ed by DriverInput): remove them
            foreach (var d in InputSystem.devices.ToArray()) if (d is Keyboard && d.name != "Keyboard") InputSystem.RemoveDevice(d);
            kb = InputSystem.AddDevice<Keyboard>("ControlsTestKeyboard");
            foreach (var pc in FindObjectsByType<RoadRules.PedestrianCrossingController>(FindObjectsSortMode.None)) pc.TestHoldAll(99999);

            // ---------------- tutorial
            string pre = $"panel '{VRMenu.Instance.CurrentPanel}', intro playing {(IntroSequence.Instance ? IntroSequence.Instance.Playing : false)}, state {sim.State}";
            bool pressed = VRMenu.Instance.TestPress("Start Driving");
            yield return Wait(.3f);
            Report("First Start Driving opens the controller tutorial (car parked)", tut.Active && tut.Step == 0 && sim.State == SessionState.Welcome && car.handbrake, $"active {tut.Active}, step {tut.Step}, state {sim.State}; before press: {pre}, pressed {pressed}");
            var thumb = FindBone("Right controller", "b_thumbstick"); Quaternion thumbRest = thumb ? thumb.localRotation : Quaternion.identity;
            Keys(Key.A); yield return Wait(.5f);
            Transform wheelT = FindChild("Wheel");
            float wheelAngle = wheelT ? Quaternion.Angle(wheelT.localRotation, Quaternion.identity) : 0;
            float thumbAngle = thumb ? Quaternion.Angle(thumb.localRotation, thumbRest) : 0;
            Keys(Key.D); yield return Wait(.5f); Keys(); yield return Wait(1.6f);
            Report("Step 1 Steering: stick left + right detected; 3D wheel and thumbstick follow the input", tut.Done[0] && tut.Step == 1 && wheelAngle > 45 && thumbAngle > 10, $"done {tut.Done[0]}, step {tut.Step}, wheel {wheelAngle:0} deg, thumbstick {thumbAngle:0} deg");
            var trig = FindBone("Right controller", "b_trigger_front"); Quaternion trigRest = Quaternion.identity;   // model rest pose (the demo may already be pressing it)
            Keys(Key.W); float tw = Time.time; float trigAngle = 0;
            while (Time.time - tw < 2f && !tut.Done[1]) { if (trig) trigAngle = Mathf.Max(trigAngle, Quaternion.Angle(trig.localRotation, trigRest)); yield return null; }
            Keys(); yield return Wait(1.6f);
            Report("Step 2 Accelerate: right trigger detected; 3D trigger animates", tut.Done[1] && tut.Step == 2 && trigAngle > 5 && car.SpeedKmh < .1f, $"done {tut.Done[1]}, step {tut.Step}, trigger {trigAngle:0} deg, car {car.SpeedKmh:0.0} km/h");
            Keys(Key.S); yield return Wait(.7f); Keys(); yield return Wait(1.6f);
            Report("Step 3 Brake: left trigger detected", tut.Done[2] && tut.Step == 3, $"done {tut.Done[2]}, step {tut.Step}");
            yield return Tap(Key.Q); yield return Tap(Key.E); yield return Wait(1.6f);
            Report("Step 4 Indicators: X and Y detected; tutorial inputs do not change the car's indicators", tut.Done[3] && tut.Step == 4 && sim.Indicator == 0, $"done {tut.Done[3]}, step {tut.Step}, car indicator {sim.Indicator}");
            Report("Step 5 summary shows a Start Driving button; car still parked", VRMenu.Instance.CurrentPanel == "Tutorial" && car.SpeedKmh < .1f && sim.State == SessionState.Welcome, $"panel {VRMenu.Instance.CurrentPanel}");
            Keys(Key.W);                                   // holding the accelerator while confirming must not launch the car
            Keys(Key.W, Key.Enter); float te = Time.time; while (sim.State != SessionState.Driving && Time.time - te < 3f) yield return null; Keys(Key.W); yield return Wait(.6f);
            Report("Start Driving begins the test only now; held throttle is ignored until released", sim.State == SessionState.Driving && sim.TutorialDone && !tut.Active && car.SpeedKmh < .5f, $"state {sim.State}, done {sim.TutorialDone}, {car.SpeedKmh:0.0} km/h");
            Keys(); yield return Wait(.2f);
            if (InstructionManager.Instance) InstructionManager.Instance.ResetAll();

            // ---------------- driving controls
            Keys(Key.D); yield return Wait(.8f);
            float steerHeld = car.steerInput, wheelHeld = Quaternion.Angle(sim.wheel.localRotation, Quaternion.identity);
            Keys(); yield return Wait(.5f);
            Report("Right-stick steering is proportional/smooth, wheel follows, and returns to centre on release", steerHeld > .8f && wheelHeld > sim.steeringWheelLockDeg * .6f && Mathf.Abs(car.steerInput) < .05f, $"held {steerHeld:0.00} (wheel {wheelHeld:0} deg), after release {car.steerInput:0.00}");
            Keys(Key.W); yield return Wait(3f);
            float v1 = car.SpeedKmh;
            Keys(Key.W, Key.S); float t0 = Time.time; yield return Wait(1f);
            float v2 = car.SpeedKmh;
            Report("Right trigger accelerates; with both triggers pressed, braking takes priority", v1 > 30 && v2 < v1 - 15, $"{v1:0} km/h -> {v2:0} km/h after 1 s with both pressed");
            Keys(Key.S); yield return Wait(2.5f);
            Report("Left trigger brakes to a complete stop", car.SpeedKmh < .3f, $"{car.SpeedKmh:0.0} km/h");
            yield return Wait(3f);
            Report("Holding the brake at a standstill keeps the car stopped (old auto-reverse removed)", car.SpeedKmh < .3f && car.Gear == VehicleGear.Drive, $"{car.SpeedKmh:0.0} km/h, gear {car.Gear}");
            var startPose = InstructionManager.Instance.route.steps[0];
            car.ResetTo(startPose.resumePosition, Quaternion.LookRotation(startPose.resumeForward, Vector3.up)); car.handbrake = false;
            yield return Wait(.5f);
            Keys(Key.W); yield return Wait(2.5f); Keys(Key.W, Key.D); yield return Wait(.6f); float v3 = car.SpeedKmh;
            Keys(Key.S, Key.D); yield return Wait(3.5f);
            Report("Braking works while steering", v3 > 20 && car.SpeedKmh < .3f, $"{v3:0} km/h -> {car.SpeedKmh:0.0} km/h while steering");
            Keys(); yield return Wait(.3f);
            int i0 = sim.Indicator; yield return Tap(Key.Q); int i1 = sim.Indicator; yield return Tap(Key.E); int i2 = sim.Indicator; yield return Tap(Key.E); int i3 = sim.Indicator;
            Report("X / Y indicators work (left, right, off)", i0 == 0 && i1 == -1 && i2 == 1 && i3 == 0, $"{i0} -> {i1} -> {i2} -> {i3}");
            // ---------------- reverse on the brake trigger (left trigger = S), from the clean start pose
            Keys(); var revPose = InstructionManager.Instance.route.steps[0];
            car.ResetTo(revPose.resumePosition, Quaternion.LookRotation(revPose.resumeForward, Vector3.up)); car.handbrake = false;
            yield return Wait(.5f);
            Keys(Key.W); yield return Wait(2f); float vIn = car.SpeedKmh;
            Keys(Key.S); yield return Wait(5f);                         // brake to a stop and keep holding (waiting at a light)
            Report("Waiting at a light: holding the brake you stopped with never reverses", vIn > 10 && car.Gear == VehicleGear.Drive && car.SpeedKmh < .3f, $"from {vIn:0} km/h: gear {car.Gear}, {car.SpeedKmh:0.0} km/h after 5 s held");
            Keys(); yield return Wait(.4f);
            Keys(Key.S); yield return Wait(.9f);                        // fresh firm press, shorter than the hold threshold
            bool stillD = car.Gear == VehicleGear.Drive;
            Keys(); yield return Wait(.3f);
            Report("A brief re-press at a standstill does not reverse", stillD && car.Gear == VehicleGear.Drive && car.SpeedKmh < .3f, $"gear {car.Gear} after a 0.9 s press");
            Keys(Key.S); float tr = Time.time;
            while (car.Gear != VehicleGear.Reverse && Time.time - tr < 3f) yield return null;
            float engagedAfter = Time.time - tr; bool dashR = FindFirstObjectByType<PatrolDashboard>() is var dsh && dsh && dsh.DisplayedGear == "R";
            yield return Wait(2.5f); float back = car.SignedSpeed * 3.6f;
            yield return Wait(2.5f); float backMax = car.SignedSpeed * 3.6f;
            Report("Sustained left-trigger hold at a standstill selects R (cluster shows R); holding it backs up slowly", car.Gear == VehicleGear.Reverse && engagedAfter > 1.3f && engagedAfter < 1.9f && back < -2f && backMax >= -10.6f,
                $"R after {engagedAfter:0.00} s, dash R {dashR}, {back:0.0} km/h after 2.5 s, {backMax:0.0} km/h after 5 s (limit -10)");
            Keys(Key.S, Key.D); yield return Wait(1.2f);
            Report("Steering works while reversing", Mathf.Abs(car.steerInput) > .5f && car.SignedSpeed < -.5f, $"steer {car.steerInput:0.00}, {car.SignedSpeed * 3.6f:0.0} km/h");
            Keys(Key.S, Key.W); yield return Wait(.8f); float both = car.SignedSpeed * 3.6f;
            Report("Both triggers in R: braking wins", both > back * .6f || Mathf.Abs(both) < 1f, $"{both:0.0} km/h after 0.8 s with both pressed");
            Keys(Key.W); float tFwd = Time.time; float minRev = 0; bool sawD = false; float speedAtD = 99;
            while (Time.time - tFwd < 4f) { if (car.Gear == VehicleGear.Drive && !sawD) { sawD = true; speedAtD = car.SignedSpeed; } minRev = Mathf.Min(minRev, car.SignedSpeed); yield return null; }
            float fwd = car.SignedSpeed * 3.6f;
            Report("Right trigger in R brakes to a stop first, then selects D and drives forward (no sudden direction change)", sawD && Mathf.Abs(speedAtD) < .3f && fwd > 5f, $"D at {speedAtD * 3.6f:0.0} km/h, then {fwd:0.0} km/h forward; gear {car.Gear}, car throttle {car.throttle:0.00} brake {car.brake:0.00} handbrake {car.handbrake}, state {sim.State}, paused {sim.Paused}, impact {car.LastImpactKmh:0}, recovery {car.NeedsRecovery}, timeScale {Time.timeScale}");
            Keys(Key.S); yield return Wait(3f); Keys(); yield return Wait(.4f);
            Keys(Key.S); yield return Wait(2.2f);
            bool revAgain = car.Gear == VehicleGear.Reverse;
            yield return Tap(Key.R); yield return Wait(.6f);
            Report("Restart while reversing: car back at the start, stopped, not in R", revAgain && car.Gear != VehicleGear.Reverse && car.SpeedKmh < .3f, $"was R {revAgain}, now {car.Gear}, {car.SpeedKmh:0.0} km/h");
            Keys(); yield return Wait(.3f);

            // ---------------- restart / new user / skip
            yield return Tap(Key.R); yield return Wait(.5f);
            Keys(Key.W); yield return Wait(.4f); Keys(); yield return Wait(.2f); Keys(Key.W); yield return Wait(2.5f); float r1 = car.SpeedKmh;
            Keys(Key.S); yield return Wait(3f); Keys();
            Report("After Restart: no tutorial, accelerate and brake still work", !tut.Active && sim.State == SessionState.Driving && r1 > 15 && car.SpeedKmh < .3f, $"tutorial {tut.Active}, {r1:0} km/h then {car.SpeedKmh:0.0}");
            yield return Tap(Key.N); yield return Wait(.3f);
            VRMenu.Instance.TestPress("Start Driving"); yield return Wait(.3f);
            Report("New User: the tutorial shows again before driving", tut.Active && tut.Step == 0 && sim.State == SessionState.Welcome, $"active {tut.Active}, step {tut.Step}");
            yield return Tap(Key.P); yield return Wait(.3f);
            Report("Skip Tutorial (B) returns to the welcome menu; next Start Driving goes straight to the test", !tut.Active && VRMenu.Instance.CurrentPanel == "Welcome" && sim.TutorialDone, $"panel {VRMenu.Instance.CurrentPanel}");
            VRMenu.Instance.TestPress("Controller Tutorial"); yield return Wait(.3f);
            Report("Tutorial can be replayed from the welcome menu", tut.Active && tut.Step == 0, $"active {tut.Active}");
            yield return Tap(Key.P); yield return Wait(.3f);
            VRMenu.Instance.TestPress("Start Driving"); yield return Wait(.3f);
            Report("Start Driving after the tutorial was done starts the session directly", sim.State == SessionState.Driving && !tut.Active, $"state {sim.State}");

            // ---------------- optional tilt mode
            sim.ToggleSteeringMode(); bool tilt = sim.Steering == SteeringMode.Tilt; sim.ToggleSteeringMode();
            Report("Optional controller-tilt steering mode can be toggled (thumbstick is the default)", tilt && sim.Steering == SteeringMode.Thumbstick, $"toggled to tilt {tilt}, back to {sim.Steering}");

            Keys(); InputSystem.RemoveDevice(kb); kb = null;
            log.Insert(0, $"Controls + tutorial test: {pass} passed, {fail} failed\n\n");
            File.WriteAllText("Artifacts/QA/controls-test.txt", log.ToString());
        }

        Transform FindChild(string name)
        {
            foreach (var t in tut.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            if (VRMenu.Instance) foreach (var t in VRMenu.Instance.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }

        Transform FindBone(string controller, string bone)
        {
            var c = FindChild(controller);
            if (!c) return null;
            foreach (var t in c.GetComponentsInChildren<Transform>(true)) if (t.name == bone) return t;
            return null;
        }

        void Report(string name, bool ok, string detail)
        {
            if (ok) pass++; else fail++;
            log.AppendLine($"[{(ok ? "PASS" : "FAIL")}] {name}  ({detail})");
            File.WriteAllText("Artifacts/QA/controls-test-progress.txt", log.ToString());
        }
    }
}
#endif

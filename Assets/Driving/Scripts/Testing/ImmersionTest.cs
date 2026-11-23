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
    // Editor-only checks for the immersion features: intro, physical steering wheel, haptics events,
    // audio routing, AI traffic (movement, spacing, signal compliance) plus UI captures.
    public class ImmersionTest : MonoBehaviour
    {
        readonly StringBuilder log = new StringBuilder();
        int pass, fail;
        DrivingSimulator sim; VehicleController car;
        int redRuns, signalChecks; float maxVig;
        readonly Dictionary<TrafficCar, float> lastAlong = new Dictionary<TrafficCar, float>();

        IEnumerator Start()
        {
            Directory.CreateDirectory("Artifacts/QA/immersion");
            sim = FindFirstObjectByType<DrivingSimulator>(); car = sim.Car;
            var intro = IntroSequence.Instance;
            // ---------------- intro
            yield return new WaitForSeconds(2.6f); yield return Capture("intro-1-title");
            yield return new WaitForSeconds(3.6f); yield return Capture("intro-2-patrol");
            bool playing = intro && intro.Playing;
            bool parked = car.SpeedKmh < .1f && sim.State == SessionState.Welcome;
            intro.Skip();
            float ts = Time.realtimeSinceStartup; while (intro.Playing && Time.realtimeSinceStartup - ts < 3) yield return null;
            yield return null;
            Report("Branded intro plays on launch, car parked; skipping goes straight to the welcome menu", playing && parked && !intro.Playing && VRMenu.Instance.CurrentPanel == "Welcome", $"playing {playing}, panel {VRMenu.Instance.CurrentPanel}");
            yield return Capture("welcome-after-intro");
            VRMenu.Instance.ShowReady(() => { }); yield return Capture("ready"); VRMenu.Instance.ShowSettings(false); yield return Capture("settings"); VRMenu.Instance.ShowPause(); yield return Capture("pause"); VRMenu.Instance.ShowWelcome(); yield return null;

            // ---------------- physical steering wheel
            sim.TutorialDone = true; sim.StartSession(); sim.TestSetInputOverride(false);
            if (InstructionManager.Instance) InstructionManager.Instance.ResetAll();
            var grab = SteeringWheelGrab.Instance;
            yield return new WaitForSeconds(.3f);
            grab.TestGrab(true, 0, true); yield return Frames(3);
            float atGrab = sim.SteerValue;
            for (int a = 0; a <= 20; a += 2) { grab.TestGrab(true, a, true); yield return null; }
            yield return new WaitForSeconds(.4f);
            float one = sim.SteerValue, wheelVis = Mathf.Abs(Mathf.DeltaAngle(0, sim.wheel.localEulerAngles.z));
            Report("One hand on the wheel: grabbing causes no jump; turning 20 deg (a third of the 60 deg wheel range) steers right; wheel and car follow", Mathf.Abs(atGrab) < .02f && one > .28f && one < .38f && car.steerInput > .28f && wheelVis > 15, $"at grab {atGrab:0.000}, after +20 deg {one:0.00} (car {car.steerInput:0.00}, wheel {wheelVis:0} deg)");
            grab.TestGrab(false, 180, true); yield return Frames(3);
            float atSecond = sim.SteerValue;
            for (int a = 0; a <= 15; a += 3) { grab.TestGrab(true, 20 + a, true); grab.TestGrab(false, 180 + a, true); yield return null; }
            yield return new WaitForSeconds(.4f);
            float two = sim.SteerValue;
            Report("Two hands: adding the second hand causes no jump; both hands turning steers further", Mathf.Abs(atSecond - one) < .03f && two > one + .1f, $"{one:0.00} -> second hand {atSecond:0.00} -> both +15 deg {two:0.00}");
            grab.TestGrab(true, 35, false); grab.TestGrab(false, 195, false); yield return null;
            float atRelease = sim.SteerValue; grab.TestEnd();
            yield return new WaitForSeconds(1.6f);
            Report("Release: steering continues from the wheel angle (no jump) and returns to centre", Mathf.Abs(atRelease - two) < .06f && Mathf.Abs(sim.SteerValue) < .05f && sim.PhysicalSteer == null, $"release {atRelease:0.00}, 1.6 s later {sim.SteerValue:0.00}");

            // ---------------- haptics (events fire; device output itself needs the headset)
            var hap = HapticsManager.Instance;
            float vigRest = ComfortVignette.Instance ? ComfortVignette.Instance.Strength : -1; maxVig = 0;
            int p0 = hap.PulsesSent;
            InstructionManager.Instance.Begin(); float tb = Time.time; while (InstructionManager.Instance.Current < 0 && Time.time - tb < 15) yield return null;
            InstructionManager.Instance.TestResolve(true); yield return null;
            bool success = hap.PulsesSent > p0 && hap.LastKind == HapticsManager.Kind.Success;
            InstructionManager.Instance.ResetAll();
            var start = InstructionManager.Instance.route.steps[1];
            car.ResetTo(start.resumePosition, Quaternion.LookRotation(start.resumeForward, Vector3.up)); car.handbrake = false;
            sim.TestSetInputOverride(true); car.throttle = 1; car.brake = 0; car.steerInput = 0;
            yield return new WaitForSeconds(3f);
            int p1 = hap.PulsesSent; car.throttle = 0; car.brake = 1;
            yield return new WaitForSeconds(1.5f);
            bool hardBrake = hap.PulsesSent > p1;
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube); wall.transform.position = car.transform.position + car.transform.forward * 14 + Vector3.up; wall.transform.localScale = new Vector3(6, 2, 1); wall.transform.rotation = car.transform.rotation;
            int p2 = hap.PulsesSent; car.brake = 0; car.throttle = .6f;
            float tw = Time.time; while (hap.LastKind != HapticsManager.Kind.Collision && Time.time - tw < 6) yield return null;
            bool collision = hap.PulsesSent > p2 && hap.LastKind == HapticsManager.Kind.Collision;
            car.throttle = 0; car.brake = 1; Destroy(wall); sim.TestSetInputOverride(false);
            Report("Haptic events fire: instruction success, hard braking, collision (comfortable, cooled down)", success && hardBrake && collision, $"success {success}, hard brake {hardBrake}, collision {collision}, total {hap.PulsesSent}");
            Report("Comfort vignette: invisible when calm, rises during hard acceleration / braking", ComfortVignette.Instance && vigRest < .01f && maxVig > .3f, $"at rest {vigRest:0.00}, peak {maxVig:0.00}");
            {
                var hud = VRHud.Instance; hud.SetDrivingOverlayVisible(true); hud.SetSpeedLimit(60, 0);
                hud.SetProgress(1, 5, "Continue straight. Stop at the red light at the next junction, then go when it turns green.", new[] { 1, 0, 0, 0, 0 });
                hud.ClearAll(); hud.SetSpeedLimit(60, 0); hud.SetProgress(1, 5, "Continue straight. Stop at the red light at the next junction, then go when it turns green.", new[] { 1, 0, 0, 0, 0 });
                hud.Notify("speed_l2", "Slow down", RoadRules.WarningPriority.Medium); yield return new WaitForSeconds(.6f); yield return Capture("hud-warning-short");
                hud.ClearAll(); hud.SetSpeedLimit(60, 1); hud.SetProgress(1, 5, "Pedestrian crossing ahead.", new[] { 1, 0, 0, 0, 0 });
                hud.Notify("collision", "Collision", RoadRules.WarningPriority.High); yield return new WaitForSeconds(.6f); yield return Capture("hud-warning-long");
                hud.ClearAll();
            }
            {
                // traffic-light HUD: lane-aware, mirrors the physical signal, hides after the stop line
                var net = RoadNetwork.Instance; var d = net.data; var hud = VRHud.Instance;
                int ai = System.Array.FindIndex(d.approaches, x => x.control == ApproachControl.Signal && x.node >= 0);
                var ap = d.approaches[ai]; var seg = d.segments[ap.segment];
                var co = FindObjectsByType<IntersectionSignalCoordinator>(FindObjectsSortMode.None).First(c => c.approaches.Contains(ai));
                int local = System.Array.IndexOf(co.approaches, ai);
                Vector3 lane = ap.stopPoint + ap.rightDir * (seg.LaneCentre(seg.Lanes - 1) - .15f);
                sim.TestSetInputOverride(true); car.handbrake = false;
                car.ResetTo(lane - ap.travelDir * 40f, Quaternion.LookRotation(ap.travelDir, Vector3.up)); car.brake = 1; car.throttle = 0;
                bool agree = true, lampsAgree = true; string seen = "";
                var apHeads = FindObjectsByType<TrafficLightController>(FindObjectsSortMode.None).Where(h => h.approach == ai && h.lampSlot >= 0).ToList();
                foreach (var st in new[] { SignalState.Red, SignalState.Green, SignalState.Amber })
                {
                    co.TestHold(local, st); yield return new WaitForSeconds(.6f);
                    int want = st == SignalState.Red ? 1 : st == SignalState.Amber ? 2 : 3;
                    lampsAgree &= apHeads.Count > 0 && apHeads.All(h => SignalLampBuffer.Get(h.lampSlot) == want);
                    seen += $"{st}->{(hud.SignalShown.HasValue ? hud.SignalShown.Value.ToString() : "none")} ";
                    agree &= hud.SignalApproach == ai && hud.SignalShown == co.StateForApproach(ai);
                    if (st == SignalState.Red) yield return Capture("hud-traffic-light");
                }
                car.ResetTo(lane + ap.travelDir * 25f, Quaternion.LookRotation(ap.travelDir, Vector3.up)); car.brake = 1;
                yield return new WaitForSeconds(1f);
                bool hidden = hud.SignalShown == null || hud.SignalApproach != ai;   // the passed light is gone (a further light ahead may show)
                car.ResetTo(lane + ap.rightDir * -(seg.LaneCentre(1) * 2 + 1) - ap.travelDir * 30f, Quaternion.LookRotation(-ap.travelDir, Vector3.up));
                yield return new WaitForSeconds(1f);
                bool oppositeHidden = hud.SignalShown == null;
                co.TestRelease(); sim.TestSetInputOverride(false);
                Report("Merged signal lamps follow the controller (red / green / amber on every head of the approach)", lampsAgree, $"{apHeads.Count} heads with lamp slots");
                Report("Traffic-light HUD shows the light for the driver's lane, matches the signal, hides after the stop line and for the opposite direction", agree && hidden && oppositeHidden, $"{seen}| after line hidden {hidden}, opposite hidden {oppositeHidden}");
            }
            {
                // navigation card: icon for the active instruction, distance along the route counts down as the car moves
                var im2 = InstructionManager.Instance; var hud2 = VRHud.Instance;
                im2.ResetAll(); im2.Begin();
                float tn = Time.time; while ((im2.Current != 0 || im2.PhaseName != "Active") && Time.time - tn < 25) yield return null;
                var st0 = im2.route.steps[0];
                Vector3 fwd = st0.resumeForward; fwd.y = 0; fwd.Normalize();
                sim.TestSetInputOverride(true); car.handbrake = false;
                car.ResetTo(st0.resumePosition, Quaternion.LookRotation(fwd, Vector3.up)); car.brake = 1;
                yield return new WaitForSeconds(1.2f);
                float d1 = hud2.NavDistanceShown; var icon1 = hud2.NavIconShown; string act1 = hud2.NavActionShown;
                yield return Capture("hud-navigation");
                car.ResetTo(st0.resumePosition + fwd * 40f, Quaternion.LookRotation(fwd, Vector3.up)); car.brake = 1;
                yield return new WaitForSeconds(1.6f);
                float d2 = hud2.NavDistanceShown;
                sim.TestSetInputOverride(false);
                Report("Navigation card: icon + action for the active instruction; distance along the route counts down as the car moves", d1 > 0 && d2 > 0 && Mathf.Abs((d1 - d2) - 40f) <= 12f && icon1 != NavIcon.None && act1.Length > 0, $"{icon1} '{act1}' {d1} m -> after 40 m: {d2} m");
                im2.ResetAll();
            }
            {
                var sched = FindFirstObjectByType<MirrorRenderScheduler>();
                sched.TestResetAdaptive();                 // the editor's own frame timing may already have stepped it up
                int e0 = sched.Every; sched.TestReportFrames(200, 20); int e1 = sched.Every; sched.TestReportFrames(200, 30); int e2 = sched.Every;
                sched.TestReportFrames(200, 0); int e3 = sched.Every; sched.TestReportFrames(200, 0); sched.TestReportFrames(200, 0); int e4 = sched.Every;
                Report("Mirrors refresh less often when frames run late (1 -> 2 -> 4) and recover after clean windows", e0 == 1 && e1 == 2 && e2 == 4 && e3 == 2 && e4 == 1, $"{e0} -> {e1} -> {e2} -> {e3} -> {e4}");
            }
            var vs = VehicleSounds.Instance;
            sim.TestSetIndicator(-1); int tk0 = vs ? vs.TicksPlayed : 0;
            yield return new WaitForSeconds(2f);
            int ticks = vs ? vs.TicksPlayed - tk0 : 0; sim.TestSetIndicator(0);
            Report("Vehicle sounds: door closes when the drive starts, indicator relay ticks with the lamp, thump on impact", vs && vs.DoorsPlayed > 0 && ticks >= 4 && ticks <= 6 && vs.ThumpsPlayed > 0, vs ? $"doors {vs.DoorsPlayed}, ticks in 2 s {ticks}, thumps {vs.ThumpsPlayed}" : "missing");

            // ---------------- audio routing
            var amb = AmbientAudio.Instance;
            var im = InstructionManager.Instance; var warn = InstructorWarningManager.Instance;
            bool groups = amb && amb.voiceGroup && amb.warningGroup && amb.vehicleGroup && amb.ambienceGroup;
            bool routed = groups && sim.voice.outputAudioMixerGroup == amb.voiceGroup && im.voice.outputAudioMixerGroup == amb.voiceGroup && warn.voice.outputAudioMixerGroup == amb.warningGroup;
            var ambSources = amb.GetComponentsInChildren<AudioSource>().Concat(car.GetComponentsInChildren<AudioSource>()).Where(s => s.outputAudioMixerGroup == amb.ambienceGroup || s.outputAudioMixerGroup == amb.vehicleGroup).ToList();
            Report("Audio mixer: voice > warnings > vehicle > ambience groups; voices and ambience routed; loops assigned", routed && ambSources.Count(s => s.loop && s.clip) >= 4, $"groups {groups}, routed {routed}, ambience/vehicle sources {ambSources.Count}");

            // ---------------- AI traffic
            var cars = FindObjectsByType<TrafficCar>(FindObjectsSortMode.None).ToList();
            var startPos = cars.ToDictionary(c => c, c => c.transform.position);
            float minGap = 999; float t0 = Time.time;
            while (Time.time - t0 < 40f)
            {
                foreach (var a in cars) foreach (var b in cars) if (a != b) minGap = Mathf.Min(minGap, Vector3.Distance(a.transform.position, b.transform.position));
                yield return new WaitForSeconds(.1f);
            }
            float minMoved = cars.Min(c => Vector3.Distance(c.transform.position, startPos[c]));
            Report("AI traffic: 8 cars (Camry / Patrol, both directions on both loops) move and keep apart", cars.Count >= 6 && minMoved > 40 && minGap > 4, $"{cars.Count} cars, least moved {minMoved:0} m, closest pair {minGap:0.0} m");
            Report("AI traffic never crossed a stop line on red", redRuns == 0 && signalChecks > 0, $"{signalChecks} stop-line crossings checked, {redRuns} on red");
            yield return CaptureFrom(cars[0].transform, "ai-car");
            var patrol = cars.FirstOrDefault(c => c.name == "AI car 1"); if (patrol) yield return CaptureFrom(patrol.transform, "ai-car-patrol");

            // ---------------- living city + driving feel
            var walkers = FindFirstObjectByType<SidewalkLife>();
            var flags = FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Count(r => r.name.StartsWith("UAE flag"));
            var fountains = FindObjectsByType<LODGroup>(FindObjectsSortMode.None).Count(g => g.name.StartsWith("Fountain "));
            bool walkersOnFootway = walkers && walkers.GetComponentsInChildren<Tatweer.RoadRules.PedestrianAgent>().Where(a => a.gameObject.activeSelf).All(a => a.transform.position.y > .1f);
            Report("Living city: pavement walkers around the driver, waving flags, live fountains", walkers && walkers.LiveCount >= 3 && walkersOnFootway && flags >= 4 && fountains >= 20,
                   $"walkers live {(walkers ? walkers.LiveCount : 0)} (on footway {walkersOnFootway}), flags {flags}, fountains {fountains}");
            var feel = FindFirstObjectByType<DrivingFeel>();
            var lis = FindFirstObjectByType<AudioListener>();
            var feelLoops = car.GetComponentsInChildren<AudioSource>(true).Count(a => a.loop && a.clip && (a.clip.name == "tyre_squeal" || a.clip.name == "rumble_strip"));
            Report("Driving feel: squeal and rumble loops on the car, wheel thumps wired, echo filter on the listener", feel && feelLoops == 2 && lis && lis.GetComponent<AudioReverbFilter>(),
                   $"feel {(bool)feel}, loops {feelLoops}, reverb {(lis && lis.GetComponent<AudioReverbFilter>())}, bumps so far {(feel ? feel.BumpsPlayed : 0)}, joints {(feel ? feel.JointsPlayed : 0)}, enclosure {(feel ? feel.Enclosure : 0):0.00}");

            // ---------------- UI pulse on a menu selection (welcome menu, game not paused)
            sim.NewUser(); yield return new WaitForSeconds(.3f);
            int p3 = hap.PulsesSent; var k = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>("ImmKb");
            float tk = Time.realtimeSinceStartup;
            while (hap.PulsesSent == p3 && Time.realtimeSinceStartup - tk < 5) { k.MakeCurrent(); UnityEngine.InputSystem.InputSystem.QueueStateEvent(k, new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.Space)); yield return null; }
            UnityEngine.InputSystem.InputSystem.RemoveDevice(k);
            Report("Menu selection gives a subtle UI pulse", hap.PulsesSent > p3 && hap.LastKind == HapticsManager.Kind.UiSelect, $"pulses {p3} -> {hap.PulsesSent}, last {hap.LastKind}");

            log.Insert(0, $"Immersion test: {pass} passed, {fail} failed\n\n");
            File.WriteAllText("Artifacts/QA/immersion-test.txt", log.ToString());
        }

        // stop-line compliance monitor
        void FixedUpdate()
        {
            if (ComfortVignette.Instance) maxVig = Mathf.Max(maxVig, ComfortVignette.Instance.Strength);
            foreach (var c in TrafficCar.All)
            {
                if (lastAlong.TryGetValue(c, out float prev))
                    foreach (var g in c.gates)
                    {
                        bool crossed = prev < g.along && c.Along >= g.along && c.Along - prev < 5;
                        if (!crossed) continue;
                        signalChecks++;
                        if (g.coordinator && g.coordinator.StateForApproach(g.approach) == SignalState.Red) redRuns++;
                    }
                lastAlong[c] = c.Along;
            }
        }

        IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }

        IEnumerator Capture(string name)
        {
            yield return null;
            var cam = Camera.main; if (!cam) yield break;
            Render(cam, name, 80);
        }

        IEnumerator CaptureFrom(Transform target, string name)
        {
            yield return null;
            var go = new GameObject("tmp cam"); var cam = go.AddComponent<Camera>();
            cam.transform.position = target.position + target.right * 7 + target.forward * 6 + Vector3.up * 2.2f;
            cam.transform.LookAt(target.position + Vector3.up * .8f);
            Render(cam, name, 50); Destroy(go);
        }

        static void Render(Camera cam, string name, float fov)
        {
            var rt = new RenderTexture(1600, 1000, 24) { antiAliasing = 4 };
            var prevT = cam.targetTexture; float prevFov = cam.fieldOfView;
            cam.fieldOfView = fov; cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1600, 1000, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1600, 1000), 0, 0); tex.Apply();
            RenderTexture.active = null; cam.targetTexture = prevT; cam.fieldOfView = prevFov;
            File.WriteAllBytes("Artifacts/QA/immersion/" + name + ".png", tex.EncodeToPNG());
            Destroy(tex); rt.Release(); Destroy(rt);
        }

        void Report(string name, bool ok, string detail)
        {
            if (ok) pass++; else fail++;
            log.AppendLine($"[{(ok ? "PASS" : "FAIL")}] {name}  ({detail})");
            File.WriteAllText("Artifacts/QA/immersion-progress.txt", log.ToString());
        }
    }
}
#endif

#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace Tatweer
{
    // Popup layout audit (op qa-ui-layout-test-start): every HUD alert (all rule / info / success / mistake messages plus
    // short, long and very long copy), the navigation chip (every action string, with and without distance and lane
    // line), and every menu panel are laid out and their rendered text bounds checked against the panel padding,
    // icons, neighbouring lines and button rects. Also checks simultaneous and repeated notifications.
    // Writes Artifacts/QA/ui-layout-test.txt and driver's-view captures in Artifacts/QA/ui/.
    public class UiLayoutTest : MonoBehaviour
    {
        readonly StringBuilder log = new StringBuilder(); int pass, fail;

        IEnumerator Start()
        {
            yield return new WaitForSecondsRealtime(1f);
            var sim = FindFirstObjectByType<DrivingSimulator>();
            if (IntroSequence.Instance) IntroSequence.Instance.SkipNow();
            var menu = VRMenu.Instance; var hud = VRHud.Instance;

            // ---------------- menus
            var panels = new List<(string, System.Action)>
            {
                ("Welcome", () => menu.ShowWelcome()),
                ("Settings", () => menu.ShowSettings(false)),
                ("Pause", () => menu.ShowPause()),
                ("Pause with message", () => menu.ShowPause("Collision detected. Drive carefully and keep your distance from other vehicles")),
                ("Ready", () => menu.ShowReady(() => { })),
                ("Results pass", () => menu.ShowResults("All five instructions completed safely.", true)),
                ("Results fail", () => menu.ShowResults("Red light run at junction 4; Stop sign missed; Speeding x2", false)),
            };
            foreach (var (name, show) in panels)
            {
                show(); yield return new WaitForSecondsRealtime(name.StartsWith("Results") ? 3.5f : .4f);   // results animate in
                var probs = menu.TestLayoutProblems();
                Report($"Menu '{name}': all text inside the panel, labels inside buttons, no overlaps", probs.Count == 0, probs.Count == 0 ? "clean" : string.Join(" | ", probs.Take(4)));
            }

            // ---------------- HUD alerts
            sim.TutorialDone = true; sim.StartSession();
            yield return new WaitForSecondsRealtime(1.5f);
            var cases = new List<(string, VRHud.Icon)>(hud.AlertDefs);
            foreach (var t in new[] { "Car reset", "Light contact · no penalty", "Back on route", "Returned to route", "Keep holding to reverse",
                                      "Green light. Go", "Wrong side of the road", "Don't cross the solid line", "Slow down for pedestrians",
                                      "Too fast. Limit 60 km/h", "Come to a full stop", "Pedestrian crossing ahead", "Step timed out", "Step missed" })
                cases.Add((t, VRHud.Icon.None));
            cases.Add(("Go", VRHud.Icon.Circle)); cases.Add(("Stop", VRHud.Icon.Octagon)); cases.Add(("Slow down", VRHud.Icon.Circle));
            cases.Add(("Pedestrians are crossing ahead, slow down and be ready to stop before the crossing", VRHud.Icon.Pedestrian));
            cases.Add(("Collision. You hit another vehicle at the junction while turning right without giving way to oncoming traffic and pedestrians", VRHud.Icon.Collision));
            hud.ClearAll(); yield return new WaitForSecondsRealtime(.4f);   // chip hidden (inactive), as in real use
            int bad = 0; var first = new List<string>();
            foreach (var (text, icon) in cases)
            {
                string err = hud.TestAlertFit(text, icon);
                if (err != null) { bad++; if (first.Count < 4) first.Add(err); }
            }
            Report($"HUD alerts: {cases.Count} messages (short, long, very long; every icon) fit their panel, clear of the icon, <= 2 balanced lines", bad == 0, bad == 0 ? "clean" : string.Join(" | ", first));
            var longSize = Vector2.zero; hud.TestAlertFit(cases[cases.Count - 1].Item1, VRHud.Icon.Collision); longSize = hud.AlertSize;
            var P = UiKit.Pop(hud.distance);
            Report("Very long copy wraps to two balanced lines: panel width bounded, height holds both lines", longSize.x <= P.maxText + 2 * P.padX + P.key + 3 * P.gap + P.icon + .01f && longSize.y > P.icon + 2 * P.padY + .005f, $"{longSize.x:0.000} x {longSize.y:0.000} m");

            // ---------------- navigation chip
            var actions = new[] { "Turn left", "Turn right", "Continue straight", "Turn around", "Stop, then turn left", "Stop, then turn right", "Stop sign",
                                  "Give way to pedestrians", "Stop at the destination", "Green: go when clear", "Traffic light ahead", "Wait for green",
                                  "Move up to the stop line", "Prepare to stop", "Stop at the red light", "You have arrived",
                                  "Keep left and follow the signs for the corniche and the waterfront residences" };
            bad = 0; first.Clear(); int combos = 0;
            foreach (var a in actions)
                foreach (var d in new[] { "", "850 m", "45 m" })
                    foreach (var h in new[] { "", "Right lane", "Rerouting" })
                    {
                        combos++;
                        string err = hud.TestNavFit(d, a, h);
                        if (err != null) { bad++; if (first.Count < 4) first.Add(err); }
                    }
            Report($"Navigation chip: {combos} combinations fit, lines never overlap", bad == 0, bad == 0 ? "clean" : string.Join(" | ", first));

            // ---------------- simultaneous and repeated notifications
            hud.ClearAll(); yield return null;
            int shown0 = hud.AlertsShown;
            hud.Notify("lane_stay", "Stay in your lane", RoadRules.WarningPriority.Medium);
            hud.Notify("tl_red_stop", "Red light. Stop", RoadRules.WarningPriority.High);
            hud.Notify("stop_good", "Good stop", RoadRules.WarningPriority.Low);
            yield return null;
            Report("Simultaneous notifications: one popup at a time, the most important wins", hud.CurrentAlertKey == "tl_red_stop", $"showing {hud.CurrentAlertKey}, shown {hud.AlertsShown - shown0}");
            int shown1 = hud.AlertsShown;
            hud.Notify("tl_red_stop", "Red light. Stop", RoadRules.WarningPriority.High); hud.Notify("tl_red_stop", "Red light. Stop", RoadRules.WarningPriority.High);
            yield return null;
            Report("Repeated message extends the popup instead of stacking", hud.AlertsShown == shown1 && hud.CurrentAlertKey == "tl_red_stop", $"shown +{hud.AlertsShown - shown1}");

            // ---------------- driver's view captures (long and short copy)
            Directory.CreateDirectory("Artifacts/QA/ui");
            hud.ClearAll(); yield return null;
            hud.Notify(null, "Pedestrians are crossing ahead, slow down and be ready to stop before the crossing", RoadRules.WarningPriority.High);
            yield return new WaitForSecondsRealtime(.4f); Capture("popup-long");
            hud.ClearAll(); yield return new WaitForSecondsRealtime(.3f);
            hud.Notify("tl_green_go", "Green light. Go", RoadRules.WarningPriority.Low);
            yield return new WaitForSecondsRealtime(.4f); Capture("popup-go");

            log.Insert(0, $"UI layout test: {pass} passed, {fail} failed\n\n");
            File.WriteAllText("Artifacts/QA/ui-layout-test.txt", log.ToString());
        }

        static void Capture(string name)
        {
            var cam = Camera.main; if (!cam) return;
            var rt = new RenderTexture(1600, 1000, 24) { antiAliasing = 4 };
            var prevT = cam.targetTexture; float prevFov = cam.fieldOfView;
            cam.fieldOfView = 80; cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1600, 1000, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1600, 1000), 0, 0); tex.Apply();
            RenderTexture.active = null; cam.targetTexture = prevT; cam.fieldOfView = prevFov;
            File.WriteAllBytes("Artifacts/QA/ui/" + name + ".png", tex.EncodeToPNG());
            Destroy(tex); rt.Release(); Destroy(rt);
        }

        void Report(string name, bool ok, string detail)
        {
            if (ok) pass++; else fail++;
            log.AppendLine($"[{(ok ? "PASS" : "FAIL")}] {name}  ({detail})");
            File.WriteAllText("Artifacts/QA/ui-layout-progress.txt", log.ToString());
        }
    }
}
#endif

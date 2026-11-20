#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using Tatweer.RoadRules;
using UnityEngine;

namespace Tatweer
{
    // Editor-only checks for the navigation card: lane hints, live countdown along the route, re-routing when the car
    // leaves the route (instead of teleporting), back-on-route, and the far / timed-out fallback.
    public class NavigationTest : MonoBehaviour
    {
        readonly StringBuilder log = new StringBuilder();
        int pass, fail;
        DrivingSimulator sim; VehicleController car; InstructionManager im; VRHud hud; RoadNetworkData d;

        IEnumerator Start()
        {
            if (IntroSequence.Instance) IntroSequence.Instance.SkipNow();
            sim = FindFirstObjectByType<DrivingSimulator>(); car = sim.Car; im = InstructionManager.Instance; hud = VRHud.Instance; d = RoadNetwork.Instance.data;
            sim.TutorialDone = true; sim.StartSession(); sim.TestSetInputOverride(true);
            float t0 = Time.time; while ((im.Current != 0 || im.PhaseName != "Active") && Time.time - t0 < 25) yield return null;
            var st = im.route.steps[0];
            Vector3 fwd = st.resumeForward; fwd.y = 0; fwd.Normalize();

            // ---- 1. lane hint + countdown on the approach to the first turn
            Place(st.resumePosition, fwd); yield return new WaitForSeconds(1.2f);
            var info = NavigationGuide.Current();
            float a = hud.NavDistanceShown;
            Place(st.resumePosition + fwd * 15f, fwd); yield return new WaitForSeconds(1.2f);
            float b = hud.NavDistanceShown;
            Place(st.resumePosition + fwd * 30f, fwd); yield return new WaitForSeconds(1.2f);
            float c = hud.NavDistanceShown;
            Report("Approaching the first right turn: right-turn icon, 'Keep to the right lane' hint, distance counts down", info.icon == NavIcon.TurnRight && info.hint == "Keep to the right lane" && a > b && b > c, $"{info.icon} '{info.hint}' {a} -> {b} -> {c} m");

            // ---- 2. leave the route: re-routing guidance, no teleport
            im.offRouteFallbackSeconds = 999f;
            int rep0 = im.Repositions;
            var off = OffRouteSpot(st);
            Place(off.pos, off.dir);
            float tr = Time.time; while (!im.Rerouting && Time.time - tr < 6) yield return null;
            yield return new WaitForSeconds(.6f);
            var rr = NavigationGuide.Current();
            bool valid = rr.rerouting && rr.hint == "Re-routing" && (rr.icon == NavIcon.TurnLeft || rr.icon == NavIcon.TurnRight || rr.icon == NavIcon.Straight || rr.icon == NavIcon.UTurn) && rr.distance > 0;
            Report("Off the route: the card re-routes (manoeuvre + distance), the car is not teleported", im.Rerouting && valid && im.Repositions == rep0, $"rerouting {im.Rerouting}, {rr.icon} '{rr.action}' {rr.distance:0} m, repositions {rep0}->{im.Repositions}");

            // ---- 3. back on the route clears re-routing
            Place(st.resumePosition, fwd); yield return new WaitForSeconds(1f);
            Report("Back on the route: re-routing clears and the instruction continues", !im.Rerouting && im.Current == 0 && im.PhaseName == "Active", $"rerouting {im.Rerouting}, step {im.Current} {im.PhaseName}");

            // ---- 4. still lost after the fallback time: put back on the route
            im.offRouteFallbackSeconds = 2f;
            Place(off.pos, off.dir);
            tr = Time.time; while (im.Repositions == rep0 && Time.time - tr < 10) yield return null;
            Report("Still lost after the fallback time: the car is put back on the route", im.Repositions == rep0 + 1, $"repositions {rep0}->{im.Repositions}");

            im.offRouteFallbackSeconds = 45f; sim.TestSetInputOverride(false);
            log.Insert(0, $"Navigation test: {pass} passed, {fail} failed\n\n");
            File.WriteAllText("Artifacts/QA/navigation-test.txt", log.ToString());
        }

        // A point on a segment that is not part of the instruction's route, in its lane, near the route.
        (Vector3 pos, Vector3 dir) OffRouteSpot(InstructionStep st)
        {
            var routeSegs = st.routeSegments ?? new int[0];
            int best = -1; float bd = float.MaxValue;
            for (int i = 0; i < d.segments.Length; i++)
            {
                if (routeSegs.Contains(i)) continue;
                var s = d.segments[i]; var mid = s.points[s.points.Length / 2];
                float dd = Vector3.Distance(mid, st.resumePosition);
                if (dd < bd) { bd = dd; best = i; }
            }
            var sg = d.segments[best]; int k = sg.points.Length / 2;
            Vector3 dir = sg.points[k + 1] - sg.points[k]; dir.y = 0; dir.Normalize();
            Vector3 p = sg.points[k] + Vector3.Cross(Vector3.up, dir) * sg.LaneCentre(1);
            return (p, dir);
        }

        void Place(Vector3 p, Vector3 f)
        {
            p.y = car.transform.position.y;
            car.handbrake = false; car.ResetTo(p, Quaternion.LookRotation(f, Vector3.up)); car.brake = 1; car.throttle = 0;
        }

        void Report(string name, bool ok, string detail)
        {
            if (ok) pass++; else fail++;
            log.AppendLine($"[{(ok ? "PASS" : "FAIL")}] {name}  ({detail})");
            File.WriteAllText("Artifacts/QA/navigation-progress.txt", log.ToString());
        }
    }
}
#endif

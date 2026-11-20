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
    // Editor-only: the AI cars must never drive into the player. Each AI car is tested alone against the player
    // stopped in its lane (same direction and head-on), driving the wrong way towards it, stopped inside a
    // junction on its loop, crossing its path through a junction, and stopped in the next lane. A "contact" is
    // any overlap of the two footprints (or a physics impact) while the AI car is moving.
    public class AiSafetyTest : MonoBehaviour
    {
        readonly StringBuilder log = new StringBuilder();
        int pass, fail;
        DrivingSimulator sim; VehicleController car; Rigidbody prb; RoadNetworkData d;
        Vector3 homePos; Quaternion homeRot;

        // live monitor
        TrafficCar watched; bool monitoring;
        int movingContacts, movingImpacts, junctionEntries;
        float minGap, minAiSpeed;
        int junctionNode = -1; float junctionRadius;
        readonly HashSet<string> reasons = new HashSet<string>();
        // player driving
        float driveKmh; bool driving; System.Func<bool> brakeWhen;
        const float PHalfL = 2.45f, PHalfW = 1.0f;

        IEnumerator Start()
        {
            if (IntroSequence.Instance) IntroSequence.Instance.SkipNow();
            sim = FindFirstObjectByType<DrivingSimulator>(); car = sim.Car; prb = car.GetComponent<Rigidbody>();
            d = RoadNetwork.Instance.data;
            sim.TutorialDone = true; sim.StartSession();
            yield return new WaitForSeconds(.5f);
            if (InstructionManager.Instance) InstructionManager.Instance.ResetAll();
            sim.TestSetInputOverride(true); Hold();
            homePos = car.transform.position; homeRot = car.transform.rotation;
            car.Impact += OnImpact;

            var cars = TrafficCar.All.ToList();
            Report("AI traffic present (8 cars, two loops, both directions)", cars.Count >= 6 && cars.Count <= 8, $"{cars.Count} AI cars in the scene");
            // one representative car per loop and direction (the others share the same logic and paths)
            var reps = cars.Where(c => c.name == "AI car 0" || c.name == "AI car 2" || c.name == "AI car 4" || c.name == "AI car 6").ToList();
            if (reps.Count == 0) reps = cars.Take(2).ToList();
            foreach (var ai in reps)
            {
                foreach (var o in cars) if (o != ai) o.gameObject.SetActive(false);
                string tag = $"AI car {cars.IndexOf(ai)} ({ai.cruiseKmh:0} km/h)";
                yield return LaneStopped(ai, tag, false);
                yield return LaneStopped(ai, tag, true);
                yield return WrongWay(ai, tag);
                yield return AdjacentLane(ai, tag);
                yield return JunctionStopped(ai, tag);
                yield return JunctionCrossing(ai, tag);
                foreach (var o in cars) o.gameObject.SetActive(true);
            }
            car.Impact -= OnImpact;
            sim.TestSetInputOverride(false);
            log.Insert(0, $"AI safety test: {pass} passed, {fail} failed\n\n");
            File.WriteAllText("Artifacts/QA/ai-safety-test.txt", log.ToString());
        }

        // ---------------------------------------------------------------- scenarios

        IEnumerator LaneStopped(TrafficCar ai, string tag, bool headOn)
        {
            float a = FindClearStretch(ai, 90f);
            Vector3 p = ai.PointAt(a + 45f, out var t);
            PlacePlayer(p, headOn ? -t : t);
            ai.TestPlace(a, ai.cruiseKmh / 3.6f);
            Begin(ai);
            yield return new WaitForSeconds(12f);
            bool stopped = ai.SpeedMs < .1f;
            End();
            bool resumed = false;
            if (stopped) { yield return ParkPlayerAway(); float t0 = Time.time; while (Time.time - t0 < 6 && !resumed) { resumed = ai.SpeedMs > 2f; yield return null; } }
            Report($"{tag}: player stopped in its lane ({(headOn ? "facing it" : "same direction")}) - AI stops short, never touches, then drives on",
                movingContacts == 0 && movingImpacts == 0 && stopped && minGap > .5f && resumed,
                $"closest {minGap:0.0} m, moving contacts {movingContacts}, impacts {movingImpacts}, stopped {stopped}, resumed {resumed}, holds [{string.Join(",", reasons)}]");
        }

        IEnumerator WrongWay(TrafficCar ai, string tag)
        {
            float a = FindClearStretch(ai, 110f);
            Vector3 p = ai.PointAt(a + 75f, out var t);
            PlacePlayer(p, -t);
            ai.TestPlace(a, ai.cruiseKmh / 3.6f);
            Drive(25f, 25f, () => Gap(ai) < 6f);       // a reasonable driver brakes once very close
            Begin(ai);
            yield return new WaitForSeconds(12f);
            End(); driving = false; Hold();
            Report($"{tag}: player drives the wrong way towards it - AI stops, never drives into the player",
                movingContacts == 0 && movingImpacts == 0 && minGap > .3f,
                $"closest {minGap:0.0} m, moving contacts {movingContacts}, impacts {movingImpacts}, holds [{string.Join(",", reasons)}]");
            yield return ParkPlayerAway();
        }

        IEnumerator AdjacentLane(TrafficCar ai, string tag)
        {
            float a = FindClearStretch(ai, 90f);
            Vector3 p = ai.PointAt(a + 45f, out var t); t = Flat(t).normalized;
            // the other lane of the same carriageway (AI keeps to the inner lane; the outer lane is ~3.5 m kerbside)
            PlacePlayer(p + Vector3.Cross(Vector3.up, t) * 3.5f, t);
            ai.TestPlace(a, ai.cruiseKmh / 3.6f);
            Begin(ai);
            float start = ai.Along, t0 = Time.time; bool passed = false;
            while (Time.time - t0 < 25f && !passed) { passed = Mathf.Repeat(ai.Along - start, ai.Length) > 65f; yield return null; }
            End();
            Report($"{tag}: player stopped in the next lane - AI passes carefully without touching",
                movingContacts == 0 && movingImpacts == 0 && passed && minGap > .5f,
                $"closest {minGap:0.0} m, passed {passed} in {Time.time - t0:0.0} s, slowest {minAiSpeed * 3.6f:0} km/h, holds [{string.Join(",", reasons)}]");
            yield return ParkPlayerAway();
        }

        IEnumerator JunctionStopped(TrafficCar ai, string tag)
        {
            var j = ai.junctions.OrderByDescending(x => d.nodes[x.node].segments.Length).First();
            ai.PointAt(j.entryAlong, out var t); t = Flat(t).normalized;
            PlacePlayer(Flat(j.centre) + Vector3.up * homePos.y, Vector3.Cross(Vector3.up, t));   // across the AI's path
            ai.TestPlace(j.entryAlong - 70f, ai.cruiseKmh / 3.6f);
            junctionNode = j.node; junctionRadius = j.radius;
            Begin(ai);
            yield return new WaitForSeconds(14f);
            bool stoppedOutside = ai.SpeedMs < .1f && !ai.InsideJunction(j.node);
            End(); junctionNode = -1;
            yield return ParkPlayerAway();
            float t0 = Time.time; bool through = false;
            while (Time.time - t0 < 45f && !through) { through = Mathf.Repeat(ai.Along - j.exitAlong, ai.Length) < 20f; yield return null; }   // may first wait for its own red light
            Report($"{tag}: player stopped inside junction {j.node} - AI waits outside it, then continues once clear",
                movingContacts == 0 && movingImpacts == 0 && junctionEntries == 0 && through,
                $"closest {minGap:0.0} m, entered while occupied {junctionEntries}, waited outside {stoppedOutside}, went through after {through}, holds [{string.Join(",", reasons)}], after: speed {ai.SpeedMs:0.0}, hold '{ai.HoldReason}', player at {Vector3.Distance(car.transform.position, j.centre):0} m from junction");
        }

        IEnumerator JunctionCrossing(TrafficCar ai, string tag)
        {
            // the cross street most perpendicular to the AI's direction at a junction with 3+ arms
            TrafficCar.Junction best = default; int bestSeg = -1; float bestDot = 2; Vector3 bestDir = default;
            foreach (var j in ai.junctions)
            {
                ai.PointAt(j.entryAlong, out var t); t = Flat(t).normalized;
                foreach (int si in d.nodes[j.node].segments)
                {
                    var s = d.segments[si];
                    Vector3 outDir = Flat(SegPoint(s, s.nodeA == j.node, 30f) - j.centre).normalized;
                    float dot = Mathf.Abs(Vector3.Dot(outDir, t));
                    if (s.length > 60f && dot < bestDot) { bestDot = dot; best = j; bestSeg = si; bestDir = outDir; }
                }
            }
            if (bestSeg < 0) { Report($"{tag}: junction crossing", false, "no cross street found"); yield break; }
            var seg = d.segments[bestSeg]; bool fromA = seg.nodeA == best.node;
            Vector3 pStart = SegPoint(seg, fromA, 45f), travel = -bestDir;
            float lat = Mathf.Lerp(seg.medianHalfWidth + .3f, seg.edgeLineOffset, .5f);
            PlacePlayer(pStart + Vector3.Cross(Vector3.up, travel) * lat, travel);
            // time the AI so that, without any care, both would reach the junction centre together
            float tPlayer = 45f / (30f / 3.6f), aiV = ai.cruiseKmh / 3.6f * .85f;
            float aiCentre = best.entryAlong + 4f + best.radius;
            ai.TestPlace(aiCentre - aiV * tPlayer, ai.cruiseKmh / 3.6f);
            Vector3 centre = best.centre;
            Drive(30f, 30f, () => Vector3.Dot(Flat(car.transform.position - centre), travel) > 25f);
            junctionNode = best.node; junctionRadius = best.radius;
            Begin(ai);
            yield return new WaitForSeconds(12f);
            End(); junctionNode = -1; driving = false; Hold();
            Report($"{tag}: player drives across its path through junction {best.node} - AI gives way, no contact",
                movingContacts == 0 && movingImpacts == 0 && junctionEntries == 0 && minGap > .5f,
                $"closest {minGap:0.0} m, entered while player inside {junctionEntries}, slowest {minAiSpeed * 3.6f:0} km/h, holds [{string.Join(",", reasons)}]");
            yield return ParkPlayerAway();
        }

        // ---------------------------------------------------------------- helpers

        // a stretch of the loop with no junction or signal stop line, so the test exercises the player rules
        float FindClearStretch(TrafficCar ai, float span)
        {
            float best = 0, bestScore = -1;
            for (float a = 0; a < ai.Length; a += 5f)
            {
                bool ok = true;
                foreach (var g in ai.gates) if (Mathf.Repeat(g.along - a, ai.Length) < span + 10f) { ok = false; break; }
                if (ok) for (float x = 0; x <= span + 10f && ok; x += 2f)
                    foreach (var j in ai.junctions)
                        if (Mathf.Repeat(a + x - j.entryAlong, ai.Length) < Mathf.Repeat(j.exitAlong - j.entryAlong, ai.Length) + 6f) { ok = false; break; }
                if (!ok) continue;
                // prefer straight stretches
                ai.PointAt(a, out var t0); ai.PointAt(a + span, out var t1);
                float score = Vector3.Dot(Flat(t0).normalized, Flat(t1).normalized);
                if (score > bestScore) { bestScore = score; best = a; }
            }
            return best;
        }

        static Vector3 SegPoint(RoadSegment s, bool fromA, float dist)
        {
            float a = fromA ? dist : s.length - dist;
            int i = 1; while (i < s.along.Length - 1 && s.along[i] < a) i++;
            return Vector3.Lerp(s.points[i - 1], s.points[i], Mathf.InverseLerp(s.along[i - 1], s.along[i], a));
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }

        void PlacePlayer(Vector3 p, Vector3 fwd)
        {
            p.y = homePos.y;
            car.handbrake = false;
            car.ResetTo(p, Quaternion.LookRotation(Flat(fwd).normalized, Vector3.up));
            Hold();
        }

        void Hold() { driving = false; car.throttle = 0; car.brake = 1; car.steerInput = 0; }

        void Drive(float kmh, float startKmh, System.Func<bool> stopWhen)
        {
            driveKmh = kmh; brakeWhen = stopWhen; driving = true;
            car.brake = 0; prb.linearVelocity = car.transform.forward * startKmh / 3.6f;
        }

        IEnumerator ParkPlayerAway()
        {
            car.ResetTo(homePos, homeRot); Hold();
            yield return new WaitForSeconds(.2f);
        }

        void Begin(TrafficCar ai)
        {
            watched = ai; monitoring = true; movingContacts = movingImpacts = junctionEntries = 0;
            minGap = 999; minAiSpeed = 999; reasons.Clear();
        }

        void End() { monitoring = false; }

        float Gap(TrafficCar ai)
        {
            // separating-axis gap between the two footprints (negative = overlap)
            Vector3 pa = Flat(ai.transform.position), pb = Flat(car.transform.position), dd = pb - pa;
            Vector3 af = Flat(ai.transform.forward).normalized, ar = Vector3.Cross(Vector3.up, af);
            Vector3 bf = Flat(car.transform.forward).normalized, br = Vector3.Cross(Vector3.up, bf);
            float gap = -999;
            foreach (var ax in new[] { af, ar, bf, br })
            {
                float ra = Mathf.Abs(Vector3.Dot(af, ax)) * ai.halfLength + Mathf.Abs(Vector3.Dot(ar, ax)) * ai.halfWidth;
                float rb = Mathf.Abs(Vector3.Dot(bf, ax)) * PHalfL + Mathf.Abs(Vector3.Dot(br, ax)) * PHalfW;
                gap = Mathf.Max(gap, Mathf.Abs(Vector3.Dot(dd, ax)) - ra - rb);
            }
            return gap;
        }

        void FixedUpdate()
        {
            if (!sim) return;
            if (driving)
            {
                if (brakeWhen != null && brakeWhen()) Hold();
                else { car.steerInput = 0; car.brake = 0; car.throttle = car.SpeedKmh < driveKmh ? .6f : 0f; }
            }
            else { car.throttle = 0; car.brake = 1; }
            if (!monitoring || !watched) return;
            float g = Gap(watched);
            minGap = Mathf.Min(minGap, g);
            minAiSpeed = Mathf.Min(minAiSpeed, watched.SpeedMs);
            if (g < 0 && watched.SpeedMs > .3f) movingContacts++;
            if (!string.IsNullOrEmpty(watched.HoldReason)) reasons.Add(watched.HoldReason);
            if (junctionNode >= 0 && watched.InsideJunction(junctionNode) && watched.SpeedMs > .3f
                && Flat(car.transform.position - d.nodes[junctionNode].position).magnitude < junctionRadius + 2f) junctionEntries++;
        }

        void OnImpact(float kmh, Collision c)
        {
            var ai = c.collider ? c.collider.GetComponentInParent<TrafficCar>() : null;
            if (monitoring && ai && ai.SpeedMs > .3f) movingImpacts++;
        }

        void Report(string name, bool ok, string detail)
        {
            if (ok) pass++; else fail++;
            log.AppendLine($"[{(ok ? "PASS" : "FAIL")}] {name}  ({detail})");
            File.WriteAllText("Artifacts/QA/ai-safety-progress.txt", log.ToString());
        }
    }
}
#endif

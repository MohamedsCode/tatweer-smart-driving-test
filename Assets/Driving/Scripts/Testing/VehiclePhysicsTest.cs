#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace Tatweer
{
    // Editor-only physics acceptance tests. Drives the REAL VehicleController through its inputs
    // (throttle / brake / steer), against temporary static obstacles on the east boulevard, and measures
    // yaw rates, settling, bounce, climb and stopping. Results: Artifacts/QA/physics-test.txt
    [DefaultExecutionOrder(600)]
    public class VehiclePhysicsTest : MonoBehaviour
    {
        DrivingSimulator sim; VehicleController car; Rigidbody rb;
        readonly StringBuilder log = new StringBuilder();
        int pass, fail;
        readonly List<GameObject> props = new List<GameObject>();
        float maxYaw; bool nan;

        IEnumerator Start()
        {
            yield return new WaitForSeconds(1f);
            if (Tatweer.IntroSequence.Instance) Tatweer.IntroSequence.Instance.SkipNow();   // tests start from the welcome state
            yield return null;
            sim = FindFirstObjectByType<DrivingSimulator>(); car = sim.Car; rb = sim.vehicle;
            sim.StartSession();
            sim.TestSetInputOverride(true);
            if (InstructionManager.Instance) InstructionManager.Instance.ResetAll();   // keep instructions out of the physics tests
            foreach (var pc in FindObjectsByType<RoadRules.PedestrianCrossingController>(FindObjectsSortMode.None)) pc.TestHoldAll(99999);
            startPos = rb.position; haveStart = true;
            yield return new WaitForSeconds(.5f);

            // ---- 0. settle on the road
            yield return Place(new Vector3(40, 0, -5), Vector3.right);
            float y0 = rb.position.y; yield return new WaitForSeconds(1.5f);
            Report("Settles on the raycast suspension (grounded, no drift, no bounce)", car.Grounded && Mathf.Abs(rb.linearVelocity.y) < .05f && Flat(rb.linearVelocity).magnitude < .05f && Mathf.Abs(rb.angularVelocity.y) < .01f,
                $"grounded={car.Grounded} vy={rb.linearVelocity.y:0.000} y={rb.position.y:0.000} (placed {y0:0.000})");

            // ---- acceleration / top speed / braking profile (vehicle top speed 70 km/h, slow pull above 60)
            yield return Place(new Vector3(25, 0, -5), Vector3.right);
            float t0 = Time.time, t60 = -1, t90 = -1, prevK = 0, maxStep = 0, a50 = 0, a65 = 0;
            Drive(1, 0, 0);
            float vTop = 0; while (Time.time - t0 < 14 && rb.position.x < 230) { float k = car.SpeedKmh; vTop = Mathf.Max(vTop, k); if (t60 < 0 && k >= 60) t60 = Time.time - t0; if (t90 < 0 && k >= 69) t90 = Time.time - t0; if (a50 == 0 && k >= 50) a50 = car.LongitudinalAccel; if (a65 == 0 && k >= 65) a65 = car.LongitudinalAccel; maxStep = Mathf.Max(maxStep, k - prevK); prevK = k; yield return null; }
            Report("Acceleration: strong to 60 km/h, then much slower to the 70 km/h top speed (0-60 < 5 s, 60-69 > 3 s, no jumps)", t60 > 0 && t60 < 5 && t90 - t60 > 3f && t90 < 12f && a65 < a50 * .45f && maxStep < 1.5f, $"0-60 {t60:0.0} s, 60-69 {t90 - t60:0.0} s, accel at 50 km/h {a50:0.00} vs 65 km/h {a65:0.00} m/s2, final {car.SpeedKmh:0.0} km/h, top {vTop:0.0} at x {rb.position.x:0} t {Time.time - t0:0.0} s, largest per-frame speed step {maxStep:0.00} km/h");
            // stopping distances: before (brake 9.0 m/s^2, 0.14 s build, measured / simulated with the same model) vs now
            foreach (var (kmh, before) in new[] { (30f, 4.0f), (60f, 15.2f), (70f, 20.4f) })
            {
                yield return Place(new Vector3(20, 0, -5), Vector3.right);
                rb.linearVelocity = Vector3.right * (kmh / 3.6f); car.handbrake = false;
                yield return new WaitForFixedUpdate(); yield return new WaitForFixedUpdate();
                Drive(0, 1, 0); float xb = rb.position.x; float tb = Time.time;
                while (car.SpeedKmh > .5f && Time.time - tb < 8) yield return null;
                float dist = rb.position.x - xb;
                Report($"Braking {kmh:0}-0 km/h slightly shorter than before ({before:0.0} m), still progressive", dist < before && dist > before * .82f && Mathf.Abs(rb.angularVelocity.y) < .05f, $"{dist:0.0} m in {Time.time - tb:0.00} s (before {before:0.0} m, {100 * (dist - before) / before:0}%)");
            }
            yield return Place(new Vector3(20, 0, -5), Vector3.right);
            rb.linearVelocity = Vector3.right * (70 / 3.6f);
            Drive(0, 0, 0); float imp0 = car.LastImpactKmh; yield return new WaitForSeconds(3f);
            float coast = car.SpeedKmh;
            Report("Coasting slows gradually (70 km/h -> 57-67 km/h after 3 s)", coast > 57 && coast < 67, $"{coast:0} km/h after 3 s off-throttle{(car.LastImpactKmh != imp0 ? $" (impact {car.LastImpactKmh:0} km/h on the way)" : "")}");
            yield return Place(new Vector3(40, 0, -5), Vector3.right);
            rb.linearVelocity = Vector3.right * (66 / 3.6f);
            Drive(1, 0, 0); float vmax = 0; for (float t = 0; t < 7; t += Time.deltaTime) { vmax = Mathf.Max(vmax, car.SpeedKmh); yield return null; }
            float vEnd = car.SpeedKmh;
            Report("Top speed limited to 70 km/h (eases in, never exceeded)", vmax <= 70.3f && vEnd > 68.5f, $"max {vmax:0.0} km/h, after 7 s full throttle {vEnd:0.0} km/h");
            // speedometer = real motion: displacement over 1 s vs physics speed vs the cluster readout
            yield return Place(new Vector3(30, 0, -5), Vector3.right);
            rb.linearVelocity = Vector3.right * (60 / 3.6f); Drive(.35f, 0, 0);
            yield return new WaitForSeconds(1.5f);
            yield return new WaitForFixedUpdate();
            Vector3 pA = rb.position; float sumK = 0; int nK = 0;
            for (int i = 0; i < 50; i++) { yield return new WaitForFixedUpdate(); sumK += car.SpeedKmh; nK++; }   // exactly 50 physics steps
            float measured = Vector3.Distance(Flat(rb.position), Flat(pA)) / (nK * Time.fixedDeltaTime) * 3.6f, avgK = sumK / Mathf.Max(1, nK);
            var dash = FindFirstObjectByType<PatrolDashboard>();
            int shownKmh = dash ? dash.DisplayedKmh : -1;
            Report("Speedometer matches the car's real motion (displacement / time)", Mathf.Abs(avgK - measured) < 1f && (shownKmh < 0 || Mathf.Abs(shownKmh - car.SpeedKmh) < 2f), $"moved at {measured:0.0} km/h, physics average {avgK:0.0} km/h over the same second, cluster {shownKmh} km/h (physics now {car.SpeedKmh:0.0})");

            // ---- 1. low-speed wall collision (head-on)
            var wall = Prop("Test wall", new Vector3(120, 1.5f, -6), new Vector3(1, 3, 14), 0);
            yield return Place(new Vector3(80, 0, -5.5f), Vector3.right);
            yield return Impact("Low-speed wall collision (20 km/h, head-on)", 20, 0, 3f);
            Kill(wall);
            // ---- 2. angled wall impact (wall turned 30 degrees across the lane)
            var wallA = Prop("Test wall angled", new Vector3(125, 1.5f, -5.5f), new Vector3(1, 3, 14), 30);
            yield return Place(new Vector3(75, 0, -5.5f), Vector3.right);
            yield return Impact("Angled wall impact (40 km/h, 30 deg)", 40, 0, 3f);
            Kill(wallA);

            // ---- 3. parked vehicle, offset (corner) hit
            var parked = Prop("Test parked SUV", new Vector3(120, .9f, -6.6f), new Vector3(4.8f, 1.8f, 1.95f), 0);
            yield return Place(new Vector3(80, 0, -5.3f), Vector3.right);
            yield return Impact("Parked vehicle, offset corner hit (30 km/h)", 30, 0, 3f);
            Kill(parked);

            // ---- 4. side collision / sideswipe along a barrier, then straighten
            var barrier = Prop("Test barrier", new Vector3(110, .6f, -9.6f), new Vector3(60, 1.2f, .4f), 0);
            yield return Place(new Vector3(75, 0, -6.5f), Vector3.right);
            yield return Impact("Side collision: sideswipe into a barrier at 50 km/h, then straighten", 50, .55f, 3f, 1.2f);
            Kill(barrier);

            // ---- 5. driving into a curb (real raised curb at the road edge)
            yield return CurbTest();

            // ---- 6. braking during a turn
            yield return Place(new Vector3(30, 0, -5.5f), Vector3.right);
            rb.linearVelocity = Vector3.right * (70 / 3.6f);
            maxYaw = 0; Drive(0, 0, .5f);
            for (float t = 0; t < .6f; t += Time.deltaTime) { Track(); yield return null; }
            Drive(0, 1, .5f);
            float tStop = Time.time; while (car.SpeedKmh > .5f && Time.time - tStop < 6) { Track(); yield return null; }
            yield return new WaitForSeconds(.5f);
            Report("Braking during a turn (70 km/h, half lock, full brake): stops, no spin", car.SpeedKmh < .5f && maxYaw < 1.6f && Mathf.Abs(rb.angularVelocity.y) < .05f && !nan, $"max yaw {maxYaw:0.00} rad/s, stopped in {Time.time - tStop:0.0} s");

            // ---- 7. sharp steering at different speeds
            foreach (float kmh in new[] { 20f, 60f, 100f })
            {
                yield return Place(new Vector3(25, 0, -5.5f), Vector3.right);
                rb.linearVelocity = Vector3.right * (kmh / 3.6f);
                maxYaw = 0; float maxLat = 0; var trace = new System.Text.StringBuilder(); float nextT = 0;
                Drive(kmh / 120f * .9f + .1f, 0, 1);   // same pedal as the original scenario (keeps clear of the roadside obstacle)
                for (float t = 0; t < 1.6f; t += Time.deltaTime)
                {
                    Track();
                    if (kmh == 60 && Mathf.Abs(rb.angularVelocity.y) > .9f && trace.Length < 600) trace.Append($" SPIKE t{t:0.000}:v{Vector3.Dot(rb.linearVelocity, rb.transform.forward) * 3.6f:0}/yaw{rb.angularVelocity.y:0.00}/g{car.Grounded}/pos{rb.position.x:0.0},{rb.position.z:0.0}/imp{car.LastImpactKmh:0}");
                    if (kmh == 60 && t >= nextT) { nextT += .2f; trace.Append($" t{t:0.0}:v{car.SignedSpeed * 3.6f:0}/lat{Vector3.Dot(rb.linearVelocity, rb.transform.right):0.0}/yaw{rb.angularVelocity.y:0.00}"); }
                    maxLat = Mathf.Max(maxLat, Mathf.Abs(Vector3.Dot(rb.linearVelocity, rb.transform.right)));
                    yield return null;
                }
                Drive(0, 0, 0);
                yield return new WaitForSeconds(1.2f);
                float v = Mathf.Max(car.SpeedKmh / 3.6f, 1);
                float gripLimit = car.tyreMu * 9.81f / Mathf.Max(kmh / 3.6f * .7f, 1) + .3f;
                Report($"Full steering lock at {kmh:0} km/h: bounded yaw, no spin-out, recovers when released", maxYaw <= Mathf.Min(2.2f, gripLimit) + .05f && maxLat < 4f && Mathf.Abs(rb.angularVelocity.y) < .12f && !nan,
                    $"max yaw {maxYaw:0.00} rad/s (limit {Mathf.Min(2.2f, gripLimit):0.00}), max side slip {maxLat:0.0} m/s, yaw after release {rb.angularVelocity.y:0.000}{trace}");
            }

            // ---- 8. repeated collisions
            var wall2 = Prop("Test wall", new Vector3(110, 1.5f, -6), new Vector3(1, 3, 14), 25);
            float worst = 0; bool allSettled = true; var per = new StringBuilder();
            for (int i = 0; i < 5; i++)
            {
                yield return Place(new Vector3(85, 0, -5.5f + (i % 2) * 1.2f), Quaternion.Euler(0, 90 + (i - 2) * 6, 0) * Vector3.forward);
                maxYaw = 0;
                Drive(1, 0, 0);
                float tt = Time.time; while (car.SpeedKmh < 30 && Time.time - tt < 4) { Track(); yield return null; }
                Drive(.4f, 0, 0);
                while (Time.time - tt < 4f && rb.position.x < 108) { Track(); yield return null; }
                Drive(0, 0, 0);
                for (float t = 0; t < 2.5f; t += Time.deltaTime) { Track(); yield return null; }
                worst = Mathf.Max(worst, maxYaw);
                per.Append($" #{i + 1}: yaw {maxYaw:0.00} -> {rb.angularVelocity.y:0.000}, {car.SpeedKmh:0.0} km/h;");
                if (Mathf.Abs(rb.angularVelocity.y) > .05f) allSettled = false;
            }
            Report("Repeated collisions (5 x 30 km/h, varied angles): no torque accumulation, settles every time", worst < .7f && allSettled && !nan, $"worst yaw {worst:0.00} rad/s, settled={allSettled};{per}");
            Kill(wall2);

            // ---- 9. restart after a collision
            var wall3 = Prop("Test wall", new Vector3(110, 1.5f, -6), new Vector3(1, 3, 14), 0);
            yield return Place(new Vector3(85, 0, -5.5f), Vector3.right);
            Drive(1, 0, .3f); yield return new WaitForSeconds(2.5f);
            sim.RestartSession(); sim.TestSetInputOverride(true); Drive(0, 0, 0);
            if (InstructionManager.Instance) InstructionManager.Instance.ResetAll();
            yield return new WaitForSeconds(1.5f);
            Kill(wall3);
            Report("Restart after a collision: car back at the start, at rest", Flat(rb.position - StartPos()).magnitude < .3f && car.SpeedKmh < .2f && Mathf.Abs(rb.angularVelocity.y) < .01f, $"pos {rb.position.ToString("F2")} speed {car.SpeedKmh:0.00}");

            yield return FeelTest();

            sim.TestSetInputOverride(false);
            log.Insert(0, $"Vehicle physics test: {pass} passed, {fail} failed\n\n");
            Directory.CreateDirectory("Artifacts/QA");
            File.WriteAllText("Artifacts/QA/physics-test.txt", log.ToString());
            Debug.Log("[PhysicsTest] done: " + pass + " passed, " + fail + " failed");
        }

        Vector3 startPos; bool haveStart;
        Vector3 StartPos() { return haveStart ? startPos : rb.position; }

        void Awake() { }

        IEnumerator Impact(string name, float kmh, float steer, float settle, float steerHold = 0)
        {
            maxYaw = 0; nan = false;
            Drive(1, 0, 0);
            float t0 = Time.time;
            while (car.SpeedKmh < kmh && Time.time - t0 < 6) { Track(); yield return null; }
            Drive(kmh / 120f * .55f, 0, steer);
            bool hit = false; float hitAt = 0; float impactSpeed = 0;
            System.Action<float, Collision> h = (k, c) => { if (!hit) { hit = true; hitAt = Time.time; impactSpeed = k; } };
            car.Impact += h;
            float t1 = Time.time;
            while (!hit && Time.time - t1 < 6) { Track(); if (steerHold > 0 && Time.time - t1 > steerHold) Drive(.3f, 0, steer * .3f); yield return null; }
            Drive(0, 0, 0);
            Vector3 atHit = rb.position;
            float maxBack = 0;
            for (float t = 0; t < settle; t += Time.deltaTime)
            {
                Track();
                maxBack = Mathf.Max(maxBack, Vector3.Dot(atHit - rb.position, rb.transform.forward));
                yield return null;
            }
            car.Impact -= h;
            float yawEnd = Mathf.Abs(rb.angularVelocity.y);
            // Glancing hits may legitimately keep rolling (driver off the pedals); what must hold: bounded yaw,
            // yaw fully settled, no rebound / bounce-back, no numeric blow-up.
            bool ok = hit && maxYaw < 2.25f && yawEnd < .05f && maxBack < 1.0f && !nan;
            Report(name + ": predictable response, no spin, settles", ok, $"hit={hit} impact {impactSpeed:0} km/h, max yaw {maxYaw:0.00} rad/s, yaw after {settle:0} s {yawEnd:0.000}, speed {car.SpeedKmh:0.0} km/h, rebound {maxBack:0.00} m");
        }

        IEnumerator CurbTest()
        {
            // East boulevard: kerb on the south side of the eastbound carriageway. Drive diagonally into it.
            var net = RoadRules.RoadNetwork.Instance;
            yield return Place(new Vector3(60, 0, -4f), Quaternion.Euler(0, 90 + 25, 0) * Vector3.forward);
            float y0 = rb.position.y, maxY = y0, maxVy = 0; maxYaw = 0;
            Drive(1, 0, 0);
            float t0 = Time.time;
            while (car.SpeedKmh < 25 && Time.time - t0 < 4) { Track(); yield return null; }
            Drive(.3f, 0, 0);
            for (float t = 0; t < 2.5f; t += Time.deltaTime) { Track(); maxY = Mathf.Max(maxY, rb.position.y); maxVy = Mathf.Max(maxVy, rb.linearVelocity.y); yield return null; }
            Drive(0, 1, 0); yield return new WaitForSeconds(1.5f);
            var loc = net ? net.Locate(rb.position) : default;
            Report("Driving into a curb (25 km/h, 25 deg): rides up over it smoothly, no launch, no spin", maxY - y0 < .45f && maxVy < 2.5f && maxYaw < 1.2f && Mathf.Abs(rb.angularVelocity.y) < .05f && !nan,
                $"rise {maxY - y0:0.00} m, max vy {maxVy:0.00} m/s, max yaw {maxYaw:0.00}, lateral now {(loc.valid ? loc.lateral : 0):0.0} m");
        }

        // Driving feel (audio / haptic cues only): quiet in normal driving, squeal in an emergency stop, rumble on the
        // edge line of fast roads, a thump when a wheel climbs a kerb.
        IEnumerator FeelTest()
        {
            var feel = FindFirstObjectByType<DrivingFeel>();
            var net = RoadRules.RoadNetwork.Instance;
            if (!feel || !net) { Report("Driving feel present", false, "DrivingFeel or road network missing"); yield break; }
            // 1. normal driving: 50 km/h along the boulevard
            yield return Place(new Vector3(25, 0, -5.5f), Vector3.right);
            int b0 = feel.BumpsPlayed, j0 = feel.JointsPlayed; float sqMax = 0, encMax = 0;
            float t0 = Time.time;
            while (Time.time - t0 < 11 && rb.position.x < 200)
            {
                Drive(car.SpeedKmh < 50 ? .6f : .15f, 0, 0);
                sqMax = Mathf.Max(sqMax, feel.SquealLevel); encMax = Mathf.Max(encMax, feel.Enclosure);
                yield return null;
            }
            Report("Feel: normal 50 km/h driving is quiet (no squeal, no wheel thumps); road joints tick", sqMax < .05f && feel.BumpsPlayed == b0 && feel.JointsPlayed > j0,
                $"squeal max {sqMax:0.00}, wheel thumps {feel.BumpsPlayed - b0}, joints {feel.JointsPlayed - j0}, echo max {encMax:0.00}, reached x {rb.position.x:0}");
            // 2. emergency stop from 60 km/h
            yield return Place(new Vector3(40, 0, -5.5f), Vector3.right);
            rb.linearVelocity = Vector3.right * (60 / 3.6f); yield return new WaitForFixedUpdate();
            Drive(0, 1, 0); sqMax = 0;
            for (float t = 0; t < 2.5f; t += Time.deltaTime) { sqMax = Mathf.Max(sqMax, feel.SquealLevel); yield return null; }
            yield return new WaitForSeconds(.5f);
            Report("Feel: emergency stop from 60 km/h squeals the tyres, and the squeal ends at rest", sqMax > .3f && feel.SquealLevel < .05f, $"squeal max {sqMax:0.00}, at rest {feel.SquealLevel:0.00}");
            // 3. right wheels riding the edge line
            var p = new Vector3(40, 0, -5.5f);
            var loc = net.Locate(p);
            float rum = 0; string kind = "?";
            if (loc.valid)
            {
                var seg = net.data.segments[loc.segment];
                float travel = Mathf.Sign(Vector3.Dot(Vector3.right, loc.tangent));
                float half = Mathf.Abs(car.wheelAnchors[0].x);
                float shift = (seg.edgeLineOffset - half) - loc.lateral * travel;
                p += Vector3.Cross(Vector3.up, Vector3.right) * shift;
                kind = seg.type.ToString();
                yield return Place(p, Vector3.right);
                float t1 = Time.time;
                while (Time.time - t1 < 4) { Drive(car.SpeedKmh < 40 ? .5f : .1f, 0, 0); rum = Mathf.Max(rum, feel.RumbleLevel); yield return null; }
                bool fast = seg.type == RoadRules.RoadType.PerimeterArterial || seg.type == RoadRules.RoadType.DowntownBoulevard;
                Report("Feel: right wheels on the edge line of a fast road buzz the rumble strip", fast ? rum > .5f : rum < .01f, $"{kind}, rumble max {rum:0.00}");
            }
            else Report("Feel: rumble strip test road found", false, "east boulevard not located");
            // 4. a wheel climbing the kerb
            int b1 = feel.BumpsPlayed;
            yield return Place(new Vector3(60, 0, -4f), Quaternion.Euler(0, 90 + 25, 0) * Vector3.forward);
            Drive(1, 0, 0); float t2 = Time.time;
            while (car.SpeedKmh < 20 && Time.time - t2 < 4) yield return null;
            Drive(.3f, 0, 0); yield return new WaitForSeconds(2.5f);
            Drive(0, 1, 0); yield return new WaitForSeconds(1f);
            Report("Feel: wheels climbing the kerb thump (per wheel, a handful, not a buzz)", feel.BumpsPlayed - b1 >= 1 && feel.BumpsPlayed - b1 <= 12, $"thumps {feel.BumpsPlayed - b1}");
        }

        void Track()
        {
            float y = Mathf.Abs(rb.angularVelocity.y);
            maxYaw = Mathf.Max(maxYaw, y);
            var p = rb.position; if (float.IsNaN(p.x + p.y + p.z)) nan = true;
        }

        void Drive(float throttle, float brake, float steer)
        {
            car.throttle = throttle; car.brake = brake; car.steerInput = steer; car.handbrake = false;
        }

        IEnumerator Place(Vector3 p, Vector3 dir)
        {
            Drive(0, 0, 0);
            var q = Quaternion.LookRotation(Flat(dir).normalized, Vector3.up);
            car.ResetTo(new Vector3(p.x, startPos.y, p.z), q);
            car.handbrake = false;
            yield return new WaitForFixedUpdate();
            yield return new WaitForSeconds(.6f);
        }

        GameObject Prop(string name, Vector3 c, Vector3 size, float yaw)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name; go.transform.position = c; go.transform.rotation = Quaternion.Euler(0, yaw, 0); go.transform.localScale = size;
            props.Add(go);
            return go;
        }

        void Kill(GameObject g) { if (g) Destroy(g); }

        void Report(string name, bool ok, string detail)
        {
            if (ok) pass++; else fail++;
            log.AppendLine($"[{(ok ? "PASS" : "FAIL")}] {name}  ({detail})");
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }
    }
}
#endif

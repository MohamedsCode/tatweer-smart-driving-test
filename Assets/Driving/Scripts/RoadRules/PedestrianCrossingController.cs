using UnityEngine;

namespace DesertDrive.RoadRules
{
    // One pedestrian crossing: drives its pedestrians and judges whether the driver yields.
    public class PedestrianCrossingController : MonoBehaviour
    {
        public int crossing;
        public IntersectionSignalCoordinator signal;   // null for zebra crossings
        public PedestrianAgent[] agents;
        [System.NonSerialized] public float testSpeedScale = 1f;

        enum PedMode { Waiting, Crossing, Retreat }
        class Ped { public PedestrianAgent agent; public PedMode mode; public float side = -1; public float s; public float waitUntil; public float laneOffset; public bool held; }
        Ped[] peds;
        RoadNetwork net; RoadRulesConfig cfg; Crossing c;
        static int activeCount;
        bool active, warnedAhead, warnedSlow, judgedPass, frontWasIn;
        float lastContact = -99;
        System.Random rnd;
        public static readonly System.Collections.Generic.List<PedestrianCrossingController> All = new System.Collections.Generic.List<PedestrianCrossingController>();
        bool scripted;                 // instruction-driven crossing in progress (pedestrian starts when the car approaches)

        void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        void OnDestroy() { All.Remove(this); DrivingSimulator.RestartListeners -= ResetForSession; }

        // Instruction hook: send one pedestrian across from the kerb on the car's side, now.
        public void ScriptCrossingFor(Vector3 carFront, float carSide)
        {
            if (peds == null || peds.Length == 0) return;
            if (!active && activeCount < cfg.maxActivePedestrians + 2) { active = true; activeCount++; foreach (var q in peds) { q.mode = PedMode.Waiting; q.s = q.side * (c.halfLength + 1.3f); Place(q); q.agent.gameObject.SetActive(true); } }
            var p = peds[0];
            float side = carSide == 0 ? 1 : Mathf.Sign(carSide);
            p.side = side; p.s = side * (c.halfLength + .6f); p.mode = PedMode.Crossing; p.held = false;
            p.agent.gameObject.SetActive(true);
            Place(p);
            scripted = true;
            for (int i = 1; i < peds.Length; i++) if (peds[i].mode == PedMode.Waiting) peds[i].waitUntil = Time.time + 25;
        }
        public void EndScript() { scripted = false; }

        void Start()
        {
            net = RoadNetwork.Instance; cfg = net ? net.config : null;
            if (!net) { enabled = false; return; }
            c = net.data.crossings[crossing];
            rnd = new System.Random(crossing * 7919 + 13);
            peds = new Ped[agents.Length];
            for (int i = 0; i < agents.Length; i++)
            {
                peds[i] = new Ped { agent = agents[i], side = i % 2 == 0 ? -1 : 1, laneOffset = (i - (agents.Length - 1) * .5f) * 1.1f };
                peds[i].s = peds[i].side * (c.halfLength + 1.3f);
                peds[i].waitUntil = Time.time + 2 + (float)rnd.NextDouble() * 6;
                Place(peds[i]);
                agents[i].gameObject.SetActive(false);
            }
            DrivingSimulator.RestartListeners += ResetForSession;
        }

        void ResetForSession()
        {
            if (peds == null) return;
            lastContact = -99; scripted = false; warnedAhead = warnedSlow = judgedPass = frontWasIn = false; testSpeedScale = 1;
            foreach (var p in peds) { p.mode = PedMode.Waiting; p.s = p.side * (c.halfLength + 1.3f); p.waitUntil = Time.time + 2 + (float)rnd.NextDouble() * 6; p.held = false; Place(p); p.agent.Animate(false, 0); }
        }

        void OnDisable() { if (active) { active = false; activeCount--; } All.Remove(this); }

        float SurfaceY(float s)
        {
            float a = Mathf.Abs(s);
            if (a > c.halfLength) return .18f;
            if (c.hasMedianRefuge && a < c.medianHalfWidth) return .2f;
            return .045f;
        }

        void Place(Ped p)
        {
            Vector3 pos = c.center + c.acrossDir * p.s + c.roadDir * p.laneOffset;
            pos.y = SurfaceY(p.s);
            p.agent.transform.position = pos;
            float heading = p.mode == PedMode.Waiting ? -p.side : (p.mode == PedMode.Retreat ? Mathf.Sign(p.s) : -p.side);
            p.agent.transform.rotation = Quaternion.LookRotation(c.acrossDir * heading, Vector3.up);
        }

        void Update()
        {
            float d = Vector3.Distance(net.Player.position, c.center);
            UpdateActivation(d);
            if (!active) return;
            float dt = Time.deltaTime;
            foreach (var p in peds) StepPed(p, dt);
            if (net.Player.running && !net.Player.paused) JudgeDriver(d);
        }

        void UpdateActivation(float d)
        {
            bool anyCrossing = false;
            foreach (var p in peds) if (p.mode != PedMode.Waiting) anyCrossing = true;
            bool want = d < cfg.pedestrianActivationRange || (active && anyCrossing) || (active && d < cfg.pedestrianActivationRange + 25);
            if (want && !active && activeCount < cfg.maxActivePedestrians)
            {
                active = true; activeCount++;
                foreach (var p in peds) { p.mode = PedMode.Waiting; p.s = p.side * (c.halfLength + 1.3f); Place(p); p.agent.gameObject.SetActive(true); }
            }
            else if (!want && active)
            {
                active = false; activeCount--;
                foreach (var p in peds) p.agent.gameObject.SetActive(false);
            }
        }

        // Vehicle footprint test in car-local space.
        bool CarCovers(Vector3 world, float pad)
        {
            var t = net.simulator.vehicle.transform;
            Vector3 l = t.InverseTransformPoint(world);
            return Mathf.Abs(l.x) < cfg.vehicleHalfWidth + pad && Mathf.Abs(l.z) < cfg.vehicleHalfLength + pad;
        }

        bool ZebraSafeToStart()
        {
            Vector3 rel = net.Player.front - c.center; rel.y = 0;
            float dx = Vector3.Dot(rel, c.roadDir);
            float lat = Vector3.Dot(rel, c.acrossDir);
            if (Mathf.Abs(lat) > c.halfLength + 3) return true;                     // car not on this road section
            float toward = Vector3.Dot(net.Player.velocity, -Mathf.Sign(dx) * c.roadDir);
            float dist = Mathf.Abs(dx) - c.width * .5f;
            if (dist < 3) return false;                                             // car is on or at the crossing
            if (toward < .5f) return true;                                          // stopped/yielding or moving away
            return dist > cfg.zebraSafeGap;
        }

        void StepPed(Ped p, float dt)
        {
            if (p.mode == PedMode.Waiting)
            {
                p.agent.Animate(false, 0);
                if (Time.time < p.waitUntil) return;
                bool go;
                if (signal)
                {
                    if (signal.PedState != PedSignalState.Walk) signal.RequestPedestrian();
                    go = signal.PedState == PedSignalState.Walk && signal.PedWalkRemaining > 2;
                }
                else go = ZebraSafeToStart();
                if (go) { p.mode = PedMode.Crossing; }
                return;
            }
            float dir = p.mode == PedMode.Crossing ? -p.side : Mathf.Sign(p.s);
            float target = p.mode == PedMode.Crossing ? -p.side * (c.halfLength + 1.3f) : Mathf.Sign(p.s) * (c.halfLength + 1.3f);
            float speed = cfg.pedestrianWalkSpeed * testSpeedScale;
            // Never step into the vehicle: hold while the car occupies the next couple of metres of the path.
            Vector3 ahead = c.center + c.acrossDir * (p.s + dir * 1.6f) + c.roadDir * p.laneOffset;
            p.held = CarCovers(ahead, .4f) || CarCovers(p.agent.transform.position, .2f);
            if (!p.held) p.s = Mathf.MoveTowards(p.s, target, speed * dt);
            p.agent.Animate(!p.held, speed);
            Place(p);
            if (Mathf.Abs(p.s - target) < .01f)
            {
                p.side = Mathf.Sign(p.s);
                p.mode = PedMode.Waiting;
                p.waitUntil = Time.time + 5 + (float)rnd.NextDouble() * 9;
                Place(p);
            }
        }

        // ---- Editor self-test hooks (no effect in normal play) ----
        public void TestHoldAll(float seconds)
        {
            if (peds == null) return;
            foreach (var p in peds) { p.mode = PedMode.Waiting; p.side = Mathf.Sign(p.s == 0 ? -1 : p.s); p.s = p.side * (c.halfLength + 1.3f); p.waitUntil = Time.time + seconds; Place(p); }
        }
        public void TestPlaceOnCrossing(int index, float s, float speedScale)
        {
            if (peds == null || index >= peds.Length) return;
            var p = peds[index];
            p.mode = PedMode.Crossing; p.side = -1; p.s = s; testSpeedScale = speedScale;
            if (!p.agent.gameObject.activeSelf) { p.agent.gameObject.SetActive(true); if (!active) { active = true; activeCount++; } }
            Place(p);
        }
        public int TestCrossingCount() { int n = 0; if (peds != null) foreach (var p in peds) if (p.mode != PedMode.Waiting && p.agent.gameObject.activeSelf) n++; return n; }

        void JudgeDriver(float dist)
        {
            Vector3 rel = net.Player.front - c.center; rel.y = 0;
            float dx = Vector3.Dot(rel, c.roadDir), lat = Vector3.Dot(rel, c.acrossDir);
            bool onThisRoad = Mathf.Abs(lat) < c.halfLength + 1 && Mathf.Abs(Vector3.Dot(net.Player.forward, c.roadDir)) > .6f;
            float toward = Vector3.Dot(net.Player.velocity, -Mathf.Sign(dx) * c.roadDir);
            float gap = Mathf.Abs(dx) - c.width * .5f;
            var ins = InstructorWarningManager.Instance; var vm = DrivingViolationManager.Instance;
            if (!onThisRoad || dist > 90) { warnedAhead = warnedSlow = judgedPass = false; frontWasIn = false; return; }

            bool conflict = false, anyPeople = false;
            foreach (var p in peds)
            {
                if (!p.agent.gameObject.activeSelf) continue;
                anyPeople = true;
                if (p.mode == PedMode.Waiting) continue;
                bool onRoad = Mathf.Abs(p.s) <= c.halfLength + .3f;
                bool sameCarriageway = Mathf.Sign(p.s) == Mathf.Sign(lat) || !c.hasMedianRefuge;
                if (onRoad && (sameCarriageway || Mathf.Abs(p.s - lat) < 3.5f)) conflict = true;
            }

            if (toward > .5f && gap > 0)
            {
                if (!warnedAhead && anyPeople && gap < 60 && ins) warnedAhead = ins.Warn("ped_ahead", "Pedestrian crossing ahead.", WarningPriority.Low, 20);
                if (!warnedSlow && conflict && gap < 45 && net.Player.speedKmh > 30 && ins) warnedSlow = ins.Warn("ped_slow", "Slow down and watch for pedestrians.", WarningPriority.Medium, 12);
                if (conflict && gap < 25 && net.Player.speedKmh > 8 && ins) ins.Warn("ped_giveway", "Please give way to the pedestrian.", WarningPriority.High, 6);
            }

            // Entering the crossing band while a pedestrian is in the vehicle's path = failure to yield (once per pass).
            bool frontIn = Mathf.Abs(dx) <= c.width * .5f;
            if (frontIn && !frontWasIn && toward > .3f && conflict && !judgedPass)
            {
                judgedPass = true;
                vm?.Record(ViolationCategory.FailToYield, Severity.Serious, cfg.failToYield, $"Drove onto the {(signal ? "signalised" : "zebra")} crossing while a pedestrian was crossing");
                ins?.Warn("ped_failyield", "You failed to yield at the crossing.", WarningPriority.High, 4);
            }
            frontWasIn = frontIn;
            if (gap > 8 && toward < -.5f) judgedPass = false;

            // Contact: stop the drive calmly, no graphic effects. The pedestrian steps back to the kerb.
            if (Time.time - lastContact > 6)
                foreach (var p in peds)
                {
                    if (!p.agent.gameObject.activeSelf || p.mode == PedMode.Waiting) continue;
                    if (CarCovers(p.agent.transform.position + Vector3.up * .9f, .25f) && net.Player.speedKmh > 1)
                    {
                        lastContact = Time.time;
                        vm?.Record(ViolationCategory.PedestrianContact, Severity.Serious, cfg.pedestrianContact, "Vehicle made contact with a pedestrian on the crossing");
                        ins?.Warn("ped_contact", "Stop. You made contact with a pedestrian. The drive is paused.", WarningPriority.High, 2);
                        net.simulator.SafetyStop("SAFETY STOP\nContact with a pedestrian.\nB / P: continue when ready");
                        foreach (var q in peds) if (q.mode == PedMode.Crossing) q.mode = PedMode.Retreat;
                        break;
                    }
                }
        }
    }
}

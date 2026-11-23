using UnityEngine;

namespace Tatweer.RoadRules
{
    // One pedestrian crossing: drives its pedestrians and judges whether the driver yields.
    public class PedestrianCrossingController : MonoBehaviour
    {
        public int crossing;
        public IntersectionSignalCoordinator signal;   // null for zebra crossings
        public PedestrianAgent[] agents;
        [System.NonSerialized] public float testSpeedScale = 1f;

        // Stroll = walking along the footway (approaching the crossing, or carrying on after crossing).
        enum PedMode { Waiting, Crossing, Retreat, Stroll }
        class Ped { public PedestrianAgent agent; public PedMode mode; public float side = -1; public float s; public float waitUntil; public float laneOffset; public bool held; public float along, alongTarget, pauseUntil; public float pace = 1f; }
        Ped[] peds;
        RoadNetwork net; RoadRulesConfig cfg; Crossing c;
        static int activeCount;
        bool active, warnedAhead, warnedSlow, judgedPass, frontWasIn, thanked;
        float lastContact = -99;
        System.Random rnd;
        public static readonly System.Collections.Generic.List<PedestrianCrossingController> All = new System.Collections.Generic.List<PedestrianCrossingController>();
        bool scripted;                 // instruction-driven crossing in progress (pedestrian starts when the car approaches)

        void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        void OnDestroy() { All.Remove(this); DrivingSimulator.RestartListeners -= ResetForSession; }

        // Instruction hook, stage 1: a pedestrian is already waiting at the kerb on the car's side, in plain view
        // well before the car arrives (no one ever appears in front of the car).
        public void ScriptPrepare(float carSide)
        {
            if (peds == null || peds.Length == 0) return;
            if (!active && activeCount < cfg.maxActivePedestrians + 2) { active = true; activeCount++; foreach (var q in peds) { q.mode = PedMode.Waiting; q.s = q.side * (c.halfLength + 1.3f); q.along = 0; Place(q); q.agent.gameObject.SetActive(true); } }
            var p = peds[0];
            float side = carSide == 0 ? 1 : Mathf.Sign(carSide);
            p.side = side; p.s = side * (c.halfLength + 1.1f); p.along = 0; p.mode = PedMode.Waiting; p.waitUntil = Time.time + 999; p.held = false;
            p.agent.gameObject.SetActive(true);
            Place(p);
            scripted = true;
            for (int i = 1; i < peds.Length; i++) if (peds[i].mode == PedMode.Waiting || peds[i].mode == PedMode.Stroll) peds[i].waitUntil = peds[i].pauseUntil = Time.time + 30;
        }

        // Stage 2: the waiting pedestrian steps out (called with several seconds of reaction time for the driver).
        public void ScriptGo()
        {
            if (peds == null || peds.Length == 0) return;
            var p = peds[0];
            if (p.mode == PedMode.Waiting) { p.mode = PedMode.Crossing; p.held = false; }
        }

        // Legacy single-step hook.
        public void ScriptCrossingFor(Vector3 carFront, float carSide) { ScriptPrepare(carSide); ScriptGo(); }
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
                peds[i] = new Ped { agent = agents[i], side = i % 2 == 0 ? -1 : 1, laneOffset = (i - (agents.Length - 1) * .5f) * 1.1f, pace = .85f + .3f * ((i * 37 + 11) % 10) / 9f };   // strolling pedestrians do not walk in lockstep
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
            foreach (var p in peds) { p.mode = PedMode.Waiting; p.s = p.side * (c.halfLength + 1.3f); p.along = 0; p.waitUntil = Time.time + 2 + (float)rnd.NextDouble() * 6; p.held = false; Place(p); p.agent.Animate(false, 0); }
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
            Vector3 pos = c.center + c.acrossDir * p.s + c.roadDir * (p.laneOffset + p.along);
            pos.y = SurfaceY(p.s);
            p.agent.transform.position = pos;
            if (p.mode == PedMode.Stroll && Mathf.Abs(p.alongTarget - p.along) > .05f && Time.time >= p.pauseUntil)
            {
                p.agent.transform.rotation = Quaternion.LookRotation(c.roadDir * Mathf.Sign(p.alongTarget - p.along), Vector3.up);
                return;
            }
            float heading = p.mode == PedMode.Waiting || p.mode == PedMode.Stroll ? -p.side : (p.mode == PedMode.Retreat ? Mathf.Sign(p.s) : -p.side);
            p.agent.transform.rotation = Quaternion.LookRotation(c.acrossDir * heading, Vector3.up);
        }

        void Update()
        {
            if (peds == null || cfg == null || net == null) return;     // not initialised (e.g. after a live script reload)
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
            foreach (var p in peds) if (p.mode == PedMode.Crossing || p.mode == PedMode.Retreat) anyCrossing = true;
            bool want = d < cfg.pedestrianActivationRange || (active && anyCrossing) || (active && d < cfg.pedestrianActivationRange + 40);
            activeCount = 0; foreach (var o in All) if (o && o.active) activeCount++;      // derived each time: never drifts
            if (want && !active && activeCount < cfg.maxActivePedestrians)
            {
                active = true; activeCount++;
                foreach (var p in peds)
                {
                    p.s = p.side * (c.halfLength + 1.3f);
                    if (rnd.NextDouble() < .5) { p.mode = PedMode.Stroll; p.along = (rnd.NextDouble() < .5 ? -1 : 1) * (5f + (float)rnd.NextDouble() * 7f); p.alongTarget = 0; p.pauseUntil = 0; }
                    else { p.mode = PedMode.Waiting; p.along = 0; }
                    Place(p); p.agent.gameObject.SetActive(true);
                }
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
            if (p.mode == PedMode.Stroll)
            {
                // Walk along the footway; when back at the crossing point, wait at the kerb.
                bool walking = Time.time >= p.pauseUntil && Mathf.Abs(p.alongTarget - p.along) > .01f;
                if (walking) p.along = Mathf.MoveTowards(p.along, p.alongTarget, cfg.pedestrianWalkSpeed * .9f * p.pace * dt);
                p.agent.Animate(walking, cfg.pedestrianWalkSpeed * .9f * p.pace);
                Place(p);
                if (!walking && Time.time >= p.pauseUntil)
                {
                    if (Mathf.Abs(p.along) > .05f) { p.pauseUntil = Time.time + 3 + (float)rnd.NextDouble() * 6; p.alongTarget = 0; }
                    else { p.along = 0; p.mode = PedMode.Waiting; p.waitUntil = Time.time + 1 + (float)rnd.NextDouble() * 3; Place(p); }
                }
                return;
            }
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
            float speed = cfg.pedestrianWalkSpeed * cfg.pedestrianCrossSpeedScale * testSpeedScale;
            // Signal turned for the vehicles while still crossing: finish crossing briskly.
            if (signal && p.mode == PedMode.Crossing && signal.PedState == PedSignalState.DontWalk) speed *= 2.2f;
            // Never step into the vehicle: hold while the car occupies the next couple of metres of the path.
            Vector3 ahead = c.center + c.acrossDir * (p.s + dir * 1.6f) + c.roadDir * p.laneOffset;
            p.held = CarCovers(ahead, .4f) || CarCovers(p.agent.transform.position, .2f);
            if (!p.held) p.s = Mathf.MoveTowards(p.s, target, speed * dt);
            p.agent.Animate(!p.held, speed);
            Place(p);
            if (Mathf.Abs(p.s - target) < .01f)
            {
                // Reached the far footway: carry on along it for a while (never vanish at the kerb).
                p.side = Mathf.Sign(p.s);
                p.mode = PedMode.Stroll;
                p.alongTarget = (rnd.NextDouble() < .5 ? -1 : 1) * (6f + (float)rnd.NextDouble() * 7f);
                p.pauseUntil = Time.time + .3f;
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
        public int TestCrossingCount() { int n = 0; if (peds != null) foreach (var p in peds) if ((p.mode == PedMode.Crossing || p.mode == PedMode.Retreat) && p.agent.gameObject.activeSelf) n++; return n; }

        void JudgeDriver(float dist)
        {
            Vector3 rel = net.Player.front - c.center; rel.y = 0;
            float dx = Vector3.Dot(rel, c.roadDir), lat = Vector3.Dot(rel, c.acrossDir);
            bool onThisRoad = Mathf.Abs(lat) < c.halfLength + 1 && Mathf.Abs(Vector3.Dot(net.Player.forward, c.roadDir)) > .6f;
            float toward = Vector3.Dot(net.Player.velocity, -Mathf.Sign(dx) * c.roadDir);
            float gap = Mathf.Abs(dx) - c.width * .5f;
            var ins = InstructorWarningManager.Instance; var vm = DrivingViolationManager.Instance;
            if (!onThisRoad || dist > 90) { warnedAhead = warnedSlow = judgedPass = thanked = false; frontWasIn = false; return; }

            bool conflict = false, anyPeople = false;
            foreach (var p in peds)
            {
                if (!p.agent.gameObject.activeSelf) continue;
                anyPeople = true;
                if (p.mode == PedMode.Waiting || p.mode == PedMode.Stroll) continue;
                bool onRoad = Mathf.Abs(p.s) <= c.halfLength + .3f;
                bool sameCarriageway = Mathf.Sign(p.s) == Mathf.Sign(lat) || !c.hasMedianRefuge;
                if (onRoad && (sameCarriageway || Mathf.Abs(p.s - lat) < 3.5f)) conflict = true;
            }

            if (toward > .5f && gap > 0)
            {
                if (!warnedAhead && anyPeople && gap < 60 && ins) warnedAhead = ins.Warn("ped_ahead", "Pedestrian crossing ahead", WarningPriority.Low, 20);
                if (!warnedSlow && conflict && gap < 45 && net.Player.speedKmh > 30 && ins) warnedSlow = ins.Warn("ped_slow", "Slow down for pedestrians", WarningPriority.Medium, 12);
                if (conflict && gap < 25 && net.Player.speedKmh > 8 && ins) ins.Warn("ped_giveway", "Give way to pedestrians", WarningPriority.High, 6);
            }
            // Safe driving recognised: stopped short of the crossing while someone is crossing in front.
            if (!thanked && conflict && gap > 0 && gap < 20 && net.Player.speedKmh < 2f && Tatweer.VRHud.Instance)
            {
                thanked = true;
                // no toast: giving way shows as the step result (cluster progress + haptic)
            }

            // Entering the crossing band while a pedestrian is in the vehicle's path = failure to yield (once per pass).
            bool frontIn = Mathf.Abs(dx) <= c.width * .5f;
            if (frontIn && !frontWasIn && toward > .3f && conflict && !judgedPass)
            {
                judgedPass = true;
                vm?.Record(ViolationCategory.FailToYield, Severity.Serious, cfg.failToYield, $"Drove onto the {(signal ? "signalised" : "zebra")} crossing while a pedestrian was crossing");
                ins?.Warn("ped_failyield", "You didn't give way", WarningPriority.High, 4);
            }
            frontWasIn = frontIn;
            if (gap > 8 && toward < -.5f) judgedPass = false;

            // Contact: stop the drive calmly, no graphic effects. The pedestrian steps back to the kerb.
            if (Time.time - lastContact > 6)
                foreach (var p in peds)
                {
                    if (!p.agent.gameObject.activeSelf || p.mode == PedMode.Waiting || p.mode == PedMode.Stroll) continue;
                    if (CarCovers(p.agent.transform.position + Vector3.up * .9f, .25f) && net.Player.speedKmh > 1)
                    {
                        lastContact = Time.time;
                        vm?.Record(ViolationCategory.PedestrianContact, Severity.Serious, cfg.pedestrianContact, "Vehicle made contact with a pedestrian on the crossing");
                        // The drive continues: the contact is a serious violation and fails the current instruction.
                        ins?.Warn("ped_contact", "Pedestrian hit", WarningPriority.High, 2);
                        foreach (var q in peds) if (q.mode == PedMode.Crossing) q.mode = PedMode.Retreat;
                        break;
                    }
                }
        }
    }
}

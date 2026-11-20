using System.Collections.Generic;
using System.Text;
using Tatweer.RoadRules;
using UnityEngine;

namespace Tatweer
{
    // Runs the five scored instructions sequentially. Each instruction is Pending until it resolves once to
    // Successful (1 point) or Failed (0 points); the session passes with >= passThreshold successes.
    // Ordinary rule warnings stay separate: only the violation categories an instruction explicitly checks
    // (red light for the signal stop, stop sign for the stop-sign turn, yielding for the crossing) affect it.
    [DefaultExecutionOrder(-30)]
    public class InstructionManager : MonoBehaviour
    {
        public static InstructionManager Instance { get; private set; }
        public InstructionRoute route;
        public DrivingSimulator simulator;
        public AudioSource voice;
        public GameObject destinationMarker;
        public float offRouteSeconds = 2.5f;
        public float betweenSteps = 2.2f;

        public int Current { get; private set; } = -1;
        public InstructionResult[] Results { get; private set; } = new InstructionResult[0];
        public string[] Reasons { get; private set; } = new string[0];
        public int Repositions { get; private set; }
        public bool Finished { get; private set; }

        enum Phase { Idle, Intro, Active, Between, Done }
        Phase phase = Phase.Idle;
        float phaseUntil, stepStart, offRouteTime;
        RoadNetwork net;
        readonly List<ViolationRecord> stepViolations = new List<ViolationRecord>();

        // per-step tracking
        bool enteredJunction, stoppedAtLine, sawRed, crossingArmed, crossingPassed, crossingPrepared;
        float prevPast = -999;
        float startDistance;

        void Awake()
        {
            Instance = this;
            if (!simulator) simulator = FindFirstObjectByType<DrivingSimulator>();
            if (!voice) { voice = gameObject.AddComponent<AudioSource>(); voice.playOnAwake = false; voice.spatialBlend = 0; }
            int n = route ? route.steps.Length : 0;
            Results = new InstructionResult[n]; Reasons = new string[n];
        }

        void Start()
        {
            net = RoadNetwork.Instance;
            if (DrivingViolationManager.Instance) DrivingViolationManager.Instance.Recorded += r => { if (phase == Phase.Active) stepViolations.Add(r); };
            ShowMarker(false);
        }

        public void ResetAll()
        {
            CleanupStep();
            ReactionTime = -1; stepOutTime = -1;
            int n = route ? route.steps.Length : 0;
            Results = new InstructionResult[n]; Reasons = new string[n];
            Current = -1; Repositions = 0; Finished = false; phase = Phase.Idle; introVoiceAt = -1;
            stepViolations.Clear();
            if (voice) voice.Stop();
            ShowMarker(false);
        }

        public void Begin()
        {
            ResetAll();
            if (!route || route.steps.Length == 0) return;
            phase = Phase.Intro;
            // The welcome card already shows the rules and the welcome voice already said "Welcome": the intro
            // voice starts after the door has closed and skips its opening "Welcome.". No popup repeating it.
            introVoiceAt = Time.time + .9f;
            phaseUntil = float.MaxValue;
        }

        float Play(string id)
        {
            var clip = Resources.Load<AudioClip>("Voice/Instructions/" + id);
            if (!clip || !voice) return 0;
            if (simulator && simulator.voice) simulator.voice.Stop();
            voice.Stop(); voice.clip = clip; voice.Play();
            return clip.length;
        }

        public bool Speaking => voice && voice.isPlaying;

        // Pedestrian reaction time for the crossing instruction (-1 = not measured / no braking needed).
        public float ReactionTime { get; private set; } = -1;
        float stepOutTime = -1;
        string ReactionNote() => ReactionTime < 0 ? "" : $" Reaction time {ReactionTime:0.0} s ({(ReactionTime <= .9f ? "good" : ReactionTime <= 1.4f ? "a little slow" : "slow")}).";

        void Activate(int i)
        {
            Current = i; phase = Phase.Active;
            var s = route.steps[i];
            stepStart = Time.time; offRouteTime = 0; Rerouting = false;
            enteredJunction = stoppedAtLine = sawRed = crossingArmed = crossingPassed = crossingPrepared = false;
            prevPast = -999;
            stepViolations.Clear();
            startDistance = TargetDistance(s);
            Play(s.voiceId);
            PushProgress();
            // The navigation card (icon + distance + action) and the voice carry the instruction; no duplicate popup.
            switch (s.kind)
            {
                case InstructionKind.StopAtRedLight:
                    var co = CoordinatorFor(s.approach);
                    if (co) co.ScriptRedForPlayer(s.approach);
                    break;
                case InstructionKind.ReachDestination:
                    ShowMarker(true, s.destination);
                    break;
            }
        }

        void CleanupStep()
        {
            if (Current >= 0 && route && Current < route.steps.Length)
            {
                var s = route.steps[Current];
                if (s.kind == InstructionKind.StopAtRedLight) { var co = CoordinatorFor(s.approach); if (co) co.ClearScriptedRed(); }
                if (s.kind == InstructionKind.YieldAtCrossing) { var pc = CrossingFor(s.crossing); if (pc) pc.EndScript(); }
            }
            ShowMarker(false);
        }

        static string Capital(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpper(s[0]) + s.Substring(1);

        void Resolve(bool success, string reason)
        {
            if (phase != Phase.Active || Results[Current] != InstructionResult.Pending) return;
            var s = route.steps[Current];
            Results[Current] = success ? InstructionResult.Successful : InstructionResult.Failed;
            Reasons[Current] = reason;
            CleanupStep();
            // Outcome is shown as a popup only: the voice is reserved for the instructions themselves.
            if (success && HapticsManager.Instance) HapticsManager.Instance.PulseBoth(HapticsManager.Kind.Success);
            if (VRHud.Instance) VRHud.Instance.ShowWarning(success ? Capital(reason) : "Missed: " + reason, success ? HudTone.Success : HudTone.Medium, 3.5f, 3);
            PushProgress();
            Debug.Log($"[Instructions] {Current + 1}. {s.title}: {(success ? "SUCCESS" : "FAILED")} - {reason}");
            phase = Phase.Between;
            phaseUntil = Time.time + betweenSteps;
        }

        void Update()
        {
            if (!route || !simulator || phase == Phase.Idle || phase == Phase.Done) return;
            if (simulator.State != SessionState.Driving) return;
            if (!net) net = RoadNetwork.Instance;
            switch (phase)
            {
                case Phase.Intro:
                    if (introVoiceAt > 0 && Time.time >= introVoiceAt)
                    {
                        introVoiceAt = -1;
                        float len = Play(route.introVoiceId);
                        if (len > 1.5f && voice) { voice.time = .85f; len -= .85f; }
                        phaseUntil = Time.time + Mathf.Max(3f, len + .6f);
                    }
                    else if (introVoiceAt < 0 && Time.time >= phaseUntil) Activate(0);
                    break;
                case Phase.Between:
                    if (Time.time < phaseUntil || Speaking) break;
                    if (Current + 1 < route.steps.Length)
                    {
                        // A failed step may have left the car off the route: close by, the navigation re-routes to the
                        // next step; far away, the car is put back so the next step stays completable.
                        if (!OnRouteFor(route.steps[Current + 1]) && Vector3.Distance(Flat(net.Player.position), Flat(route.steps[Current + 1].resumePosition)) > 600f) Reposition(route.steps[Current + 1]);
                        Activate(Current + 1);
                    }
                    else Finish();
                    break;
                case Phase.Active:
                    Evaluate(route.steps[Current]);
                    if (phase == Phase.Active) GuardRoute(route.steps[Current]);
                    break;
            }
        }

        // ------------------------------------------------------------------ evaluation
        void Evaluate(InstructionStep s)
        {
            var P = net.Player;
            if (Time.time - stepStart > s.timeLimit) { Resolve(false, "time ran out for this instruction."); return; }
            switch (s.kind)
            {
                case InstructionKind.Turn:
                {
                    var node = net.data.nodes[s.node];
                    float d = Flat(P.position - node.position).magnitude;
                    if (d < node.junctionRadius) enteredJunction = true;
                    if (enteredJunction && d > node.junctionRadius + 3)
                    {
                        var loc = net.PlayerLocation;
                        bool away = Vector3.Dot(P.velocity, Flat(P.position - node.position)) > 0;
                        if (loc.valid && loc.segment == s.exitSegment && away) Resolve(true, s.successText);
                        else Resolve(false, s.failText);
                    }
                    break;
                }
                case InstructionKind.StopAtRedLight:
                {
                    var a = net.data.approaches[s.approach];
                    var co = CoordinatorFor(s.approach);
                    RoadNetwork.ApproachFrame(a, P.front, out float past, out _);
                    bool inLanes = net.PlayerInApproachLanes(a, 2f);
                    var st = co ? co.StateForApproach(s.approach) : SignalState.Green;
                    if (inLanes && past < 0 && past > -40 && st != SignalState.Green) sawRed = true;
                    if (inLanes && past < .5f && past > -30 && P.speedKmh < 1.5f && st == SignalState.Red) stoppedAtLine = true;   // same 30 m zone the signal accepts
                    if (inLanes && prevPast > -900 && prevPast < 0 && past >= 0)
                    {
                        if (st == SignalState.Red) Resolve(false, "the car crossed the stop line on red.");
                        else if (stoppedAtLine) Resolve(true, s.successText);
                        else if (!sawRed) Resolve(true, "the light was green; you proceeded safely.");
                        else Resolve(false, "the car did not stop completely at the red light.");
                    }
                    prevPast = inLanes ? past : -999;
                    break;
                }
                case InstructionKind.YieldAtCrossing:
                {
                    var c = net.data.crossings[s.crossing];
                    var pc = CrossingFor(s.crossing);
                    Vector3 rel = Flat(P.front - c.center);
                    float along = Vector3.Dot(rel, c.roadDir);
                    float lat = Vector3.Dot(rel, c.acrossDir);
                    bool onRoad = Mathf.Abs(lat) < c.halfLength + 2;
                    float toward = Vector3.Dot(P.velocity, -Mathf.Sign(along) * c.roadDir);
                    float gap = Mathf.Abs(along) - c.width * .5f;
                    // Controlled scenario: a pedestrian is visibly waiting at the kerb from ~90 m out, then steps onto the
                    // crossing while the car still has about 3.5 s (at least 30 m) to slow down and stop.
                    if (!crossingPrepared && onRoad && gap > 0 && gap < 90f && toward > .3f && pc)
                    {
                        crossingPrepared = true;
                        pc.ScriptPrepare(Mathf.Sign(lat));
                    }
                    if (crossingPrepared && !crossingArmed && onRoad && gap > 0 && gap < Mathf.Max(30f, P.speedMs * 3.5f) && pc)
                    {
                        crossingArmed = true;
                        pc.ScriptGo();
                        stepOutTime = Time.time; ReactionTime = -1;
                        // (no popup: the instruction voice and the navigation card already announce the crossing)
                    }
                    // Reaction time: from the pedestrian stepping out to the first firm brake (GITEXVR-style measure).
                    if (crossingArmed && ReactionTime < 0 && simulator && simulator.Car && simulator.Car.brake > .2f && Time.time - stepOutTime > .05f)
                        ReactionTime = Mathf.Max(.15f, Time.time - stepOutTime);
                    foreach (var v in stepViolations)
                        if (v.category == ViolationCategory.FailToYield || v.category == ViolationCategory.PedestrianContact) { Resolve(false, "you did not give way to the pedestrian." + ReactionNote()); return; }
                    if (crossingArmed && onRoad && gap > 6 && Vector3.Dot(Flat(P.front - c.center), Flat(P.forward)) > 0) crossingPassed = true;
                    if (crossingPassed) Resolve(true, s.successText + ReactionNote());
                    break;
                }
                case InstructionKind.StopSignTurn:
                {
                    var a = net.data.approaches[s.approach];
                    RoadNetwork.ApproachFrame(a, P.front, out float past, out _);
                    if (net.PlayerInApproachLanes(a, 2f) && past < .6f && past > -14 && P.speedKmh <= 1.0f) stoppedAtLine = true;
                    foreach (var v in stepViolations)
                        if (v.category == ViolationCategory.StopSign) { Resolve(false, "you did not come to a complete stop at the stop sign."); return; }
                    var node = net.data.nodes[s.node];
                    float d = Flat(P.position - node.position).magnitude;
                    if (d < node.junctionRadius) enteredJunction = true;
                    if (enteredJunction && d > node.junctionRadius + 3)
                    {
                        var loc = net.PlayerLocation;
                        bool away = Vector3.Dot(P.velocity, Flat(P.position - node.position)) > 0;
                        if (!stoppedAtLine) Resolve(false, "you did not stop at the stop sign.");
                        else if (loc.valid && loc.segment == s.exitSegment && away) Resolve(true, s.successText);
                        else Resolve(false, s.failText);
                    }
                    break;
                }
                case InstructionKind.ReachDestination:
                {
                    Vector3 toDest = Flat(s.destination - P.position);
                    if (toDest.magnitude < s.destinationRadius && P.speedKmh < 1.0f) { Resolve(true, s.successText); break; }
                    // Passed it: the destination is well behind the car.
                    if (toDest.magnitude > s.destinationRadius + 25 && Vector3.Dot(toDest, P.forward) < 0 && TargetDistance(s) > 20)
                        Resolve(false, s.failText);
                    break;
                }
            }
        }

        // Off the route: re-route (the navigation card shows the way back) instead of teleporting. Only if the
        // driver is still lost after offRouteFallbackSeconds, or far away, is the car put back on the route.
        void GuardRoute(InstructionStep s)
        {
            if (OnRouteFor(s))
            {
                offRouteTime = 0;
                if (Rerouting) { Rerouting = false; if (VRHud.Instance) VRHud.Instance.ShowInfo("Back on route", 2.5f); }
                return;
            }
            offRouteTime += Time.deltaTime;
            if (offRouteTime < offRouteSeconds) return;
            if (s.kind == InstructionKind.Turn || s.kind == InstructionKind.StopSignTurn)
            {
                // Took a different exit: this is the instruction's own failure condition.
                if (enteredJunction) { offRouteTime = 0; Resolve(false, s.failText); return; }
            }
            if (!Rerouting) Rerouting = true;                // the navigation card shows "Re-routing" and the way back
            float back = NavigationGuide.Current().distance;
            if (offRouteTime > offRouteSeconds + offRouteFallbackSeconds || back > 900f)
            {
                offRouteTime = 0; Rerouting = false;
                Reposition(s);
            }
        }

        public bool Rerouting { get; private set; }
        public float offRouteFallbackSeconds = 45f;

        bool OnRouteFor(InstructionStep s)
        {
            var loc = net.PlayerLocation;
            if (!loc.valid) return false;
            if (loc.inJunction) return true;
            if (s.routeSegments == null || s.routeSegments.Length == 0) return true;
            foreach (int seg in s.routeSegments) if (seg == loc.segment) return true;
            return false;
        }

        void Reposition(InstructionStep s)
        {
            Repositions++;
            ScreenFade.Blink(simulator ? simulator.head : null);
            stepStart = Time.time; offRouteTime = 0;                  // a fresh time limit after being put back
            if (simulator && simulator.Car) simulator.Car.ResetTo(s.resumePosition, Quaternion.LookRotation(Flat(s.resumeForward).normalized, Vector3.up));
            if (simulator && simulator.Car) simulator.Car.handbrake = false;
            if (VRHud.Instance) VRHud.Instance.ShowWarning("Car moved back to the route", HudTone.Low, 3.5f);
            prevPast = -999; enteredJunction = false;
        }

        float TargetDistance(InstructionStep s)
        {
            if (!net) return 0;
            Vector3 t = s.kind == InstructionKind.ReachDestination ? s.destination
                : s.kind == InstructionKind.YieldAtCrossing ? net.data.crossings[s.crossing].center
                : s.node >= 0 ? net.data.nodes[s.node].position
                : s.approach >= 0 ? net.data.approaches[s.approach].stopPoint : net.Player.position;
            return Flat(t - net.Player.position).magnitude;
        }

        void Finish()
        {
            phase = Phase.Done; Finished = true; Current = -1;
            int ok = 0, failed = 0;
            foreach (var r in Results) { if (r == InstructionResult.Successful) ok++; else failed++; }
            bool passed = ok >= route.passThreshold;
            PushProgress();
            Play(passed ? "results_pass" : "results_fail");
            if (simulator) simulator.FinishSession(Summary(ok, failed, passed), passed);
        }

        public string Summary(int ok, int failed, bool passed)
        {
            var sb = new StringBuilder();
            sb.Append($"<b>{ok} of {route.steps.Length}</b> instructions successful  ·  {failed} failed  ·  pass mark {route.passThreshold}\n\n");
            for (int i = 0; i < route.steps.Length; i++)
            {
                bool good = Results[i] == InstructionResult.Successful;
                sb.Append(good ? "<color=#4DD685>✔</color>  " : "<color=#FF5C4F>✘</color>  ");
                sb.Append($"<b>{i + 1}. {route.steps[i].title}</b>  <color=#B3BFD1>{Reasons[i]}</color>\n");
            }
            sb.Append("\n");
            sb.Append(passed ? "Well done: safe, controlled driving." : "Review the failed instructions and try again.");
            string rules = DrivingSimulator.ReportProvider != null ? DrivingSimulator.ReportProvider() : "";
            if (!string.IsNullOrEmpty(rules)) sb.Append("\n<size=80%><color=#B3BFD1>" + rules.Replace("\n", "  ") + "</color></size>");
            return sb.ToString();
        }

        void PushProgress()
        {
            if (!VRHud.Instance || !route) return;
            var states = new int[route.steps.Length];
            for (int i = 0; i < states.Length; i++) states[i] = Results[i] == InstructionResult.Successful ? 1 : Results[i] == InstructionResult.Failed ? 2 : 0;
            int cur = phase == Phase.Done || Finished ? -1 : Mathf.Max(0, Current);
            string obj = cur >= 0 && Current >= 0 ? route.steps[Current].prompt : "";
            VRHud.Instance.SetProgress(cur, route.steps.Length, obj, states);
        }

        void ShowMarker(bool on, Vector3 at = default)
        {
            if (!destinationMarker) return;
            destinationMarker.SetActive(on);
            if (on) destinationMarker.transform.position = new Vector3(at.x, destinationMarker.transform.position.y, at.z);
        }

        // ------------------------------------------------------------------ lookups
        readonly Dictionary<int, IntersectionSignalCoordinator> coordCache = new Dictionary<int, IntersectionSignalCoordinator>();
        IntersectionSignalCoordinator CoordinatorFor(int approach)
        {
            if (coordCache.TryGetValue(approach, out var c) && c) return c;
            foreach (var co in FindObjectsByType<IntersectionSignalCoordinator>(FindObjectsSortMode.None))
                foreach (int a in co.approaches) if (a == approach) { coordCache[approach] = co; return co; }
            return null;
        }

        PedestrianCrossingController CrossingFor(int crossing)
        {
            foreach (var pc in FindObjectsByType<PedestrianCrossingController>(FindObjectsSortMode.None)) if (pc.crossing == crossing) return pc;
            return null;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }

        // ---- self-test hooks
        public void TestResolve(bool success) { if (phase == Phase.Active) Resolve(success, success ? "test pass" : "test fail"); }
        public void TestSkipWaits() { phaseUntil = 0; if (introVoiceAt > 0) introVoiceAt = Time.time; if (voice) voice.Stop(); }
        float introVoiceAt = -1;
        public string PhaseName => phase.ToString();
    }
}

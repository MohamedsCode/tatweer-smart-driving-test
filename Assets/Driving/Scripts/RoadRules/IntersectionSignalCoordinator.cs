using UnityEngine;

namespace Tatweer.RoadRules
{
    public enum SignalState { Green, Amber, Red }
    public enum PedSignalState { DontWalk, Walk, FlashingDontWalk }

    // Coordinates one signalised junction (split phasing: one approach at a time, so conflicting movements never
    // share a green) or one mid-block pedestrian signal, and judges the player at its stop lines.
    //
    // PLAYER-AWARE TIMING (gameplay convenience, not real Abu Dhabi timing):
    //  * When the player is approaching or waiting on red, a request is LATCHED for that approach (it is not
    //    re-armed by creeping inside the zone; it clears only when served or when the player leaves the approach).
    //  * A latched request ends any conflicting green immediately (no minimum green), runs amber + all-red with
    //    playerAmber + playerAllRed (<= 5 s total), then serves the player's approach next.
    //  * Under normal conditions the player therefore never waits more than 5 s after stopping at the line.
    //    Exception (safety): a pedestrian phase already in progress is never cut while someone is on the crossing;
    //    new pedestrian phases are not started while the player is approaching.
    //  * Instruction "stop at the red light": ScriptRedForPlayer keeps the player's approach red until the car has
    //    stopped, then the same <= 5 s sequence gives the green.
    public class IntersectionSignalCoordinator : MonoBehaviour
    {
        public bool midblock;
        public int node = -1;
        public int[] approaches;               // indices into RoadNetworkData.approaches
        public int[] crossings;                // pedestrian crossings controlled by this signal
        public TrafficLightController[] heads;
        public PedestrianSignalController[] pedHeads;
        public bool skipEmptyPhases = true;
        public float crossingLength = 20f;
        [Header("Player-aware timing (gameplay)")]
        public float playerAmber = 3.5f;
        public float playerAllRed = 1.0f;
        public float maxPlayerWait = 5f;
        public float requestEta = 6f;          // latch when the player is this many seconds (or 35 m) from the line

        enum Stage { Green, Amber, AllRed, PedWalk, PedClear }
        Stage stage;
        int served;                            // approach index served in split phasing
        float timer, stageLength;
        bool pedDemand, pedJustServed;
        RoadNetwork net;
        RoadRulesConfig cfg;

        // Player tracking (per local approach).
        float[] prevPast;
        bool[] couldStopAtAmber, warnedAhead, warnedRed, warnedWait, heldAtRed;
        int playerRequest = -1;                // local approach with a latched player request
        bool playerChange;                     // current amber/all-red was started for the player
        float playerStoppedAt = -1;            // time the player came to a stop on red (for the wait guarantee)
        int scriptedRed = -1;                  // local approach held red until the player stops (instruction)
        bool scriptedStopped;
        int testHoldApproach = -1; SignalState testHoldState;

        public bool PedestrianRequested => pedDemand;
        public float PlayerWaitSeconds => playerStoppedAt >= 0 ? Time.time - playerStoppedAt : 0;
        public int PlayerRequestApproach => playerRequest >= 0 ? approaches[playerRequest] : -1;

        void Start()
        {
            net = RoadNetwork.Instance;
            cfg = net ? net.config : ScriptableObject.CreateInstance<RoadRulesConfig>();
            int n = approaches.Length;
            prevPast = new float[n]; couldStopAtAmber = new bool[n]; warnedAhead = new bool[n]; warnedRed = new bool[n]; warnedWait = new bool[n]; heldAtRed = new bool[n];
            ResetState();
            DrivingSimulator.RestartListeners += ResetState;
        }

        void OnDestroy() { DrivingSimulator.RestartListeners -= ResetState; }

        // Clean state for a new session: stagger, no latched requests, no scripted holds.
        public void ResetState()
        {
            if (prevPast == null) return;
            for (int i = 0; i < prevPast.Length; i++) { prevPast[i] = -999; couldStopAtAmber[i] = warnedAhead[i] = warnedRed[i] = warnedWait[i] = heldAtRed[i] = false; }
            playerRequest = -1; playerChange = false; playerStoppedAt = -1; scriptedRed = -1; scriptedStopped = false;
            pedDemand = false; pedJustServed = false;
            served = midblock ? 0 : Mathf.Abs(GetInstanceID()) % Mathf.Max(1, approaches.Length);
            Enter(Stage.Green);
            Push();
        }

        float AmberFor(int i)
        {
            float lim = net ? net.data.approaches[approaches[i]].speedLimitKmh : 50;
            return lim >= 60 ? cfg.amberAt60 : lim >= 50 ? cfg.amberAt50 : cfg.amberAt40;
        }

        float MaxAmber() { float m = 0; for (int i = 0; i < approaches.Length; i++) m = Mathf.Max(m, AmberFor(i)); return m; }

        // Player position relative to an approach: in its lanes, heading to the line, and how far.
        bool PlayerOn(int i, out float past, out float eta)
        {
            past = -999; eta = 999;
            if (!net) return false;
            var a = net.data.approaches[approaches[i]];
            RoadNetwork.ApproachFrame(a, net.Player.front, out past, out _);
            if (!net.PlayerInApproachLanes(a, 2f) || past > 2 || past < -cfg.approachDetectRange) return false;
            float v = Mathf.Max(0, Vector3.Dot(net.Player.velocity, a.travelDir));
            eta = -past / Mathf.Max(v, 2.5f);
            return true;
        }

        float[] vehicleDemandUntil;
        // AI traffic waiting at a stop line asks to be served (normal actuated timing; no player-style priority).
        public void RegisterVehicleDemand(int dataApproach)
        {
            if (vehicleDemandUntil == null) vehicleDemandUntil = new float[approaches.Length];
            for (int i = 0; i < approaches.Length; i++) if (approaches[i] == dataApproach) vehicleDemandUntil[i] = Time.time + 1.5f;
        }
        bool Demand(int i) => PlayerOn(i, out _, out _) || (vehicleDemandUntil != null && vehicleDemandUntil[i] > Time.time);

        void Enter(Stage s)
        {
            stage = s; timer = 0;
            switch (s)
            {
                case Stage.Green: stageLength = midblock ? cfg.midblockMinVehicleGreen : (Demand(served) ? cfg.maxGreenWithDemand : cfg.minGreen); playerChange = false; break;
                case Stage.Amber: stageLength = playerChange ? Mathf.Min(playerAmber, midblock ? MaxAmber() : AmberFor(served)) : (midblock ? MaxAmber() : AmberFor(served)); OnAmberStart(); break;
                case Stage.AllRed: stageLength = playerChange ? playerAllRed : cfg.allRed; break;
                case Stage.PedWalk: stageLength = cfg.pedestrianWalk; break;
                case Stage.PedClear: stageLength = crossingLength / Mathf.Max(.5f, cfg.pedestrianWalkingSpeed); break;
            }
        }

        public void RequestPedestrian() { if (!PlayerApproaching()) pedDemand = true; }

        // Pedestrian phases are not started while the player is on an approach to this signal.
        bool PlayerApproaching() { for (int i = 0; i < approaches.Length; i++) if (Demand(i)) return true; return false; }

        public SignalState StateForLocal(int i)
        {
            if (testHoldApproach >= 0) return i == testHoldApproach ? testHoldState : SignalState.Red;
            if (midblock) return stage == Stage.Green ? SignalState.Green : stage == Stage.Amber ? SignalState.Amber : SignalState.Red;
            if (i != served) return SignalState.Red;
            return stage == Stage.Green ? SignalState.Green : stage == Stage.Amber ? SignalState.Amber : SignalState.Red;
        }

        public SignalState StateForApproach(int dataIndex)
        {
            for (int i = 0; i < approaches.Length; i++) if (approaches[i] == dataIndex) return StateForLocal(i);
            return SignalState.Green;
        }

        public PedSignalState PedState => testHoldApproach >= 0 ? PedSignalState.DontWalk :
            stage == Stage.PedWalk ? PedSignalState.Walk : stage == Stage.PedClear ? PedSignalState.FlashingDontWalk : PedSignalState.DontWalk;

        public float PedWalkRemaining => stage == Stage.PedWalk ? stageLength - timer + 0f : 0f;

        // ---- instruction hooks
        public void ScriptRedForPlayer(int dataApproach)
        {
            scriptedRed = LocalIndex(dataApproach); scriptedStopped = false;
            // If the player's approach is green now (and the player is still far away), end it safely.
            if (!midblock && served == scriptedRed && stage == Stage.Green)
            {
                PlayerOn(scriptedRed, out float past, out _);
                if (past < -70 || past < -900) { playerChange = false; Enter(Stage.Amber); }
            }
        }
        public void ClearScriptedRed() { scriptedRed = -1; scriptedStopped = false; }

        // Test hooks used by the editor self-test only.
        public void TestHold(int localApproach, SignalState s) { testHoldApproach = localApproach; testHoldState = s; if (s == SignalState.Amber) { served = localApproach; OnAmberStart(); } Push(); }
        public void TestRelease() { testHoldApproach = -1; Push(); }

        void Update()
        {
            if (testHoldApproach < 0)
            {
                UpdatePlayerRequest();
                timer += Time.deltaTime;
                if (stage == Stage.Green && !midblock && skipEmptyPhases && timer >= cfg.minGreen && !Demand(served) && AnyOtherDemand()) timer = stageLength;
                // Player priority: end a conflicting green right away.
                if (playerRequest >= 0 && stage == Stage.Green && (midblock || served != playerRequest)) { playerChange = true; Enter(Stage.Amber); }
                // Pedestrian walk with the player waiting: stop calling new walkers (clearance still runs in full).
                float waited = playerStoppedAt >= 0 ? Time.time - playerStoppedAt : -1f;
                // A pedestrian phase never holds a waiting player: the WALK ends at once (no new walkers) and the
                // clearance is cut so all-red + green arrive within maxPlayerWait. Pedestrians still on the road
                // hurry across, and the driver must still give way to them (yield rules stay active).
                if (playerRequest >= 0 && stage == Stage.PedWalk && (timer > 1f || waited >= 0)) { playerChange = true; timer = stageLength; }
                if (stage == Stage.PedClear)
                {
                    if (timer > 3f && !AnyoneOnCrossing()) timer = stageLength;                   // dynamic clearance
                    if (playerRequest >= 0 && waited >= maxPlayerWait - playerAllRed - .25f) { playerChange = true; timer = stageLength; }
                }
                if (timer >= stageLength) Advance();
                // Absolute cap (gameplay rule): the waiting player's light is never red for more than maxPlayerWait.
                if (waited >= maxPlayerWait - .2f && playerRequest >= 0 && StateForLocal(playerRequest) == SignalState.Red)
                {
                    Debug.Log($"[Signals] {name}: 5 s cap reached at stage {stage}; serving the waiting player now.");
                    served = playerRequest; playerChange = false; pedDemand = false; Enter(Stage.Green);
                }
            }
            Push();
            MonitorPlayer();
        }

        void UpdatePlayerRequest()
        {
            if (!net || !net.Player.running) { playerRequest = -1; playerStoppedAt = -1; return; }
            int on = -1; float past = -999, eta = 999;
            for (int i = 0; i < approaches.Length; i++) if (PlayerOn(i, out past, out eta)) { on = i; break; }
            if (on < 0) { playerRequest = -1; playerStoppedAt = -1; if (scriptedRed >= 0) scriptedStopped = false; return; }
            bool red = StateForLocal(on) != SignalState.Green;
            bool stopped = net.Player.speedKmh < 1.5f && past > -30;
            if (scriptedRed == on && !scriptedStopped)
            {
                // Instruction: hold red until the car has come to a complete stop at the line.
                if (stopped && red) { scriptedStopped = true; playerRequest = on; playerStoppedAt = Time.time; }
                return;
            }
            if (red && playerRequest != on && (eta < requestEta || -past < 35f)) playerRequest = on;   // latch
            if (playerRequest == on && stopped && playerStoppedAt < 0) playerStoppedAt = Time.time;
            if (!red) { playerRequest = -1; playerStoppedAt = -1; }
        }

        bool AnyoneOnCrossing()
        {
            if (crossings == null || crossings.Length == 0) return false;
            foreach (var pc in PedestrianCrossingController.All)
                if (pc && pc.signal == this && pc.TestCrossingCount() > 0) return true;
            return false;
        }

        bool AnyOtherDemand()
        {
            if (pedDemand) return true;
            for (int i = 0; i < approaches.Length; i++) if (i != served && Demand(i)) return true;
            return false;
        }

        void Advance()
        {
            switch (stage)
            {
                case Stage.Green:
                    if (midblock && !pedDemand) { timer = 0; stageLength = 1f; return; } // rest on green until a pedestrian calls
                    if (scriptedRed >= 0 && !scriptedStopped && served != scriptedRed) { timer = 0; stageLength = 1f; return; } // keep the other approach green while the player approaches the scripted red
                    Enter(Stage.Amber); break;
                case Stage.Amber: Enter(Stage.AllRed); break;
                case Stage.AllRed:
                    if (midblock)
                    {
                        if (pedDemand && playerRequest < 0 && !PlayerApproaching()) { pedDemand = false; Enter(Stage.PedWalk); }
                        else Enter(Stage.Green);
                        break;
                    }
                    if (playerRequest >= 0 && (scriptedRed != playerRequest || scriptedStopped)) { served = playerRequest; pedJustServed = false; Enter(Stage.Green); break; }
                    // Next approach in rotation; optionally skip approaches without demand while someone waits elsewhere.
                    int next = served;
                    bool wrapped = false;
                    for (int step = 0; step < approaches.Length; step++)
                    {
                        next = (next + 1) % approaches.Length;
                        if (next == 0) wrapped = true;
                        if (scriptedRed == next && !scriptedStopped) continue;
                        if (wrapped && pedDemand && !pedJustServed) break;
                        if (!skipEmptyPhases || Demand(next) || !AnyOtherDemandExcept(next)) break;
                    }
                    if (scriptedRed == next && !scriptedStopped) next = (next + 1) % approaches.Length;
                    if (wrapped && pedDemand && !pedJustServed && !PlayerApproaching()) { pedDemand = false; Enter(Stage.PedWalk); }
                    else { served = next; pedJustServed = false; Enter(Stage.Green); }
                    break;
                case Stage.PedWalk: Enter(Stage.PedClear); break;
                case Stage.PedClear:
                    // After the pedestrian phase the vehicle rotation restarts at the first approach.
                    served = midblock ? 0 : approaches.Length - 1;
                    pedJustServed = true;
                    Enter(Stage.AllRed);
                    break;
            }
        }

        bool AnyOtherDemandExcept(int k)
        {
            if (pedDemand) return true;
            for (int i = 0; i < approaches.Length; i++) if (i != k && Demand(i)) return true;
            return false;
        }

        void Push()
        {
            if (heads != null) foreach (var h in heads) if (h) h.Show(StateForLocal(LocalIndex(h.approach)));
            bool flash = Time.time % 1f < .5f;
            if (pedHeads != null) foreach (var p in pedHeads) if (p) p.Show(PedState, flash);
        }

        int LocalIndex(int dataIndex) { for (int i = 0; i < approaches.Length; i++) if (approaches[i] == dataIndex) return i; return 0; }

        void OnAmberStart()
        {
            if (!net) return;
            for (int i = 0; i < approaches.Length; i++)
            {
                if (!midblock && i != served && testHoldApproach < 0) continue;
                var a = net.data.approaches[approaches[i]];
                RoadNetwork.ApproachFrame(a, net.Player.front, out float past, out _);
                float v = Mathf.Max(0, Vector3.Dot(net.Player.velocity, a.travelDir));
                float need = v * cfg.reactionTime + v * v / (2 * cfg.comfortableDecel);
                couldStopAtAmber[i] = past < 0 && -past > need && net.PlayerInApproachLanes(a);
            }
        }

        void MonitorPlayer()
        {
            if (!net || !net.Player.running || net.Player.paused) return;
            var vm = DrivingViolationManager.Instance; var ins = InstructorWarningManager.Instance;
            for (int i = 0; i < approaches.Length; i++)
            {
                var a = net.data.approaches[approaches[i]];
                RoadNetwork.ApproachFrame(a, net.Player.front, out float past, out float lat);
                bool inLanes = lat > -1.2f && lat < a.carriageWidth + 1.2f && Vector3.Dot(net.Player.forward, a.travelDir) > 0.5f;
                if (!inLanes || past < -cfg.approachDetectRange - 20) { warnedAhead[i] = warnedRed[i] = warnedWait[i] = heldAtRed[i] = false; prevPast[i] = inLanes ? past : -999; continue; }
                var st = StateForLocal(i);
                float v = Mathf.Max(0, Vector3.Dot(net.Player.velocity, a.travelDir));

                if (past < 0)
                {
                    if (!warnedAhead[i] && past > -75 && st != SignalState.Green && ins) { warnedAhead[i] = ins.Warn("tl_ahead", "Traffic light ahead", WarningPriority.Low, 15); }
                    if (!warnedRed[i] && st == SignalState.Red && past > -40 && v > 3 && v * v / (2 * -past) > 2.4f && ins) { warnedRed[i] = ins.Warn("tl_red_stop", "Red light. Stop", WarningPriority.High, 10); }
                    if (!warnedWait[i] && st == SignalState.Red && past > -12 && v < .3f && ins) { warnedWait[i] = ins.Warn("tl_wait_green", "Wait for green", WarningPriority.Low, 30); }
                    // held (stopped or slowing) at a red / amber close to the line -> "Go" the moment it turns green
                    if (st != SignalState.Green && past > -40 && v < 6f) heldAtRed[i] = true;
                    else if (st == SignalState.Green && heldAtRed[i])
                    {
                        heldAtRed[i] = false;
                        if (v < 6f && ins) ins.Warn("tl_green_go", "Green light. Go", WarningPriority.Low, 4);
                    }
                }

                // Stop-line crossing by the vehicle front, travelling with the approach.
                if (prevPast[i] > -900 && prevPast[i] < 0 && past >= 0 && v > .5f)
                {
                    if (st == SignalState.Red)
                    {
                        vm?.Record(ViolationCategory.RedLight, Severity.Serious, cfg.redLight, $"Crossed the stop line on red ({(midblock ? "pedestrian signal" : "junction " + node)}) at {v * 3.6f:0} km/h");
                        ins?.Warn("tl_red_violation", "You ran a red light", WarningPriority.High, 3);
                    }
                    else if (st == SignalState.Amber && couldStopAtAmber[i])
                    {
                        vm?.Record(ViolationCategory.AmberCouldStop, Severity.Minor, cfg.amberCouldStop, $"Entered on amber with room to stop at {v * 3.6f:0} km/h");
                        ins?.Warn("tl_amber", "You ran an amber light", WarningPriority.Medium, 10);
                    }
                    couldStopAtAmber[i] = false;
                }
                prevPast[i] = past;
            }
        }
    }
}

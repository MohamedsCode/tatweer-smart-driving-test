using UnityEngine;

namespace DesertDrive.RoadRules
{
    public enum SignalState { Green, Amber, Red }
    public enum PedSignalState { DontWalk, Walk, FlashingDontWalk }

    // Coordinates one signalised junction (split phasing: one approach at a time, so conflicting movements
    // never share a green) or one mid-block pedestrian signal. Also judges the player at its stop lines.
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

        enum Stage { Green, Amber, AllRed, PedWalk, PedClear }
        Stage stage;
        int served;                            // approach index served in split phasing
        float timer, stageLength;
        bool pedDemand, pedJustServed;
        RoadNetwork net;
        RoadRulesConfig cfg;

        // Per-approach player tracking.
        float[] prevPast;
        bool[] couldStopAtAmber, warnedAhead, warnedRed, warnedWait;
        int testHoldApproach = -1; SignalState testHoldState;

        public bool PedestrianRequested => pedDemand;

        void Start()
        {
            net = RoadNetwork.Instance;
            cfg = net ? net.config : ScriptableObject.CreateInstance<RoadRulesConfig>();
            int n = approaches.Length;
            prevPast = new float[n]; couldStopAtAmber = new bool[n]; warnedAhead = new bool[n]; warnedRed = new bool[n]; warnedWait = new bool[n];
            for (int i = 0; i < n; i++) prevPast[i] = -999;
            // Stagger junction start phases so neighbouring junctions are not in lock-step.
            served = midblock ? 0 : Mathf.Abs(GetInstanceID()) % Mathf.Max(1, n);
            Enter(Stage.Green);
            Push();
        }

        float AmberFor(int i)
        {
            float lim = net ? net.data.approaches[approaches[i]].speedLimitKmh : 50;
            return lim >= 60 ? cfg.amberAt60 : lim >= 50 ? cfg.amberAt50 : cfg.amberAt40;
        }

        float MaxAmber() { float m = 0; for (int i = 0; i < approaches.Length; i++) m = Mathf.Max(m, AmberFor(i)); return m; }

        bool Demand(int i)
        {
            if (!net) return false;
            var a = net.data.approaches[approaches[i]];
            RoadNetwork.ApproachFrame(a, net.Player.front, out float past, out _);
            return past < 2 && past > -cfg.approachDetectRange && net.PlayerInApproachLanes(a, 2f);
        }

        void Enter(Stage s)
        {
            stage = s; timer = 0;
            switch (s)
            {
                case Stage.Green: stageLength = midblock ? cfg.midblockMinVehicleGreen : (Demand(served) ? cfg.maxGreenWithDemand : cfg.minGreen); break;
                case Stage.Amber: stageLength = midblock ? MaxAmber() : AmberFor(served); OnAmberStart(); break;
                case Stage.AllRed: stageLength = cfg.allRed; break;
                case Stage.PedWalk: stageLength = cfg.pedestrianWalk; break;
                case Stage.PedClear: stageLength = crossingLength / Mathf.Max(.5f, cfg.pedestrianWalkingSpeed); break;
            }
        }

        public void RequestPedestrian() { pedDemand = true; }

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

        // Test hook used by the editor self-test only.
        public void TestHold(int localApproach, SignalState s) { testHoldApproach = localApproach; testHoldState = s; if (s == SignalState.Amber) { served = localApproach; OnAmberStart(); } Push(); }
        public void TestRelease() { testHoldApproach = -1; Push(); }

        void Update()
        {
            if (testHoldApproach < 0)
            {
                timer += Time.deltaTime;
                if (stage == Stage.Green && !midblock && skipEmptyPhases && timer >= cfg.minGreen && !Demand(served) && AnyOtherDemand()) timer = stageLength;
                if (timer >= stageLength) Advance();
            }
            Push();
            MonitorPlayer();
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
                    Enter(Stage.Amber); break;
                case Stage.Amber: Enter(Stage.AllRed); break;
                case Stage.AllRed:
                    if (midblock) { if (pedDemand) { pedDemand = false; Enter(Stage.PedWalk); } else Enter(Stage.Green); break; }
                    // Next approach in rotation; optionally skip approaches without demand while someone waits elsewhere.
                    int next = served;
                    bool wrapped = false;
                    for (int step = 0; step < approaches.Length; step++)
                    {
                        next = (next + 1) % approaches.Length;
                        if (next == 0) wrapped = true;
                        if (wrapped && pedDemand && !pedJustServed) break;
                        if (!skipEmptyPhases || Demand(next) || !AnyOtherDemandExcept(next)) break;
                    }
                    if (wrapped && pedDemand && !pedJustServed) { pedDemand = false; Enter(Stage.PedWalk); }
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
                if (!inLanes || past < -cfg.approachDetectRange - 20) { if (past < -cfg.approachDetectRange - 20 || !inLanes) { warnedAhead[i] = warnedRed[i] = warnedWait[i] = false; } prevPast[i] = inLanes ? past : -999; continue; }
                var st = StateForLocal(i);
                float v = Mathf.Max(0, Vector3.Dot(net.Player.velocity, a.travelDir));

                if (past < 0)
                {
                    if (!warnedAhead[i] && past > -75 && st != SignalState.Green && ins) { warnedAhead[i] = ins.Warn("tl_ahead", "Traffic light ahead. Prepare to stop.", WarningPriority.Low, 15); }
                    if (!warnedRed[i] && st == SignalState.Red && past > -40 && v > 3 && v * v / (2 * -past) > 2.4f && ins) { warnedRed[i] = ins.Warn("tl_red_stop", "The light is red. Stop before the line.", WarningPriority.High, 10); }
                    if (!warnedWait[i] && st == SignalState.Red && past > -12 && v < .3f && ins) { warnedWait[i] = ins.Warn("tl_wait_green", "Wait for the green signal.", WarningPriority.Low, 30); }
                }

                // Stop-line crossing by the vehicle front, travelling with the approach.
                if (prevPast[i] > -900 && prevPast[i] < 0 && past >= 0 && v > .5f)
                {
                    if (st == SignalState.Red)
                    {
                        vm?.Record(ViolationCategory.RedLight, Severity.Serious, cfg.redLight, $"Crossed the stop line on red ({(midblock ? "pedestrian signal" : "junction " + node)}) at {v * 3.6f:0} km/h");
                        ins?.Warn("tl_red_violation", "You crossed a red light.", WarningPriority.High, 3);
                    }
                    else if (st == SignalState.Amber && couldStopAtAmber[i])
                    {
                        vm?.Record(ViolationCategory.AmberCouldStop, Severity.Minor, cfg.amberCouldStop, $"Entered on amber with room to stop at {v * 3.6f:0} km/h");
                        ins?.Warn("tl_amber", "The light was amber, and you could have stopped safely.", WarningPriority.Medium, 10);
                    }
                    couldStopAtAmber[i] = false;
                }
                prevPast[i] = past;
            }
        }
    }
}

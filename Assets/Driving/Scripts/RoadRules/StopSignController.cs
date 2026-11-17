using UnityEngine;

namespace DesertDrive.RoadRules
{
    // One stop-controlled approach. The driver must come to a complete stop (within a small physics
    // noise tolerance) before the stop line. One assessment per pass; no arbitrary waiting time.
    public class StopSignController : MonoBehaviour
    {
        public int approach;              // index into RoadNetworkData.approaches
        RoadNetwork net; RoadRulesConfig cfg;
        float prevPast = -999, minSpeedKmh = 999;
        bool inPass, stopped, warnedAhead, warnedStop, saidGood, judged;

        void Start() { net = RoadNetwork.Instance; cfg = net ? net.config : null; }

        void Update()
        {
            if (!net || cfg == null || !net.Player.running || net.Player.paused) return;
            var a = net.data.approaches[approach];
            RoadNetwork.ApproachFrame(a, net.Player.front, out float past, out float lat);
            bool inLanes = lat > -1.2f && lat < a.carriageWidth + 1.2f && Vector3.Dot(net.Player.forward, a.travelDir) > 0.5f;
            if (!inLanes || past < -90 || past > 25) { ResetPass(); prevPast = inLanes ? past : -999; return; }
            // A fresh approach (e.g. reversing back or re-entering the approach) starts a new assessment.
            if (prevPast > -900 && past < prevPast - 8) ResetPass();
            inPass = true;
            float kmh = Mathf.Max(0, Vector3.Dot(net.Player.velocity, a.travelDir)) * 3.6f;
            var ins = InstructorWarningManager.Instance;

            if (past < 0)
            {
                if (!warnedAhead && past > -70 && ins) warnedAhead = ins.Warn("stop_ahead", "Stop sign ahead.", WarningPriority.Low, 12);
                if (past > -cfg.stopZoneLength)
                {
                    minSpeedKmh = Mathf.Min(minSpeedKmh, kmh);
                    if (kmh <= cfg.stopSpeedToleranceKmh) stopped = true;
                    if (!stopped && !warnedStop && past > -9 && kmh > 6 && ins) warnedStop = ins.Warn("stop_complete", "Please come to a complete stop.", WarningPriority.Medium, 8);
                    if (stopped && !saidGood && ins) saidGood = ins.Warn("stop_good", "Good. You can continue when safe.", WarningPriority.Low, 6);
                }
            }

            if (!judged && prevPast > -900 && prevPast < 0 && past >= 0)
            {
                judged = true;
                if (!stopped)
                {
                    bool rolling = minSpeedKmh <= cfg.rollingStopBelowKmh;
                    DrivingViolationManager.Instance?.Record(ViolationCategory.StopSign, rolling ? Severity.Moderate : Severity.Serious,
                        rolling ? cfg.stopRolling : cfg.stopIgnored,
                        rolling ? $"Rolled through the stop line (slowest {minSpeedKmh:0} km/h)" : $"Ignored the stop sign at {kmh:0} km/h");
                    ins?.Warn("stop_violation", "You did not stop at the stop sign.", WarningPriority.High, 4);
                }
            }
            prevPast = past;
        }

        void ResetPass()
        {
            if (!inPass) return;
            inPass = stopped = warnedAhead = warnedStop = saidGood = judged = false;
            minSpeedKmh = 999;
        }
    }
}

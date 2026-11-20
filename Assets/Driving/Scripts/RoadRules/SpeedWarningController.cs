using UnityEngine;

namespace Tatweer.RoadRules
{
    // Two-level overspeed feedback against the posted limit of the road segment the vehicle occupies.
    // The debounce only filters measurement noise; it is not a tolerance above the limit.
    public class SpeedWarningController : MonoBehaviour
    {
        public PatrolDashboard dashboard;
        RoadNetwork net; RoadRulesConfig cfg;
        float overTime, underTime, episodeStart, maxExcess;
        int level;       // 0 legal, 1 amber warning, 2 persistent (red, recorded)
        float lastVoice = -999;
        int episodeLimit;

        public int Level => level;

        void Start()
        {
            net = RoadNetwork.Instance; cfg = net ? net.config : null;
            if (!dashboard) dashboard = FindFirstObjectByType<PatrolDashboard>();
            DrivingSimulator.RestartListeners += () => { level = 0; overTime = 0; maxExcess = 0; };
        }

        void Update()
        {
            if (!net || cfg == null) return;
            int limit = net.CurrentSpeedLimit;
            float kmh = net.Player.speedKmh;
            if (dashboard) { dashboard.speedLimit = limit; dashboard.overspeedLevel = level; }
            if (VRHud.Instance) VRHud.Instance.SetSpeedLimit(limit, level);
            if (!net.Player.running) { if (level > 0) Close(); return; }
            if (net.Player.paused) return;                            // pause holds the episode (no double record, no reset)
            float excess = kmh - limit;
            if (excess > cfg.speedNoiseToleranceKmh)
            {
                overTime += Time.deltaTime; underTime = 0;
                if (level == 0 && overTime >= cfg.speedDebounce)
                {
                    level = 1; episodeStart = Time.time; maxExcess = 0; episodeLimit = limit;
                    if (Time.time - lastVoice > cfg.speedVoiceCooldown && InstructorWarningManager.Instance && InstructorWarningManager.Instance.Warn("speed_l1", "Slow down", WarningPriority.Medium, cfg.speedVoiceCooldown)) lastVoice = Time.time;
                }
                if (level >= 1) maxExcess = Mathf.Max(maxExcess, excess);
                if (level == 1 && overTime >= cfg.speedDebounce + cfg.speedLevel2After)
                {
                    level = 2;
                    if (InstructorWarningManager.Instance) InstructorWarningManager.Instance.Warn("speed_l2", $"Too fast. Limit {limit} km/h", WarningPriority.Medium, cfg.speedVoiceCooldown);
                }
            }
            else
            {
                underTime += Time.deltaTime;
                if (underTime >= cfg.speedClearAfter) { if (level > 0) Close(); overTime = 0; }
            }
        }

        // One record per continuous level-2 episode, graded by the worst excess; level-1 episodes are warnings only.
        void Close()
        {
            if (level == 2)
            {
                float dur = Time.time - episodeStart;
                Severity sev = maxExcess > 20 ? Severity.Serious : maxExcess > 10 ? Severity.Moderate : Severity.Minor;
                int pts = sev == Severity.Serious ? cfg.speedingSerious : sev == Severity.Moderate ? cfg.speedingModerate : cfg.speedingMinor;
                DrivingViolationManager.Instance?.Record(ViolationCategory.Speeding, sev, pts, $"{dur:0.0}s over the {episodeLimit} km/h limit, up to +{maxExcess:0} km/h");
            }
            level = 0; overTime = 0; maxExcess = 0;
        }

        public void FlushEpisode() { if (level > 0) Close(); }
    }
}

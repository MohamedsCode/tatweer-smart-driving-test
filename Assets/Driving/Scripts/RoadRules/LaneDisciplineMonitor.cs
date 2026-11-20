using UnityEngine;

namespace Tatweer.RoadRules
{
    // Lane discipline from real lane geometry (signed offset in the road's own frame, along curved centrelines).
    // Right-hand traffic: the legal carriageway is on the right of the direction of travel.
    // Checks are suspended inside junction areas so normal turns are never penalised.
    public class LaneDisciplineMonitor : MonoBehaviour
    {
        public static event System.Action<bool> LaneChanged;        // true = towards the kerb (right)
        RoadNetwork net; RoadRulesConfig cfg;
        float wrongTime, offTime, straddleTime;
        bool wrongEpisode, offEpisode, straddleEpisode;
        int lastLane = -1, lastSegment = -1; float lastLaneChangeCheck;
        float laneLastStable;

        void Start() { net = RoadNetwork.Instance; cfg = net ? net.config : null; }

        void Update()
        {
            if (!net || cfg == null || !net.Player.running || net.Player.paused) return;
            var loc = net.PlayerLocation;
            if (!loc.valid || loc.inJunction || net.Player.speedKmh < 3) { ResetTimers(); lastLane = -1; return; }
            var seg = net.data.segments[loc.segment];
            float dirDot = Vector3.Dot(net.Player.forward, loc.tangent);
            if (Mathf.Abs(dirDot) < 0.5f) { ResetTimers(); return; }           // crossing the road at an angle (e.g. U-turn area)
            float travelSign = Mathf.Sign(dirDot);
            float s = loc.lateral * travelSign;                                 // >0: right of travel (legal side)
            float median = net.MedianHalfAt(seg, loc.along);
            var vm = DrivingViolationManager.Instance; var ins = InstructorWarningManager.Instance;

            // 1. Wrong side of the road (centre of the vehicle across the centre line / median).
            if (s < -0.3f)
            {
                wrongTime += Time.deltaTime;
                if (!wrongEpisode && wrongTime > cfg.wrongWayDelay)
                {
                    wrongEpisode = true;
                    vm?.Record(ViolationCategory.WrongWay, Severity.Serious, cfg.wrongWay, $"Drove against traffic on {seg.name}");
                    ins?.Warn("lane_side", "Wrong side of the road", WarningPriority.High, cfg.laneWarningCooldown);
                }
                lastLane = -1;
                return;
            }
            wrongTime = 0; if (s > median + 0.5f) wrongEpisode = false;

            // 2. Outside the carriageway (body over the edge line / onto the median).
            bool outside = s > seg.edgeLineOffset + 0.2f || s < median - 0.2f;
            if (outside)
            {
                offTime += Time.deltaTime;
                if (!offEpisode && offTime > cfg.laneEventDelay)
                {
                    offEpisode = true;
                    vm?.Record(ViolationCategory.LaneDiscipline, Severity.Moderate, cfg.offCarriageway, s < median ? "Drove over the median edge" : "Drove outside the carriageway edge");
                    ins?.Warn("lane_stay", "Stay in your lane", WarningPriority.Medium, cfg.laneWarningCooldown);
                }
            }
            else { offTime = 0; offEpisode = false; }

            // 3. Lane index with hysteresis; lane changes across broken lines need an indicator, solid lines are not crossed.
            // Any number of lanes (2 on collectors, 3 on arterials): a new lane counts once the car is clearly past the divider.
            int raw = seg.LaneIndex(s);
            int lane = lastLane;
            if (lastLane < 0 || lastLane >= seg.Lanes) lane = raw;
            else if (raw != lastLane)
            {
                float boundary = seg.LaneBoundary(raw > lastLane ? lastLane + 1 : lastLane);
                if (Mathf.Abs(s - boundary) > cfg.laneHysteresis) lane = raw;
            }
            if (lastSegment != loc.segment) { lastLane = lane; lastSegment = loc.segment; }
            if (lastLane >= 0 && lane >= 0 && lane != lastLane)
            {
                bool toRight = lane > lastLane;
                LaneChanged?.Invoke(toRight);
                float lastInd = toRight ? net.Player.lastRightIndicatorTime : net.Player.lastLeftIndicatorTime;
                bool indicated = Time.time - lastInd < cfg.indicatorMemory;
                bool solid = InSolidZone(seg, loc.along, travelSign);
                if (solid)
                {
                    vm?.Record(ViolationCategory.LaneDiscipline, Severity.Moderate, cfg.laneSolidCrossing, "Changed lanes across a solid line near a junction");
                    ins?.Warn("lane_solid", "Don't cross the solid line", WarningPriority.Medium, cfg.laneWarningCooldown);
                }
                else if (!indicated)
                {
                    vm?.Record(ViolationCategory.LaneDiscipline, Severity.Minor, cfg.laneNoIndicator, "Lane change without indicating");
                    ins?.Warn("lane_indicate", "Use your indicator", WarningPriority.Medium, cfg.laneWarningCooldown);
                }
            }
            if (lane >= 0) lastLane = lane;

            // 4. Straddling the lane line for too long (unnecessary lane departure).
            if (seg.DistanceToNearestDivider(s) < cfg.straddleBand)
            {
                straddleTime += Time.deltaTime;
                if (!straddleEpisode && straddleTime > cfg.straddleDelay)
                {
                    straddleEpisode = true;
                    vm?.Record(ViolationCategory.LaneDiscipline, Severity.Minor, cfg.laneStraddle, "Straddled the lane line");
                    ins?.Warn("lane_stay", "Stay in your lane", WarningPriority.Medium, cfg.laneWarningCooldown);
                }
            }
            else { straddleTime = 0; straddleEpisode = false; }
        }

        // Lane lines are solid for the last metres before a controlled stop line (see RoadRulesBuilder).
        static bool InSolidZone(RoadSegment seg, float along, float travelSign) =>
            travelSign > 0 ? along > seg.length - seg.solidZoneFromB : along < seg.solidZoneFromA;

        void ResetTimers() { wrongTime = offTime = straddleTime = 0; }
    }
}

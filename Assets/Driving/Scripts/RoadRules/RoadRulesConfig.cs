using UnityEngine;

namespace Tatweer.RoadRules
{
    // All thresholds, timings and EDUCATIONAL penalty values in one asset.
    // Penalty points are training values for this simulator, not official UAE test weights.
    [CreateAssetMenu(menuName = "TATWEER/Road Rules Config")]
    public class RoadRulesConfig : ScriptableObject
    {
        [Header("Vehicle")]
        public float vehicleMaxSpeedKmh = 70f;
        public float vehicleHalfLength = 2.55f, vehicleHalfWidth = 1.0f;

        [Header("Signals (seconds)")]
        public float minGreen = 6f, maxGreenWithDemand = 14f;
        public float amberAt40 = 3f, amberAt50 = 3.5f, amberAt60 = 4f;
        public float allRed = 2f;
        public float pedestrianWalk = 7f;
        public float pedestrianWalkingSpeed = 1.2f;  // used to size the flashing clearance interval
        public float midblockMinVehicleGreen = 12f;
        public float approachDetectRange = 110f;
        [Tooltip("Comfortable deceleration used to judge whether the driver could stop on amber (m/s^2).")]
        public float comfortableDecel = 3.4f;
        public float reactionTime = 0.75f;

        [Header("Stop signs")]
        [Tooltip("Speed below which the vehicle counts as fully stopped (physics noise tolerance).")]
        public float stopSpeedToleranceKmh = 1.0f;
        public float stopZoneLength = 14f;
        public float rollingStopBelowKmh = 12f;

        [Header("Speed")]
        [Tooltip("Measurement-noise tolerance only. The posted limit is the legal limit (no buffer in Abu Dhabi).")]
        public float speedNoiseToleranceKmh = 0.5f;
        public float speedDebounce = 0.75f;
        public float speedLevel2After = 4f;
        public float speedClearAfter = 1f;
        public float speedVoiceCooldown = 12f;

        [Header("Lanes")]
        public float laneEventDelay = 1.2f;
        public float wrongWayDelay = 1.5f;
        public float straddleDelay = 4f;
        public float straddleBand = 0.55f;
        public float indicatorMemory = 4f;
        public float laneHysteresis = 0.4f;
        public float laneWarningCooldown = 10f;

        [Header("Pedestrians")]
        public float pedestrianActivationRange = 120f;
        public int maxActivePedestrians = 8;
        public float zebraSafeGap = 45f;
        public float pedestrianWalkSpeed = 1.3f;
        public float pedestrianCrossSpeedScale = 1.3f;   // crossing the road is 30% brisker than strolling (all yield checks use the real position)

        [Header("Educational penalties (points from 100)")]
        public int redLight = 20;
        public int amberCouldStop = 3;
        public int stopRolling = 8;
        public int stopIgnored = 15;
        public int speedingMinor = 3, speedingModerate = 6, speedingSerious = 10;
        public int laneStraddle = 2;
        public int laneNoIndicator = 3;
        public int laneSolidCrossing = 5;
        public int offCarriageway = 4;
        public int wrongWay = 20;
        public int failToYield = 15;
        public int pedestrianContact = 30;
    }
}

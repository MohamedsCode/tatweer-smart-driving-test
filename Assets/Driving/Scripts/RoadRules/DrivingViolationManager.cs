using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace Tatweer.RoadRules
{
    public enum ViolationCategory { RedLight, AmberCouldStop, StopSign, Speeding, LaneDiscipline, WrongWay, FailToYield, PedestrianContact, Observation, Tailgating, BlindSpot }
    public enum Severity { Minor, Moderate, Serious }

    public class ViolationRecord
    {
        public ViolationCategory category;
        public Severity severity;
        public int penalty;
        public string detail;
        public float time;
    }

    // Records each violation once per episode, applies the educational penalty to the existing
    // DrivingSimulator score, and builds the end-of-route report.
    [DefaultExecutionOrder(-45)]
    public class DrivingViolationManager : MonoBehaviour
    {
        public static DrivingViolationManager Instance { get; private set; }
        public DrivingSimulator simulator;
        public readonly List<ViolationRecord> records = new List<ViolationRecord>();
        public event System.Action<ViolationRecord> Recorded;

        static readonly Dictionary<ViolationCategory, string> Names = new Dictionary<ViolationCategory, string>
        {
            { ViolationCategory.RedLight, "Red light" }, { ViolationCategory.AmberCouldStop, "Amber (could stop)" },
            { ViolationCategory.StopSign, "Stop sign" }, { ViolationCategory.Speeding, "Speeding" },
            { ViolationCategory.LaneDiscipline, "Lane discipline" }, { ViolationCategory.WrongWay, "Wrong side" },
            { ViolationCategory.FailToYield, "Failed to yield" }, { ViolationCategory.PedestrianContact, "Pedestrian contact" },
            { ViolationCategory.Observation, "Mirror checks" }, { ViolationCategory.Tailgating, "Following distance" }, { ViolationCategory.BlindSpot, "Blind spot" },
        };

        static readonly Dictionary<ViolationCategory, string> Tips = new Dictionary<ViolationCategory, string>
        {
            { ViolationCategory.RedLight, "Scan signals early; stop behind the line on red." },
            { ViolationCategory.AmberCouldStop, "On amber, stop if you can do so safely." },
            { ViolationCategory.StopSign, "Come to a full stop at the line, then go when clear." },
            { ViolationCategory.Speeding, "Check the posted limit; there is no buffer in Abu Dhabi." },
            { ViolationCategory.LaneDiscipline, "Stay centred in lane; indicate before changing." },
            { ViolationCategory.WrongWay, "Keep to the right-hand carriageway." },
            { ViolationCategory.FailToYield, "Give way to anyone on a crossing." },
            { ViolationCategory.PedestrianContact, "Slow down near crossings; be ready to stop." },
            { ViolationCategory.Observation, "Check your mirrors regularly and before every lane change." },
            { ViolationCategory.Tailgating, "Keep at least a 2-second gap to the car ahead." },
            { ViolationCategory.BlindSpot, "Look over your shoulder before moving into another lane." },
        };

        void Awake()
        {
            Instance = this;
            if (!simulator) simulator = FindFirstObjectByType<DrivingSimulator>();
            DrivingSimulator.ReportProvider = BuildReport;
            DrivingSimulator.RestartListeners += ResetAll;
        }

        void OnDestroy()
        {
            if (DrivingSimulator.ReportProvider == (System.Func<string>)BuildReport) DrivingSimulator.ReportProvider = null;
            DrivingSimulator.RestartListeners -= ResetAll;
        }

        public ViolationRecord Record(ViolationCategory category, Severity severity, int penalty, string detail)
        {
            var r = new ViolationRecord { category = category, severity = severity, penalty = penalty, detail = detail, time = Time.time };
            records.Add(r);
            if (simulator) simulator.ApplyPenalty(penalty);
            Debug.Log($"[Violation] {category} ({severity}, -{penalty}): {detail}");
            Recorded?.Invoke(r);
            return r;
        }

        public int Count(ViolationCategory c) => records.Count(r => r.category == c);

        // One line for the results card: "Road rules: Red light x1, Speeding x2" (worst first).
        public string ShortSummary()
        {
            if (records.Count == 0) return "No road-rule violations recorded.";
            var parts = records.GroupBy(r => r.category).OrderByDescending(g => g.Max(r => (int)r.severity)).ThenByDescending(g => g.Count()).Take(4)
                .Select(g => $"{Names[g.Key]} x{g.Count()}");
            return "Road rules: " + string.Join(", ", parts);
        }

        public string BuildReport()
        {
            if (records.Count == 0) return "No road-rule violations. Excellent driving!";
            var sb = new StringBuilder();
            int minor = records.Count(r => r.severity == Severity.Minor), mod = records.Count(r => r.severity == Severity.Moderate), ser = records.Count(r => r.severity == Severity.Serious);
            sb.Append($"Violations {records.Count}: {ser} serious, {mod} moderate, {minor} minor\n");
            foreach (var g in records.GroupBy(r => r.category).OrderByDescending(g => g.Max(r => (int)r.severity)))
                sb.Append($"{Names[g.Key]} x{g.Count()}  ");
            sb.Append("\n");
            foreach (var g in records.GroupBy(r => r.category).OrderByDescending(g => g.Sum(r => r.penalty)).Take(2))
                sb.Append("- ").Append(Tips[g.Key]).Append("\n");
            return sb.ToString().TrimEnd();
        }

        public void ResetAll()
        {
            records.Clear();
            if (InstructorWarningManager.Instance) InstructorWarningManager.Instance.ResetState();
        }
    }
}

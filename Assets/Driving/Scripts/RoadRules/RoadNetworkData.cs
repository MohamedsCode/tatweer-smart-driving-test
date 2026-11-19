using System;
using UnityEngine;

namespace Tatweer.RoadRules
{
    public enum RoadType { PerimeterArterial, UrbanCollector, DowntownBoulevard, LocalDistributor }
    public enum NodeControl { None, Signal, StopOnMinor }
    public enum ApproachControl { None, Signal, Stop }
    public enum CrossingType { JunctionSignal, MidblockSignal, Zebra }
    public enum LineType { None, Broken, Solid }

    // One drivable road segment between two network nodes. Two-way, divided where a median exists.
    // Right-hand traffic: travel A->B uses the right side of the A->B tangent (positive lateral offset).
    [Serializable]
    public class RoadSegment
    {
        public string name;
        public int nodeA, nodeB;
        public RoadType type;
        public int speedLimitKmh;
        public int lanesPerDirection = 2;
        public float halfWidth;             // centreline to carriageway edge (m)
        public float laneDividerOffset;     // lateral offset of the broken lane line within each carriageway
        public float edgeLineOffset;        // lateral offset of the outer edge line
        public float medianHalfWidth = 1f;  // raised median half width where a median exists
        public float medianStart, medianEnd; // distance along the segment where the raised median exists
        public float length;
        public Vector3[] points;            // centreline samples (world)
        public float[] along;               // cumulative distance at each sample
        public float solidZoneFromA, solidZoneFromB; // lengths where lane lines are solid on approach to junctions

        // Lanes are measured from the median edge to the edge line, equal widths, index 0 = median-side lane.
        // laneDividerOffset is kept as the outermost (kerb-side) divider for older callers.
        public int Lanes => Mathf.Max(1, lanesPerDirection);
        public float LaneWidth => (edgeLineOffset - medianHalfWidth) / Lanes;
        public float LaneBoundary(int k) => medianHalfWidth + k * LaneWidth;       // k = 0 median edge ... Lanes = edge line
        public float LaneCentre(int i) => medianHalfWidth + (i + .5f) * LaneWidth;
        public int LaneIndex(float lateral) => Mathf.Clamp(Mathf.FloorToInt((lateral - medianHalfWidth) / LaneWidth), 0, Lanes - 1);
        public float DistanceToNearestDivider(float lateral)
        {
            float best = float.MaxValue;
            for (int k = 1; k < Lanes; k++) best = Mathf.Min(best, Mathf.Abs(lateral - LaneBoundary(k)));
            return best;
        }
    }

    [Serializable]
    public class RoadNode
    {
        public Vector3 position;
        public int[] segments;
        public NodeControl control;
        public float junctionRadius;        // lane-discipline checks are suspended inside this radius
        public int signalCoordinator = -1;
    }

    // A traffic-control approach: traffic travelling toward a stop line (junction or mid-block signal).
    [Serializable]
    public class Approach
    {
        public int node = -1;               // -1 for mid-block signal approaches
        public int crossing = -1;
        public int segment;
        public bool travelAToB;
        public ApproachControl control;
        public Vector3 stopPoint;           // stop line at the inner (median-side) edge of the inbound carriageway
        public Vector3 travelDir;           // direction of travel toward the stop line
        public Vector3 rightDir;            // inbound lanes extend from stopPoint along rightDir
        public float carriageWidth;
        public float stopAlong;             // distance along the segment of the stop line
        public float speedLimitKmh;
        public string movements;            // allowed movements e.g. "L,S" for documentation and validation
    }

    [Serializable]
    public class Crossing
    {
        public CrossingType type;
        public int segment;
        public int node = -1;
        public float along;
        public Vector3 center;
        public Vector3 roadDir;             // along the road (segment A->B direction)
        public Vector3 acrossDir;           // across the road (right of roadDir)
        public float halfLength;            // curb to curb half length
        public float width = 4f;            // zebra band width along the road
        public bool hasMedianRefuge;
        public float medianHalfWidth;
        public string reason;               // why a crossing is here (desire line)
        public int[] approaches;            // signal approaches that stop for this crossing (signals only)
    }

    [CreateAssetMenu(menuName = "TATWEER/Road Network Data")]
    public class RoadNetworkData : ScriptableObject
    {
        public RoadSegment[] segments;
        public RoadNode[] nodes;
        public Approach[] approaches;
        public Crossing[] crossings;
        [TextArea(4, 20)] public string assumptions;
    }
}

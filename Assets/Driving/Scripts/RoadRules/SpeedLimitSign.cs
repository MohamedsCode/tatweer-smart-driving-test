using UnityEngine;

namespace Tatweer.RoadRules
{
    // Regulatory speed-limit sign; holds the value it displays so the validator can compare it with the road metadata.
    public class SpeedLimitSign : MonoBehaviour
    {
        public int speedLimitKmh;
        public int segment;
        public bool travelAToB;
    }
}

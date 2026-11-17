using UnityEngine;

namespace DesertDrive.RoadRules
{
    // Visual 3-aspect signal head. Lamps are sub-meshes [red, amber, green]; state changes swap shared materials only.
    public class TrafficLightController : MonoBehaviour
    {
        public int approach;
        public Renderer lamps;
        public Material redOn, redOff, amberOn, amberOff, greenOn, greenOff;
        SignalState shown = (SignalState)(-1);
        readonly Material[] buffer = new Material[3];

        public void Show(SignalState s)
        {
            if (s == shown || !lamps) return;
            shown = s;
            buffer[0] = s == SignalState.Red ? redOn : redOff;
            buffer[1] = s == SignalState.Amber ? amberOn : amberOff;
            buffer[2] = s == SignalState.Green ? greenOn : greenOff;
            lamps.sharedMaterials = buffer;
        }
    }
}

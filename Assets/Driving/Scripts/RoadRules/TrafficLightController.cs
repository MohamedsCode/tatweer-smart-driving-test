using UnityEngine;

namespace Tatweer.RoadRules
{
    // Visual 3-aspect signal head. Lamps are sub-meshes [red, amber, green]; state changes swap shared materials only.
    public class TrafficLightController : MonoBehaviour
    {
        public int approach;
        public Renderer lamps;
        public Material redOn, redOff, amberOn, amberOff, greenOn, greenOff;
        SignalState shown = (SignalState)(-1);
        readonly Material[] buffer = new Material[3];

        public int lampSlot = -1;                       // slot in SignalLampBuffer when the lamps are drawn by a merged mesh

        public void Show(SignalState s)
        {
            if (s == shown) return;
            SignalLampBuffer.Set(lampSlot, s == SignalState.Red ? 1 : s == SignalState.Amber ? 2 : 3);
            if (!lamps) { shown = s; return; }
            shown = s;
            buffer[0] = s == SignalState.Red ? redOn : redOff;
            buffer[1] = s == SignalState.Amber ? amberOn : amberOff;
            buffer[2] = s == SignalState.Green ? greenOn : greenOff;
            lamps.sharedMaterials = buffer;
        }
    }
}

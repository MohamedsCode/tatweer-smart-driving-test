using UnityEngine;

namespace Tatweer.RoadRules
{
    // Pedestrian signal: sub-meshes [standing red figure, walking green figure].
    public class PedestrianSignalController : MonoBehaviour
    {
        public Renderer lamps;
        public Material redOn, redOff, greenOn, greenOff;
        public int lampSlot = -1;                       // slot in SignalLampBuffer when the lamps are drawn by a merged mesh
        int shown = -1;
        readonly Material[] buffer = new Material[2];

        public void Show(PedSignalState s, bool flashPhase)
        {
            int code = s == PedSignalState.Walk ? 1 : s == PedSignalState.FlashingDontWalk && !flashPhase ? 2 : 0;
            if (code == shown) return;
            SignalLampBuffer.Set(lampSlot, code == 0 ? 1 : code == 1 ? 2 : 0);
            if (!lamps) { shown = code; return; }
            shown = code;
            buffer[0] = code == 0 ? redOn : redOff;
            buffer[1] = code == 1 ? greenOn : greenOff;
            lamps.sharedMaterials = buffer;
        }
    }
}

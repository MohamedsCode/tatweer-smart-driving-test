using UnityEngine;

namespace Tatweer.RoadRules
{
    // Signal lamp states for the merged lamp meshes (draw-call reduction: every signal head in an area is one mesh).
    // Each head owns a slot; the value is the aspect that is lit (vehicle heads: 1 red, 2 amber, 3 green; pedestrian
    // heads: 1 don't walk, 2 walk; 0 = dark). Tatweer/SignalLamp reads the global array per vertex, so a state change
    // costs one small array upload instead of a material swap on ~130 separate renderers.
    public static class SignalLampBuffer
    {
        public const int Size = 256;
        public const int PedestrianBase = 128;          // vehicle heads 0..127, pedestrian heads 128..255
        static readonly float[] states = new float[Size];
        static readonly int Id = Shader.PropertyToID("_TatweerSignalState");
        static bool uploaded;

        public static void Set(int slot, int lit)
        {
            if (slot < 0 || slot >= Size) return;
            if (uploaded && states[slot] == lit) return;
            states[slot] = lit;
            Shader.SetGlobalFloatArray(Id, states);
            uploaded = true;
        }

        public static int Get(int slot) => slot >= 0 && slot < Size ? (int)states[slot] : 0;

        public static void Clear()
        {
            for (int i = 0; i < Size; i++) states[i] = 0;
            Shader.SetGlobalFloatArray(Id, states); uploaded = true;
        }

        public static void SetAll(System.Func<int, int> f)
        {
            for (int i = 0; i < Size; i++) states[i] = f(i);
            Shader.SetGlobalFloatArray(Id, states); uploaded = true;
        }
    }
}

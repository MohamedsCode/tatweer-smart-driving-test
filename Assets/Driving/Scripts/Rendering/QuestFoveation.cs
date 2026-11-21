using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

namespace Tatweer
{
    // Fixed foveated rendering on Quest (OpenXR Foveated Rendering feature, Vulkan): the outer edges of each eye are
    // shaded at reduced resolution, where the lenses blur them anyway. Quest 2 has no eye tracking, so the pattern is
    // fixed. Level 0..1 (0 off, ~0.5 medium, 1 high). Applied for the first seconds because the display subsystem may
    // start after the scene loads. No effect in the editor or on non-XR displays.
    public class QuestFoveation : MonoBehaviour
    {
        [Range(0, 1)] public float level = .6f;
        readonly List<XRDisplaySubsystem> displays = new List<XRDisplaySubsystem>();
        float until;
        public static float Applied { get; private set; } = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (FindFirstObjectByType<QuestFoveation>()) return;
            var go = new GameObject("Quest foveation"); DontDestroyOnLoad(go); go.AddComponent<QuestFoveation>();
        }

        void OnEnable() { until = Time.realtimeSinceStartup + 10f; }

        void Update()
        {
            SubsystemManager.GetSubsystems(displays);
            foreach (var d in displays)
            {
                if (!d.running) continue;
                d.foveatedRenderingFlags = XRDisplaySubsystem.FoveatedRenderingFlags.None;   // fixed (no gaze)
                d.foveatedRenderingLevel = level;
                Applied = level;
            }
            if (Time.realtimeSinceStartup > until) enabled = false;
        }
    }
}

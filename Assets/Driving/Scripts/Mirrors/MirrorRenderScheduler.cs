using UnityEngine;
using UnityEngine.Rendering;

namespace Tatweer
{
    // Quest budget for mirrors: at most ONE mirror camera renders per frame, chosen by weighted round robin
    // (door mirrors priority 2, interior mirror 1 -> each door mirror ~29 Hz, interior ~14 Hz at 72 fps).
    // Mirror renders use a reduced LOD bias, no shadows, no post-processing, no MSAA, small render textures.
    [DefaultExecutionOrder(200)]
    public class MirrorRenderScheduler : MonoBehaviour
    {
        public Transform head;
        public VehicleMirror[] mirrors;
        public float mirrorLodBias = .4f;
        public bool renderMirrors = true;

        int slot;
        int[] sequence;
        float savedLodBias;
        Camera current;
        public int RendersThisSession { get; private set; }

        // Adaptive refresh (GITEXVR): a mirror renders only every 'Every' frames. If more than 4% of frames are late
        // in a 5 s window, Every steps up 1 -> 2 -> 4 -> 6; after a clean window it steps back down.
        public int Every { get; private set; } = 1;
        public float lateFraction = .04f, window = 5f;
        int frames, late, frameIndex; float windowStart = -1;
        public void TestReportFrames(int total, int lateFrames) { frames = total; late = lateFrames; EvaluateWindow(); }
        public void TestResetAdaptive() { Every = 1; frames = late = 0; windowStart = Time.unscaledTime; }

        void TrackFrameTiming()
        {
            float target = UnityEngine.XR.XRDevice.refreshRate > 1 ? UnityEngine.XR.XRDevice.refreshRate : 72f;
            if (windowStart < 0) windowStart = Time.unscaledTime;
            frames++;
            if (Time.unscaledDeltaTime > 1.35f / target) late++;
            if (Time.unscaledTime - windowStart >= window) EvaluateWindow();
        }

        void EvaluateWindow()
        {
            if (frames > 30)
            {
                float f = (float)late / frames;
                if (f > lateFraction) Every = Every == 1 ? 2 : Mathf.Min(6, Every + 2);
                else if (f < lateFraction * .25f && Every > 1) Every = Every == 2 ? 1 : Every - 2;
            }
            frames = late = 0; windowStart = Time.unscaledTime;
        }

        void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += Begin;
            RenderPipelineManager.endCameraRendering += End;
            BuildSequence();
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= Begin;
            RenderPipelineManager.endCameraRendering -= End;
        }

        void BuildSequence()
        {
            var list = new System.Collections.Generic.List<int>();
            int maxP = 1; foreach (var m in mirrors) if (m) maxP = Mathf.Max(maxP, m.priority);
            for (int round = 0; round < maxP; round++)
                for (int i = 0; i < mirrors.Length; i++)
                    if (mirrors[i] && mirrors[i].priority > round) list.Add(i);
            sequence = list.ToArray();
        }

        void LateUpdate()
        {
            if (current) current.enabled = false;
            current = null;
            if (!renderMirrors || !head || sequence == null || sequence.Length == 0) return;
            if (Application.isPlaying) TrackFrameTiming();
            if (++frameIndex % Every != 0) return;
            for (int tries = 0; tries < sequence.Length; tries++)
            {
                var m = mirrors[sequence[slot]];
                slot = (slot + 1) % sequence.Length;
                if (m && m.isActiveAndEnabled && m.Setup(head.position))
                {
                    current = m.Cam;
                    current.enabled = true;
                    RendersThisSession++;
                    break;
                }
            }
        }

        void Begin(ScriptableRenderContext ctx, Camera cam)
        {
            if (cam != current) return;
            savedLodBias = QualitySettings.lodBias;
            QualitySettings.lodBias = mirrorLodBias;
        }

        void End(ScriptableRenderContext ctx, Camera cam)
        {
            if (cam != current) return;
            QualitySettings.lodBias = savedLodBias;
        }
    }
}

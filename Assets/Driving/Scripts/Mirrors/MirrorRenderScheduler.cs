using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;

namespace Tatweer
{
    // Mirror rendering for Quest. Accuracy and smoothness first:
    //  - every mirror the driver can see renders EVERY frame (the old round robin rendered one mirror per frame:
    //    door mirrors ~29 Hz, the interior mirror ~14 Hz, worse under load - visible judder / lag);
    //  - the cameras are aimed in Application.onBeforeRender, i.e. with the headset pose of the frame being rendered
    //    (aiming in LateUpdate used the previous pose, so the reflection trailed head motion);
    //  - per-eye parallax: each eye samples the centre-eye image with its own offset so distant reflections sit at
    //    their real depth in stereo instead of looking painted on the glass (VehicleMirror / Tatweer/MirrorGlass);
    //  - a mirror outside the head camera's view is skipped.
    // Cost control: small render textures sized to each mirror's angular size, mirror LOD bias, no shadows / post /
    // MSAA. Adaptive safety valve: if more than 4% of frames run late in a 5 s window, 'Every' steps 1 -> 2 -> 4 -> 6
    // and applies to the interior mirror (priority 1) first; door mirrors only drop to every 2nd frame at Every >= 4.
    [DefaultExecutionOrder(200)]
    public class MirrorRenderScheduler : MonoBehaviour
    {
        public Transform head;
        public VehicleMirror[] mirrors;
        public float mirrorLodBias = .4f;
        public bool renderMirrors = true;

        float savedLodBias;
        readonly Plane[] planes = new Plane[6];
        Camera headCam;
        public int RendersThisSession { get; private set; }

        public int Every { get; private set; } = 1;
        public float lateFraction = .04f, window = 5f;
        int frames, late, frameIndex; float windowStart = -1;
        public void TestReportFrames(int total, int lateFrames) { frames = total; late = lateFrames; EvaluateWindow(); }
        public void TestResetAdaptive() { Every = 1; frames = late = 0; windowStart = Time.unscaledTime; }

        void TrackFrameTiming()
        {
            float target = XRDevice.refreshRate > 1 ? XRDevice.refreshRate : 72f;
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
            Application.onBeforeRender += BeforeRender;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= Begin;
            RenderPipelineManager.endCameraRendering -= End;
            Application.onBeforeRender -= BeforeRender;
            foreach (var m in mirrors) if (m && m.Cam) m.Cam.enabled = false;
        }

        // Which mirrors render this frame (decided once per frame, before the poses are final).
        void LateUpdate()
        {
            if (Application.isPlaying) TrackFrameTiming();
            frameIndex++;
            if (!headCam && head) headCam = head.GetComponent<Camera>();
            bool haveFrustum = headCam && headCam.isActiveAndEnabled;
            if (haveFrustum) GeometryUtility.CalculateFrustumPlanes(headCam, planes);
            foreach (var m in mirrors)
            {
                if (!m || !m.Cam) continue;
                bool on = renderMirrors && head && m.isActiveAndEnabled;
                if (on && haveFrustum && m.glass) on = GeometryUtility.TestPlanesAABB(planes, m.glass.bounds);
                if (on)
                {
                    int every = m.priority >= 2 ? (Every >= 4 ? 2 : 1) : Every;
                    on = every <= 1 || (frameIndex + m.GetInstanceID()) % every == 0;
                }
                m.Cam.enabled = on;
            }
        }

        // Final head pose for this frame is available here (tracked pose drivers update before render).
        void BeforeRender()
        {
            if (!head) return;
            Vector3 eye = head.position;
            Vector3 left, right;
            EyeOffsets(out left, out right);
            foreach (var m in mirrors)
            {
                if (!m || !m.Cam || !m.Cam.enabled) continue;
                if (m.Setup(eye, left, right)) RendersThisSession++;
                else m.Cam.enabled = false;
            }
        }

        // Eye offsets from the centre eye (world space). From the XR device when available, else +-IPD/2 along the head.
        void EyeOffsets(out Vector3 left, out Vector3 right)
        {
            left = right = Vector3.zero;
            if (!XRSettings.enabled || !XRSettings.isDeviceActive) return;          // flat screen: one eye, no parallax
            var d = InputDevices.GetDeviceAtXRNode(XRNode.CenterEye);
            if (d.isValid && d.TryGetFeatureValue(CommonUsages.leftEyePosition, out var l) && d.TryGetFeatureValue(CommonUsages.rightEyePosition, out var r)
                && d.TryGetFeatureValue(CommonUsages.centerEyePosition, out var c) && head.parent)
            {
                left = head.parent.TransformVector(l - c); right = head.parent.TransformVector(r - c);
                if (left.sqrMagnitude > 1e-6f) return;
            }
            left = -head.right * .0315f; right = head.right * .0315f;
        }

        void Begin(ScriptableRenderContext ctx, Camera cam)
        {
            if (!IsMirrorCam(cam)) return;
            savedLodBias = QualitySettings.lodBias;
            QualitySettings.lodBias = mirrorLodBias;
        }

        void End(ScriptableRenderContext ctx, Camera cam)
        {
            if (!IsMirrorCam(cam)) return;
            QualitySettings.lodBias = savedLodBias;
        }

        bool IsMirrorCam(Camera cam)
        {
            foreach (var m in mirrors) if (m && m.Cam == cam) return true;
            return false;
        }
    }
}

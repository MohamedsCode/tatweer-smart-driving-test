using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DesertDrive
{
    // Efficient functional mirrors for Quest: ONE wide, low-resolution rear camera rendered every Nth frame
    // into a small render texture. The interior mirror and both door mirrors display different horizontal
    // crops of that single (horizontally flipped) image, so three mirrors cost one cheap camera render.
    public class RearMirrorSystem : MonoBehaviour
    {
        public Camera rearCamera;
        public int width = 512, height = 160;
        [Tooltip("Render the mirror image every N frames (2 = 36 Hz at 72 fps).")]
        public int updateInterval = 2;
        [Tooltip("LOD bias while rendering the mirror camera (lower = coarser, cheaper).")]
        public float mirrorLodBias = .45f;
        public float farClip = 220f;
        public Renderer[] mirrorSurfaces;
        RenderTexture rt;
        float savedLodBias;

        void OnEnable()
        {
            if (!rearCamera) return;
            rt = new RenderTexture(width, height, 16, RenderTextureFormat.ARGB32) { name = "Rear mirror", antiAliasing = 1, useMipMap = false, autoGenerateMips = false };
            rt.Create();
            rearCamera.targetTexture = rt;
            rearCamera.stereoTargetEye = StereoTargetEyeMask.None;
            rearCamera.farClipPlane = farClip;
            rearCamera.allowMSAA = false;
            rearCamera.allowHDR = false;
            rearCamera.useOcclusionCulling = true;
            var data = rearCamera.GetUniversalAdditionalCameraData();
            data.renderShadows = false;
            data.renderPostProcessing = false;
            data.requiresDepthTexture = false;
            data.requiresColorTexture = false;
            data.antialiasing = AntialiasingMode.None;
            // Property block: each mirror keeps its own material (its crop of the image) without editing assets at runtime.
            var block = new MaterialPropertyBlock();
            foreach (var r in mirrorSurfaces) if (r) { r.GetPropertyBlock(block); block.SetTexture("_BaseMap", rt); r.SetPropertyBlock(block); }
            RenderPipelineManager.beginCameraRendering += Begin;
            RenderPipelineManager.endCameraRendering += End;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= Begin;
            RenderPipelineManager.endCameraRendering -= End;
            if (rearCamera) rearCamera.targetTexture = null;
            if (rt) { rt.Release(); Destroy(rt); }
        }

        void Begin(ScriptableRenderContext ctx, Camera cam) { if (cam != rearCamera) return; savedLodBias = QualitySettings.lodBias; QualitySettings.lodBias = mirrorLodBias; }
        void End(ScriptableRenderContext ctx, Camera cam) { if (cam != rearCamera) return; QualitySettings.lodBias = savedLodBias; }

        void LateUpdate()
        {
            if (rearCamera) rearCamera.enabled = Time.frameCount % Mathf.Max(1, updateInterval) == 0;
        }
    }
}

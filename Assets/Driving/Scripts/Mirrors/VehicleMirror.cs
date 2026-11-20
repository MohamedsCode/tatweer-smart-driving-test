using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Tatweer
{
    // One real planar mirror. The glass is a rectangle in this transform's local XY plane (normal = -Z faces the
    // driver, local +X = driver's right, +Y = up), sized glassSize. Each render places a camera at the driver's
    // eye reflected through the glass plane and fits an off-axis frustum exactly to the glass, so the image is
    // aligned with the driver's real viewpoint (moves correctly with head motion, no crop/stretch) and the near
    // plane coincides with the glass (the mirror housing / door behind it never appears in the reflection).
    // 'convexity' > 1 widens the field like an aspheric/convex mirror (objects appear smaller).
    public class VehicleMirror : MonoBehaviour
    {
        public const int DriverHiddenLayer = 30;   // car parts the driver can never see (skipped by the head and mirror cameras)
        public Vector2 glassSize = new Vector2(.2f, .13f);
        public Renderer glass;
        public int width = 256, height = 168;
        [Range(1f, 1.8f)] public float convexity = 1f;
        public float farClip = 200f;
        [Tooltip("Higher = rendered more often by the scheduler.")]
        public int priority = 2;

        public Camera Cam { get; private set; }
        public RenderTexture Texture { get; private set; }
        MaterialPropertyBlock block;
        static readonly int MirrorTex = Shader.PropertyToID("_MirrorTex");

        void OnEnable() { Init(); }

        public void Init()
        {
            if (Texture) return;
            if (!Cam)
            {
                var go = new GameObject(name + " camera") { hideFlags = HideFlags.DontSave };
                go.transform.SetParent(transform, false);
                Cam = go.AddComponent<Camera>();
                Cam.enabled = false;
                Cam.stereoTargetEye = StereoTargetEyeMask.None;
                Cam.clearFlags = CameraClearFlags.Skybox;
                Cam.allowHDR = false; Cam.allowMSAA = false; Cam.useOcclusionCulling = true;
                Cam.depth = -20;
                Cam.cullingMask = ~((1 << 5) | (1 << DriverHiddenLayer));   // never reflect the XR UI layer or hidden car parts
                var data = Cam.GetUniversalAdditionalCameraData();
                data.renderShadows = false; data.renderPostProcessing = false;
                data.requiresColorTexture = false; data.requiresDepthTexture = false;
                data.antialiasing = AntialiasingMode.None;
            }
            Texture = new RenderTexture(width, height, 16, RenderTextureFormat.ARGB32) { name = name + " RT", antiAliasing = 1, useMipMap = false, autoGenerateMips = false, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            Texture.Create();
            Cam.targetTexture = Texture;
            Cam.farClipPlane = farClip;
            if (glass)
            {
                block ??= new MaterialPropertyBlock();
                glass.GetPropertyBlock(block); block.SetTexture(MirrorTex, Texture); glass.SetPropertyBlock(block);
            }
        }

        void OnDisable() { Cleanup(); }

        public void Cleanup()
        {
            if (Cam) Cam.targetTexture = null;
            if (Texture) { Texture.Release(); if (Application.isPlaying) Destroy(Texture); else DestroyImmediate(Texture); Texture = null; }
            if (!Application.isPlaying && Cam) { DestroyImmediate(Cam.gameObject); Cam = null; }
        }

        // Aim the camera for the given eye position. Returns false if the eye is behind the glass.
        public bool Setup(Vector3 eye)
        {
            if (!Cam) return false;
            Vector3 c = transform.position;
            Vector3 n = -transform.forward;            // glass normal, toward the driver
            float eyeDist = Vector3.Dot(eye - c, n);
            if (eyeDist <= .01f) return false;
            Vector3 eyeR = eye - 2f * eyeDist * n;      // eye reflected through the glass plane
            // Camera basis: looks along +n (from behind the mirror toward the scene the driver sees in it).
            Vector3 up = transform.up;
            Vector3 fwd = n;                            // camera forward
            Vector3 right = Vector3.Cross(up, fwd).normalized;   // Unity: right = up x forward
            up = Vector3.Cross(fwd, right);
            Cam.transform.SetPositionAndRotation(eyeR, Quaternion.LookRotation(fwd, up));
            float d = Vector3.Dot(c - eyeR, fwd);       // distance from reflected eye to the glass plane
            float hw = glassSize.x * .5f * convexity, hh = glassSize.y * .5f * convexity;
            Vector3 rel = c - eyeR;
            float cx = Vector3.Dot(rel, right), cy = Vector3.Dot(rel, up);
            float near = Mathf.Max(.02f, d);
            float s = near / d;
            Cam.nearClipPlane = near;
            Cam.projectionMatrix = Matrix4x4.Frustum((cx - hw) * s, (cx + hw) * s, (cy - hh) * s, (cy + hh) * s, near, farClip);
            return true;
        }
    }
}

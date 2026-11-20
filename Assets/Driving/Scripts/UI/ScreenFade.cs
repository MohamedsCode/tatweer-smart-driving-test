using UnityEngine;

namespace Tatweer
{
    // Comfort: every artificial viewpoint change (recenter at drive start, restart, car reset / reposition) happens
    // behind a brief black frame - cut to black, ~0.1 s hold, 0.4 s fade back in - so the world never jumps around
    // the player. Drawn with the UI overlay shader (no depth test) on a quad 0.2 m in front of the eyes.
    public class ScreenFade : MonoBehaviour
    {
        static ScreenFade inst;
        MeshRenderer quad; float alpha, fadeIn = .4f;
        public static int Blinks { get; private set; }               // tests

        public static void Blink(Transform head, float fadeInSeconds = .4f)
        {
            if (!head || !Application.isPlaying) return;
            if (!inst) { inst = new GameObject("Screen fade").AddComponent<ScreenFade>(); }
            if (!inst.quad || inst.quad.transform.parent != head)
            {
                if (inst.quad) Destroy(inst.quad.gameObject);
                inst.quad = UiKit.Shape(head, "Screen fade quad", UiKit.RoundedRect(3.2f, 3.2f, .01f), Color.black, new Vector3(0, 0, .2f), 1000);
                var cam = head.GetComponent<Camera>(); if (cam && cam.nearClipPlane > .15f) cam.nearClipPlane = .05f;
            }
            inst.fadeIn = Mathf.Max(.05f, fadeInSeconds);
            inst.alpha = 1f + .1f / inst.fadeIn;                        // the excess above 1 is the hold at full black
            inst.Apply();
            Blinks++;
        }

        void LateUpdate()
        {
            if (alpha <= 0f) return;
            alpha = Mathf.Max(0f, alpha - Time.unscaledDeltaTime / fadeIn);
            Apply();
        }

        void Apply()
        {
            if (!quad) return;
            quad.enabled = alpha > .001f;
            UiKit.SetColor(quad, new Color(0, 0, 0, Mathf.SmoothStep(0, 1, Mathf.Clamp01(alpha))));
        }
    }
}

using UnityEngine;

namespace Tatweer
{
    // Comfort: every artificial viewpoint change (recenter at drive start, restart, car reset / reposition, the intro's
    // seat entry) happens behind black, so the world never jumps around the player. Drawn with the UI overlay shader
    // (no depth test) on a quad 0.2 m in front of the eyes - the only head-attached element.
    //  - Blink: cut to black, ~0.1 s hold, fade back in (instant resets).
    //  - FadeOut / FadeIn / SetBlack: eased fades for scripted transitions (the rig only moves while IsBlack).
    public class ScreenFade : MonoBehaviour
    {
        static ScreenFade inst;
        MeshRenderer quad; float alpha, target, rate = 2.5f;
        public static int Blinks { get; private set; }               // tests
        public static float Alpha => inst ? Mathf.Clamp01(inst.alpha) : 0f;
        public static bool IsBlack => inst && inst.alpha >= .999f;

        static ScreenFade Get(Transform head)
        {
            if (!head || !Application.isPlaying) return null;
            if (!inst) { inst = new GameObject("Screen fade").AddComponent<ScreenFade>(); }
            if (!inst.quad || inst.quad.transform.parent != head)
            {
                if (inst.quad) Destroy(inst.quad.gameObject);
                inst.quad = UiKit.Shape(head, "Screen fade quad", UiKit.RoundedRect(3.2f, 3.2f, .01f), Color.black, new Vector3(0, 0, .2f), 1000);
                var cam = head.GetComponent<Camera>(); if (cam && cam.nearClipPlane > .15f) cam.nearClipPlane = .05f;
            }
            return inst;
        }

        public static void Blink(Transform head, float fadeInSeconds = .4f)
        {
            var f = Get(head); if (!f) return;
            fadeInSeconds = Mathf.Max(.05f, fadeInSeconds);
            f.rate = 1f / fadeInSeconds; f.target = 0f;
            f.alpha = 1f + .1f / fadeInSeconds;                          // the excess above 1 is the hold at full black
            f.Apply();
            Blinks++;
        }

        public static void FadeOut(Transform head, float seconds) { var f = Get(head); if (!f) return; f.target = 1f; f.rate = 1f / Mathf.Max(.05f, seconds); }
        public static void FadeIn(Transform head, float seconds) { var f = Get(head); if (!f) return; f.target = 0f; f.rate = 1f / Mathf.Max(.05f, seconds); if (f.alpha > 1f) f.alpha = 1f; }
        public static void SetBlack(Transform head) { var f = Get(head); if (!f) return; f.alpha = 1f; f.target = 1f; f.Apply(); }

        void LateUpdate()
        {
            if (Mathf.Approximately(alpha, target) || (alpha <= 0f && target <= 0f)) return;
            alpha = Mathf.MoveTowards(alpha, target, Time.unscaledDeltaTime * rate);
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

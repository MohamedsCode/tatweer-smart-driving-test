using TMPro;
using UnityEngine;

namespace DesertDrive
{
    public enum HudTone { Info, Success, Low, Medium, High }

    // Driving-assistance overlay (speed limit, warnings, instruction progress) shown beyond the windscreen.
    // Placement: anchored to the CAR's heading (stable while driving, no face-locked jitter), positioned at the
    // smoothed head position. If the driver looks far to one side for a while, the overlay lazily follows, but
    // stays 40 degrees behind the gaze so mirror checks are never covered.
    [DefaultExecutionOrder(100)]
    public class VRHud : MonoBehaviour
    {
        public static VRHud Instance { get; private set; }
        public Transform head;
        public Transform vehicle;
        public float distance = 1.45f;
        [Header("Angles (degrees, relative to the car's forward axis at eye level)")]
        public Vector2 speedLimitAngles = new Vector2(-19f, 5f);
        public Vector2 progressAngles = new Vector2(19f, 5f);
        public Vector2 warningAngles = new Vector2(0f, 8.5f);
        public float followDeadZone = 40f, followSmoothing = 3f, positionSmoothing = 14f;

        Transform root, limitT, progressT, warnT;
        MeshRenderer limitRing, limitFace, limitHalo, warnBg, warnBar, progressBg;
        TextMeshPro limitText, limitCaption, warnText, progressTitle, progressBody;
        MeshRenderer[] dots;
        float yawOffset;
        Vector3 smoothedHead;
        bool initialised, drivingVisible;

        int limit = -1, overspeed;
        // Warning popup state: one at a time, highest priority wins, fade in/out.
        string warnMsg; HudTone warnTone; float warnUntil, warnAlpha; int warnPriority = -1;
        string pendingMsg; HudTone pendingTone; float pendingDuration; int pendingPriority = -1;

        void Awake()
        {
            Instance = this;
            Build();
        }

        void Build()
        {
            root = new GameObject("XR HUD").transform;
            root.SetParent(transform, false);

            // ---- speed limit roundel (upper left)
            limitT = Node("Speed limit", speedLimitAngles);
            limitHalo = UiKit.Shape(limitT, "Overspeed halo", UiKit.Disc(.078f), UiKit.WithAlpha(UiKit.High, 0), new Vector3(0, 0, .002f), 0);
            limitRing = UiKit.Shape(limitT, "Red ring", UiKit.Disc(.062f), new Color(.86f, .07f, .08f, 1), Vector3.zero, 1);
            limitFace = UiKit.Shape(limitT, "White face", UiKit.Disc(.049f), Color.white, new Vector3(0, 0, -.001f), 2);
            limitText = UiKit.Label(limitT, "Value", "", .042f, new Color(.05f, .05f, .06f), new Vector3(0, -.002f, -.002f), .11f, TextAlignmentOptions.Center, FontStyles.Bold, 3);
            limitCaption = UiKit.Label(limitT, "Caption", "SLOW DOWN", .016f, UiKit.High, new Vector3(0, -.088f, -.002f), .2f, TextAlignmentOptions.Center, FontStyles.Bold, 3);
            limitCaption.gameObject.SetActive(false);

            // ---- instruction progress (upper right)
            progressT = Node("Instruction progress", progressAngles);
            progressBg = UiKit.Shape(progressT, "Panel", UiKit.RoundedRect(.34f, .125f, .022f), UiKit.Panel, Vector3.zero, 0);
            progressTitle = UiKit.Label(progressT, "Title", "", .017f, UiKit.Accent, new Vector3(-.005f, .036f, -.002f), .3f, TextAlignmentOptions.Left, FontStyles.Bold, 3);
            progressBody = UiKit.Label(progressT, "Objective", "", .019f, UiKit.Text, new Vector3(-.005f, -.012f, -.002f), .3f, TextAlignmentOptions.Left, FontStyles.Normal, 3);
            dots = new MeshRenderer[5];
            for (int i = 0; i < 5; i++) dots[i] = UiKit.Shape(progressT, "Step " + (i + 1), UiKit.Disc(.0062f), UiKit.TextDim, new Vector3(.083f + i * .018f, .038f, -.002f), 2);

            // ---- warning popup (upper centre)
            warnT = Node("Warning", warningAngles);
            warnBg = UiKit.Shape(warnT, "Panel", UiKit.RoundedRect(.56f, .085f, .024f), UiKit.Panel, Vector3.zero, 0);
            warnBar = UiKit.Shape(warnT, "Priority bar", UiKit.RoundedRect(.012f, .055f, .006f), UiKit.High, new Vector3(-.255f, 0, -.001f), 1);
            warnText = UiKit.Label(warnT, "Message", "", .024f, UiKit.Text, new Vector3(.01f, -.001f, -.002f), .49f, TextAlignmentOptions.Center, FontStyles.Normal, 3);
            SetWarnAlpha(0);
            SetDrivingOverlayVisible(false);
        }

        Transform Node(string name, Vector2 ang)
        {
            var t = new GameObject(name).transform;
            t.SetParent(root, false);
            Quaternion dir = Quaternion.Euler(-ang.y, ang.x, 0);
            t.localPosition = dir * Vector3.forward * distance;
            t.localRotation = dir;
            return t;
        }

        // ------------------------------------------------------------------ public API
        public void SetDrivingOverlayVisible(bool on)
        {
            drivingVisible = on;
            limitT.gameObject.SetActive(on && limit > 0);
            progressT.gameObject.SetActive(on && progressTitle.text.Length > 0);
        }

        public void ClearAll()
        {
            warnMsg = null; pendingMsg = null; warnPriority = pendingPriority = -1; warnUntil = 0; SetWarnAlpha(0); warnAlpha = 0;
            overspeed = 0; limit = -1; limitT.gameObject.SetActive(false);
            progressTitle.text = ""; progressBody.text = "";
            for (int i = 0; i < 5; i++) UiKit.SetColor(dots[i], UiKit.TextDim);
            progressT.gameObject.SetActive(false);
        }

        public void SetSpeedLimit(int kmh, int overspeedLevel)
        {
            if (kmh != limit) { limit = kmh; limitText.text = kmh > 0 ? kmh.ToString() : ""; }
            overspeed = overspeedLevel;
            limitT.gameObject.SetActive(drivingVisible && limit > 0);
        }

        // states: 0 pending, 1 success, 2 failed; current = index of the active step (or -1)
        public void SetProgress(int current, int total, string objective, int[] states)
        {
            progressTitle.text = current >= 0 ? $"INSTRUCTION {current + 1} OF {total}" : "DRIVE COMPLETE";
            progressBody.text = objective;
            for (int i = 0; i < dots.Length; i++)
            {
                Color c = i < states.Length && states[i] == 1 ? UiKit.Success : i < states.Length && states[i] == 2 ? UiKit.High : i == current ? UiKit.Accent : new Color(.42f, .47f, .55f, 1);
                UiKit.SetColor(dots[i], c);
                dots[i].transform.localScale = Vector3.one * (i == current ? 1.35f : 1f);
            }
            progressT.gameObject.SetActive(drivingVisible);
        }

        public void ShowWarning(string message, HudTone tone, float seconds)
        {
            int pr = (int)tone;
            if (warnMsg != null && Time.time < warnUntil && pr < warnPriority)
            {
                // Lower priority while something more important is showing: keep only the latest one waiting.
                if (pr >= pendingPriority) { pendingMsg = message; pendingTone = tone; pendingDuration = seconds; pendingPriority = pr; }
                return;
            }
            if (warnMsg == message && Time.time < warnUntil) { warnUntil = Time.time + seconds; return; }
            warnMsg = message; warnTone = tone; warnPriority = pr; warnUntil = Time.time + Mathf.Max(2.5f, seconds);
            warnText.text = message;
            Color c = ToneColor(tone);
            UiKit.SetColor(warnBar, c);
        }

        public void ShowInfo(string message, float seconds = 3f) => ShowWarning(message, HudTone.Info, seconds);

        public static Color ToneColor(HudTone t) => t == HudTone.High ? UiKit.High : t == HudTone.Medium ? UiKit.Medium : t == HudTone.Success ? UiKit.Success : t == HudTone.Low ? UiKit.Low : UiKit.Accent;

        // ------------------------------------------------------------------ placement and animation
        void LateUpdate()
        {
            if (!head || !vehicle) return;
            float dt = Time.unscaledDeltaTime;
            Vector3 carFwd = Vector3.ProjectOnPlane(vehicle.forward, Vector3.up).normalized;
            Vector3 headFwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            float rel = headFwd.sqrMagnitude > 1e-4f ? Vector3.SignedAngle(carFwd, headFwd, Vector3.up) : 0;
            float target = Mathf.Abs(rel) > followDeadZone ? rel - Mathf.Sign(rel) * followDeadZone : 0;
            yawOffset = Mathf.Lerp(yawOffset, target, 1 - Mathf.Exp(-followSmoothing * dt));
            if (!initialised) { smoothedHead = head.position; initialised = true; }
            // Head position is followed tightly in car space (the car moves fast; lag would make the HUD swim).
            Vector3 headInCar = vehicle.InverseTransformPoint(head.position);
            Vector3 smoothedInCar = vehicle.InverseTransformPoint(smoothedHead);
            smoothedInCar = Vector3.Lerp(smoothedInCar, headInCar, 1 - Mathf.Exp(-positionSmoothing * dt));
            smoothedHead = vehicle.TransformPoint(smoothedInCar);
            root.SetPositionAndRotation(smoothedHead, Quaternion.LookRotation(Quaternion.AngleAxis(yawOffset, Vector3.up) * carFwd, Vector3.up));

            AnimateLimit();
            AnimateWarning(dt);
        }

        void AnimateLimit()
        {
            if (!limitT.gameObject.activeSelf) return;
            float pulse = overspeed > 0 ? .5f + .5f * Mathf.Sin(Time.unscaledTime * (overspeed == 2 ? 9f : 6f)) : 0;
            UiKit.SetColor(limitHalo, UiKit.WithAlpha(overspeed == 2 ? UiKit.High : UiKit.Medium, overspeed > 0 ? .35f + .45f * pulse : 0));
            limitT.localScale = Vector3.one * (overspeed > 0 ? 1.06f + .04f * pulse : 1f);
            limitText.color = overspeed > 0 ? new Color(.78f, .05f, .05f) : new Color(.05f, .05f, .06f);
            bool cap = overspeed > 0;
            if (limitCaption.gameObject.activeSelf != cap) limitCaption.gameObject.SetActive(cap);
            if (cap) limitCaption.color = overspeed == 2 ? UiKit.High : UiKit.Medium;
        }

        void AnimateWarning(float dt)
        {
            bool showing = warnMsg != null && Time.time < warnUntil;
            if (!showing && warnMsg != null && warnAlpha <= .01f)
            {
                warnMsg = null; warnPriority = -1;
                if (pendingMsg != null) { var m = pendingMsg; pendingMsg = null; int p = pendingPriority; pendingPriority = -1; ShowWarning(m, pendingTone, pendingDuration); }
            }
            float target = showing ? 1 : 0;
            warnAlpha = Mathf.MoveTowards(warnAlpha, target, dt / .25f);
            SetWarnAlpha(Mathf.SmoothStep(0, 1, warnAlpha));
            warnT.localScale = Vector3.one * (.96f + .04f * Mathf.SmoothStep(0, 1, warnAlpha));
        }

        void SetWarnAlpha(float a)
        {
            bool vis = a > .005f;
            if (warnT.gameObject.activeSelf != vis) warnT.gameObject.SetActive(vis);
            if (!vis) return;
            UiKit.SetColor(warnBg, UiKit.WithAlpha(UiKit.Panel, a));
            UiKit.SetColor(warnBar, UiKit.WithAlpha(ToneColor(warnTone), a));
            warnText.alpha = a;
        }
    }
}

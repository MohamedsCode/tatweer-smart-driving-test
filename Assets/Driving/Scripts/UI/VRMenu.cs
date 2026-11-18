using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using CommonUsages = UnityEngine.XR.CommonUsages;

namespace DesertDrive
{
    // Welcome / pause / results panels. Interaction: controller laser + trigger (either hand),
    // A / X to activate the highlighted button, thumbstick up/down to move the highlight,
    // desktop: mouse click, arrow keys / Tab and Enter. Works with Time.timeScale = 0 (pause).
    [DefaultExecutionOrder(110)]
    public class VRMenu : MonoBehaviour
    {
        public static VRMenu Instance { get; private set; }
        public DrivingSimulator simulator;
        public Transform head;
        public float distance = 1.25f;

        class Btn { public string label; public System.Action action; public Rect rect; public MeshRenderer bg; public TextMeshPro text; public bool primary; }
        Transform panel;
        readonly List<Btn> buttons = new List<Btn>();
        int focus;
        int hover = -1;
        LineRenderer laser; Transform cursor;
        bool triggerBefore, aBefore, stickBefore, kbBefore;
        public bool Visible => panel != null;
        public string CurrentPanel { get; private set; } = "";

        void Awake()
        {
            Instance = this;
            var lgo = new GameObject("Menu laser");
            lgo.transform.SetParent(transform, false);
            laser = lgo.AddComponent<LineRenderer>();
            laser.sharedMaterial = UiKit.PanelMaterial;
            laser.useWorldSpace = true; laser.positionCount = 2; laser.widthMultiplier = .0035f;
            laser.startColor = UiKit.WithAlpha(UiKit.Accent, .9f); laser.endColor = UiKit.WithAlpha(UiKit.Accent, .1f);
            laser.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            laser.enabled = false;
            cursor = UiKit.Shape(transform, "Menu cursor", UiKit.Disc(.007f), UiKit.Accent, Vector3.zero, 20).transform;
            cursor.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------ panels
        public void ShowWelcome()
        {
            Begin("Welcome", .96f, .72f, false);
            Text(UiKit.BrandCompany, .019f, UiKit.TextDim, new Vector2(0, .284f), .9f, FontStyles.Bold);
            Text(UiKit.BrandTitle, .046f, UiKit.Accent, new Vector2(0, .244f), .9f, FontStyles.Bold);
            Text(UiKit.BrandOfficial + "  ·  Abu Dhabi  ·  Nissan Patrol", .02f, UiKit.TextDim, new Vector2(0, .199f), .9f);
            Text("Complete <b>5 driving instructions</b> from your instructor.\nYou pass with <b>4 or more</b> successful instructions.", .025f, UiKit.Text, new Vector2(0, .13f), .86f);
            Text("<b>Right thumbstick</b>  steer\n<b>Right trigger</b>  accelerate\n<b>Left trigger</b>  brake\n<b>Right stick back</b> (stopped)  reverse",
                 .019f, UiKit.TextDim, new Vector2(-.215f, .015f), .42f, FontStyles.Normal, TextAlignmentOptions.TopLeft);
            Text("<b>X / Y</b>  left / right indicator\n<b>B</b> or <b>Menu</b>  pause\n<b>Hold right stick</b>  recenter seat\nDesktop: W A S D, Q / E, P, F",
                 .019f, UiKit.TextDim, new Vector2(.225f, .015f), .42f, FontStyles.Normal, TextAlignmentOptions.TopLeft);
            Button("Start Driving", () => simulator.StartFromWelcome(), new Vector2(0, -.15f), .42f, .072f, true);
            Button("Controller Tutorial", () => simulator.ReplayTutorial(), new Vector2(-.2f, -.235f), .34f, .054f);
            Button(SteeringLabel(), () => { simulator.ToggleSteeringMode(); ShowWelcome(); focus = 2; Refresh(); }, new Vector2(.2f, -.235f), .34f, .054f);
            Button("Recenter Seat", () => simulator.Recenter(), new Vector2(-.27f, -.305f), .25f, .05f);
            Button("Seat Up", () => simulator.AdjustSeat(new Vector3(0, .02f, 0)), new Vector2(0, -.305f), .2f, .05f);
            Button("Seat Down", () => simulator.AdjustSeat(new Vector3(0, -.02f, 0)), new Vector2(.24f, -.305f), .2f, .05f);
            focus = 0; Refresh();
        }

        public void ShowPause(string message = null)
        {
            Begin("Pause", .7f, .56f);
            Text("PAUSED", .042f, UiKit.Accent, new Vector2(0, .19f), .6f, FontStyles.Bold);
            Text(string.IsNullOrEmpty(message) ? "Take a breath. Resume when you are ready." : message, .022f, string.IsNullOrEmpty(message) ? UiKit.TextDim : UiKit.High, new Vector2(0, .125f), .62f);
            Button("Resume", () => simulator.ResumeSession(), new Vector2(0, .035f), .4f, .068f, true);
            Button("Restart Drive", () => simulator.RestartSession(), new Vector2(-.15f, -.06f), .28f, .06f);
            Button("New User", () => simulator.NewUser(), new Vector2(.15f, -.06f), .28f, .06f);
            Button("Recenter Seat", () => simulator.Recenter(), new Vector2(-.15f, -.145f), .28f, .06f);
            Button("Reset Car to Road", () => { simulator.ResetVehicleToRoad(); simulator.ResumeSession(); }, new Vector2(.15f, -.145f), .28f, .06f);
            Button(SteeringLabel(), () => { simulator.ToggleSteeringMode(); ShowPause(message); focus = 5; Refresh(); }, new Vector2(0, -.205f), .4f, .045f);
            focus = 0; Refresh();
        }

        public void ShowResults(string summary, bool passed)
        {
            Begin("Results", .9f, .72f);
            Text("DRIVE COMPLETE", .028f, UiKit.TextDim, new Vector2(0, .29f), .8f, FontStyles.Bold);
            Text(passed ? "SUCCESS" : "UNSUCCESSFUL", .058f, passed ? UiKit.Success : UiKit.High, new Vector2(0, .225f), .8f, FontStyles.Bold);
            Text(summary, .02f, UiKit.Text, new Vector2(0, .14f), .8f, FontStyles.Normal, TextAlignmentOptions.Top);
            Button("Restart Drive", () => simulator.RestartSession(), new Vector2(-.17f, -.285f), .3f, .068f, true);
            Button("New User", () => simulator.NewUser(), new Vector2(.17f, -.285f), .3f, .068f);
            focus = 0; Refresh();
        }

        string SteeringLabel() => simulator && simulator.Steering == SteeringMode.Tilt ? "Steering: Controller Tilt" : "Steering: Thumbstick";

        // ---- building API used by ControllerTutorial (same look and interaction as every other panel)
        public bool AllowDefaultActivate = true;
        public bool LaserClickEnabled = true;         // trigger clicks via the laser      // A / X / Enter activate the focused button without the laser
        public Transform BeginCustom(string name, float w, float h, float dist)
        {
            float d = distance; distance = dist;
            Begin(name, w, h);
            distance = d;
            AllowDefaultActivate = true;
            return panel;
        }
        public TextMeshPro AddText(string s, float h, Color c, Vector2 at, float width, FontStyles style = FontStyles.Normal, TextAlignmentOptions align = TextAlignmentOptions.Center)
            => Text(s, h, c, at, width, style, align);
        public void AddButton(string label, System.Action action, Vector2 at, float w, float h, bool primary = false) { Button(label, action, at, w, h, primary); focus = 0; Refresh(); }
        public void ClearButtons()
        {
            foreach (var b in buttons) { if (b.bg) Destroy(b.bg.gameObject); if (b.text) Destroy(b.text.gameObject); }
            buttons.Clear(); hover = -1; focus = 0;
        }

        public void Hide()
        {
            if (panel) Destroy(panel.gameObject);
            panel = null; buttons.Clear(); CurrentPanel = ""; AllowDefaultActivate = true; LaserClickEnabled = true;
            laser.enabled = false; cursor.gameObject.SetActive(false);
        }

        void Begin(string name, float w, float h, bool brandFooter = true)
        {
            Hide();
            CurrentPanel = name;
            panel = new GameObject("Menu: " + name).transform;
            panel.SetParent(transform, false);
            Place();
            UiKit.Shape(panel, "Shadow", UiKit.RoundedRect(w + .03f, h + .03f, .05f), new Color(0, 0, 0, .35f), new Vector3(0, -.004f, .003f), 0);
            UiKit.Shape(panel, "Panel", UiKit.RoundedRect(w, h, .04f), UiKit.Panel, Vector3.zero, 1);
            UiKit.Shape(panel, "Accent", UiKit.RoundedRect(w * .22f, .006f, .003f), UiKit.Accent, new Vector3(0, h / 2 - .022f, -.001f), 2);
            if (brandFooter) Text(UiKit.BrandCompany + "  " + UiKit.BrandTitle, .012f, UiKit.TextDim, new Vector2(0, -h / 2 + .022f), w * .9f, FontStyles.Bold);
        }

        void Place()
        {
            var car = simulator ? simulator.transform : transform;
            Vector3 eye = head ? head.position : car.position + Vector3.up * 1.6f;
            Vector3 fwd = Vector3.ProjectOnPlane(car.forward, Vector3.up).normalized;
            Quaternion rot = Quaternion.LookRotation(fwd, Vector3.up) * Quaternion.Euler(4, 0, 0);
            panel.SetPositionAndRotation(eye + rot * Vector3.forward * distance, rot);
        }

        TextMeshPro Text(string s, float h, Color c, Vector2 at, float width, FontStyles style = FontStyles.Normal, TextAlignmentOptions align = TextAlignmentOptions.Center)
        {
            var t = UiKit.Label(panel, "Text", s, h, c, new Vector3(at.x, at.y, -.002f), width, align, style, 5);
            t.rectTransform.sizeDelta = new Vector2(width, h * 8);
            if (align == TextAlignmentOptions.TopLeft || align == TextAlignmentOptions.Top) t.rectTransform.pivot = new Vector2(.5f, 1f);
            return t;
        }

        void Button(string label, System.Action action, Vector2 at, float w, float h, bool primary = false)
        {
            var b = new Btn { label = label, action = action, rect = new Rect(at.x - w / 2, at.y - h / 2, w, h), primary = primary };
            b.bg = UiKit.Shape(panel, "Button " + label, UiKit.RoundedRect(w, h, h * .32f), UiKit.Button, new Vector3(at.x, at.y, -.001f), 3);
            b.text = UiKit.Label(panel, "Label " + label, label, h * .34f, UiKit.Text, new Vector3(at.x, at.y - h * .02f, -.003f), w, TextAlignmentOptions.Center, FontStyles.Bold, 6);
            buttons.Add(b);
        }

        void Refresh()
        {
            for (int i = 0; i < buttons.Count; i++)
            {
                var b = buttons[i];
                bool hot = i == (hover >= 0 ? hover : focus);
                UiKit.SetColor(b.bg, hot ? UiKit.ButtonHot : b.primary ? new Color(.22f, .26f, .33f, .97f) : UiKit.Button);
                b.text.color = hot ? new Color(.08f, .09f, .1f) : UiKit.Text;
                b.bg.transform.localScale = Vector3.one * (hot ? 1.04f : 1f);
            }
        }

        // ------------------------------------------------------------------ input
        void Update()
        {
            if (!panel) return;
            int prevHover = hover;
            hover = -1;
            bool click = false;

            // Controller lasers (either hand).
            var origin = head ? head.parent : null;
            laser.enabled = false; cursor.gameObject.SetActive(false);
            foreach (var node in new[] { XRNode.RightHand, XRNode.LeftHand })
            {
                var dev = InputDevices.GetDeviceAtXRNode(node);
                if (!dev.isValid || !origin) continue;
                if (!dev.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 p) || !dev.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion q)) continue;
                Vector3 wp = origin.TransformPoint(p);
                Vector3 wd = origin.rotation * q * Quaternion.Euler(30, 0, 0) * Vector3.forward;  // Touch controllers point ~30 deg down
                if (Hit(new Ray(wp, wd), out int idx, out Vector3 at))
                {
                    laser.enabled = true; laser.SetPosition(0, wp); laser.SetPosition(1, at);
                    cursor.gameObject.SetActive(true); cursor.SetPositionAndRotation(at - panel.forward * .004f, panel.rotation);
                    if (idx >= 0) hover = idx;
                    dev.TryGetFeatureValue(CommonUsages.trigger, out float trig);
                    bool down = trig > .6f;
                    if (down && !triggerBefore && idx >= 0 && LaserClickEnabled) click = true;
                    triggerBefore = down;
                    break;
                }
            }

            // Desktop mouse.
            var mouse = Mouse.current; var cam = Camera.main;
            if (mouse != null && cam && !XRSettings.isDeviceActive)
            {
                if (Hit(cam.ScreenPointToRay(mouse.position.ReadValue()), out int idx, out _) && idx >= 0)
                {
                    hover = idx;
                    if (mouse.leftButton.wasPressedThisFrame) click = true;
                }
            }

            // Buttons / thumbsticks / keyboard move and activate the focus.
            var inp = DriverInput.Instance;
            bool a = inp && inp.A, x = inp && inp.X;
            Vector2 sr = inp ? inp.RightStick : Vector2.zero, sl = inp ? inp.LeftStick : Vector2.zero;
            float sy = Mathf.Abs(sr.y) > Mathf.Abs(sl.y) ? sr.y : sl.y;
            bool stick = Mathf.Abs(sy) > .6f;
            if (stick && !stickBefore && AllowDefaultActivate) MoveFocus(sy > 0 ? -1 : 1);
            stickBefore = stick;
            var k = Keyboard.current;
            if (k != null)
            {
                if (k.downArrowKey.wasPressedThisFrame || k.tabKey.wasPressedThisFrame || k.rightArrowKey.wasPressedThisFrame) MoveFocus(1);
                if (k.upArrowKey.wasPressedThisFrame || k.leftArrowKey.wasPressedThisFrame) MoveFocus(-1);
            }
            bool kb = k != null && k.spaceKey.isPressed;
            bool act = AllowDefaultActivate && (a || x || kb) && !(aBefore || kbBefore);
            aBefore = a || x; kbBefore = kb;

            if (hover != prevHover) { if (hover >= 0) focus = hover; Refresh(); }
            int target = click ? hover : act ? focus : -1;
            if (target >= 0 && target < buttons.Count) { var action = buttons[target].action; action?.Invoke(); }
        }

        void MoveFocus(int d) { if (buttons.Count == 0) return; focus = (focus + d + buttons.Count) % buttons.Count; hover = -1; Refresh(); }

        bool Hit(Ray ray, out int idx, out Vector3 at)
        {
            idx = -1; at = Vector3.zero;
            if (!panel) return false;
            var plane = new Plane(-panel.forward, panel.position);
            if (!plane.Raycast(ray, out float d) || d > 4f) return false;
            at = ray.GetPoint(d);
            Vector3 l = panel.InverseTransformPoint(at);
            if (Mathf.Abs(l.x) > .6f || Mathf.Abs(l.y) > .45f) return false;
            for (int i = 0; i < buttons.Count; i++) if (buttons[i].rect.Contains(new Vector2(l.x, l.y))) { idx = i; break; }
            return true;
        }

        // Editor self-test hook: activate a button by its label.
        public bool TestPress(string label)
        {
            foreach (var b in buttons) if (b.label == label) { b.action?.Invoke(); return true; }
            return false;
        }
    }
}

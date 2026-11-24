using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using CommonUsages = UnityEngine.XR.CommonUsages;

namespace Tatweer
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

        class Btn { public string label; public System.Action action; public Rect rect; public MeshRenderer bg, edge; public TextMeshPro text; public bool primary; }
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
            // Controls are taught in the controller tutorial; seat adjustment lives in Settings.
            Begin("Welcome", .8f, .5f, false, false);
            UiKit.Logo(panel, .19f, new Vector3(0, .148f, -.002f), 5);
            var title = Text("Smart Driving Test", .028f, UiKit.Text, new Vector2(0, .01f), .76f, FontStyles.Bold);
            title.enableWordWrapping = false;
            Text("Five instructions \u00b7 Pass with four", .0175f, UiKit.TextDim, new Vector2(0, -.035f), .76f).enableWordWrapping = false;
            Button("Start Driving", () => simulator.StartFromWelcome(), new Vector2(0, -.105f), .36f, .066f, true);
            Button("Controller Tutorial", () => simulator.ReplayTutorial(), new Vector2(-.13f, -.19f), .245f, .056f);
            Button("Settings", () => ShowSettings(false), new Vector2(.13f, -.19f), .245f, .056f);
            focus = 0; Refresh();
        }

        // Final tutorial card: one message, one action.
        public void ShowReady(System.Action start)
        {
            Begin("Tutorial", .6f, .3f, false);
            var t = Text("Ready", .028f, UiKit.Text, new Vector2(0, .095f), .56f, FontStyles.Bold);
            t.enableWordWrapping = false;
            // two key rows: key on the left, action on the right
            Text("B", .0175f, UiKit.Text, new Vector2(-.11f, .042f), .2f, FontStyles.Bold, TextAlignmentOptions.Right).enableWordWrapping = false;
            Text("Pause", .0175f, UiKit.TextDim, new Vector2(.12f, .042f), .2f, FontStyles.Normal, TextAlignmentOptions.Left).enableWordWrapping = false;
            Text("Hold right stick", .0175f, UiKit.Text, new Vector2(-.11f, .008f), .2f, FontStyles.Bold, TextAlignmentOptions.Right).enableWordWrapping = false;
            Text("Recenter", .0175f, UiKit.TextDim, new Vector2(.12f, .008f), .2f, FontStyles.Normal, TextAlignmentOptions.Left).enableWordWrapping = false;
            Button("Start Driving", start, new Vector2(0, -.075f), .32f, .068f, true);
            AllowDefaultActivate = true;
            focus = 0; Refresh();
        }

        // Comfort and accessibility settings (persisted in PlayerPrefs).
        public void ShowSettings(bool fromPause)
        {
            Begin("Settings", .7f, .84f);
            Text("Settings", .028f, UiKit.Text, new Vector2(0, .315f), .6f, FontStyles.Bold);
            var grab = SteeringWheelGrab.Instance; var hap = HapticsManager.Instance; var amb = AmbientAudio.Instance;
            int f = focus;
            Button(SteeringLabel(), () => { simulator.ToggleSteeringMode(); ShowSettings(fromPause); focus = 0; Refresh(); }, new Vector2(0, .215f), .5f, .056f);
            Button("Wheel Reach Assist: " + (grab && grab.reachAssist ? "On" : "Off"), () => { if (grab) grab.SetReachAssist(!grab.reachAssist); ShowSettings(fromPause); focus = 1; Refresh(); }, new Vector2(0, .145f), .5f, .056f);
            Button("Controller Vibration: " + (hap == null || hap.Enabled ? "On" : "Off"), () => { if (hap) hap.SetEnabled(!hap.Enabled); ShowSettings(fromPause); focus = 2; Refresh(); }, new Vector2(0, .075f), .5f, .056f);
            Button("City Ambience: " + (amb ? amb.LevelName : "Normal"), () => { if (amb) amb.CycleLevel(); ShowSettings(fromPause); focus = 3; Refresh(); }, new Vector2(0, .005f), .5f, .056f);
            var vig = ComfortVignette.Instance;
            Button("Comfort Vignette: " + (vig ? vig.LevelName : "Normal"), () => { if (vig) vig.CycleLevel(); ShowSettings(fromPause); focus = 4; Refresh(); }, new Vector2(0, -.065f), .5f, .056f);
            Text("Seat", .0135f, UiKit.TextDim, new Vector2(0, -.115f), .5f, FontStyles.Bold);
            Button("Lower", () => simulator.AdjustSeat(new Vector3(0, -.02f, 0)), new Vector2(-.17f, -.162f), .155f, .056f);
            Button("Raise", () => simulator.AdjustSeat(new Vector3(0, .02f, 0)), new Vector2(0, -.162f), .155f, .056f);
            Button("Recenter", () => simulator.Recenter(), new Vector2(.17f, -.162f), .155f, .056f);
            Button("Back", () => { if (fromPause) ShowPause(); else ShowWelcome(); }, new Vector2(0, -.25f), .3f, .062f, true);
            Text(Credits, .011f, UiKit.TextDim, new Vector2(0, -.322f), .64f);
        }

        public void ShowPause(string message = null)
        {
            bool msg = !string.IsNullOrEmpty(message);
            // the message wraps under the title; the panel grows by its measured height (never overlaps)
            float mh = msg ? MeasureHeight(message, .019f, .44f) : 0f;
            float h = msg ? .44f + mh + .03f : .44f, top = h / 2;
            Begin("Pause", .5f, h);
            Text("Paused", .028f, UiKit.Text, new Vector2(0, top - .075f), .44f, FontStyles.Bold);
            float y = top - .155f;
            if (msg) { Text(message, .019f, UiKit.High, new Vector2(0, top - .112f), .44f, FontStyles.Normal, TextAlignmentOptions.Top); y -= mh + .03f; }
            Button("Resume", () => simulator.ResumeSession(), new Vector2(0, y), .34f, .066f, true);
            Button("Restart", () => simulator.RestartSession(), new Vector2(-.0875f, y - .088f), .165f, .058f);
            Button("Settings", () => ShowSettings(true), new Vector2(.0875f, y - .088f), .165f, .058f);
            Button("Exit to Menu", () => simulator.ExitToMenu(), new Vector2(0, y - .163f), .34f, .058f);
            focus = 0; Refresh();
        }

        // ---- driving assessment card (animated reveal: card, score ring, badge, instruction rows)
        MeshRenderer resRing; TextMeshPro resScore, resBadge; MeshRenderer resBadgeBg; Transform resCard;
        readonly System.Collections.Generic.List<Transform> resRows = new System.Collections.Generic.List<Transform>();
        float resT; int resOk, resTotal; bool resPassed; Mesh resArc;

        public void ShowResults(string summary, bool passed)
        {
            var im = InstructionManager.Instance;
            resTotal = im && im.route ? im.route.steps.Length : 5;
            resOk = 0; if (im) foreach (var r in im.Results) if (r == InstructionResult.Successful) resOk++;
            resPassed = passed; resT = 0; resRows.Clear();
            Begin("Results", 1.0f, .8f);
            resCard = panel;
            Text("Your result", .026f, UiKit.Text, new Vector2(0, .335f), .7f, FontStyles.Bold);
            // score ring (left column)
            Vector2 rc = new Vector2(-.3f, .09f);
            UiKit.Shape(panel, "Ring track", UiKit.Ring(.1f, .118f, 72), UiKit.Raised, new Vector3(rc.x, rc.y, -.001f), 3);
            resArc = new Mesh { name = "Score arc" };
            resRing = UiKit.Shape(panel, "Ring fill", resArc, passed ? UiKit.Success : UiKit.High, new Vector3(rc.x, rc.y, -.002f), 4);
            resScore = Text("0/" + resTotal, .05f, UiKit.Text, new Vector2(rc.x, rc.y + .02f), .22f, FontStyles.Bold);
            Text("instructions", .014f, UiKit.TextDim, new Vector2(rc.x, rc.y - .05f), .22f);   // clear of the slash descender
            // outcome as a word in its status colour (no pill badge)
            resBadgeBg = UiKit.Shape(panel, "Badge", UiKit.RoundedRect(.3f, .055f, .01f), Color.clear, new Vector3(rc.x, rc.y - .17f, -.002f), 4);
            resBadge = Text(passed ? "Passed" : "Not passed", .026f, passed ? UiKit.Success : UiKit.High, new Vector2(rc.x, rc.y - .172f), .3f, FontStyles.Bold);
            resBadgeBg.transform.localScale = Vector3.zero; resBadge.alpha = 0;
            // instruction rows (right column)
            for (int i = 0; i < resTotal; i++)
            {
                bool ok = im && im.Results[i] == InstructionResult.Successful;
                var row = new GameObject("Row " + i).transform; row.SetParent(panel, false); row.localPosition = new Vector3(0f, .23f - i * .085f, 0);
                UiKit.Shape(row, "Row bg", UiKit.RoundedRect(.54f, .072f, .01f), UiKit.Raised, new Vector3(.22f, 0, -.001f), 3);
                UiKit.Shape(row, "Icon", UiKit.Disc(.018f), ok ? UiKit.Success : UiKit.High, new Vector3(-.02f, 0, -.002f), 4);
                UiKit.Shape(row, "Icon mark", ok ? UiKit.Tick(.03f) : UiKit.Cross(.026f), new Color(.11f, .13f, .16f), new Vector3(-.02f, 0, -.003f), 5);
                string title = im && im.route ? im.route.steps[i].title : "Instruction " + (i + 1);
                string reason = ok || !im ? "" : ShortReason(im.Reasons[i]);
                // one line each, inside the row: title (and a reason of a few words, only for a failed step)
                var tl = UiKit.Label(row, "Title", Capitalise(title), .0165f, UiKit.Text, new Vector3(.245f, reason.Length > 0 ? .011f : 0, -.003f), .45f, TextAlignmentOptions.Left, FontStyles.Bold, 6);
                tl.enableWordWrapping = false; tl.overflowMode = TextOverflowModes.Truncate;
                if (reason.Length > 0) { var rl = UiKit.Label(row, "Reason", reason, .0135f, UiKit.TextDim, new Vector3(.245f, -.016f, -.003f), .45f, TextAlignmentOptions.Left, FontStyles.Normal, 6); rl.enableWordWrapping = false; }
                row.localScale = Vector3.zero;
                resRows.Add(row);
            }
            // personalised feedback
            string fb;
            var vmR = RoadRules.DrivingViolationManager.Instance;
            int serious = vmR ? vmR.records.Count(r => r.severity == RoadRules.Severity.Serious) : 0;
            int faults = vmR ? vmR.records.Count : 0;
            if (resOk == resTotal && faults == 0) fb = "Every instruction completed safely.";
            else if (resOk == resTotal && serious == 0) fb = "All instructions completed \u00b7 review the road-rule notes below.";
            else if (resOk == resTotal) fb = serious == 1 ? "All instructions completed, but a serious violation was recorded." : $"All instructions completed, but {serious} serious violations were recorded.";
            else if (passed) fb = "Next time: " + FirstFailed(im);
            else fb = "Review the steps marked red, then try again.";
            Text(fb, .017f, UiKit.Text, new Vector2(0, -.205f), .9f, FontStyles.Normal);
            if (vmR) Text(vmR.ShortSummary(), .0135f, vmR.records.Count == 0 ? UiKit.TextDim : UiKit.Medium, new Vector2(0, -.243f), .9f, FontStyles.Normal);
            Button("Restart", () => simulator.RestartSession(), new Vector2(-.17f, -.31f), .3f, .066f, true);
            Button("New User", () => simulator.NewUser(), new Vector2(.17f, -.31f), .3f, .066f);
            panel.localScale = Vector3.one * .92f * MenuScale;
            focus = 0; Refresh();
            UpdateArc(0);
        }

        static string Capitalise(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpper(s[0]) + s.Substring(1);
        // a failed step's reason in a few words (the full sentence stays in the instruction log)
        static string ShortReason(string r)
        {
            r = (r ?? "").ToLowerInvariant();
            if (r.Contains("time ran out")) return "Timed out";
            if (r.Contains("red")) return "Crossed on red";
            if (r.Contains("give way") || r.Contains("pedestrian") || r.Contains("yield")) return "Didn't give way";
            if (r.Contains("stop")) return "Didn't stop fully";
            if (r.Contains("wrong") || r.Contains("turn")) return "Wrong turn";
            if (r.Contains("lane")) return "Wrong lane";
            if (r.Contains("speed") || r.Contains("fast")) return "Too fast";
            return "Not completed";
        }
        static string FirstFailed(InstructionManager im)
        {
            if (im) for (int i = 0; i < im.Results.Length; i++) if (im.Results[i] != InstructionResult.Successful) return im.route.steps[i].title.ToLower();
            return "smooth control";
        }
        static System.Collections.Generic.IEnumerable<string> AllFailed(InstructionManager im)
        {
            if (im) for (int i = 0; i < im.Results.Length; i++) if (im.Results[i] != InstructionResult.Successful) yield return im.route.steps[i].title.ToLower();
        }

        void UpdateArc(float fraction)
        {
            if (!resArc) return;
            const float r0 = .1f, r1 = .118f; int seg = Mathf.Max(1, Mathf.CeilToInt(72 * fraction));
            var v = new System.Collections.Generic.List<Vector3>(); var c = new System.Collections.Generic.List<Color>(); var t = new System.Collections.Generic.List<int>();
            for (int i = 0; i <= seg; i++)
            {
                float a = Mathf.PI / 2 - fraction * Mathf.PI * 2 * i / seg;      // clockwise from 12 o'clock
                var d = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0);
                v.Add(d * r0); v.Add(d * r1); c.Add(Color.white); c.Add(Color.white);
                if (i < seg) { int k = i * 2; t.AddRange(new[] { k, k + 2, k + 1, k + 1, k + 2, k + 3 }); }
            }
            resArc.Clear(); resArc.SetVertices(v); resArc.SetColors(c); resArc.SetTriangles(t, 0); resArc.RecalculateBounds();
        }

        // card reveal animation (unscaled time, subtle)
        void AnimateResults()
        {
            if (CurrentPanel != "Results" || !resCard) return;
            resT += Time.unscaledDeltaTime;
            float e(float start, float len) => Mathf.SmoothStep(0, 1, Mathf.Clamp01((resT - start) / len));
            resCard.localScale = Vector3.one * Mathf.Lerp(.92f, 1f, e(0, .35f)) * MenuScale;
            float fill = e(.4f, 1.2f) * resOk / Mathf.Max(1, resTotal);
            UpdateArc(Mathf.Max(.0001f, fill));
            resScore.text = Mathf.RoundToInt(fill * resTotal) + "/" + resTotal;
            float b = e(1.7f, .3f);
            resBadgeBg.transform.localScale = new Vector3(b, b, 1);
            resBadge.alpha = b;
            for (int i = 0; i < resRows.Count; i++) { float r = e(.5f + i * .18f, .3f); resRows[i].localScale = new Vector3(1, r, 1); }
        }

        // 3D model credits (CC BY 4.0 requires attribution wherever the app is shown).
        public const string Credits = "3D models: \"Toyota Camry 40\" by mamont nikita, \"Low Poly Game Ready Nissan Patrol Car\" by costoWRLD, \"Casual Man Character\" by Bogdan Streletskiy (CC BY 4.0, Sketchfab). \"Volkswagen Jetta GLI (2025)\" by geyges (Sketchfab).";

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
            foreach (var b in buttons) { if (b.bg) Destroy(b.bg.gameObject); if (b.edge) Destroy(b.edge.gameObject); if (b.text) Destroy(b.text.gameObject); }
            buttons.Clear(); hover = -1; focus = 0;
        }

        public void Hide()
        {
            if (panel) Destroy(panel.gameObject);
            panel = null; buttons.Clear(); CurrentPanel = ""; AllowDefaultActivate = true; LaserClickEnabled = true;
            laser.enabled = false; cursor.gameObject.SetActive(false);
        }

        Vector2 panelSize;   // authored size of the open panel (layout checks)
        void Begin(string name, float w, float h, bool brandFooter = true, bool accentBar = true)
        {
            panelSize = new Vector2(w, h);
            Hide();
            CurrentPanel = name;
            panelOpenedAt = Time.unscaledTime;
            // a new panel needs a fresh press: a trigger / A / X already held (braking, pausing) must not click it
            triggerBefore = true;
            var inpB = DriverInput.Instance; aBefore = inpB && (inpB.A || inpB.X);
            kbBefore = Keyboard.current != null && Keyboard.current.spaceKey.isPressed;
            panel = new GameObject("Menu: " + name).transform;
            panel.SetParent(transform, false);
            Place();
            // flat graphite panel with a hairline (no shadow, glow, accent bar or repeated brand footer)
            UiKit.Shape(panel, "Edge", UiKit.RoundedRect(w + .003f, h + .003f, .0175f), UiKit.PanelEdge, new Vector3(0, 0, .001f), 1);
            UiKit.Shape(panel, "Panel", UiKit.RoundedRect(w, h, .016f), UiKit.Panel, Vector3.zero, 2);
        }

        // All menu panels (text, buttons and spacing together) are drawn 20% larger than their authored size, so they
        // read comfortably in the headset; proportions are unchanged and laser hit-testing works in panel space.
        public const float MenuScale = 1.2f;

        void Place()
        {
            var car = simulator ? simulator.transform : transform;
            Vector3 eye = head ? head.position : car.position + Vector3.up * 1.6f;
            // centred on where the user is looking when the panel opens (falls back to the car's heading)
            Vector3 fwd = head ? Vector3.ProjectOnPlane(head.forward, Vector3.up) : Vector3.zero;
            if (fwd.sqrMagnitude < .01f) fwd = Vector3.ProjectOnPlane(car.forward, Vector3.up);
            fwd.Normalize();
            Quaternion rot = Quaternion.LookRotation(fwd, Vector3.up) * Quaternion.Euler(-5, 0, 0);   // a little above eye level: clear of the wheel and dash
            panel.SetPositionAndRotation(eye + rot * Vector3.forward * distance, rot);
            panel.localScale = Vector3.one * MenuScale;
        }

        // wrapped height of a block of copy at the given cap height and width (panel sizing before the panel exists)
        float MeasureHeight(string s, float h, float width)
        {
            var t = UiKit.Label(transform, "measure", s, h, UiKit.Text, Vector3.zero, width);
            t.rectTransform.sizeDelta = new Vector2(width, 10f);
            float ph = t.GetPreferredValues(s, width, 0).y;
            Destroy(t.gameObject);
            return ph;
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
            b.edge = UiKit.Shape(panel, "Button edge " + label, UiKit.RoundedRectOutline(w, h, .01f, .0022f), Color.clear, new Vector3(at.x, at.y, -.0012f), 5);
            b.bg = UiKit.Shape(panel, "Button " + label, UiKit.RoundedRect(w, h, .01f), UiKit.Button, new Vector3(at.x, at.y, -.001f), 4);
            b.text = UiKit.Label(panel, "Label " + label, label, h * (primary ? .3f : .3f), UiKit.Text, new Vector3(at.x, at.y - h * .02f, -.003f), w, TextAlignmentOptions.Center, primary ? FontStyles.Bold : FontStyles.Normal, 6);
            buttons.Add(b);
        }

        void Refresh()
        {
            for (int i = 0; i < buttons.Count; i++)
            {
                var b = buttons[i];
                bool hot = i == (hover >= 0 ? hover : focus);
                if (b.primary) UiKit.SetColor(b.bg, hot ? UiKit.BrandLightBlue : UiKit.BrandBlue);
                else UiKit.SetColor(b.bg, hot ? new Color(1, 1, 1, .16f) : new Color(1, 1, 1, .045f));
                if (b.edge) UiKit.SetColor(b.edge, b.primary ? Color.clear : hot ? UiKit.Accent : new Color(1, 1, 1, .16f));
                b.text.color = UiKit.Text;
                float sc = hot ? 1.03f : 1f;
                b.bg.transform.localScale = Vector3.one * sc; if (b.edge) b.edge.transform.localScale = Vector3.one * sc;
            }
        }

        // ------------------------------------------------------------------ input
        void Update()
        {
            if (!panel) return;
            AnimateResults();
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
                    if (idx >= 0) { hover = idx; hoverNode = node; }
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

            if (hover != prevHover)
            {
                if (hover >= 0)
                {
                    focus = hover;
                    UiKit.PlayUiSound(false);
                    if (laser.enabled && HapticsManager.Instance) HapticsManager.Instance.Pulse(hoverNode, HapticsManager.Kind.UiHover);
                }
                Refresh();
            }
            // a panel ignores activation for its first 0.15 s: a button pressed together with the one that opened it
            // (B + A, trigger held while pausing) never selects anything on the new panel
            if (Time.unscaledTime - panelOpenedAt < .15f) { click = false; act = false; }
            int target = click ? hover : act ? focus : -1;
            if (target >= 0 && target < buttons.Count)
            {
                var action = buttons[target].action;
                if (HapticsManager.Instance) HapticsManager.Instance.PulseBoth(HapticsManager.Kind.UiSelect);
                UiKit.PlayUiSound(true);
                action?.Invoke();
            }
        }

        XRNode hoverNode = XRNode.RightHand;
        public bool RightLaserOnButton => hover >= 0 && hoverNode == XRNode.RightHand && panel;   // right trigger would click it
        float panelOpenedAt = -9f;

        void MoveFocus(int d) { if (buttons.Count == 0) return; focus = (focus + d + buttons.Count) % buttons.Count; hover = -1; UiKit.PlayUiSound(false); Refresh(); }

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

        // ------------------------------------------------------------------ layout verification (editor tests)
        // Every visible label of the open panel must stay inside the panel (8 mm margin) and every button label inside its
        // button, with no two labels overlapping. Returns a list of problems (empty when the layout is clean).
        public System.Collections.Generic.List<string> TestLayoutProblems()
        {
            var problems = new System.Collections.Generic.List<string>();
            if (!panel) { problems.Add("no panel open"); return problems; }
            var boxes = new System.Collections.Generic.List<(TextMeshPro t, Rect r)>();
            foreach (var t in panel.GetComponentsInChildren<TextMeshPro>(false))
            {
                if (string.IsNullOrWhiteSpace(t.text) || !t.enabled || t.alpha < .05f) continue;
                t.ForceMeshUpdate();
                var tb = t.textBounds; if (tb.size.x <= 0) continue;
                Vector3 a = panel.InverseTransformPoint(t.transform.TransformPoint(tb.min));   // panel space = authored units
                Vector3 c = panel.InverseTransformPoint(t.transform.TransformPoint(tb.max));
                var r = Rect.MinMaxRect(Mathf.Min(a.x, c.x), Mathf.Min(a.y, c.y), Mathf.Max(a.x, c.x), Mathf.Max(a.y, c.y));
                boxes.Add((t, r));
                const float m = .008f;
                if (r.xMin < -panelSize.x / 2 + m || r.xMax > panelSize.x / 2 - m || r.yMin < -panelSize.y / 2 + m || r.yMax > panelSize.y / 2 - m)
                    problems.Add($"{CurrentPanel}: '{Short(t.text)}' outside the panel ({r.xMin:0.000}..{r.xMax:0.000}, {r.yMin:0.000}..{r.yMax:0.000} vs +-{panelSize.x / 2:0.000}, +-{panelSize.y / 2:0.000})");
                foreach (var btn in buttons)
                    if (btn.text == t)
                    {
                        var br = btn.rect; const float bm = .006f;
                        if (r.xMin < br.xMin + bm || r.xMax > br.xMax - bm || r.yMin < br.yMin + bm * .5f || r.yMax > br.yMax - bm * .5f)
                            problems.Add($"{CurrentPanel}: button label '{Short(t.text)}' does not fit its button ({r.width:0.000} x {r.height:0.000} in {br.width:0.000} x {br.height:0.000})");
                    }
            }
            for (int i = 0; i < boxes.Count; i++)
                for (int j = i + 1; j < boxes.Count; j++)
                {
                    var o = boxes[i].r; var q = boxes[j].r;
                    float ox = Mathf.Min(o.xMax, q.xMax) - Mathf.Max(o.xMin, q.xMin), oy = Mathf.Min(o.yMax, q.yMax) - Mathf.Max(o.yMin, q.yMin);
                    if (ox > .002f && oy > .002f) problems.Add($"{CurrentPanel}: '{Short(boxes[i].t.text)}' overlaps '{Short(boxes[j].t.text)}'");
                }
            return problems;
        }
        static string Short(string s) { s = s.Replace("\n", " "); return s.Length > 40 ? s.Substring(0, 40) + "..." : s; }
    }
}

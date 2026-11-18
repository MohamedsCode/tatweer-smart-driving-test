using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.XR;

namespace DesertDrive
{
    // Interactive controller onboarding shown before each user's first drive (replayable from the welcome menu).
    // Real Meta Quest 2 Touch controller models (Meta XR Core SDK, Oculus SDK License) are displayed ~1.7 m ahead;
    // their thumbstick / trigger / button bones animate to demonstrate each control and then mirror the player's
    // real input. Every step waits for the player to perform the input; the car stays parked throughout.
    [DefaultExecutionOrder(120)]
    public class ControllerTutorial : MonoBehaviour
    {
        public static ControllerTutorial Instance { get; private set; }
        public DrivingSimulator simulator;
        public GameObject leftControllerPrefab, rightControllerPrefab;
        public Material controllerMaterial;
        public Mesh steeringWheelMesh;
        public Material steeringWheelMaterial;
        public float distance = 1.7f;
        public float controllerScale = 3.2f;

        public bool Active { get; private set; }
        public int Step { get; private set; } = -1;    // 0 steer, 1 accelerate, 2 brake, 3 indicators, 4 summary
        public bool[] Done { get; } = new bool[4];

        const string DoneMark = "<color=#4DD685>done</color>", TodoMark = "○";
        MeshRenderer checkMark;
        static readonly string[] StepNames = { "Steering", "Accelerate", "Brake", "Indicators", "Start" };
        const float W = 1.24f, H = .76f;

        Transform panel, content, left, right, centre, wheel, gauge, gaugeFill, arrowL, arrowR, highlight, highlight2;
        TextMeshPro title, body, status, label, label2, check;
        MeshRenderer gaugeFillR, arrowLR, arrowRR, highlightR, highlight2R;
        readonly MeshRenderer[] chipDots = new MeshRenderer[5];
        readonly Dictionary<string, Transform> lb = new Dictionary<string, Transform>(), rb = new Dictionary<string, Transform>();
        readonly Dictionary<Transform, Vector3> restPos = new Dictionary<Transform, Vector3>();
        readonly Dictionary<Transform, Quaternion> restRot = new Dictionary<Transform, Quaternion>();
        Quaternion leftTarget, rightTarget;
        Quaternion leftFace, rightFace, leftSide, rightSide;   // measured from each model's own bones
        float stepTime, holdTime, doneAt = -1;
        bool sawLeft, sawRight, sawX, sawY;
        AudioSource sfx; AudioClip chime;
        Material overlayTop, textTop, ctlMat;

        void Awake()
        {
            Instance = this;
            sfx = gameObject.AddComponent<AudioSource>(); sfx.playOnAwake = false; sfx.spatialBlend = 0; sfx.volume = .55f;
            chime = MakeChime();
        }

        // ------------------------------------------------------------------ lifecycle
        public void Begin()
        {
            if (!simulator) simulator = FindFirstObjectByType<DrivingSimulator>();
            Close();
            Active = true;
            for (int i = 0; i < Done.Length; i++) Done[i] = false;
            panel = VRMenu.Instance.BeginCustom("Tutorial", W, H, distance);
            BuildContent();
            if (DriverInput.Instance) DriverInput.Instance.ResetStates();
            SetStep(0);
        }

        public void Close()
        {
            if (!Active) return;
            Active = false; Step = -1;
            if (content) Destroy(content.gameObject);
            content = null;
            if (VRMenu.Instance && VRMenu.Instance.CurrentPanel == "Tutorial") VRMenu.Instance.Hide();
        }

        void Finish(bool start)
        {
            simulator.TutorialDone = true;
            Close();
            if (start) simulator.StartSession();
            else VRMenu.Instance.ShowWelcome();
        }

        // ------------------------------------------------------------------ construction
        void BuildContent()
        {
            overlayTop = new Material(UiKit.PanelMaterial) { renderQueue = 4030 };
            textTop = UiKit.TextMaterial ? new Material(UiKit.TextMaterial) { renderQueue = 4040 } : null;
            ctlMat = new Material(controllerMaterial) { renderQueue = 4020 };   // drawn after the panel backdrop, depth-tested against itself

            content = new GameObject("Tutorial content").transform;
            content.SetParent(panel, false);
            UiKit.Shape(content, "Backdrop", UiKit.RoundedRect(W - .01f, H - .01f, .04f), new Color(.035f, .05f, .075f, .96f), new Vector3(0, 0, -.0005f), 2);
            var menu = VRMenu.Instance;
            // progress chips
            for (int i = 0; i < 5; i++)
            {
                float x = -.36f + i * .18f;
                chipDots[i] = Top(UiKit.Shape(content, "Chip " + i, UiKit.Disc(.009f), UiKit.TextDim, new Vector3(x - .05f, .322f, -.002f), 6));
                var t = UiKit.Label(content, "Chip label", (i + 1) + "  " + StepNames[i], .0135f, UiKit.TextDim, new Vector3(x + .012f, .32f, -.002f), .14f, TextAlignmentOptions.Left, FontStyles.Bold, 7);
                t.name = "Chip label " + i;
            }
            title = menu.AddText("", .04f, UiKit.Accent, new Vector2(0, .272f), 1.1f, FontStyles.Bold);
            body = menu.AddText("", .021f, UiKit.Text, new Vector2(0, .236f), 1.05f, FontStyles.Normal, TextAlignmentOptions.Top);
            status = menu.AddText("", .024f, UiKit.TextDim, new Vector2(0, -.262f), 1.1f, FontStyles.Bold);
            menu.AddText("B  skip tutorial", .013f, UiKit.TextDim, new Vector2(.47f, -.335f), .3f, FontStyles.Normal, TextAlignmentOptions.Right);

            left = SpawnController(leftControllerPrefab, "Left controller", new Vector3(-.31f, -.04f, -.14f), lb);
            right = SpawnController(rightControllerPrefab, "Right controller", new Vector3(.31f, -.04f, -.14f), rb);

            // centre stage: steering wheel, pedal gauge, indicator arrows
            centre = new GameObject("Centre").transform; centre.SetParent(content, false); centre.localPosition = new Vector3(0, -.02f, -.06f);
            wheel = new GameObject("Wheel").transform; wheel.SetParent(centre, false);
            wheel.localRotation = Quaternion.identity; wheel.localScale = Vector3.one * .62f;
            if (steeringWheelMesh)
            {
                var wgo = new GameObject("Wheel mesh"); wgo.transform.SetParent(wheel, false);
                wgo.AddComponent<MeshFilter>().sharedMesh = steeringWheelMesh;
                var wmr = wgo.AddComponent<MeshRenderer>(); wmr.sharedMaterial = new Material(steeringWheelMaterial) { renderQueue = 4020 };
                wmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; wmr.sortingOrder = 50;
            }
            gauge = new GameObject("Gauge").transform; gauge.SetParent(centre, false);
            Top(UiKit.Shape(gauge, "Track", UiKit.RoundedRect(.07f, .26f, .03f), new Color(.12f, .15f, .2f, .95f), Vector3.zero, 6));
            gaugeFill = new GameObject("Fill pivot").transform; gaugeFill.SetParent(gauge, false); gaugeFill.localPosition = new Vector3(0, -.12f, -.001f);
            gaugeFillR = Top(UiKit.Shape(gaugeFill, "Fill", UiKit.RoundedRect(.05f, .24f, .022f), UiKit.Success, new Vector3(0, .12f, 0), 7));
            arrowL = new GameObject("Arrow L").transform; arrowL.SetParent(centre, false); arrowL.localPosition = new Vector3(-.09f, 0, 0);
            arrowR = new GameObject("Arrow R").transform; arrowR.SetParent(centre, false); arrowR.localPosition = new Vector3(.09f, 0, 0);
            arrowLR = Top(UiKit.Shape(arrowL, "Chevron", Chevron(-1), new Color(.2f, .3f, .25f, 1), Vector3.zero, 7));
            arrowRR = Top(UiKit.Shape(arrowR, "Chevron", Chevron(1), new Color(.2f, .3f, .25f, 1), Vector3.zero, 7));

            highlight = new GameObject("Highlight").transform; highlight.SetParent(content, false);
            highlightR = Top(UiKit.Shape(highlight, "Ring", UiKit.Ring(.022f, .028f), UiKit.Accent, Vector3.zero, 8));
            highlight2 = new GameObject("Highlight 2").transform; highlight2.SetParent(content, false);
            highlight2R = Top(UiKit.Shape(highlight2, "Ring", UiKit.Ring(.022f, .028f), UiKit.Accent, Vector3.zero, 8));
            label = TopText(UiKit.Label(content, "Callout", "", .018f, UiKit.Accent, Vector3.zero, .3f, TextAlignmentOptions.Center, FontStyles.Bold, 9));
            label2 = TopText(UiKit.Label(content, "Callout 2", "", .018f, UiKit.Accent, Vector3.zero, .3f, TextAlignmentOptions.Center, FontStyles.Bold, 9));
            check = TopText(UiKit.Label(content, "Check", "", .06f, UiKit.Success, new Vector3(0, -.02f, -.08f), .3f, TextAlignmentOptions.Center, FontStyles.Bold, 10));
            checkMark = Top(UiKit.Shape(check.transform, "Tick", UiKit.Tick(.12f), UiKit.Success, Vector3.zero, 10));
            checkMark.gameObject.SetActive(false);
        }

        // URP sorts transparent-queue renderers by sorting order before render queue: keep 3D models (50) above the
        // panel backdrop (1-2) and highlights / callouts (60-70) above the models.
        MeshRenderer Top(MeshRenderer r) { r.sharedMaterial = overlayTop; r.sortingOrder += 60; return r; }
        TextMeshPro TopText(TextMeshPro t) { if (textTop) t.fontSharedMaterial = textTop; t.sortingOrder = 70; return t; }

        Transform SpawnController(GameObject prefab, string name, Vector3 at, Dictionary<string, Transform> bones)
        {
            var holder = new GameObject(name).transform; holder.SetParent(content, false); holder.localPosition = at;
            if (!prefab) return holder;
            var go = Instantiate(prefab, holder);
            go.transform.localScale = Vector3.one * controllerScale;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                r.sharedMaterial = ctlMat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.sortingOrder = 50;
                if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = true;
            }
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("b_")) { bones[t.name] = t; restPos[t] = t.localPosition; restRot[t] = t.localRotation; }
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) if (t.name.Contains("laser")) t.gameObject.SetActive(false);
            // Verified views of the Quest 2 models (panel space, viewer on -Z): face plate seen from above, and
            // upright with the index trigger facing the viewer. Each is turned slightly toward the panel centre.
            bool rightHand = bones == rb;
            if (rightHand) { rightFace = Quaternion.Euler(50, 168, 0); rightSide = Quaternion.Euler(-18, 158, 0); holder.localRotation = rightFace; }
            else { leftFace = Quaternion.Euler(50, 192, 0); leftSide = Quaternion.Euler(-18, 202, 0); holder.localRotation = leftFace; }
            return holder;
        }

        // ------------------------------------------------------------------ steps

        void SetStep(int s)
        {
            Step = s; stepTime = 0; holdTime = 0; doneAt = -1;
            sawLeft = sawRight = sawX = sawY = false;
            check.text = ""; if (checkMark) checkMark.gameObject.SetActive(false);
            var menu = VRMenu.Instance;
            menu.ClearButtons();
            menu.AllowDefaultActivate = s == 4;            // A confirms only on the final step (no accidental skips)
            wheel.gameObject.SetActive(s == 0);
            gauge.gameObject.SetActive(s == 1 || s == 2);
            arrowL.gameObject.SetActive(s == 3); arrowR.gameObject.SetActive(s == 3);
            highlight.gameObject.SetActive(s < 4); highlight2.gameObject.SetActive(s == 3);
            label2.gameObject.SetActive(s == 3);
            label.gameObject.SetActive(s < 4);
            if (left) left.gameObject.SetActive(s < 4);
            if (right) right.gameObject.SetActive(s < 4);
            leftTarget = leftFace; rightTarget = rightFace;
            switch (s)
            {
                case 0:
                    title.text = "Steering";
                    body.text = "Push the <b>right thumbstick</b> left and right - or reach out, hold a <b>grip button</b> on the car's steering wheel and turn it. Try left and right.";
                    label.text = "Right thumbstick";
                    break;
                case 1:
                    title.text = "Accelerate";
                    body.text = "Squeeze the <b>right index trigger</b> to accelerate. Squeeze gently for a smooth start.";
                    label.text = "Right trigger";
                    gaugeFillR.sharedMaterial = overlayTop; UiKit.SetColor(gaugeFillR, UiKit.Success);
                    rightTarget = rightSide;
                    break;
                case 2:
                    title.text = "Brake";
                    body.text = "Squeeze the <b>left index trigger</b> to brake. The harder you squeeze, the stronger the brakes.";
                    label.text = "Left trigger";
                    UiKit.SetColor(gaugeFillR, UiKit.High);
                    leftTarget = leftSide;
                    break;
                case 3:
                    title.text = "Indicators";
                    body.text = "Press <b>X</b> for the left indicator and <b>Y</b> for the right indicator. Press again to switch it off.";
                    label.text = "X  left"; label2.text = "Y  right";
                    break;
                case 4:
                    title.text = "You're ready to drive";
                    body.text = "<b>Right stick</b> or <b>grip the wheel</b> steer   ·   <b>Right trigger</b> accelerate   ·   <b>Left trigger</b> brake\n<b>X / Y</b> indicators   ·   <b>B</b> pause   ·   <b>Right stick back</b> (stopped) reverse";
                    status.text = "Complete 5 driving instructions. You pass with 4 or more.";
                    status.color = UiKit.TextDim;
                    menu.AddButton("Start Driving", () => Finish(true), new Vector2(0, -.17f), .42f, .072f, true);
                    menu.AddButton("Replay Tutorial", () => Begin(), new Vector2(-.3f, -.33f), .26f, .05f);
                    break;
            }
            if (s < 4) menu.AddButton("Skip Tutorial", () => Finish(false), new Vector2(-.47f, -.335f), .22f, .045f);
            for (int i = 0; i < 5; i++)
            {
                UiKit.SetColor(chipDots[i], i < s ? UiKit.Success : i == s ? UiKit.Accent : new Color(.35f, .4f, .48f, 1));
                chipDots[i].transform.localScale = Vector3.one * (i == s ? 1.3f : 1f);
            }
        }

        void Complete(XRNode hand)
        {
            if (doneAt >= 0 || Step < 0 || Step >= Done.Length) return;
            Done[Step] = true; doneAt = Time.unscaledTime;
            sfx.PlayOneShot(chime);
            DriverInput.Pulse(hand, .35f, .07f);
            UiKit.SetColor(highlightR, UiKit.Success); UiKit.SetColor(highlight2R, UiKit.Success);
            check.text = ""; if (checkMark) checkMark.gameObject.SetActive(true);
            status.text = Step == 0 ? "Nice steering!" : Step == 1 ? "Accelerator detected" : Step == 2 ? "Brakes detected" : "Both indicators working";
            status.color = UiKit.Success;
        }

        // ------------------------------------------------------------------ per frame
        void Update()
        {
            if (!Active || !content) return;
            var inp = DriverInput.Instance;
            float dt = Time.unscaledDeltaTime; stepTime += dt;
            if (inp && inp.BPressed && Step < 4) { Finish(false); return; }
            if (left) left.localRotation = Quaternion.Slerp(left.localRotation, leftTarget, 1 - Mathf.Exp(-6 * dt));
            if (right) right.localRotation = Quaternion.Slerp(right.localRotation, rightTarget, 1 - Mathf.Exp(-6 * dt));
            float demo = Mathf.Sin(stepTime * 2.2f);                 // demonstration loop
            float pulse = .5f + .5f * Mathf.Sin(Time.unscaledTime * 5f);
            if (doneAt < 0) { UiKit.SetColor(highlightR, UiKit.WithAlpha(UiKit.Accent, .55f + .45f * pulse)); UiKit.SetColor(highlight2R, UiKit.WithAlpha(UiKit.Accent, .55f + .45f * pulse)); }
            check.transform.localScale = Vector3.one * (doneAt >= 0 ? Mathf.Min(1, (Time.unscaledTime - doneAt) * 6) : 0);
            VRMenu.Instance.LaserClickEnabled = Step == 0 || Step >= 3;   // trigger steps: triggers are the lesson, not clicks

            float sx = inp ? inp.RightStick.x : 0, rt = inp ? inp.RightTrigger : 0, lt = inp ? inp.LeftTrigger : 0;
            bool live;
            switch (Step)
            {
                case 0:
                    var grab = SteeringWheelGrab.Instance;
                    bool onWheel = grab && grab.Grabbed;
                    float wheelSteer = simulator ? simulator.SteerValue : 0;
                    live = Mathf.Abs(sx) > DrivingSimulator.StickDeadzone || onWheel;
                    float steerVal = onWheel ? wheelSteer : live ? sx : demo * .8f;
                    if (onWheel && wheelSteer < -.35f) sawLeft = true; if (onWheel && wheelSteer > .35f) sawRight = true;
                    Stick(rb, steerVal);
                    wheel.localRotation = Quaternion.Euler(0, 0, -steerVal * 90f);
                    if (sx < -.6f) sawLeft = true; if (sx > .6f) sawRight = true;
                    if (doneAt < 0) { status.text = (onWheel ? "Hands on the wheel  -  " : grab && grab.AnyHandNear ? "Grip to hold the wheel  -  " : "") + $"Left {(sawLeft ? DoneMark : TodoMark)}     Right {(sawRight ? DoneMark : TodoMark)}"; status.color = UiKit.TextDim; }
                    if (sawLeft && sawRight) Complete(XRNode.RightHand);
                    Point(highlight, label, rb, "b_thumbstick", new Vector3(0, .13f, 0));
                    break;
                case 1:
                case 2:
                    float v = Step == 1 ? rt : lt;
                    live = v > .05f;
                    float shown = live ? v : Mathf.Max(0, demo) * .9f;
                    Trigger(Step == 1 ? rb : lb, shown);
                    gaugeFill.localScale = new Vector3(1, Mathf.Max(.02f, shown), 1);
                    holdTime = v > .7f ? holdTime + dt : 0;
                    if (doneAt < 0) { status.text = live ? $"{(Step == 1 ? "Throttle" : "Brake")} {Mathf.RoundToInt(v * 100)}%  -  squeeze fully and hold" : "Squeeze the trigger"; status.color = UiKit.TextDim; }
                    if (holdTime > .35f) Complete(Step == 1 ? XRNode.RightHand : XRNode.LeftHand);
                    Point(highlight, label, Step == 1 ? rb : lb, "b_trigger_front", new Vector3(Step == 1 ? -.06f : .06f, -.13f, 0));
                    break;
                case 3:
                    bool x = inp && inp.X, y = inp && inp.Y;
                    if (inp && inp.XPressed) sawX = true; if (inp && inp.YPressed) sawY = true;
                    bool demoX = !x && !y && (stepTime % 2f) < .5f, demoY = !x && !y && (stepTime % 2f) > 1f && (stepTime % 2f) < 1.5f;
                    Button(lb, "b_button_x", x || demoX); Button(lb, "b_button_y", y || demoY);
                    bool blink = Time.unscaledTime % .8f < .4f;
                    UiKit.SetColor(arrowLR, (sawX || x) && blink ? new Color(.25f, 1f, .4f, 1) : new Color(.2f, .3f, .25f, 1));
                    UiKit.SetColor(arrowRR, (sawY || y) && blink ? new Color(.25f, 1f, .4f, 1) : new Color(.2f, .3f, .25f, 1));
                    if (doneAt < 0) { status.text = $"X  left {(sawX ? DoneMark : TodoMark)}     Y  right {(sawY ? DoneMark : TodoMark)}"; status.color = UiKit.TextDim; }
                    if (sawX && sawY) Complete(XRNode.LeftHand);
                    Point(highlight, label, lb, "b_button_x", new Vector3(.17f, -.02f, 0));
                    Point(highlight2, label2, lb, "b_button_y", new Vector3(.17f, .06f, 0));
                    break;
            }
            if (Step < 4 && doneAt >= 0 && Time.unscaledTime - doneAt > 1.2f) SetStep(Step + 1);
        }

        // ------------------------------------------------------------------ controller part animation
        void Stick(Dictionary<string, Transform> bones, float x)
        {
            if (bones.TryGetValue("b_thumbstick", out var t)) t.localRotation = restRot[t] * Quaternion.Euler(0, 0, -x * 22f);
        }

        void Trigger(Dictionary<string, Transform> bones, float v)
        {
            if (bones.TryGetValue("b_trigger_front", out var t)) t.localRotation = restRot[t] * Quaternion.Euler(v * 16f, 0, 0);
        }

        void Button(Dictionary<string, Transform> bones, string name, bool down)
        {
            if (bones.TryGetValue(name, out var t)) t.localPosition = restPos[t] + (down ? new Vector3(0, -.0016f, 0) : Vector3.zero);
        }

        // Highlight ring on a controller part (facing the viewer) and a callout label offset from it.
        void Point(Transform ring, TextMeshPro text, Dictionary<string, Transform> bones, string bone, Vector3 labelOffset)
        {
            if (!bones.TryGetValue(bone, out var b)) return;
            Vector3 local = content.InverseTransformPoint(b.position);
            ring.localPosition = new Vector3(local.x, local.y, local.z - .03f);
            ring.localScale = Vector3.one * (doneAt >= 0 ? 1.25f : 1f);
            text.transform.localPosition = new Vector3(local.x + labelOffset.x, local.y + labelOffset.y, local.z - .04f);
        }

        // ------------------------------------------------------------------ assets
        static Mesh Chevron(float dir)
        {
            var m = new Mesh { name = "Chevron" };
            float s = .045f;
            var v = new List<Vector3> { new Vector3(dir * s, 0, 0), new Vector3(0, s * .8f, 0), new Vector3(0, s * .32f, 0), new Vector3(-dir * s, s * .32f, 0), new Vector3(-dir * s, -s * .32f, 0), new Vector3(0, -s * .32f, 0), new Vector3(0, -s * .8f, 0) };
            var tri = new List<int> { 0, 1, 2, 0, 2, 5, 0, 5, 6, 2, 3, 4, 2, 4, 5 };
            if (dir < 0) for (int i = 0; i < tri.Count; i += 3) { int t = tri[i + 1]; tri[i + 1] = tri[i + 2]; tri[i + 2] = t; }
            var c = new List<Color>(); foreach (var _ in v) c.Add(Color.white);
            m.SetVertices(v); m.SetColors(c); m.SetTriangles(tri, 0); m.RecalculateBounds();
            return m;
        }

        static AudioClip MakeChime()
        {
            int rate = 44100, n = (int)(rate * .32f);
            var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float a = Mathf.Exp(-t * 9) * .5f, b = t > .08f ? Mathf.Exp(-(t - .08f) * 8) * .5f : 0;
                d[i] = a * Mathf.Sin(2 * Mathf.PI * 1046.5f * t) + b * Mathf.Sin(2 * Mathf.PI * 1318.5f * t);
            }
            var clip = AudioClip.Create("Tutorial chime", n, 1, rate, false); clip.SetData(d, 0);
            return clip;
        }

        // ---- self-test hook
        public void TestComplete() { Complete(XRNode.RightHand); doneAt = Time.unscaledTime - 2f; }
    }
}

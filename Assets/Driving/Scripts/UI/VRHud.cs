using TMPro;
using UnityEngine;

namespace Tatweer
{
    public enum HudTone { Info, Success, Low, Medium, High }

    // Driving-assistance overlay (speed limit, warnings, instruction progress) shown beyond the windscreen.
    // Placement: fixed to the driver's view. The overlay is parented to the head camera, so it moves rigidly with
    // the headset pose (applied by the tracked pose driver just before rendering) - no smoothing, no drift with
    // the car's motion. Elements sit in the upper periphery so the road ahead and the mirrors stay clear.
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

        Transform root, limitT, progressT, warnT;
        MeshRenderer limitRing, limitFace, limitHalo, warnBg, warnBar, progressBg;
        TextMeshPro limitText, limitCaption, warnText, progressTitle, progressBody, navDistance, navHint;
        Transform iconRoot; readonly System.Collections.Generic.Dictionary<NavIcon, GameObject> navIcons = new System.Collections.Generic.Dictionary<NavIcon, GameObject>();
        MeshRenderer[] navLightLamps; float navTimer, navSmooth = -1; int navShown = -1; NavIcon navIcon = NavIcon.None; string fallbackAction = "";
        MeshRenderer[] dots;
        bool drivingVisible;

        int limit = -1, overspeed;
        // Warning popup state: one at a time, highest priority wins, fade in/out.
        string warnMsg; HudTone warnTone; float warnUntil, warnAlpha; int warnPriority = -1;
        string pendingMsg; HudTone pendingTone; float pendingDuration; int pendingPriority = -1;

        void Awake()
        {
            Instance = this;
            // Head-locked corners of the view (overrides older serialized values).
            speedLimitAngles = new Vector2(-24f, 15f);
            progressAngles = new Vector2(23f, 15f);
            warningAngles = new Vector2(0f, 11f);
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
            progressT = Node("Navigation", progressAngles);
            progressBg = UiKit.Shape(progressT, "Panel", UiKit.RoundedRect(.34f, .13f, .024f), UiKit.Panel, Vector3.zero, 0);
            iconRoot = new GameObject("Icon").transform; iconRoot.SetParent(progressT, false); iconRoot.localPosition = new Vector3(-.115f, .004f, -.002f);
            BuildNavIcons();
            navDistance = UiKit.Label(progressT, "Distance", "", .031f, UiKit.Text, new Vector3(.045f, .032f, -.002f), .2f, TextAlignmentOptions.Left, FontStyles.Bold, 3);
            progressBody = UiKit.Label(progressT, "Action", "", .0185f, UiKit.Text, new Vector3(.045f, -.008f, -.002f), .21f, TextAlignmentOptions.Left, FontStyles.Normal, 3);
            progressBody.enableWordWrapping = false;
            navHint = UiKit.Label(progressT, "Hint", "", .014f, UiKit.Accent, new Vector3(.045f, -.031f, -.002f), .21f, TextAlignmentOptions.Left, FontStyles.Bold, 3);
            navHint.enableWordWrapping = false;
            progressTitle = UiKit.Label(progressT, "Step", "", .0135f, UiKit.TextDim, new Vector3(.125f, -.051f, -.002f), .07f, TextAlignmentOptions.Right, FontStyles.Bold, 3);
            dots = new MeshRenderer[5];
            for (int i = 0; i < 5; i++) dots[i] = UiKit.Shape(progressT, "Step " + (i + 1), UiKit.Disc(.0058f), UiKit.TextDim, new Vector3(-.045f + i * .017f, -.051f, -.002f), 2);

            // ---- warning popup (upper centre)
            warnT = Node("Warning", warningAngles);
            warnBg = UiKit.Shape(warnT, "Panel", UiKit.RoundedRect(.56f, .085f, .024f), UiKit.Panel, Vector3.zero, 0);
            warnBar = UiKit.Shape(warnT, "Priority bar", UiKit.RoundedRect(.012f, .055f, .006f), UiKit.High, new Vector3(-.255f, 0, -.001f), 1);
            warnText = UiKit.Label(warnT, "Message", "", .022f, UiKit.Text, new Vector3(.01f, -.001f, -.002f), WarnMaxTextW, TextAlignmentOptions.Left, FontStyles.Normal, 3);
            warnText.enableWordWrapping = true;
            BuildSignal();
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
            progressT.gameObject.SetActive(on && (progressTitle.text.Length > 0 || progressBody.text.Length > 0));
        }

        public void ClearAll()
        {
            warnMsg = null; pendingMsg = null; warnPriority = pendingPriority = -1; warnUntil = 0; SetWarnAlpha(0); warnAlpha = 0;
            overspeed = 0; limit = -1; limitT.gameObject.SetActive(false);
            signalAlpha = 0; SignalApproach = -1; if (signalT) signalT.gameObject.SetActive(false);
            progressTitle.text = ""; progressBody.text = ""; navDistance.text = ""; if (navHint) navHint.text = ""; navShown = -1; navSmooth = -1; ShowIcon(NavIcon.None);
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
            progressTitle.text = current >= 0 ? $"{current + 1} / {total}" : "";
            fallbackAction = current >= 0 ? "" : "Drive complete";
            if (current < 0) { progressBody.text = fallbackAction; navDistance.text = ""; ShowIcon(NavIcon.Destination); }
            for (int i = 0; i < dots.Length; i++)
            {
                Color c = i < states.Length && states[i] == 1 ? UiKit.Success : i < states.Length && states[i] == 2 ? UiKit.High : i == current ? UiKit.Accent : new Color(.42f, .47f, .55f, 1);
                UiKit.SetColor(dots[i], c);
                dots[i].transform.localScale = Vector3.one * (i == current ? 1.35f : 1f);
            }
            progressT.gameObject.SetActive(drivingVisible);
        }

        public void HideWarning() { warnUntil = 0; pendingMsg = null; }
        static float ReadingSeconds(string s) { int w = 1; foreach (char c in s) if (c == ' ') w++; return Mathf.Clamp(1.2f + .3f * w, 2.5f, 6f); }

        public void ShowWarning(string message, HudTone tone, float seconds, int priority)
        {
            seconds = Mathf.Max(seconds, ReadingSeconds(message));
            ShowWarningCore(message, tone, seconds, priority);
        }

        public void ShowWarning(string message, HudTone tone, float seconds) => ShowWarning(message, tone, seconds, (int)tone);

        void ShowWarningCore(string message, HudTone tone, float seconds, int priority)
        {
            int pr = priority;
            if (warnMsg != null && Time.time < warnUntil && pr < warnPriority)
            {
                // Lower priority while something more important is showing: keep only the latest one waiting.
                if (pr >= pendingPriority) { pendingMsg = message; pendingTone = tone; pendingDuration = seconds; pendingPriority = pr; }
                return;
            }
            if (warnMsg == message && Time.time < warnUntil) { warnUntil = Time.time + seconds; return; }
            // the message being replaced still had time to run: show it again after this one (keeps outcomes visible)
            if (warnMsg != null && warnMsg != message && Time.time < warnUntil - .8f && warnPriority >= pendingPriority)
            { pendingMsg = warnMsg; pendingTone = warnTone; pendingDuration = warnUntil - Time.time; pendingPriority = warnPriority; }
            warnMsg = message; warnTone = tone; warnPriority = pr; warnUntil = Time.time + Mathf.Max(2.5f, seconds);
            LayoutWarning(message);
            Color c = ToneColor(tone);
            UiKit.SetColor(warnBar, c);
        }

        // ---- panels sized to their content
        const float WarnMaxTextW = .46f, PadX = .026f, PadY = .022f, BarW = .01f, BarGap = .018f;

        void LayoutWarning(string message)
        {
            warnText.text = message;
            Vector2 pref = warnText.GetPreferredValues(message, WarnMaxTextW, 0);
            float tw = Mathf.Min(pref.x, WarnMaxTextW) + .004f, th = Mathf.Max(pref.y, .022f);
            float w = PadX + BarW + BarGap + tw + PadX, h = th + PadY * 2;
            warnBg.GetComponent<MeshFilter>().sharedMesh = UiKit.RoundedRect(Snap(w), Snap(h), Mathf.Min(.022f, h * .5f));
            warnBar.GetComponent<MeshFilter>().sharedMesh = UiKit.RoundedRect(BarW, Snap(h - PadY * 1.4f), BarW * .5f);
            float left = -w / 2;
            warnBar.transform.localPosition = new Vector3(left + PadX + BarW / 2, 0, -.001f);
            warnText.rectTransform.sizeDelta = new Vector2(tw, th);
            warnText.rectTransform.localPosition = new Vector3(left + PadX + BarW + BarGap + tw / 2, -.001f, -.002f);
        }

        static float Snap(float x) => Mathf.Round(x * 500f) / 500f;     // 2 mm steps keep the mesh cache small

        public void ShowInfo(string message, float seconds = 3f) => ShowWarning(message, HudTone.Info, seconds);

        public static Color ToneColor(HudTone t) => t == HudTone.High ? UiKit.High : t == HudTone.Medium ? UiKit.Medium : t == HudTone.Success ? UiKit.Success : t == HudTone.Low ? UiKit.Low : UiKit.Accent;

        // ------------------------------------------------------------------ placement and animation
        void LateUpdate()
        {
            if (!head) return;
            float dt = Time.unscaledDeltaTime;
            FollowHead(dt);

            AnimateLimit();
            AnimateWarning(dt);
            UpdateSignal(dt);
            UpdateNavigation(dt);
        }

        // Lazy-follow placement (Meta comfort guidance: rigidly head-locked UI shakes with every head micro-motion and
        // rolls with the head). The HUD stays in the same corners of the view, but its direction follows the head
        // with a short critically-damped lag (~70 ms) and it is kept level with the car's horizon. It is measured in
        // the car's frame, so turning the car never makes it lag - only head motion does.
        public float followSharpness = 14f;
        Quaternion followRel; bool followInit;

        void FollowHead(float dt)
        {
            Transform frame = head.parent;
            if (root.parent != frame) { root.SetParent(frame, false); root.localScale = Vector3.one; followInit = false; }
            Quaternion frameRot = frame ? frame.rotation : Quaternion.identity;
            Vector3 f = Quaternion.Inverse(frameRot) * head.forward;
            if (Mathf.Abs(f.y) > .985f) f = followRel * Vector3.forward;                  // looking straight up/down: hold
            Quaternion target = Quaternion.LookRotation(f, Vector3.up);
            if (!followInit || dt <= 0f || Quaternion.Angle(followRel, target) > 60f) { followRel = target; followInit = true; }
            else followRel = Quaternion.Slerp(followRel, target, 1f - Mathf.Exp(-followSharpness * dt));
            root.position = head.position;
            root.rotation = frameRot * followRel;
        }

        // ------------------------------------------------------------------ traffic-light indicator
        // A small signal icon beside the speed limit showing the light that controls the driver's lane. Source of
        // truth: IntersectionSignalCoordinator.StateForApproach (the physical heads read the same value).
        public float signalRange = 90f;
        public int SignalApproach { get; private set; } = -1;          // approach currently shown (-1 none)
        public Tatweer.RoadRules.SignalState? SignalShown { get; private set; }
        Transform signalT; MeshRenderer signalHousing; MeshRenderer[] signalLamps, signalGlows; float signalAlpha;
        System.Collections.Generic.Dictionary<int, Tatweer.RoadRules.IntersectionSignalCoordinator> signalOf;
        static readonly Color[] LampOn = { new Color(1f, .16f, .12f), new Color(1f, .72f, .1f), new Color(.15f, .95f, .45f) };
        static readonly Color LampOff = new Color(.16f, .17f, .19f, 1);

        void BuildSignal()
        {
            signalT = Node("Traffic light", new Vector2(-14.5f, 15f));
            signalHousing = UiKit.Shape(signalT, "Housing", UiKit.RoundedRect(.05f, .126f, .014f), new Color(.04f, .05f, .06f, .95f), Vector3.zero, 0);
            signalLamps = new MeshRenderer[3]; signalGlows = new MeshRenderer[3];
            for (int i = 0; i < 3; i++)
            {
                var at = new Vector3(0, .038f - i * .038f, -.001f);
                signalGlows[i] = UiKit.Shape(signalT, "Glow " + i, UiKit.Disc(.022f), Color.clear, at + new Vector3(0, 0, .0005f), 1);
                signalLamps[i] = UiKit.Shape(signalT, "Lamp " + i, UiKit.Disc(.0135f), LampOff, at, 2);
            }
            signalT.gameObject.SetActive(false);
        }

        int FindSignalApproach()
        {
            var net = Tatweer.RoadRules.RoadNetwork.Instance;
            if (!net || !net.data || !net.Player.running) return -1;
            if (signalOf == null)
            {
                signalOf = new System.Collections.Generic.Dictionary<int, Tatweer.RoadRules.IntersectionSignalCoordinator>();
                foreach (var co in FindObjectsByType<Tatweer.RoadRules.IntersectionSignalCoordinator>(FindObjectsSortMode.None))
                    if (co.approaches != null) foreach (int a in co.approaches) signalOf[a] = co;
            }
            Vector3 p = net.Player.position, f = net.Player.forward; int best = -1; float bestDist = float.MaxValue;
            var aps = net.data.approaches;
            for (int i = 0; i < aps.Length; i++)
            {
                var ap = aps[i];
                if (ap.control != Tatweer.RoadRules.ApproachControl.Signal || !signalOf.ContainsKey(i)) continue;
                if (Vector3.Dot(f, ap.travelDir) < .6f) continue;                                   // heading towards this stop line
                Vector3 rel = p - ap.stopPoint; rel.y = 0;
                float upstream = -Vector3.Dot(rel, ap.travelDir);                                    // metres before the line
                float side = Vector3.Dot(rel, ap.rightDir);                                          // on this approach's lanes
                if (upstream < -1.5f || upstream > signalRange || side < -.6f || side > ap.carriageWidth + .8f) continue;
                if (upstream < bestDist) { bestDist = upstream; best = i; }
            }
            return best;
        }

        void UpdateSignal(float dt)
        {
            if (signalT == null) return;
            int ap = drivingVisible ? FindSignalApproach() : -1;
            if (ap >= 0) SignalApproach = ap;
            float target = ap >= 0 ? 1f : 0f;
            signalAlpha = Mathf.MoveTowards(signalAlpha, target, dt / (target > signalAlpha ? .25f : .4f));
            bool show = signalAlpha > .01f && SignalApproach >= 0;
            if (signalT.gameObject.activeSelf != show) signalT.gameObject.SetActive(show);
            if (!show) { SignalShown = null; if (signalAlpha <= .01f) SignalApproach = -1; return; }
            var state = signalOf[SignalApproach].StateForApproach(SignalApproach);
            SignalShown = state;
            int lit = state == Tatweer.RoadRules.SignalState.Red ? 0 : state == Tatweer.RoadRules.SignalState.Amber ? 1 : 2;
            UiKit.SetColor(signalHousing, UiKit.WithAlpha(new Color(.04f, .05f, .06f, .95f), signalAlpha));
            for (int i = 0; i < 3; i++)
            {
                UiKit.SetColor(signalLamps[i], UiKit.WithAlpha(i == lit ? LampOn[i] : LampOff, signalAlpha));
                UiKit.SetColor(signalGlows[i], UiKit.WithAlpha(LampOn[i], i == lit ? .28f * signalAlpha : 0f));
            }
            signalT.localScale = Vector3.one * Mathf.Lerp(.9f, 1f, signalAlpha);
        }

        // ------------------------------------------------------------------ navigation card
        // Icon + live distance (along the route) + short action for the ACTIVE instruction (NavigationGuide reads
        // the real InstructionManager state). Recomputed 5x per second; the distance is smoothed then rounded
        // (50 m steps far away, 20 / 10 m closer, 5 m near the point) and the text only changes when it differs.
        public float NavDistanceShown => navShown;
        public NavIcon NavIconShown => navIcon;
        public string NavActionShown => progressBody ? progressBody.text : "";

        void UpdateNavigation(float dt)
        {
            if (!progressT || !progressT.gameObject.activeInHierarchy) return;
            navTimer -= dt;
            if (navTimer > 0) return;
            navTimer = .2f;
            var nav = NavigationGuide.Current();
            if (!nav.valid) { if (fallbackAction.Length > 0) progressBody.text = fallbackAction; return; }
            ShowIcon(nav.icon);
            if (progressBody.text != nav.action) progressBody.text = nav.action;
            string hint = nav.hint ?? "";
            if (navHint.text != hint) navHint.text = hint;
            navHint.color = nav.rerouting ? UiKit.Medium : UiKit.Accent;
            navSmooth = navSmooth < 0 || Mathf.Abs(nav.distance - navSmooth) > 60 ? nav.distance : Mathf.Lerp(navSmooth, nav.distance, .6f);
            int shown = nav.showDistance ? RoundDistance(navSmooth) : -1;
            if (shown != navShown) { navShown = shown; navDistance.text = shown >= 0 ? shown + " m" : ""; }
            if (navIcon == NavIcon.TrafficLight && navLightLamps != null)
            {
                var im = InstructionManager.Instance; int lit = 0;
                if (im && im.route && im.Current >= 0)
                {
                    var step = im.route.steps[im.Current];
                    if (signalOf == null) FindSignalApproach();
                    if (signalOf != null && signalOf.TryGetValue(step.approach, out var co))
                    { var st = co.StateForApproach(step.approach); lit = st == Tatweer.RoadRules.SignalState.Red ? 0 : st == Tatweer.RoadRules.SignalState.Amber ? 1 : 2; }
                }
                for (int k = 0; k < 3; k++) UiKit.SetColor(navLightLamps[k], k == lit ? LampOn[k] : LampOff);
            }
        }

        static int RoundDistance(float m)
        {
            float step = m >= 200 ? 50 : m >= 100 ? 20 : m >= 50 ? 10 : 5;
            return Mathf.Max(5, Mathf.RoundToInt(m / step) * (int)step);
        }

        void ShowIcon(NavIcon icon)
        {
            if (icon == navIcon && icon != NavIcon.None) return;
            navIcon = icon;
            foreach (var kv in navIcons) kv.Value.SetActive(kv.Key == icon);
        }

        GameObject NavIconRoot(NavIcon k) { var g = new GameObject(k.ToString()); g.transform.SetParent(iconRoot, false); g.SetActive(false); navIcons[k] = g; return g; }

        static MeshRenderer IconPoly(GameObject g, string n, Vector2[] pts, Color c, int order)
        {
            var m = new Mesh { name = n };
            var v = new System.Collections.Generic.List<Vector3>(); var col = new System.Collections.Generic.List<Color>(); var t = new System.Collections.Generic.List<int>();
            foreach (var p in pts) { v.Add(new Vector3(p.x, p.y, 0)); col.Add(Color.white); }
            for (int i = 1; i < pts.Length - 1; i++) { t.Add(0); t.Add(i); t.Add(i + 1); }
            m.SetVertices(v); m.SetColors(col); m.SetTriangles(t, 0); m.RecalculateBounds();
            return UiKit.Shape(g.transform, n, m, c, Vector3.zero, order);
        }

        static MeshRenderer IconRect(GameObject g, float cx, float cy, float w, float h, Color c, int order) =>
            IconPoly(g, "Bar", new[] { new Vector2(cx - w / 2, cy - h / 2), new Vector2(cx - w / 2, cy + h / 2), new Vector2(cx + w / 2, cy + h / 2), new Vector2(cx + w / 2, cy - h / 2) }, c, order);

        void BuildNavIcons()
        {
            Color white = UiKit.Text;
            var st = NavIconRoot(NavIcon.Straight);
            IconRect(st, 0, -.012f, .014f, .036f, white, 2);
            IconPoly(st, "Head", new[] { new Vector2(-.021f, .005f), new Vector2(0, .034f), new Vector2(.021f, .005f) }, white, 2);

            var rt = NavIconRoot(NavIcon.TurnRight);
            IconRect(rt, -.012f, -.014f, .014f, .034f, white, 2);
            IconRect(rt, .001f, .006f, .04f, .014f, white, 2);
            IconPoly(rt, "Head", new[] { new Vector2(.012f, .026f), new Vector2(.034f, .006f), new Vector2(.012f, -.014f) }, white, 2);

            var lt = NavIconRoot(NavIcon.TurnLeft);
            IconRect(lt, .012f, -.014f, .014f, .034f, white, 2);
            IconRect(lt, -.001f, .006f, .04f, .014f, white, 2);
            IconPoly(lt, "Head", new[] { new Vector2(-.012f, -.014f), new Vector2(-.034f, .006f), new Vector2(-.012f, .026f) }, white, 2);

            var ut = NavIconRoot(NavIcon.UTurn);
            IconRect(ut, .013f, -.008f, .012f, .03f, white, 2);
            IconRect(ut, 0, .012f, .038f, .012f, white, 2);
            IconRect(ut, -.013f, -.002f, .012f, .02f, white, 2);
            IconPoly(ut, "Head", new[] { new Vector2(-.026f, -.01f), new Vector2(-.013f, -.03f), new Vector2(0, -.01f) }, white, 2);

            var tl = NavIconRoot(NavIcon.TrafficLight);
            UiKit.Shape(tl.transform, "Housing", UiKit.RoundedRect(.032f, .07f, .009f), new Color(.02f, .025f, .03f, 1), Vector3.zero, 1);
            navLightLamps = new MeshRenderer[3];
            for (int i = 0; i < 3; i++) navLightLamps[i] = UiKit.Shape(tl.transform, "Lamp", UiKit.Disc(.0085f), LampOff, new Vector3(0, .021f - i * .021f, -.001f), 2);

            var cr = NavIconRoot(NavIcon.Crossing);
            UiKit.Shape(cr.transform, "Plate", UiKit.RoundedRect(.064f, .064f, .01f), UiKit.BrandBlue, Vector3.zero, 1);
            for (int i = 0; i < 5; i++) IconRect(cr, -.02f + i * .01f, -.008f, .006f, .026f, white, 2);
            UiKit.Shape(cr.transform, "Head", UiKit.Disc(.0055f), white, new Vector3(.002f, .018f, -.001f), 2);

            var ss = NavIconRoot(NavIcon.StopSign);
            var oct = new Vector2[8]; for (int i = 0; i < 8; i++) { float a = (22.5f + i * 45f) * Mathf.Deg2Rad; oct[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * .033f; }
            var inner = new Vector2[8]; for (int i = 0; i < 8; i++) inner[i] = oct[i] * .86f;
            IconPoly(ss, "Rim", oct, white, 1);
            IconPoly(ss, "Face", inner, new Color(.82f, .06f, .07f), 2);
            UiKit.Label(ss.transform, "STOP", "STOP", .0115f, Color.white, new Vector3(0, -.001f, -.001f), .06f, TextAlignmentOptions.Center, FontStyles.Bold, 3);

            var de = NavIconRoot(NavIcon.Destination);
            UiKit.Shape(de.transform, "Pin", UiKit.Disc(.017f), UiKit.Accent, new Vector3(0, .01f, 0), 2);
            IconPoly(de, "Tip", new[] { new Vector2(-.0135f, .002f), new Vector2(0, -.03f), new Vector2(.0135f, .002f) }, UiKit.Accent, 2);
            UiKit.Shape(de.transform, "Dot", UiKit.Disc(.0065f), new Color(.04f, .06f, .09f), new Vector3(0, .01f, -.001f), 3);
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
                if (pendingMsg != null) { var m = pendingMsg; pendingMsg = null; int p = pendingPriority; pendingPriority = -1; ShowWarningCore(m, pendingTone, pendingDuration, p); }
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

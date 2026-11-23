using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;

namespace Tatweer
{
    public enum HudTone { Info, Success, Low, Medium, High }

    // In-drive UI (Docs/Research/VR_UI_RESEARCH.md). Everything is part of the car, never of the head:
    //  - Alert chip: the only transient slot. A small neutral chip on a strip 2.5 m ahead, just above the dash line,
    //    below the road band (which stays clear). Owned by the notifier below: tiers, dedup, cooldowns, one message
    //    per event, no stale re-shows.
    //  - Nav chip: turn arrow + distance + short action for the active instruction, beside the alert strip. Hidden
    //    between instructions.
    //  - Cluster: speed-limit roundel and 5-step progress on the real instrument display, depth-tested so the wheel
    //    and hands occlude them (diegetic, persistent information).
    // Chips are children of the vehicle, so they move with the cockpit (the frame the driver perceives as stable).
    [DefaultExecutionOrder(100)]
    public class VRHud : MonoBehaviour
    {
        public static VRHud Instance { get; private set; }
        public Transform head;
        public Transform vehicle;
        public float distance = 2.5f;
        [Header("Strip placement (degrees from the eye, car frame)")]
        public float stripPitch = -4.5f;
        public float alertYaw = -2f, navYaw = 11f;
        // legacy serialized fields (kept so the scene keeps loading cleanly)
        public Vector2 speedLimitAngles, progressAngles, warningAngles;

        public enum Tier { Critical = 0, Caution = 1, Feedback = 2, Progress = 3 }
        public enum Icon { None, Collision, Pedestrian, Octagon, Caution, Circle, Cross, Tick }
        // The five standard popups share one layout; the kind only sets the status colour (keyline + icon).
        public enum PopupKind { Safety, Mistake, Info, Success, Navigation }
        // safety: red when critical, amber for corrective cautions; mistake (recorded fault): red; success: green; info: neutral
        public static Color KindColor(PopupKind k, bool critical = true) => k == PopupKind.Safety ? (critical ? UiKit.High : UiKit.Medium) : k == PopupKind.Mistake ? UiKit.High : k == PopupKind.Success ? UiKit.Success : k == PopupKind.Navigation ? UiKit.Text : UiKit.TextDim;

        Transform root, alertT, navT;
        MeshRenderer alertBg, alertKey; TextMeshPro alertText;
        readonly Dictionary<Icon, GameObject> alertIcons = new Dictionary<Icon, GameObject>();
        MeshRenderer navBg; TextMeshPro navDistance, navAction, navHint;
        Transform iconRoot; readonly Dictionary<NavIcon, GameObject> navIcons = new Dictionary<NavIcon, GameObject>();
        MeshRenderer[] navLightLamps; float navTimer, navSmooth = -1; int navShown = -1; NavIcon navIcon = NavIcon.None;
        bool drivingVisible, navActive;
        float navAlpha;

        // cluster (diegetic)
        Transform clusterT; MeshRenderer limitRing, limitFace; TextMeshPro limitText; MeshRenderer[] segments;
        int limit = -1, overspeed;

        // ---- alert slot state
        class Note { public string key, group, text; public Tier tier; public Color status; public Icon icon; public float until, shownAt; }
        Note current, queued; float queuedExpires;
        float alertAlpha, lastP2Shown = -99, lastSeriousShown = -99;
        readonly Dictionary<string, float> groupLast = new Dictionary<string, float>();
        public string CurrentAlertText => current != null && Time.time < current.until ? current.text : null;   // tests
        public string CurrentAlertKey => current != null && Time.time < current.until ? current.key : null;
        public int AlertsShown { get; private set; }

        void Awake()
        {
            Instance = this;
            Build();
        }

        // ------------------------------------------------------------------ notification table
        struct Def { public string text, group; public Tier tier; public bool serious; public Icon icon; public Def(string t, Tier r, string g, Icon i = Icon.None, bool s = false) { text = t; tier = r; group = g; icon = i; serious = s; } }
        static readonly Dictionary<string, Def> Defs = new Dictionary<string, Def>
        {
            { "collision", new Def("Collision", Tier.Critical, "collision", Icon.Collision) },
            { "ped_contact", new Def("Pedestrian struck", Tier.Critical, "ped", Icon.Pedestrian) },
            { "ped_giveway", new Def("Give way", Tier.Critical, "ped", Icon.Pedestrian) },
            { "tl_red_stop", new Def("Stop · red light", Tier.Critical, "redlight", Icon.Octagon) },
            { "lane_side", new Def("Keep right", Tier.Critical, "lane", Icon.Caution) },
            { "blind_spot", new Def("Blind spot", Tier.Critical, "observe", Icon.Caution) },
            { "speed_l2", new Def("Slow down", Tier.Caution, "speed", Icon.Circle) },
            { "ped_slow", new Def("Slow · crossing", Tier.Caution, "ped", Icon.Pedestrian) },
            { "stop_complete", new Def("Stop fully", Tier.Caution, "stop", Icon.Octagon) },
            { "lane_stay", new Def("Stay in lane", Tier.Feedback, "lane") },
            { "lane_solid", new Def("Solid line crossed", Tier.Feedback, "lane") },
            { "lane_indicate", new Def("Indicate first", Tier.Feedback, "lane") },
            { "tailgate", new Def("Too close · 2 s gap", Tier.Feedback, "observe") },
            { "mirror_check", new Def("Check mirrors", Tier.Feedback, "observe") },
            { "lane_mirror", new Def("Mirror first", Tier.Feedback, "observe") },
            { "tl_red_violation", new Def("Red light run", Tier.Caution, "redlight", Icon.Cross, true) },
            { "tl_amber", new Def("Amber light run", Tier.Feedback, "redlight") },
            { "ped_failyield", new Def("Didn't give way", Tier.Caution, "ped", Icon.Cross, true) },
            { "stop_violation", new Def("Stop sign missed", Tier.Caution, "stop", Icon.Cross, true) },
            { "stop_good", new Def("Good stop", Tier.Progress, "stop", Icon.Tick) },
            { "tl_green_go", new Def("Go · green light", Tier.Feedback, "greenlight", Icon.Circle) },
            { "gear_r", new Def("Reverse", Tier.Feedback, "gear") },
            { "gear_r_hint", new Def("Reverse · right trigger brakes", Tier.Feedback, "gear") },
            { "gear_d", new Def("Drive", Tier.Feedback, "gear") },
        };
        // shown elsewhere (cluster turns amber, nav chip, the real signs) - never as a chip
        static readonly HashSet<string> Silent = new HashSet<string> { "speed_l1", "tl_ahead", "tl_wait_green", "stop_ahead", "ped_ahead" };
        static readonly Dictionary<string, float> GroupCooldown = new Dictionary<string, float> { { "lane", 10f }, { "speed", 12f }, { "observe", 20f }, { "ped", 6f } };
        static float Duration(Tier t) => t == Tier.Critical ? 3f : t == Tier.Caution ? 2.6f : t == Tier.Feedback ? 2.2f : 1.6f;

        // Rule alert by key (InstructorWarningManager forwards every Warn here). Unknown keys keep their text and map
        // the priority to a tier. Returns false when the notifier dropped it.
        public bool Notify(string key, string fallbackText, RoadRules.WarningPriority priority)
        {
            if (key != null && Silent.Contains(key)) return false;
            Def d;
            if (key == null || !Defs.TryGetValue(key, out d))
                d = new Def(fallbackText, priority == RoadRules.WarningPriority.High ? Tier.Critical : priority == RoadRules.WarningPriority.Medium ? Tier.Feedback : Tier.Progress, key ?? "misc");
            Color status = KindColor(KindOf(d.tier, d.serious, d.group, d.icon), d.tier == Tier.Critical);
            return Post(new Note { key = key ?? d.text, group = d.group, text = d.text, tier = d.tier, status = status, icon = d.icon });
        }

        // Instruction outcome (one message per event): success shows only on the cluster progress + a haptic; a failure
        // whose cause was just explained by a rule alert shows nothing more.
        public void StepResolved(bool success, string reason)
        {
            if (success) { if (HapticsManager.Instance) HapticsManager.Instance.PulseBoth(HapticsManager.Kind.Success, .6f); return; }
            if (Time.time - lastSeriousShown < 3f) return;
            string text = reason != null && reason.Contains("time ran out") ? "Step timed out" : "Step missed";
            Post(new Note { key = "step_failed", group = "step", text = text, tier = Tier.Feedback, status = UiKit.Medium, icon = Icon.None });
        }

        // safety (critical) / mistake (a recorded fault) / success / info (neutral state, e.g. gear) / caution feedback
        static PopupKind KindOf(Tier tier, bool serious, string group, Icon icon)
        {
            if (tier == Tier.Critical) return PopupKind.Safety;
            if (serious) return PopupKind.Mistake;
            if (group == "greenlight" || icon == Icon.Tick) return PopupKind.Success;
            if (group == "gear" || tier == Tier.Progress) return PopupKind.Info;
            return PopupKind.Safety;       // corrective caution (amber)
        }

        bool Post(Note n)
        {
            float now = Time.time;
            bool visible = current != null && now < current.until;
            // same message on screen: just extend it
            if (visible && current.key == n.key) { current.until = now + Duration(n.tier); return true; }
            // group cooldown for corrective feedback (safety tiers are never rate-limited by group)
            if (n.tier >= Tier.Feedback && n.group != null && GroupCooldown.TryGetValue(n.group, out float gc) && groupLast.TryGetValue(n.group, out float gl) && now - gl < gc && !(visible && current.group == n.group)) return false;
            // progress is dropped if anything more important was on screen recently
            if (n.tier == Tier.Progress && (visible && current.tier < Tier.Progress || now - lastP2Shown < 2f || now - lastSeriousShown < 2f)) return false;
            // instruction voice playing: corrective / progress messages wait (and expire)
            var im = InstructionManager.Instance;
            bool voiceBusy = im && im.voice && im.voice.isPlaying;
            if (n.tier >= Tier.Feedback && (voiceBusy || (visible && current.tier < n.tier) || (n.tier == Tier.Feedback && now - lastP2Shown < 4f)))
            {
                if (visible && current.group == n.group && current.tier >= n.tier) { Show(n, true); return true; }     // same group: replace in place
                if (n.tier == Tier.Feedback) { queued = n; queuedExpires = now + (voiceBusy ? 2f : 1.5f); return true; }   // waits at most 1.5 s, then it is stale
                return false;
            }
            if (visible && n.tier > current.tier) return false;          // never pre-empt something more important
            Show(n, visible && current.group == n.group);
            return true;
        }

        void Show(Note n, bool inPlace)
        {
            float now = Time.time;
            n.shownAt = now; n.until = now + Duration(n.tier);
            current = n; AlertsShown++;
            if (n.group != null) groupLast[n.group] = now;
            if (n.tier == Tier.Feedback) lastP2Shown = now;
            if (n.tier == Tier.Critical || n.status == UiKit.High) lastSeriousShown = now;
            if (!inPlace) alertAlpha = Mathf.Min(alertAlpha, .0f);
            LayoutAlert(n);
            if (n.tier == Tier.Critical) UiKit.PlayAlertSound();
        }

        // ------------------------------------------------------------------ legacy API (kept for callers and tests)
        public void ShowWarning(string message, HudTone tone, float seconds, int priority) => ShowWarning(message, tone, seconds);
        public void ShowWarning(string message, HudTone tone, float seconds)
        {
            Tier t = tone == HudTone.High ? Tier.Critical : tone == HudTone.Medium ? Tier.Feedback : Tier.Progress;
            Color c = tone == HudTone.High ? KindColor(PopupKind.Safety) : tone == HudTone.Medium ? KindColor(PopupKind.Safety, false) : tone == HudTone.Success ? KindColor(PopupKind.Success) : KindColor(PopupKind.Info);
            Post(new Note { key = message, group = "legacy:" + message, text = message, tier = t, status = c, icon = tone == HudTone.Success ? Icon.Tick : Icon.None });
        }
        public void ShowInfo(string message, float seconds = 3f) => ShowWarning(message, HudTone.Info, seconds);
        public void HideWarning() { if (current != null) current.until = 0; queued = null; }
        public static Color ToneColor(HudTone t) => t == HudTone.High ? UiKit.High : t == HudTone.Medium ? UiKit.Medium : t == HudTone.Success ? UiKit.Success : UiKit.TextDim;

        // ------------------------------------------------------------------ build
        void Build()
        {
            root = new GameObject("XR HUD (car-locked)").transform;
            root.SetParent(transform, false);

            // ---- alert chip
            alertT = Node("Alert", alertYaw);
            alertBg = UiKit.Shape(alertT, "Chip", UiKit.RoundedRect(.3f, .083f, .016f), UiKit.HudChip, Vector3.zero, 0);
            alertKey = UiKit.Shape(alertT, "Keyline", UiKit.RoundedRect(.006f, .05f, .003f), UiKit.Medium, new Vector3(0, 0, -.001f), 1);
            alertText = UiKit.Label(alertT, "Message", "", UiKit.Cap(UiKit.TypeTitle, distance), UiKit.Text, new Vector3(0, 0, -.002f), .6f, TextAlignmentOptions.Left, FontStyles.Bold, 3);
            alertText.enableWordWrapping = false;
            BuildAlertIcons();
            SetAlertAlpha(0);

            // ---- nav chip
            navT = Node("Navigation", navYaw);
            navBg = UiKit.Shape(navT, "Chip", UiKit.RoundedRect(.36f, .124f, .02f), UiKit.HudChip, Vector3.zero, 0);
            iconRoot = new GameObject("Icon").transform; iconRoot.SetParent(navT, false); iconRoot.localPosition = new Vector3(-.128f, 0, -.002f); iconRoot.localScale = Vector3.one * 1.05f;
            BuildNavIcons();
            navDistance = UiKit.Label(navT, "Distance", "", UiKit.Cap(UiKit.TypeDisplay, distance), UiKit.Text, new Vector3(.04f, .02f, -.002f), .22f, TextAlignmentOptions.Left, FontStyles.Bold, 3);
            navAction = UiKit.Label(navT, "Action", "", UiKit.Cap(UiKit.TypeBody, distance), UiKit.Text, new Vector3(.04f, -.028f, -.002f), .22f, TextAlignmentOptions.Left, FontStyles.Normal, 3);
            navHint = UiKit.Label(navT, "Lane", "", UiKit.Cap(UiKit.TypeCaption, distance), UiKit.TextDim, new Vector3(.04f, -.058f, -.002f), .22f, TextAlignmentOptions.Left, FontStyles.Normal, 3);
            foreach (var t in new[] { navDistance, navAction, navHint }) t.enableWordWrapping = false;
            navT.gameObject.SetActive(false);
        }

        Transform Node(string name, float yaw)
        {
            var t = new GameObject(name).transform;
            t.SetParent(root, false);
            Quaternion dir = Quaternion.Euler(-stripPitch, yaw, 0);
            t.localPosition = dir * Vector3.forward * distance;
            t.localRotation = dir;
            return t;
        }

        // Car-locked: the strip hangs from the eye point measured in the car's frame when the drive starts (after the
        // seat recenter), oriented along the car. It then moves only with the car.
        void Anchor()
        {
            Transform car = vehicle ? vehicle : (head && head.parent ? head.parent : null);
            if (!car || !head) return;
            if (root.parent != car) { root.SetParent(car, false); root.localScale = Vector3.one; }
            root.localPosition = car.InverseTransformPoint(head.position);
            root.localRotation = Quaternion.identity;
        }

        // ------------------------------------------------------------------ public API
        public void SetDrivingOverlayVisible(bool on)
        {
            drivingVisible = on;
            if (on) Anchor();
            EnsureCluster();
            if (clusterT) clusterT.gameObject.SetActive(on);
            if (!on) { navT.gameObject.SetActive(false); navAlpha = 0; }
        }

        public void ClearAll()
        {
            current = null; queued = null; alertAlpha = 0; SetAlertAlpha(0);
            overspeed = 0; limit = -1; UpdateLimit();
            SignalApproach = -1; SignalShown = null;
            navDistance.text = ""; navAction.text = ""; navHint.text = ""; navLaid[0] = navLaid[1] = navLaid[2] = null; navShown = -1; navSmooth = -1; navActive = false; ShowIcon(NavIcon.None);
            navT.gameObject.SetActive(false); navAlpha = 0;
            SetSegments(-1, new int[0]);
        }

        public void SetSpeedLimit(int kmh, int overspeedLevel)
        {
            limit = kmh; overspeed = overspeedLevel;
            UpdateLimit();
        }

        // states: 0 pending, 1 success, 2 failed; current = index of the active step (or -1)
        public void SetProgress(int current, int total, string objective, int[] states)
        {
            navActive = current >= 0;
            SetSegments(current, states);
        }

        // ------------------------------------------------------------------ cluster (diegetic, depth-tested)
        void EnsureCluster()
        {
            if (clusterT) return;
            var dash = FindFirstObjectByType<PatrolDashboard>();
            if (!dash || !dash.digitalSpeed) return;
            var ds = dash.digitalSpeed.transform;
            clusterT = new GameObject("Cluster HUD (limit + progress)").transform;
            clusterT.SetParent(ds.parent, false);
            clusterT.SetPositionAndRotation(ds.position - ds.forward * .003f, ds.rotation);
            float s = 1f / Mathf.Max(1e-4f, ds.parent.lossyScale.x);
            clusterT.localScale = Vector3.one * s;
            int layer = ds.gameObject.layer;
            // speed limit roundel to the left of the digital speed
            // top centre of the cluster, between the indicator arrows: clear of both dials and every warning lamp
            var lim = new GameObject("Speed limit").transform; lim.SetParent(clusterT, false); lim.localPosition = new Vector3(0, .029f, 0);
            limitRing = Depth(UiKit.Shape(lim, "Ring", UiKit.Disc(.0145f, 40), new Color(.86f, .1f, .1f, 1), Vector3.zero, 1), layer);
            limitFace = Depth(UiKit.Shape(lim, "Face", UiKit.Disc(.0112f, 40), new Color(.95f, .95f, .94f, 1), new Vector3(0, 0, -.0005f), 2), layer);
            limitText = UiKit.Label(lim, "Value", "", .009f, new Color(.08f, .08f, .09f), new Vector3(0, -.0004f, -.001f), .03f, TextAlignmentOptions.Center, FontStyles.Bold, 3);
            limitText.fontSharedMaterial = UiKit.DepthTextMaterial; limitText.gameObject.layer = layer;
            // 5-step progress below the digital speed
            segments = new MeshRenderer[5];
            for (int i = 0; i < 5; i++)
                segments[i] = Depth(UiKit.Shape(clusterT, "Step " + (i + 1), UiKit.RoundedRect(.0135f, .0042f, .0016f), new Color(.42f, .46f, .52f, 1), new Vector3(-.034f + i * .017f, -.031f, 0), 2), layer);
            UpdateLimit(); SetSegments(-1, new int[0]);
        }

        static MeshRenderer Depth(MeshRenderer r, int layer) { r.sharedMaterial = UiKit.DepthPanelMaterial; r.gameObject.layer = layer; return r; }

        void UpdateLimit()
        {
            if (!limitText) return;
            bool show = limit > 0;
            limitRing.transform.parent.gameObject.SetActive(show);
            if (!show) return;
            limitText.text = limit.ToString();
            // steady (no pulsing): the ring stays red; at level 2 the face inverts so it reads at a glance
            UiKit.SetColor(limitFace, overspeed == 2 ? new Color(.86f, .1f, .1f, 1) : new Color(.95f, .95f, .94f, 1));
            limitText.color = overspeed == 2 ? new Color(.97f, .97f, .96f) : new Color(.08f, .08f, .09f);
        }

        void SetSegments(int currentStep, int[] states)
        {
            if (segments == null) return;
            for (int i = 0; i < segments.Length; i++)
            {
                Color c = i < states.Length && states[i] == 1 ? UiKit.Success : i < states.Length && states[i] == 2 ? UiKit.High : i == currentStep ? UiKit.Accent : new Color(.42f, .46f, .52f, 1);
                UiKit.SetColor(segments[i], c);
            }
        }

        // ------------------------------------------------------------------ per frame
        DrivingSimulator sim;
        // chips show only while actually driving (hidden behind the pause menu and every other panel)
        bool Live => drivingVisible && !(sim && sim.Paused);

        void LateUpdate()
        {
            if (!head) return;
            if (!sim) sim = FindFirstObjectByType<DrivingSimulator>();
            float dt = Time.unscaledDeltaTime;
            if (drivingVisible && root.parent != (vehicle ? vehicle : head.parent)) Anchor();
            AnimateAlert(dt);
            UpdateSignal();
            UpdateNavigation(dt);
        }

        void AnimateAlert(float dt)
        {
            float now = Time.time;
            bool showing = current != null && now < current.until && Live;
            if (!showing && queued != null && (current == null || now >= current.until))
            {
                var q = queued; queued = null;
                if (now < queuedExpires && Live) Show(q, false);
            }
            showing = current != null && now < current.until && Live;
            // enter 160 ms ease-out (critical 90 ms), exit 220 ms; no scale animation
            float inTime = current != null && current.tier == Tier.Critical ? .09f : .16f;
            alertAlpha = Mathf.MoveTowards(alertAlpha, showing ? 1 : 0, dt / (showing ? inTime : .22f));
            float a = showing ? 1 - (1 - alertAlpha) * (1 - alertAlpha) * (1 - alertAlpha) : alertAlpha * alertAlpha;
            SetAlertAlpha(a);
            if (showing && current != null)
            {
                // a gentle 0.15 deg settle upwards on entry; critical alerts blink their icon twice at onset
                float settle = (1 - alertAlpha) * UiKit.Cap(.15f, distance);
                alertT.localPosition = Quaternion.Euler(-stripPitch, alertYaw, 0) * Vector3.forward * distance - alertT.up * settle;
                if (current.tier == Tier.Critical && alertIcons.TryGetValue(current.icon, out var ig))
                {
                    float since = now - current.shownAt;
                    ig.SetActive(since > 1f || Mathf.Repeat(since, .5f) < .25f);
                }
            }
        }

        // ---- alert layout (popup standard, UiKit.Pop): [pad][keyline][gap][icon][gap] text [pad], height from the text.
        // Runs once per message (Show), never per frame.
        float IconBox => UiKit.Pop(distance).icon;
        void LayoutAlert(Note n)
        {
            var P = UiKit.Pop(distance);
            bool hasIcon = n.icon != Icon.None && alertIcons.ContainsKey(n.icon);
            Vector2 ts = UiKit.FitText(alertText, n.text, P.maxText, UiKit.PopMaxLines, out float ty);
            float h = Snap(Mathf.Max(ts.y, P.icon) + 2 * P.padY);
            float w = Snap(P.padX + P.key + P.gap + (hasIcon ? P.icon + P.gap : 0) + ts.x + P.padX);
            alertBg.GetComponent<MeshFilter>().sharedMesh = UiKit.RoundedRect(w, h, P.radius);
            alertKey.GetComponent<MeshFilter>().sharedMesh = UiKit.RoundedRect(P.key, h - 2 * P.padY, P.key * .5f);
            float left = -w / 2;
            alertKey.transform.localPosition = new Vector3(left + P.padX + P.key / 2, 0, -.001f);
            foreach (var kv in alertIcons) kv.Value.SetActive(hasIcon && kv.Key == n.icon);
            float x = left + P.padX + P.key + P.gap;
            if (hasIcon) { alertIcons[n.icon].transform.localPosition = new Vector3(x + P.icon / 2, 0, -.002f); x += P.icon + P.gap; }
            alertText.rectTransform.localPosition = new Vector3(x + ts.x / 2, ty, -.002f);
            AlertSize = new Vector2(w, h);
            SetIconColor(n.status);
        }
        public Vector2 AlertSize { get; private set; }   // tests

        static float Snap(float x) => Mathf.Round(x * 250f) / 250f;     // 4 mm steps keep the mesh cache small

        void SetAlertAlpha(float a)
        {
            bool vis = a > .005f;
            if (alertT.gameObject.activeSelf != vis) alertT.gameObject.SetActive(vis);
            if (!vis) return;
            UiKit.SetColor(alertBg, UiKit.WithAlpha(UiKit.HudChip, a));
            Color st = current != null ? current.status : UiKit.Medium;
            UiKit.SetColor(alertKey, UiKit.WithAlpha(st, a));
            alertText.alpha = a;
            foreach (var kv in alertIcons) if (kv.Value.activeSelf) foreach (var r in kv.Value.GetComponentsInChildren<MeshRenderer>()) UiKit.SetColor(r, UiKit.WithAlpha(st, a));
        }

        void SetIconColor(Color c) { foreach (var kv in alertIcons) foreach (var r in kv.Value.GetComponentsInChildren<MeshRenderer>(true)) UiKit.SetColor(r, c); }

        // Flat single-colour icons, 1.2 deg box at 2.5 m (s3.4). Shape carries the meaning, colour is redundant.
        void BuildAlertIcons()
        {
            float r = IconBox / 2;
            GameObject G(Icon k) { var g = new GameObject(k.ToString()); g.transform.SetParent(alertT, false); g.SetActive(false); alertIcons[k] = g; return g; }
            var oct = G(Icon.Octagon); var o = new Vector2[8]; for (int i = 0; i < 8; i++) { float a = (22.5f + i * 45f) * Mathf.Deg2Rad; o[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r; }
            IconPoly(oct, "Octagon", o, Color.white, 2);
            var cau = G(Icon.Caution);
            IconPoly(cau, "Triangle", new[] { new Vector2(-r, -r * .85f), new Vector2(0, r * .95f), new Vector2(r, -r * .85f) }, Color.white, 2);
            var cir = G(Icon.Circle);
            UiKit.Shape(cir.transform, "Ring", UiKit.Ring(r * .7f, r, 40), Color.white, Vector3.zero, 2);
            var cro = G(Icon.Cross); IconBar(cro, 0, 0, r * 2.1f, r * .36f, 45, 2); IconBar(cro, 0, 0, r * 2.1f, r * .36f, -45, 2);
            var tick = G(Icon.Tick); IconBar(tick, -r * .38f, -r * .18f, r * .95f, r * .34f, -45, 2); IconBar(tick, r * .22f, r * .05f, r * 1.6f, r * .34f, 50, 2);
            var col = G(Icon.Collision);   // two chevrons converging on a centre bar
            IconPoly(col, "L", new[] { new Vector2(-r, r * .7f), new Vector2(-r * .2f, 0), new Vector2(-r, -r * .7f), new Vector2(-r * .62f, 0) }, Color.white, 2);
            IconPoly(col, "R", new[] { new Vector2(r, -r * .7f), new Vector2(r * .2f, 0), new Vector2(r, r * .7f), new Vector2(r * .62f, 0) }, Color.white, 2);
            var ped = G(Icon.Pedestrian);
            UiKit.Shape(ped.transform, "Head", UiKit.Disc(r * .2f, 20), Color.white, new Vector3(r * .05f, r * .72f, 0), 2);
            IconBar(ped, 0, r * .12f, r * .26f, r * .78f, -8, 2);
            IconBar(ped, -r * .22f, -r * .55f, r * .22f, r * .68f, 22, 2); IconBar(ped, r * .2f, -r * .55f, r * .22f, r * .68f, -22, 2);
            IconBar(ped, -r * .2f, r * .2f, r * .18f, r * .56f, 35, 2); IconBar(ped, r * .24f, r * .18f, r * .18f, r * .56f, -40, 2);
        }

        static void IconBar(GameObject g, float cx, float cy, float len, float th, float deg, int order)
        {
            var q = Quaternion.Euler(0, 0, deg); Vector2 c = new Vector2(cx, cy);
            Vector2 P(float x, float y) { var v = q * new Vector3(x, y, 0); return c + new Vector2(v.x, v.y); }
            IconPoly(g, "Bar", new[] { P(-th / 2, -len / 2), P(-th / 2, len / 2), P(th / 2, len / 2), P(th / 2, -len / 2) }, Color.white, order);
        }

        // ------------------------------------------------------------------ traffic-light state (logic only)
        // The HUD no longer draws a copy of the signal (the test is about reading the real one). The approach and
        // state that controls the driver's lane are still tracked for the rules and the tests.
        public float signalRange = 90f;
        public int SignalApproach { get; private set; } = -1;
        public RoadRules.SignalState? SignalShown { get; private set; }
        Dictionary<int, RoadRules.IntersectionSignalCoordinator> signalOf;
        static readonly Color[] LampOn = { new Color(1f, .16f, .12f), new Color(1f, .72f, .1f), new Color(.15f, .95f, .45f) };
        static readonly Color LampOff = new Color(.16f, .17f, .19f, 1);

        int FindSignalApproach()
        {
            var net = RoadRules.RoadNetwork.Instance;
            if (!net || !net.data || !net.Player.running) return -1;
            if (signalOf == null)
            {
                signalOf = new Dictionary<int, RoadRules.IntersectionSignalCoordinator>();
                foreach (var co in FindObjectsByType<RoadRules.IntersectionSignalCoordinator>(FindObjectsSortMode.None))
                    if (co.approaches != null) foreach (int a in co.approaches) signalOf[a] = co;
            }
            Vector3 p = net.Player.position, f = net.Player.forward; int best = -1; float bestDist = float.MaxValue;
            var aps = net.data.approaches;
            for (int i = 0; i < aps.Length; i++)
            {
                var ap = aps[i];
                if (ap.control != RoadRules.ApproachControl.Signal || !signalOf.ContainsKey(i)) continue;
                if (Vector3.Dot(f, ap.travelDir) < .6f) continue;
                Vector3 rel = p - ap.stopPoint; rel.y = 0;
                float upstream = -Vector3.Dot(rel, ap.travelDir);
                float side = Vector3.Dot(rel, ap.rightDir);
                if (upstream < -1.5f || upstream > signalRange || side < -.6f || side > ap.carriageWidth + .8f) continue;
                if (upstream < bestDist) { bestDist = upstream; best = i; }
            }
            return best;
        }

        void UpdateSignal()
        {
            int ap = drivingVisible ? FindSignalApproach() : -1;
            SignalApproach = ap;
            SignalShown = ap >= 0 ? signalOf[ap].StateForApproach(ap) : (RoadRules.SignalState?)null;
        }

        // ------------------------------------------------------------------ navigation chip
        public float NavDistanceShown => navShown;
        public NavIcon NavIconShown => navIcon;
        public string NavActionShown => navAction ? navAction.text : "";

        void UpdateNavigation(float dt)
        {
            bool want = Live && navActive;
            var nav = want ? NavigationGuide.Current() : default;
            want &= nav.valid;
            navAlpha = Mathf.MoveTowards(navAlpha, want ? 1 : 0, dt / (want ? .16f : .22f));
            bool vis = navAlpha > .005f;
            if (navT.gameObject.activeSelf != vis) navT.gameObject.SetActive(vis);
            if (vis)
            {
                UiKit.SetColor(navBg, UiKit.WithAlpha(UiKit.HudChip, navAlpha));
                navDistance.alpha = navAction.alpha = navHint.alpha = navAlpha;
            }
            if (!want) return;
            navTimer -= dt;
            if (navTimer > 0) return;
            navTimer = .2f;
            ShowIcon(nav.icon);
            string hint = LaneHint(nav.hint, nav.rerouting);
            navHint.color = nav.rerouting ? UiKit.Medium : UiKit.TextDim;
            navSmooth = navSmooth < 0 || Mathf.Abs(nav.distance - navSmooth) > 60 ? nav.distance : Mathf.Lerp(navSmooth, nav.distance, .6f);
            int shown = nav.showDistance ? RoundDistance(navSmooth) : -1;
            navShown = shown;
            string dist = shown >= 0 ? shown + " m" : "";
            if (dist != navLaid[0] || nav.action != navLaid[1] || hint != navLaid[2]) LayoutNav(dist, nav.action, hint);   // only on change
            if (navIcon == NavIcon.TrafficLight && navLightLamps != null)
            {
                var im = InstructionManager.Instance; int lit = 0;
                if (im && im.route && im.Current >= 0)
                {
                    var step = im.route.steps[im.Current];
                    if (signalOf == null) FindSignalApproach();
                    if (signalOf != null && signalOf.TryGetValue(step.approach, out var co))
                    { var st = co.StateForApproach(step.approach); lit = st == RoadRules.SignalState.Red ? 0 : st == RoadRules.SignalState.Amber ? 1 : 2; }
                }
                for (int k = 0; k < 3; k++) UiKit.SetColor(navLightLamps[k], k == lit ? LampOn[k] : LampOff);
            }
        }

        // ---- navigation chip layout (popup standard): [pad][icon][gap] distance / action (<= 2 lines) / lane [pad]
        readonly string[] navLaid = { null, null, null };
        const float NavIconBox = .074f;
        public Vector2 NavSize { get; private set; }   // tests
        void LayoutNav(string dist, string action, string hint)
        {
            navLaid[0] = dist; navLaid[1] = action; navLaid[2] = hint;
            var P = UiKit.Pop(distance);
            float lineGap = P.padY * .25f;
            var lines = new[] { (navDistance, dist, 1), (navAction, action, UiKit.PopMaxLines), (navHint, hint, 1) };
            var sizes = new Vector2[3]; var offs = new float[3]; float colW = 0, colH = 0; int used = 0;
            for (int i = 0; i < 3; i++)
            {
                var (t, s, maxL) = lines[i];
                bool on = !string.IsNullOrEmpty(s);
                t.gameObject.SetActive(on);
                if (!on) { t.text = ""; continue; }
                sizes[i] = UiKit.FitText(t, s, P.maxText, maxL, out offs[i]);
                colW = Mathf.Max(colW, sizes[i].x); colH += sizes[i].y + (used++ > 0 ? lineGap : 0);
            }
            float h = Snap(Mathf.Max(NavIconBox, colH) + 2 * P.padY);
            float w = Snap(P.padX + NavIconBox + P.gap + colW + P.padX);
            navBg.GetComponent<MeshFilter>().sharedMesh = UiKit.RoundedRect(w, h, P.radius);
            float left = -w / 2, x = left + P.padX + NavIconBox + P.gap;
            iconRoot.localPosition = new Vector3(left + P.padX + NavIconBox / 2, 0, -.002f);
            float y = colH / 2;
            for (int i = 0; i < 3; i++)
            {
                if (string.IsNullOrEmpty(lines[i].Item2)) continue;
                var t = lines[i].Item1;
                t.rectTransform.localPosition = new Vector3(x + sizes[i].x / 2, y - sizes[i].y / 2 + offs[i], -.002f);
                y -= sizes[i].y + lineGap;
            }
            NavSize = new Vector2(w, h);
        }

        static string LaneHint(string hint, bool rerouting)
        {
            if (rerouting) return "Rerouting";
            if (string.IsNullOrEmpty(hint)) return "";
            if (hint.Contains("right lane")) return "Right lane";
            if (hint.Contains("left lane")) return "Left lane";
            return hint.Length > 24 ? "" : hint;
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
            var v = new List<Vector3>(); var col = new List<Color>(); var t = new List<int>();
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
            UiKit.Shape(tl.transform, "Housing", UiKit.RoundedRect(.032f, .07f, .006f), new Color(.06f, .065f, .075f, 1), Vector3.zero, 1);
            navLightLamps = new MeshRenderer[3];
            for (int i = 0; i < 3; i++) navLightLamps[i] = UiKit.Shape(tl.transform, "Lamp", UiKit.Disc(.0085f), LampOff, new Vector3(0, .021f - i * .021f, -.001f), 2);

            var cr = NavIconRoot(NavIcon.Crossing);
            UiKit.Shape(cr.transform, "Plate", UiKit.RoundedRect(.06f, .06f, .008f), UiKit.BrandBlue, Vector3.zero, 1);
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
            UiKit.Shape(de.transform, "Dot", UiKit.Disc(.0065f), new Color(.11f, .13f, .16f), new Vector3(0, .01f, -.001f), 3);
        }

        // ------------------------------------------------------------------ layout verification (editor tests)
        // Lays out the alert / navigation chip for the given copy and checks the rendered glyph bounds stay inside the
        // panel padding, clear of the icon, within two lines and without a one-word orphan line. Returns null when fine.
        public string TestAlertFit(string text, Icon icon)
        {
            var n = new Note { key = "layout-test", group = "layout-test", text = text, icon = icon, tier = Tier.Feedback, status = UiKit.Medium };
            LayoutAlert(n);
            var P = UiKit.Pop(distance);
            bool hasIcon = icon != Icon.None && alertIcons.ContainsKey(icon);
            float minX = -AlertSize.x / 2 + P.padX + P.key + P.gap + (hasIcon ? P.icon + P.gap * .5f : 0);
            return CheckFit(alertText, AlertSize, P, minX);
        }

        public string TestNavFit(string dist, string action, string hint)
        {
            LayoutNav(dist, action, hint);
            var P = UiKit.Pop(distance);
            float minX = -NavSize.x / 2 + P.padX + NavIconBox + P.gap * .5f;
            string err = null;
            foreach (var t in new[] { navDistance, navAction, navHint })
                if (t.gameObject.activeSelf && !string.IsNullOrEmpty(t.text)) err ??= CheckFit(t, NavSize, P, minX);
            // lines must not overlap each other
            if (err == null && navAction.gameObject.activeSelf && navDistance.gameObject.activeSelf)
            {
                navDistance.ForceMeshUpdate(); navAction.ForceMeshUpdate();
                float dBottom = navDistance.rectTransform.localPosition.y + navDistance.textBounds.min.y;
                float aTop = navAction.rectTransform.localPosition.y + navAction.textBounds.max.y;
                if (aTop > dBottom + .001f) err = $"distance and action lines overlap ({aTop - dBottom:0.0000} m)";
            }
            return err;
        }

        static string CheckFit(TextMeshPro t, Vector2 panel, UiKit.PopMetrics P, float minX)
        {
            t.ForceMeshUpdate();
            var tb = t.textBounds; Vector3 c = t.rectTransform.localPosition + tb.center; Vector3 e = tb.extents;
            float l = c.x - e.x, r = c.x + e.x, b = c.y - e.y, top = c.y + e.y;
            float inX = P.padX * .5f, inY = P.padY * .25f;
            int lines = t.textInfo.lineCount;
            if (r > panel.x / 2 - inX) return $"'{t.text}': text right edge {r:0.000} beyond panel {panel.x / 2 - inX:0.000}";
            if (l < minX - .002f) return $"'{t.text}': text starts at {l:0.000}, icon/keyline ends at {minX:0.000}";
            if (top > panel.y / 2 - inY || b < -panel.y / 2 + inY) return $"'{t.text}': text {b:0.000}..{top:0.000} outside panel height +-{panel.y / 2 - inY:0.000}";
            if (lines > UiKit.PopMaxLines) return $"'{t.text}': {lines} lines";
            if (lines == 2)
            {
                var li = t.textInfo.lineInfo;
                string plain = t.GetParsedText();
                int words = plain.Split(' ').Length;
                bool orphan = words >= 4 && li[1].firstCharacterIndex < plain.Length && plain.Substring(li[1].firstCharacterIndex).Trim().IndexOf(' ') < 0;
                if (orphan) return $"'{t.text}': single-word last line";
            }
            return null;
        }
        public IEnumerable<string> AlertDefTexts => Defs.Values.Select(d => d.text);
        public IEnumerable<(string, Icon)> AlertDefs => Defs.Select(kv => (kv.Value.text, kv.Value.icon));
    }
}

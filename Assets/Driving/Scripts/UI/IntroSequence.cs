using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace Tatweer
{
    // Opening: a short automotive presentation of the real test car that becomes the drive (Docs/Research/
    // VR_INTRO_RESEARCH.md). The car never moves and the camera is never animated - only the light moves:
    //  S0 Boot (black)  build a dark pavilion around the parked car, align the tracked head to a front-left
    //                   three-quarter viewpoint, all behind black
    //  S1 Brand  3.7 s  fade in; portal light strips draw out, logo and title resolve inside the portal
    //  S2 Reveal 6.5 s  a floor ring draws under the car, one spot light sweeps rear to front along the body, the
    //                   pavilion fills with light, "Your test car is ready."
    //  S3 Enter         "Enter vehicle (A)" - any fresh press (A / X / trigger), or by itself after 6 s
    //  S4 Seat   1.7 s  fade to black, door opens; the scene is restored and the head aligned to the driver's seat
    //                   behind black; the door shuts; fade in to the cockpit
    //  S5 Wake   2.5 s  needle sweep, engine start into idle, city ambience returns -> welcome panel
    // Skipping = entering the vehicle (always through the blink). Everything is world-locked except the fade quad.
    // During S1-S3 the head camera renders only the UI and Showcase layers (the city is culled: cheaper than driving).
    [DefaultExecutionOrder(130)]
    public class IntroSequence : MonoBehaviour
    {
        public static IntroSequence Instance { get; private set; }
        public DrivingSimulator simulator;
        public Transform head;
        public Transform carModel;                 // the car model (bounds for staging)
        public float duration = 17f;               // typical first-launch length (reference only)
        public bool playOnStart = true;

        public bool Playing { get; private set; }
        public string StageName => stage.ToString();
        public const int ShowcaseLayer = 8;

        enum Stage { None, Boot, Brand, Reveal, Enter, Seat, Wake }
        Stage stage; float t, st; Action onDone; bool quick, restored, seatAligned, fadedIn, engineStarted, chimed, built;
        float lastTrigger = 1f;

        // set
        Transform root, portal;
        Camera cam; int savedMask; bool maskSaved;
        readonly List<(GameObject go, int layer)> savedLayers = new List<(GameObject, int)>();
        readonly List<Camera> pausedCams = new List<Camera>();
        Material opaqueMat, alphaMat, addMat;
        MeshRenderer[] strips; MeshRenderer floorRing, chipBg, contact; MeshFilter ringF; readonly List<Color> ringCols = new List<Color>();
        MeshRenderer logo; TextMeshPro title, caption, chipText;
        Light spot; Vector3 carCentreLocal;
        // lighting snapshot
        Light sun; float sunIntensity; Color sunColor; AmbientMode ambMode; Color ambSky, ambEq, ambGround; float ambIntensity;
        AudioSource sfx; AudioClip chimeClip, startClip;

        void Awake() { Instance = this; }

        // ------------------------------------------------------------------ API (kept for the test suites)
        public void Play(Action done)
        {
            onDone = done; t = 0; st = 0; Playing = true; quick = false; restored = false; seatAligned = false; fadedIn = false; engineStarted = false; chimed = false; built = false;
            lastTrigger = 1f; stage = Stage.Boot;
            ScreenFade.SetBlack(head);
            if (AmbientAudio.Instance) { AmbientAudio.Instance.EngineLevel = 0; AmbientAudio.Instance.CityLevel = .15f; }
        }

        public void Skip() { if (Playing && (stage == Stage.Boot || stage == Stage.Brand || stage == Stage.Reveal || stage == Stage.Enter)) BeginSeat(true); }

        // Immediate end state (editor tests): scene restored, head in the seat, engine running.
        public void SkipNow()
        {
            if (!Playing) return;
            if (built && !restored) Restore();
            if (simulator) simulator.Recenter();
            ScreenFade.FadeIn(head, .2f);
            if (AmbientAudio.Instance) { AmbientAudio.Instance.EngineLevel = 1; AmbientAudio.Instance.CityLevel = 1; }
            if (VehicleSounds.Instance) VehicleSounds.Instance.PlayDoorClose();
            Finish();
        }

        // ------------------------------------------------------------------ stages
        void Update()
        {
            if (!Playing) return;
            float dt = Time.unscaledDeltaTime; t += dt; st += dt;
            var inp = DriverInput.Instance;
            float trig = inp ? Mathf.Max(inp.RightTrigger, inp.LeftTrigger) : 0;
            bool fresh = t > .4f && inp && (inp.APressed || inp.XPressed || inp.BPressed || inp.YPressed || (trig > .8f && lastTrigger <= .5f));
            lastTrigger = trig;

            switch (stage)
            {
                case Stage.Boot:
                    if (st > .3f) { BuildSet(); Next(Stage.Brand); ScreenFade.FadeIn(head, .8f); }
                    else if (fresh) BeginSeat(true);
                    break;
                case Stage.Brand:
                    AnimateBrand(st);
                    if (fresh) BeginSeat(true); else if (st > 3.7f) Next(Stage.Reveal);
                    break;
                case Stage.Reveal:
                    AnimateBrand(99); AnimateReveal(st);
                    if (fresh) BeginSeat(true); else if (st > 6.5f) Next(Stage.Enter);
                    break;
                case Stage.Enter:
                    AnimateBrand(99); AnimateReveal(99);
                    SetChip(1f, true);
                    if (fresh || st > 6f) BeginSeat(false);
                    break;
                case Stage.Seat: UpdateSeat(); break;
                case Stage.Wake: UpdateWake(); break;
            }
        }

        void Next(Stage s) { stage = s; st = 0; }

        void BeginSeat(bool skipped)
        {
            quick = skipped;
            Next(Stage.Seat);
            ScreenFade.FadeOut(head, quick ? .35f : .5f);
            if (VehicleSounds.Instance) VehicleSounds.Instance.PlayDoorOpen();
        }

        void UpdateSeat()
        {
            float outT = quick ? .35f : .5f, hold = quick ? .25f : .5f, inT = quick ? .5f : .7f;
            if (!seatAligned && st >= outT && ScreenFade.IsBlack)
            {
                // behind black: restore the world, put the head in the driver's seat, shut the door
                if (built && !restored) Restore();
                if (simulator) simulator.Recenter();
                seatAligned = true;
                if (VehicleSounds.Instance) VehicleSounds.Instance.PlayDoorClose();
            }
            if (seatAligned && !fadedIn && st >= outT + hold) { ScreenFade.FadeIn(head, inT); fadedIn = true; }
            if (fadedIn && st >= outT + hold + inT * .6f) Next(Stage.Wake);
        }

        void UpdateWake()
        {
            float len = quick ? 1.0f : 2.5f;
            if (st < .02f) { var dash = FindFirstObjectByType<PatrolDashboard>(); if (dash) dash.Wake(); }
            if (!engineStarted && st >= (quick ? .1f : .5f))
            {
                engineStarted = true;
                if (sfx && startClip) sfx.PlayOneShot(startClip, .55f);
                if (HapticsManager.Instance) HapticsManager.Instance.PulseBoth(HapticsManager.Kind.Grab, .5f);
            }
            var amb = AmbientAudio.Instance;
            if (amb)
            {
                float e0 = quick ? .3f : 1.1f;
                amb.EngineLevel = Mathf.Clamp01((st - e0) / .8f);
                amb.CityLevel = Mathf.Lerp(.15f, 1f, Mathf.Clamp01((st - (quick ? .2f : 1.2f)) / (quick ? .8f : 1.3f)));
            }
            if (st >= len)
            {
                if (amb) { amb.EngineLevel = 1; amb.CityLevel = 1; }
                Finish();
            }
        }

        void Finish()
        {
            Playing = false; stage = Stage.None;
            if (built && !restored) Restore();
            var cb = onDone; onDone = null; cb?.Invoke();
        }

        void OnDisable() { if (built && !restored) Restore(); }

        float A(float time, float start, float len) => Mathf.SmoothStep(0, 1, Mathf.Clamp01((time - start) / len));

        // ------------------------------------------------------------------ animation
        void AnimateBrand(float s)
        {
            if (!root) return;
            // portal strips draw outward from the centre (horizontals) and up from the floor (verticals)
            float d = A(s, .2f, 1.2f);
            for (int i = 0; i < strips.Length; i++)
            {
                var tr = strips[i].transform;
                tr.localScale = i < 2 ? new Vector3(Mathf.Max(.001f, d), 1, 1) : new Vector3(1, Mathf.Max(.001f, d), 1);
                UiKit.SetColor(strips[i], new Color(1f, .93f, .82f, .9f * d));
            }
            UiKit.SetColor(logo, new Color(1, 1, 1, A(s, .8f, 1.0f)));
            title.alpha = A(s, 1.6f, .9f);
            SetChip(.5f * A(s, 2.0f, .6f), false);
        }

        void AnimateReveal(float s)
        {
            if (!root) return;
            // floor ring draws on (one revolution) - colours only, no per-frame mesh allocation
            float ring = A(s, 0f, 1.2f);
            int n = ringCols.Count / 2;
            for (int i = 0; i < n; i++)
            {
                float f = i / (float)(n - 1);
                float a = f <= ring ? .55f : 0f;
                ringCols[i * 2] = new Color(1, 1, 1, a); ringCols[i * 2 + 1] = new Color(1, 1, 1, a);
            }
            ringF.sharedMesh.SetColors(ringCols);
            UiKit.SetColor(floorRing, new Color(.62f, .78f, .9f, 1));
            // one spot light sweeps rear to front over 3 s, intensity 0 -> 6 -> 2
            float u = A(s, .5f, 3f);
            float z = Mathf.Lerp(-3.2f, 3.2f, u);
            spot.transform.localPosition = new Vector3(-1.1f, 3.8f, z);
            spot.transform.LookAt(root.TransformPoint(new Vector3(0, .8f, z * .85f)));
            float k = s < .5f ? 0 : u < .5f ? Mathf.Lerp(0, 6f, u * 2) : Mathf.Lerp(6f, 2.2f, (u - .5f) * 2);
            spot.intensity = k;
            // the pavilion fills with light; the logo settles to stage signage
            float fill = A(s, 4f, 2f);
            RenderSettings.ambientLight = Color.Lerp(new Color(.10f, .11f, .13f), new Color(.34f, .35f, .37f), fill);
            if (sun) sun.intensity = Mathf.Lerp(.15f, .7f, fill);
            UiKit.SetColor(logo, new Color(1, 1, 1, Mathf.Lerp(1f, .55f, fill)));
            if (!chimed && s > 3.7f) { chimed = true; if (sfx && chimeClip) sfx.PlayOneShot(chimeClip, .35f); }
            caption.alpha = A(s, 5.0f, .8f);
        }

        void SetChip(float a, bool primary)
        {
            if (!chipBg) return;
            UiKit.SetColor(chipBg, UiKit.WithAlpha(primary ? UiKit.Accent : UiKit.Raised, a));
            chipText.alpha = a;
        }

        // ------------------------------------------------------------------ set
        void BuildSet()
        {
            if (!simulator || !simulator.vehicle) return;
            built = true; restored = false;
            var car = simulator.vehicle.transform;
            // ground under the car
            float groundY = car.position.y - .3f;
            var hits = Physics.RaycastAll(car.position + Vector3.up * 2f, Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            foreach (var h in hits) { if (h.rigidbody == simulator.vehicle) continue; if (h.distance < best) { best = h.distance; groundY = h.point.y; } }
            Vector3 carFwd = Vector3.ProjectOnPlane(car.forward, Vector3.up).normalized;
            Bounds b = new Bounds(car.position, Vector3.one);
            if (carModel) { bool first = true; foreach (var r in carModel.GetComponentsInChildren<Renderer>()) { if (!r.enabled) continue; if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds); } }

            root = new GameObject("Intro pavilion").transform;
            root.SetParent(transform, false);
            root.SetPositionAndRotation(new Vector3(b.center.x, groundY, b.center.z), Quaternion.LookRotation(carFwd, Vector3.up));
            carCentreLocal = root.InverseTransformPoint(b.center);

            var src = UiKit.DepthPanelMaterial;
            opaqueMat = new Material(src) { renderQueue = 2010 }; opaqueMat.SetFloat("_SrcBlend", (float)BlendMode.One); opaqueMat.SetFloat("_DstBlend", (float)BlendMode.Zero); opaqueMat.SetFloat("_ZWrite", 1); opaqueMat.SetFloat("_Cull", (float)CullMode.Off);
            alphaMat = new Material(src) { renderQueue = 3000 };
            addMat = new Material(src) { renderQueue = 3010 }; addMat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); addMat.SetFloat("_DstBlend", (float)BlendMode.One);

            // cyclorama (graphite with a warm horizon band; all levels above the LCD's dark floor) and floor
            Piece("Cyclorama", Dome(), opaqueMat, new Vector3(0, 0, 0), Quaternion.identity, Vector3.one * 28f);
            Piece("Floor", FloorDisc(13f), opaqueMat, new Vector3(0, .004f, 0), Quaternion.identity, Vector3.one);
            contact = Piece("Contact shadow", SoftDisc(1f), alphaMat, new Vector3(carCentreLocal.x, .012f, carCentreLocal.z), Quaternion.Euler(90, 0, 0), new Vector3(1.45f, 3.0f, 1));
            UiKit.SetColor(contact, new Color(0, 0, 0, .8f));
            var rm = RingMesh(3.0f, 3.04f, 96); ringF = null;
            floorRing = Piece("Floor ring", rm, addMat, new Vector3(carCentreLocal.x, .012f, carCentreLocal.z), Quaternion.identity, Vector3.one);
            ringF = floorRing.GetComponent<MeshFilter>();

            // viewer: front-left three-quarter, seated eye height, 4.6 m from the car centre
            Vector3 eye = root.TransformPoint(new Vector3(carCentreLocal.x - 2.9f, 1.2f, carCentreLocal.z + 3.6f));
            Vector3 centreW = root.TransformPoint(carCentreLocal + Vector3.up * .1f);
            Vector3 view = Vector3.ProjectOnPlane(centreW - eye, Vector3.up).normalized;
            if (simulator) simulator.AlignHead(eye, view);

            // portal behind the car on the eye-car line, facing the viewer
            Vector3 pPos = Vector3.ProjectOnPlane(centreW, Vector3.up) + view * 6.5f; pPos.y = groundY;
            portal = new GameObject("Portal").transform; portal.SetParent(root, true);
            portal.SetPositionAndRotation(pPos, Quaternion.LookRotation(view, Vector3.up));
            strips = new[]
            {
                Strip("Top", new Vector3(0, 3.6f, 0), Quad(7f, .045f)), Strip("Bottom", new Vector3(0, .02f, 0), Quad(7f, .03f)),
                Strip("Left", new Vector3(-3.5f, 1.8f, 0), Quad(.045f, 3.6f)), Strip("Right", new Vector3(3.5f, 1.8f, 0), Quad(.045f, 3.6f)),
            };
            // logo and title on the UI layer (world-locked, inside the portal)
            logo = UiKit.Logo(portal, 1.5f, new Vector3(0, 2.75f, -.02f), 40);
            UiKit.SetColor(logo, new Color(1, 1, 1, 0));
            title = UiKit.Label(portal, "Title", "Smart Driving Test", UiKit.Cap(UiKit.TypeDisplay, 11f), UiKit.Text, new Vector3(0, 2.05f, -.02f), 6f, TextAlignmentOptions.Center, FontStyles.Bold, 41);
            title.enableWordWrapping = false; title.alpha = 0;

            // caption + enter chip: small, close (1.1 m), below eye level and to the right of the car
            var chip = new GameObject("Enter chip").transform; chip.SetParent(root, true);
            Quaternion q = Quaternion.LookRotation(view, Vector3.up) * Quaternion.Euler(20, 15, 0);
            chip.SetPositionAndRotation(eye + q * Vector3.forward * 1.1f, q);
            caption = UiKit.Label(chip, "Caption", "Your test car is ready.", UiKit.Cap(UiKit.TypeBody, 1.1f), UiKit.Text, new Vector3(0, .062f, 0), .5f, TextAlignmentOptions.Center, FontStyles.Normal, 42);
            caption.enableWordWrapping = false; caption.alpha = 0;
            chipBg = UiKit.Shape(chip, "Chip", UiKit.RoundedRect(.27f, .066f, .01f), Color.clear, Vector3.zero, 41);
            chipText = UiKit.Label(chip, "Label", "Enter vehicle   (A)", UiKit.Cap(UiKit.TypeBody, 1.1f), UiKit.Text, new Vector3(0, -.001f, -.002f), .26f, TextAlignmentOptions.Center, FontStyles.Bold, 43);
            chipText.enableWordWrapping = false; chipText.alpha = 0;

            // one sweep spot (no shadows) that only lights the showcase layer
            var sg = new GameObject("Sweep spot"); sg.transform.SetParent(root, false);
            spot = sg.AddComponent<Light>(); spot.type = LightType.Spot; spot.range = 9f; spot.spotAngle = 40f; spot.innerSpotAngle = 16f;
            spot.color = new Color(1f, .95f, .88f); spot.intensity = 0; spot.shadows = LightShadows.None; spot.cullingMask = 1 << ShowcaseLayer;
            spot.renderMode = LightRenderMode.ForcePixel;

            // lighting snapshot -> dim showroom
            sun = RenderSettings.sun;
            if (sun) { sunIntensity = sun.intensity; sunColor = sun.color; sun.intensity = .15f; sun.color = new Color(.85f, .9f, 1f); }
            ambMode = RenderSettings.ambientMode; ambSky = RenderSettings.ambientSkyColor; ambEq = RenderSettings.ambientEquatorColor; ambGround = RenderSettings.ambientGroundColor; ambIntensity = RenderSettings.ambientIntensity;
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(.10f, .11f, .13f);

            // the real car joins the showcase layer; the camera renders only UI + showcase (the city is culled)
            savedLayers.Clear();
            foreach (var r in simulator.vehicle.GetComponentsInChildren<Renderer>(true)) { savedLayers.Add((r.gameObject, r.gameObject.layer)); r.gameObject.layer = ShowcaseLayer; }
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.gameObject.layer != UiKit.UiLayer) t.gameObject.layer = ShowcaseLayer;
            foreach (var t in portal.GetComponentsInChildren<Transform>(true)) if (t.GetComponent<TMP_Text>() || t == logo.transform) t.gameObject.layer = UiKit.UiLayer;
            cam = head ? head.GetComponent<Camera>() : null; if (!cam) cam = Camera.main;
            if (cam) { savedMask = cam.cullingMask; maskSaved = true; cam.cullingMask = (1 << UiKit.UiLayer) | (1 << ShowcaseLayer); }
            // mirror cameras are not needed in the showroom
            pausedCams.Clear();
            foreach (var c in simulator.vehicle.GetComponentsInChildren<Camera>(true)) if (c != cam && c.enabled) { c.enabled = false; pausedCams.Add(c); }

            // sounds
            if (!sfx) { sfx = gameObject.AddComponent<AudioSource>(); sfx.playOnAwake = false; sfx.spatialBlend = 0; var amb = AmbientAudio.Instance; if (amb && amb.vehicleGroup) sfx.outputAudioMixerGroup = amb.vehicleGroup; }
            if (!chimeClip) chimeClip = MakeChime();
            if (!startClip) startClip = MakeEngineStart();
        }

        void Restore()
        {
            restored = true;
            foreach (var (go, layer) in savedLayers) if (go) go.layer = layer;
            savedLayers.Clear();
            if (cam && maskSaved) cam.cullingMask = savedMask;
            maskSaved = false;
            foreach (var c in pausedCams) if (c) c.enabled = true;
            pausedCams.Clear();
            if (sun) { sun.intensity = sunIntensity; sun.color = sunColor; }
            RenderSettings.ambientMode = ambMode; RenderSettings.ambientSkyColor = ambSky; RenderSettings.ambientEquatorColor = ambEq; RenderSettings.ambientGroundColor = ambGround; RenderSettings.ambientIntensity = ambIntensity;
            if (root) Destroy(root.gameObject);
            root = null;
            foreach (var m in new[] { opaqueMat, alphaMat, addMat }) if (m) Destroy(m);
        }

        MeshRenderer Piece(string name, Mesh mesh, Material mat, Vector3 localPos, Quaternion localRot, Vector3 scale)
        {
            var go = new GameObject(name) { layer = ShowcaseLayer };
            go.transform.SetParent(root, false);
            go.transform.localPosition = localPos; go.transform.localRotation = localRot; go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            UiKit.SetColor(r, Color.white);
            return r;
        }

        MeshRenderer Strip(string name, Vector3 local, Mesh m)
        {
            var go = new GameObject("Portal strip " + name) { layer = ShowcaseLayer };
            go.transform.SetParent(portal, false); go.transform.localPosition = local;
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = addMat; r.shadowCastingMode = ShadowCastingMode.Off;
            UiKit.SetColor(r, Color.clear);
            return r;
        }

        // ------------------------------------------------------------------ meshes (built once per intro)
        static Mesh Quad(float w, float h)
        {
            var m = new Mesh { name = "Quad" };
            m.SetVertices(new List<Vector3> { new Vector3(-w / 2, -h / 2, 0), new Vector3(-w / 2, h / 2, 0), new Vector3(w / 2, h / 2, 0), new Vector3(w / 2, -h / 2, 0) });
            m.SetColors(new List<Color> { Color.white, Color.white, Color.white, Color.white });
            m.SetTriangles(new List<int> { 0, 1, 2, 0, 2, 3 }, 0); m.RecalculateBounds();
            return m;
        }

        // inverted sphere coloured by height: graphite above and below, a warm band at the horizon
        static Mesh Dome()
        {
            var tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            var srcM = tmp.GetComponent<MeshFilter>().sharedMesh;
            var m = new Mesh { name = "Pavilion cyclorama" };
            var v = srcM.vertices; m.vertices = v;
            var tris = srcM.triangles; for (int i = 0; i < tris.Length; i += 3) { int x = tris[i]; tris[i] = tris[i + 1]; tris[i + 1] = x; }
            m.triangles = tris;
            var cols = new Color[v.Length];
            // authored in sRGB, converted to linear (vertex colours are not colour-space converted); all above 13/255
            Color top = new Color(.085f, .095f, .115f).linear, band = new Color(.27f, .23f, .19f).linear, low = new Color(.075f, .08f, .09f).linear;
            for (int i = 0; i < v.Length; i++)
            {
                float y = v[i].y * 2f;
                float glow = Mathf.Exp(-Mathf.Pow((y - .03f) / .16f, 2));
                cols[i] = Color.Lerp(y > 0 ? top : low, band, glow);
            }
            m.colors = cols; m.RecalculateBounds();
            Destroy(tmp);
            return m;
        }

        static Mesh FloorDisc(float radius, int seg = 64, int rings = 6)
        {
            var m = new Mesh { name = "Pavilion floor" };
            var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
            Color centre = new Color(.20f, .205f, .215f).linear, edge = new Color(.075f, .08f, .09f).linear;
            v.Add(Vector3.zero); c.Add(centre);
            for (int r = 1; r <= rings; r++)
            {
                float f = r / (float)rings, rad = radius * f * f;
                Color col = Color.Lerp(centre, edge, Mathf.SmoothStep(0, 1, f));
                for (int i = 0; i < seg; i++) { float a = i * Mathf.PI * 2 / seg; v.Add(new Vector3(Mathf.Cos(a) * rad, 0, Mathf.Sin(a) * rad)); c.Add(col); }
            }
            for (int i = 0; i < seg; i++) { t.Add(0); t.Add(1 + (i + 1) % seg); t.Add(1 + i); }
            for (int r = 1; r < rings; r++)
                for (int i = 0; i < seg; i++)
                {
                    int a = 1 + (r - 1) * seg + i, b = 1 + (r - 1) * seg + (i + 1) % seg, a2 = a + seg, b2 = b + seg;
                    t.AddRange(new[] { a, b, b2, a, b2, a2 });
                }
            m.SetVertices(v); m.SetColors(c); m.SetTriangles(t, 0); m.RecalculateBounds();
            return m;
        }

        Mesh RingMesh(float r0, float r1, int seg)
        {
            var m = new Mesh { name = "Floor ring" };
            var v = new List<Vector3>(); var tr = new List<int>(); ringCols.Clear();
            for (int i = 0; i <= seg; i++)
            {
                float a = Mathf.PI * .5f + i * Mathf.PI * 2 / seg;
                var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                v.Add(d * r0); v.Add(d * r1); ringCols.Add(Color.clear); ringCols.Add(Color.clear);
                if (i < seg) { int k = i * 2; tr.AddRange(new[] { k, k + 1, k + 3, k, k + 3, k + 2 }); }
            }
            m.SetVertices(v); m.SetColors(ringCols); m.SetTriangles(tr, 0); m.RecalculateBounds();
            m.MarkDynamic();
            return m;
        }

        static Mesh SoftDisc(float radius, int seg = 40)
        {
            var m = new Mesh { name = "Soft disc" };
            var v = new List<Vector3> { Vector3.zero }; var c = new List<Color> { Color.white }; var tr = new List<int>();
            for (int i = 0; i <= seg; i++) { float a = i * Mathf.PI * 2 / seg; v.Add(new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0) * radius); c.Add(new Color(1, 1, 1, 0)); }
            for (int i = 1; i <= seg; i++) { tr.Add(0); tr.Add(i + 1); tr.Add(i); }
            m.SetVertices(v); m.SetColors(c); m.SetTriangles(tr, 0); m.RecalculateBounds();
            return m;
        }

        // ------------------------------------------------------------------ sounds (synthesised once, offline)
        static AudioClip MakeChime()
        {
            int rate = 44100, n = (int)(rate * 1.6f); var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float a = Mathf.Sin(2 * Mathf.PI * 659.25f * t) * Mathf.Exp(-t * 3.2f);
                float b = t > .16f ? Mathf.Sin(2 * Mathf.PI * 987.77f * (t - .16f)) * Mathf.Exp(-(t - .16f) * 2.6f) : 0;
                d[i] = (a * .5f + b * .4f) * Mathf.Min(1, t * 200) * .6f;
            }
            var c = AudioClip.Create("intro_chime", n, 1, rate, false); c.SetData(d, 0); return c;
        }

        // starter motor (three cranks) then the engine catches with a short rev and settles
        static AudioClip MakeEngineStart()
        {
            int rate = 22050, n = (int)(rate * 1.6f); var d = new float[n]; var rnd = new System.Random(3);
            float phase = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate, v;
                if (t < .62f)
                {
                    float crank = Mathf.Abs(Mathf.Sin(t * Mathf.PI * 4.8f));
                    v = (Mathf.Sin(2 * Mathf.PI * 180 * t) * .35f + ((float)rnd.NextDouble() - .5f) * .25f) * crank * .5f;
                }
                else
                {
                    float k = t - .62f;
                    float f = 38f + 70f * Mathf.Exp(-Mathf.Pow((k - .18f) / .14f, 2)) + 6f * Mathf.Exp(-k * 2f);   // rev flare, then idle
                    phase += 2 * Mathf.PI * f / rate;
                    float env = Mathf.Min(1, k * 20f) * Mathf.Lerp(1f, .55f, Mathf.Clamp01(k / .9f)) * (1 - Mathf.Clamp01((k - .8f) / .2f));
                    v = (Mathf.Sin(phase) * .6f + Mathf.Sin(phase * 2) * .25f + Mathf.Sin(phase * 4) * .1f + ((float)rnd.NextDouble() - .5f) * .12f) * env;
                }
                d[i] = Mathf.Clamp(v, -1, 1) * .8f;
            }
            var c = AudioClip.Create("engine_start", n, 1, rate, false); c.SetData(d, 0); return c;
        }
    }
}

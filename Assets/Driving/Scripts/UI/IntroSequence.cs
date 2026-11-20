using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Tatweer
{
    // Branded introduction (~9 s, skippable with A / B / X / Y / trigger): a full-view, wrap-around composition
    // centred on the driver's eye line. The surround dome has a horizon glow; light motes drift across the whole
    // field of view; a horizon line sweeps out to the edges; the large company logo and title resolve in the centre,
    // then lift while the white Patrol rises on a turntable and feature cards appear left and right. A progress bar
    // and skip hint sit at the bottom. During the intro the head camera renders only the UI layer, so nothing of
    // the cockpit hides the content, and the composition follows the head position every frame (correct even if
    // tracking starts late) while keeping the car's heading (no head-locked yaw).
    [DefaultExecutionOrder(130)]
    public class IntroSequence : MonoBehaviour
    {
        public static IntroSequence Instance { get; private set; }
        public DrivingSimulator simulator;
        public Transform head;
        public Transform carModel;                 // the Patrol model to show in miniature
        public float duration = 9f;
        public bool playOnStart = true;

        public bool Playing { get; private set; }

        const float D = 2.6f;                      // distance of the main content plane (m)
        const int QBack = 4005, QMotes = 4010, QCar = 4020, QShapes = 4030, QText = 4040;

        Transform root, dome, anchor, content, hero, mini, motesRoot;
        MeshRenderer domeR, horizonR, logo, glowR, ringR, ringGlowR, barBgR, barR;
        MeshFilter horizonF;
        TextMeshPro title, skip;
        Material logoMat, textTop, shapes, motesMat, backMat;
        readonly List<Card> cards = new List<Card>();
        readonly List<Mote> motes = new List<Mote>();
        float t; Action onDone; bool skipping; float skipT; float lastTrigger = 1f;
        Camera cam; int savedMask; bool maskSaved;

        class Card { public Transform t; public MeshRenderer bg, bar; public TextMeshPro head, body; public float start; public float side; }
        class Mote { public Transform t; public MeshRenderer r; public Vector3 dir; public float dist, phase, speed, size; }

        void Awake() { Instance = this; }

        public void Play(Action done)
        {
            onDone = done; t = 0; skipping = false; Playing = true; haveFwd = false; lastTrigger = 1f;
            Build();
            cam = head ? head.GetComponent<Camera>() : null; if (!cam) cam = Camera.main;
            if (cam) { savedMask = cam.cullingMask; maskSaved = true; cam.cullingMask = 1 << UiKit.UiLayer; }
        }

        // ------------------------------------------------------------------ build
        void Build()
        {
            if (root) Destroy(root.gameObject);
            root = new GameObject("Intro").transform; root.SetParent(transform, false);
            shapes = new Material(UiKit.PanelMaterial) { renderQueue = QShapes };
            motesMat = new Material(UiKit.PanelMaterial) { renderQueue = QMotes };
            backMat = new Material(UiKit.PanelMaterial) { renderQueue = QBack };
            textTop = UiKit.TextMaterial ? new Material(UiKit.TextMaterial) { renderQueue = QText } : null;
            logoMat = new Material(UiKit.LogoLightMaterial) { renderQueue = QText };

            // surround dome with a soft horizon glow (vertex colours)
            dome = new GameObject("Surround").transform; dome.SetParent(root, false); dome.localScale = Vector3.one * 8f;
            dome.gameObject.layer = UiKit.UiLayer;
            dome.gameObject.AddComponent<MeshFilter>().sharedMesh = GradientDome();
            domeR = dome.gameObject.AddComponent<MeshRenderer>(); domeR.sharedMaterial = UiKit.PanelMaterial; domeR.sortingOrder = 30;
            UiKit.SetColor(domeR, Color.white);

            anchor = new GameObject("Anchor").transform; anchor.SetParent(root, false);
            Place();
            content = new GameObject("Content").transform; content.SetParent(anchor, false);
            content.localPosition = new Vector3(0, 0, D);

            // light motes across the whole field of view
            motesRoot = new GameObject("Motes").transform; motesRoot.SetParent(anchor, false);
            var rng = new System.Random(7);
            var moteMesh = UiKit.Disc(.5f, 12);
            for (int i = 0; i < 70; i++)
            {
                var m = new Mote
                {
                    dir = Quaternion.Euler(Mathf.Lerp(-38, 42, (float)rng.NextDouble()), Mathf.Lerp(-95, 95, (float)rng.NextDouble()), 0) * Vector3.forward,
                    dist = Mathf.Lerp(2.4f, 3.8f, (float)rng.NextDouble()),
                    phase = (float)rng.NextDouble() * 6.28f, speed = Mathf.Lerp(.015f, .05f, (float)rng.NextDouble()),
                    size = Mathf.Lerp(.006f, .02f, (float)rng.NextDouble()),
                };
                m.r = UiKit.Shape(motesRoot, "Mote", moteMesh, Color.clear, Vector3.zero, 35); m.r.sharedMaterial = motesMat;
                m.t = m.r.transform; m.t.localScale = Vector3.one * m.size;
                motes.Add(m);
            }

            // horizon line (curved around the viewer; grows outwards)
            var hz = new GameObject("Horizon line") { layer = UiKit.UiLayer };
            hz.transform.SetParent(anchor, false);
            horizonF = hz.AddComponent<MeshFilter>();
            horizonR = hz.AddComponent<MeshRenderer>(); horizonR.sharedMaterial = shapes; horizonR.sortingOrder = 45;
            UiKit.SetColor(horizonR, UiKit.Accent);

            // hero: logo + title (moves up in the second half)
            hero = new GameObject("Hero").transform; hero.SetParent(content, false);
            glowR = UiKit.Shape(hero, "Logo glow", SoftDisc(.9f), UiKit.WithAlpha(UiKit.BrandLightBlue, 0), new Vector3(0, .24f, .02f), 44); glowR.sharedMaterial = backMat;
            logo = UiKit.Logo(hero, 1.0f, new Vector3(0, .24f, 0), 60, logoMat);
            UiKit.SetColor(logo, new Color(1, 1, 1, 0));
            title = Text(hero, UiKit.BrandTitle, .1f, UiKit.Text, -.22f, FontStyles.Bold, 2.6f); title.characterSpacing = 18;

            // miniature Patrol on a glowing turntable
            if (carModel)
            {
                mini = new GameObject("Miniature car").transform; mini.SetParent(content, false);
                mini.localPosition = new Vector3(0, -.42f, -.25f);
                var copies = new System.Collections.Generic.Dictionary<Material, Material>();
                foreach (var mf in carModel.GetComponentsInChildren<MeshFilter>())
                {
                    var src = mf.GetComponent<MeshRenderer>(); if (!src || !src.enabled || IsInterior(mf.transform)) continue;
                    var go = new GameObject(mf.name) { layer = UiKit.UiLayer }; go.transform.SetParent(mini, false);
                    Matrix4x4 m = carModel.parent.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                    go.transform.localPosition = m.GetColumn(3); go.transform.localRotation = m.rotation; go.transform.localScale = m.lossyScale;
                    go.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                    var r = go.AddComponent<MeshRenderer>();
                    var mats = src.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        if (!mats[i]) continue;
                        if (!copies.TryGetValue(mats[i], out var c)) copies[mats[i]] = c = new Material(mats[i]) { renderQueue = QCar };
                        mats[i] = c;
                    }
                    r.sharedMaterials = mats; r.sortingOrder = 40; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                mini.localScale = Vector3.zero;
                ringGlowR = UiKit.Shape(content, "Turntable glow", SoftDisc(.75f), Color.clear, new Vector3(0, -.43f, -.25f), 38); ringGlowR.sharedMaterial = backMat;
                ringGlowR.transform.localRotation = Quaternion.Euler(90, 0, 0);
                ringR = UiKit.Shape(content, "Turntable ring", UiKit.Ring(.5f, .515f, 96), Color.clear, new Vector3(0, -.43f, -.25f), 39); ringR.sharedMaterial = backMat;
                ringR.transform.localRotation = Quaternion.Euler(90, 0, 0);
                foreach (var p in new[] { new Vector3(-.7f, .5f, -1.2f), new Vector3(.8f, .3f, -.6f) })
                {
                    var lightGo = new GameObject("Key light"); lightGo.transform.SetParent(content, false);
                    lightGo.transform.localPosition = p;
                    var l = lightGo.AddComponent<Light>(); l.type = LightType.Point; l.range = 3f; l.intensity = p.x < 0 ? 2.4f : 1.2f; l.color = p.x < 0 ? new Color(1f, .95f, .88f) : new Color(.7f, .85f, 1f);
                    l.cullingMask = 1 << UiKit.UiLayer;
                }
            }

            // feature cards on both sides (angled towards the viewer)
            AddCard(-1, .28f, "5 SCORED INSTRUCTIONS", "Turns, signals, crossings and a stop sign", 4.0f);
            AddCard(-1, -.22f, "REAL ABU DHABI ROADS", "Speed limits, lanes and live traffic", 4.35f);
            AddCard(1, .28f, "LIVE INSTRUCTOR", "Spoken guidance and instant feedback", 4.2f);
            AddCard(1, -.22f, "DETAILED RESULTS", "Score, pass mark and tips at the end", 4.55f);

            // bottom: progress + skip hint
            barBgR = UiKit.Shape(content, "Progress track", UiKit.RoundedRect(1.4f, .008f, .004f), UiKit.WithAlpha(Color.white, 0), new Vector3(0, -.86f, 0), 50); barBgR.sharedMaterial = shapes;
            barR = UiKit.Shape(content, "Progress", LeftAnchoredBar(1.4f, .008f), UiKit.WithAlpha(UiKit.Accent, 0), new Vector3(-.7f, -.86f, -.001f), 51); barR.sharedMaterial = shapes;
            skip = Text(content, "Press any button to skip", .032f, UiKit.TextDim, -.95f, FontStyles.Normal, 2f);
        }

        TextMeshPro Text(Transform parent, string s, float h, Color c, float y, FontStyles st, float width)
        {
            var x = UiKit.Label(parent, "Intro text", s, h, c, new Vector3(0, y, -.002f), width, TextAlignmentOptions.Center, st, 60);
            if (textTop) x.fontSharedMaterial = textTop; x.alpha = 0; x.enableWordWrapping = false; return x;
        }

        void AddCard(float side, float y, string headline, string body, float start)
        {
            var c = new Card { side = side, start = start };
            c.t = new GameObject("Feature card").transform; c.t.SetParent(anchor, false);
            float yaw = side * 33f;
            Quaternion q = Quaternion.Euler(0, yaw, 0);
            c.t.localPosition = q * new Vector3(0, y, D);
            c.t.localRotation = q;
            c.bg = UiKit.Shape(c.t, "Card", UiKit.RoundedRect(.9f, .2f, .03f), Color.clear, Vector3.zero, 46); c.bg.sharedMaterial = shapes;
            c.bar = UiKit.Shape(c.t, "Accent", UiKit.RoundedRect(.012f, .13f, .006f), Color.clear, new Vector3(-.41f, 0, -.001f), 47); c.bar.sharedMaterial = shapes;
            c.head = UiKit.Label(c.t, "Headline", headline, .032f, UiKit.Text, new Vector3(.03f, .035f, -.002f), .76f, TextAlignmentOptions.Left, FontStyles.Bold, 60);
            c.body = UiKit.Label(c.t, "Body", body, .026f, UiKit.TextDim, new Vector3(.03f, -.035f, -.002f), .76f, TextAlignmentOptions.Left, FontStyles.Normal, 60);
            foreach (var x in new[] { c.head, c.body }) { if (textTop) x.fontSharedMaterial = textTop; x.alpha = 0; x.enableWordWrapping = false; }
            cards.Add(c);
        }

        // ------------------------------------------------------------------ animation
        // Centred on the viewer: follows the head position exactly and the head's heading softly (snaps during
        // the first half second while tracking settles), so the composition is always straight ahead.
        Vector3 viewFwd; bool haveFwd;
        void Place()
        {
            var car = simulator ? simulator.transform : transform;
            Vector3 eye = head ? head.position : car.position + Vector3.up * 1.2f;
            Vector3 want = head ? Vector3.ProjectOnPlane(head.forward, Vector3.up) : Vector3.zero;
            if (want.sqrMagnitude < .01f) want = Vector3.ProjectOnPlane(car.forward, Vector3.up);
            want.Normalize();
            if (!haveFwd || t < .5f) { viewFwd = want; haveFwd = true; }
            else viewFwd = Vector3.Slerp(viewFwd, want, 1 - Mathf.Exp(-2.2f * Time.deltaTime)).normalized;
            anchor.SetPositionAndRotation(eye, Quaternion.LookRotation(viewFwd, Vector3.up));
            if (dome) dome.position = eye;
        }

        void Update()
        {
            if (!Playing) return;
            float dt = Time.deltaTime; t += dt;      // time scale is 1 during the intro
            var inp = DriverInput.Instance;
            // Skip only on a fresh press (a trigger already held at launch, or resting high, never skips the intro).
            float trig = inp ? Mathf.Max(inp.RightTrigger, inp.LeftTrigger) : 0;
            bool triggerPressed = trig > .8f && lastTrigger <= .5f && t > .4f;
            lastTrigger = trig;
            if (!skipping && t > .4f && inp && (inp.APressed || inp.BPressed || inp.XPressed || inp.YPressed || triggerPressed)) { skipping = true; skipT = 0; }
            Place();

            float outFade = skipping ? Mathf.Clamp01(skipT / .45f) : A(duration - 1.0f, 1.0f);
            if (skipping) skipT += dt;
            float vis = 1 - outFade;

            // background
            UiKit.SetColor(domeR, new Color(1, 1, 1, Mathf.Lerp(1, 0, Mathf.SmoothStep(0, 1, outFade))));
            foreach (var m in motes)
            {
                m.phase += dt * m.speed * 6f;
                Vector3 p = m.dir * m.dist + Vector3.up * (Mathf.Repeat(t * m.speed + m.phase * .05f, 1.2f) - .6f);
                m.t.localPosition = p;
                m.t.localRotation = Quaternion.LookRotation(p, Vector3.up);
                float tw = .45f + .55f * Mathf.Sin(m.phase * 2.3f);
                UiKit.SetColor(m.r, UiKit.WithAlpha(Color.Lerp(UiKit.BrandLightBlue, Color.white, .5f), A(.1f, 1.5f) * vis * .55f * tw));
            }
            float sweep = A(.3f, 1.4f);
            horizonF.sharedMesh = Arc(horizonF.sharedMesh, D + .4f, Mathf.Lerp(.5f, 88f, sweep), -.62f, .006f);
            UiKit.SetColor(horizonR, UiKit.WithAlpha(UiKit.Accent, (.35f + .65f * (1 - sweep)) * vis));

            // hero: logo resolves, then the title; lifts for the second act
            float logoIn = A(.6f, 1.2f), lift = A(3.6f, 1.1f);
            hero.localPosition = new Vector3(0, Mathf.Lerp(0, .5f, lift), 0);
            hero.localScale = Vector3.one * Mathf.Lerp(1f, .72f, lift) * Mathf.Lerp(.9f, 1f, logoIn);
            UiKit.SetColor(logo, new Color(1, 1, 1, logoIn * vis));
            UiKit.SetColor(glowR, UiKit.WithAlpha(UiKit.BrandLightBlue, logoIn * vis * (.16f + .05f * Mathf.Sin(t * 2f))));
            title.alpha = A(1.6f, .9f) * vis;
            title.characterSpacing = Mathf.Lerp(40, 18, A(1.6f, 1.6f));

            if (mini)
            {
                float carIn = A(3.9f, 1.3f);
                mini.localScale = Vector3.one * .2f * carIn;
                mini.localPosition = new Vector3(0, Mathf.Lerp(-.62f, -.42f, carIn), -.25f);
                mini.localRotation = Quaternion.Euler(0, 210 + t * 14f, 0);
                UiKit.SetColor(ringR, UiKit.WithAlpha(UiKit.Accent, carIn * vis * .9f));
                UiKit.SetColor(ringGlowR, UiKit.WithAlpha(UiKit.BrandLightBlue, carIn * vis * .22f));
            }
            foreach (var c in cards)
            {
                float a = A(c.start, .7f) * vis;
                c.t.localScale = Vector3.one * Mathf.Lerp(.92f, 1f, a);
                UiKit.SetColor(c.bg, UiKit.WithAlpha(UiKit.Panel, a));
                UiKit.SetColor(c.bar, UiKit.WithAlpha(UiKit.Accent, a));
                c.head.alpha = a; c.body.alpha = a * .9f;
            }

            float pa = A(.8f, .8f) * vis;
            UiKit.SetColor(barBgR, UiKit.WithAlpha(Color.white, .12f * pa));
            UiKit.SetColor(barR, UiKit.WithAlpha(UiKit.Accent, pa));
            barR.transform.localScale = new Vector3(Mathf.Clamp01(t / duration), 1, 1);
            skip.alpha = pa * .75f;

            if ((skipping && skipT > .5f) || t > duration) Finish();
        }

        float A(float start, float len) => Mathf.SmoothStep(0, 1, Mathf.Clamp01((t - start) / len));

        public void Skip() { if (Playing && !skipping) { skipping = true; skipT = 0; } }
        // Immediate finish (editor tests).
        public void SkipNow() { if (Playing) Finish(); }

        void Finish()
        {
            Playing = false;
            if (cam && maskSaved) cam.cullingMask = savedMask;
            maskSaved = false;
            if (root) Destroy(root.gameObject);
            cards.Clear(); motes.Clear();
            var cb = onDone; onDone = null; cb?.Invoke();
        }

        void OnDisable() { if (cam && maskSaved) { cam.cullingMask = savedMask; maskSaved = false; } }

        // ------------------------------------------------------------------ meshes
        // Inverted sphere coloured by height: deep navy above and below, brand-blue glow at the horizon.
        // The miniature shows the outside of the car only (glTF interior nodes are named INT_... / Int#...).
        bool IsInterior(Transform t)
        {
            for (; t && t != carModel; t = t.parent) if (t.name.StartsWith("INT_") || t.name.StartsWith("Int#") || t.name.StartsWith("Int_")) return true;
            return false;
        }

        static Mesh GradientDome()
        {
            var tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            var src = tmp.GetComponent<MeshFilter>().sharedMesh;
            var m = new Mesh { name = "Intro surround" };
            var v = src.vertices; m.vertices = v;
            var tris = src.triangles; for (int i = 0; i < tris.Length; i += 3) { int x = tris[i]; tris[i] = tris[i + 1]; tris[i + 1] = x; }
            m.triangles = tris;
            var cols = new Color[v.Length];
            Color top = new Color(.008f, .014f, .03f, 1), horizon = new Color(.02f, .1f, .2f, 1), floor = new Color(.004f, .008f, .016f, 1);
            for (int i = 0; i < v.Length; i++)
            {
                float y = v[i].y * 2f;                                  // -1..1
                float glow = Mathf.Exp(-Mathf.Pow((y + .12f) / .22f, 2));
                cols[i] = Color.Lerp(y > 0 ? top : floor, horizon, glow);
            }
            m.colors = cols;
            m.RecalculateBounds();
            Destroy(tmp);
            return m;
        }

        // Radial soft disc: opaque centre fading to transparent edge (vertex alpha).
        static Mesh SoftDisc(float radius, int seg = 48)
        {
            var m = new Mesh { name = "Soft disc" };
            var v = new List<Vector3> { Vector3.zero }; var c = new List<Color> { Color.white }; var tr = new List<int>();
            for (int i = 0; i <= seg; i++) { float a = i * Mathf.PI * 2 / seg; v.Add(new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0) * radius); c.Add(new Color(1, 1, 1, 0)); }
            for (int i = 1; i <= seg; i++) { tr.Add(0); tr.Add(i + 1); tr.Add(i); }
            m.SetVertices(v); m.SetColors(c); m.SetTriangles(tr, 0); m.RecalculateBounds();
            return m;
        }

        // Thin bar whose pivot is its left end (scale x = fill).
        static Mesh LeftAnchoredBar(float w, float h)
        {
            var m = new Mesh { name = "Bar" };
            m.SetVertices(new List<Vector3> { new Vector3(0, -h / 2, 0), new Vector3(0, h / 2, 0), new Vector3(w, h / 2, 0), new Vector3(w, -h / 2, 0) });
            m.SetColors(new List<Color> { Color.white, Color.white, Color.white, Color.white });
            m.SetTriangles(new List<int> { 0, 1, 2, 0, 2, 3 }, 0); m.RecalculateBounds();
            return m;
        }

        // Horizontal arc around the viewer at a given height; alpha fades towards the ends.
        static Mesh Arc(Mesh m, float radius, float halfAngle, float y, float h, int seg = 64)
        {
            if (!m) m = new Mesh { name = "Horizon arc" };
            var v = new List<Vector3>(); var c = new List<Color>(); var tr = new List<int>();
            for (int i = 0; i <= seg; i++)
            {
                float f = i / (float)seg, a = Mathf.Lerp(-halfAngle, halfAngle, f) * Mathf.Deg2Rad;
                Vector3 p = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * radius;
                float alpha = 1 - Mathf.Pow(Mathf.Abs(f * 2 - 1), 1.6f);
                v.Add(p + Vector3.up * (y - h / 2)); v.Add(p + Vector3.up * (y + h / 2));
                c.Add(new Color(1, 1, 1, alpha)); c.Add(new Color(1, 1, 1, alpha));
                if (i > 0) { int b = i * 2; tr.Add(b - 2); tr.Add(b - 1); tr.Add(b + 1); tr.Add(b - 2); tr.Add(b + 1); tr.Add(b); }
            }
            m.Clear(); m.SetVertices(v); m.SetColors(c); m.SetTriangles(tr, 0); m.RecalculateBounds();
            return m;
        }
    }
}

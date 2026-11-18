using System;
using TMPro;
using UnityEngine;

namespace Tatweer
{
    // Brief branded introduction (~7 s, skippable with A / B / trigger / Enter): calm dark surround, company mark,
    // title, a softly lit miniature of the white Patrol, then a fade into the welcome menu. Built from existing
    // assets at runtime (no video). World-locked in front of the seated user; head tracking is never touched.
    [DefaultExecutionOrder(130)]
    public class IntroSequence : MonoBehaviour
    {
        public static IntroSequence Instance { get; private set; }
        public DrivingSimulator simulator;
        public Transform head;
        public Transform carModel;                 // the Patrol model to show in miniature
        public float duration = 7.2f;
        public bool playOnStart = true;

        public bool Playing { get; private set; }
        Transform root, dome, content, mini;
        MeshRenderer domeR, lineR;
        TextMeshPro title, sub, skip;
        MeshRenderer logo; Material logoMat;
        float t; Action onDone; bool skipping; float skipT;
        AudioSource sfx;

        void Awake() { Instance = this; }

        public void Play(Action done)
        {
            onDone = done; t = 0; skipping = false; Playing = true;
            Build();
        }

        void Build()
        {
            if (root) Destroy(root.gameObject);
            root = new GameObject("Intro").transform; root.SetParent(transform, false);
            // dark surround: inverted sphere around the head, drawn over the scene
            dome = new GameObject("Surround").transform; dome.SetParent(root, false); dome.localScale = Vector3.one * 6f;
            var mesh = InvertedSphere();
            dome.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            domeR = dome.gameObject.AddComponent<MeshRenderer>(); domeR.sharedMaterial = UiKit.PanelMaterial; domeR.sortingOrder = 30;   // above the scene and cockpit text, below the intro content (40-60)
            dome.gameObject.layer = UiKit.UiLayer;
            UiKit.SetColor(domeR, new Color(.02f, .03f, .05f, 1));

            content = new GameObject("Content").transform; content.SetParent(root, false);
            var car = simulator ? simulator.transform : transform;
            Vector3 eye = head ? head.position : car.position + Vector3.up * 1.6f;
            Vector3 fwd = Vector3.ProjectOnPlane(car.forward, Vector3.up).normalized;
            content.SetPositionAndRotation(eye + fwd * 2.0f, Quaternion.LookRotation(fwd, Vector3.up));
            dome.position = eye;

            var textTop = UiKit.TextMaterial ? new Material(UiKit.TextMaterial) { renderQueue = 4040 } : null;
            TextMeshPro T(string s, float h, Color c, float y, FontStyles st)
            {
                var x = UiKit.Label(content, "Intro text", s, h, c, new Vector3(0, y, 0), 1.6f, TextAlignmentOptions.Center, st, 60);
                if (textTop) x.fontSharedMaterial = textTop; x.alpha = 0; return x;
            }
            logoMat = new Material(UiKit.LogoMaterial) { renderQueue = 4040 };
            logo = UiKit.Logo(content, .42f, new Vector3(0, .36f, 0), 60, logoMat);
            UiKit.SetColor(logo, new Color(1, 1, 1, 0));
            lineR = UiKit.Shape(content, "Line", UiKit.RoundedRect(.6f, .006f, .003f), UiKit.Accent, new Vector3(0, .205f, 0), 59);
            lineR.sharedMaterial = new Material(UiKit.PanelMaterial) { renderQueue = 4030 };
            lineR.transform.localScale = new Vector3(0, 1, 1);
            title = T(UiKit.BrandOfficial, .07f, UiKit.Text, .13f, FontStyles.Bold);
            sub = T("Abu Dhabi  ·  Nissan Patrol", .03f, UiKit.TextDim, .06f, FontStyles.Normal);
            skip = T("Press any button to skip", .02f, UiKit.TextDim, -.42f, FontStyles.Normal);

            // miniature Patrol, lit by a soft key light; drawn after the surround (queue + sorting order above it)
            if (carModel)
            {
                mini = new GameObject("Miniature Patrol").transform; mini.SetParent(content, false);
                mini.localPosition = new Vector3(0, -.22f, .15f);
                foreach (var mf in carModel.GetComponentsInChildren<MeshFilter>())
                {
                    var src = mf.GetComponent<MeshRenderer>(); if (!src || !src.enabled) continue;
                    var go = new GameObject(mf.name); go.transform.SetParent(mini, false);
                    Matrix4x4 m = carModel.parent.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                    go.transform.localPosition = m.GetColumn(3); go.transform.localRotation = m.rotation; go.transform.localScale = m.lossyScale;
                    go.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                    var r = go.AddComponent<MeshRenderer>();
                    var mats = src.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++) mats[i] = new Material(mats[i]) { renderQueue = 4020 };
                    r.sharedMaterials = mats; r.sortingOrder = 40; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                mini.localScale = Vector3.zero;
                var lightGo = new GameObject("Key light"); lightGo.transform.SetParent(content, false);
                lightGo.transform.localPosition = new Vector3(-.6f, .6f, -.6f);
                var l = lightGo.AddComponent<Light>(); l.type = LightType.Point; l.range = 2.5f; l.intensity = 2.2f; l.color = new Color(1f, .95f, .88f);
            }
            if (!sfx) { sfx = gameObject.AddComponent<AudioSource>(); sfx.playOnAwake = false; sfx.spatialBlend = 0; sfx.volume = .35f; }
        }

        void Update()
        {
            if (!Playing) return;
            float dt = Time.deltaTime; t += dt;      // time scale is 1 during the intro
            var inp = DriverInput.Instance;
            if (!skipping && t > .4f && inp && (inp.APressed || inp.BPressed || inp.XPressed || inp.YPressed || inp.RightTrigger > .8f || inp.LeftTrigger > .8f)) { skipping = true; skipT = 0; }
            float a(float start, float len) => Mathf.SmoothStep(0, 1, Mathf.Clamp01((t - start) / len));
            float outFade = skipping ? Mathf.Clamp01(skipT / .45f) : a(duration - 1.1f, 1.1f);
            if (skipping) skipT += dt;
            float vis = 1 - outFade;
            UiKit.SetColor(logo, new Color(1, 1, 1, a(.5f, 1.0f) * vis));
            lineR.transform.localScale = new Vector3(a(1.2f, 1.0f), 1, 1);
            UiKit.SetColor(lineR, UiKit.WithAlpha(UiKit.Accent, vis));
            title.alpha = a(1.9f, .9f) * vis;
            sub.alpha = a(2.4f, .9f) * vis * .9f;
            skip.alpha = a(1.0f, 1f) * vis * .7f;
            if (mini)
            {
                float s = a(3.0f, 1.2f) * .095f;
                mini.localScale = Vector3.one * s;
                mini.localRotation = Quaternion.Euler(0, 205 + t * 9f, 0);       // slow, gentle turn
            }
            if (dome && head) dome.position = head.position;
            UiKit.SetColor(domeR, new Color(.02f, .03f, .05f, Mathf.Lerp(1, 0, Mathf.SmoothStep(0, 1, outFade))));
            if ((skipping && skipT > .5f) || t > duration) Finish();
        }

        public void Skip() { if (Playing && !skipping) { skipping = true; skipT = 0; } }
        // Immediate finish (editor tests).
        public void SkipNow() { if (Playing) Finish(); }

        void Finish()
        {
            Playing = false;
            if (root) Destroy(root.gameObject);
            var cb = onDone; onDone = null; cb?.Invoke();
        }

        static Mesh InvertedSphere()
        {
            var tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            var src = tmp.GetComponent<MeshFilter>().sharedMesh;
            var m = new Mesh { name = "Intro surround" };
            m.vertices = src.vertices;
            var tris = src.triangles; for (int i = 0; i < tris.Length; i += 3) { int x = tris[i]; tris[i] = tris[i + 1]; tris[i + 1] = x; }
            m.triangles = tris;
            var cols = new Color[src.vertexCount]; for (int i = 0; i < cols.Length; i++) cols[i] = Color.white; m.colors = cols;
            m.RecalculateBounds();
            Destroy(tmp);
            return m;
        }
    }
}

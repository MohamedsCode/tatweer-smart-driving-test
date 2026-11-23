using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace Tatweer
{
    // Shared look for every XR overlay and menu: one palette, one font, one panel style.
    // Overlay materials draw after the scene with depth testing off (always readable, never z-fights with the cockpit);
    // all overlay content sits beyond the windscreen so its stereo depth stays plausible.
    public static class UiKit
    {
        // Design tokens (Docs/Research/VR_UI_RESEARCH.md s3.3): neutral graphite surfaces (never darker than the Quest
        // LCD can show cleanly), near-white text, brand blue only for actions / focus, status colours only on icons and
        // a thin keyline - never as panel fills.
        public static readonly Color Panel = new Color(.110f, .129f, .157f, .96f);     // surface.menu   #1C2128 @ 96%
        public static readonly Color HudChip = new Color(.110f, .129f, .157f, .80f);   // surface.hud    #1C2128 @ 80%
        public static readonly Color Raised = new Color(.149f, .173f, .208f, 1f);      // surface.raised #262C35
        public static readonly Color PanelEdge = new Color(1f, 1f, 1f, .10f);
        public static readonly Color Text = new Color(.902f, .918f, .941f, 1f);        // text.primary   #E6EAF0
        public static readonly Color TextDim = new Color(.655f, .690f, .737f, 1f);     // text.secondary #A7B0BC
        // TATWEER brand colours (sampled from the supplied logo): light blue #009BDE, deep blue #0055B8, grey #6D6E71.
        public static readonly Color BrandLightBlue = new Color(0f, .608f, .871f, 1f);
        public static readonly Color BrandBlue = new Color(0f, .333f, .722f, 1f);
        public static readonly Color BrandGrey = new Color(.427f, .431f, .443f, 1f);
        public static readonly Color Accent = new Color(0f, .608f, .871f, 1f);       // brand light blue: actions / focus only
        public static readonly Color Button = new Color(.149f, .173f, .208f, 1f);
        public static readonly Color ButtonHot = new Color(0f, .608f, .871f, 1f);
        public static readonly Color High = new Color(1f, .302f, .239f, 1f);          // status.critical #FF4D3D
        public static readonly Color Medium = new Color(1f, .690f, .125f, 1f);        // status.caution  #FFB020
        public static readonly Color Low = new Color(.655f, .690f, .737f, 1f);        // neutral (no second blue)
        public static readonly Color Success = new Color(.239f, .839f, .549f, 1f);    // status.ok       #3DD68C
        public static Color Critical => High;
        public static Color Caution => Medium;

        // Type scale in degrees of cap height (s3.2): metres = tan(deg) x distance.
        public const float TypeDisplay = 1.30f, TypeTitle = 1.00f, TypeBody = .80f, TypeCaption = .62f, TypeLegal = .50f;
        public static float Cap(float degrees, float distance) => Mathf.Tan(degrees * Mathf.Deg2Rad) * distance;

        // Depth-tested variants for diegetic UI on cockpit surfaces (the wheel and hands occlude them correctly).
        static Material depthPanelMat;
        public static Material DepthPanelMaterial
        {
            get { if (!depthPanelMat) depthPanelMat = Resources.Load<Material>("UI/UIDepthPanel"); return depthPanelMat ? depthPanelMat : PanelMaterial; }
        }
        public static Material DepthTextMaterial => Font ? Font.material : TextMaterial;

        // Product naming (user-facing). Internal project / class names are unchanged.
        public const string BrandCompany = "TATWEER";
        public const string BrandTitle = "SMART DRIVING TEST";
        public const string BrandOfficial = "Smart Driving Test Experience";
        public const int UiLayer = 5;           // built-in "UI" layer; excluded from mirror cameras
        static Material panelMat, textMat, logoMat, logoLightMat;
        public static Material LogoMaterial
        {
            get { if (!logoMat) logoMat = Resources.Load<Material>("UI/UILogo"); return logoMat; }
        }

        public const float LogoAspect = 384f / 612f;          // TatweerLogo source artwork, height / width

        // Logo variant for dark surfaces: the grey lettering is recoloured near-white (Resources/UI/TatweerLogoLight).
        public static Material LogoLightMaterial
        {
            get
            {
                if (logoLightMat) return logoLightMat;
                var tex = Resources.Load<Texture2D>("UI/TatweerLogoLight");
                if (!tex || !LogoMaterial) return LogoMaterial;
                tex.wrapMode = TextureWrapMode.Clamp;
                logoLightMat = new Material(LogoMaterial) { name = "UILogoLight", mainTexture = tex };
                return logoLightMat;
            }
        }

        // The company logo as a textured quad (original proportions; height follows the texture aspect).
        public static MeshRenderer Logo(Transform parent, float width, Vector3 localPos, int order, Material material = null)
        {
            var mat = material ? material : LogoLightMaterial;     // every UI surface is dark
            float h = width * LogoAspect;     // fixed source proportions (never derived from an imported/resized texture)
            var m = new Mesh { name = "Logo quad" };
            m.SetVertices(new List<Vector3> { new Vector3(-width / 2, -h / 2, 0), new Vector3(-width / 2, h / 2, 0), new Vector3(width / 2, h / 2, 0), new Vector3(width / 2, -h / 2, 0) });
            m.SetUVs(0, new List<Vector2> { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) });
            m.SetColors(new List<Color> { Color.white, Color.white, Color.white, Color.white });
            m.SetTriangles(new List<int> { 0, 1, 2, 0, 2, 3 }, 0); m.RecalculateBounds();
            var r = Shape(parent, "Company logo", m, Color.white, localPos, order);
            r.sharedMaterial = mat;
            return r;
        }
        public static Material PanelMaterial
        {
            get
            {
                if (!panelMat) panelMat = Resources.Load<Material>("UI/UIOverlayPanel");
                return panelMat;
            }
        }
        public static Material TextMaterial
        {
            get
            {
                if (!textMat) textMat = Resources.Load<Material>("UI/UIOverlayText");
                return textMat;
            }
        }
        static TMP_FontAsset font;
        public static TMP_FontAsset Font
        {
            get
            {
                if (!font) font = Resources.Load<TMP_FontAsset>("UI/UIFont");
                if (!font) font = TMP_Settings.defaultFontAsset;
                return font;
            }
        }

        static readonly Dictionary<string, Mesh> meshCache = new Dictionary<string, Mesh>();

        // Rounded rectangle (centre origin, XY plane, facing -Z) with a soft 1-vertex-ring edge for anti-aliasing.
        public static Mesh RoundedRect(float w, float h, float r, int seg = 6)
        {
            string key = $"rr{w:0.###}_{h:0.###}_{r:0.###}_{seg}";
            if (meshCache.TryGetValue(key, out var cached) && cached) return cached;
            var outline = new List<Vector2>();
            r = Mathf.Min(r, Mathf.Min(w, h) * .5f);
            Vector2[] centres = { new Vector2(w / 2 - r, h / 2 - r), new Vector2(-w / 2 + r, h / 2 - r), new Vector2(-w / 2 + r, -h / 2 + r), new Vector2(w / 2 - r, -h / 2 + r) };
            for (int c = 0; c < 4; c++)
                for (int i = 0; i <= seg; i++)
                {
                    float a = (c * 90 + i * 90f / seg) * Mathf.Deg2Rad;
                    outline.Add(centres[c] + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r);
                }
            return Fan(key, outline, Mathf.Min(w, h) * .012f);
        }

        // Outline of a rounded rectangle (stroke of the given thickness, centred on the edge).
        public static Mesh RoundedRectOutline(float w, float h, float r, float thickness, int seg = 8)
        {
            string key = $"rro{w:0.####}_{h:0.####}_{r:0.####}_{thickness:0.#####}";
            if (meshCache.TryGetValue(key, out var cached) && cached) return cached;
            r = Mathf.Min(r, Mathf.Min(w, h) * .5f);
            Vector2[] centres = { new Vector2(w / 2 - r, h / 2 - r), new Vector2(-w / 2 + r, h / 2 - r), new Vector2(-w / 2 + r, -h / 2 + r), new Vector2(w / 2 - r, -h / 2 + r) };
            var v = new List<Vector3>(); var tr = new List<int>(); var col = new List<Color>();
            for (int c = 0; c < 4; c++)
                for (int i = 0; i <= seg; i++)
                {
                    float a = (c * 90 + i * 90f / seg) * Mathf.Deg2Rad;
                    Vector2 n = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    v.Add(centres[c] + n * (r + thickness / 2)); v.Add(centres[c] + n * Mathf.Max(0, r - thickness / 2));
                    col.Add(Color.white); col.Add(Color.white);
                }
            int count = v.Count / 2;
            for (int i = 0; i < count; i++)
            {
                int j = (i + 1) % count;
                tr.Add(i * 2); tr.Add(j * 2); tr.Add(i * 2 + 1);
                tr.Add(i * 2 + 1); tr.Add(j * 2); tr.Add(j * 2 + 1);
            }
            var m = new Mesh { name = key };
            m.SetVertices(v); m.SetColors(col); m.SetTriangles(tr, 0); m.RecalculateBounds();
            meshCache[key] = m;
            return m;
        }

        public static Mesh Disc(float radius, int seg = 48)
        {
            string key = $"disc{radius:0.####}_{seg}";
            if (meshCache.TryGetValue(key, out var cached) && cached) return cached;
            var outline = new List<Vector2>();
            for (int i = 0; i < seg; i++) { float a = i * Mathf.PI * 2 / seg; outline.Add(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius); }
            return Fan(key, outline, radius * .03f);
        }

        public static Mesh Ring(float inner, float outer, int seg = 64)
        {
            string key = $"ring{inner:0.####}_{outer:0.####}_{seg}";
            if (meshCache.TryGetValue(key, out var cached) && cached) return cached;
            var v = new List<Vector3>(); var col = new List<Color>(); var t = new List<int>();
            float f = (outer - inner) * .08f;
            float[] radii = { inner - f, inner + f, outer - f, outer + f };
            float[] alpha = { 0, 1, 1, 0 };
            for (int i = 0; i <= seg; i++)
            {
                float a = i * Mathf.PI * 2 / seg;
                var d = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0);
                for (int k = 0; k < 4; k++) { v.Add(d * radii[k]); col.Add(new Color(1, 1, 1, alpha[k])); }
                if (i == seg) continue;
                for (int k = 0; k < 3; k++)
                {
                    int a0 = i * 4 + k, b0 = (i + 1) * 4 + k;
                    t.AddRange(new[] { a0, b0, a0 + 1, a0 + 1, b0, b0 + 1 });
                }
            }
            var m = new Mesh { name = key }; m.SetVertices(v); m.SetColors(col); m.SetTriangles(t, 0); m.RecalculateBounds();
            meshCache[key] = m;
            return m;
        }

        static Mesh Fan(string key, List<Vector2> outline, float feather)
        {
            var v = new List<Vector3> { Vector3.zero }; var col = new List<Color> { Color.white }; var t = new List<int>();
            int n = outline.Count;
            Vector2 centroid = Vector2.zero; foreach (var p in outline) centroid += p; centroid /= n;
            foreach (var p in outline) { v.Add(p); col.Add(Color.white); }
            foreach (var p in outline) { Vector2 d = (p - centroid).normalized; v.Add(p + d * feather); col.Add(new Color(1, 1, 1, 0)); }
            for (int i = 0; i < n; i++)
            {
                int a = 1 + i, b = 1 + (i + 1) % n;
                t.AddRange(new[] { 0, b, a });
                int oa = 1 + n + i, ob = 1 + n + (i + 1) % n;
                t.AddRange(new[] { a, b, ob, a, ob, oa });
            }
            var m = new Mesh { name = key }; m.SetVertices(v); m.SetColors(col); m.SetTriangles(t, 0); m.RecalculateBounds();
            meshCache[key] = m;
            return m;
        }

        // Tick and cross drawn as geometry (the UI font has no check-mark glyphs).
        public static Mesh Tick(float size) => Strokes("tick" + size, size, new[] { new Vector2(-.38f, .02f), new Vector2(-.1f, -.3f), new Vector2(-.1f, -.3f), new Vector2(.42f, .34f) });
        public static Mesh Cross(float size) => Strokes("cross" + size, size, new[] { new Vector2(-.32f, -.32f), new Vector2(.32f, .32f), new Vector2(-.32f, .32f), new Vector2(.32f, -.32f) });
        static Mesh Strokes(string key, float size, Vector2[] segs)
        {
            if (meshCache.TryGetValue(key, out var cached) && cached) return cached;
            var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
            float w = .085f * size;
            for (int i = 0; i + 1 < segs.Length; i += 2)
            {
                Vector3 a = segs[i] * size, b = segs[i + 1] * size, d = (b - a).normalized, n = new Vector3(-d.y, d.x, 0) * w;
                a -= d * w * .9f; b += d * w * .9f;
                int s = v.Count; v.AddRange(new[] { a - n, a + n, b + n, b - n }); for (int k = 0; k < 4; k++) c.Add(Color.white);
                t.AddRange(new[] { s, s + 1, s + 2, s, s + 2, s + 3 });
            }
            var m = new Mesh { name = key }; m.SetVertices(v); m.SetColors(c); m.SetTriangles(t, 0); m.RecalculateBounds();
            meshCache[key] = m; return m;
        }

        public static MeshRenderer Shape(Transform parent, string name, Mesh mesh, Color color, Vector3 localPos, int order)
        {
            var go = new GameObject(name) { layer = UiLayer };
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = PanelMaterial;
            mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            mr.sortingOrder = order;
            SetColor(mr, color);
            return mr;
        }

        static MaterialPropertyBlock block;
        public static void SetColor(Renderer r, Color c)
        {
            if (block == null) block = new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            block.SetColor("_Color", c);
            r.SetPropertyBlock(block);
        }

        // World-space text: 'height' is the cap-to-baseline line height in metres.
        // ---- UI sounds: a soft tick on hover / focus move and a short two-tone chime on select. Synthesised once
        // (no audio assets), 2D, quiet, and they keep playing while the game is paused (menus).
        static AudioSource uiAudio; static AudioClip uiHoverClip, uiSelectClip;
        public static int UiSoundsPlayed { get; private set; }

        public static void PlayUiSound(bool select)
        {
            if (!Application.isPlaying) return;
            if (!uiAudio)
            {
                var go = new GameObject("UI sounds");
                Object.DontDestroyOnLoad(go);
                uiAudio = go.AddComponent<AudioSource>();
                uiAudio.playOnAwake = false; uiAudio.spatialBlend = 0f; uiAudio.ignoreListenerPause = true; uiAudio.priority = 40;
                uiHoverClip = Blip("UI hover", .035f, new[] { 1900f }, .5f);
                uiSelectClip = Blip("UI select", .11f, new[] { 880f, 1320f }, .7f);
            }
            uiAudio.PlayOneShot(select ? uiSelectClip : uiHoverClip, select ? .32f : .14f);
            UiSoundsPlayed++;
        }

        // A soft two-note descending alert for safety-critical warnings (the voice is reserved for instructions).
        static AudioClip alertClip; static float lastAlert = -9;
        public static void PlayAlertSound()
        {
            if (!Application.isPlaying || Time.unscaledTime - lastAlert < 1.5f) return;
            lastAlert = Time.unscaledTime;
            PlayUiSound(false);                                   // makes sure the 2D UI source exists
            if (!alertClip) alertClip = Blip("UI alert", .32f, new[] { 988f, 740f }, .75f);
            uiAudio.PlayOneShot(alertClip, .42f);
        }

        static AudioClip Blip(string name, float seconds, float[] tones, float gain)
        {
            const int rate = 44100;
            int n = Mathf.CeilToInt(seconds * rate), seg = n / tones.Length;
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                int k = Mathf.Min(tones.Length - 1, i / Mathf.Max(1, seg));
                float t = (float)i / rate, local = (float)(i - k * seg) / Mathf.Max(1, seg);
                float env = Mathf.Min(1f, local * 40f) * Mathf.Exp(-local * 5f);            // fast attack, soft decay per tone
                data[i] = gain * env * (Mathf.Sin(2 * Mathf.PI * tones[k] * t) * .8f + Mathf.Sin(4 * Mathf.PI * tones[k] * t) * .12f);
            }
            var clip = AudioClip.Create(name, n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        public static TextMeshPro Label(Transform parent, string name, string text, float height, Color color, Vector3 localPos, float width, TextAlignmentOptions align = TextAlignmentOptions.Center, FontStyles style = FontStyles.Normal, int order = 10)
        {
            var go = new GameObject(name) { layer = UiLayer };
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var t = go.AddComponent<TextMeshPro>();
            t.font = Font;
            if (TextMaterial) t.fontSharedMaterial = TextMaterial;
            t.text = text;
            t.fontSize = height * 10f / .72f;   // TMP 3D: font size 10 -> ~1 m line; cap height ~0.72 of that
            t.color = color;
            t.alignment = align;
            t.fontStyle = style;
            t.enableWordWrapping = true;
            t.overflowMode = TextOverflowModes.Overflow;
            t.rectTransform.sizeDelta = new Vector2(width, height * 3f);
            t.sortingOrder = order;
            var mr = go.GetComponent<MeshRenderer>();
            mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return t;
        }

        public static Color WithAlpha(Color c, float a) { c.a *= a; return c; }

        // ------------------------------------------------------------------ popup layout standard
        // Every HUD popup (safety warning, mistake, info, success, navigation) uses these tokens, in degrees of visual
        // angle so they read the same at any panel distance. Panels are sized FROM their content; nothing is fixed-width.
        public const float PopPadX = .55f, PopPadY = .36f, PopGap = .36f, PopIcon = 1.05f, PopKey = .14f, PopRadius = .34f;
        public const float PopMaxText = 16f;     // widest text line (~26 characters); longer copy wraps (balanced) instead of growing
        public const int PopMaxLines = 2;        // beyond this the copy is cut to two lines (callers keep copy short)
        public struct PopMetrics { public float padX, padY, gap, icon, key, radius, maxText; }
        public static PopMetrics Pop(float distance) => new PopMetrics
        {
            padX = Cap(PopPadX, distance), padY = Cap(PopPadY, distance), gap = Cap(PopGap, distance), icon = Cap(PopIcon, distance),
            key = Cap(PopKey, distance), radius = Cap(PopRadius, distance), maxText = Cap(PopMaxText, distance)
        };

        // Lays out a TextMeshPro block for 's' and returns its box (width, height) in the label's local units; the label's
        // rect is set to that box. One line when it fits within maxWidth; otherwise word-wrapped at the NARROWEST width
        // that keeps the same line count (balanced lines, no single-word orphan); never more than maxLines.
        // Call only when the text changes (it forces a few mesh updates).
        public static Vector2 FitText(TextMeshPro t, string s, float maxWidth, int maxLines) => FitText(t, s, maxWidth, maxLines, out _);

        // yOffset: add to the label's local y so the line box (first ascender .. last descender) is centred on its slot
        public static Vector2 FitText(TextMeshPro t, string s, float maxWidth, int maxLines, out float yOffset)
        {
            // TextMeshPro does not lay out text on an inactive object (line count reads 0), and popups are inactive
            // while hidden: activate the chain for the measurement (same frame, nothing is rendered) and restore it.
            var off = new System.Collections.Generic.List<GameObject>();
            for (var tr = t.transform; tr; tr = tr.parent) if (!tr.gameObject.activeSelf) off.Add(tr.gameObject);
            foreach (var g in off) g.SetActive(true);
            try { return FitTextActive(t, s, maxWidth, maxLines, out yOffset); }
            finally { for (int i = off.Count - 1; i >= 0; i--) off[i].SetActive(false); }
        }

        static Vector2 FitTextActive(TextMeshPro t, string s, float maxWidth, int maxLines, out float yOffset)
        {
            s = s ?? "";
            t.text = s;
            t.overflowMode = TextOverflowModes.Overflow; t.maxVisibleLines = 99;
            t.enableWordWrapping = false;
            Vector2 one = t.GetPreferredValues(s);
            float width;
            if (one.x <= maxWidth) width = one.x * 1.01f + .001f;
            else
            {
                t.enableWordWrapping = true;
                int Lines(float w) { t.rectTransform.sizeDelta = new Vector2(w, 100f); t.ForceMeshUpdate(); return Mathf.Max(1, t.textInfo.lineCount); }
                var words = s.Split(' ');
                // keep the last two words together (no single-word last line)
                string Glue(string[] w, int count, string tail) => count >= 3
                    ? string.Join(" ", w, 0, count - 2) + " <nobr>" + w[count - 2] + " " + w[count - 1] + tail + "</nobr>"
                    : string.Join(" ", w, 0, count) + tail;
                t.text = Glue(words, words.Length, "");
                int n = Lines(maxWidth);
                if (n > maxLines)
                {
                    // concise fallback: as many whole words as fit in maxLines lines, then "..."
                    int lo = 1, hi = words.Length - 1;
                    while (lo < hi) { int mid = (lo + hi + 1) / 2; t.text = Glue(words, mid, "..."); if (Lines(maxWidth) <= maxLines) lo = mid; else hi = mid - 1; }
                    t.text = Glue(words, lo, "...");
                    n = Lines(maxWidth);
                }
                float lw = Mathf.Min(maxWidth, one.x / n), hw = maxWidth;
                for (int i = 0; i < 8; i++) { float mid = (lw + hw) * .5f; if (Lines(mid) <= n) hw = mid; else lw = mid; }
                width = hw * 1.01f;
            }
            // height from the line metrics (ascender of the first line to descender of the last line), so every
            // one-line popup has the same height whatever its letters
            t.rectTransform.sizeDelta = new Vector2(width, 100f); t.ForceMeshUpdate();
            int lines = Mathf.Max(1, t.textInfo.lineCount), shown = Mathf.Min(lines, maxLines);
            var li = t.textInfo.lineInfo;
            float h = li[0].ascender - li[shown - 1].descender;
            if (lines > maxLines) t.maxVisibleLines = maxLines;
            var size = new Vector2(width, h);
            t.rectTransform.sizeDelta = size; t.ForceMeshUpdate();
            li = t.textInfo.lineInfo; shown = Mathf.Clamp(Mathf.Min(t.textInfo.lineCount, maxLines), 1, li.Length);
            float top = li[0].ascender, bottom = li[shown - 1].descender;
            yOffset = -(top + bottom) * .5f;
            size.y = top - bottom;
            return size;
        }
    }
}

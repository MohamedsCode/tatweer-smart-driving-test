using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DesertDrive;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// Phase 3: driver POV, instrument cluster, real mirrors, legacy cockpit text removal.
public static partial class WorldBuilder
{
    // Driver's eye in car space (ground = y 0.2): 1.56 m above the road, left-hand-drive seat centre line.
    static readonly Vector3 QaEyeLocal = new Vector3(-.52f, 1.765f, -.17f);

    static string QaOp2(string op)
    {
        switch (op)
        {
            case "qa-cockpit": return QaCockpit();
            case "qa-cockpit-capture": return QaCockpitCapture("after");
            case "qa-cockpit-capture-before": return QaCockpitCapture("before");
            default: return QaOp3(op);
        }
    }

    static string QaCockpit()
    {
        var log = new StringBuilder();
        var sim = (DrivingSimulator)FindDriver();
        var root = sim.transform;
        var model = root.Find(ModelName);
        var origin = sim.head.parent;

        // ---------------------------------------------------------------- 1. legacy cockpit text / HUD / mirrors
        int removed = 0;
        void Kill(Transform t) { if (t) { Object.DestroyImmediate(t.gameObject); removed++; } }
        foreach (var t in root.Cast<Transform>().Where(t => t.name == "Instrument binnacle" || t.name == "Live cluster" || t.name == "Mirror surfaces" || t.name == "Rear mirror camera" || t.name == "Mirrors").ToArray()) Kill(t);
        Kill(sim.head.Find("HUD speed limit"));
        var oldSys = root.GetComponent<RearMirrorSystem>(); if (oldSys) { Object.DestroyImmediate(oldSys); removed++; }
        sim.display = null;
        var screen = root.Find("Infotainment screen");
        if (screen)
        {
            foreach (var tm in screen.GetComponentsInChildren<TextMesh>(true)) Kill(tm.transform);
            foreach (var tm in screen.GetComponentsInChildren<TextMeshPro>(true)) Kill(tm.transform);
            CockpitText(screen, "Brand", "PATROL", .016f, new Color(.9f, .92f, .95f), new Vector3(0, .012f, -.004f), .2f, FontStyles.Bold);
            CockpitText(screen, "Sub-brand", "NISMO", .009f, new Color(.86f, .1f, .12f), new Vector3(0, -.014f, -.004f), .2f, FontStyles.Bold);
        }
        sim.instructions = null;
        var ins = Object.FindFirstObjectByType<DesertDrive.RoadRules.InstructorWarningManager>();
        if (ins) { ins.subtitle = null; ins.subtitleBacking = null; EditorUtility.SetDirty(ins); }
        log.AppendLine($"Removed {removed} legacy cockpit objects (floating TextMesh read-outs, old HUD, pasted mirror quads, wide rear camera).");

        // ---------------------------------------------------------------- 2. driver's eye
        origin.localPosition = QaEyeLocal; origin.localRotation = Quaternion.identity;
        sim.head.localPosition = Vector3.zero; sim.head.localRotation = Quaternion.identity;
        var cam = sim.head.GetComponent<Camera>(); cam.nearClipPlane = .05f;
        log.AppendLine($"Driver eye set to {QaEyeLocal.ToString("F3")} car-local ({QaEyeLocal.y - .2f:0.00} m above the road).");

        // ---------------------------------------------------------------- 3. remove the model's blobby door-mirror housings
        int cut = 0;
        foreach (var mf in model.GetComponentsInChildren<MeshFilter>(true))
        {
            var mr = mf.GetComponent<MeshRenderer>(); var src = mf.sharedMesh; if (!src || !mr) continue;
            var m2r = root.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            var v = src.vertices;
            var subs = new List<int[]>(); bool changed = false;
            for (int s = 0; s < src.subMeshCount; s++)
            {
                var idx = src.GetIndices(s); var keep = new List<int>(idx.Length);
                string fin = s < mr.sharedMaterials.Length && mr.sharedMaterials[s] ? mr.sharedMaterials[s].name : "";
                for (int t = 0; t < idx.Length; t += 3)
                {
                    Vector3 c = (m2r.MultiplyPoint3x4(v[idx[t]]) + m2r.MultiplyPoint3x4(v[idx[t + 1]]) + m2r.MultiplyPoint3x4(v[idx[t + 2]])) / 3;
                    bool housing = Mathf.Abs(c.x) > .935f && c.y > 1.38f && c.y < 1.78f && c.z > .4f && c.z < 1.0f && fin != Finishes["Glass"].Key;
                    if (housing) { cut++; changed = true; continue; }
                    keep.Add(idx[t]); keep.Add(idx[t + 1]); keep.Add(idx[t + 2]);
                }
                subs.Add(keep.ToArray());
            }
            if (!changed) continue;
            var mesh = Object.Instantiate(src); mesh.name = src.name.Replace("(Clone)", "") ;
            for (int s = 0; s < subs.Count; s++) mesh.SetIndices(subs[s], MeshTopology.Triangles, s);
            mesh.RecalculateBounds();
            string path = VehicleFolder + "/Processed/" + mf.name.Replace('#', '_').Replace(' ', '_') + "_qa.asset";
            AssetDatabase.DeleteAsset(path); AssetDatabase.CreateAsset(mesh, path);
            mf.sharedMesh = mesh;
        }
        log.AppendLine($"Removed {cut} triangles of the source model's door-mirror housings (replaced below).");

        // ---------------------------------------------------------------- 4. mirrors
        BuildMirrors(root, model, sim, log);

        // ---------------------------------------------------------------- 5. instrument cluster
        var cluster = root.Find("Patrol live cluster");
        if (cluster) BuildQaCluster(cluster, sim, log);

        SaveSceneNow();
        File.WriteAllText(QaDir + "/cockpit-install.txt", log.ToString());
        return log.ToString();
    }

    // ------------------------------------------------------------------ text for cockpit displays (depth-tested)
    static Material cockpitTextMat;
    static Material CockpitTextMaterial()
    {
        if (cockpitTextMat) return cockpitTextMat;
        string path = VehicleFolder + "/Materials/Cockpit TMP.mat";
        var font = TMP_Settings.defaultFontAsset;
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(font.material); AssetDatabase.CreateAsset(m, path); }
        m.shader = Shader.Find("DesertDrive/TMP Cockpit");
        m.SetTexture("_MainTex", font.material.GetTexture("_MainTex"));
        m.SetFloat("_TextureWidth", font.material.GetFloat("_TextureWidth"));
        m.SetFloat("_TextureHeight", font.material.GetFloat("_TextureHeight"));
        m.SetFloat("_GradientScale", font.material.GetFloat("_GradientScale"));
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return cockpitTextMat = m;
    }

    static TextMeshPro CockpitText(Transform parent, string name, string text, float height, Color col, Vector3 local, float width, FontStyles style = FontStyles.Normal, TextAlignmentOptions align = TextAlignmentOptions.Center)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = local;
        var t = go.AddComponent<TextMeshPro>();
        t.font = TMP_Settings.defaultFontAsset;
        t.fontSharedMaterial = CockpitTextMaterial();
        t.text = text; t.color = col; t.fontStyle = style; t.alignment = align;
        t.fontSize = height * 10f / .72f;
        t.enableWordWrapping = false;
        t.rectTransform.sizeDelta = new Vector2(width, height * 2.5f);
        var mr = go.GetComponent<MeshRenderer>(); mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
        return t;
    }

    static Material CockpitUnlitMaterial(string name, float offsetUnits = -1)
    {
        string path = VehicleFolder + "/Materials/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(Shader.Find("DesertDrive/CockpitUnlit")); AssetDatabase.CreateAsset(m, path); }
        m.shader = Shader.Find("DesertDrive/CockpitUnlit");
        m.SetColor("_Color", Color.white); m.SetFloat("_OffsetUnits", offsetUnits); m.SetFloat("_OffsetFactor", offsetUnits < 0 ? -1 : 0);
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return m;
    }

    // Rounded-rectangle outline in the XY plane (counter-clockwise), optional per-axis scale.
    static List<Vector2> RoundLoop(float w, float h, float r, int seg = 5)
    {
        var o = new List<Vector2>(); r = Mathf.Min(r, Mathf.Min(w, h) * .5f - .0005f);
        Vector2[] cs = { new Vector2(w / 2 - r, h / 2 - r), new Vector2(-w / 2 + r, h / 2 - r), new Vector2(-w / 2 + r, -h / 2 + r), new Vector2(w / 2 - r, -h / 2 + r) };
        for (int c = 0; c < 4; c++) for (int i = 0; i <= seg; i++) { float a = (c * 90 + i * 90f / seg) * Mathf.Deg2Rad; o.Add(cs[c] + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r); }
        return o;
    }

    class VBuf
    {
        public List<Vector3> V = new List<Vector3>(); public List<Color> C = new List<Color>(); public List<int> T = new List<int>(); public List<Vector2> UV = new List<Vector2>();
        public int Add(Vector3 p, Color c, Vector2 uv = default) { V.Add(p); C.Add(c); UV.Add(uv); return V.Count - 1; }
        // Strip between two loops of equal count (a -> b), outward-facing for CCW loops when b is further along +z.
        public void Strip(List<Vector3> a, List<Vector3> b, Color ca, Color cb, bool flip)
        {
            int n = a.Count, s = V.Count;
            for (int i = 0; i < n; i++) { Add(a[i], ca); Add(b[i], cb); }
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n; int a0 = s + i * 2, b0 = a0 + 1, a1 = s + j * 2, b1 = a1 + 1;
                if (!flip) T.AddRange(new[] { a0, a1, b0, b0, a1, b1 }); else T.AddRange(new[] { a0, b0, a1, b0, b1, a1 });
            }
        }
        public void Cap(List<Vector3> loop, Color c, bool flip, System.Func<Vector3, Vector2> uv = null)
        {
            int s = V.Count; Vector3 m = Vector3.zero; foreach (var p in loop) m += p; m /= loop.Count;
            Add(m, c, uv != null ? uv(m) : default);
            foreach (var p in loop) Add(p, c, uv != null ? uv(p) : default);
            for (int i = 0; i < loop.Count; i++) { int a = s + 1 + i, b = s + 1 + (i + 1) % loop.Count; if (!flip) T.AddRange(new[] { s, b, a }); else T.AddRange(new[] { s, a, b }); }
        }
        public void Box(Vector3 a, Vector3 b, float w, float h, Vector3 upHint, Color c)
        {
            Vector3 f = (b - a).normalized, r = Vector3.Cross(upHint, f).normalized, u = Vector3.Cross(f, r);
            var la = new List<Vector3> { a + (r * w + u * h) * .5f, a + (-r * w + u * h) * .5f, a + (-r * w - u * h) * .5f, a + (r * w - u * h) * .5f };
            var lb = la.Select(p => p + (b - a)).ToList();
            int t0 = T.Count;
            Strip(la, lb, c, c, false); Cap(la, c, false); Cap(lb, c, true);
            int t1 = T.Count; for (int i = t0; i < t1; i += 3) T.AddRange(new[] { T[i], T[i + 2], T[i + 1] });   // winding-agnostic
        }
        public void TwoSided() { int n = T.Count; for (int i = 0; i < n; i += 3) T.AddRange(new[] { T[i], T[i + 2], T[i + 1] }); }
        public Mesh ToMesh(string name, bool uv = false)
        {
            var m = new Mesh { name = name, indexFormat = V.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.SetVertices(V); m.SetColors(C); if (uv) m.SetUVs(0, UV); m.SetTriangles(T, 0); m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }
    }

    static List<Vector3> Lift(List<Vector2> loop, float z, Vector2 offset = default) => loop.Select(p => new Vector3(p.x + offset.x, p.y + offset.y, z)).ToList();

    static void BuildMirrors(Transform root, Transform model, DrivingSimulator sim, StringBuilder log)
    {
        var mirrorsRoot = new GameObject("Mirrors").transform; mirrorsRoot.SetParent(root, false);
        EnsureFolder(VehicleFolder + "/Processed"); EnsureFolder(VehicleFolder + "/Materials/Mirrors");
        var shellMat = CityMaterial("WB_Cockpit", null, 0, 1, 0, CullMode.Back);
        string gm = VehicleFolder + "/Materials/Mirrors/Mirror Glass RT.mat";
        var glassMat = AssetDatabase.LoadAssetAtPath<Material>(gm);
        if (!glassMat) { glassMat = new Material(Shader.Find("DesertDrive/MirrorGlass")); AssetDatabase.CreateAsset(glassMat, gm); }
        glassMat.shader = Shader.Find("DesertDrive/MirrorGlass"); glassMat.enableInstancing = true; EditorUtility.SetDirty(glassMat);

        // Interior mirror: centred on the source model's own interior mirror glass.
        var tris = CarTriangles(root, model);
        var inner = tris.Where(t => t.fin == Finishes["Mirror"].Key && Mathf.Abs(t.p.x) <= .6f).Select(t => t.p).ToList();
        Vector3 innerC = inner.Count > 0 ? inner.Aggregate(Vector3.zero, (a, b) => a + b) / inner.Count : new Vector3(.02f, 1.89f, .44f);

        Color shell = new Color(.93f, .93f, .91f), black = new Color(.035f, .035f, .04f);
        var specs = new[]
        {
            new { name = "Left door mirror", c = new Vector3(-1.045f, 1.565f, .675f), target = new Vector3(-.09f, -.02f, -1), glass = new Vector2(.205f, .13f), conv = 1.08f, door = true, inboard = 1f, attach = new Vector3(-.925f, 1.475f, .74f), w = 256, h = 164, pri = 2 },
            new { name = "Right door mirror", c = new Vector3(1.045f, 1.565f, .675f), target = new Vector3(.17f, -.03f, -1), glass = new Vector2(.205f, .13f), conv = 1.3f, door = true, inboard = -1f, attach = new Vector3(.925f, 1.475f, .74f), w = 256, h = 164, pri = 2 },
            new { name = "Interior mirror", c = innerC + new Vector3(0, 0, -.012f), target = new Vector3(0, -.035f, -1), glass = new Vector2(.235f, .062f), conv = 1f, door = false, inboard = 0f, attach = innerC + new Vector3(0, .07f, .03f), w = 320, h = 92, pri = 1 },
        };
        var mirrors = new List<VehicleMirror>();
        foreach (var s in specs)
        {
            Vector3 d = (s.c - QaEyeLocal).normalized, r = s.target.normalized;
            Vector3 n = (r - d).normalized;                       // glass normal toward the driver: reflects the eye ray onto the target
            Vector3 up = Vector3.ProjectOnPlane(Vector3.up, n).normalized;
            var holder = new GameObject(s.name).transform; holder.SetParent(mirrorsRoot, false);
            holder.localPosition = s.c; holder.localRotation = Quaternion.LookRotation(-n, up);

            // Housing (glass-local: +z away from the driver).
            var b = new VBuf();
            float gw = s.glass.x, gh = s.glass.y;
            if (s.door)
            {
                var front = Lift(RoundLoop(gw + .036f, gh + .036f, .03f), 0f);
                var bulge = Lift(RoundLoop(gw + .046f, gh + .044f, .036f), .045f, new Vector2(-s.inboard * .006f, 0));
                var back = Lift(RoundLoop(gw - .01f, gh - .012f, .04f), .092f, new Vector2(-s.inboard * .016f, -.004f));
                b.Strip(front, bulge, shell, shell, false); b.Strip(bulge, back, shell, shell, false); b.Cap(back, shell, true);
                var lip = Lift(RoundLoop(gw + .004f, gh + .004f, .02f), -.004f);
                b.Strip(lip, front, black, black, false);                // black bezel around the glass
                var lipIn = Lift(RoundLoop(gw - .002f, gh - .002f, .018f), .006f);
                b.Strip(lipIn, lip, black, black, false);
                // Mounting arm to the door sail (black), plus a small amber repeater on the lower front edge.
                Vector3 attach = holder.InverseTransformPoint(root.TransformPoint(s.attach));
                Vector3 armStart = new Vector3(s.inboard * (gw * .5f - .01f), -gh * .3f, .05f);
                b.Box(armStart, attach, .05f, .03f, Vector3.up, black);
            }
            else
            {
                var front = Lift(RoundLoop(gw + .016f, gh + .016f, .02f), 0f);
                var back = Lift(RoundLoop(gw + .006f, gh + .006f, .018f), .03f);
                b.Strip(front, back, black, black, false); b.Cap(back, black, true);
                var lip = Lift(RoundLoop(gw + .002f, gh + .002f, .016f), -.002f);
                b.Strip(lip, front, black, black, false);
                Vector3 attach = holder.InverseTransformPoint(root.TransformPoint(s.attach));
                b.Box(new Vector3(0, gh * .2f, .03f), attach, .018f, .018f, Vector3.up, black);
            }
            string safe = s.name.Replace(' ', '_');
            var hm = b.ToMesh(s.name + " housing");
            AssetDatabase.DeleteAsset(VehicleFolder + "/Processed/" + safe + "_housing.asset");
            AssetDatabase.CreateAsset(hm, VehicleFolder + "/Processed/" + safe + "_housing.asset");
            AddMeshChild(holder, "Housing", hm, shellMat);

            // Glass (recessed 3 mm behind the bezel). UV mirrored horizontally: the camera image is seen in reflection.
            var glassT = new GameObject("Glass").transform; glassT.SetParent(holder, false); glassT.localPosition = new Vector3(0, 0, .003f);
            var g = new VBuf();
            var loop = Lift(RoundLoop(gw, gh, s.door ? .018f : .014f, 6), 0f);
            g.Cap(loop, Color.white, false, p => new Vector2(.5f - p.x / gw, .5f + p.y / gh));
            var gmesh = g.ToMesh(s.name + " glass", true);
            AssetDatabase.DeleteAsset(VehicleFolder + "/Processed/" + safe + "_glass.asset");
            AssetDatabase.CreateAsset(gmesh, VehicleFolder + "/Processed/" + safe + "_glass.asset");
            glassT.gameObject.AddComponent<MeshFilter>().sharedMesh = gmesh;
            var gr = glassT.gameObject.AddComponent<MeshRenderer>(); gr.sharedMaterial = glassMat; gr.shadowCastingMode = ShadowCastingMode.Off; gr.receiveShadows = false;
            var vm = glassT.gameObject.AddComponent<VehicleMirror>();
            vm.glassSize = s.glass; vm.glass = gr; vm.convexity = s.conv; vm.width = s.w; vm.height = s.h; vm.priority = s.pri; vm.farClip = s.door ? 220 : 120;
            mirrors.Add(vm);
            float yaw = Vector3.SignedAngle(Vector3.forward, Vector3.ProjectOnPlane(s.c - QaEyeLocal, Vector3.up), Vector3.up);
            float pitch = Mathf.Asin((s.c - QaEyeLocal).normalized.y) * Mathf.Rad2Deg;
            log.AppendLine($"{s.name}: glass {gw * 100:0} x {gh * 100:0} cm at {s.c.ToString("F3")}, seen from the eye at yaw {yaw:0} / pitch {pitch:0} deg; aimed {s.target.ToString("F2")}; {s.w}x{s.h} RT, convexity {s.conv}");
        }
        var sched = root.GetComponent<MirrorRenderScheduler>();
        if (!sched) sched = root.gameObject.AddComponent<MirrorRenderScheduler>();
        sched.head = sim.head; sched.mirrors = mirrors.ToArray();
        EditorUtility.SetDirty(sched);
        log.AppendLine("Mirror scheduler: one planar-reflection camera render per frame (doors ~29 Hz, interior ~14 Hz), no shadows/post/MSAA, LOD bias 0.4.");
    }

    // ------------------------------------------------------------------ instrument cluster
    static void BuildQaCluster(Transform cluster, DrivingSimulator sim, StringBuilder log)
    {
        foreach (Transform c in cluster.Cast<Transform>().ToArray()) Object.DestroyImmediate(c.gameObject);
        var dash = cluster.GetComponent<PatrolDashboard>();
        var mark = CockpitUnlitMaterial("Cluster Markings", -1);
        float S = 1f;
        var b = new VBuf();
        Color plate = new Color(.012f, .014f, .02f), face = new Color(.03f, .042f, .062f), chrome = new Color(.62f, .64f, .68f);
        Color tick = new Color(.93f, .95f, .98f), tickDim = new Color(.6f, .64f, .7f), red = new Color(.95f, .16f, .12f);
        Vector3 Z(Vector2 p, float z) => new Vector3(p.x, p.y, z);
        // back plate
        b.Cap(Lift(RoundLoop(.35f * S, .14f * S, .03f), .004f), plate, true);
        float R = .058f * S;
        Vector2 tach = new Vector2(-.113f * S, 0), speedo = new Vector2(.113f * S, 0);
        void Dial(Vector2 c0, float max, float minor, float major, float redFrom)
        {
            var disc = new List<Vector2>(); for (int i = 0; i < 48; i++) { float a = i * Mathf.PI * 2 / 48; disc.Add(c0 + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * R); }
            b.Cap(disc.Select(p => Z(p, .002f)).ToList(), face, true);
            // chrome bezel ring
            var o1 = new List<Vector3>(); var o2 = new List<Vector3>();
            for (int i = 0; i < 64; i++) { float a = -i * Mathf.PI * 2 / 64; var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a)); o1.Add(Z(c0 + d * R, .0015f)); o2.Add(Z(c0 + d * (R + .0045f), .0015f)); }
            b.Strip(o1, o2, chrome, chrome * .7f, false);
            for (float v = 0; v <= max + 1e-4f; v += minor)
            {
                bool maj = Mathf.Abs(v / major - Mathf.Round(v / major)) < 1e-3f;
                float f = v / max, ang = (210 - f * 240) * Mathf.Deg2Rad;
                var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)); var nrm = new Vector2(-dir.y, dir.x);
                float r1 = R - .004f, r0 = r1 - (maj ? .0105f : .0055f), w = maj ? .0018f : .0009f;
                Color col = v >= redFrom - 1e-4f ? red : maj ? tick : tickDim;
                int s0 = b.V.Count;
                b.Add(Z(c0 + dir * r0 - nrm * w, .001f), col); b.Add(Z(c0 + dir * r1 - nrm * w, .001f), col); b.Add(Z(c0 + dir * r1 + nrm * w, .001f), col); b.Add(Z(c0 + dir * r0 + nrm * w, .001f), col);
                b.T.AddRange(new[] { s0, s0 + 2, s0 + 1, s0, s0 + 3, s0 + 2 });
            }
            if (redFrom < max)
            {   // red arc band
                var a1 = new List<Vector3>(); var a2 = new List<Vector3>();
                for (int i = 0; i <= 12; i++) { float f = Mathf.Lerp(redFrom / max, 1, i / 12f), ang = (210 - f * 240) * Mathf.Deg2Rad; var d = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)); a1.Add(Z(c0 + d * (R - .004f), .0012f)); a2.Add(Z(c0 + d * (R - .0012f), .0012f)); }
                int s0 = b.V.Count; for (int i = 0; i <= 12; i++) { b.Add(a1[i], red * .8f); b.Add(a2[i], red * .8f); }
                for (int i = 0; i < 12; i++) { int a0 = s0 + i * 2; b.T.AddRange(new[] { a0, a0 + 1, a0 + 2, a0 + 1, a0 + 3, a0 + 2 }); }
            }
        }
        Dial(tach, 8, .5f, 1, 6.5f);
        Dial(speedo, 180, 10, 20, 999);
        // centre display window with a thin frame
        b.Cap(Lift(RoundLoop(.102f * S, .104f * S, .012f), .0018f), new Color(.2f, .23f, .28f), true);
        b.Cap(Lift(RoundLoop(.096f * S, .098f * S, .01f), .0012f), new Color(.01f, .016f, .026f), true);
        var markings = b.ToMesh("Patrol cluster markings");
        AssetDatabase.DeleteAsset(VehicleFolder + "/Processed/Cluster_markings.asset");
        AssetDatabase.CreateAsset(markings, VehicleFolder + "/Processed/Cluster_markings.asset");
        AddMeshChild(cluster, "Markings", markings, mark);

        // numerals (depth-tested TMP)
        for (int v = 0; v <= 8; v++)
        {
            float f = v / 8f, ang = (210 - f * 240) * Mathf.Deg2Rad; var d = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
            CockpitText(cluster, "Rpm " + v, v.ToString(), .0082f, v >= 7 ? red : tick, Z(tach + d * (R - .0215f), -.0004f) + new Vector3(0, -.0035f, 0), .02f, FontStyles.Bold);
        }
        for (int v = 0; v <= 160; v += 40)
        {
            float f = v / 180f, ang = (210 - f * 240) * Mathf.Deg2Rad; var d = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
            CockpitText(cluster, "Speed " + v, v.ToString(), .0078f, tick, Z(speedo + d * (R - .0245f), -.0004f) + new Vector3(0, -.003f, 0), .03f, FontStyles.Bold);
        }
        CockpitText(cluster, "Rpm unit", "x1000 r/min", .0042f, tickDim, Z(tach + new Vector2(0, -.031f), -.0004f), .05f);
        CockpitText(cluster, "Speed unit", "km/h", .0048f, tickDim, Z(speedo + new Vector2(0, -.031f), -.0004f), .05f);

        // needles (pivoted at the dial centres; zero rotation = pointing up)
        var nm = CockpitUnlitMaterial("Cluster Needles", -2);
        Transform Needle(string name, Vector2 at)
        {
            var pivot = new GameObject(name).transform; pivot.SetParent(cluster, false); pivot.localPosition = Z(at, -.0012f);
            var nb = new VBuf();
            Color nc = new Color(1f, .3f, .12f);
            int s0 = nb.V.Count;
            nb.Add(new Vector3(-.0016f, -.011f, 0), nc * .7f); nb.Add(new Vector3(.0016f, -.011f, 0), nc * .7f); nb.Add(new Vector3(.0005f, R - .006f, 0), nc); nb.Add(new Vector3(-.0005f, R - .006f, 0), nc);
            nb.T.AddRange(new[] { s0, s0 + 2, s0 + 1, s0, s0 + 3, s0 + 2 });
            var cap = new List<Vector3>(); for (int i = 0; i < 20; i++) { float a = i * Mathf.PI * 2 / 20; cap.Add(new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0) * .0062f + new Vector3(0, 0, -.0006f)); }
            nb.Cap(cap, new Color(.08f, .09f, .1f), true);
            var mesh = nb.ToMesh(name);
            AssetDatabase.DeleteAsset(VehicleFolder + "/Processed/Cluster_" + name.Replace(' ', '_') + ".asset");
            AssetDatabase.CreateAsset(mesh, VehicleFolder + "/Processed/Cluster_" + name.Replace(' ', '_') + ".asset");
            AddMeshChild(pivot, "Needle mesh", mesh, nm);
            return pivot;
        }
        dash.rpmNeedle = Needle("Rpm needle", tach);
        dash.speedNeedle = Needle("Speed needle", speedo);

        // centre display content
        dash.digitalSpeed = CockpitText(cluster, "Digital speed", "0", .021f, Color.white, new Vector3(0, .002f, -.0006f), .09f, FontStyles.Bold);
        dash.unitLabel = CockpitText(cluster, "Digital unit", "km/h", .0058f, tickDim, new Vector3(0, -.019f, -.0006f), .05f);
        dash.gearLabel = CockpitText(cluster, "Gear", "P", .0095f, new Color(.85f, .7f, .42f), new Vector3(0, -.034f, -.0006f), .05f, FontStyles.Bold);
        dash.gearLabel.richText = true;
        CockpitText(cluster, "Brand", "NISMO", .0052f, red, new Vector3(0, .036f, -.0006f), .05f, FontStyles.Bold);
        // indicator chevrons
        var arrowOn = CockpitUnlitMaterial("Indicator On", -2); arrowOn.SetColor("_Color", new Color(.2f, 1f, .35f)); EditorUtility.SetDirty(arrowOn);
        var arrowOff = CockpitUnlitMaterial("Indicator Off", -2); arrowOff.SetColor("_Color", new Color(.09f, .14f, .1f)); EditorUtility.SetDirty(arrowOff);
        Renderer Arrow(string name, float side)
        {
            var ab = new VBuf();
            float x0 = side * .03f, y0 = .036f, s = .0075f;
            var pts = new List<Vector3> { new Vector3(x0 + side * s, y0, 0), new Vector3(x0, y0 + s * .8f, 0), new Vector3(x0, y0 + s * .32f, 0), new Vector3(x0 - side * s, y0 + s * .32f, 0), new Vector3(x0 - side * s, y0 - s * .32f, 0), new Vector3(x0, y0 - s * .32f, 0), new Vector3(x0, y0 - s * .8f, 0) };
            if (side < 0) pts.Reverse();
            ab.Cap(pts, Color.white, true);
            var mesh = ab.ToMesh(name);
            AssetDatabase.DeleteAsset(VehicleFolder + "/Processed/Cluster_" + name.Replace(' ', '_') + ".asset");
            AssetDatabase.CreateAsset(mesh, VehicleFolder + "/Processed/Cluster_" + name.Replace(' ', '_') + ".asset");
            var go = new GameObject(name); go.transform.SetParent(cluster, false); go.transform.localPosition = new Vector3(0, 0, -.0008f);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = arrowOff; mr.shadowCastingMode = ShadowCastingMode.Off;
            return mr;
        }
        dash.leftArrow = Arrow("Left indicator", -1); dash.rightArrow = Arrow("Right indicator", 1);
        dash.arrowOn = arrowOn; dash.arrowOff = arrowOff;
        dash.speedoMax = 180; dash.tachoMax = 8000; dash.sweep = 240;
        dash.speedText = null; dash.gearText = null; dash.limitText = null; dash.limitRoundel = null; dash.overspeedLamp = null;
        dash.simulator = sim; dash.vehicle = sim.vehicle;
        if (!dash.relay) dash.relay = cluster.GetComponent<AudioSource>();
        EditorUtility.SetDirty(dash);
        log.AppendLine("Instrument cluster rebuilt: tachometer 0-8 (red from 6.5), speedometer 0-180 km/h, centre display (digital km/h, gear, NISMO), indicator chevrons; one unlit markings mesh + 2 needles + depth-tested TMP labels.");
    }

    // Driver-view captures for before/after comparison (edit mode; mirrors rendered once here).
    static string QaCockpitCapture(string set)
    {
        var sim = (DrivingSimulator)FindDriver();
        var car = sim.transform;
        Vector3 eye = car.TransformPoint(QaEyeLocal);
        if (set == "before") eye = sim.head.position;
        var sched = car.GetComponent<MirrorRenderScheduler>();
        if (sched)
            foreach (var m in sched.mirrors)
            {
                if (!m) continue;
                m.Init();                                         // edit mode: no OnEnable, create camera + RT now
                if (m.Setup(eye)) { m.Cam.Render(); }
            }
        string dir = QaDir + "/" + set; Directory.CreateDirectory(dir);
        var views = new (string name, Vector3 look, float fov)[]
        {
            ("pov-ahead", eye + car.forward * 10, 90),
            ("pov-cluster", car.TransformPoint(new Vector3(-.48f, 1.44f, .76f)), 40),
            ("pov-left-mirror", car.TransformPoint(new Vector3(-1.045f, 1.565f, .675f)), 40),
            ("pov-right-mirror", car.TransformPoint(new Vector3(1.045f, 1.565f, .675f)), 40),
            ("pov-interior-mirror", car.TransformPoint(new Vector3(.02f, 1.89f, .43f)), 40),
            ("pov-intersection", eye + car.forward * 30 + car.right * 6 + Vector3.up * 2, 90),
        };
        foreach (var v in views) Shot("../QA/" + set + "/" + v.name, eye, v.look, v.fov);
        if (sched) foreach (var m in sched.mirrors) if (m) m.Cleanup();
        return $"Captured {views.Length} driver views into {dir}";
    }
}

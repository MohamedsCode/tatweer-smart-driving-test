using System.Collections.Generic;
using System.Linq;
using System.Text;
using Tatweer.RoadRules;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// Traffic-signal polish (op qa-signal-polish, re-runnable; timing, controllers and positions are untouched):
//  - lamps: one shared lens + glow mesh for every 3-aspect head (Tatweer/SignalLamp): 24-segment lenses with a hot
//    centre when lit, readable tinted glass when unlit, and a camera-facing glow that keeps a lit signal visible as a
//    clear dot of colour far down the road (Quest has no bloom). Pedestrian figures get flat-shaded lamp materials.
//  - housing: rounded hoods (cowls) over each lens, longer on top as on real signals, and a lens bezel ring, built
//    into one static mesh with the signal furniture material. The old flat visor plates sit inside the hoods.
// op qa-signal-preview lights every head (red / amber / green in turn) for screenshots; qa-signal-polish resets.
public static partial class WorldBuilder
{
    static readonly Vector3[] LensCentres = { new Vector3(0, .3f, -.165f), new Vector3(0, 0, -.165f), new Vector3(0, -.3f, -.165f) };
    const float LensR = .11f;

    static string QaSignalPolish() => SignalPolish(false);
    static string QaSignalPreview() => SignalPolish(true);

    static string SignalPolish(bool preview)
    {
        var log = new StringBuilder();
        var root = GameObject.Find(RulesRootName); if (!root) return "Road rules root not found.";
        var shader = Shader.Find("Tatweer/SignalLamp"); if (!shader) return "Tatweer/SignalLamp shader missing.";
        EnsureFolder(RulesFolder + "/Materials"); EnsureFolder(RulesFolder + "/Meshes");

        Material Mat(string key, Color col, Color hot, bool on, bool radial)
        {
            string path = RulesFolder + "/Materials/Signal " + key + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            m.shader = shader; m.enableInstancing = true;
            m.SetColor("_Color", col); m.SetColor("_Hot", hot); m.SetFloat("_On", on ? 1 : 0); m.SetFloat("_Radial", radial ? 1 : 0);
            m.SetFloat("_Glow", radial ? 1.1f : 0); m.SetFloat("_GlowSize", .3f); m.SetFloat("_MinAngle", .0055f);
            EditorUtility.SetDirty(m);
            return m;
        }
        // signal colours: deep red, amber, blue-green (as UAE LED signals), each with a near-white hot centre
        Color red = new Color(1f, .06f, .03f), amber = new Color(1f, .52f, .02f), green = new Color(.06f, 1f, .62f);
        Color redHot = new Color(1f, .66f, .52f), amberHot = new Color(1f, .9f, .6f), greenHot = new Color(.78f, 1f, .92f);
        var redOn = Mat("RedOn", red, redHot, true, true); var redOff = Mat("RedOff", red, redHot, false, true);
        var amberOn = Mat("AmberOn", amber, amberHot, true, true); var amberOff = Mat("AmberOff", amber, amberHot, false, true);
        var greenOn = Mat("GreenOn", green, greenHot, true, true); var greenOff = Mat("GreenOff", green, greenHot, false, true);
        var pRedOn = Mat("Ped RedOn", red, red, true, false); var pRedOff = Mat("Ped RedOff", red, red, false, false);
        var pGreenOn = Mat("Ped GreenOn", green, green, true, false); var pGreenOff = Mat("Ped GreenOff", green, green, false, false);

        string meshPath = RulesFolder + "/Meshes/Signal_lamps_lens_glow.asset";
        var lampMesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
        if (!lampMesh) { lampMesh = new Mesh(); AssetDatabase.CreateAsset(lampMesh, meshPath); }
        BuildLampMesh(lampMesh);
        EditorUtility.SetDirty(lampMesh);

        // ---- vehicle heads
        var heads = Object.FindObjectsByType<TrafficLightController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        // align each head (lamp transform) with its housing in the furniture mesh: some housings were left a few cm
        // off their lamps by earlier road-widening moves (the housing box has its top / bottom rings at local y = +-0.5)
        int aligned = 0;
        var furnAlign = root.transform.Find("Signal poles and sign plates");
        if (furnAlign)
        {
            var am = furnAlign.GetComponent<MeshFilter>().sharedMesh; var av = am.vertices; var atr = furnAlign.localToWorldMatrix;
            var aw = new Vector3[av.Length]; for (int i = 0; i < av.Length; i++) aw[i] = atr.MultiplyPoint3x4(av[i]);
            foreach (var h in heads)
            {
                var inv = Matrix4x4.TRS(h.transform.position, h.transform.rotation, Vector3.one).inverse;
                Vector3 sum = Vector3.zero; int n = 0;
                for (int i = 0; i < aw.Length; i++)
                {
                    if ((aw[i] - h.transform.position).sqrMagnitude > 1f) continue;
                    Vector3 l = inv.MultiplyPoint3x4(aw[i]);
                    if (Mathf.Abs(l.x) < .3f && Mathf.Abs(l.z) < .3f && Mathf.Abs(Mathf.Abs(l.y) - .5f) < .004f) { sum += l; n++; }
                }
                if (n < 8) continue;
                Vector3 off = sum / n; off.y = 0;
                if (off.magnitude < .003f || off.magnitude > .2f) continue;
                h.transform.position += h.transform.rotation * off;
                EditorUtility.SetDirty(h.transform); aligned++;
            }
        }
        var hoodGroups = new Dictionary<Vector2Int, MB>();
        int k = 0;
        foreach (var h in heads)
        {
            var mf = h.GetComponent<MeshFilter>(); var mr = h.GetComponent<MeshRenderer>();
            if (!mf || !mr) continue;
            mf.sharedMesh = lampMesh;
            h.redOn = redOn; h.redOff = redOff; h.amberOn = amberOn; h.amberOff = amberOff; h.greenOn = greenOn; h.greenOff = greenOff;
            h.lamps = mr;
            int s = k++ % 3;
            mr.sharedMaterials = preview ? new[] { s == 0 ? redOn : redOff, s == 1 ? amberOn : amberOff, s == 2 ? greenOn : greenOff }
                                         : new[] { redOff, amberOff, greenOff };
            mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            mr.allowOcclusionWhenDynamic = false;
            EditorUtility.SetDirty(h); EditorUtility.SetDirty(mr); EditorUtility.SetDirty(mf);
            var key = new Vector2Int(Mathf.FloorToInt(h.transform.position.x / 220f), Mathf.FloorToInt(h.transform.position.z / 220f));
            if (!hoodGroups.TryGetValue(key, out var hoods)) hoodGroups[key] = hoods = new MB();
            hoods.M = Matrix4x4.TRS(h.transform.position, h.transform.rotation, Vector3.one);
            foreach (var c in LensCentres) HoodAndBezel(hoods, c);
            hoods.M = Matrix4x4.identity;
        }
        // ---- remove the old flat visor plates (now replaced by the hoods) from the static furniture mesh
        int removedTris = 0;
        var furn = root.transform.Find("Signal poles and sign plates");
        if (furn)
        {
            var fmf = furn.GetComponent<MeshFilter>(); var fm = fmf.sharedMesh;
            var fv = fm.vertices; var ft = fm.triangles;
            var ftr = furn.localToWorldMatrix;
            var inVisor = new bool[fv.Length];
            var headFrames = new List<Matrix4x4>();
            foreach (var h in heads) if (h) headFrames.Add(Matrix4x4.TRS(h.transform.position, h.transform.rotation, Vector3.one).inverse);
            for (int i = 0; i < fv.Length; i++)
            {
                Vector3 w = ftr.MultiplyPoint3x4(fv[i]);
                foreach (var inv in headFrames)
                {
                    Vector3 l = inv.MultiplyPoint3x4(w);
                    if (Mathf.Abs(l.x) > .152f || l.z < -.272f || l.z > -.128f) continue;
                    bool hit = false;
                    for (int k2 = 0; k2 < 3; k2++) if (Mathf.Abs(l.y - (.38f - k2 * .3f)) < .0115f) hit = true;
                    if (hit) { inVisor[i] = true; break; }
                }
            }
            var keep = new List<int>(ft.Length);
            for (int i = 0; i < ft.Length; i += 3)
            {
                if (inVisor[ft[i]] && inVisor[ft[i + 1]] && inVisor[ft[i + 2]]) { removedTris++; continue; }
                keep.Add(ft[i]); keep.Add(ft[i + 1]); keep.Add(ft[i + 2]);
            }
            if (removedTris > 0)
            {
                fm.indexFormat = fv.Length > 65000 ? IndexFormat.UInt32 : fm.indexFormat;
                fm.SetTriangles(keep, 0);
                EditorUtility.SetDirty(fm);
            }
        }
        // ---- pedestrian heads
        int peds = 0;
        foreach (var p in Object.FindObjectsByType<PedestrianSignalController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            p.redOn = pRedOn; p.redOff = pRedOff; p.greenOn = pGreenOn; p.greenOff = pGreenOff;
            if (p.lamps) { p.lamps.sharedMaterials = preview ? new[] { pRedOn, pGreenOff } : new[] { pRedOff, pGreenOff }; EditorUtility.SetDirty(p.lamps); }
            EditorUtility.SetDirty(p); peds++;
        }
        // ---- hoods + bezels: static meshes per 220 m area (frustum-culled), replacing previous ones
        var furniture = root.transform.Find("Signal poles and sign plates");
        foreach (Transform t in new List<Transform>(root.transform.Cast<Transform>()))
            if (t.name.StartsWith("Signal hoods and lens bezels")) Object.DestroyImmediate(t.gameObject);
        foreach (var path in AssetDatabase.FindAssets("Signal_hoods", new[] { RulesFolder + "/Meshes" }))
            AssetDatabase.DeleteAsset(AssetDatabase.GUIDToAssetPath(path));
        var hoodMat = furniture ? furniture.GetComponent<MeshRenderer>().sharedMaterial : AssetDatabase.LoadAssetAtPath<Material>(Folder + "/WB_City.mat");
        int hoodTris = 0;
        foreach (var kv in hoodGroups)
        {
            var hb = kv.Value; hoodTris += hb.T.Count / 3;
            string name = $"Signal hoods and lens bezels {kv.Key.x}_{kv.Key.y}";
            var hm = new Mesh { name = name, indexFormat = hb.V.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            hm.SetVertices(hb.V); hm.SetNormals(hb.N); hm.SetColors(hb.C); hm.SetTriangles(hb.T, 0); hm.RecalculateBounds();
            AssetDatabase.CreateAsset(hm, $"{RulesFolder}/Meshes/Signal_hoods_{kv.Key.x}_{kv.Key.y}.asset");
            var go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity); go.transform.localScale = Vector3.one;
            go.AddComponent<MeshFilter>().sharedMesh = hm;
            var hr = go.AddComponent<MeshRenderer>(); hr.sharedMaterial = hoodMat; hr.shadowCastingMode = ShadowCastingMode.On;
            go.isStatic = true;
        }

        string merged = MergeSignalLamps(root, heads, Object.FindObjectsByType<PedestrianSignalController>(FindObjectsInactive.Include, FindObjectsSortMode.None), preview,
            red, redHot, amber, amberHot, green, greenHot);
        log.AppendLine(merged);
        AssetDatabase.SaveAssets();
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(root.scene);
        SaveSceneNow();
        log.AppendLine($"Signal polish: {k} vehicle heads (lens + glow mesh, {(preview ? "PREVIEW lit" : "reset to off")}), {peds} pedestrian heads, hoods {hoodTris} tris in {hoodGroups.Count} area meshes, old visor plates removed: {removedTris} tris, heads re-aligned to housings: {aligned}.");
        return log.ToString();
    }

    // Three lenses (24 segments, uv = position on the lens, |uv| = 1 at the rim) facing local -Z, each followed by
    // its glow quad (four vertices at the lens centre, uv = corner, vertex alpha 0). Submesh i = lens i + glow i.
    static void BuildLampMesh(Mesh m)
    {
        var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var c = new List<Color>();
        var subs = new List<int>[3];
        const int seg = 24;
        for (int i = 0; i < 3; i++)
        {
            var t = new List<int>();
            Vector3 o = LensCentres[i];
            int centre = v.Count;
            // slightly domed lens: centre 6 mm proud
            v.Add(o + new Vector3(0, 0, -.006f)); n.Add(Vector3.back); uv.Add(Vector2.zero); c.Add(Color.white);
            for (int s = 0; s <= seg; s++)
            {
                float a = s * Mathf.PI * 2 / seg; var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                v.Add(o + new Vector3(d.x * LensR, d.y * LensR, 0)); n.Add(Vector3.back); uv.Add(d); c.Add(Color.white);
            }
            for (int s = 0; s < seg; s++) t.AddRange(new[] { centre, centre + 2 + s, centre + 1 + s });   // faces -Z
            int g = v.Count;
            foreach (var corner in new[] { new Vector2(-1, -1), new Vector2(-1, 1), new Vector2(1, 1), new Vector2(1, -1) })
            { v.Add(o + new Vector3(0, 0, -.02f)); n.Add(Vector3.back); uv.Add(corner); c.Add(new Color(1, 1, 1, 0)); }
            t.AddRange(new[] { g, g + 1, g + 2, g, g + 2, g + 3 });
            subs[i] = t;
        }
        m.Clear();
        m.name = "Signal lamps (lens + glow)";
        m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetColors(c);
        m.subMeshCount = 3;
        for (int i = 0; i < 3; i++) m.SetTriangles(subs[i], i);
        m.RecalculateBounds();
        m.bounds = new Bounds(m.bounds.center, m.bounds.size + Vector3.one * 1.2f);    // room for the glow quads
    }

    // Cowl over one lens: an arc from -20 to 200 degrees around the lens axis, longest at the top (as real hoods),
    // drawn on both sides; plus a bezel ring around the lens.
    static void HoodAndBezel(MB b, Vector3 c)
    {
        const int seg = 10; const float r = .148f;
        float a0 = -20 * Mathf.Deg2Rad, a1 = 200 * Mathf.Deg2Rad;
        for (int s = 0; s < seg; s++)
        {
            float u0 = Mathf.Lerp(a0, a1, s / (float)seg), u1 = Mathf.Lerp(a0, a1, (s + 1) / (float)seg);
            Vector3 d0 = new Vector3(Mathf.Cos(u0), Mathf.Sin(u0), 0), d1 = new Vector3(Mathf.Cos(u1), Mathf.Sin(u1), 0);
            float l0 = .08f + .17f * Mathf.Clamp01((Mathf.Sin(u0) + .35f) / 1.35f), l1 = .08f + .17f * Mathf.Clamp01((Mathf.Sin(u1) + .35f) / 1.35f);
            Vector3 p0 = new Vector3(c.x + d0.x * r, c.y + d0.y * r, -.128f), p1 = new Vector3(c.x + d1.x * r, c.y + d1.y * r, -.128f);   // from the housing face
            Vector3 q0 = new Vector3(p0.x, p0.y, c.z - l0), q1 = new Vector3(p1.x, p1.y, c.z - l1);
            b.Quad(p0, q0, q1, p1, HousingBlack, .25f);          // outside
            b.Quad(p1, q1, q0, p0, HousingBlack * .7f, .1f);     // inside (darker)
        }
        // lens barrel from the housing face to the lens plane
        const int bs = 10;
        for (int s = 0; s < bs; s++)
        {
            float u0 = s * Mathf.PI * 2 / bs, u1 = (s + 1) * Mathf.PI * 2 / bs;
            Vector3 e0 = new Vector3(Mathf.Cos(u0), Mathf.Sin(u0), 0) * .14f, e1 = new Vector3(Mathf.Cos(u1), Mathf.Sin(u1), 0) * .14f;
            Vector3 f0 = new Vector3(c.x + e0.x, c.y + e0.y, -.128f), f1 = new Vector3(c.x + e1.x, c.y + e1.y, -.128f);
            Vector3 g0 = new Vector3(c.x + e0.x, c.y + e0.y, c.z + .002f), g1 = new Vector3(c.x + e1.x, c.y + e1.y, c.z + .002f);
            b.Quad(f0, g0, g1, f1, HousingBlack, .3f); b.Quad(f1, g1, g0, f0, HousingBlack, .3f);
        }
        // bezel ring
        const int rs = 14;
        for (int s = 0; s < rs; s++)
        {
            float u0 = s * Mathf.PI * 2 / rs, u1 = (s + 1) * Mathf.PI * 2 / rs;
            Vector3 d0 = new Vector3(Mathf.Cos(u0), Mathf.Sin(u0), 0), d1 = new Vector3(Mathf.Cos(u1), Mathf.Sin(u1), 0);
            Vector3 z = new Vector3(0, 0, .001f);
            Vector3 i0 = c + d0 * (LensR + .002f) + z, o0 = c + d0 * .14f + z, o1 = c + d1 * .14f + z, i1 = c + d1 * (LensR + .002f) + z;
            b.Quad(i0, o0, o1, i1, new Color(.11f, .115f, .12f), .45f);
            b.Quad(i1, o1, o0, i0, new Color(.11f, .115f, .12f), .45f);
        }
    }

    // All signal lamps of an area in one mesh (Tatweer/SignalLamp reads each head's state from SignalLampBuffer):
    // ~130 per-head lamp renderers become one renderer per 220 m area. The per-head renderers stay (disabled) so the
    // controllers keep working unchanged; each controller gets its buffer slot.
    static string MergeSignalLamps(GameObject root, TrafficLightController[] heads, PedestrianSignalController[] peds, bool preview,
        Color red, Color redHot, Color amber, Color amberHot, Color green, Color greenHot)
    {
        var shader = Shader.Find("Tatweer/SignalLamp");
        string matPath = RulesFolder + "/Materials/Signal Lamps Merged.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (!mat) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, matPath); }
        mat.shader = shader;
        mat.SetColor("_RedCol", red); mat.SetColor("_RedHot", redHot); mat.SetColor("_AmberCol", amber); mat.SetColor("_AmberHot", amberHot);
        mat.SetColor("_GreenCol", green); mat.SetColor("_GreenHot", greenHot);
        mat.SetFloat("_On", 0); mat.SetFloat("_Glow", 1.1f); mat.SetFloat("_GlowSize", .3f); mat.SetFloat("_MinAngle", .0055f);
        EditorUtility.SetDirty(mat);

        foreach (Transform t in new List<Transform>(root.transform.Cast<Transform>()))
            if (t.name.StartsWith("Signal lamps merged")) Object.DestroyImmediate(t.gameObject);
        foreach (var guid in AssetDatabase.FindAssets("Signal_lamps_merged", new[] { RulesFolder + "/Meshes" }))
            AssetDatabase.DeleteAsset(AssetDatabase.GUIDToAssetPath(guid));

        var areas = new Dictionary<Vector2Int, (List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<Vector2> uv1, List<Color> c, List<int> t)>();
        (List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<Vector2> uv1, List<Color> c, List<int> t) Area(Vector3 p)
        {
            var key = new Vector2Int(Mathf.FloorToInt(p.x / 220f), Mathf.FloorToInt(p.z / 220f));
            if (!areas.TryGetValue(key, out var a)) areas[key] = a = (new List<Vector3>(), new List<Vector3>(), new List<Vector2>(), new List<Vector2>(), new List<Color>(), new List<int>());
            return a;
        }
        void Add(Transform tr, Mesh m, int slot, int aspectBase)
        {
            var a = Area(tr.position);
            var mv = m.vertices; var mn = m.normals; var muv = m.uv; var mc = m.colors;
            var l2w = tr.localToWorldMatrix;
            for (int sub = 0; sub < m.subMeshCount; sub++)
            {
                var idx = m.GetTriangles(sub);
                var map = new Dictionary<int, int>();
                foreach (int vi in idx)
                {
                    if (!map.TryGetValue(vi, out int ni))
                    {
                        ni = a.v.Count; map[vi] = ni;
                        a.v.Add(l2w.MultiplyPoint3x4(mv[vi]));
                        a.n.Add(mn.Length > vi ? l2w.MultiplyVector(mn[vi]).normalized : tr.forward * -1);
                        a.uv.Add(muv.Length > vi ? muv[vi] : Vector2.zero);
                        a.uv1.Add(new Vector2(slot + 1, aspectBase + sub));
                        a.c.Add(mc.Length > vi ? mc[vi] : Color.white);
                    }
                    a.t.Add(ni);
                }
            }
        }
        int vh = 0, ph = 0;
        for (int i = 0; i < heads.Length; i++)
        {
            var h = heads[i]; var mf = h.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh) continue;
            h.lampSlot = vh; Add(h.transform, mf.sharedMesh, vh, 0); vh++;
            if (h.lamps) { h.lamps.enabled = false; EditorUtility.SetDirty(h.lamps); }
            EditorUtility.SetDirty(h);
        }
        for (int i = 0; i < peds.Length; i++)
        {
            var p = peds[i]; if (!p.lamps) continue; var mf = p.lamps.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh) continue;
            p.lampSlot = SignalLampBuffer.PedestrianBase + ph; Add(p.lamps.transform, mf.sharedMesh, p.lampSlot, 3); ph++;
            p.lamps.enabled = false; EditorUtility.SetDirty(p.lamps); EditorUtility.SetDirty(p);
        }
        int areaCount = 0;
        foreach (var kv in areas)
        {
            var a = kv.Value;
            var mesh = new Mesh { name = $"Signal lamps merged {kv.Key.x}_{kv.Key.y}", indexFormat = a.v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(a.v); mesh.SetNormals(a.n); mesh.SetUVs(0, a.uv); mesh.SetUVs(1, a.uv1); mesh.SetColors(a.c); mesh.SetTriangles(a.t, 0);
            mesh.RecalculateBounds(); mesh.bounds = new Bounds(mesh.bounds.center, mesh.bounds.size + Vector3.one * 3f);
            AssetDatabase.CreateAsset(mesh, $"{RulesFolder}/Meshes/Signal_lamps_merged_{kv.Key.x}_{kv.Key.y}.asset");
            var go = new GameObject(mesh.name); go.transform.SetParent(root.transform, false);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity); go.transform.localScale = Vector3.one;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false; mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            areaCount++;
        }
        // preview (edit mode screenshots): light vehicle heads red / amber / green in turn and pedestrians "don't walk"
        if (preview) SignalLampBuffer.SetAll(s => s < SignalLampBuffer.PedestrianBase ? (s < vh ? s % 3 + 1 : 0) : (s - SignalLampBuffer.PedestrianBase < ph ? 1 : 0));
        else SignalLampBuffer.Clear();
        return $"Merged lamps: {vh} vehicle heads + {ph} pedestrian heads -> {areaCount} area renderers (per-head lamp renderers disabled; states via SignalLampBuffer).";
    }
}

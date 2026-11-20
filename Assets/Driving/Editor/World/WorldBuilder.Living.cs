using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Living city: things that move. Flag poles and pools are generated with the static city cells; their spots are
// recorded during the LOD0 pass and turned into small live objects here:
//  - UAE flags that wave in the city's wind (Tatweer/Flag, one shared 3.2 x 1.6 m cloth mesh, streaming downwind)
//  - fountain pools: rippling water surface (Tatweer/Water, opaque) and jets with splash foam (Tatweer/FountainJet)
// Each object carries a LODGroup so it is culled once it is a few pixels tall. All geometry is built here (offline).
public static partial class WorldBuilder
{
    struct FlagSpot { public Vector3 Pos; }
    struct WaterSpot { public Vector3 Pos; public Quaternion Rot; public float W, D; }
    static readonly List<FlagSpot> flagSpots = new List<FlagSpot>();
    static readonly List<WaterSpot> waterSpots = new List<WaterSpot>();
    const string LivingFolder = "Assets/Driving/World/Living";
    static readonly Vector3 WindDirWS = new Vector3(.82f, 0, .57f).normalized;   // same as TATWEER_WIND_DIR in Wind.hlsl

    static void RegisterFlag(G g, Vector3 localTop) { if (g.Lod == 0) flagSpots.Add(new FlagSpot { Pos = g.World(localTop) }); }
    static void RegisterWater(G g, Vector3 localSurface, float w, float d)
    {
        if (g.Lod == 0) waterSpots.Add(new WaterSpot { Pos = g.World(localSurface), Rot = Quaternion.Euler(0, g.M.rotation.eulerAngles.y, 0), W = w, D = d });
    }

    static void LivingCity(Transform root)
    {
        if (AssetDatabase.IsValidFolder(LivingFolder)) AssetDatabase.DeleteAsset(LivingFolder);
        EnsureFolder(LivingFolder);
        var holder = new GameObject("Living city (flags, fountains)").transform;
        holder.SetParent(root, false);

        // ---- flags
        var flagShader = Shader.Find("Tatweer/Flag");
        if (flagShader && flagSpots.Count > 0)
        {
            var flagMat = new Material(flagShader) { enableInstancing = true, name = "WB_Flag" };
            AssetDatabase.CreateAsset(flagMat, LivingFolder + "/WB_Flag.mat");
            var flagMesh = FlagMesh();
            AssetDatabase.CreateAsset(flagMesh, LivingFolder + "/WB_FlagCloth.asset");
            float yaw = Mathf.Atan2(WindDirWS.x, WindDirWS.z) * Mathf.Rad2Deg - 90f;     // local +X streams downwind
            int i = 0;
            foreach (var f in flagSpots)
            {
                var go = new GameObject("UAE flag " + i++);
                go.transform.SetParent(holder, false);
                go.transform.SetPositionAndRotation(f.Pos + WindDirWS * .07f, Quaternion.Euler(0, yaw, 0));
                go.AddComponent<MeshFilter>().sharedMesh = flagMesh;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = flagMat;
                mr.shadowCastingMode = ShadowCastingMode.Off; mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
                Cull(go, mr, .004f);
            }
        }

        // ---- fountains
        var waterShader = Shader.Find("Tatweer/Water"); var jetShader = Shader.Find("Tatweer/FountainJet");
        if (waterShader && jetShader && waterSpots.Count > 0)
        {
            var jetMat = new Material(jetShader) { name = "WB_FountainJet" };
            AssetDatabase.CreateAsset(jetMat, LivingFolder + "/WB_FountainJet.mat");
            int i = 0;
            foreach (var w in waterSpots)
            {
                var go = new GameObject("Fountain " + i);
                go.transform.SetParent(holder, false);
                go.transform.SetPositionAndRotation(w.Pos, w.Rot);
                // jets: long formal pools get a row, square plaza pools a tall centre jet with a crown, small ones a bubbler
                var jets = new List<Vector4>();                                   // x, z, height, crown spread
                float L = Mathf.Max(w.W, w.D);
                bool alongX = w.W >= w.D;
                if (L >= 9 && Mathf.Abs(w.W - w.D) > 2)
                {
                    int n = Mathf.Clamp(Mathf.FloorToInt(L / 3.4f), 2, 4);
                    for (int k = 0; k < n; k++)
                    {
                        float s = (k - (n - 1) * .5f) * (L - 3f) / Mathf.Max(1, n - 1) * (n > 1 ? 1 : 0);
                        jets.Add(new Vector4(alongX ? s : 0, alongX ? 0 : s, 1.35f, .32f));
                    }
                }
                else if (L >= 6) jets.Add(new Vector4(0, 0, 2.6f, .9f));
                else jets.Add(new Vector4(0, 0, .75f, .3f));

                var wm = new Material(waterShader) { name = "WB_Water_" + i };
                Vector4 a = Vector4.zero, b = Vector4.zero;
                for (int k = 0; k < jets.Count && k < 4; k++)
                {
                    if (k == 0) { a.x = jets[k].x; a.y = jets[k].y; } else if (k == 1) { a.z = jets[k].x; a.w = jets[k].y; }
                    else if (k == 2) { b.x = jets[k].x; b.y = jets[k].y; } else { b.z = jets[k].x; b.w = jets[k].y; }
                }
                wm.SetVector("_JetsA", a); wm.SetVector("_JetsB", b); wm.SetFloat("_JetCount", Mathf.Min(4, jets.Count));
                AssetDatabase.CreateAsset(wm, LivingFolder + "/WB_Water_" + i + ".mat");

                var surf = new GameObject("Water surface"); surf.transform.SetParent(go.transform, false);
                var sm = WaterMesh(w.W, w.D); sm.name = "Water " + i;
                AssetDatabase.CreateAsset(sm, LivingFolder + "/WB_WaterSurface_" + i + ".asset");
                surf.AddComponent<MeshFilter>().sharedMesh = sm;
                var smr = surf.AddComponent<MeshRenderer>(); smr.sharedMaterial = wm;
                smr.shadowCastingMode = ShadowCastingMode.Off; smr.lightProbeUsage = LightProbeUsage.Off; smr.reflectionProbeUsage = ReflectionProbeUsage.Off;

                var jet = new GameObject("Jets"); jet.transform.SetParent(go.transform, false);
                var jm = JetMesh(jets); jm.name = "Jets " + i;
                AssetDatabase.CreateAsset(jm, LivingFolder + "/WB_FountainJets_" + i + ".asset");
                jet.AddComponent<MeshFilter>().sharedMesh = jm;
                var jmr = jet.AddComponent<MeshRenderer>(); jmr.sharedMaterial = jetMat;
                jmr.shadowCastingMode = ShadowCastingMode.Off; jmr.receiveShadows = false; jmr.lightProbeUsage = LightProbeUsage.Off; jmr.reflectionProbeUsage = ReflectionProbeUsage.Off;

                var lod = go.AddComponent<LODGroup>();
                lod.SetLODs(new[] { new LOD(.02f, new Renderer[] { smr, jmr }), new LOD(.004f, new Renderer[] { smr }) });
                lod.RecalculateBounds();
                Count("Fountain (live water)");
                i++;
            }
        }
        Count("Waving UAE flag", flagSpots.Count);
    }

    static void Cull(GameObject go, Renderer r, float screen)
    {
        var lod = go.AddComponent<LODGroup>();
        lod.SetLODs(new[] { new LOD(screen, new[] { r }) });
        lod.RecalculateBounds();
    }

    // UAE flag 3.2 x 1.6 m (2:1): red band at the hoist (1/4 of the length), green / white / black stripes.
    // Every quad has its own vertices so the colour edges stay crisp; vertex alpha = distance from the hoist.
    static Mesh FlagMesh()
    {
        const float fw = 3.2f, fh = 1.6f; float band = fw / 4;
        var xs = new List<float> { 0 };
        for (int k = 1; k <= 4; k++) xs.Add(band * k / 4);
        for (int k = 1; k <= 12; k++) xs.Add(band + (fw - band) * k / 12);
        var ys = new List<float>();
        for (int k = 0; k <= 6; k++) ys.Add(-fh + fh * k / 6);
        Color red = new Color(.80f, .07f, .12f), green = new Color(0f, .45f, .22f), white = new Color(.95f, .95f, .94f), black = new Color(.05f, .05f, .05f);
        var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
        for (int i = 0; i < xs.Count - 1; i++)
            for (int j = 0; j < ys.Count - 1; j++)
            {
                float x0 = xs[i], x1 = xs[i + 1], y0 = ys[j], y1 = ys[j + 1];
                float cy = (y0 + y1) * .5f + fh;                            // 0 bottom .. fh top
                Color col = (x0 + x1) * .5f < band ? red : cy > fh * 2 / 3 ? green : cy > fh / 3 ? white : black;
                int k = v.Count;
                v.Add(new Vector3(x0, y0, 0)); v.Add(new Vector3(x0, y1, 0)); v.Add(new Vector3(x1, y1, 0)); v.Add(new Vector3(x1, y0, 0));
                foreach (float x in new[] { x0, x0, x1, x1 }) { var cc = col; cc.a = x / fw; c.Add(cc); }
                t.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 3 });
            }
        var m = new Mesh { name = "UAE flag cloth" };
        m.SetVertices(v); m.SetColors(c); m.SetTriangles(t, 0);
        m.RecalculateNormals();
        m.bounds = new Bounds(new Vector3(fw / 2, -fh / 2, 0), new Vector3(fw + .6f, fh + .8f, 1.4f));   // room for the waves
        return m;
    }

    static Mesh WaterMesh(float w, float d)
    {
        var m = new Mesh();
        m.SetVertices(new List<Vector3> { new Vector3(-w / 2, 0, -d / 2), new Vector3(-w / 2, 0, d / 2), new Vector3(w / 2, 0, d / 2), new Vector3(w / 2, 0, -d / 2) });
        m.SetNormals(new List<Vector3> { Vector3.up, Vector3.up, Vector3.up, Vector3.up });
        m.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
        m.RecalculateBounds();
        return m;
    }

    // Jets (x, z, height, crown spread): a tapering column rising from the nozzle, a crown that arcs out and falls
    // back into the pool, and a foam ring where it lands. uv.y runs along the water path (0 nozzle .. 1 pool).
    static Mesh JetMesh(List<Vector4> jets)
    {
        var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var c = new List<Color>(); var t = new List<int>();
        const int sides = 8;
        void Strip(System.Func<float, Vector3> centre, System.Func<float, float> radius, int rings, float u0, float u1, Color col)
        {
            int start = v.Count;
            for (int r = 0; r <= rings; r++)
            {
                float s = r / (float)rings; Vector3 p = centre(s); float rad = radius(s);
                for (int k = 0; k <= sides; k++)
                {
                    float a = k * Mathf.PI * 2 / sides; var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    v.Add(p + dir * rad); n.Add(dir); uv.Add(new Vector2(k / (float)sides, Mathf.Lerp(u0, u1, s))); c.Add(col);
                }
            }
            for (int r = 0; r < rings; r++)
                for (int k = 0; k < sides; k++)
                {
                    int a = start + r * (sides + 1) + k, b = a + sides + 1;
                    t.AddRange(new[] { a, b, b + 1, a, b + 1, a + 1 });
                }
        }
        foreach (var j in jets)
        {
            Vector3 o = new Vector3(j.x, 0, j.y); float h = j.z, spread = j.w;
            // column
            Strip(s => o + Vector3.up * (s * h), s => Mathf.Lerp(.045f, .022f, s), 6, 0, .5f, new Color(0, 0, 0, .85f));
            // crown: a thin sheet (each ring is a circle of radius rho) that rises a little, then falls into the pool
            Strip(s => o + Vector3.up * (h + .18f * s - (h + .18f) * s * s), s => Mathf.Max(.022f, spread * Mathf.Sqrt(s)), 6, .5f, 1f, new Color(0, 0, 0, .3f));
            // foam ring on the surface
            int st = v.Count; const int fs = 14;
            for (int r = 0; r <= 1; r++)
                for (int k = 0; k <= fs; k++)
                {
                    float a = k * Mathf.PI * 2 / fs; float rad = r == 0 ? Mathf.Max(.02f, spread * .45f) : spread + .35f;
                    v.Add(o + new Vector3(Mathf.Cos(a) * rad, .012f, Mathf.Sin(a) * rad)); n.Add(Vector3.up); uv.Add(new Vector2(k / (float)fs, r)); c.Add(new Color(1, 0, 0, .8f));
                }
            for (int k = 0; k < fs; k++) { int a = st + k, b = a + fs + 1; t.AddRange(new[] { a, b, b + 1, a, b + 1, a + 1 }); }
        }
        var m = new Mesh();
        m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetColors(c); m.SetTriangles(t, 0);
        m.RecalculateBounds();
        m.bounds = new Bounds(m.bounds.center, m.bounds.size + Vector3.one * .4f);
        return m;
    }
}

using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Abu Dhabi architecture kit: buildings modelled in Blender (Tools/Blender/adkit_*.py -> ArtSource/Blender/AbuDhabiKit.blend
// -> Assets/Driving/World/Architecture/AbuDhabiKit.fbx + AD_KitAO.png) merged into the city cells' "Architecture kit"
// mesh (one material, one draw per cell). Key colours in the models (magenta wall, cyan trim, yellow accent) are repainted
// per building from Abu Dhabi palettes, so a handful of models gives a varied but coherent city.
public static partial class WorldBuilder
{
    const string KitFbx = "Assets/Driving/World/Architecture/AbuDhabiKit.fbx";
    const string KitAO = "Assets/Driving/World/Architecture/AD_KitAO.png";

    class KitMesh { public Vector3[] V, N; public Color[] C; public Vector2[] UV; public int[] T; public Bounds B; }
    static Dictionary<string, KitMesh> kit;
    static Quaternion kitFix = Quaternion.identity;          // rotation that makes a module's front face local +Z
    static bool KitReady => kit != null && kit.Count > 0;

    // Palette from Docs/ArtDirection/ABU_DHABI_REFERENCE.md (DMT named colours + observed renders; sRGB).
    static Color Hex(string h) { ColorUtility.TryParseHtmlString("#" + h, out var c); return c; }
    static readonly Color[] AdWalls = { Hex("F7EDD3"), Hex("F9EEDE"), Hex("D1C9B5"), Hex("E3D3B5"), Hex("D9C29A"), Hex("EDE3CF"), Hex("E8DCC4") };
    static readonly Color[] AdWallsModern = { Hex("F4F1EA"), Hex("E6E2DA"), Hex("D1C9B5"), Hex("EFE8DC"), Hex("DCD6CC") };
    static readonly Color[] AdTrims = { Hex("FBF7EF"), Hex("F3EBDD"), Hex("EAE0CE"), Hex("A8865F") };
    static readonly Color[] AccentStone = { Hex("D8C7A6"), Hex("C9B48F"), Hex("D1C9B5"), Hex("BFA77F"), Hex("A8865F") };

    struct KitPalette { public Color Wall, Trim, Accent; }

    static Material ArchitectureMaterial(Texture2D detail)
    {
        string path = Folder + "/WB_ArchitectureKit.mat";
        var shader = Shader.Find("Tatweer/ArchitectureLit");
        if (!shader) return solidMat;
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
        m.shader = shader;
        m.SetTexture("_DetailMap", detail); m.SetTextureScale("_DetailMap", new Vector2(.33f, .33f));
        m.SetFloat("_DetailStrength", .3f); m.SetFloat("_NormalStrength", .5f); m.SetFloat("_Wrap", 0); m.SetFloat("_Cull", (float)CullMode.Back);
        var ti = AssetImporter.GetAtPath(KitAO) as TextureImporter;
        if (ti && (ti.sRGBTexture || ti.maxTextureSize != 2048))
        {
            ti.sRGBTexture = false; ti.mipmapEnabled = true; ti.wrapMode = TextureWrapMode.Clamp; ti.maxTextureSize = 2048;
            ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Android", overridden = true, maxTextureSize = 1024, format = TextureImporterFormat.ASTC_6x6 });
            ti.SaveAndReimport();
        }
        m.SetTexture("_AOMap", AssetDatabase.LoadAssetAtPath<Texture2D>(KitAO));
        m.SetFloat("_AOStrength", .85f);
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return m;
    }

    static void LoadKit()
    {
        kit = new Dictionary<string, KitMesh>();
        foreach (var o in AssetDatabase.LoadAllAssetsAtPath(KitFbx))
        {
            if (!(o is Mesh m) || !m.name.StartsWith("AD_")) continue;
            var km = new KitMesh { V = m.vertices, N = m.normals, C = m.colors, UV = m.uv, T = m.triangles, B = m.bounds };
            if (km.C == null || km.C.Length != km.V.Length) km.C = Enumerable.Repeat(Color.white, km.V.Length).ToArray();
            if (km.UV == null || km.UV.Length != km.V.Length) km.UV = Enumerable.Repeat(new Vector2(.99f, .01f), km.V.Length).ToArray();
            kit[m.name] = km;
        }
        // The parade bay's covered walkway sits in FRONT of the shops: whichever side holds it is the module's front.
        if (kit.TryGetValue("AD_ParadeBay_LOD0", out var pb))
            kitFix = pb.B.center.z < 0 ? Quaternion.Euler(0, 180, 0) : Quaternion.identity;
    }

    static bool IsKey(Color c, float r, float g, float b) => Mathf.Abs(c.r - r) < .03f && Mathf.Abs(c.g - g) < .03f && Mathf.Abs(c.b - b) < .03f;

    // Copies a kit module into g.A (current matrix) at a local position / yaw, repainting its key colours.
    static bool KitPut(G g, string module, Vector3 pos, float yaw, KitPalette pal, float scaleX = 1f, float scaleZ = 1f, bool forceLod1 = false)
    {
        if (!KitReady) return false;
        string name = "AD_" + module + (g.Lod == 0 && !forceLod1 ? "_LOD0" : "_LOD1");
        if (!kit.TryGetValue(name, out var km) && !kit.TryGetValue("AD_" + module + "_LOD0", out km)) return false;
        var mb = g.A;
        var local = Matrix4x4.TRS(pos, Quaternion.Euler(0, yaw, 0) * kitFix, new Vector3(scaleX, 1, scaleZ));
        int baseIndex = mb.V.Count;
        for (int i = 0; i < km.V.Length; i++)
        {
            Color c = km.C[i];
            Color rgb = IsKey(c, 1, 0, 1) ? pal.Wall : IsKey(c, 0, 1, 1) ? pal.Trim : IsKey(c, 1, 1, 0) ? pal.Accent : c;
            var col = MB.Col(rgb, c.a);
            var n = km.N != null && km.N.Length == km.V.Length ? local.MultiplyVector(km.N[i]) : Vector3.up;
            mb.VertUV(local.MultiplyPoint3x4(km.V[i]), n, col, km.UV[i]);
        }
        var t = km.T;
        for (int i = 0; i < t.Length; i++) mb.T.Add(baseIndex + t[i]);
        return true;
    }

    static KitPalette VillaPalette(Rng r, bool modern) => new KitPalette
    {
        Wall = modern ? r.Pick(AdWallsModern) : r.Pick(AdWalls),
        Trim = r.Pick(AdTrims),
        Accent = r.Pick(AccentStone),
    };

    // ------------------------------------------------------------------ villa plot: house, compound wall, gate, carport, planting
    static bool KitVilla(G g, float W, float D, int seed)
    {
        if (!KitReady) return false;
        var r = new Rng(seed * 7 + 3);
        float pick = r.V;
        bool modern = pick < .3f, contemporary = !modern && pick < .62f;
        string house = modern ? "VillaModern_A" : contemporary ? "VillaContemporary_A" : (W >= 31 && r.Chance(.6f) ? "VillaEmirati_A" : "VillaEmirati_B");
        var pal = VillaPalette(r, modern);
        float houseDepth = modern ? 15f : contemporary ? 17.2f : 13f;
        float frontSetback = r.Range(7.5f, 9f);
        float hz = D / 2 - frontSetback - houseDepth / 2 + (contemporary ? 1.6f : 0f);   // house centre (front faces +Z = street)
        float hx = house == "VillaEmirati_A" ? -3.4f : r.Range(-1f, 1f);
        if (g.Lod == 2) { g.S.Box(new Vector3(hx, 4.6f, hz), new Vector3(modern ? 20 : 19, 9.2f, houseDepth), pal.Wall); return true; }
        KitPut(g, house, new Vector3(hx, 0, hz), 0, pal);
        g.Collider(new Vector3(hx, 4.5f, hz), new Vector3(modern ? 20f : 19f, 9f, houseDepth));
        // compound wall: front with the gate, sides and back from 3 m segments fitted exactly to the plot
        var wallPal = new KitPalette { Wall = pal.Wall * .97f, Trim = pal.Trim, Accent = pal.Accent };
        float zf = D / 2 - .3f, zb = -D / 2 + .3f, xl = -W / 2 + .3f, xr = W / 2 - .3f;
        float gateX = r.Range(-W / 2 + 6f, W / 2 - 6f);
        KitPut(g, "Gate", new Vector3(gateX, 0, zf), 0, wallPal);
        WallRun(g, new Vector3(xl, 0, zf), new Vector3(gateX - 3.5f, 0, zf), wallPal);
        WallRun(g, new Vector3(gateX + 3.5f, 0, zf), new Vector3(xr, 0, zf), wallPal);
        WallRun(g, new Vector3(xr, 0, zb), new Vector3(xl, 0, zb), wallPal);
        WallRun(g, new Vector3(xl, 0, zb), new Vector3(xl, 0, zf), wallPal);
        WallRun(g, new Vector3(xr, 0, zf), new Vector3(xr, 0, zb), wallPal);
        g.Collider(new Vector3(0, 1.4f, zf), new Vector3(W, 2.8f, .4f));
        g.Collider(new Vector3(0, 1.4f, zb), new Vector3(W, 2.8f, .4f));
        g.Collider(new Vector3(xl, 1.4f, 0), new Vector3(.4f, 2.8f, D));
        g.Collider(new Vector3(xr, 1.4f, 0), new Vector3(.4f, 2.8f, D));
        if (g.Lod == 0)
        {
            // carport behind the gate, front garden with palms and a lawn
            KitPut(g, "Carport", new Vector3(gateX, 0, zf - 4.2f), 0, pal);
            if (r.Chance(.7f)) Car(g, new Vector3(gateX + r.Range(-.3f, .3f), 0, zf - 4.6f), r.Chance(.75f) ? 180 : 0, new Rng(r.Int(0, 1 << 30)));
            float lawnZ = (zf - 1 + hz + houseDepth / 2) / 2;
            LawnPatch(g, new Vector3(gateX > 0 ? -W / 4 : W / 4, 0, lawnZ), W / 2 - 3, Mathf.Max(2, frontSetback - 3), 0, .03f);
            for (int i = 0; i < 2; i++)
                DatePalm(g, new Vector3((gateX > 0 ? -1 : 1) * (W / 2 - 3.2f - i * 5f), 0, zf - 2.2f), r.Range(5.5f, 7.5f), r.Int(0, 1 << 30));
        }
        else if (g.Lod == 1) KitPut(g, "Carport", new Vector3(gateX, 0, zf - 4.2f), 0, pal);
        return true;
    }

    // Compound wall from a to b (local, same y) with 3 m segments scaled to fit exactly; segments face +Z of their own frame.
    static void WallRun(G g, Vector3 a, Vector3 b, KitPalette pal)
    {
        Vector3 d = b - a; float len = d.magnitude; if (len < .5f) return;
        int n = Mathf.Max(1, Mathf.RoundToInt(len / 3f));
        float seg = len / n, yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg - 90f;
        for (int i = 0; i < n; i++)
            KitPut(g, "WallSeg", a + d * ((i + .5f) / n), yaw, pal, seg / 3f);
    }

    // ------------------------------------------------------------------ apartments (stacked base + floors + roof)
    static bool KitApartment(G g, float W, float D, int minF, int maxF, bool shops, int seed)
    {
        if (!KitReady) return false;
        var r = new Rng(seed * 13 + 5);
        bool wide = W >= 34;
        string w = wide ? "30" : "24"; float mw = wide ? 30 : 24, md = wide ? 18 : 16;
        int floors = Mathf.Clamp(r.Int(Mathf.Max(2, minF), Mathf.Max(2, maxF) + 1), 2, 34);
        var pal = new KitPalette { Wall = r.Pick(r.Chance(.6f) ? AdWalls : AdWallsModern), Trim = r.Pick(AdTrims), Accent = r.Pick(AccentStone) };
        float z = D / 2 - 6f - md / 2;
        float baseH = shops ? 4.9f : 4.3f, total = baseH + (floors - 1) * 3.3f + 1.4f;
        if (g.Lod == 2) { g.S.Box(new Vector3(0, total / 2, z), new Vector3(mw, total, md), pal.Wall); return true; }
        KitPut(g, (shops ? "AptBase_Shops_" : "AptBase_Lobby_") + w, new Vector3(0, 0, z), 0, pal);
        string style = r.Chance(.5f) ? "A" : "B";
        float y = baseH;
        for (int i = 1; i < floors; i++)
        {
            // towers: balcony and screened floors alternate in bands of four for a readable vertical rhythm
            string st = floors > 12 && (i / 4) % 2 == 1 ? (style == "A" ? "B" : "A") : style;
            KitPut(g, $"AptFloor_{st}_{w}", new Vector3(0, y, z), 0, pal); y += 3.3f;
        }
        KitPut(g, "AptRoof_" + w, new Vector3(0, y, z), 0, pal);
        g.Collider(new Vector3(0, total / 2, z), new Vector3(mw, total, md));
        if (g.Lod == 0)
            for (int i = 0; i < 3; i++) DatePalm(g, new Vector3(-mw / 2 + 4 + i * (mw - 8) / 2, 0, D / 2 - 2.2f), r.Range(5.5f, 7f), r.Int(0, 1 << 30));
        return true;
    }

    static bool KitOffice(G g, float W, float D, int minF, int maxF, int seed)
    {
        if (!KitReady) return false;
        var r = new Rng(seed * 17 + 9);
        int floors = Mathf.Clamp(r.Int(Mathf.Max(3, minF), Mathf.Max(3, maxF) + 1), 3, 34);
        var pal = new KitPalette { Wall = r.Pick(AdWallsModern), Trim = r.Pick(AdTrims), Accent = r.Pick(AccentStone) };
        float z = D / 2 - 9f - 11f;
        float total = 5.3f + (floors - 1) * 3.8f + 4.5f;
        if (g.Lod == 2) { g.S.Box(new Vector3(0, total / 2, z), new Vector3(30, total, 22), pal.Wall); return true; }
        KitPut(g, "OfficeBase", new Vector3(0, 0, z), 0, pal);
        float y = 5.3f;
        for (int i = 1; i < floors; i++) { KitPut(g, "OfficeFloor", new Vector3(0, y, z), 0, pal); y += 3.8f; }
        KitPut(g, "OfficeRoof", new Vector3(0, y, z), 0, pal);
        g.Collider(new Vector3(0, total / 2, z), new Vector3(30, total, 22));
        ForecourtParking(g, Mathf.Min(W - 2, 34), D / 2 - 8.4f, D / 2 - .5f, true, r.Int(0, 1 << 30));
        return true;
    }

    static bool KitParade(G g, float W, float D, int seed)
    {
        if (!KitReady) return false;
        var r = new Rng(seed * 19 + 1);
        int bays = Mathf.Clamp(Mathf.FloorToInt((W - 1f) / 12f), 2, 5);
        var pal = new KitPalette { Wall = r.Pick(AdWalls), Trim = r.Pick(AdTrims), Accent = r.Pick(SignColors) };
        float z = D / 2 - 6f - 7f, x0 = -bays * 6f;
        if (g.Lod == 2) { g.S.Box(new Vector3(0, 3.1f, z), new Vector3(bays * 12, 6.2f, 14), pal.Wall); return true; }
        for (int i = 0; i < bays; i++)
        {
            var p = pal; p.Accent = r.Pick(SignColors);                      // each bay its own shop colours
            KitPut(g, "ParadeBay", new Vector3(x0 + 6 + i * 12, 0, z), 0, p);
        }
        KitPut(g, "ParadeEnd", new Vector3(x0, 0, z), 0, pal);
        KitPut(g, "ParadeEnd", new Vector3(-x0, 0, z), 0, pal);
        g.Collider(new Vector3(0, 3.1f, z), new Vector3(bays * 12, 6.2f, 14));
        ForecourtParking(g, bays * 12 - 2, D / 2 - 5.7f, D / 2 - .4f, false, r.Int(0, 1 << 30));
        return true;
    }

    // Front parking between a building and the footway: an asphalt apron with painted bays, cars nose-in (front of
    // the car towards the building or the street at random), ~60 % occupied; optional shade sails on posts (offices).
    // z0 = building side, z1 = street side (local, front faces +Z). Cars are baked into the cell like everything else.
    static void ForecourtParking(G g, float width, float z0, float z1, bool sails, int seed)
    {
        if (g.Lod >= 2 || z1 - z0 < 5.2f) return;
        var r = new Rng(seed);
        var s = g.S;
        float y = g.Lod == 0 ? .1f : .26f, zc = (z0 + z1) * .5f;
        s.Quad(new Vector3(-width / 2, y, z0), new Vector3(-width / 2, y, z1), new Vector3(width / 2, y, z1), new Vector3(width / 2, y, z0), Asphalt, .15f);
        int bays = Mathf.FloorToInt(width / 2.7f);
        float x0 = -bays * 2.7f / 2;
        if (g.Lod == 0)
            for (int b = 0; b <= bays; b++)
            {
                float x = x0 + b * 2.7f;
                s.Quad(new Vector3(x - .06f, y + .006f, z0 + .3f), new Vector3(x - .06f, y + .006f, z0 + 5.0f), new Vector3(x + .06f, y + .006f, z0 + 5.0f), new Vector3(x + .06f, y + .006f, z0 + .3f), new Color(.92f, .92f, .9f), .2f);
            }
        for (int b = 0; b < bays; b++)
            if (r.Chance(.6f)) Car(g, new Vector3(x0 + (b + .5f) * 2.7f + r.Range(-.12f, .12f), y - .08f, z0 + 2.65f + r.Range(-.15f, .15f)), (r.Chance(.7f) ? 180 : 0) + r.Range(-3f, 3f), new Rng(r.Int(0, 1 << 30)));
            else r.Int(0, 1 << 30);
        if (sails && g.Lod == 0)
        {
            var sail = new Color(.93f, .91f, .86f);
            for (float x = x0 + 2.7f; x < -x0 - 1f; x += 5.4f)
            {
                s.Box(new Vector3(x, 1.45f, z0 + 5.6f), new Vector3(.14f, 2.9f, .14f), new Color(.85f, .85f, .83f), .3f, 15);
                s.Quad2(new Vector3(x - 2.6f, 2.95f, z0 + .6f), new Vector3(x - 2.6f, 2.65f, z0 + 5.6f), new Vector3(x + 2.6f, 2.65f, z0 + 5.6f), new Vector3(x + 2.6f, 2.95f, z0 + .6f), sail, .05f);
            }
        }
    }

    // ------------------------------------------------------------------ mid-distance belt: the kit's light (LOD1) modules,
    // stacked and scaled to each footprint, so the skyline reads as the same architecture as the streets.
    static bool KitMid(G g, float w, float d, float h, int kind, int seed)
    {
        if (!KitReady) return false;
        var r = new Rng(seed * 23 + 11);
        var pal = new KitPalette { Wall = r.Pick(kind == 2 ? AdWallsModern : AdWalls), Trim = r.Pick(AdTrims), Accent = r.Pick(AccentStone) };
        if (g.Lod == 2) { g.S.Box(new Vector3(0, h / 2, 0), new Vector3(w, h, d), pal.Wall); return true; }
        if (kind == 2)
        {
            float sx = w / 30f, sz = d / 22f; int floors = Mathf.Max(3, Mathf.RoundToInt((h - 9.8f) / 3.8f) + 1);
            KitPut(g, "OfficeBase", Vector3.zero, 0, pal, sx, sz, true);
            float y = 5.3f;
            for (int i = 1; i < floors; i++) { KitPut(g, "OfficeFloor", new Vector3(0, y, 0), 0, pal, sx, sz, true); y += 3.8f; }
            KitPut(g, "OfficeRoof", new Vector3(0, y, 0), 0, pal, sx, sz, true);
        }
        else
        {
            bool wide = w >= 27; string ws = wide ? "30" : "24"; float mw = wide ? 30 : 24, md = wide ? 18 : 16;
            float sx = w / mw, sz = d / md; int floors = Mathf.Max(2, Mathf.RoundToInt((h - 4.3f - 1.4f) / 3.3f) + 1);
            KitPut(g, (kind == 1 ? "AptBase_Shops_" : "AptBase_Lobby_") + ws, Vector3.zero, 0, pal, sx, sz, true);
            float y = kind == 1 ? 4.9f : 4.3f; string st = r.Chance(.5f) ? "A" : "B";
            for (int i = 1; i < floors; i++) { KitPut(g, $"AptFloor_{st}_{ws}", new Vector3(0, y, 0), 0, pal, sx, sz, true); y += 3.3f; }
            KitPut(g, "AptRoof_" + ws, new Vector3(0, y, 0), 0, pal, sx, sz, true);
        }
        return true;
    }

    static readonly KitPalette ShelterPalette = new KitPalette { Wall = new Color(.957f, .945f, .918f), Trim = new Color(.984f, .969f, .937f), Accent = new Color(.659f, .525f, .373f) };

    // ------------------------------------------------------------------ landmarks and civic buildings from the kit
    static bool KitRoundHQ(G g, float W, float D)
    {
        if (!KitReady || !kit.ContainsKey("AD_RoundHQ_LOD0")) return false;
        if (g.Lod == 0) { Count("Landmark: round headquarters"); designs.Add("coin"); }
        var pal = new KitPalette { Wall = Hex("F4F1EA"), Trim = Hex("FBF7EF"), Accent = Hex("D8C7A6") };
        KitPut(g, "RoundHQ", new Vector3(0, 0, -4), 0, pal);
        if (g.Lod < 2)
        {
            float y = g.Lod == 0 ? .08f : .25f;
            g.S.Quad(new Vector3(-W / 2, y, -D / 2), new Vector3(-W / 2, y, D / 2), new Vector3(W / 2, y, D / 2), new Vector3(W / 2, y, -D / 2), Paving);
            WaterFeature(g, new Vector3(-24, .1f, D / 2 - 7), 14, 5);
            WaterFeature(g, new Vector3(24, .1f, D / 2 - 7), 14, 5);
            for (int i = 0; i < 3; i++) FlagPole(g, new Vector3(-5 + i * 5, .1f, D / 2 - 7), i == 1 ? 14 : 12, true);
            for (int i = 0; i < 8; i++) DatePalm(g, new Vector3(-W / 2 + 4 + i * (W - 8) / 7, .1f, D / 2 - 2.5f), 7.5f, 1300 + i);
        }
        g.Collider(new Vector3(0, 52, -4), new Vector3(80, 104, 28));
        g.Collider(new Vector3(0, 3, -4), new Vector3(64, 6, 34));
        return true;
    }

    static bool KitMosque(G g, float W, float D, int seed)
    {
        if (!KitReady || !kit.ContainsKey("AD_Mosque_A_LOD0")) return false;
        var r = new Rng(seed * 29 + 3);
        if (g.Lod == 0) Count("Mosque");
        var pal = new KitPalette { Wall = r.Pick(new[] { Hex("F9EEDE"), Hex("F7EDD3"), Hex("F4F1EA") }), Trim = Hex("FBF7EF"), Accent = Hex("D1C9B5") };
        if (g.Lod == 2) { g.S.Box(new Vector3(0, 4.5f, 0), new Vector3(28, 9, 26), pal.Wall); return true; }
        KitPut(g, r.Chance(.5f) ? "Mosque_A" : "Mosque_B", new Vector3(0, 0, -2), 0, pal);
        g.Collider(new Vector3(0, 4.4f, -2), new Vector3(17, 8.8f, 13));
        g.Collider(new Vector3(11, 7.5f, -20), new Vector3(4.4f, 15, 4.4f));
        return true;
    }

    static bool KitPetrol(G g, float W, float D, int seed)
    {
        if (!KitReady || !kit.ContainsKey("AD_Petrol_LOD0")) return false;
        if (g.Lod == 0) Count("Petrol station");
        var r = new Rng(seed);
        var pal = new KitPalette { Wall = Hex("F4F1EA"), Trim = Hex("FBF7EF"), Accent = r.Pick(new[] { Hex("1F6FB2"), Hex("2E8B57"), Hex("C0392B") }) };
        if (g.Lod == 2) { g.S.Box(new Vector3(0, 3, 0), new Vector3(30, 6.6f, 12), pal.Accent); return true; }
        KitPut(g, "Petrol", Vector3.zero, 0, pal);
        g.Collider(new Vector3(0, 2.4f, 13.5f), new Vector3(20, 4.8f, 7));
        return true;
    }

    // ------------------------------------------------------------------ op: report the kit (orientation, module list)
    static string QaKitInfo()
    {
        LoadKit();
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"Kit meshes {kit.Count}, front fix {kitFix.eulerAngles}");
        foreach (var kv in kit.OrderBy(k => k.Key)) sb.AppendLine($"  {kv.Key}: {kv.Value.T.Length / 3} tris, bounds {kv.Value.B.center:0.0} {kv.Value.B.size:0.0}");
        return sb.ToString();
    }
}

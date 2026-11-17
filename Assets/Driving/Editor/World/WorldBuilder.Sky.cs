using System.IO;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

public static partial class WorldBuilder
{
    // Vibrant Gulf afternoon sky baked into one 4K panoramic texture: saturated blue gradient, sunlit cumulus with
    // soft blue-grey bases and silver linings, high wispy cirrus, and a sun glow where the directional light comes from.
    // Runtime cost on Quest is a single skybox texture (no procedural shader work).
    static readonly Color SkyZenith = new Color(.07f, .27f, .76f);
    static readonly Color SkyMid = new Color(.22f, .50f, .93f);
    static readonly Color SkyHorizon = new Color(.66f, .82f, .98f);
    static readonly Color HazeLow = new Color(.80f, .86f, .92f);
    static readonly Color FogTint = new Color(.70f, .80f, .92f);

    static Material MakeSky(Vector3 sunDir)
    {
        const int W = 4096, H = 2048;
        var px = new Color[W * H];
        Parallel.For(0, H, y =>
        {
            float v = (y + .5f) / H;
            float theta = (1 - v) * Mathf.PI;
            for (int x = 0; x < W; x++)
            {
                float u = (x + .5f) / W;
                float lon = (.5f - u) * 2 * Mathf.PI;
                Vector3 d = new Vector3(Mathf.Sin(theta) * Mathf.Cos(lon), Mathf.Cos(theta), Mathf.Sin(theta) * Mathf.Sin(lon));
                px[y * W + x] = SkyColor(d, sunDir);
            }
        });
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
        tex.SetPixels(px);
        tex.Apply();
        string path = Folder + "/WB_SkyPanorama.png";
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var ti = (TextureImporter)AssetImporter.GetAtPath(path);
        ti.sRGBTexture = true;
        ti.mipmapEnabled = false;
        ti.wrapModeU = TextureWrapMode.Repeat;
        ti.wrapModeV = TextureWrapMode.Clamp;
        ti.maxTextureSize = 4096;
        ti.npotScale = TextureImporterNPOTScale.None;
        ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Android", overridden = true, maxTextureSize = 4096, format = TextureImporterFormat.ASTC_6x6 });
        ti.SaveAndReimport();

        string matPath = Folder + "/WB_Sky.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (!m) { m = new Material(Shader.Find("Skybox/Panoramic")); AssetDatabase.CreateAsset(m, matPath); }
        m.shader = Shader.Find("Skybox/Panoramic");
        m.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(path));
        m.SetFloat("_Mapping", 1);
        m.SetFloat("_ImageType", 0);
        m.SetFloat("_Exposure", 1.05f);
        m.SetColor("_Tint", new Color(.5f, .5f, .5f));
        m.SetFloat("_Rotation", 0);
        m.EnableKeyword("_MAPPING_LATITUDE_LONGITUDE_LAYOUT");
        m.DisableKeyword("_MAPPING_6_FRAMES_LAYOUT");
        EditorUtility.SetDirty(m);
        return m;
    }

    // Thread-safe value noise (Mathf.PerlinNoise is not guaranteed thread-safe).
    static float Hash2(int x, int y) { unchecked { uint h = (uint)(x * 374761393 + y * 668265263); h = (h ^ (h >> 13)) * 1274126177u; return (h ^ (h >> 16)) / 4294967295f; } }
    static float VNoise(float x, float y)
    {
        int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
        float fx = x - xi, fy = y - yi;
        fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
        float a = Hash2(xi, yi), b = Hash2(xi + 1, yi), c = Hash2(xi, yi + 1), e = Hash2(xi + 1, yi + 1);
        return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, e, fx), fy);
    }
    static float SkyFbm(float x, float y, int oct)
    {
        float v = 0, a = .5f, f = 1, norm = 0;
        for (int i = 0; i < oct; i++) { v += a * VNoise(x * f + i * 31.7f, y * f - i * 17.3f); norm += a; f *= 2.03f; a *= .5f; }
        return v / norm;
    }

    static Color SkyColor(Vector3 d, Vector3 sun)
    {
        float up = d.y;
        float sd = Mathf.Max(0, Vector3.Dot(d, sun));
        if (up < 0) return Color.Lerp(HazeLow, new Color(.72f, .68f, .60f), Mathf.Clamp01(-up * 4));

        // Vivid gradient: bright pale-blue horizon -> saturated mid blue -> deep zenith blue.
        Color sky = up < .25f ? Color.Lerp(SkyHorizon, SkyMid, Mathf.SmoothStep(0, 1, up / .25f)) : Color.Lerp(SkyMid, SkyZenith, Mathf.SmoothStep(0, 1, (up - .25f) / .75f));
        sky = Color.Lerp(HazeLow, sky, Mathf.Clamp01(up * 14 + .1f));
        sky += new Color(1f, .92f, .75f) * (Mathf.Pow(sd, 12) * .18f + Mathf.Pow(sd, 90) * .35f);

        // High cirrus: long thin streaks on a high layer.
        float kc = 1f / Mathf.Max(up, .06f);
        float cx = d.x * kc, cz = d.z * kc;
        float streak = SkyFbm(cx * .25f + cz * .12f, cz * 2.6f - cx * .4f, 4);
        float cirrus = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.64f, .82f, streak)) * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.25f, .6f, up)) * .22f;
        sky = Color.Lerp(sky, new Color(.97f, .98f, 1f), cirrus);

        // Altocumulus: a patch of small high puffs (as in the reference photo), upper sky only.
        float ka = 1f / Mathf.Max(up, .08f);
        float ax = d.x * ka * 2.6f, az = d.z * ka * 2.6f;
        float patch = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.52f, .66f, SkyFbm(ax * .08f + 11, az * .08f + 4, 3))) * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.3f, .55f, up));
        if (patch > 0)
        {
            float alto = CloudCells(ax, az, .55f, .2f, .32f, 77, out float ah);
            float ad = alto * patch * .8f;
            Color ac = Color.Lerp(new Color(.8f, .85f, .93f), new Color(1f, .99f, .97f), ah);
            sky = Color.Lerp(sky, ac, ad);
        }

        // Cumulus: individual fair-weather clouds built from overlapping puffs, blue sky between them.
        float k = 1f / Mathf.Max(up + .04f, .05f);
        float px = d.x * k * .55f, pz = d.z * k * .55f;
        float dens = CloudCells(px, pz, 1f, .34f, .62f, 5, out float hgt);
        dens *= Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.012f, .1f, up));            // fade into the horizon haze
        if (dens <= 0.001f) return sky;

        // Lighting: sunlit domed tops, flat blue-grey bases, self-shadow toward the sun, silver lining at thin edges.
        Vector2 toSun = new Vector2(sun.x, sun.z).normalized * .12f;
        CloudCells(px + toSun.x, pz + toSun.y, 1f, .34f, .62f, 5, out float hgtSun);
        float shadow = Mathf.Clamp01((hgtSun - hgt) * 2.2f);
        Color lit = new Color(1f, .99f, .965f), baseCol = new Color(.56f, .64f, .79f);
        // Overhead we see the cloud from beneath: thick cores darken to blue-grey, thin rims glow. Near the horizon we see lit sides.
        float overhead = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.12f, .6f, up));
        float bright = Mathf.Clamp01(1f - hgt * hgt * (.25f + overhead * .45f) - shadow * .35f + (1 - hgt) * .08f);
        Color cloud = Color.Lerp(baseCol, lit, bright);
        cloud += new Color(1f, .93f, .8f) * Mathf.Pow(sd, 6) * (1 - dens) * .6f;
        cloud = Color.Lerp(cloud, HazeLow, Mathf.Clamp01(1 - up * 5) * .4f);           // aerial perspective
        return Color.Lerp(sky, cloud, Mathf.Clamp01(dens));
    }

    // Cellular cloud field: each cell may hold one cloud made of several puffs (metaballs) with a noisy,
    // cauliflower edge. Returns density 0..1 and a 'height' term (0 at the rim, 1 at the dome top) for shading.
    static float CloudCells(float x, float z, float cell, float rMin, float rMax, int seed, out float height)
    {
        float best = 0; height = 0;
        int cx0 = Mathf.FloorToInt(x / cell), cz0 = Mathf.FloorToInt(z / cell);
        float edge = (SkyFbm(x * 4.2f / cell + seed, z * 4.2f / cell - seed, 4) - .5f) * .7f;
        for (int i = -1; i <= 1; i++)
            for (int j = -1; j <= 1; j++)
            {
                int ci = cx0 + i, cj = cz0 + j;
                if (Hash2(ci * 7 + seed, cj * 13 - seed) > .58f) continue;          // ~58% of cells hold a cloud
                float baseX = (ci + .25f + Hash2(ci + seed, cj) * .5f) * cell, baseZ = (cj + .25f + Hash2(ci, cj + seed) * .5f) * cell;
                float r = Mathf.Lerp(rMin, rMax, Hash2(ci - seed, cj + 3)) * cell;
                int puffs = 3 + (int)(Hash2(ci + 11, cj - 7) * 4);
                for (int p = 0; p < puffs; p++)
                {
                    float a = p * 2.4f + Hash2(ci + p, cj - p) * 1.5f;
                    float off = p == 0 ? 0 : r * (.45f + Hash2(ci * 3 + p, cj) * .5f);
                    float pr = r * (p == 0 ? 1f : .55f + Hash2(ci, cj * 3 + p) * .35f);
                    float dx = (x - baseX - Mathf.Cos(a) * off) / (pr * 1.35f), dz = (z - baseZ - Mathf.Sin(a) * off) / pr;
                    float dist = Mathf.Sqrt(dx * dx + dz * dz);
                    float v = 1 - dist + edge;
                    if (v > best) { best = v; height = Mathf.Sqrt(Mathf.Clamp01(1 - dist * dist)); }
                }
            }
        return Mathf.SmoothStep(0, 1, Mathf.Clamp01(best * 4f));
    }
}

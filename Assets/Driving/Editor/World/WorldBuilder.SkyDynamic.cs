using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

// Dynamic sky: procedural gradient + sun + two drifting cloud layers (Tatweer/DynamicSky), and soft cloud shadows
// drifting over the city (a tileable cookie on the sun, moved by Tatweer.CloudShadows). Both use one tileable noise:
// R = large cloud forms, G = detail. Generated once here (offline; nothing is downloaded or computed at runtime).
public static partial class WorldBuilder
{
    const string CloudTexPath = "Assets/Driving/World/WB_CloudNoise.png";
    const string CloudCookiePath = "Assets/Driving/World/WB_CloudCookie.png";

    static void DynamicSky()
    {
        // ---- tileable cloud noise (512, RG)
        const int N = 512;
        var r = new float[N * N]; var gch = new float[N * N];
        float rMin = 9, rMax = -9, gMin = 9, gMax = -9;
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float a = TileNoise(x, y, N, 5f, 5), b = TileNoise(x, y, N, 13f, 4);
                r[y * N + x] = a; gch[y * N + x] = b;
                rMin = Mathf.Min(rMin, a); rMax = Mathf.Max(rMax, a); gMin = Mathf.Min(gMin, b); gMax = Mathf.Max(gMax, b);
            }
        var px = new Color[N * N];
        for (int i = 0; i < px.Length; i++)
        {
            float a = Mathf.InverseLerp(rMin, rMax, r[i]), b = Mathf.InverseLerp(gMin, gMax, gch[i]);
            a = Mathf.SmoothStep(0, 1, a); b = Mathf.SmoothStep(0, 1, b);       // more contrast: crisper cloud edges
            px[i] = new Color(a, b, 0, 1);
        }
        SaveTex(CloudTexPath, N, px, false, 512, TextureImporterFormat.ASTC_6x6);
        // ---- cloud-shadow cookie (256, grey): lit = 1, under a cloud down to ~0.45 with soft edges
        const int C = 256;
        var cp = new Color[C * C];
        for (int y = 0; y < C; y++)
            for (int x = 0; x < C; x++)
            {
                float a = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(rMin, rMax, r[(y * 2) * N + x * 2]));
                float shade = 1f - Mathf.SmoothStep(.5f, .78f, a) * .55f;
                cp[y * C + x] = new Color(shade, shade, shade, 1);
            }
        SaveTex(CloudCookiePath, C, cp, false, 256, TextureImporterFormat.ASTC_6x6);

        // ---- sky material
        var shader = Shader.Find("Tatweer/DynamicSky");
        if (!shader) return;
        string matPath = Folder + "/WB_DynamicSky.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (!m) { m = new Material(shader); AssetDatabase.CreateAsset(m, matPath); }
        m.shader = shader;
        m.SetTexture("_CloudTex", AssetDatabase.LoadAssetAtPath<Texture2D>(CloudTexPath));
        m.SetColor("_Zenith", SkyZenith); m.SetColor("_Mid", SkyMid); m.SetColor("_Horizon", SkyHorizon); m.SetColor("_Haze", HazeLow);
        m.SetColor("_Ground", new Color(.80f, .76f, .68f));
        m.SetColor("_SunColor", new Color(1f, .95f, .86f));
        EditorUtility.SetDirty(m);
        RenderSettings.skybox = m;
        RenderSettings.fogColor = FogTint;

        // ---- moving cloud shadows on the sun
        var sun = RenderSettings.sun;
        if (sun)
        {
            sun.cookie = AssetDatabase.LoadAssetAtPath<Texture2D>(CloudCookiePath);
            var data = sun.GetUniversalAdditionalLightData();
            if (data) { data.lightCookieSize = new Vector2(900, 900); EditorUtility.SetDirty(data); }
            if (!sun.GetComponent<Tatweer.CloudShadows>()) sun.gameObject.AddComponent<Tatweer.CloudShadows>();
            EditorUtility.SetDirty(sun);
        }
        // ---- bird silhouettes material (Resources, so the shader ships in the player build)
        var birdShader = Shader.Find("Tatweer/Birds");
        if (birdShader)
        {
            EnsureFolder("Assets/Driving/Resources"); EnsureFolder("Assets/Driving/Resources/Environment");
            string bp = "Assets/Driving/Resources/Environment/WB_Birds.mat";
            var bm = AssetDatabase.LoadAssetAtPath<Material>(bp);
            if (!bm) { bm = new Material(birdShader); AssetDatabase.CreateAsset(bm, bp); }
            bm.shader = birdShader; bm.SetColor("_Color", new Color(.16f, .17f, .19f)); bm.enableInstancing = true;
            EditorUtility.SetDirty(bm);
        }
        AssetDatabase.SaveAssets();
        DynamicGI.UpdateEnvironment();
    }

    static void SaveTex(string path, int size, Color[] px, bool srgb, int max, TextureImporterFormat android)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
        tex.SetPixels(px); tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var ti = (TextureImporter)AssetImporter.GetAtPath(path);
        ti.textureType = TextureImporterType.Default; ti.sRGBTexture = srgb; ti.mipmapEnabled = true; ti.wrapMode = TextureWrapMode.Repeat;
        ti.filterMode = FilterMode.Bilinear; ti.maxTextureSize = max; ti.alphaSource = TextureImporterAlphaSource.None;
        ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Android", overridden = true, maxTextureSize = max, format = android });
        ti.SaveAndReimport();
    }

    static string QaSky()
    {
        DynamicSky();
        SaveSceneNow();
        return "Dynamic sky + drifting cloud shadows applied (sky material WB_DynamicSky, cookie on the sun, CloudShadows component).";
    }
}

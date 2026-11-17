using System.IO;
using UnityEditor;
using UnityEngine;

public static partial class WorldBuilder
{
    // Clear Gulf afternoon sky with scattered cumulus / altocumulus, baked into one panoramic texture.
    // Zero shader cost on Quest beyond a normal skybox; the sun glow is painted where the directional light points from.
    static readonly Color SkyZenith = new Color(.20f, .40f, .72f);
    static readonly Color SkyHorizon = new Color(.74f, .80f, .86f);
    static readonly Color HazeLow = new Color(.84f, .82f, .78f);

    static Material MakeSky(Vector3 sunDir)
    {
        const int W = 2048, H = 1024;
        var px = new Color[W * H];
        for (int y = 0; y < H; y++)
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
        }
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
        ti.maxTextureSize = 2048;
        ti.npotScale = TextureImporterNPOTScale.None;
        ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Android", overridden = true, maxTextureSize = 2048, format = TextureImporterFormat.ASTC_6x6 });
        ti.SaveAndReimport();

        string matPath = Folder + "/WB_Sky.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (!m) { m = new Material(Shader.Find("Skybox/Panoramic")); AssetDatabase.CreateAsset(m, matPath); }
        m.shader = Shader.Find("Skybox/Panoramic");
        m.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(path));
        m.SetFloat("_Mapping", 1);
        m.SetFloat("_ImageType", 0);
        m.SetFloat("_Exposure", 1.0f);
        m.SetColor("_Tint", new Color(.5f, .5f, .5f));
        m.SetFloat("_Rotation", 0);
        m.EnableKeyword("_MAPPING_LATITUDE_LONGITUDE_LAYOUT");
        m.DisableKeyword("_MAPPING_6_FRAMES_LAYOUT");
        EditorUtility.SetDirty(m);
        return m;
    }

    static Color SkyColor(Vector3 d, Vector3 sun)
    {
        float up = d.y;
        if (up < 0)
        {
            // Below the horizon: warm haze (normally hidden by the ground and city).
            return Color.Lerp(HazeLow, new Color(.70f, .64f, .55f), Mathf.Clamp01(-up * 4));
        }
        // Rayleigh-like gradient: pale, slightly warm haze at the horizon to deep blue at zenith.
        float t = Mathf.Pow(up, .45f);
        Color sky = Color.Lerp(SkyHorizon, SkyZenith, t);
        sky = Color.Lerp(HazeLow, sky, Mathf.Clamp01(up * 9 + .15f));
        float sd = Mathf.Max(0, Vector3.Dot(d, sun));
        sky += new Color(1f, .93f, .80f) * (Mathf.Pow(sd, 24) * .12f + Mathf.Pow(sd, 400) * .5f + (sd > .9996f ? .6f : 0));

        // Clouds: project onto a flat layer; scattered cumulus near the horizon, patchy altocumulus above.
        float k = 1f / Mathf.Max(up, .045f);
        float cx = d.x * k, cz = d.z * k;
        float big = Fbm(cx * .45f + 13.7f, cz * .45f + 4.1f, 5);
        float fine = Fbm(cx * 1.8f + 2.3f, cz * 1.8f + 8.9f, 3);
        float coverage = Mathf.Lerp(.60f, .54f, Mathf.PerlinNoise(cx * .08f + 3, cz * .08f + 9));
        float density = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(coverage, coverage + .16f, big * .8f + fine * .28f));
        // Altocumulus "cells" higher in the sky (as in the reference photo).
        float cells = Mathf.PerlinNoise(cx * 3.2f + 40, cz * 3.2f + 17);
        float alto = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.62f, .78f, cells)) * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.5f, .62f, Fbm(cx * .3f + 70, cz * .3f + 22, 3)));
        density = Mathf.Max(density, alto * .75f);
        density *= Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.02f, .16f, up)); // thin out toward the horizon haze
        if (density <= 0) return sky;
        // Shading: lit tops toward the sun, grey-blue undersides.
        float toward = Fbm(cx * .45f + 13.7f + sun.x * .08f, cz * .45f + 4.1f + sun.z * .08f, 4);
        float shade = Mathf.Clamp01(.55f + (big - toward) * 3.5f);
        Color lit = new Color(1f, .98f, .94f), shadow = new Color(.62f, .68f, .78f);
        Color cloud = Color.Lerp(shadow, lit, shade);
        cloud += new Color(1f, .9f, .7f) * Mathf.Pow(sd, 6) * .25f;
        cloud = Color.Lerp(cloud, SkyHorizon, Mathf.Clamp01(1 - up * 3) * .45f);
        return Color.Lerp(sky, cloud, Mathf.Clamp01(density));
    }
}

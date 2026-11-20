using System.Text;
using UnityEditor;
using UnityEngine;

// Golden-street art pass, step 1: real CC0 photographic surface materials (Poly Haven, see
// Assets/Driving/World/CC0/ASSET_MANIFEST.md) on the shared city materials. Texture budget: 1K albedo + normal,
// ASTC 6x6 on Quest, mipmapped, anisotropic on ground surfaces. Tints keep each surface's previous average colour.
public static partial class WorldBuilder
{
    const string CC0 = "Assets/Driving/World/CC0/";

    static string QaMaterialsCC0()
    {
        var log = new StringBuilder();
        string[] ids = { "clean_asphalt", "rectangular_paving", "coast_sand_01", "leafy_grass", "brushed_concrete", "manicured_lawn" };
        foreach (var id in ids) { ImportTex(CC0 + id + "_albedo.jpg", false, true, 1024, 4); ImportTex(CC0 + id + "_normal.jpg", true, false, 1024, 4); }
        ImportTex(CC0 + "white_stucco_detail.png", false, false, 512, 2);
        Texture2D A(string id) => AssetDatabase.LoadAssetAtPath<Texture2D>(CC0 + id + "_albedo.jpg");
        Texture2D N(string id) => AssetDatabase.LoadAssetAtPath<Texture2D>(CC0 + id + "_normal.jpg");

        int n = 0;
        n += Surface("Assets/Driving/Art/BoulevardAsphalt.mat", A("clean_asphalt"), N("clean_asphalt"), new Color(.74f, .75f, .78f), new Vector2(1.2f, 1.2f), .14f, .8f) ? 1 : 0;
        n += Surface("Assets/Driving/Art/PromenadeStone.mat", A("rectangular_paving"), N("rectangular_paving"), new Color(1.32f, 1.41f, 1.55f), new Vector2(2f, 2f), .1f, 1f) ? 1 : 0;
        n += Surface("Assets/Driving/Art/IvoryConcrete.mat", A("brushed_concrete"), N("brushed_concrete"), new Color(1.92f, 1.98f, 1.97f), new Vector2(1.5f, 1.5f), .08f, .6f) ? 1 : 0;
        n += Surface(Folder + "/WB_SidewalkPavers.mat", A("rectangular_paving"), N("rectangular_paving"), new Color(1.32f, 1.41f, 1.55f), new Vector2(1.5f, 1.5f), .1f, 1f) ? 1 : 0;
        n += Surface(Folder + "/WB_UrbanSand.mat", A("coast_sand_01"), N("coast_sand_01"), new Color(1.57f, 1.52f, 1.39f), new Vector2(700, 700), .04f, 1f) ? 1 : 0;
        n += Surface(Folder + "/WB_IrrigatedLawn.mat", A("manicured_lawn"), N("manicured_lawn"), new Color(.8f, .9f, .74f), new Vector2(1.2f, 1.2f), .05f, .8f) ? 1 : 0;   // short irrigated lawn (was clover-like leafy_grass)
        var city = AssetDatabase.LoadAssetAtPath<Material>(Folder + "/WB_City.mat");
        if (city)
        {
            city.SetTexture("_DetailMap", AssetDatabase.LoadAssetAtPath<Texture2D>(CC0 + "white_stucco_detail.png"));
            city.SetTextureScale("_DetailMap", new Vector2(.33f, .33f));
            EditorUtility.SetDirty(city); n++;
        }
        AssetDatabase.SaveAssets();
        log.AppendLine($"CC0 surface materials applied to {n} shared materials (asphalt, promenade stone, kerb concrete, sidewalk pavers, sand, lawn, building plaster detail).");
        return log.ToString();
    }

    static void ImportTex(string path, bool normal, bool srgb, int max, int aniso)
    {
        var imp = AssetImporter.GetAtPath(path) as TextureImporter; if (!imp) return;
        imp.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        imp.sRGBTexture = srgb && !normal; imp.mipmapEnabled = true; imp.wrapMode = TextureWrapMode.Repeat;
        imp.filterMode = FilterMode.Trilinear; imp.anisoLevel = aniso; imp.maxTextureSize = max;
        var a = imp.GetPlatformTextureSettings("Android"); a.overridden = true; a.maxTextureSize = max;
        a.format = normal ? TextureImporterFormat.ASTC_5x5 : TextureImporterFormat.ASTC_6x6; imp.SetPlatformTextureSettings(a);
        imp.SaveAndReimport();
    }

    static bool Surface(string matPath, Texture2D albedo, Texture2D normal, Color tint, Vector2 scale, float smooth, float bump)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(matPath); if (!m || !albedo) return false;
        m.SetTexture("_BaseMap", albedo); m.SetTexture("_MainTex", albedo);
        m.SetTextureScale("_BaseMap", scale); m.SetTextureScale("_MainTex", scale);
        m.SetColor("_BaseColor", tint); m.SetColor("_Color", tint);
        if (normal) { m.SetTexture("_BumpMap", normal); m.SetFloat("_BumpScale", bump); m.EnableKeyword("_NORMALMAP"); }
        m.SetFloat("_Smoothness", smooth);
        EditorUtility.SetDirty(m);
        return true;
    }
}

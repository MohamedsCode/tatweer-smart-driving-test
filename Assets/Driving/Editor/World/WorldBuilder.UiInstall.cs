using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

// op qa-ui-install (re-runnable): the UI typeface and depth-tested UI material.
//  - Inter Medium (SIL OFL 1.1, Assets/Driving/UI/Fonts/Inter) baked into a static 1024 SDF atlas as
//    Resources/UI/UIFont.asset - the path UiKit.Font loads (it was missing, so every label fell back to TMP's
//    default Liberation Sans). Medium is the base weight (heavier reads better at Quest 2's ~20 px/deg); Bold
//    is the SDF weight of the same atlas.
//  - Resources/UI/UIOverlayText.mat re-pointed at the new atlas (overlay text keeps its shader).
//  - Resources/UI/UIDepthPanel.mat: Tatweer/UnlitVertex, alpha blended, depth-tested (diegetic cluster UI).
public static partial class WorldBuilder
{
    const string UiFontSource = "Assets/Driving/UI/Fonts/Inter/Inter-Medium.ttf";
    const string UiFontPath = "Assets/Driving/Resources/UI/UIFont.asset";

    static string QaUiInstall()
    {
        var log = new System.Text.StringBuilder();
        var font = AssetDatabase.LoadAssetAtPath<Font>(UiFontSource);
        if (!font) return "Inter font missing at " + UiFontSource;
        if (AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(UiFontPath)) AssetDatabase.DeleteAsset(UiFontPath);
        var fa = TMP_FontAsset.CreateFontAsset(font, 72, 9, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, false);
        string chars = "";
        for (int c = 32; c < 127; c++) chars += (char)c;
        chars += "·–—→←°×•‘’“”… ";
        fa.TryAddCharacters(chars, out string missing);
        fa.atlasPopulationMode = AtlasPopulationMode.Static;
        fa.name = "UIFont";
        AssetDatabase.CreateAsset(fa, UiFontPath);
        var atlas = fa.atlasTexture; atlas.name = "UIFont Atlas";
        AssetDatabase.AddObjectToAsset(atlas, fa);
        var fm = fa.material; fm.name = "UIFont Material";
        AssetDatabase.AddObjectToAsset(fm, fa);
        EditorUtility.SetDirty(fa);
        log.AppendLine($"UIFont: Inter Medium, {fa.characterTable.Count} characters, atlas {atlas.width}x{atlas.height}, missing '{missing}'.");

        var overlay = AssetDatabase.LoadAssetAtPath<Material>("Assets/Driving/Resources/UI/UIOverlayText.mat");
        if (overlay)
        {
            overlay.SetTexture("_MainTex", atlas);
            if (overlay.HasProperty("_TextureWidth")) overlay.SetFloat("_TextureWidth", atlas.width);
            if (overlay.HasProperty("_TextureHeight")) overlay.SetFloat("_TextureHeight", atlas.height);
            if (overlay.HasProperty("_GradientScale")) overlay.SetFloat("_GradientScale", fa.atlasPadding + 1);
            if (overlay.HasProperty("_WeightBold")) overlay.SetFloat("_WeightBold", .5f);       // Bold = SemiBold-like, not smeared
            ShaderUtilities.GetShaderPropertyIDs();
            TMPro.ShaderUtilities.UpdateShaderRatios(overlay);
            EditorUtility.SetDirty(overlay);
            log.AppendLine("UIOverlayText.mat now uses the Inter atlas.");
        }
        if (fm.HasProperty("_WeightBold")) { fm.SetFloat("_WeightBold", .5f); TMPro.ShaderUtilities.UpdateShaderRatios(fm); }

        var unlit = Shader.Find("Tatweer/UnlitVertex");
        if (unlit)
        {
            const string dp = "Assets/Driving/Resources/UI/UIDepthPanel.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(dp);
            if (!m) { m = new Material(unlit); AssetDatabase.CreateAsset(m, dp); }
            m.shader = unlit; m.enableInstancing = true;
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0); m.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.LessEqual); m.SetFloat("_Cull", 0);
            m.renderQueue = 3000;
            EditorUtility.SetDirty(m);
            log.AppendLine("UIDepthPanel.mat created (depth-tested unlit vertex colour).");
        }
        AssetDatabase.SaveAssets();
        return log.ToString();
    }
}

using UnityEditor;
using UnityEngine;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;

// op qa-foveation: enable the OpenXR Foveated Rendering feature for Android (Quest). The level is set at runtime by
// Tatweer.QuestFoveation.
public static partial class WorldBuilder
{
    static string QaFoveation()
    {
        var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
        if (!settings) return "OpenXR Android settings not found.";
        var f = settings.GetFeature<FoveatedRenderingFeature>();
        if (!f) return "FoveatedRenderingFeature not available in this OpenXR package.";
        bool was = f.enabled;
        f.enabled = true;
        EditorUtility.SetDirty(f); EditorUtility.SetDirty(settings);
        AssetDatabase.SaveAssets();
        return $"OpenXR Foveated Rendering (Android): {was} -> {f.enabled}.";
    }
}

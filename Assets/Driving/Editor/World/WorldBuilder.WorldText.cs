using System.Collections.Generic;
using Tatweer;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

// World sign lettering (TextMesh) used the font's default material ("GUI/Text Shader"), which has no depth test:
// lettering was drawn through whatever stood in front of it. Give every world TextMesh a depth-tested material
// (one shared material per font atlas). UI-layer text and the car's own text are left alone.
public static partial class WorldBuilder
{
    static string QaWorldText()
    {
        var shader = Shader.Find("Tatweer/WorldText");
        if (!shader) return "Shader Tatweer/WorldText not found (not compiled yet?).";
        var sim = Object.FindFirstObjectByType<DrivingSimulator>();
        var mats = new Dictionary<Texture, Material>();
        int n = 0, skipped = 0;
        foreach (var tm in Object.FindObjectsByType<TextMesh>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (!tm.gameObject.scene.IsValid()) continue;
            if (tm.gameObject.layer == 5 || (sim && tm.transform.IsChildOf(sim.transform))) { skipped++; continue; }
            var r = tm.GetComponent<MeshRenderer>(); if (!r || !tm.font) continue;
            var tex = tm.font.material ? tm.font.material.mainTexture : null; if (!tex) continue;
            if (!mats.TryGetValue(tex, out var m))
            {
                string path = $"Assets/Driving/World/WorldText_{tm.font.name.Replace(' ', '_')}.mat";
                m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!m) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
                m.shader = shader; m.mainTexture = tex; m.enableInstancing = true; m.renderQueue = 3000;
                EditorUtility.SetDirty(m); mats[tex] = m;
            }
            if (r.sharedMaterial != m) { r.sharedMaterial = m; EditorUtility.SetDirty(r); n++; }
        }
        AssetDatabase.SaveAssets(); SaveSceneNow();
        return $"World lettering now depth-tested: {n} TextMesh renderers moved to {mats.Count} shared material(s); {skipped} UI / car texts left as they were.";
    }
}

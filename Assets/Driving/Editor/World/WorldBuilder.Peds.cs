using System.Linq;
using System.Text;
using Tatweer.RoadRules;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// Skinned pedestrians (GITEXVR port): the CC-BY "Casual Man Character" (Bogdan Streletskiy) is attached to every
// PedestrianAgent. Its walk clip is copied with all position curves removed so it walks in place (the crossing
// controller moves the agent), driven by a one-state Animator. Materials use URP Simple Lit with 5 subtle tints.
// The original low-poly figure stays as the distant LOD (PedestrianAgent switches at lodDistance).
public static partial class WorldBuilder
{
    const string PedModel = "Assets/Driving/ThirdParty/casual_man_character/scene.gltf";
    const string PedFolder = "Assets/Driving/Pedestrians";

    static string QaPedSkin()
    {
        var log = new StringBuilder();
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PedModel);
        if (!prefab) return "Pedestrian model not imported.";
        EnsureFolder(PedFolder);
        // ---- walk clip, in place
        var src = AssetDatabase.LoadAllAssetsAtPath(PedModel).OfType<AnimationClip>().First();
        var clip = new AnimationClip { name = "WalkInPlace", frameRate = src.frameRate };
        foreach (var b in AnimationUtility.GetCurveBindings(src))
            if (!b.propertyName.StartsWith("m_LocalPosition")) AnimationUtility.SetEditorCurve(clip, b, AnimationUtility.GetEditorCurve(src, b));
        var settings = AnimationUtility.GetAnimationClipSettings(clip); settings.loopTime = true; AnimationUtility.SetAnimationClipSettings(clip, settings);
        AssetDatabase.DeleteAsset(PedFolder + "/WalkInPlace.anim"); AssetDatabase.CreateAsset(clip, PedFolder + "/WalkInPlace.anim");
        AssetDatabase.DeleteAsset(PedFolder + "/Pedestrian.controller");
        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(PedFolder + "/Pedestrian.controller");
        var state = ctrl.layers[0].stateMachine.AddState("Walk"); state.motion = clip;
        ctrl.layers[0].stateMachine.defaultState = state;
        // ---- materials (cheap URP Simple Lit, a few tints)
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Driving/ThirdParty/casual_man_character/textures/char_man_baseColor.png");
        var ti = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(tex));
        if (ti) { var a = ti.GetPlatformTextureSettings("Android"); a.overridden = true; a.maxTextureSize = 512; a.format = TextureImporterFormat.ASTC_6x6; ti.SetPlatformTextureSettings(a); ti.SaveAndReimport(); }
        Color[] tints = { Color.white, new Color(.92f, .95f, 1f), new Color(1f, .96f, .9f), new Color(.9f, .93f, .9f), new Color(.97f, .92f, .95f) };
        var mats = new Material[tints.Length];
        for (int i = 0; i < tints.Length; i++)
        {
            string p = $"{PedFolder}/Pedestrian_{i}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Simple Lit")); AssetDatabase.CreateAsset(m, p); }
            m.SetTexture("_BaseMap", tex); m.SetColor("_BaseColor", tints[i]); m.SetFloat("_Smoothness", .1f); m.enableInstancing = true;
            EditorUtility.SetDirty(m); mats[i] = m;
        }
        // ---- measure the model (rest pose sampled from the walk at t = 0)
        var probe = (GameObject)Object.Instantiate(prefab);
        clip.SampleAnimation(probe, 0);
        var bounds = new Bounds(); bool first = true;
        foreach (var smr in probe.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            var baked = new Mesh(); smr.BakeMesh(baked, true);
            foreach (var v in baked.vertices) { var w = smr.transform.TransformPoint(v); if (first) { bounds = new Bounds(w, Vector3.zero); first = false; } else bounds.Encapsulate(w); }
            Object.DestroyImmediate(baked);
        }
        Object.DestroyImmediate(probe);
        float scale = 1.75f / Mathf.Max(.1f, bounds.size.y);
        float footY = bounds.min.y * scale;
        log.AppendLine($"Pedestrian model height {bounds.size.y:0.00} -> scale {scale:0.000}");

        // ---- attach to every agent
        int n = 0, k = 0;
        foreach (var agent in Object.FindObjectsByType<PedestrianAgent>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var old = agent.transform.Find("Skinned"); if (old) Object.DestroyImmediate(old.gameObject);
            var root = new GameObject("Skinned").transform; root.SetParent(agent.transform, false);
            var inst = (GameObject)Object.Instantiate(prefab, root);
            inst.name = "Casual man";
            inst.transform.localScale = Vector3.one * scale;
            inst.transform.localPosition = new Vector3(0, -footY, 0);
            foreach (var an in inst.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(an);
            var anim = inst.AddComponent<Animator>();          // clip paths are relative to the model root
            anim.runtimeAnimatorController = ctrl; anim.applyRootMotion = false; anim.cullingMode = AnimatorCullingMode.CullCompletely;
            anim.avatar = null;
            var mat = mats[k++ % mats.Length];
            foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                smr.sharedMaterials = Enumerable.Repeat(mat, smr.sharedMaterials.Length).ToArray();
                smr.quality = SkinQuality.Bone2; smr.updateWhenOffscreen = false; smr.shadowCastingMode = ShadowCastingMode.Off; smr.receiveShadows = false;
                smr.gameObject.layer = agent.gameObject.layer;
            }
            agent.skin = anim; agent.skinRoot = root.gameObject;
            agent.lowParts = agent.GetComponentsInChildren<MeshRenderer>(true).Where(r => !r.transform.IsChildOf(root)).Cast<Renderer>().ToArray();
            EditorUtility.SetDirty(agent);
            n++;
        }
        AssetDatabase.SaveAssets(); SaveSceneNow();
        log.AppendLine($"Skinned pedestrian attached to {n} agents (low-poly figure kept as the distant LOD).");
        return log.ToString();
    }
}

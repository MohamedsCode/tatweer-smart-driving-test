using System.Collections.Generic;
using System.Linq;
using System.Text;
using Tatweer;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// Traffic v2 (GITEXVR port): 8 AI cars (4 per loop, both directions) using the CC-BY Toyota Camry 40 (mamont nikita)
// and Nissan Patrol (costoWRLD) models close up, the procedural low-poly car beyond (LODGroup). Models are scaled to
// real lengths, skinned parts baked to static meshes, interiors / labels dropped, materials converted to URP Simple
// Lit (one per glTF material, Camry body paint per car). The TrafficCar safety logic is unchanged.
public static partial class WorldBuilder
{
    const string TrafficFolder = "Assets/Driving/Traffic";
    static readonly Color[] TrafficPaints = { new Color(.92f, .92f, .9f), new Color(.72f, .74f, .76f), new Color(.08f, .09f, .1f), new Color(.62f, .6f, .55f), new Color(.15f, .22f, .38f), new Color(.55f, .08f, .08f) };

    static string QaTrafficV2()
    {
        var log = new StringBuilder();
        EnsureFolder(TrafficFolder);
        var old = GameObject.Find("AI Traffic"); if (old) Object.DestroyImmediate(old);
        var root = new GameObject("AI Traffic");
        var mgr = root.AddComponent<TrafficManager>();
        var cityMat = AssetDatabase.LoadAssetAtPath<Material>(Folder + "/WB_City.mat");
        var engineClip = Resources.Load<AudioClip>("Audio/Ambience/engine");
        var mixer = AssetDatabase.LoadAssetAtPath<UnityEngine.Audio.AudioMixer>("Assets/Driving/Audio/SimulatorMixer.mixer");
        var vehicleGroup = mixer ? mixer.FindMatchingGroups("Master/Vehicle").FirstOrDefault() : null;

        // loop, reverse, start fraction, cruise km/h, model (0 Camry, 1 Patrol)
        var plan = new (int loop, bool rev, float start, float kmh, int model)[]
        {
            (0, false, .08f, 42f, 0), (0, false, .58f, 40f, 1), (0, true, .33f, 41f, 0), (0, true, .83f, 39f, 0),
            (1, false, .28f, 56f, 0), (1, false, .78f, 52f, 1), (1, true, .03f, 55f, 0), (1, true, .53f, 54f, 0),
        };
        var assigns = new List<TrafficManager.Assignment>();
        int seed = 11;
        for (int i = 0; i < plan.Length; i++)
        {
            // far LOD: the procedural low-poly car (as before)
            var g = new G(new MB(), new MB(), 0);
            Car(g, Vector3.zero, 0, new Rng(seed++));
            var farMesh = PackedMesh(g.S, "AI car far " + i, false);
            AssetDatabase.DeleteAsset($"{TrafficFolder}/AICar_{i}.asset"); AssetDatabase.CreateAsset(farMesh, $"{TrafficFolder}/AICar_{i}.asset");
            var go = new GameObject("AI car " + i); go.transform.SetParent(root.transform, false);
            var far = new GameObject("Far"); far.transform.SetParent(go.transform, false);
            far.AddComponent<MeshFilter>().sharedMesh = farMesh;
            var farR = far.AddComponent<MeshRenderer>(); farR.sharedMaterial = cityMat;
            // near LOD: detailed model
            var near = plan[i].model == 0 ? CamryInstance(TrafficPaints[i % TrafficPaints.Length], i) : PatrolInstance();
            near.name = "Near"; near.transform.SetParent(go.transform, false);
            var nearR = near.GetComponentsInChildren<Renderer>();
            var lod = go.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(.09f, nearR), new LOD(.006f, new Renderer[] { farR }) });
            lod.fadeMode = LODFadeMode.None; lod.RecalculateBounds();
            var b = new Bounds(go.transform.position, Vector3.zero); foreach (var r in nearR) b.Encapsulate(r.bounds);
            var box = go.AddComponent<BoxCollider>(); box.center = go.transform.InverseTransformPoint(b.center); box.size = b.size;
            var rb = go.AddComponent<Rigidbody>(); rb.isKinematic = true; rb.interpolation = RigidbodyInterpolation.Interpolate; rb.useGravity = false;
            var car = go.AddComponent<TrafficCar>();
            car.halfLength = b.extents.z; car.halfWidth = b.extents.x;
            var snd = new GameObject("Engine"); snd.transform.SetParent(go.transform, false); snd.transform.localPosition = new Vector3(0, .8f, 1.6f);
            var src = snd.AddComponent<AudioSource>(); src.clip = engineClip; src.loop = true; src.playOnAwake = true; src.spatialBlend = 1; src.minDistance = 3; src.maxDistance = 45;
            src.rolloffMode = AudioRolloffMode.Logarithmic; src.volume = .5f; src.dopplerLevel = .3f; src.priority = 180; src.outputAudioMixerGroup = vehicleGroup;
            assigns.Add(new TrafficManager.Assignment { car = car, loop = plan[i].loop, reverse = plan[i].rev, start = plan[i].start, cruiseKmh = plan[i].kmh });
            log.AppendLine($"AI car {i}: {(plan[i].model == 0 ? "Camry" : "Patrol")}, {b.size.z:0.00} m long, loop {(plan[i].loop == 0 ? "inner ring" : "perimeter")}{(plan[i].rev ? " (reverse)" : "")}, {plan[i].kmh} km/h");
        }
        mgr.cars = assigns.ToArray();
        AssetDatabase.SaveAssets(); SaveSceneNow();
        return log.ToString();
    }

    static readonly Dictionary<string, Material> trafficMats = new Dictionary<string, Material>();

    static Material TrafficMat(Material src, Color? paint, string key)
    {
        string name = (key ?? src.name).Replace('/', '_').Replace(':', '_');
        if (trafficMats.TryGetValue(name, out var m) && m) return m;
        string path = $"{TrafficFolder}/Mat_{name}.mat";
        m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Simple Lit")); AssetDatabase.CreateAsset(m, path); }
        Color c = src.HasProperty("baseColorFactor") ? src.GetColor("baseColorFactor") : Color.white;
        var tex = src.HasProperty("baseColorTexture") ? src.GetTexture("baseColorTexture") : null;
        bool glass = src.name.ToLowerInvariant().Contains("vidrio") || src.name.ToLowerInvariant().Contains("window");
        if (paint.HasValue) c = paint.Value;
        if (glass) { c = new Color(.06f, .08f, .1f, 1); tex = null; }
        c.a = 1;
        m.SetColor("_BaseColor", c); m.SetTexture("_BaseMap", tex);
        m.SetFloat("_Smoothness", glass ? .9f : paint.HasValue ? .7f : .25f);
        m.SetFloat("_SpecularHighlights", glass || paint.HasValue ? 1 : 0);
        if (glass || paint.HasValue) { m.EnableKeyword("_SPECULAR_COLOR"); m.SetColor("_SpecColor", new Color(.35f, .35f, .35f)); }
        m.SetFloat("_Cull", 0f); m.doubleSidedGI = true;          // these models rely on double-sided faces
        if (tex && key != null && key.StartsWith("Patrol_")) m.SetTexture("_BaseMap", DegreenedTexture(tex));
        m.enableInstancing = true;
        EditorUtility.SetDirty(m); trafficMats[name] = m;
        return m;
    }

    static GameObject CamryInstance(Color paint, int index)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/ThirdParty/toyota_camry_40/scene.gltf");
        var inst = (GameObject)Object.Instantiate(prefab);
        foreach (var an in inst.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(an);
        foreach (var r in inst.GetComponentsInChildren<MeshRenderer>(true))
        {
            var mats = r.sharedMaterials.Select(mm => mm.name == "CAMRY" ? TrafficMat(mm, paint, "CamryPaint_" + ColorUtility.ToHtmlStringRGB(paint)) : TrafficMat(mm, null, "Camry_" + mm.name)).ToArray();
            r.sharedMaterials = mats; r.shadowCastingMode = ShadowCastingMode.On; r.receiveShadows = true;
            if (r.name.Contains("CAMRY_int")) r.shadowCastingMode = ShadowCastingMode.Off;
        }
        FitModel(inst, 4.82f, false);
        return inst;
    }

    static Mesh[] patrolBaked;
    static GameObject PatrolInstance()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/ThirdParty/low_poly_game_ready_nissan_patrol_car/scene.gltf");
        var inst = (GameObject)Object.Instantiate(prefab);
        foreach (var an in inst.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(an);
        // bake skinned parts to static meshes (shared assets), drop the floating label and the interior
        var smrs = inst.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        bool bake = patrolBaked == null || patrolBaked.Length != smrs.Length || patrolBaked.Any(x => !x);
        if (bake) patrolBaked = new Mesh[smrs.Length];
        for (int k = 0; k < smrs.Length; k++)
        {
            var smr = smrs[k];
            if (bake)
            {
                var m = new Mesh { name = "PatrolBaked_" + k }; smr.BakeMesh(m, true);
                string p = $"{TrafficFolder}/PatrolBaked_{k}.asset"; AssetDatabase.DeleteAsset(p); AssetDatabase.CreateAsset(m, p); patrolBaked[k] = m;
            }
            var mats = smr.sharedMaterials;
            var holder = new GameObject(smr.name); holder.transform.SetParent(inst.transform, false);
            holder.transform.SetPositionAndRotation(smr.transform.position, smr.transform.rotation);
            holder.AddComponent<MeshFilter>().sharedMesh = patrolBaked[k];
            var mr = holder.AddComponent<MeshRenderer>();
            mr.sharedMaterials = mats.Select(mm => TrafficMat(mm, null, "Patrol_" + mm.name)).ToArray();
            bool interior = mats.Any(mm => mm.name.StartsWith("DashBoard") || mm.name == "tv_screen");
            if (interior) Object.DestroyImmediate(holder);
            Object.DestroyImmediate(smr);
        }
        foreach (var r in inst.GetComponentsInChildren<MeshRenderer>(true).ToArray())
        {
            var bs = r.bounds.size; float thin = Mathf.Min(bs.x, Mathf.Min(bs.y, bs.z)), big = Mathf.Max(bs.x, Mathf.Max(bs.y, bs.z));
            if (r.name == "Object_21" || (thin < .1f && big > 3f)) { Object.DestroyImmediate(r.gameObject); continue; }   // the author's floating label
        }
        foreach (var r in inst.GetComponentsInChildren<MeshRenderer>(true).ToArray())
            if (!r.name.StartsWith("Object_") || r.sharedMaterial == null || r.sharedMaterial.shader.name.StartsWith("Shader Graphs")) r.sharedMaterials = r.sharedMaterials.Select(mm => mm && mm.shader.name.StartsWith("Shader Graphs") ? TrafficMat(mm, null, "Patrol_" + mm.name) : mm).ToArray();
        FitModel(inst, 5.05f, true);           // this model faces -z
        return inst;
    }

    // The Patrol's palette texture has bright green accents (trim, lower body): turn saturated greens neutral grey.
    static Texture2D degreened;
    static Texture2D DegreenedTexture(Texture src)
    {
        if (degreened) return degreened;
        string outPath = TrafficFolder + "/PatrolPalette_Degreened.png";
        var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(outPath);
        string srcPath = AssetDatabase.GetAssetPath(src);
        var imp = AssetImporter.GetAtPath(srcPath) as TextureImporter;
        if (imp && !imp.isReadable) { imp.isReadable = true; imp.SaveAndReimport(); }
        var t = AssetDatabase.LoadAssetAtPath<Texture2D>(srcPath);
        var px = t.GetPixels32();
        for (int i = 0; i < px.Length; i++)
        {
            var c = px[i];
            if (c.g > c.r + 18 && c.g > c.b + 18)
            {
                byte l = (byte)Mathf.Clamp((c.r * 30 + c.g * 59 + c.b * 11) / 100 * .85f, 0, 255);
                px[i] = new Color32(l, l, (byte)Mathf.Min(255, l + 4), c.a);
            }
        }
        var outTex = new Texture2D(t.width, t.height, TextureFormat.RGBA32, false); outTex.SetPixels32(px); outTex.Apply();
        System.IO.File.WriteAllBytes(outPath, outTex.EncodeToPNG()); Object.DestroyImmediate(outTex);
        AssetDatabase.ImportAsset(outPath);
        var ti = (TextureImporter)AssetImporter.GetAtPath(outPath);
        ti.mipmapEnabled = true; ti.maxTextureSize = 1024;
        var a = ti.GetPlatformTextureSettings("Android"); a.overridden = true; a.maxTextureSize = 1024; a.format = TextureImporterFormat.ASTC_6x6; ti.SetPlatformTextureSettings(a);
        ti.SaveAndReimport();
        degreened = AssetDatabase.LoadAssetAtPath<Texture2D>(outPath);
        return degreened;
    }

    // Scale to a real length (longest horizontal axis = z), centre on x/z, wheels on y = 0, optionally turn round.
    static void FitModel(GameObject inst, float length, bool flip)
    {
        var rs = inst.GetComponentsInChildren<Renderer>(true);
        if (rs.Length == 0) return;
        var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
        float s = length / Mathf.Max(.01f, b.size.z);
        inst.transform.localScale *= s;
        if (flip) inst.transform.rotation = Quaternion.Euler(0, 180, 0) * inst.transform.rotation;
        b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
        inst.transform.position -= new Vector3(b.center.x, b.min.y, b.center.z);
    }
}

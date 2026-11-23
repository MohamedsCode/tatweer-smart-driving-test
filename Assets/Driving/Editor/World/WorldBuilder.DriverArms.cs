using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Tatweer;

// op qa-arms-install (re-runnable): installs the rigged driver arms (Assets/Driving/Characters/DriverArms, ARMS_SPEC.md)
// in the car. Measures the real wheel rim, mounts LeftHandGripTarget / RightHandGripTarget on the rotating wheel at 9 and
// 3 o'clock, places the shoulders from the driver's eye point (car frame), sets up URP Lit materials and texture imports,
// limits the visual wheel rotation, and renders driver's-view checks at centre and full lock (Artifacts/Visual/arms-*.png).
public static partial class WorldBuilder
{
    const string ArmsDir = "Assets/Driving/Characters/DriverArms";
    const float VisualWheelLockDeg = 60f;   // hands stay at 9 and 3; beyond ~60 deg the upper arm crosses the cluster and the road view

    static string QaArmsInstall()
    {
        var log = new StringBuilder();
        var sim = Object.FindFirstObjectByType<DrivingSimulator>(FindObjectsInactive.Include);
        if (!sim || !sim.wheel || !sim.vehicle || !sim.head) return "DrivingSimulator, wheel, vehicle or head missing.";
        Transform car = sim.vehicle.transform, wheel = sim.wheel;

        // ---- imports: normal maps, tiling sleeve, Quest-friendly sizes; mesh not readable
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { ArmsDir + "/Textures" }))
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            if (p.EndsWith("_Roughness.png")) continue;   // MetallicSmoothness carries it for URP
            var ti = (TextureImporter)AssetImporter.GetAtPath(p); bool dirty = false;
            bool normal = p.EndsWith("_Normal.png"), data = normal || p.EndsWith("_MetallicSmoothness.png");
            if (normal && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; dirty = true; }
            if (!normal && data && ti.sRGBTexture) { ti.sRGBTexture = false; dirty = true; }
            var wrap = p.Contains("Sleeve") ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            if (ti.wrapMode != wrap) { ti.wrapMode = wrap; dirty = true; }
            if (ti.mipmapEnabled == false) { ti.mipmapEnabled = true; dirty = true; }
            var android = ti.GetPlatformTextureSettings("Android");
            int max = p.Contains("Sleeve") ? 512 : 1024;
            if (!android.overridden || android.maxTextureSize != max || android.format != TextureImporterFormat.ASTC_6x6)
            { android.overridden = true; android.maxTextureSize = max; android.format = TextureImporterFormat.ASTC_6x6; ti.SetPlatformTextureSettings(android); dirty = true; }
            if (dirty) ti.SaveAndReimport();
        }
        var mi = (ModelImporter)AssetImporter.GetAtPath(ArmsDir + "/DriverArms.fbx");
        if (mi.isReadable || mi.importAnimation || mi.importCameras || mi.importLights)
        { mi.isReadable = false; mi.importAnimation = false; mi.importCameras = false; mi.importLights = false; mi.SaveAndReimport(); }

        // ---- URP Lit materials (2 slots, shared by both arms)
        Material Mat(string name)
        {
            string path = $"{ArmsDir}/DriverArms_{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            Texture2D T(string s) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{ArmsDir}/Textures/DriverArms_{name}_{s}.png");
            m.SetTexture("_BaseMap", T("BaseColor")); m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BumpMap", T("Normal")); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP");
            m.SetTexture("_MetallicGlossMap", T("MetallicSmoothness")); m.EnableKeyword("_METALLICSPECGLOSSMAP");
            m.SetFloat("_Smoothness", 1f); m.SetFloat("_SmoothnessTextureChannel", 0); m.SetFloat("_Metallic", 0);
            m.SetFloat("_EnvironmentReflections", 1); m.SetFloat("_SpecularHighlights", 1);
            m.enableInstancing = false; EditorUtility.SetDirty(m);
            return m;
        }
        Material skin = Mat("Skin"), sleeve = Mat("Sleeve");

        // ---- wheel frame + rim (wheel local: +Z into the dash, +X driver's right, +Y up)
        var wheelSaved = wheel.localRotation; wheel.localRotation = Quaternion.identity;
        log.AppendLine($"Wheel frame vs car: right.right {Vector3.Dot(wheel.right, car.right):0.00}, forward.forward {Vector3.Dot(wheel.forward, car.forward):0.00}, up.up {Vector3.Dot(wheel.up, car.up):0.00}");
        var rimR = new List<float>(); var rimZ = new List<(float r, float z)>();
        foreach (var mf in wheel.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!mf.sharedMesh || mf.name.Contains("Grip") || mf.GetComponentInParent<DriverArms>()) continue;
            var mesh = mf.sharedMesh; if (!mesh.isReadable) { log.AppendLine("  (unreadable wheel mesh " + mf.name + ")"); continue; }
            foreach (var v in mesh.vertices) { var l = wheel.InverseTransformPoint(mf.transform.TransformPoint(v)); float r = new Vector2(l.x, l.y).magnitude; rimR.Add(r); rimZ.Add((r, l.z)); }
        }
        float R = .185f, tube = .016f, rimZc = 0f;
        if (rimR.Count > 100)
        {
            // the rim is the densest ring of vertices between 12 and 30 cm (paddles / trim stick out further but are sparse)
            var bins = new int[40]; foreach (var r in rimR) { int b = Mathf.FloorToInt((r - .10f) / .005f); if (b >= 0 && b < bins.Length) bins[b]++; }
            int peak = 4; for (int b = 4; b < bins.Length; b++) if (bins[b] > bins[peak]) peak = b;
            // outer edge of the rim: last 5 mm band (before the first empty gap) still holding >= 15% of the peak density;
            // beyond the gap sit the paddle shifters
            int edge = peak; for (int b = peak; b < bins.Length && bins[b] > 0; b++) if (bins[b] >= bins[peak] * .15f) edge = b;
            float outer = .10f + (edge + 1) * .005f, rc = .10f + (peak + .5f) * .005f;
            tube = .016f; R = outer - tube;
            var zs = rimZ.Where(q => Mathf.Abs(q.r - R) < .012f).Select(q => q.z).OrderBy(z => z).ToList();
            rimZc = zs.Count > 10 ? zs[zs.Count / 2] : 0f;
            log.AppendLine($"  ring histogram peak at {rc:0.000} m ({bins[peak]} vertices); bins 10-30 cm (5 mm): " + string.Join(" ", bins));
        }
        else if (SteeringWheelGrab.Instance || Object.FindFirstObjectByType<SteeringWheelGrab>()) R = Object.FindFirstObjectByType<SteeringWheelGrab>().rimRadius;
        log.AppendLine($"Rim: centreline radius {R:0.000} m, tube radius {tube:0.000} m, rim plane z {rimZc:0.000} (from {rimR.Count} vertices; arms modelled for 0.185 / 0.016)");

        // ---- grip targets on the rotating wheel (9 and 3 o'clock); rotation = LookRotation(radial out, toward 12)
        GameObject Grip(string n, float side)
        {
            var t = wheel.Find(n); if (!t) { t = new GameObject(n).transform; t.SetParent(wheel, false); }
            t.localPosition = new Vector3(side * R, 0, rimZc);
            t.localRotation = Quaternion.LookRotation(new Vector3(side, 0, 0), Vector3.up);
            t.localScale = Vector3.one;
            return t.gameObject;
        }
        var gl = Grip("LeftHandGripTarget", -1); var gr = Grip("RightHandGripTarget", 1);

        // ---- arms instance in the car
        var old = car.Find("Driver arms"); if (old) Object.DestroyImmediate(old.gameObject);
        var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(ArmsDir + "/DriverArms.fbx");
        var arms = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
        arms.name = "Driver arms"; arms.transform.SetParent(car, false);
        Transform B(string n) => arms.GetComponentsInChildren<Transform>(true).First(x => x.name == n);

        // shoulders: from the eye point in the car frame (shoulder joints ~0.24 m below the eyes and just ahead of them,
        // as for a driver sitting up to the wheel), centred on the wheel laterally; spacing 0.40 m as modelled
        Vector3 eye = car.InverseTransformPoint(sim.head.position), wc = car.InverseTransformPoint(wheel.position);
        Vector3 sc = new Vector3(wc.x, eye.y - .24f, eye.z + .04f);
        arms.transform.localPosition = sc; arms.transform.localRotation = Quaternion.identity; arms.transform.localScale = Vector3.one;
        Physics.SyncTransforms();
        log.AppendLine($"Eye (car) {eye:F3}, wheel centre (car) {wc:F3}, shoulder centre (car) {sc:F3}");

        foreach (var smr in arms.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            var mats = smr.sharedMaterials.Select(m => m && m.name.ToLower().Contains("sleeve") ? sleeve : skin).ToArray();
            if (mats.Length == 2 && mats[0] == mats[1]) mats = new[] { skin, sleeve };
            smr.sharedMaterials = mats;
            smr.shadowCastingMode = ShadowCastingMode.Off; smr.receiveShadows = true;
            smr.updateWhenOffscreen = false; smr.skinnedMotionVectors = false;
            smr.localBounds = new Bounds(Vector3.zero, Vector3.one * 2.4f);
            smr.quality = SkinQuality.Bone4;
            smr.gameObject.layer = wheel.gameObject.layer;
        }
        foreach (var t in arms.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = wheel.gameObject.layer;

        var da = arms.GetComponent<DriverArms>() ?? arms.AddComponent<DriverArms>();
        da.car = car;
        DriverArms.Arm Arm(string s, Transform grip, float side)
        {
            var a = new DriverArms.Arm { upper = B("UpperArm." + s), fore = B("Forearm." + s), hand = B("Hand." + s), socket = B("GripSocket." + s), grip = grip };
            Vector3 sh = car.InverseTransformPoint(a.upper.position);
            a.elbowHintLocal = sh + new Vector3(side * .30f, -.45f, .10f);   // elbows hang down and a little outward
            return a;
        }
        da.left = Arm("L", gl.transform, -1); da.right = Arm("R", gr.transform, 1);
        EditorUtility.SetDirty(da);

        // ---- visual wheel range (car steering unchanged; physical grab maps through the same value)
        sim.steeringWheelLockDeg = VisualWheelLockDeg; EditorUtility.SetDirty(sim);

        // ---- edit-mode check: solve at centre and full lock, measure reach and capture the driver's view
        var bones = arms.GetComponentsInChildren<Transform>(true).ToDictionary(t => t, t => t.localRotation);
        foreach (float ang in new[] { 0f, -VisualWheelLockDeg, VisualWheelLockDeg })
        {
            wheel.localRotation = Quaternion.Euler(0, 0, ang);
            foreach (var kv in bones) kv.Key.localRotation = kv.Value;
            da.SolveNow();
            float eL = Vector3.Distance(da.left.socket.position, gl.transform.position);
            float eR = Vector3.Distance(da.right.socket.position, gr.transform.position);
            float elbowL = Vector3.Angle(da.left.upper.position - da.left.fore.position, da.left.hand.position - da.left.fore.position);
            float elbowR = Vector3.Angle(da.right.upper.position - da.right.fore.position, da.right.hand.position - da.right.fore.position);
            float protL = Vector3.Distance(da.left.upper.parent.localPosition, da.left.shoulderRest), protR = Vector3.Distance(da.right.upper.parent.localPosition, da.right.shoulderRest);
            log.AppendLine($"  shoulder protraction L {protL * 100:0.0} cm, R {protR * 100:0.0} cm");
            log.AppendLine($"Wheel {ang:+0;-0;0} deg: socket-to-grip error L {eL * 1000:0.0} mm, R {eR * 1000:0.0} mm (reach short L {da.left.LastReachError * 1000:0} mm, R {da.right.LastReachError * 1000:0} mm); elbow L {elbowL:0} deg, R {elbowR:0} deg");
            Vector3 eyeW = sim.head.position;
            Shot($"arms-driver-{(ang == 0 ? "centre" : ang < 0 ? "left" : "right")}", eyeW, wheel.position + car.up * -.05f, 70);
        }
        Shot("arms-side", car.TransformPoint(sc + new Vector3(-.75f, .05f, .25f)), wheel.position, 55);
        foreach (var kv in bones) kv.Key.localRotation = kv.Value;   // the scene keeps the bind pose (runtime solves every frame)
        wheel.localRotation = wheelSaved;

        AssetDatabase.SaveAssets(); SaveSceneNow();
        log.AppendLine("Installed 'Driver arms' (DriverArms component), grip targets on the wheel, visual wheel lock " + VisualWheelLockDeg + " deg. Captures in " + ReviewDir + "/arms-*.png");
        return log.ToString();
    }

    // op qa-cluster-fix: indicator arrows in front of the cluster screen (they sat just behind it), 1.4x larger, either side
    // of the speed-limit roundel (moved by VRHud to the top centre); the brand label there is hidden to make room.
    static string QaClusterFix()
    {
        var dash = Object.FindFirstObjectByType<PatrolDashboard>(FindObjectsInactive.Include);
        if (!dash || !dash.leftArrow || !dash.rightArrow || !dash.digitalSpeed) return "PatrolDashboard / arrows / digital speed missing.";
        var ds = dash.digitalSpeed.transform; var log = new StringBuilder();
        foreach (var (r, side) in new[] { (dash.leftArrow, -1f), (dash.rightArrow, 1f) })
        {
            var t = r.transform;
            // the chevron is a flat mesh in its local XY plane: lay that plane on the cluster screen (it was seen edge-on)
            float before = Vector3.Angle(t.forward, ds.forward);
            t.rotation = ds.rotation;
            t.localScale = Vector3.one;
            // rebuild the chevron: the old outline was fan-triangulated from a non-convex corner (left arrow -> a sliver)
            float sz = .0105f;
            var v = new[] { new Vector3(side * sz, 0, 0), new Vector3(0, sz * .8f, 0), new Vector3(0, -sz * .8f, 0),
                            new Vector3(0, sz * .32f, 0), new Vector3(-side * sz, sz * .32f, 0), new Vector3(-side * sz, -sz * .32f, 0), new Vector3(0, -sz * .32f, 0) };
            var tri = new System.Collections.Generic.List<int> { 0, 1, 2, 3, 4, 5, 3, 5, 6 };
            int n = tri.Count; for (int k = 0; k < n; k += 3) { tri.Add(tri[k]); tri.Add(tri[k + 2]); tri.Add(tri[k + 1]); }   // both faces
            var mesh = new Mesh { name = r.name + " chevron" }; mesh.vertices = v; mesh.colors = Enumerable.Repeat(Color.white, v.Length).ToArray(); mesh.SetTriangles(tri, 0); mesh.RecalculateBounds(); mesh.RecalculateNormals();
            string mp = "Assets/Driving/Vehicle/Processed/Cluster_" + r.name.Replace(' ', '_') + ".asset";
            AssetDatabase.DeleteAsset(mp); AssetDatabase.CreateAsset(mesh, mp);
            r.GetComponent<MeshFilter>().sharedMesh = mesh;
            log.AppendLine($"{r.name}: plane was {before:0} deg off the screen; chevron rebuilt");
            Physics.SyncTransforms();
            Vector3 want = ds.position + ds.right * (side * .031f) + ds.up * .029f - ds.forward * .004f;
            t.position += want - r.bounds.center;
            EditorUtility.SetDirty(t);
            log.AppendLine($"{r.name}: centre {r.bounds.center:F3} (digital speed {ds.position:F3})");
        }
        var brand = dash.leftArrow.transform.parent ? dash.leftArrow.transform.parent.Find("Brand") : null;
        if (brand) { brand.gameObject.SetActive(false); EditorUtility.SetDirty(brand.gameObject); log.AppendLine("Brand label hidden."); }
        SaveSceneNow();
        return log.ToString();
    }

    // op qa-gltf-report: glTFast import report for the car model (errors are only shown in the inspector otherwise)
    static string QaGltfReport()
    {
        var imp = AssetImporter.GetAtPath("Assets/Driving/ThirdParty/volkswagen_jetta_gli_2025/scene.gltf");
        if (!imp) return "no importer";
        var sb = new StringBuilder("importer " + imp.GetType().FullName + "\n");
        foreach (var f in imp.GetType().GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public))
        {
            if (!f.Name.ToLower().Contains("report")) continue;
            var v = f.GetValue(imp) as System.Collections.IEnumerable; if (v == null) continue;
            foreach (var item in v)
            {
                var t = item.GetType(); string line = "";
                foreach (var ff in t.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
                {
                    var val = ff.GetValue(item);
                    line += ff.Name + "=" + (val is System.Array arr ? string.Join("|", arr.Cast<object>()) : val) + " ";
                }
                sb.AppendLine(line);
            }
        }
        var sim = Object.FindFirstObjectByType<DrivingSimulator>(FindObjectsInactive.Include);
        if (sim && sim.wheel)
            foreach (var mf in sim.wheel.GetComponentsInChildren<MeshFilter>(true))
                if (mf.sharedMesh) sb.AppendLine($"  wheel part {mf.name} mesh '{mf.sharedMesh.name}' tris {mf.sharedMesh.triangles.Length / 3} from {AssetDatabase.GetAssetPath(mf.sharedMesh)} active {mf.gameObject.activeInHierarchy}");
        var go = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/ThirdParty/volkswagen_jetta_gli_2025/scene.gltf");
        sb.AppendLine("main asset: " + (go ? go.name + " renderers " + go.GetComponentsInChildren<Renderer>(true).Length : "NONE"));
        return sb.ToString();
    }
}

using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

public static partial class WorldBuilder
{
    const string PatrolFbx = "Assets/Driving/Vehicle/NissanPatrol.fbx";
    // Real 2022 Patrol (Y62) is ~5.17 m long; the source model is 4.71 m.
    const float PatrolScale = 5.17f / 4.71f;

    static string VehicleOp(string op)
    {
        switch (op)
        {
            case "car-preview": return CarPreview();
            case "car-idmap": return CarIdMap();
            case "car-install": return CarInstall();
            case "car-capture": return CarCapture();
            case "rules-build": return RulesBuild();
            case "rules-validate": return RulesValidate();
            case "rules-capture": return RulesCapture();
            case "car-hud-mirrors": return CarHudMirrors();
            case "sky": return SkyOnly();
            case "streets": return Streets();
            case "perf": return PerfEstimate();
            case "hud-capture": return HudCapture();
            case "rules-test-start":
            {
                var old = GameObject.Find("Road rules self-test"); if (old) Object.DestroyImmediate(old);
                if (File.Exists("Artifacts/RoadRules/selftest.txt")) File.Delete("Artifacts/RoadRules/selftest.txt");
                PlayerSettings.runInBackground = true;
                new GameObject("Road rules self-test").AddComponent<Tatweer.RoadRules.RoadRulesSelfTest>();
                PlayModePump.Active = true;
                return "Self-test object added; enter play mode to run (frames are pumped by PlayModePump).";
            }
            case "rules-test-stop":
            {
                EditorApplication.isPlaying = false;
                PlayerSettings.runInBackground = false;
                return "Play mode stopped; runInBackground restored.";
            }
            case "android-switch":
                EditorUserBuildSettings.SwitchActiveBuildTargetAsync(BuildTargetGroup.Android, BuildTarget.Android);
                return "Switching to Android (async).";
            case "android-build":
            {
                if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android) throw new System.InvalidOperationException("Active target is " + EditorUserBuildSettings.activeBuildTarget);
                Directory.CreateDirectory("Builds/Android");
                // only ever one current build: remove stale APKs (e.g. the pre-rename DesertDrive.apk)
                if (Directory.Exists("Builds/Android")) foreach (var old in Directory.GetFiles("Builds/Android", "*.apk")) File.Delete(old);
                var opts = new BuildPlayerOptions { scenes = new[] { "Assets/Driving/DrivingCity.unity" }, locationPathName = "Builds/Android/TatweerSmartDrivingTest.apk", target = BuildTarget.Android, options = BuildOptions.None };
                var report = UnityEditor.BuildPipeline.BuildPlayer(opts);
                var sb = new System.Text.StringBuilder();
                sb.AppendLine($"Result {report.summary.result}, size {report.summary.totalSize / (1024f * 1024f):0.0} MB, time {report.summary.totalTime}, errors {report.summary.totalErrors}, warnings {report.summary.totalWarnings}");
                sb.AppendLine($"Scripting backend {PlayerSettings.GetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Android)}, architectures {PlayerSettings.Android.targetArchitectures}, graphics {string.Join(",", PlayerSettings.GetGraphicsAPIs(BuildTarget.Android))}, minSdk {PlayerSettings.Android.minSdkVersion}");
                foreach (var step in report.steps) foreach (var m in step.messages) if (m.type == LogType.Error || m.type == LogType.Exception) sb.AppendLine("ERROR: " + m.content.Split((char)10)[0]);
                var big = report.packedAssets.SelectMany(pa => pa.contents).GroupBy(c => System.IO.Path.GetExtension(c.sourceAssetPath)).Select(g => (g.Key, g.Sum(c => (long)c.packedSize))).OrderByDescending(x => x.Item2).Take(8);
                foreach (var (ext, size) in big) sb.AppendLine($"  packed {ext}: {size / (1024f * 1024f):0.0} MB");
                File.WriteAllText("Artifacts/RoadRules/android-build.txt", sb.ToString());
                return sb.ToString();
            }
            case "rules-test-cleanup":
            {
                PlayModePump.Active = false;
                PlayerSettings.runInBackground = false;
                var t = GameObject.Find("Road rules self-test"); if (t) Object.DestroyImmediate(t);
                UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene());
                UnityEditor.SceneManagement.EditorSceneManager.SaveScene(UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene());
                return "Self-test object removed, scene saved.";
            }
            default: return QaOp(op);
        }
    }

    // World-space bounds of every sub-mesh, for classifying parts (paint, glass, tyres, interior).
    static string DescribeParts(GameObject inst)
    {
        var sb = new StringBuilder();
        foreach (var mf in inst.GetComponentsInChildren<MeshFilter>(true))
        {
            var mesh = mf.sharedMesh; var r = mf.GetComponent<Renderer>(); var v = mesh.vertices;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var idx = mesh.GetIndices(s);
                if (idx.Length == 0) continue;
                Vector3 p0 = mf.transform.TransformPoint(v[idx[0]]);
                var b = new Bounds(p0, Vector3.zero);
                foreach (var i in idx) b.Encapsulate(mf.transform.TransformPoint(v[i]));
                var m = r.sharedMaterials[Mathf.Min(s, r.sharedMaterials.Length - 1)];
                Color c = m && m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.magenta;
                Vector3 lc = inst.transform.InverseTransformPoint(b.center);
                sb.AppendLine($"{mf.name}/{s} {(m ? m.name : "null")} col=({c.r:F2},{c.g:F2},{c.b:F2},{c.a:F2}) tris={idx.Length / 3} localC=({lc.x:F2},{lc.y:F2},{lc.z:F2}) size=({b.size.x:F2},{b.size.y:F2},{b.size.z:F2})");
            }
        }
        return sb.ToString();
    }

    // Render every material slot in a unique flat colour from the driver's eye and report where each lands on screen.
    static string CarIdMap()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PatrolFbx);
        var inst = (GameObject)Object.Instantiate(prefab);
        inst.transform.localScale = Vector3.one * PatrolScale;
        inst.transform.rotation = Quaternion.Euler(0, -90, 0);
        inst.transform.position = Vector3.zero;
        foreach (var t in inst.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 31;
        var all = inst.GetComponentsInChildren<Renderer>().Select(r => r.bounds).Aggregate((a, b) => { a.Encapsulate(b); return a; });
        Vector3 at = new Vector3(0, .04f, -300);
        inst.transform.position += at - new Vector3(all.center.x, all.min.y, all.center.z);
        var unlit = Shader.Find("Universal Render Pipeline/Unlit");
        var names = new List<string>();
        var cols = new List<Color32>();
        foreach (var r in inst.GetComponentsInChildren<Renderer>())
        {
            var mats = new Material[r.sharedMaterials.Length];
            for (int i = 0; i < mats.Length; i++)
            {
                int id = names.Count;
                var c = new Color32((byte)(30 + (id % 6) * 44), (byte)(30 + ((id / 6) % 6) * 44), (byte)(30 + ((id / 36) % 6) * 44), 255);
                names.Add(r.name + "/" + i + " " + (r.sharedMaterials[i] ? r.sharedMaterials[i].name : "null"));
                cols.Add(c);
                mats[i] = new Material(unlit); mats[i].SetColor("_BaseColor", ((Color)c).linear);
            }
            r.sharedMaterials = mats;
        }
        const int W = 400, H = 250;
        var go = new GameObject("id cam"); var cam = go.AddComponent<Camera>();
        cam.transform.position = at + new Vector3(-.45f, 1.52f, -.18f);
        cam.transform.LookAt(at + new Vector3(-.45f, 1.2f, 4.8f));
        cam.fieldOfView = 70; cam.nearClipPlane = .02f; cam.farClipPlane = 30; cam.cullingMask = 1 << 31;
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;
        bool fog = RenderSettings.fog; RenderSettings.fog = false;
        var rt = new RenderTexture(W, H, 24); cam.targetTexture = rt; cam.Render();
        RenderTexture.active = rt; var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply(); RenderTexture.active = null;
        File.WriteAllBytes(ReviewDir + "/car-idmap.png", tex.EncodeToPNG());
        RenderSettings.fog = fog;
        var sb = new StringBuilder();
        sb.AppendLine("eye local (-.45, 1.52, -.18); image " + W + "x" + H + " (x right, y up), car-local eye frame");
        var white = new Material(unlit); white.SetColor("_BaseColor", Color.white);
        var black = new Material(unlit); black.SetColor("_BaseColor", Color.black);
        var rends = inst.GetComponentsInChildren<Renderer>();
        int gid = 0;
        sb.AppendLine("views: driver | front34 | side-left | rear34");
        var views = new[] {
            new KeyValuePair<Vector3, Vector3>(new Vector3(-.45f, 1.52f, -.18f), new Vector3(-.45f, 1.2f, 4.8f)),
            new KeyValuePair<Vector3, Vector3>(new Vector3(4.5f, 2.1f, 6.5f), new Vector3(0, .9f, 0)),
            new KeyValuePair<Vector3, Vector3>(new Vector3(-8, 1.3f, 0), new Vector3(0, .9f, 0)),
            new KeyValuePair<Vector3, Vector3>(new Vector3(-4.5f, 2.4f, -6.5f), new Vector3(0, .9f, 0)) };
        foreach (var r0 in rends)
            for (int i = 0; i < r0.sharedMaterials.Length; i++, gid++)
            {
                foreach (var r1 in rends) r1.sharedMaterials = Enumerable.Repeat(black, r1.sharedMaterials.Length).ToArray();
                var m = r0.sharedMaterials; m[i] = white; r0.sharedMaterials = m;
                string line = "";
                bool any = false;
                foreach (var view in views)
                {
                    cam.transform.position = at + view.Key; cam.transform.LookAt(at + view.Value);
                    cam.Render();
                    RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply(); RenderTexture.active = null;
                    var px = tex.GetPixels32();
                    int n = 0, minx = W, maxx = 0, miny = H, maxy = 0; long sx = 0, sy = 0;
                    for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
                            if (px[y * W + x].r > 128) { n++; sx += x; sy += y; minx = Mathf.Min(minx, x); maxx = Mathf.Max(maxx, x); miny = Mathf.Min(miny, y); maxy = Mathf.Max(maxy, y); }
                    line += n > 20 ? $" | {n}px c({sx / n},{sy / n}) x[{minx}-{maxx}] y[{miny}-{maxy}]" : " | -";
                    any |= n > 20;
                }
                if (any) sb.AppendLine(names[gid] + line);
            }
        cam.targetTexture = null; rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(tex); Object.DestroyImmediate(go); Object.DestroyImmediate(inst);
        return sb.ToString();
    }

    static string CarCapture()
    {
        var cam = Camera.main;
        var car = FindDriver().transform;
        Vector3 eye = cam.transform.position;
        Shot("cockpit-1-ahead", eye, eye + car.forward * 30 + Vector3.down * .6f, 90);
        Shot("cockpit-2-cluster", eye, eye + car.forward * 1 + Vector3.down * .62f, 60);
        Shot("cockpit-3-left", eye, eye + car.forward * 10 - car.right * 9 - Vector3.up * .5f, 90);
        Shot("cockpit-4-screen", eye, eye + car.forward * 1 + car.right * .55f - Vector3.up * .55f, 60);
        Vector3 c = car.position + Vector3.up * .8f;
        Shot("car-ext-front34", c + car.forward * 6.5f + car.right * 4.5f + Vector3.up * 1.2f, c, 50);
        Shot("car-ext-rear34", c - car.forward * 6.5f - car.right * 4.5f + Vector3.up * 1.5f, c, 50);
        Shot("car-ext-side", c - car.right * 8 + Vector3.up * .4f, c, 45);
        return "Cockpit and exterior captured. Eye " + eye.ToString("F2");
    }

    static string CarPreview()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PatrolFbx);
        if (!prefab) throw new System.InvalidOperationException("Patrol FBX not imported.");
        var inst = (GameObject)Object.Instantiate(prefab);
        inst.name = "Patrol preview (temporary)";
        inst.transform.localScale = Vector3.one * PatrolScale;
        inst.transform.rotation = Quaternion.Euler(0, -90, 0);
        inst.transform.position = Vector3.zero;
        var all = inst.GetComponentsInChildren<Renderer>().Select(r => r.bounds).Aggregate((a, b) => { a.Encapsulate(b); return a; });
        Vector3 at = new Vector3(5, .04f, -70);
        inst.transform.position = at - new Vector3(all.center.x, all.min.y, all.center.z);
        string parts = DescribeParts(inst);
        File.WriteAllText(ReviewDir + "/patrol-parts.txt", parts);
        Vector3 c = at + Vector3.up * .9f;
        Shot("car-a-front34", c + new Vector3(4.5f, 1.2f, 6.5f), c, 50);
        Shot("car-b-side", c + new Vector3(-8, .4f, 0), c, 45);
        Shot("car-c-rear34", c + new Vector3(-4.5f, 1.5f, -6.5f), c, 50);
        Shot("car-d-top", c + new Vector3(0, 9, 0.01f), c, 50);
        foreach (float z in new[] { -.6f, -.25f })
            Shot("car-e-interior z" + z, at + new Vector3(-.45f, 1.55f, z), at + new Vector3(-.45f, 1.3f, z + 5), 90);
        Shot("car-f-interior-down", at + new Vector3(-.45f, 1.55f, -.4f), at + new Vector3(-.45f, .9f, .6f), 90);
        Object.DestroyImmediate(inst);
        return "Preview captured; size " + (all.size * 1).ToString("F2") + "\n" + parts;
    }
}

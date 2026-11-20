using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// File-driven editor jobs for world building (works while the editor is unfocused).
// Write an operation name to Temp/CityJob.request; the result lands in Artifacts/WorldBuild/job-result.txt.
[InitializeOnLoad]
public static class CityJob
{
    const string RequestPath = "Temp/CityJob.request";
    const string OutputDir = "Artifacts/WorldBuild";
    const string OutputPath = OutputDir + "/job-result.txt";

    static CityJob() { EditorApplication.update += Poll; }

    static void Poll()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating || !File.Exists(RequestPath)) return;
        string op = File.ReadAllText(RequestPath).Trim();
        File.Delete(RequestPath);
        Directory.CreateDirectory(OutputDir);
        try
        {
            if (op == "refresh")
            {
                File.WriteAllText(OutputPath, "REFRESH REQUESTED " + DateTime.Now.ToString("HH:mm:ss"));
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                return;
            }
            // play / stop: drive Play mode without the MCP bridge (automated tests)
            if (op == "play") { File.WriteAllText(OutputPath, "OK play"); EditorApplication.EnterPlaymode(); return; }
            if (op == "stop") { File.WriteAllText(OutputPath, "OK stop"); EditorApplication.ExitPlaymode(); return; }
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Exit Play mode first.");
            if (EditorSceneManager.GetActiveScene().path != "Assets/Driving/DrivingCity.unity")
                throw new InvalidOperationException("DrivingCity must be the active scene.");
            string result;
            switch (op)
            {
                case "inventory": result = Inventory(); break;
                default:
                    // Dispatch to WorldBuilder.Run(op) via reflection so this file compiles independently.
                    var type = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("WorldBuilder")).FirstOrDefault(t => t != null);
                    if (type == null) throw new InvalidOperationException("WorldBuilder not compiled.");
                    result = (string)type.GetMethod("Run").Invoke(null, new object[] { op });
                    break;
            }
            File.WriteAllText(OutputPath, "OK " + op + "\n" + result);
        }
        catch (Exception e)
        {
            var inner = e is System.Reflection.TargetInvocationException && e.InnerException != null ? e.InnerException : e;
            File.WriteAllText(OutputPath, "FAILED " + op + "\n" + inner);
            Debug.LogException(inner);
        }
    }

    static string Inventory()
    {
        var sb = new StringBuilder();
        var scene = EditorSceneManager.GetActiveScene();
        foreach (var root in scene.GetRootGameObjects())
        {
            sb.AppendLine($"ROOT '{root.name}' children={root.transform.childCount} renderers={root.GetComponentsInChildren<Renderer>(true).Length} pos={root.transform.position}");
            var groups = root.transform.Cast<Transform>()
                .GroupBy(t => Regex.Replace(t.name, @"[\d\-]+", "#"))
                .OrderByDescending(g => g.Count());
            foreach (var g in groups.Take(60))
            {
                var first = g.First();
                var r = first.GetComponent<Renderer>();
                string mats = string.Join(",", g.Select(t => t.GetComponent<Renderer>()).Where(x => x).Select(x => x.sharedMaterial ? x.sharedMaterial.name : "null").Distinct().Take(6));
                sb.AppendLine($"   {g.Count(),5} x '{g.Key}' mats=[{mats}] col={(first.GetComponent<Collider>() ? first.GetComponent<Collider>().GetType().Name : "-")} kids={first.childCount}");
            }
        }
        var driver = UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None).FirstOrDefault(m => m.GetType().Name == "DrivingSimulator");
        if (driver)
        {
            var cps = (Vector3[])driver.GetType().GetField("checkpoints").GetValue(driver);
            sb.AppendLine("Vehicle at " + driver.transform.position + " checkpoints: " + string.Join(" ", cps.Select(c => $"({c.x:0},{c.z:0})")));
        }
        long tris = 0; int renderers = 0;
        foreach (var f in UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None)) if (f.sharedMesh) { tris += f.sharedMesh.triangles.Length / 3; renderers++; }
        sb.AppendLine($"Mesh renderers {renderers}, triangles {tris}");
        sb.AppendLine($"Fog {RenderSettings.fog} {RenderSettings.fogMode} {RenderSettings.fogDensity} color {RenderSettings.fogColor}; sun {(RenderSettings.sun ? RenderSettings.sun.transform.eulerAngles.ToString() : "none")}; shadowDistance {QualitySettings.shadowDistance}");
        return sb.ToString();
    }
}

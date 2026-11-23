using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Tatweer;
using Tatweer.RoadRules;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// QA / stabilisation pass tooling (Phase 1-7): probes, cockpit rebuild, XR UI install, route data, tests.
public static partial class WorldBuilder
{
    const string QaDir = "Artifacts/QA";

    static string QaOp(string op)
    {
        switch (op)
        {
            case "qa-probe-mirrors": return QaProbeMirrors();
            case "qa-import-tmp": return QaImportTmp();
            default:
                var extra = QaOp2(op);
                if (extra != null) return extra;
                throw new System.ArgumentException("Unknown op " + op);
        }
    }

    static void SaveSceneNow()
    {
        // automated-test runners (StartTest) live in the edit scene only for the run: never save them into the scene
        foreach (var go in EditorSceneManager.GetActiveScene().GetRootGameObjects())
            if (go.name.StartsWith("QA ") && go.GetComponents<MonoBehaviour>().Any(m => m && m.GetType().Namespace != null && m.GetType().Namespace.StartsWith("Tatweer") && m.GetType().Name.EndsWith("Test") || m && m.GetType().Name.EndsWith("Probe")))
                Object.DestroyImmediate(go);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
    }

    static List<(Vector3 p, string fin, MeshFilter mf, int tri)> CarTriangles(Transform root, Transform model)
    {
        var list = new List<(Vector3, string, MeshFilter, int)>();
        foreach (var mf in model.GetComponentsInChildren<MeshFilter>(true))
        {
            var mr = mf.GetComponent<MeshRenderer>(); var mesh = mf.sharedMesh; if (!mesh || !mr) continue;
            var m2r = root.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            var v = mesh.vertices;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                string fin = s < mr.sharedMaterials.Length && mr.sharedMaterials[s] ? mr.sharedMaterials[s].name : "?";
                var idx = mesh.GetIndices(s);
                for (int t = 0; t < idx.Length; t += 3)
                    list.Add(((m2r.MultiplyPoint3x4(v[idx[t]]) + m2r.MultiplyPoint3x4(v[idx[t + 1]]) + m2r.MultiplyPoint3x4(v[idx[t + 2]])) / 3, fin, mf, s * 1000000 + t));
            }
        }
        return list;
    }

    static string QaProbeMirrors()
    {
        var sim = (DrivingSimulator)FindDriver();
        var root = sim.transform;
        var model = root.Find(ModelName);
        var tris = CarTriangles(root, model);
        var glass = tris.Where(t => t.fin == Finishes["Mirror"].Key).Select(t => t.p).ToList();
        var sb = new StringBuilder();
        sb.AppendLine($"mirror-glass triangles: {glass.Count}");
        foreach (var side in new[] { -1, 1 })
        {
            var g = glass.Where(p => p.x * side > .6f).ToList();
            if (g.Count == 0) { sb.AppendLine($"side {side}: none"); continue; }
            var b = new Bounds(g[0], Vector3.zero); foreach (var p in g) b.Encapsulate(p);
            Vector3 n = PlaneNormal(g, out Vector3 c);
            sb.AppendLine($"side {side}: glass centre {c.ToString("F3")} normal {n.ToString("F2")} bounds {b.size.ToString("F3")}");
            foreach (var grp in tris.Where(t => (t.p - c).magnitude < .32f).GroupBy(t => t.fin))
            {
                var bb = new Bounds(grp.First().p, Vector3.zero); foreach (var t in grp) bb.Encapsulate(t.p);
                sb.AppendLine($"   {grp.Key,-32} tris {grp.Count(),5}  min {bb.min.ToString("F3")} max {bb.max.ToString("F3")}");
            }
        }
        var inner = glass.Where(p => Mathf.Abs(p.x) <= .6f).ToList();
        if (inner.Count > 0) { Vector3 n = PlaneNormal(inner, out Vector3 c); sb.AppendLine($"interior: centre {c.ToString("F3")} normal {n.ToString("F2")} n={inner.Count}"); }
        sb.AppendLine("eye (origin local) " + sim.head.parent.localPosition.ToString("F3"));
        return sb.ToString();
    }

    static string QaImportTmp()
    {
        if (AssetDatabase.IsValidFolder("Assets/TextMesh Pro")) return "TMP Essential Resources already present.";
        var pkg = Directory.GetDirectories("Library/PackageCache", "com.unity.ugui*").FirstOrDefault();
        if (pkg == null) throw new System.InvalidOperationException("ugui package not found");
        string path = Path.Combine(pkg, "Package Resources", "TMP Essential Resources.unitypackage");
        AssetDatabase.ImportPackage(path, false);
        AssetDatabase.Refresh();
        return "Imported " + path + " -> " + AssetDatabase.IsValidFolder("Assets/TextMesh Pro");
    }
}

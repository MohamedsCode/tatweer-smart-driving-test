using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// op qa-perf-car: what the driver's car costs (renderers, triangles, materials, layers), to plan merges.
public static partial class WorldBuilder
{
    static string NodePath(Transform t, Transform stop) { var s = t.name; t = t.parent; int n = 0; while (t && t != stop && n++ < 3) { s = t.name + "/" + s; t = t.parent; } return s; }

    static string QaPerfCar()
    {
        var sim = (Tatweer.DrivingSimulator)FindDriver();
        var car = sim.vehicle.transform;
        var rs = car.GetComponentsInChildren<MeshRenderer>(false).Where(r => r.enabled).ToList();
        var sb = new StringBuilder();
        int Tris(Renderer r) { var mf = r.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh) return 0; long n = 0; for (int s = 0; s < mf.sharedMesh.subMeshCount; s++) n += mf.sharedMesh.GetIndexCount(s); return (int)(n / 3); }
        foreach (var g in rs.GroupBy(r => r.gameObject.layer))
            sb.AppendLine($"layer {g.Key} ({LayerMask.LayerToName(g.Key)}): {g.Count()} renderers, {g.Sum(r => r.sharedMaterials.Length)} draws, {g.Sum(Tris):N0} tris");
        var mats = rs.SelectMany(r => r.sharedMaterials).Where(m => m).Distinct().ToList();
        sb.AppendLine($"distinct materials {mats.Count}");
        foreach (var g in rs.GroupBy(r => { var t = r.transform; while (t.parent && t.parent != car) t = t.parent; return t.name; }).OrderByDescending(g => g.Sum(Tris)).Take(12))
            sb.AppendLine($"  [{g.Key}] {g.Count()} renderers, {g.Sum(Tris):N0} tris");
        sb.AppendLine("Top renderers:");
        foreach (var r in rs.OrderByDescending(Tris).Take(40))
            sb.AppendLine($"  {Tris(r),7:N0}  L{r.gameObject.layer}  {NodePath(r.transform, car)}  ({string.Join(",", r.sharedMaterials.Where(m => m).Select(m => m.name).Take(3))})  b={r.bounds.center - car.position:F1}/{r.bounds.size:F1}");
        var sk = car.GetComponentsInChildren<SkinnedMeshRenderer>(false);
        sb.AppendLine($"skinned renderers {sk.Length}");
        return sb.ToString();
    }
}


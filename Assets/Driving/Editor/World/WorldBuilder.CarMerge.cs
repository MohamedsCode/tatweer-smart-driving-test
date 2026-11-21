using System.Collections.Generic;
using System.Linq;
using System.Text;
using Tatweer;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// op qa-car-merge (re-runnable): the driver's car model (VW Jetta GLI, ~120 static part renderers) merged into one
// renderer per material / layer / shadow setting. Nothing in the model moves relative to its root (the steering wheel
// lives under "Steering column", outside the model), so the merge is purely a draw-call reduction: same meshes, same
// materials, same layers (driver-hidden parts stay on their own layer). Source renderers are disabled, not deleted,
// and remembered on a MergedMesh component so the merge can be undone (op qa-car-unmerge).
// Merged meshes are written next to the other Jetta-derived files (Vehicle/Processed, gitignored: model licence).
public static partial class WorldBuilder
{
    const string CarMergeFolder = "Assets/Driving/Vehicle/Processed";

    static string QaCarUnmerge() { var root = JettaRoot(); if (!root) return "Jetta model not found."; return $"Unmerged: {Unmerge(root)} merged renderers removed."; }

    static Transform JettaRoot()
    {
        var sim = (DrivingSimulator)FindDriver();
        return sim && sim.vehicle ? sim.vehicle.transform.Find("VW Jetta GLI model") ?? FindDeep(sim.vehicle.transform, "VW Jetta GLI model") : null;
    }

    static Transform FindDeep(Transform t, string name)
    {
        foreach (Transform c in t) { if (c.name == name) return c; var r = FindDeep(c, name); if (r) return r; }
        return null;
    }

    static int Unmerge(Transform root)
    {
        int n = 0;
        foreach (var m in root.GetComponentsInChildren<MergedMesh>(true))
        {
            foreach (var r in m.sources) if (r) { r.enabled = true; EditorUtility.SetDirty(r); }
            Object.DestroyImmediate(m.gameObject); n++;
        }
        return n;
    }

    static string QaCarMerge()
    {
        var root = JettaRoot(); if (!root) return "Jetta model not found.";
        int undone = Unmerge(root);
        EnsureFolder(CarMergeFolder);
        foreach (var guid in AssetDatabase.FindAssets("Jetta_Merged_", new[] { CarMergeFolder })) AssetDatabase.DeleteAsset(AssetDatabase.GUIDToAssetPath(guid));

        var rs = root.GetComponentsInChildren<MeshRenderer>(false)
            .Where(r => r.enabled && r.GetComponent<MeshFilter>() && r.GetComponent<MeshFilter>().sharedMesh && !r.GetComponent<MergedMesh>())
            .ToList();
        // (material, layer, shadows, receive) -> list of (renderer, submesh)
        var groups = new Dictionary<(Material, int, ShadowCastingMode, bool), List<(MeshRenderer r, int sub)>>();
        foreach (var r in rs)
        {
            var mesh = r.GetComponent<MeshFilter>().sharedMesh; var mats = r.sharedMaterials;
            for (int s = 0; s < mesh.subMeshCount && s < mats.Length; s++)
            {
                if (!mats[s]) continue;
                var key = (mats[s], r.gameObject.layer, r.shadowCastingMode, r.receiveShadows);
                if (!groups.TryGetValue(key, out var list)) groups[key] = list = new List<(MeshRenderer, int)>();
                list.Add((r, s));
            }
        }
        var toRoot = root.worldToLocalMatrix;
        var sb = new StringBuilder();
        int made = 0, before = rs.Sum(r => r.sharedMaterials.Length), i = 0;
        foreach (var kv in groups)
        {
            var (mat, layer, shadows, receive) = kv.Key;
            var parts = kv.Value;
            var combine = parts.Select(p => new CombineInstance { mesh = p.r.GetComponent<MeshFilter>().sharedMesh, subMeshIndex = p.sub, transform = toRoot * p.r.transform.localToWorldMatrix }).ToArray();
            var mesh = new Mesh { name = "Jetta merged " + mat.name, indexFormat = IndexFormat.UInt32 };
            mesh.CombineMeshes(combine, true, true);
            mesh.RecalculateBounds();
            mesh.UploadMeshData(false);
            AssetDatabase.CreateAsset(mesh, $"{CarMergeFolder}/Jetta_Merged_{i++:00}.asset");
            var go = new GameObject("Merged " + mat.name) { layer = layer };
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat; mr.shadowCastingMode = shadows; mr.receiveShadows = receive;
            mr.lightProbeUsage = parts[0].r.lightProbeUsage; mr.reflectionProbeUsage = parts[0].r.reflectionProbeUsage;
            var mm = go.AddComponent<MergedMesh>();
            mm.sources = parts.Select(p => (Renderer)p.r).Distinct().ToArray();
            made++;
        }
        foreach (var r in rs) { r.enabled = false; EditorUtility.SetDirty(r); }
        AssetDatabase.SaveAssets();
        SaveSceneNow();
        return $"Car merge: {rs.Count} part renderers ({before} draws) -> {made} merged renderers (one per material / layer / shadow setting); previous merge undone: {undone}.";
    }
}

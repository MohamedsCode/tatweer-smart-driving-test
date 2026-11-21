using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Analytic per-frame rendering estimate along the real driving route (no headset available):
// Quest-like vertical FOV, the Mobile quality level's LOD bias and shadow distance, LOD selection,
// frustum culling, triangle / renderer / shadow-caster counts, and total mesh memory in the scene.
public static partial class WorldBuilder
{
    // Category of a renderer for the draw-call breakdown: the top-level object below the scene root, plus the
    // object's own name with digits stripped (cells, traffic cars, signals, pedestrians, ...).
    static string PerfCategory(Renderer r)
    {
        var t = r.transform; var top = t; while (top.parent) top = top.parent;
        string own = System.Text.RegularExpressions.Regex.Replace(r.name, @"(?<!LOD)[-_ ]?-?\d+", "").Trim();
        if (own.Length > 28) own = own.Substring(0, 28);
        return (top.name.Length > 22 ? top.name.Substring(0, 22) : top.name) + "/" + own;
    }

    static string PerfEstimate()
    {
        var sim = (Tatweer.DrivingSimulator)FindDriver();
        int mobile = System.Array.IndexOf(QualitySettings.names, "Mobile");
        float lodBias = 1f, shadowDist = 40f;
        if (mobile >= 0)
        {
            int cur = QualitySettings.GetQualityLevel();
            QualitySettings.SetQualityLevel(mobile, false);
            lodBias = QualitySettings.lodBias; shadowDist = QualitySettings.shadowDistance;
            QualitySettings.SetQualityLevel(cur, false);
        }
        const float vfov = 96f, aspect = .95f, far = 2200f;
        var groups = Object.FindObjectsByType<LODGroup>(FindObjectsSortMode.None);
        var inGroup = new HashSet<Renderer>();
        foreach (var lg in groups) foreach (var lod in lg.GetLODs()) foreach (var r in lod.renderers) if (r) inGroup.Add(r);
        var loose = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Where(r => r.enabled && r.gameObject.activeInHierarchy && !inGroup.Contains(r)).ToList();
        int Tris(Renderer r) { var mf = r.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh) return 0; long n = 0; for (int s = 0; s < mf.sharedMesh.subMeshCount; s++) n += mf.sharedMesh.GetIndexCount(s); return (int)(n / 3); }
        var triCache = new Dictionary<Renderer, int>();
        int T(Renderer r) { if (!triCache.TryGetValue(r, out int t)) triCache[r] = t = Tris(r); return t; }
        int Sub(Renderer r) { var mf = r.GetComponent<MeshFilter>(); return mf && mf.sharedMesh ? mf.sharedMesh.subMeshCount : 1; }

        var cpts = sim.checkpoints;
        var samples = new List<(Vector3 pos, Vector3 dir)>();
        Vector3 eyeOff = sim.head.position - sim.transform.position;
        Vector3 start = sim.transform.position;
        for (int i = 0; i < cpts.Length; i++)
        {
            Vector3 from = i == 0 ? start : cpts[i - 1], to = cpts[i];
            Vector3 d = to - from; d.y = 0;
            samples.Add((Vector3.Lerp(from, to, .5f) + Vector3.up * (eyeOff.y + .16f), d.normalized));
        }
        var go = new GameObject("perf cam"); var cam = go.AddComponent<Camera>();
        cam.fieldOfView = vfov; cam.aspect = aspect; cam.farClipPlane = far; cam.nearClipPlane = .05f;
        var sb = new StringBuilder();
        sb.AppendLine($"Quest-like estimate: vFOV {vfov}, aspect {aspect}, LOD bias {lodBias}, shadow distance {shadowDist} m (Mobile quality level).");
        sb.AppendLine("| Route sample | Visible triangles | Renderers (draw calls*) | Shadow-caster triangles |");
        sb.AppendLine("|---|---|---|---|");
        long sumT = 0; int maxT = 0, maxR = 0; string worstBreakdown = "";
        for (int si = 0; si < samples.Count; si++)
        {
            var (pos, dir) = samples[si];
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(dir, Vector3.up));
            var planes = GeometryUtility.CalculateFrustumPlanes(cam);
            int tris = 0, draws = 0, shadowTris = 0;
            var cat = new Dictionary<string, Vector2Int>();
            void Add(Renderer r)
            {
                if (!r || !r.enabled || !r.gameObject.activeInHierarchy) return;
                if (!GeometryUtility.TestPlanesAABB(planes, r.bounds)) return;
                tris += T(r); draws += Sub(r);
                string key = PerfCategory(r);
                cat.TryGetValue(key, out var c); cat[key] = new Vector2Int(c.x + Sub(r), c.y + T(r));
                if (r.shadowCastingMode != ShadowCastingMode.Off && r.bounds.SqrDistance(pos) < shadowDist * shadowDist) shadowTris += T(r);
            }
            foreach (var lg in groups)
            {
                if (!lg.enabled || !lg.gameObject.activeInHierarchy) continue;
                var lods = lg.GetLODs();
                Vector3 refPt = lg.transform.TransformPoint(lg.localReferencePoint);
                float dist = Mathf.Max(.01f, Vector3.Distance(pos, refPt));
                float rel = lg.size / (dist * 2 * Mathf.Tan(vfov * .5f * Mathf.Deg2Rad)) * lodBias;
                for (int l = 0; l < lods.Length; l++)
                    if (rel >= lods[l].screenRelativeTransitionHeight) { foreach (var r in lods[l].renderers) Add(r); break; }
            }
            foreach (var r in loose) Add(r);
            sb.AppendLine($"| {si + 1} | {tris:N0} | {draws} | {shadowTris:N0} |");
            if (draws > maxR) worstBreakdown = $"Sample {si + 1} draw calls by category: " + string.Join(", ", cat.OrderByDescending(k => k.Value.x).Take(16).Select(k => $"{k.Key} {k.Value.x} ({k.Value.y / 1000}k tris)"));
            sumT += tris; maxT = Mathf.Max(maxT, tris); maxR = Mathf.Max(maxR, draws);
        }
        Object.DestroyImmediate(go);
        long verts = 0, bytes = 0;
        var meshes = new HashSet<Mesh>();
        foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None)) if (mf.sharedMesh) meshes.Add(mf.sharedMesh);
        long cpuCopies = 0;
        foreach (var m in meshes)
        {
            long idx = 0; for (int s = 0; s < m.subMeshCount; s++) idx += m.GetIndexCount(s);
            long b = (long)m.vertexCount * m.GetVertexBufferStride(0) + idx * (m.indexFormat == IndexFormat.UInt32 ? 4 : 2);
            verts += m.vertexCount; bytes += b; if (m.isReadable) cpuCopies += b;
        }
        sb.AppendLine(worstBreakdown);
        sb.AppendLine($"\nAverage {sumT / Mathf.Max(1, samples.Count):N0} / max {maxT:N0} visible triangles; max {maxR} renderers. *Draw calls before SRP-batcher/multiview savings; per-eye multiview renders geometry once.");
        sb.AppendLine($"Scene mesh data: {meshes.Count} meshes, {verts:N0} vertices, ~{bytes / (1024f * 1024f):0} MB GPU vertex+index buffers; ~{cpuCopies / (1024f * 1024f):0} MB also kept CPU-readable in a player build.");
        sb.AppendLine("Planning guide for Quest 2 at 72 Hz (not a measurement): roughly 0.75-1.0 M triangles and 150-300 draw calls per frame.");
        Directory.CreateDirectory("Artifacts/Visual");
        File.WriteAllText("Artifacts/Visual/perf-estimate.md", sb.ToString());
        return sb.ToString();
    }
}

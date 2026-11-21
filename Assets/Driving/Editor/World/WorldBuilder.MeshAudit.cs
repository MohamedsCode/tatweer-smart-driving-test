using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

// op qa-mesh-audit: where the city's triangles / vertices go and how much is provably wasted.
//  per mesh kind (S solid, F foliage solid, K cards, A architecture kit) and LOD:
//   tris, verts, verts after an exact weld (same position / normal / colour / uv), degenerate triangles,
//   triangles in exactly coincident opposite-facing pairs (zero-thickness internal faces between stacked modules),
//   triangles buried inside another solid's volume (inside a building collider box, 3 cm inset)
public static partial class WorldBuilder
{
    static string QaMeshAudit()
    {
        var sb = new StringBuilder();
        var root = GameObject.Find(RootName); if (!root) return "World root missing.";
        // building volumes (box colliders created by the city build)
        var boxes = root.GetComponentsInChildren<BoxCollider>(true).Select(b => (b.transform.localToWorldMatrix * Matrix4x4.Translate(b.center), b.size)).ToList();
        var stats = new Dictionary<string, long[]>();   // tris, verts, welded, degenerate, coincident, buried
        int sampled = 0;
        foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
        {
            var m = mf.sharedMesh; if (!m) continue;
            var n = mf.name;   // e.g. "Architecture kit LOD0", "Architecture LOD1" ...
            string key = n.Contains("kit") ? "A" : n.Contains("Leaf") ? "K" : n.Contains("Planting") ? "F" : n.Contains("Architecture") ? "S" : "other";
            key += n.Contains("LOD0") ? "0" : n.Contains("LOD1") ? "1" : n.Contains("LOD2") ? "2" : "";
            if (!stats.TryGetValue(key, out var s)) stats[key] = s = new long[6];
            var v = m.vertices; var t = m.triangles; var nr = m.normals; var c = m.colors32; var uv = m.uv;
            s[0] += t.Length / 3; s[1] += v.Length;
            var weld = new HashSet<(int, int, int, int, int, int, int, int, int)>();
            for (int i = 0; i < v.Length; i++)
            {
                var p = v[i]; var q = nr.Length > i ? nr[i] : Vector3.zero; var cc = c.Length > i ? c[i] : new Color32();
                var u = uv.Length > i ? uv[i] : Vector2.zero;
                weld.Add((Mathf.RoundToInt(p.x * 1000), Mathf.RoundToInt(p.y * 1000), Mathf.RoundToInt(p.z * 1000), Mathf.RoundToInt(q.x * 100), Mathf.RoundToInt(q.y * 100), Mathf.RoundToInt(q.z * 100), cc.r << 16 | cc.g << 8 | cc.b, cc.a, Mathf.RoundToInt(u.x * 4096) * 8192 + Mathf.RoundToInt(u.y * 4096)));
            }
            s[2] += weld.Count;
            // coincident opposite pairs: same three positions (any order), opposite winding
            var tri = new Dictionary<(long, long, long), int>();
            long P(Vector3 p) => ((long)Mathf.RoundToInt(p.x * 200) * 73856093L) ^ ((long)Mathf.RoundToInt(p.y * 200) * 19349663L) ^ ((long)Mathf.RoundToInt(p.z * 200) * 83492791L);
            var l2w = mf.transform.localToWorldMatrix;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 a = v[t[i]], b = v[t[i + 1]], d = v[t[i + 2]];
                if (Vector3.Cross(b - a, d - a).sqrMagnitude < 1e-12f) { s[3]++; continue; }
                var ks = new[] { P(a), P(b), P(d) }; System.Array.Sort(ks);
                var k = (ks[0], ks[1], ks[2]);
                tri.TryGetValue(k, out int cnt); tri[k] = cnt + 1;
            }
            foreach (var kv in tri) if (kv.Value >= 2) s[4] += kv.Value;
            // buried: centroid strictly inside a building box (only sample LOD0 kit / solid meshes, it is slow)
            if (key == "A0" || key == "S0")
            {
                sampled++;
                for (int i = 0; i < t.Length; i += 3)
                {
                    Vector3 w = l2w.MultiplyPoint3x4((v[t[i]] + v[t[i + 1]] + v[t[i + 2]]) / 3f);
                    foreach (var (bm, size) in boxes)
                    {
                        Vector3 l = bm.inverse.MultiplyPoint3x4(w);
                        if (Mathf.Abs(l.x) < size.x / 2 - .03f && Mathf.Abs(l.y) < size.y / 2 - .03f && Mathf.Abs(l.z) < size.z / 2 - .03f) { s[5]++; break; }
                    }
                }
            }
        }
        sb.AppendLine("kind | tris | verts | verts after exact weld | degenerate | coincident-pair tris | buried in a building volume");
        foreach (var kv in stats.OrderBy(k => k.Key))
        {
            var s = kv.Value;
            sb.AppendLine($"{kv.Key,-6} | {s[0],10:N0} | {s[1],10:N0} | {s[2],10:N0} ({100f * s[2] / Mathf.Max(1, s[1]):0}%) | {s[3],7:N0} | {s[4],8:N0} | {s[5],8:N0}");
        }
        sb.AppendLine($"building boxes {boxes.Count}");
        // kit modules (source meshes)
        LoadKit();
        sb.AppendLine("Kit modules (source, LOD0): " + string.Join(", ", kit.Where(k => k.Key.EndsWith("LOD0")).OrderByDescending(k => k.Value.T.Length).Take(12).Select(k => $"{k.Key.Replace("AD_", "").Replace("_LOD0", "")} {k.Value.T.Length / 3}")));
        System.IO.File.WriteAllText("Artifacts/Visual/mesh-audit.txt", sb.ToString());
        return sb.ToString();
    }
}

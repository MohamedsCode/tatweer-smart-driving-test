using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DesertDrive.RoadRules;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// Roadside refinement that never changes the road layout, lane geometry, markings positions,
// stop lines, crossings or navigation: flush lane paint, modern streetlights at the existing lamp
// positions, real curb faces, sidewalk edges, median curbs and rounded junction corners.
public static partial class WorldBuilder
{
    const string StreetsRootName = "STREETSCAPE / refinements";
    const string StreetsFolder = Folder + "/Streetscape";

    // Mesh builder with UVs for textured URP materials (pavers, curb stripes, asphalt).
    class UvMesh
    {
        public readonly List<Vector3> V = new List<Vector3>();
        public readonly List<Vector2> U = new List<Vector2>();
        public readonly List<int> T = new List<int>();
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud, Vector3 facing)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), facing) < 0) { var t = b; b = d; d = t; var tu = ub; ub = ud; ud = tu; }
            int s = V.Count;
            V.Add(a); V.Add(b); V.Add(c); V.Add(d); U.Add(ua); U.Add(ub); U.Add(uc); U.Add(ud);
            T.Add(s); T.Add(s + 1); T.Add(s + 2); T.Add(s); T.Add(s + 2); T.Add(s + 3);
        }
        public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 facing, float uvScale)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), facing) < 0) { var t = b; b = c; c = t; }
            int s = V.Count;
            V.Add(a); V.Add(b); V.Add(c);
            U.Add(new Vector2(a.x, a.z) / uvScale); U.Add(new Vector2(b.x, b.z) / uvScale); U.Add(new Vector2(c.x, c.z) / uvScale);
            T.Add(s); T.Add(s + 1); T.Add(s + 2);
        }
        public Mesh Build(string name)
        {
            var m = new Mesh { name = name, indexFormat = V.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.SetVertices(V); m.SetUVs(0, U); m.SetTriangles(T, 0); m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }
    }

    static string Streets()
    {
        var log = new StringBuilder();
        var city = GameObject.Find(CityRootName);
        ReadRoads();
        EnsureFolder(Folder);
        if (AssetDatabase.IsValidFolder(StreetsFolder)) AssetDatabase.DeleteAsset(StreetsFolder);
        EnsureFolder(StreetsFolder);
        var old = GameObject.Find(StreetsRootName); if (old) Object.DestroyImmediate(old);
        var root = new GameObject(StreetsRootName).transform;

        // ---------------------------------------------------------------- 1+2. flush lane paint, remove box lamps
        int flattened = 0, lampTris = 0;
        foreach (var mf in city.GetComponentsInChildren<MeshFilter>(true).Where(f => f.name.StartsWith("Road detail combined")))
        {
            var mesh = mf.sharedMesh; if (!mesh) continue;
            bool paint = mf.name.Contains("LaneWhite") || mf.name.Contains("Champagne");
            bool lampMat = mf.name.Contains("BrushedMetal") || mf.name.Contains("Champagne");
            var v = mesh.vertices; bool changed = false;
            if (paint)
                for (int i = 0; i < v.Length; i++)
                    if (v[i].y < .2f && v[i].y != .066f) { v[i].y = .066f; flattened++; changed = true; }
            var t = mesh.triangles;
            List<int> keep = null;
            if (lampMat)
            {
                keep = new List<int>(t.Length);
                for (int i = 0; i < t.Length; i += 3)
                {
                    Vector3 c = (v[t[i]] + v[t[i + 1]] + v[t[i + 2]]) / 3;
                    bool lamp = c.y > .3f && c.y < 9.6f && lamps.Any(l => (new Vector2(c.x - l.x, c.z - l.z)).sqrMagnitude < 1.9f * 1.9f);
                    if (lamp) lampTris++; else { keep.Add(t[i]); keep.Add(t[i + 1]); keep.Add(t[i + 2]); }
                }
            }
            if (changed) mesh.vertices = v;
            if (keep != null && keep.Count != t.Length) { mesh.triangles = keep.ToArray(); changed = true; }
            if (changed) { mesh.RecalculateNormals(); mesh.RecalculateBounds(); EditorUtility.SetDirty(mesh); }
        }
        log.AppendLine($"Lane paint flattened to flush markings ({flattened} vertices); removed {lampTris} triangles of box-shaped lamps.");

        var furniture = CityMaterial("WB_RoadFurniture", null, 0, 1, 0, CullMode.Back);

        // ---------------------------------------------------------------- 2. modern streetlights at the existing positions
        var lampTiles = new Dictionary<string, MB>();
        int lampsBuilt = 0;
        foreach (var road in roads)
            for (int i = 7; i < road.P.Count - 7; i += 9)
            {
                Vector3 dir = (road.P[i + 1] - road.P[i - 1]).normalized, side = Vector3.Cross(Vector3.up, dir);
                foreach (float sg in new[] { 1f, -1f })
                {
                    Vector3 p = road.P[i] + side * sg * (road.HW + 2);
                    string key = Mathf.FloorToInt(p.x / 160) + "_" + Mathf.FloorToInt(p.z / 160);
                    if (!lampTiles.TryGetValue(key, out var mb)) lampTiles[key] = mb = new MB();
                    StreetLight(mb, p, -side * sg, road.HW >= 10 ? 10f : 9f);
                    lampsBuilt++;
                }
            }
        var lampRoot = new GameObject("Streetlights").transform; lampRoot.SetParent(root, false);
        foreach (var kv in lampTiles)
        {
            var go = new GameObject("Streetlights " + kv.Key); go.transform.SetParent(lampRoot, false);
            var mesh = new Mesh { name = "Streetlights " + kv.Key, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(kv.Value.V); mesh.SetNormals(kv.Value.N); mesh.SetColors(kv.Value.C); mesh.SetTriangles(kv.Value.T, 0); mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, $"{StreetsFolder}/Lights_{kv.Key}.asset");
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = furniture; mr.shadowCastingMode = ShadowCastingMode.On;
            var lod = go.AddComponent<LODGroup>(); lod.SetLODs(new[] { new LOD(Rel(160, 900), new Renderer[] { mr }) }); lod.RecalculateBounds(); lod.size = 160;
            go.isStatic = true;
        }
        log.AppendLine($"Streetlights: {lampsBuilt} modern tapered poles with curved arms and slim luminaires (same positions as before).");

        // ---------------------------------------------------------------- 3. curb faces, sidewalk edges, median curbs
        var curb = new UvMesh(); var pave = new UvMesh(); var asphaltFill = new UvMesh();
        foreach (var road in roads)
        {
            int n = road.P.Count;
            for (int i = 5; i < n - 6; i++)
            {
                Vector3 a = road.P[i], b = road.P[i + 1];
                Vector3 ta = (road.P[Mathf.Min(i + 1, n - 1)] - road.P[Mathf.Max(i - 1, 0)]).normalized, tb = (road.P[Mathf.Min(i + 2, n - 1)] - road.P[i]).normalized;
                Vector3 ra = Vector3.Cross(Vector3.up, ta), rb = Vector3.Cross(Vector3.up, tb);
                float va = road.Acc[i] / 3, vb = road.Acc[i + 1] / 3;
                foreach (float sg in new[] { -1f, 1f })
                {
                    Vector3 ea = a + ra * sg * road.HW, eb = b + rb * sg * road.HW;
                    Vector3 toRoad = -(ra + rb).normalized * sg;
                    // Curb face (road side) with a rounded nose up to the curb top.
                    curb.Quad(Y(ea, .04f), Y(ea, .19f), Y(eb, .19f), Y(eb, .04f), new Vector2(0, va), new Vector2(.5f, va), new Vector2(.5f, vb), new Vector2(0, vb), toRoad);
                    curb.Quad(Y(ea, .19f), Y(ea - toRoad * .05f, .23f), Y(eb - toRoad * .05f, .23f), Y(eb, .19f), new Vector2(.5f, va), new Vector2(1, va), new Vector2(1, vb), new Vector2(.5f, vb), (toRoad + Vector3.up).normalized);
                    // Sidewalk outer edge face (towards the plots).
                    Vector3 oa = a + ra * sg * (road.HW + 4), ob = b + rb * sg * (road.HW + 4);
                    pave.Quad(Y(oa, -.05f), Y(oa, .18f), Y(ob, .18f), Y(ob, -.05f), new Vector2(0, va), new Vector2(.08f, va), new Vector2(.08f, vb), new Vector2(0, vb), -toRoad);
                }
            }
            if (!road.Median) continue;
            for (int i = 7; i < n - 8; i++)
            {
                Vector3 a = road.P[i], b = road.P[i + 1];
                Vector3 r = Vector3.Cross(Vector3.up, (b - a).normalized);
                float va = road.Acc[i] / 3, vb = road.Acc[i + 1] / 3;
                foreach (float sg in new[] { -1f, 1f })
                    curb.Quad(Y(a + r * sg, .04f), Y(a + r * sg, .23f), Y(b + r * sg, .23f), Y(b + r * sg, .04f), new Vector2(0, va), new Vector2(1, va), new Vector2(1, vb), new Vector2(0, vb), r * sg);
            }
            // Median noses (rounded-ish end caps facing the junction).
            foreach (int end in new[] { 7, n - 8 })
            {
                Vector3 c = road.P[end], t = (road.P[Mathf.Min(end + 1, n - 1)] - road.P[Mathf.Max(end - 1, 0)]).normalized;
                Vector3 face = end == 7 ? -t : t, r = Vector3.Cross(Vector3.up, t);
                curb.Quad(Y(c - r, .04f), Y(c - r, .23f), Y(c + r, .23f), Y(c + r, .04f), new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, .7f), new Vector2(0, .7f), face);
            }
        }

        // ---------------------------------------------------------------- 4. rounded junction corners (curb returns)
        var data = AssetDatabase.LoadAssetAtPath<RoadNetworkData>(RulesFolder + "/RoadNetwork.asset");
        int fillets = 0;
        var nodeArms = new List<(Vector3 node, List<(Road road, bool atStart, Vector3 u)> arms)>();
        foreach (var nPos in nodes)
        {
            var arms = new List<(Road, bool, Vector3)>();
            foreach (var road in roads)
            {
                int k = Mathf.Min(3, road.P.Count - 1);
                if (Vector3.Distance(road.P[0], nPos) < 2) arms.Add((road, true, (road.P[k] - road.P[0]).normalized));
                if (Vector3.Distance(road.P[road.P.Count - 1], nPos) < 2) arms.Add((road, false, (road.P[road.P.Count - 1 - k] - road.P[road.P.Count - 1]).normalized));
            }
            nodeArms.Add((nPos, arms));
        }
        foreach (var (node, arms) in nodeArms)
        {
            if (arms.Count < 2) continue;
            var sorted = arms.OrderBy(a => Mathf.Atan2(a.u.z, a.u.x)).ToList();
            for (int i = 0; i < sorted.Count; i++)
            {
                var A = sorted[i]; var B = sorted[(i + 1) % sorted.Count];
                float angA = Mathf.Atan2(A.u.z, A.u.x), angB = Mathf.Atan2(B.u.z, B.u.x);
                float theta = Mathf.Repeat(angB - angA, Mathf.PI * 2);
                if (theta < 20 * Mathf.Deg2Rad || theta > 150 * Mathf.Deg2Rad) continue;
                bool crosswalk = data != null && data.crossings.Any(c => c.node >= 0 && Vector3.Distance(data.nodes[c.node].position, node) < 2 && (SegmentMatches(data, c.segment, A.road) || SegmentMatches(data, c.segment, B.road)));
                float R = crosswalk ? 2.0f : 7.0f;
                Vector3 vA = Vector3.Cross(Vector3.up, A.u), vB = Vector3.Cross(Vector3.up, B.u);
                float sA = Mathf.Sign(Vector3.Dot(vA, B.u)), sB = Mathf.Sign(Vector3.Dot(vB, A.u));
                Vector3 oA = node + vA * sA * A.road.HW, oB = node + vB * sB * B.road.HW;
                if (!LineIntersect(oA, A.u, oB, B.u, out Vector3 X)) continue;
                if (Vector3.Distance(X, node) > 30) continue;
                float tD = R / Mathf.Tan(theta / 2);
                Vector3 TA = X + A.u * tD, TB = X + B.u * tD;
                Vector3 bis = (A.u + B.u).normalized;
                Vector3 C = X + bis * (R / Mathf.Sin(theta / 2));
                float a0 = Mathf.Atan2(TA.z - C.z, TA.x - C.x), a1 = Mathf.Atan2(TB.z - C.z, TB.x - C.x);
                float da = Mathf.DeltaAngle(a0 * Mathf.Rad2Deg, a1 * Mathf.Rad2Deg) * Mathf.Deg2Rad;
                int segs = 8;
                var arc = new List<Vector3>();
                for (int k = 0; k <= segs; k++) { float a = a0 + da * k / segs; arc.Add(C + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * R); }
                // Asphalt infill between the sharp corner and the curb return.
                for (int k = 0; k < segs; k++) asphaltFill.Tri(Y(X, .039f), Y(arc[k], .039f), Y(arc[k + 1], .039f), Vector3.up, 3);
                // Footway on the corner (ring inside the return) and curb faces along the arc.
                float inner = Mathf.Max(.3f, R - 4.2f);
                for (int k = 0; k < segs; k++)
                {
                    Vector3 p0 = arc[k], p1 = arc[k + 1];
                    Vector3 q0 = C + (p0 - C).normalized * inner, q1 = C + (p1 - C).normalized * inner;
                    pave.Quad(Y(p0, .182f), Y(q0, .182f), Y(q1, .182f), Y(p1, .182f), new Vector2(p0.x, p0.z) / 1.5f, new Vector2(q0.x, q0.z) / 1.5f, new Vector2(q1.x, q1.z) / 1.5f, new Vector2(p1.x, p1.z) / 1.5f, Vector3.up);
                    Vector3 outN = ((p0 + p1) * .5f - C).normalized;
                    curb.Quad(Y(p0, .039f), Y(p0, .2f), Y(p1, .2f), Y(p1, .039f), new Vector2(0, k * .4f), new Vector2(.5f, k * .4f), new Vector2(.5f, (k + 1) * .4f), new Vector2(0, (k + 1) * .4f), outN);
                }
                // Extension footways along both arms from the tangent points to where the original footway begins.
                foreach (var (arm, side, T0) in new[] { (A, sA, TA), (B, sB, TB) })
                {
                    float dStart = Vector3.Dot(T0 - node, arm.u);
                    float footStart = arm.atStart ? arm.road.Acc[Mathf.Min(5, arm.road.Acc.Count - 1)] : arm.road.Len - arm.road.Acc[Mathf.Max(0, arm.road.Acc.Count - 6)];
                    if (footStart <= dStart + .3f) continue;
                    Vector3 v = Vector3.Cross(Vector3.up, arm.u) * side;
                    Vector3 p0 = node + arm.u * dStart + v * arm.road.HW, p1 = node + arm.u * (footStart + .4f) + v * arm.road.HW;
                    Vector3 o0 = p0 + v * 4.2f, o1 = p1 + v * 4.2f;
                    pave.Quad(Y(p0, .181f), Y(o0, .181f), Y(o1, .181f), Y(p1, .181f), new Vector2(p0.x, p0.z) / 1.5f, new Vector2(o0.x, o0.z) / 1.5f, new Vector2(o1.x, o1.z) / 1.5f, new Vector2(p1.x, p1.z) / 1.5f, Vector3.up);
                    curb.Quad(Y(p0, .039f), Y(p0, .2f), Y(p1, .2f), Y(p1, .039f), new Vector2(0, 0), new Vector2(.5f, 0), new Vector2(.5f, (footStart - dStart) / 3), new Vector2(0, (footStart - dStart) / 3), -v);
                }
                fillets++;
            }
        }
        log.AppendLine($"Rounded junction corners: {fillets} curb returns (2 m where a crossing meets the corner, 7 m elsewhere).");

        // ---------------------------------------------------------------- 4b. legacy direction signs: green panel, white border, two posts
        var signMB = new MB();
        foreach (var t in city.transform.Cast<Transform>().Where(t => t.name.StartsWith("Wayfinding /")))
        {
            var r = t.GetComponent<MeshRenderer>();
            if (r)
            {
                var m = r.sharedMaterial;
                m.SetColor("_BaseColor", new Color(.02f, .30f, .17f)); m.SetFloat("_Smoothness", .35f);
                EditorUtility.SetDirty(m);
            }
            // Legacy lettering was ~2x wider than the 6 m panel; fit it inside the border.
            foreach (var tm in t.GetComponentsInChildren<TextMesh>(true)) { tm.characterSize = .12f; EditorUtility.SetDirty(tm); }
            Vector3 size = t.lossyScale, c = t.position;
            Vector3 right = t.right, fwd = t.forward;
            float bottom = c.y - size.y / 2;
            foreach (float sx in new[] { -.35f, .35f })
            {
                Vector3 post = c + right * sx * size.x + fwd * (size.z * .5f + .08f);
                signMB.Cyl(new Vector3(post.x, .0f, post.z), bottom + .2f, .1f, .09f, 10, new Color(.62f, .63f, .64f), .45f, true);
            }
            // White border frame on the readable face.
            Vector3 face = c - fwd * (size.z * .5f + .012f);
            var rot = Quaternion.LookRotation(fwd, Vector3.up);
            float w = size.x / 2, h = size.y / 2, bw = .07f;
            foreach (var (cx, cy, sw, sh) in new[] { (0f, h - bw / 2, w * 2, bw), (0f, -h + bw / 2, w * 2, bw), (-w + bw / 2, 0f, bw, h * 2), (w - bw / 2, 0f, bw, h * 2) })
                signMB.BoxR(face + rot * new Vector3(cx, cy, 0), new Vector3(sw, sh, .01f), rot, new Color(.95f, .95f, .93f), .3f, 1);
        }
        if (signMB.V.Count > 0)
        {
            var mesh = new Mesh { name = "Direction sign posts" };
            mesh.SetVertices(signMB.V); mesh.SetNormals(signMB.N); mesh.SetColors(signMB.C); mesh.SetTriangles(signMB.T, 0); mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, $"{StreetsFolder}/DirectionSignPosts.asset");
            var go = new GameObject("Direction sign posts"); go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<MeshRenderer>().sharedMaterial = furniture;
            go.isStatic = true;
        }

        // ---------------------------------------------------------------- 5. combine road ribbon visuals per tile and material
        int combinedRibbons = 0, ribbonTiles = 0;
        string[] ribbonNames = { "Stone promenade", "Raised curb", "Median edge", "Planted median" };
        var ribbons = city.GetComponentsInChildren<MeshRenderer>(true).Where(r => ribbonNames.Contains(r.name) || r.name.StartsWith("Asphalt /")).ToList();
        var ribbonRoot = new GameObject("Road surface tiles").transform; ribbonRoot.SetParent(root, false);
        foreach (var grp in ribbons.GroupBy(r => { var mf = r.GetComponent<MeshFilter>(); Vector3 c = mf.sharedMesh.bounds.center; c = r.transform.TransformPoint(c); return Mathf.FloorToInt(c.x / 160) + "_" + Mathf.FloorToInt(c.z / 160) + "_" + r.sharedMaterial.name; }))
        {
            var list = grp.ToList();
            var mesh = new Mesh { name = "Road surface " + grp.Key, indexFormat = IndexFormat.UInt32 };
            mesh.CombineMeshes(list.Select(r => new CombineInstance { mesh = r.GetComponent<MeshFilter>().sharedMesh, transform = r.transform.localToWorldMatrix }).ToArray(), true, true);
            AssetDatabase.CreateAsset(mesh, $"{StreetsFolder}/RoadSurface_{grp.Key.Replace(' ', '_')}.asset");
            MarkNonReadable(mesh);
            var go = new GameObject("Road surface " + grp.Key); go.transform.SetParent(ribbonRoot, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = list[0].sharedMaterial; mr.shadowCastingMode = ShadowCastingMode.Off;
            go.isStatic = true;
            foreach (var r in list) r.enabled = false;
            combinedRibbons += list.Count; ribbonTiles++;
        }
        log.AppendLine($"Road ribbons: {combinedRibbons} renderers combined into {ribbonTiles} tiles (colliders unchanged).");

        void Save(UvMesh m, string name, Material mat, ShadowCastingMode sh)
        {
            if (m.V.Count == 0 || !mat) return;
            var mesh = m.Build(name);
            AssetDatabase.CreateAsset(mesh, $"{StreetsFolder}/{name.Replace(' ', '_')}.asset");
            var go = new GameObject(name); go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.shadowCastingMode = sh;
            go.isStatic = true;
        }
        Save(curb, "Curb faces and returns", AssetDatabase.LoadAssetAtPath<Material>(Folder + "/WB_CurbBlackWhite.mat"), ShadowCastingMode.Off);
        Save(pave, "Footway edges and corners", AssetDatabase.LoadAssetAtPath<Material>(Folder + "/WB_SidewalkPavers.mat"), ShadowCastingMode.Off);
        Save(asphaltFill, "Junction corner asphalt", AssetDatabase.LoadAssetAtPath<Material>("Assets/Driving/Art/BoulevardAsphalt.mat"), ShadowCastingMode.Off);

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
        return log.ToString();
    }

    static Vector3 Y(Vector3 p, float y) => new Vector3(p.x, y, p.z);

    static bool SegmentMatches(RoadNetworkData data, int seg, Road road) => data.segments[seg].name == road.Name.Replace("Asphalt / ", "Road ");

    static bool LineIntersect(Vector3 p, Vector3 r, Vector3 q, Vector3 s, out Vector3 x)
    {
        float cross = r.x * s.z - r.z * s.x;
        x = Vector3.zero;
        if (Mathf.Abs(cross) < 1e-4f) return false;
        Vector3 qp = q - p;
        float t = (qp.x * s.z - qp.z * s.x) / cross;
        x = p + r * t; x.y = 0;
        return true;
    }

    // Modern Abu Dhabi street light: concrete base, tapered silver pole, curved outreach arm, slim LED luminaire.
    static void StreetLight(MB b, Vector3 basePos, Vector3 toRoad, float height)
    {
        toRoad.y = 0; toRoad.Normalize();
        Color pole = new Color(.74f, .75f, .76f), dark = new Color(.2f, .21f, .22f), concrete = new Color(.72f, .70f, .66f);
        b.M = Matrix4x4.identity;
        Vector3 p = new Vector3(basePos.x, .18f, basePos.z);
        b.Cyl(p, .45f, .26f, .22f, 8, concrete, .05f, true, false);
        b.Cyl(p + Vector3.up * .45f, .25f, .16f, .13f, 10, dark, .3f, false);
        b.Cyl(p + Vector3.up * .7f, height - 1.6f, .12f, .075f, 10, pole, .45f, false);
        // Curved arm: quarter circle from vertical to horizontal, then a short straight reach.
        Vector3 top = p + Vector3.up * (height - .9f);
        float R = 1.1f; int segs = 6;
        Vector3 prev = top;
        for (int i = 1; i <= segs; i++)
        {
            float a = i * Mathf.PI * .5f / segs;
            Vector3 pt = top + toRoad * (R - Mathf.Cos(a) * R) + Vector3.up * Mathf.Sin(a) * R;
            Tube(b, prev, pt, .065f, pole);
            prev = pt;
        }
        Vector3 end = prev + toRoad * 1.3f;
        Tube(b, prev, end, .06f, pole);
        // Luminaire: slim tapered head with a bright lens on its underside.
        Vector3 head = end + toRoad * .35f;
        var rot = Quaternion.LookRotation(toRoad, Vector3.up);
        b.BoxR(head + Vector3.up * .02f, new Vector3(.32f, .1f, .9f), rot, dark, .4f, 63);
        b.BoxR(head - Vector3.up * .035f, new Vector3(.26f, .02f, .78f), rot, new Color(1f, .97f, .88f), .9f, 32);
    }

    static void Tube(MB b, Vector3 a, Vector3 c, float r, Color col)
    {
        var saved = b.M;
        Vector3 d = c - a;
        b.M = saved * Matrix4x4.TRS(a, Quaternion.FromToRotation(Vector3.up, d.normalized), Vector3.one);
        b.Cyl(Vector3.zero, d.magnitude, r, r, 8, col, .45f, false);
        b.M = saved;
    }
}

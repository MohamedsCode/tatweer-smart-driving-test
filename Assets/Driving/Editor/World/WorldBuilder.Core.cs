using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// Deterministic, editor-only Abu Dhabi world dressing.
// Everything is generated into combined, vertex-coloured meshes per spatial cell with LODs,
// so the result is cheap on Quest 2 while every building is individually designed.
// Roads, the vehicle, checkpoints, signals and gameplay scripts are never modified.
public static partial class WorldBuilder
{
    const string Folder = "Assets/Driving/World";
    const string MeshFolder = Folder + "/Meshes";
    const string RoadDetailFolder = Folder + "/RoadDetail";
    const string RootName = "ABU DHABI / world dressing";
    const string CityRootName = "ABU DHABI / curated city";
    const string ReviewDir = "Artifacts/WorldBuild";

    public static string Run(string op)
    {
        switch (op)
        {
            case "build": return Build();
            case "capture": return Capture();
            case "validate": return Validate();
            default: return VehicleOp(op);
        }
    }

    [MenuItem("TATWEER/World/Build Abu Dhabi World Dressing")]
    static void MenuBuild() => Debug.Log(Build());

    [MenuItem("TATWEER/World/Capture Review Views")]
    static void MenuCapture() => Debug.Log(Capture());

    // ------------------------------------------------------------------ random
    public class Rng
    {
        readonly System.Random r;
        public Rng(int seed) { r = new System.Random(seed); }
        public float V => (float)r.NextDouble();
        public float Range(float a, float b) => a + (b - a) * (float)r.NextDouble();
        public int Int(int a, int bExclusive) => r.Next(a, bExclusive);
        public bool Chance(float p) => r.NextDouble() < p;
        public T Pick<T>(T[] a) => a[r.Next(a.Length)];
        public float Sign => r.NextDouble() < .5 ? -1f : 1f;
    }

    static int Hash(float x, float z, int salt)
    {
        unchecked
        {
            int h = (int)Mathf.Round(x * 7.3f) * 73856093 ^ (int)Mathf.Round(z * 7.9f) * 19349663 ^ (salt + 17) * 83492791;
            h ^= h >> 13; h *= 1274126177;
            return h & 0x7fffffff;
        }
    }

    // ------------------------------------------------------------------ mesh builder
    public class MB
    {
        public readonly List<Vector3> V = new List<Vector3>();
        public readonly List<Vector3> N = new List<Vector3>();
        public readonly List<Color32> C = new List<Color32>();
        public readonly List<int> T = new List<int>();
        public List<Vector2> UV;   // only for card builders (alpha-tested leaf cards)
        public Matrix4x4 M = Matrix4x4.identity;

        // Leaf card: quad with UVs; the normal is supplied (spherical around the canopy) for soft volume shading.
        public void Card(Vector3 c, Vector3 right, Vector3 up, Vector3 normal, Color col)
        {
            var k = Col(col, .6f);                                            // alpha = wind weight (cards: leaf flutter)
            int s = V.Count;
            Vert(c - right - up, normal, k); Vert(c - right + up, normal, k); Vert(c + right + up, normal, k); Vert(c + right - up, normal, k);
            Rect r = DefaultCardRegion;                                       // the shared foliage atlas: generic leaf cluster
            UV[s] = new Vector2(r.xMin, r.yMin); UV[s + 1] = new Vector2(r.xMin, r.yMax); UV[s + 2] = new Vector2(r.xMax, r.yMax); UV[s + 3] = new Vector2(r.xMax, r.yMin);
            T.Add(s); T.Add(s + 1); T.Add(s + 2); T.Add(s); T.Add(s + 2); T.Add(s + 3);
        }

        // Card mapped to one region of the foliage atlas (v = 0 at the card's bottom edge).
        // wBottom / wTop: wind weight (vertex alpha) at the card's bottom and top edges.
        public void CardUV(Vector3 c, Vector3 right, Vector3 up, Vector3 normal, Color col, Rect r, float wBottom = .35f, float wTop = .9f)
        {
            var kb = Col(col, wBottom); var kt = Col(col, wTop);
            int s = V.Count;
            Vert(c - right - up, normal, kb); Vert(c - right + up, normal, kt); Vert(c + right + up, normal, kt); Vert(c + right - up, normal, kb);
            UV[s] = new Vector2(r.xMin, r.yMin); UV[s + 1] = new Vector2(r.xMin, r.yMax); UV[s + 2] = new Vector2(r.xMax, r.yMax); UV[s + 3] = new Vector2(r.xMax, r.yMin);
            T.Add(s); T.Add(s + 1); T.Add(s + 2); T.Add(s); T.Add(s + 2); T.Add(s + 3);
        }

        public int VertUV(Vector3 p, Vector3 n, Color32 c, Vector2 uv) { int i = Vert(p, n, c); UV[i] = uv; return i; }

        public static Color32 Col(Color c, float gloss)
        {
            Color l = c.linear;
            return new Color32((byte)(Mathf.Clamp01(l.r) * 255f + .5f), (byte)(Mathf.Clamp01(l.g) * 255f + .5f),
                (byte)(Mathf.Clamp01(l.b) * 255f + .5f), (byte)(Mathf.Clamp01(gloss) * 255f + .5f));
        }

        public int Vert(Vector3 p, Vector3 n, Color32 c)
        {
            V.Add(M.MultiplyPoint3x4(p));
            N.Add(M.MultiplyVector(n).normalized);
            C.Add(c);
            if (UV != null) UV.Add(Vector2.zero);
            return V.Count - 1;
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col, float gloss = 0)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-12f) n = Vector3.Cross(c - a, d - a);
            if (n.sqrMagnitude < 1e-12f) return;
            n.Normalize();
            var k = Col(col, gloss);
            int s = Vert(a, n, k); Vert(b, n, k); Vert(c, n, k); Vert(d, n, k);
            T.Add(s); T.Add(s + 1); T.Add(s + 2); T.Add(s); T.Add(s + 2); T.Add(s + 3);
        }

        public void Quad2(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col, float gloss = 0)
        {
            Quad(a, b, c, d, col, gloss);
            Quad(d, c, b, a, col, gloss);
        }

        public void Tri(Vector3 a, Vector3 b, Vector3 c, Color col, float gloss = 0)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-12f) return;
            n.Normalize();
            var k = Col(col, gloss);
            int s = Vert(a, n, k); Vert(b, n, k); Vert(c, n, k);
            T.Add(s); T.Add(s + 1); T.Add(s + 2);
        }

        // Front-facing rectangle in a facade frame (outward = -Z).
        public void Rect(float x0, float y0, float x1, float y1, float z, Color col, float gloss = 0)
        {
            Quad(new Vector3(x0, y0, z), new Vector3(x0, y1, z), new Vector3(x1, y1, z), new Vector3(x1, y0, z), col, gloss);
        }

        static readonly int[][] Faces = { new[] { 0, 3, 2, 1 }, new[] { 4, 5, 6, 7 }, new[] { 0, 4, 7, 3 }, new[] { 1, 2, 6, 5 }, new[] { 3, 7, 6, 2 }, new[] { 0, 1, 5, 4 } };
        readonly Vector3[] corners = new Vector3[8];

        // faces bitmask: 1:-Z 2:+Z 4:-X 8:+X 16:+Y 32:-Y. Default skips the bottom.
        public void Box(Vector3 c, Vector3 s, Color col, float gloss = 0, int faces = 31) => BoxR(c, s, Quaternion.identity, col, gloss, faces);

        public void BoxR(Vector3 c, Vector3 s, Quaternion r, Color col, float gloss = 0, int faces = 31)
        {
            Vector3 h = s * .5f;
            corners[0] = new Vector3(-h.x, -h.y, -h.z); corners[1] = new Vector3(h.x, -h.y, -h.z);
            corners[2] = new Vector3(h.x, h.y, -h.z); corners[3] = new Vector3(-h.x, h.y, -h.z);
            corners[4] = new Vector3(-h.x, -h.y, h.z); corners[5] = new Vector3(h.x, -h.y, h.z);
            corners[6] = new Vector3(h.x, h.y, h.z); corners[7] = new Vector3(-h.x, h.y, h.z);
            for (int i = 0; i < 8; i++) corners[i] = c + r * corners[i];
            for (int f = 0; f < 6; f++)
            {
                if ((faces & (1 << f)) == 0) continue;
                var q = Faces[f];
                Quad(corners[q[0]], corners[q[1]], corners[q[2]], corners[q[3]], col, gloss);
            }
        }

        public void Beam(Vector3 a, Vector3 b, float w, float hgt, Color col, float gloss = 0)
        {
            Vector3 d = b - a;
            if (d.sqrMagnitude < 1e-8f) return;
            BoxR((a + b) * .5f, new Vector3(w, hgt, d.magnitude), Quaternion.LookRotation(d), col, gloss, 15 | 16 | 32);
        }

        // Vertical cylinder / cone frustum with smooth sides.
        public void Cyl(Vector3 b, float h, float r0, float r1, int sides, Color col, float gloss = 0, bool cap = true, bool smooth = true, float a0 = 0)
        {
            var k = Col(col, gloss);
            float slope = (r0 - r1) / Mathf.Max(h, .001f);
            if (!smooth)
            {
                for (int i = 0; i < sides; i++)
                {
                    float a = a0 + i * Mathf.PI * 2 / sides, e = a0 + (i + 1) * Mathf.PI * 2 / sides;
                    Vector3 da = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)), de = new Vector3(Mathf.Cos(e), 0, Mathf.Sin(e));
                    Quad(b + da * r0, b + Vector3.up * h + da * r1, b + Vector3.up * h + de * r1, b + de * r0, col, gloss);
                }
            }
            else
            {
                int s0 = V.Count;
                for (int i = 0; i <= sides; i++)
                {
                    float a = a0 + i * Mathf.PI * 2 / sides;
                    Vector3 dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    Vector3 n = (dir + Vector3.up * slope).normalized;
                    Vert(b + dir * r0, n, k);
                    Vert(b + Vector3.up * h + dir * r1, n, k);
                }
                for (int i = 0; i < sides; i++)
                {
                    int j = s0 + i * 2;
                    T.Add(j); T.Add(j + 1); T.Add(j + 3);
                    T.Add(j); T.Add(j + 3); T.Add(j + 2);
                }
            }
            if (cap && r1 > .001f)
            {
                int c0 = Vert(b + Vector3.up * h, Vector3.up, k);
                for (int i = 0; i <= sides; i++)
                {
                    float a = a0 + i * Mathf.PI * 2 / sides;
                    Vert(b + Vector3.up * h + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * r1, Vector3.up, k);
                }
                for (int i = 0; i < sides; i++) { T.Add(c0); T.Add(c0 + 2 + i); T.Add(c0 + 1 + i); }
            }
        }

        // Upper hemisphere (scaled vertically by hs).
        public void Dome(Vector3 c, float r, float hs, int sides, int rings, Color col, float gloss = 0)
        {
            var k = Col(col, gloss);
            int s0 = V.Count;
            for (int j = 0; j <= rings; j++)
            {
                float phi = j / (float)rings * Mathf.PI * .5f;
                for (int i = 0; i <= sides; i++)
                {
                    float a = i * Mathf.PI * 2 / sides;
                    Vector3 p = new Vector3(Mathf.Cos(a) * Mathf.Cos(phi) * r, Mathf.Sin(phi) * r * hs, Mathf.Sin(a) * Mathf.Cos(phi) * r);
                    Vector3 n = new Vector3(Mathf.Cos(a) * Mathf.Cos(phi), Mathf.Sin(phi) / Mathf.Max(hs, .2f), Mathf.Sin(a) * Mathf.Cos(phi)).normalized;
                    Vert(c + p, n, k);
                }
            }
            Grid(s0, rings, sides);
        }

        void Grid(int s0, int rings, int sides)
        {
            for (int j = 0; j < rings; j++)
                for (int i = 0; i < sides; i++)
                {
                    int a = s0 + j * (sides + 1) + i, b = a + sides + 1;
                    T.Add(a); T.Add(b); T.Add(b + 1);
                    T.Add(a); T.Add(b + 1); T.Add(a + 1);
                }
        }

        // Jittered ellipsoid for foliage clumps; colour fades from base to tip with height.
        public void Blob(Vector3 c, Vector3 size, int sides, int rings, Color baseCol, Color tipCol, Rng rng, float jitter, float gloss = 0)
        {
            int s0 = V.Count;
            var j0 = new float[sides];
            var jit = new float[(rings + 1) * sides];
            for (int i = 0; i < jit.Length; i++) jit[i] = 1 + (rng.V - .5f) * 2 * jitter;
            for (int j = 0; j <= rings; j++)
            {
                float phi = -Mathf.PI * .5f + j / (float)rings * Mathf.PI;
                for (int i = 0; i <= sides; i++)
                {
                    float a = i * Mathf.PI * 2 / sides;
                    float f = jit[j * sides + i % sides];
                    if (j == 0 || j == rings) f = 1;
                    Vector3 unit = new Vector3(Mathf.Cos(a) * Mathf.Cos(phi), Mathf.Sin(phi), Mathf.Sin(a) * Mathf.Cos(phi));
                    Vector3 p = Vector3.Scale(unit, size) * f;
                    float t = j / (float)rings;
                    Vert(c + p, unit, Col(Color.Lerp(baseCol, tipCol, t * t), gloss));
                }
            }
            Grid(s0, rings, sides);
        }

        // Profile in (z, y), counter-clockwise, convex; extruded along X from x0 to x1.
        public void Extrude(Vector2[] prof, float x0, float x1, Color side, Color cap, float gloss = 0, Color[] edgeCols = null, float capGloss = -1)
        {
            int n = prof.Length;
            if (capGloss < 0) capGloss = gloss;
            for (int k = 0; k < n; k++)
            {
                Vector2 p = prof[k], q = prof[(k + 1) % n];
                Color col = edgeCols != null ? edgeCols[k] : side;
                Quad(new Vector3(x0, p.y, p.x), new Vector3(x1, p.y, p.x), new Vector3(x1, q.y, q.x), new Vector3(x0, q.y, q.x), col, gloss);
            }
            for (int k = 1; k < n - 1; k++)
            {
                Tri(new Vector3(x1, prof[0].y, prof[0].x), new Vector3(x1, prof[k + 1].y, prof[k + 1].x), new Vector3(x1, prof[k].y, prof[k].x), cap, capGloss);
                Tri(new Vector3(x0, prof[0].y, prof[0].x), new Vector3(x0, prof[k].y, prof[k].x), new Vector3(x0, prof[k + 1].y, prof[k + 1].x), cap, capGloss);
            }
        }
    }

    // ------------------------------------------------------------------ generation context
    public class G
    {
        public readonly MB S, F, K, A;
        public readonly int Lod;
        readonly Stack<Matrix4x4> stack = new Stack<Matrix4x4>();
        public G(MB s, MB f, int lod, MB k = null, MB a = null) { S = s; F = f; Lod = lod; K = k ?? new MB { UV = new List<Vector2>() }; A = a ?? new MB { UV = new List<Vector2>() }; }
        public Matrix4x4 M { get => S.M; set { S.M = value; F.M = value; K.M = value; A.M = value; } }
        public void Push(Vector3 p, float yaw, float scale = 1) { stack.Push(M); M = M * Matrix4x4.TRS(p, Quaternion.Euler(0, yaw, 0), Vector3.one * scale); }
        public void PushM(Matrix4x4 m) { stack.Push(M); M = M * m; }
        public void Pop() { M = stack.Pop(); }
        public Vector3 World(Vector3 local) => M.MultiplyPoint3x4(local);

        // Colliders are registered once (LOD0 pass only).
        public void Collider(Vector3 localCenter, Vector3 size, float localYaw = 0)
        {
            if (Lod != 0) return;
            Quaternion r = M.rotation * Quaternion.Euler(0, localYaw, 0);
            colliders.Add(new ColliderSpec { Center = M.MultiplyPoint3x4(localCenter), Size = size, Rotation = r });
        }

        public void TreeCollider(Vector3 localBase, float radius)
        {
            if (Lod != 0) return;
            treeColliders.Add(new Vector4(M.MultiplyPoint3x4(localBase).x, M.MultiplyPoint3x4(localBase).y, M.MultiplyPoint3x4(localBase).z, radius));
        }
    }

    struct ColliderSpec { public Vector3 Center, Size; public Quaternion Rotation; }
    static List<ColliderSpec> colliders = new List<ColliderSpec>();
    static List<Vector4> treeColliders = new List<Vector4>();

    // ------------------------------------------------------------------ cells and LOD
    class Cell
    {
        public string Name;
        public readonly MB[] S = { new MB(), new MB(), new MB() };
        public readonly MB[] F = { new MB(), new MB(), new MB() };
        public readonly MB[] K = { new MB { UV = new List<Vector2>() }, new MB { UV = new List<Vector2>() }, new MB { UV = new List<Vector2>() } };
        public readonly MB[] A = { new MB { UV = new List<Vector2>() }, new MB { UV = new List<Vector2>() }, new MB { UV = new List<Vector2>() } };   // Blender architecture kit
        public float Size;
        public float[] Distances = { 150, 600, 2200 };
        public bool NoLod, CastShadows = true;
    }

    static Dictionary<string, Cell> cells = new Dictionary<string, Cell>();

    static Cell CellAt(Vector3 p)
    {
        bool far = Ellipse(p) > 1.42f;
        float size = far ? 160 : 80;
        int i = Mathf.FloorToInt(p.x / size), j = Mathf.FloorToInt(p.z / size);
        string key = (far ? "Mid " : "Core ") + i + "_" + j;
        if (!cells.TryGetValue(key, out var cell))
        {
            cell = new Cell { Name = key, Size = size };
            if (far) cell.Distances = new[] { 210f, 650f, 2400f };
            cells[key] = cell;
        }
        return cell;
    }

    static Cell SpecialCell(string name, float size, float d0, float d1, float d2)
    {
        if (!cells.TryGetValue(name, out var cell))
            cells[name] = cell = new Cell { Name = name, Size = size, Distances = new[] { d0, d1, d2 } };
        return cell;
    }

    static Cell SkyCell(string name)
    {
        if (!cells.TryGetValue(name, out var cell))
            cells[name] = cell = new Cell { Name = name, Size = 400, NoLod = true, CastShadows = false };
        return cell;
    }

    static void Emit(Vector3 pos, float yaw, Action<G> gen, Cell cell = null)
    {
        cell = cell ?? CellAt(pos);
        int levels = cell.NoLod ? 1 : 3;
        for (int l = 0; l < levels; l++)
        {
            var g = new G(cell.S[l], cell.F[l], cell.NoLod ? 1 : l, cell.K[l], cell.A[l]);
            g.M = Matrix4x4.TRS(pos, Quaternion.Euler(0, yaw, 0), Vector3.one);
            gen(g);
        }
    }

    // Quest 2 vertical FOV is roughly 96 degrees; LOD heights are tuned for the headset, not the editor.
    static float Rel(float size, float distance) => Mathf.Clamp(size / (distance * 2.22f), .0005f, .99f);

    static Material solidMat, foliageMat, cardMat, archMat;
    static int meshCount;
    static long[] lodVerts = new long[3], lodTris = new long[3];

    static void FinalizeCells(Transform root)
    {
        meshCount = 0;
        lodVerts = new long[3]; lodTris = new long[3];
        AssetDatabase.StartAssetEditing();
        try
        {
            foreach (var cell in cells.Values.OrderBy(c => c.Name))
            {
                var go = new GameObject(cell.Name);
                go.transform.SetParent(root, false);
                var levels = new List<Renderer>[3];
                for (int l = 0; l < 3; l++)
                {
                    levels[l] = new List<Renderer>();
                    for (int k = 0; k < 4; k++)
                    {
                        MB mb = k == 0 ? cell.S[l] : k == 1 ? cell.F[l] : k == 2 ? cell.K[l] : cell.A[l];
                        if (mb.V.Count == 0) continue;
                        var mesh = PackedMesh(mb, cell.Name + (k == 0 ? " solid" : k == 1 ? " foliage" : k == 2 ? " cards" : " kit") + " LOD" + l, k >= 2);
                        string safe = cell.Name.Replace(' ', '_').Replace('/', '_');
                        AssetDatabase.CreateAsset(mesh, $"{MeshFolder}/{safe}_{(k == 0 ? "S" : k == 1 ? "F" : k == 2 ? "K" : "A")}{l}.asset");
                        MarkNonReadable(mesh);
                        meshCount++;
                        lodVerts[l] += mb.V.Count; lodTris[l] += mb.T.Count / 3;
                        var part = new GameObject((k == 0 ? "Architecture" : k == 1 ? "Planting" : k == 2 ? "Leaf cards" : "Architecture kit") + " LOD" + l);
                        part.transform.SetParent(go.transform, false);
                        part.AddComponent<MeshFilter>().sharedMesh = mesh;
                        var mr = part.AddComponent<MeshRenderer>();
                        mr.sharedMaterial = k == 0 ? solidMat : k == 1 ? foliageMat : k == 2 ? cardMat : archMat;
                        bool shadows = cell.CastShadows && l == 0;
                        mr.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                        mr.receiveShadows = l == 0 || cell.NoLod;
                        mr.lightProbeUsage = LightProbeUsage.Off;
                        mr.reflectionProbeUsage = ReflectionProbeUsage.Simple;
                        mr.allowOcclusionWhenDynamic = true;
                        GameObjectUtility.SetStaticEditorFlags(part, StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic);
                        levels[l].Add(mr);
                    }
                }
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
                if (cell.NoLod) continue;
                var lods = new List<LOD>();
                if (levels[0].Count > 0) lods.Add(new LOD(Rel(cell.Size, cell.Distances[0]), levels[0].ToArray()));
                if (levels[1].Count > 0)
                {
                    // Mid range: architecture + simplified planting; then architecture only (trees are sub-pixel beyond ~350 m).
                    var arch1 = levels[1].Where(r => r.name.StartsWith("Architecture")).ToArray();
                    float plantCut = Mathf.Min(cell.Distances[1], cell.Distances[0] + 200);
                    if (arch1.Length > 0 && arch1.Length < levels[1].Count && plantCut < cell.Distances[1])
                    {
                        lods.Add(new LOD(Rel(cell.Size, plantCut), levels[1].ToArray()));
                        lods.Add(new LOD(Rel(cell.Size, cell.Distances[1]), arch1));
                    }
                    else lods.Add(new LOD(Rel(cell.Size, cell.Distances[1]), levels[1].ToArray()));
                }
                if (levels[2].Count > 0) lods.Add(new LOD(Rel(cell.Size, cell.Distances[2]), levels[2].ToArray()));
                if (lods.Count == 0) { Object.DestroyImmediate(go); continue; }
                // Ensure strictly decreasing transition heights.
                for (int i = 1; i < lods.Count; i++)
                    if (lods[i].screenRelativeTransitionHeight >= lods[i - 1].screenRelativeTransitionHeight)
                    {
                        var x = lods[i]; x.screenRelativeTransitionHeight = lods[i - 1].screenRelativeTransitionHeight * .5f; lods[i] = x;
                    }
                var group = go.AddComponent<LODGroup>();
                group.SetLODs(lods.ToArray());
                group.RecalculateBounds();
                group.size = cell.Size;
                group.fadeMode = LODFadeMode.None;
            }
        }
        finally { AssetDatabase.StopAssetEditing(); }
    }

    // Compact vertex layout for Quest: position float3, normal snorm8x4, colour unorm8x4, (uv half2 for cards).
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct PackedVtx { public Vector3 p; public sbyte nx, ny, nz, nw; public Color32 c; }
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct PackedVtxUv { public Vector3 p; public sbyte nx, ny, nz, nw; public Color32 c; public ushort u, v; }

    static Mesh PackedMesh(MB mb, string name, bool uv)
    {
        var mesh = new Mesh { name = name, indexFormat = mb.V.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        int n = mb.V.Count;
        var attrs = new List<VertexAttributeDescriptor> {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4) };
        if (uv) attrs.Add(new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float16, 2));
        mesh.SetVertexBufferParams(n, attrs.ToArray());
        sbyte S8(float f) => (sbyte)Mathf.Clamp(Mathf.RoundToInt(f * 127f), -127, 127);
        if (uv)
        {
            var data = new PackedVtxUv[n];
            for (int i = 0; i < n; i++) { var nn = mb.N[i]; data[i] = new PackedVtxUv { p = mb.V[i], nx = S8(nn.x), ny = S8(nn.y), nz = S8(nn.z), c = mb.C[i], u = Mathf.FloatToHalf(mb.UV[i].x), v = Mathf.FloatToHalf(mb.UV[i].y) }; }
            mesh.SetVertexBufferData(data, 0, 0, n);
        }
        else
        {
            var data = new PackedVtx[n];
            for (int i = 0; i < n; i++) { var nn = mb.N[i]; data[i] = new PackedVtx { p = mb.V[i], nx = S8(nn.x), ny = S8(nn.y), nz = S8(nn.z), c = mb.C[i] }; }
            mesh.SetVertexBufferData(data, 0, 0, n);
        }
        mesh.SetIndexBufferParams(mb.T.Count, mesh.indexFormat);
        if (mesh.indexFormat == IndexFormat.UInt16) mesh.SetIndexBufferData(mb.T.Select(t => (ushort)t).ToArray(), 0, 0, mb.T.Count);
        else mesh.SetIndexBufferData(mb.T.ToArray(), 0, 0, mb.T.Count);
        mesh.subMeshCount = 1;
        var b = new Bounds(mb.V[0], Vector3.zero); foreach (var p in mb.V) b.Encapsulate(p);
        mesh.SetSubMesh(0, new SubMeshDescriptor(0, mb.T.Count) { bounds = b, vertexCount = n }, MeshUpdateFlags.DontRecalculateBounds);
        mesh.bounds = b;
        return mesh;
    }

    // Player builds then keep only the GPU copy (no duplicate CPU-side mesh data on the headset).
    static void MarkNonReadable(Mesh mesh)
    {
        var so = new SerializedObject(mesh);
        var prop = so.FindProperty("m_IsReadable");
        if (prop != null) { prop.boolValue = false; so.ApplyModifiedPropertiesWithoutUndo(); }
    }

    static void BuildColliders(Transform root)
    {
        var parent = new GameObject("Scenery colliders").transform;
        parent.SetParent(root, false);
        foreach (var c in colliders)
        {
            var go = new GameObject("Collider");
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(c.Center, c.Rotation);
            go.AddComponent<BoxCollider>().size = c.Size;
            go.isStatic = true;
        }
        // Tree trunks near roads: one object per 100 m tile, many capsules each (upright, so a shared transform works).
        // Keep checkpoint trigger zones free of trunk colliders.
        treeColliders.RemoveAll(t => checkpoints.Any(cp => Vector2.Distance(new Vector2(cp.x, cp.z), new Vector2(t.x, t.z)) < 10));
        foreach (var tile in treeColliders.GroupBy(t => Mathf.FloorToInt(t.x / 100) + "_" + Mathf.FloorToInt(t.z / 100)))
        {
            var go = new GameObject("Tree trunk colliders " + tile.Key);
            go.transform.SetParent(parent, false);
            go.isStatic = true;
            foreach (var t in tile)
            {
                var cap = go.AddComponent<CapsuleCollider>();
                cap.center = new Vector3(t.x, t.y + 1.6f, t.z);
                cap.radius = t.w;
                cap.height = 3.2f;
            }
        }
    }

    // ------------------------------------------------------------------ city layout data
    class Road
    {
        public string Name;
        public readonly List<Vector3> P = new List<Vector3>();
        public readonly List<float> Acc = new List<float>();
        public float HW, Len;
        public bool Median => P.Count > 16;

        public void PointAt(float t, out Vector3 p, out Vector3 tangent)
        {
            t = Mathf.Clamp(t, 0, Len);
            int i = 1;
            while (i < Acc.Count - 1 && Acc[i] < t) i++;
            float seg = Acc[i] - Acc[i - 1];
            float f = seg > 1e-4f ? (t - Acc[i - 1]) / seg : 0;
            p = Vector3.Lerp(P[i - 1], P[i], f);
            tangent = (P[i] - P[i - 1]).normalized;
        }
    }

    struct Seg { public Vector3 A, B; public float HW; }

    static List<Road> roads = new List<Road>();
    static List<Seg> segs = new List<Seg>();
    static List<Vector3> nodes = new List<Vector3>();
    static List<Vector3> lamps = new List<Vector3>();
    static List<Vector3> checkpoints = new List<Vector3>();

    static float Ellipse(Vector3 p) => Mathf.Sqrt(p.x * p.x / (430f * 430f) + p.z * p.z / (390f * 390f));
    static float InnerEllipse(Vector3 p) => Mathf.Sqrt(p.x * p.x / (205f * 205f) + p.z * p.z / (185f * 185f));

    static void ReadRoads()
    {
        roads.Clear(); segs.Clear(); nodes.Clear(); lamps.Clear(); checkpoints.Clear();
        foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None).OrderBy(m => m.name))
        {
            if (!mf.name.StartsWith("Asphalt /") || !mf.sharedMesh) continue;
            var vs = mf.sharedMesh.vertices;
            var road = new Road { Name = mf.name };
            float hw = 0;
            for (int i = 0; i + 1 < vs.Length; i += 2)
            {
                Vector3 l = mf.transform.TransformPoint(vs[i]), r = mf.transform.TransformPoint(vs[i + 1]);
                Vector3 c = (l + r) * .5f; c.y = 0;
                road.P.Add(c);
                hw = Mathf.Max(hw, Vector3.Distance(l, r) * .5f);
            }
            road.HW = hw;
            road.Acc.Add(0);
            for (int i = 1; i < road.P.Count; i++) road.Acc.Add(road.Acc[i - 1] + Vector3.Distance(road.P[i], road.P[i - 1]));
            road.Len = road.Acc[road.Acc.Count - 1];
            roads.Add(road);
            for (int i = 1; i < road.P.Count; i++) segs.Add(new Seg { A = road.P[i - 1], B = road.P[i], HW = hw });
            foreach (var end in new[] { road.P[0], road.P[road.P.Count - 1] })
                if (!nodes.Any(n => Vector3.Distance(n, end) < 2)) nodes.Add(end);
            // Streetlamps follow the original authoring rule (every ninth sample, both sides).
            for (int i = 7; i < road.P.Count - 7; i += 9)
            {
                Vector3 dir = (road.P[i + 1] - road.P[i - 1]).normalized;
                Vector3 side = Vector3.Cross(Vector3.up, dir);
                lamps.Add(road.P[i] + side * (hw + 2)); lamps.Add(road.P[i] - side * (hw + 2));
            }
        }
        if (roads.Count == 0) throw new InvalidOperationException("No 'Asphalt /' road meshes found. Nothing was changed.");
        var driver = FindDriver();
        foreach (var cp in (Vector3[])driver.GetType().GetField("checkpoints").GetValue(driver)) checkpoints.Add(cp);
    }

    static float NearestRoad(Vector3 p, out Vector3 point, out Vector3 tangent, out float hw)
    {
        float best = float.MaxValue; point = p; tangent = Vector3.forward; hw = 8;
        p.y = 0;
        foreach (var s in segs)
        {
            Vector3 ab = s.B - s.A;
            float f = Mathf.Clamp01(Vector3.Dot(p - s.A, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
            Vector3 q = s.A + ab * f;
            float d = Vector3.Distance(p, q) - s.HW;
            if (d < best) { best = d; point = q; tangent = ab.normalized; hw = s.HW; }
        }
        return best;
    }

    static float RoadClearance(Vector3 p) => NearestRoad(p, out _, out _, out _);

    static float NodeDistance(Vector3 p) { float d = float.MaxValue; foreach (var n in nodes) d = Mathf.Min(d, Vector3.Distance(new Vector3(p.x, 0, p.z), n)); return d; }

    // ------------------------------------------------------------------ occupancy grid (1 m cells)
    // 0 free, 1 landscape only (verges, junction sight lines), 2 reserved open space, 3 building/lot, 4 road+sidewalk, 5 water
    const int GN = 2400;
    const float G0 = -1200f;
    static byte[] grid;

    static int GI(float x, float z)
    {
        int i = Mathf.FloorToInt(x - G0), j = Mathf.FloorToInt(z - G0);
        if (i < 0 || j < 0 || i >= GN || j >= GN) return -1;
        return j * GN + i;
    }

    static byte GetG(Vector3 p) { int k = GI(p.x, p.z); return k < 0 ? (byte)255 : grid[k]; }

    static void SetMax(int k, byte v) { if (k >= 0 && grid[k] < v) grid[k] = v; }

    static bool RectFree(Vector3 c, float w, float d, float yaw, int maxAllowed = 0)
    {
        Quaternion r = Quaternion.Euler(0, yaw, 0);
        Vector3 ax = r * Vector3.right, az = r * Vector3.forward;
        for (float u = -w / 2; u <= w / 2 + .01f; u += .9f)
            for (float v = -d / 2; v <= d / 2 + .01f; v += .9f)
                if (GetG(c + ax * u + az * v) > maxAllowed) return false;
        return true;
    }

    static void MarkRect(Vector3 c, float w, float d, float yaw, byte val)
    {
        Quaternion r = Quaternion.Euler(0, yaw, 0);
        Vector3 ax = r * Vector3.right, az = r * Vector3.forward;
        for (float u = -w / 2; u <= w / 2 + .01f; u += .5f)
            for (float v = -d / 2; v <= d / 2 + .01f; v += .5f)
            {
                Vector3 p = c + ax * u + az * v;
                SetMax(GI(p.x, p.z), val);
            }
    }

    static void MarkCapsule(Vector3 a, Vector3 b, float radius, byte val)
    {
        float minX = Mathf.Min(a.x, b.x) - radius, maxX = Mathf.Max(a.x, b.x) + radius;
        float minZ = Mathf.Min(a.z, b.z) - radius, maxZ = Mathf.Max(a.z, b.z) + radius;
        Vector3 ab = b - a;
        for (float x = Mathf.Floor(minX) + .5f; x <= maxX; x += 1)
            for (float z = Mathf.Floor(minZ) + .5f; z <= maxZ; z += 1)
            {
                Vector3 p = new Vector3(x, 0, z);
                float f = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
                if (Vector3.Distance(p, a + ab * f) <= radius) SetMax(GI(x, z), val);
            }
    }

    static void InitGrid()
    {
        grid = new byte[GN * GN];
        foreach (var s in segs) { MarkCapsule(s.A, s.B, s.HW + 9.4f, 1); MarkCapsule(s.A, s.B, s.HW + 4.4f, 4); }
        foreach (var n in nodes) MarkCapsule(n, n, 40, 1);
        for (int j = 0; j < GN; j++)
            for (int i = 0; i < GN; i++)
            {
                float x = G0 + i + .5f;
                if (x < -497) grid[j * GN + i] = 5;
                else if (x < -462 && grid[j * GN + i] < 2) grid[j * GN + i] = 2;
            }
        // Existing sculpted towers stay; keep their footprints clear.
        foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            if (r.name.StartsWith("Sculpted waterfront tower"))
                MarkRect(r.bounds.center, r.bounds.size.x + 14, r.bounds.size.z + 14, 0, 3);
    }

    // ------------------------------------------------------------------ materials and textures
    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }

    static Texture2D MakeTexture(string name, int size, Func<int, int, Color> pixel, bool srgb, int maxAndroid = 256)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGB24, false);
        var px = new Color[size * size];
        for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) px[y * size + x] = pixel(x, y);
        tex.SetPixels(px); tex.Apply();
        string path = Folder + "/" + name + ".png";
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var ti = (TextureImporter)AssetImporter.GetAtPath(path);
        ti.sRGBTexture = srgb;
        ti.wrapMode = TextureWrapMode.Repeat;
        ti.mipmapEnabled = true;
        ti.anisoLevel = 2;
        ti.textureCompression = TextureImporterCompression.Compressed;
        ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Android", overridden = true, maxTextureSize = maxAndroid, format = TextureImporterFormat.ASTC_6x6 });
        ti.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static float Fbm(float x, float y, int oct)
    {
        float v = 0, a = .5f, f = 1;
        for (int i = 0; i < oct; i++) { v += a * Mathf.PerlinNoise(x * f + i * 17.3f, y * f + i * 9.1f); f *= 2; a *= .5f; }
        return v;
    }

    // Tileable noise via sampling on a torus-like wrap (blend of 4 offsets).
    static float TileNoise(int x, int y, int size, float scale, int oct)
    {
        float u = x / (float)size, v = y / (float)size;
        float a = Fbm(u * scale, v * scale, oct), b = Fbm((u - 1) * scale, v * scale, oct);
        float c = Fbm(u * scale, (v - 1) * scale, oct), d = Fbm((u - 1) * scale, (v - 1) * scale, oct);
        return Mathf.Lerp(Mathf.Lerp(a, b, u), Mathf.Lerp(c, d, u), v);
    }

    static Texture2D MakeDetailWithNormal(string name, int size, Func<int, int, float> height, float bump, Func<float, float> albedo, int maxAndroid = 256)
    {
        var h = new float[size * size];
        for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) h[y * size + x] = height(x, y);
        return MakeTexture(name, size, (x, y) =>
        {
            float dx = h[y * size + (x + 1) % size] - h[y * size + (x + size - 1) % size];
            float dy = h[((y + 1) % size) * size + x] - h[((y + size - 1) % size) * size + x];
            Vector2 n = new Vector2(-dx, -dy) * bump;
            n = Vector2.ClampMagnitude(n, 1);
            return new Color(Mathf.Clamp01(albedo(h[y * size + x])), n.x * .5f + .5f, n.y * .5f + .5f);
        }, false, maxAndroid);
    }

    // Procedural leaf-cluster atlas: many small overlapping leaves (grayscale shade in RGB, coverage in A).
    static Material LeafCardMaterial()
    {
        const int size = 256;
        var px = new Color[size * size];
        var rnd = new System.Random(4242);
        for (int i = 0; i < px.Length; i++) px[i] = new Color(.55f, .55f, .55f, 0);
        for (int leaf = 0; leaf < 420; leaf++)
        {
            // Leaves concentrated toward the centre so the card edge is ragged, not square.
            float r = (float)Math.Sqrt(rnd.NextDouble()) * .46f, a = (float)(rnd.NextDouble() * Math.PI * 2);
            float cx = .5f + Mathf.Cos(a) * r, cy = .5f + Mathf.Sin(a) * r;
            float len = .035f + (float)rnd.NextDouble() * .035f, wid = len * .42f, rot = (float)(rnd.NextDouble() * Math.PI);
            float shade = .62f + (float)rnd.NextDouble() * .38f;
            float ca = Mathf.Cos(rot), sa = Mathf.Sin(rot);
            int x0 = Mathf.Max(0, (int)((cx - len) * size)), x1 = Mathf.Min(size - 1, (int)((cx + len) * size));
            int y0 = Mathf.Max(0, (int)((cy - len) * size)), y1 = Mathf.Min(size - 1, (int)((cy + len) * size));
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float dx = x / (float)size - cx, dy = y / (float)size - cy;
                    float u = dx * ca + dy * sa, v = -dx * sa + dy * ca;
                    float e = (u * u) / (len * len) + (v * v) / (wid * wid);
                    if (e > 1) continue;
                    float vein = Mathf.Abs(v) < wid * .12f ? .9f : 1f;
                    float s = shade * vein * (1 - e * .25f);
                    px[y * size + x] = new Color(s, s, s, 1);
                }
        }
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
        tex.SetPixels(px); tex.Apply();
        string path = Folder + "/WB_LeafCards.png";
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var ti = (TextureImporter)AssetImporter.GetAtPath(path);
        ti.sRGBTexture = true; ti.alphaIsTransparency = true; ti.mipmapEnabled = true;
        ti.mipMapsPreserveCoverage = true; ti.alphaTestReferenceValue = .5f;
        ti.wrapMode = TextureWrapMode.Clamp;
        ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Android", overridden = true, maxTextureSize = 256, format = TextureImporterFormat.ASTC_6x6 });
        ti.SaveAndReimport();
        string matPath = Folder + "/WB_LeafCards.mat";
        var shader = Shader.Find("Tatweer/FoliageCards");
        if (!shader) throw new InvalidOperationException("Shader Tatweer/FoliageCards missing or failed to compile.");
        var m = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (!m) { m = new Material(shader); AssetDatabase.CreateAsset(m, matPath); }
        m.shader = shader;
        var atlasTex = FoliageAtlas();                                 // CC0 foliage atlas (falls back to the procedural leaf texture)
        m.SetTexture("_MainTex", atlasTex ? atlasTex : AssetDatabase.LoadAssetAtPath<Texture2D>(path));
        DefaultCardRegion = atlasTex ? AtlasGeneric : new Rect(0, 0, 1, 1);
        m.SetFloat("_Cutoff", .45f); m.SetFloat("_Wrap", .55f); m.SetFloat("_Translucency", .4f);
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material CityMaterial(string name, Texture2D detail, float strength, float tile, float wrap, CullMode cull)
    {
        string path = Folder + "/" + name + ".mat";
        var shader = Shader.Find("Tatweer/CityVertexLit");
        if (!shader) throw new InvalidOperationException("Shader Tatweer/CityVertexLit missing or failed to compile.");
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
        m.shader = shader;
        m.SetTexture("_DetailMap", detail);
        m.SetTextureScale("_DetailMap", new Vector2(tile, tile));
        m.SetFloat("_DetailStrength", strength);
        m.SetFloat("_Wrap", wrap);
        m.SetFloat("_Cull", (float)cull);
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material LitMaterial(string name, Texture2D tex, Color tint, Vector2 tiling, float smooth)
    {
        string path = Folder + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Simple Lit")); AssetDatabase.CreateAsset(m, path); }
        m.SetTexture("_BaseMap", tex);
        m.SetTextureScale("_BaseMap", tiling);
        m.SetColor("_BaseColor", tint);
        m.SetFloat("_Smoothness", smooth);
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material sandMat, paverMat, curbMat, lawnMat;

    static void PrepareMaterials()
    {
        // Detail maps: R = albedo variation (0.5 neutral), GB = packed normal from the height field (tileable).
        var stucco = MakeDetailWithNormal("WB_StuccoDetail", 256, (x, y) =>
        {
            float blot = TileNoise(x, y, 256, 5, 3);                       // large plaster blotches
            float grain = TileNoise(x, y, 256, 46, 2);                     // sand-float grain
            float trowel = TileNoise(x, y * 3, 256, 9, 2);                  // horizontal trowel marks
            float pores = (Hash(x, y, 3) % 1000) / 1000f;
            return blot * .45f + grain * .35f + trowel * .15f + (pores > .985f ? -.25f : 0);
        }, 2.2f, h => .5f + (h - .5f) * .5f);
        var leaf = MakeDetailWithNormal("WB_LeafDetail", 128, (x, y) =>
        {
            float clusters = TileNoise(x, y, 128, 10, 3);
            float leaves = TileNoise(x, y, 128, 34, 2);
            return clusters * .55f + leaves * .45f + ((Hash(x, y, 5) % 100) / 100f - .5f) * .12f;
        }, 3.5f, h => .5f + (h - .5f) * 1.1f, 128);
        solidMat = CityMaterial("WB_City", stucco, .32f, .33f, 0, CullMode.Back);
        foliageMat = CityMaterial("WB_Foliage", leaf, .55f, .9f, .55f, CullMode.Off);
        foliageMat.SetFloat("_Specular", .15f);
        foliageMat.SetFloat("_NormalStrength", 1.0f);
        cardMat = LeafCardMaterial();
        archMat = ArchitectureMaterial(stucco);
        solidMat.SetFloat("_NormalStrength", .55f);
        solidMat.SetFloat("_GroundAO", .35f);
        foliageMat.SetFloat("_Reflection", 0);

        var sand = MakeTexture("WB_Sand", 256, (x, y) =>
        {
            float n = TileNoise(x, y, 256, 5, 4), f = TileNoise(x, y, 256, 48, 2);
            float g = .86f + (n - .5f) * .22f + (f - .5f) * .1f;
            return new Color(.84f * g, .74f * g, .58f * g);
        }, true);
        sandMat = LitMaterial("WB_UrbanSand", sand, Color.white, new Vector2(700, 700), .05f);

        var pavers = MakeTexture("WB_Pavers", 256, (x, y) =>
        {
            int bw = 32, bh = 16;
            int row = y / bh;
            int xo = (x + (row % 2) * bw / 2) % 256;
            bool grout = y % bh < 1 || xo % bw < 1;
            int brick = (xo / bw) * 31 + row * 17;
            float tone = .84f + (Hash(brick, row, 9) % 100) / 100f * .12f;
            bool accent = Hash(brick, row, 4) % 9 == 0;
            Color c = accent ? new Color(.70f, .52f, .44f) : new Color(.80f, .78f, .74f);
            c *= tone;
            if (grout) c *= .72f;
            float n = TileNoise(x, y, 256, 20, 2);
            return c * (.94f + n * .1f);
        }, true);
        paverMat = LitMaterial("WB_SidewalkPavers", pavers, Color.white, new Vector2(1.5f, 1.5f), .12f);

        var curb = MakeTexture("WB_CurbStripes", 64, (x, y) =>
        {
            bool dark = y < 32;
            float n = .92f + (Hash(x, y, 2) % 100) / 100f * .08f;
            return (dark ? new Color(.07f, .07f, .08f) : new Color(.93f, .92f, .88f)) * n;
        }, true, 64);
        curbMat = LitMaterial("WB_CurbBlackWhite", curb, Color.white, new Vector2(1, 1.5f), .2f);

        var lawn = MakeTexture("WB_Lawn", 128, (x, y) =>
        {
            float n = TileNoise(x, y, 128, 12, 3), f = (Hash(x, y, 8) % 100) / 100f;
            float g = .8f + (n - .5f) * .35f + (f - .5f) * .2f;
            return new Color(.30f * g, .50f * g, .17f * g);
        }, true, 128);
        lawnMat = LitMaterial("WB_IrrigatedLawn", lawn, Color.white, new Vector2(1.2f, 1.2f), .08f);
    }

    // ------------------------------------------------------------------ scene helpers
    static MonoBehaviour FindDriver()
    {
        var d = Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None).FirstOrDefault(m => m && m.GetType().Name == "DrivingSimulator");
        if (!d) throw new InvalidOperationException("DrivingSimulator not found.");
        return d;
    }

    static string Snapshot()
    {
        var sb = new StringBuilder();
        var driver = FindDriver();
        sb.Append(EditorJsonUtility.ToJson(driver));
        sb.Append(driver.transform.position).Append(driver.transform.rotation);
        var rb = driver.GetComponent<Rigidbody>();
        if (rb) sb.Append(rb.mass).Append(rb.constraints);
        foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None).Where(m => m.name.StartsWith("Asphalt /")).OrderBy(m => m.name))
            sb.Append(mf.name).Append(mf.transform.position.ToString("F2")).Append(mf.sharedMesh ? mf.sharedMesh.vertexCount : -1).Append(mf.GetComponent<MeshCollider>() ? 1 : 0);
        // Legacy decorative signals are intentionally replaced by the road-rules layer, so they are not part of the snapshot.
        using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString()))).Replace("-", "").Substring(0, 16);
    }

    // ------------------------------------------------------------------ statistics
    static Dictionary<string, int> stats = new Dictionary<string, int>();
    static HashSet<string> designs = new HashSet<string>();
    static void Count(string k, int n = 1) { stats.TryGetValue(k, out int v); stats[k] = v + n; }

    // ------------------------------------------------------------------ build
    static string Build()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        if (EditorSceneManager.GetActiveScene().path != "Assets/Driving/DrivingCity.unity") throw new InvalidOperationException("Open DrivingCity first.");
        string before = Snapshot();
        var city = GameObject.Find(CityRootName);
        if (!city) throw new InvalidOperationException("City root missing.");

        var old = GameObject.Find(RootName);
        if (old) Object.DestroyImmediate(old);
        int removed = 0;
        foreach (Transform t in city.transform.Cast<Transform>().ToArray())
            if (t.name.StartsWith("Architecture /") || t.name.StartsWith("Date palm") || t.name.StartsWith("Parked reference vehicle"))
            { Object.DestroyImmediate(t.gameObject); removed++; }

        EnsureFolder(Folder);
        if (AssetDatabase.IsValidFolder(MeshFolder)) AssetDatabase.DeleteAsset(MeshFolder);
        EnsureFolder(MeshFolder);
        EnsureFolder(RoadDetailFolder);
        PrepareMaterials();
        LoadKit();

        cells.Clear(); colliders.Clear(); treeColliders.Clear(); stats.Clear(); designs.Clear(); mosques.Clear(); petrolStations.Clear(); flagSpots.Clear(); waterSpots.Clear();
        ReadRoads();
        InitGrid();

        var root = new GameObject(RootName).transform;
        crossingData = AssetDatabase.LoadAssetAtPath<Tatweer.RoadRules.RoadNetworkData>("Assets/Driving/RoadRules/RoadNetwork.asset");
        PlaceBusStops();
        PlaceLandmarks();
        PlaceFrontage();
        PlaceInterior();
        PlantRoadsides();
        PlantMedians();
        PlantJunctions();
        BuildCorniche();
        BuildMidBelt();
        BuildSkyline();
        BuildIsland();

        FinalizeCells(root);
        BuildColliders(root);
        LivingCity(root);
        RestyleRoadMaterials(city);
        int combined = CombineRoadDetail(city);
        Atmosphere();

        string after = Snapshot();
        if (before != after) throw new InvalidOperationException("Protected gameplay/road snapshot changed: " + before + " -> " + after);

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());

        var sb = new StringBuilder();
        sb.AppendLine($"Build time {sw.Elapsed.TotalSeconds:0.0}s; removed old scenery objects {removed}; combined road-detail objects {combined}");
        sb.AppendLine($"Protected snapshot unchanged: {after}");
        sb.AppendLine($"Roads {roads.Count}, nodes {nodes.Count}, checkpoints {checkpoints.Count}");
        foreach (var kv in stats.OrderBy(k => k.Key)) sb.AppendLine($"  {kv.Key}: {kv.Value}");
        sb.AppendLine($"Distinct building designs: {designs.Count}");
        sb.AppendLine($"Cells {cells.Count}, meshes {meshCount}, box colliders {colliders.Count}, trunk colliders {treeColliders.Count}");
        for (int l = 0; l < 3; l++) sb.AppendLine($"  LOD{l}: {lodVerts[l]:N0} verts, {lodTris[l]:N0} tris (whole map)");
        File.WriteAllText(ReviewDir + "/build-report.txt", sb.ToString());
        return sb.ToString();
    }

    static void RestyleRoadMaterials(GameObject city)
    {
        foreach (var r in city.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (r.name == "Desert foundation") r.sharedMaterial = sandMat;
            else if (r.name == "Stone promenade") r.sharedMaterial = paverMat;
            else if (r.name == "Raised curb" || r.name == "Median edge") r.sharedMaterial = curbMat;
            else if (r.name == "Planted median") r.sharedMaterial = lawnMat;
        }
    }

    // Merge thousands of tiny road-marking and lamp objects into per-tile meshes (draw-call reduction on Quest).
    static int CombineRoadDetail(GameObject city)
    {
        string[] names = { "Edge line", "Lane dash", "Zebra crossing", "Streetlamp mast", "Lamp cantilever", "Warm lamp", "Tower champagne band" };
        var items = city.GetComponentsInChildren<MeshFilter>(true).Where(f => names.Contains(f.name) && f.sharedMesh && f.GetComponent<MeshRenderer>()).ToList();
        if (items.Count == 0) return 0;
        var groups = items.GroupBy(f =>
        {
            var p = f.GetComponent<Renderer>().bounds.center;
            return Mathf.FloorToInt(p.x / 160) + "_" + Mathf.FloorToInt(p.z / 160) + "_" + f.GetComponent<Renderer>().sharedMaterial.name;
        });
        int made = 0;
        foreach (var grp in groups)
        {
            var list = grp.ToList();
            var mesh = new Mesh { indexFormat = IndexFormat.UInt32, name = "Road detail " + grp.Key };
            mesh.CombineMeshes(list.Select(f => new CombineInstance { mesh = f.sharedMesh, transform = f.transform.localToWorldMatrix }).ToArray(), true, true);
            AssetDatabase.CreateAsset(mesh, RoadDetailFolder + "/RoadDetail_" + grp.Key.Replace(' ', '_') + ".asset");
            var go = new GameObject("Road detail combined " + grp.Key);
            go.transform.SetParent(city.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = list[0].GetComponent<Renderer>().sharedMaterial;
            mr.shadowCastingMode = list[0].name.Contains("lamp") || list[0].name.Contains("Lamp") || list[0].name.Contains("Tower") ? ShadowCastingMode.On : ShadowCastingMode.Off;
            go.isStatic = true;
            foreach (var f in list) Object.DestroyImmediate(f.gameObject);
            made++;
        }
        return made;
    }

    static void Atmosphere()
    {
        if (RenderSettings.sun)
        {
            RenderSettings.sun.transform.rotation = Quaternion.Euler(38, -52, 0);
            RenderSettings.sun.color = new Color(1f, .93f, .82f);
            RenderSettings.sun.intensity = 1.45f;
            RenderSettings.sun.shadows = LightShadows.Soft;
            RenderSettings.sun.shadowStrength = .82f;
        }
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(.50f, .64f, .86f);
        RenderSettings.ambientEquatorColor = new Color(.66f, .62f, .55f);
        RenderSettings.ambientGroundColor = new Color(.40f, .36f, .30f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = .00105f;                          // light Gulf haze: depth, softer far skyline
                Vector3 sunDir = RenderSettings.sun ? -RenderSettings.sun.transform.forward : new Vector3(.5f, .6f, .5f).normalized;
        RenderSettings.skybox = MakeSky(sunDir);
        DynamicSky();                                                   // procedural sky with drifting clouds + cloud shadows
        RenderSettings.fogColor = FogTint;
        var cam = Camera.main;
        if (cam && cam.farClipPlane < 2200) cam.farClipPlane = 2200;
        DynamicGI.UpdateEnvironment();
    }

    // ------------------------------------------------------------------ review
    static void Shot(string name, Vector3 pos, Vector3 target, float fov = 75, bool ortho = false, float orthoSize = 600)
    {
        Directory.CreateDirectory(ReviewDir);
        var go = new GameObject("Review camera");
        var c = go.AddComponent<Camera>();
        c.transform.position = pos;
        c.transform.LookAt(target);
        c.clearFlags = CameraClearFlags.Skybox;
        c.nearClipPlane = .1f;
        c.farClipPlane = 3000;
        c.fieldOfView = fov;
        c.orthographic = ortho;
        c.orthographicSize = orthoSize;
        bool fog = RenderSettings.fog;
        if (ortho) RenderSettings.fog = false;
        var rt = new RenderTexture(1600, 1000, 24) { antiAliasing = 4 };
        c.targetTexture = rt;
        c.Render(); c.Render();
        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(1600, 1000, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 1600, 1000), 0, 0);
        tex.Apply();
        File.WriteAllBytes(ReviewDir + "/" + name + ".png", tex.EncodeToPNG());
        RenderTexture.active = prev;
        RenderSettings.fog = fog;
        c.targetTexture = null;
        rt.Release();
        Object.DestroyImmediate(rt); Object.DestroyImmediate(tex); Object.DestroyImmediate(go);
    }

    // Driver-height view in the right-hand lane of the road nearest to 'near', looking along traffic.
    static void RoadShot(string name, Vector3 near, float ahead = 60, float lookSide = 0)
    {
        NearestRoad(near, out var p, out var t, out var hw);
        Vector3 right = Vector3.Cross(Vector3.up, t);
        Vector3 eye = p + right * (hw * .45f) + Vector3.up * 1.95f;
        Shot(name, eye, eye + t * ahead + right * lookSide + Vector3.up * 1.2f, 80);
    }

    static string Capture()
    {
        if (roads.Count == 0) ReadRoads();
        var cam = Camera.main;
        if (cam) Shot("01-driver-start", cam.transform.position, cam.transform.position + cam.transform.forward * 30, 90);
        RoadShot("02-boulevard-south", new Vector3(0, 0, -150));
        RoadShot("03-downtown", new Vector3(-100, 0, 3), 60);
        RoadShot("04-villas-southwest", new Vector3(-230, 0, -260));
        RoadShot("05-villas-southeast", new Vector3(260, 0, -250));
        RoadShot("06-business-north", new Vector3(60, 0, 280));
        RoadShot("07-neighbourhood-east", new Vector3(330, 0, 60));
        RoadShot("08-perimeter-north", new Vector3(0, 0, 395), 80, 20);
        RoadShot("09-perimeter-south", new Vector3(-150, 0, -372), 80, -25);
        Shot("10-corniche", new Vector3(-470, 2.2f, -60), new Vector3(-480, 3, 80), 80);
        Shot("11-across-water", new Vector3(-490, 2.2f, 0), new Vector3(-1200, 30, 60), 75);
        Shot("12-grand-mosque", new Vector3(330, 2.2f, -330), new Vector3(560, 25, -470), 70);
        Shot("13-aerial-southwest", new Vector3(-520, 230, -620), new Vector3(0, 0, 0), 60);
        Shot("14-aerial-northeast", new Vector3(520, 260, 600), new Vector3(0, 0, 0), 60);
        Shot("15-overhead", new Vector3(0, 1400, 0), Vector3.zero, 60, true, 700);
        RoadShot("16-junction", new Vector3(150, 0, -10), 40, 10);
        return "Captured review images in " + ReviewDir;
    }

    static string Validate()
    {
        if (roads.Count == 0) ReadRoads();
        var root = GameObject.Find(RootName);
        if (!root) return "World dressing root missing.";
        var sb = new StringBuilder();
        int intrusions = 0, cpBlocked = 0, missing = 0;
        foreach (var bc in root.GetComponentsInChildren<BoxCollider>())
        {
            var b = bc.bounds;
            // Sample collider footprint corners against road+sidewalk corridors.
            Vector3 c = b.center;
            Vector3 h = bc.transform.rotation * (bc.size * .5f);
            foreach (var corner in new[] { c, c + bc.transform.right * bc.size.x * .5f + bc.transform.forward * bc.size.z * .5f, c - bc.transform.right * bc.size.x * .5f + bc.transform.forward * bc.size.z * .5f, c + bc.transform.right * bc.size.x * .5f - bc.transform.forward * bc.size.z * .5f, c - bc.transform.right * bc.size.x * .5f - bc.transform.forward * bc.size.z * .5f })
                if (RoadClearance(corner) < .5f) { intrusions++; break; }
        }
        foreach (var cc in root.GetComponentsInChildren<CapsuleCollider>())
        {
            Vector3 p = cc.transform.TransformPoint(cc.center);
            if (RoadClearance(p) < -0.01f && !IsMedianPoint(p)) intrusions++;
        }
        foreach (var cp in checkpoints)
        {
            foreach (var col in root.GetComponentsInChildren<Collider>())
                if (Vector3.Distance(col.ClosestPoint(cp), cp) < 6) { cpBlocked++; break; }
        }
        foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
        {
            var mf = r.GetComponent<MeshFilter>();
            if (!mf || !mf.sharedMesh || !r.sharedMaterial || r.sharedMaterial.shader.name == "Hidden/InternalErrorShader") missing++;
        }
        sb.AppendLine($"Renderers {root.GetComponentsInChildren<MeshRenderer>().Length}, LOD groups {root.GetComponentsInChildren<LODGroup>().Length}");
        sb.AppendLine($"Colliders intruding into a road or sidewalk (excluding median palms): {intrusions}");
        sb.AppendLine($"Checkpoints with scenery colliders within 6 m: {cpBlocked} of {checkpoints.Count}");
        sb.AppendLine($"Missing meshes/materials/shaders: {missing}");
        sb.AppendLine($"Protected snapshot: {Snapshot()}");
        File.WriteAllText(ReviewDir + "/validation.txt", sb.ToString());
        return sb.ToString();
    }

    static bool IsMedianPoint(Vector3 p)
    {
        NearestRoad(p, out var q, out _, out _);
        return Vector3.Distance(new Vector3(p.x, 0, p.z), q) < 1.2f;
    }
}

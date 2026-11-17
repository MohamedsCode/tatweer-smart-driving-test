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
using Random = UnityEngine.Random;

/// <summary>Adds reusable scenery to the saved road network without regenerating it.</summary>
public static class SceneryEnrichment
{
    private const string AssetFolder = "Assets/Driving/Scenery";
    private const string ReviewFolder = "Artifacts/SceneryReview";
    private const string RootName = "Scenery enrichment / neighborhoods and landscape";
    private static readonly List<Corridor> Roads = new List<Corridor>();
    private static readonly List<Bounds> Occupied = new List<Bounds>();
    private static readonly List<GameObject> NewBuildings = new List<GameObject>();
    private static Transform sceneryRoot;
    private static Material limestone, ivory, clay, glass, bronze, wood, foliage, paleFoliage, grass, flowers, gravel, paving;
    private static GameObject[] buildings;
    private static GameObject shadeTree, floweringTree, shrub, palm, planter, bench;
    private static int buildingCount, treeCount, shrubCount, skylineCount, parkCount;

    private struct Corridor
    {
        public Vector3 Start;
        public Vector3 End;
        public float HalfWidth;
    }

    // One mesh per material per prototype avoids a hierarchy of facade parts at runtime.
    private sealed class Geometry
    {
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<Vector2> uvs = new List<Vector2>();
        private readonly Dictionary<Material, List<int>> triangles = new Dictionary<Material, List<int>>();

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Material material)
        {
            int start = vertices.Count;
            vertices.AddRange(new[] { a, b, c, d });
            uvs.AddRange(new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up });
            if (!triangles.ContainsKey(material)) triangles[material] = new List<int>();
            triangles[material].AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
        }

        public void Box(Vector3 center, Vector3 size, Material material, Quaternion rotation = default)
        {
            if (rotation == default) rotation = Quaternion.identity;
            Vector3 half = size * .5f;
            Vector3[] corners = {
                new Vector3(-half.x,-half.y,-half.z), new Vector3(half.x,-half.y,-half.z),
                new Vector3(half.x,half.y,-half.z), new Vector3(-half.x,half.y,-half.z),
                new Vector3(-half.x,-half.y,half.z), new Vector3(half.x,-half.y,half.z),
                new Vector3(half.x,half.y,half.z), new Vector3(-half.x,half.y,half.z)
            };
            for (int i = 0; i < corners.Length; i++) corners[i] = center + rotation * corners[i];
            int[][] faces = { new[]{0,3,2,1}, new[]{4,5,6,7}, new[]{0,4,7,3}, new[]{1,2,6,5}, new[]{3,7,6,2}, new[]{0,1,5,4} };
            foreach (int[] face in faces) Quad(corners[face[0]], corners[face[1]], corners[face[2]], corners[face[3]], material);
        }

        public void Beam(Vector3 start, Vector3 end, float width, Material material)
        {
            Box((start + end) * .5f, new Vector3(width, width, Vector3.Distance(start, end)), material, Quaternion.LookRotation(end - start));
        }

        public void Ellipsoid(Vector3 center, Vector3 size, Material material, int sides = 8, int rings = 4)
        {
            for (int ring = 0; ring < rings; ring++)
            for (int side = 0; side < sides; side++)
            {
                Vector3 Point(int r, int s)
                {
                    float latitude = Mathf.PI * r / rings;
                    float longitude = Mathf.PI * 2 * s / sides;
                    return center + Vector3.Scale(size, new Vector3(Mathf.Sin(latitude) * Mathf.Cos(longitude), Mathf.Cos(latitude), Mathf.Sin(latitude) * Mathf.Sin(longitude)));
                }
                Quad(Point(ring, side), Point(ring, side + 1), Point(ring + 1, side + 1), Point(ring + 1, side), material);
            }
        }

        public void Column(Vector3 center, float height, float radius, Material material, int sides = 10)
        {
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2 / sides;
                float b = (i + 1) * Mathf.PI * 2 / sides;
                Vector3 first = new Vector3(Mathf.Cos(a) * radius, 0, Mathf.Sin(a) * radius);
                Vector3 second = new Vector3(Mathf.Cos(b) * radius, 0, Mathf.Sin(b) * radius);
                Quad(center + first, center + first + Vector3.up * height, center + second + Vector3.up * height, center + second, material);
                Quad(center + Vector3.up * height, center + first + Vector3.up * height, center + second + Vector3.up * height, center + Vector3.up * height, material);
            }
        }

        public GameObject Save(string name, string suffix)
        {
            var result = new GameObject(name);
            int index = 0;
            foreach (var pair in triangles)
            {
                var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
                mesh.SetVertices(vertices);
                mesh.SetUVs(0, uvs);
                mesh.SetTriangles(pair.Value, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                string path = AssetFolder + "/" + suffix + "_" + index++ + ".asset";
                var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (existing)
                {
                    EditorUtility.CopySerialized(mesh, existing);
                    Object.DestroyImmediate(mesh);
                    mesh = existing;
                }
                else AssetDatabase.CreateAsset(mesh, path);
                var part = new GameObject(pair.Key.name);
                part.transform.SetParent(result.transform, false);
                part.AddComponent<MeshFilter>().sharedMesh = mesh;
                part.AddComponent<MeshRenderer>().sharedMaterial = pair.Key;
            }
            return result;
        }
    }

    private static Material Material(string name, Color color, float smoothness = .2f, float metallic = 0)
    {
        string path = AssetFolder + "/" + name + ".mat";
        var result = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!result)
        {
            result = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(result, path);
        }
        result.color = color;
        result.SetFloat("_Smoothness", smoothness);
        result.SetFloat("_Metallic", metallic);
        result.enableInstancing = true;
        return result;
    }

    private static void PrepareMaterials()
    {
        Directory.CreateDirectory(AssetFolder);
        limestone = Material("Warm limestone", new Color(.72f, .65f, .53f));
        ivory = Material("Ivory plaster", new Color(.87f, .84f, .75f));
        clay = Material("Terracotta ceramics", new Color(.48f, .24f, .15f));
        glass = Material("Smoked blue glazing", new Color(.085f, .19f, .23f), .65f, .35f);
        bronze = Material("Architectural bronze", new Color(.25f, .23f, .18f), .4f, .65f);
        wood = Material("Teak and tree bark", new Color(.29f, .19f, .105f));
        foliage = Material("Ghaf foliage", new Color(.18f, .28f, .12f));
        paleFoliage = Material("Sage foliage", new Color(.29f, .38f, .19f));
        grass = Material("Maintained lawn", new Color(.29f, .36f, .16f));
        flowers = Material("Bougainvillea petals", new Color(.63f, .14f, .34f));
        gravel = Material("Desert garden gravel", new Color(.65f, .56f, .40f));
        paving = Material("Limestone paving", new Color(.61f, .59f, .52f));
        AddPaverTexture();
    }

    private static void AddPaverTexture()
    {
        const int size = 256;
        var texture = new Texture2D(size, size, TextureFormat.RGB24, true);
        var pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            bool grout = y % 64 < 2 || (x + ((y / 64) % 2) * 64) % 128 < 2;
            float value = grout ? .55f : .88f + Random.value * .07f;
            pixels[y * size + x] = new Color(value, value, value);
        }
        texture.SetPixels(pixels);
        texture.Apply();
        string path = AssetFolder + "/PaverSurface.png";
        File.WriteAllBytes(path, texture.EncodeToPNG());
        Object.DestroyImmediate(texture);
        AssetDatabase.ImportAsset(path);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.wrapMode = TextureWrapMode.Repeat;
        importer.anisoLevel = 4;
        importer.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Android", overridden = true, maxTextureSize = 256, format = TextureImporterFormat.ASTC_6x6 });
        importer.SaveAndReimport();
        paving.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(path));
        paving.SetTextureScale("_BaseMap", new Vector2(5, 5));
    }

    private static GameObject SavePrototype(string name, Geometry high, Geometry low, Bounds? collider = null)
    {
        var root = new GameObject(name);
        GameObject detailed = high.Save(name + " detailed", name + "_high");
        GameObject reduced = low.Save(name + " reduced", name + "_low");
        detailed.transform.SetParent(root.transform, false);
        reduced.transform.SetParent(root.transform, false);
        var lod = root.AddComponent<LODGroup>();
        lod.SetLODs(new[] {
            new LOD(.045f, detailed.GetComponentsInChildren<Renderer>()),
            new LOD(.003f, reduced.GetComponentsInChildren<Renderer>())
        });
        lod.RecalculateBounds();
        if (collider.HasValue)
        {
            var box = root.AddComponent<BoxCollider>();
            box.center = collider.Value.center;
            box.size = collider.Value.size;
        }
        foreach (Transform child in root.GetComponentsInChildren<Transform>()) child.gameObject.isStatic = true;
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, AssetFolder + "/" + name + ".prefab");
        Object.DestroyImmediate(root);
        return prefab;
    }

    private static void Window(Geometry mesh, Vector3 center, float width, float height, Quaternion rotation, bool detailed)
    {
        Vector3 local(Vector3 offset) => center + rotation * offset;
        mesh.Box(center, new Vector3(width, height, .12f), glass, rotation);
        if (!detailed) return;
        mesh.Box(local(new Vector3(0, height / 2 + .08f, -.08f)), new Vector3(width + .25f, .15f, .32f), ivory, rotation);
        mesh.Box(local(new Vector3(0, -height / 2 - .08f, -.08f)), new Vector3(width + .25f, .15f, .32f), ivory, rotation);
        mesh.Box(local(new Vector3(0, 0, -.1f)), new Vector3(.06f, height, .08f), bronze, rotation);
    }

    private static Geometry Architecture(int style, bool detailed)
    {
        var mesh = new Geometry();
        bool villa = style < 3;
        int floors = villa ? 2 : style == 3 ? 3 : style == 4 ? 5 : 7;
        float width = villa ? 12 : 15;
        float depth = villa ? 12 : 14;
        float height = floors * 3.2f;
        Material wall = style % 2 == 0 ? ivory : limestone;
        // Interlocking wings, deep entrance recess, roof terraces and window modules.
        mesh.Box(new Vector3(-width * .2f, height / 2, 0), new Vector3(width * .6f, height, depth), wall);
        mesh.Box(new Vector3(width * .3f, height / 2, 1), new Vector3(width * .4f, height, depth - 2), wall);
        mesh.Box(new Vector3(0, height + .2f, 0), new Vector3(width + .5f, .4f, depth + .5f), limestone);
        mesh.Box(new Vector3(0, .15f, 0), new Vector3(width + 1.2f, .3f, depth + 1.2f), paving);
        for (int floor = 0; floor < floors; floor++)
        for (int column = 0; column < 4; column++)
        {
            float x = -width * .37f + column * width * .245f;
            float y = floor * 3.2f + 1.9f;
            Window(mesh, new Vector3(x, y, -depth / 2 - .08f + (x > width * .1f ? 2 : 0)), 1.8f, 1.7f, Quaternion.identity, detailed);
            Window(mesh, new Vector3(x, y, depth / 2 + .08f), 1.8f, 1.7f, Quaternion.Euler(0, 180, 0), detailed);
        }
        for (int floor = 0; floor < floors; floor++)
        for (int column = 0; column < 3; column++)
        {
            float z = -3.5f + column * 3.5f;
            Window(mesh, new Vector3(-width / 2 - .08f, floor * 3.2f + 1.9f, z), 1.8f, 1.7f, Quaternion.Euler(0, 90, 0), detailed);
            Window(mesh, new Vector3(width / 2 + .08f, floor * 3.2f + 1.9f, z), 1.8f, 1.7f, Quaternion.Euler(0, -90, 0), detailed);
        }
        mesh.Box(new Vector3(2, 1.5f, -depth / 2 + 1.85f), new Vector3(1.6f, 2.8f, .2f), wood);
        mesh.Box(new Vector3(2, 3.2f, -depth / 2), new Vector3(3.5f, .24f, 4), wall);
        if (detailed)
        {
            foreach (float x in new[] { .4f, 3.6f }) mesh.Column(new Vector3(x, .2f, -depth / 2 - 1.3f), 3, .13f, limestone);
            for (int i = 0; i < 7; i++) mesh.Box(new Vector3(-3 + i * .75f, height + .75f, 1), new Vector3(.15f, .2f, 5), wood);
            foreach (float x in new[] { -3f, 1.5f })
                foreach (float z in new[] { -1.4f, 3.4f }) mesh.Column(new Vector3(x, height + .3f, z), .5f, .1f, bronze);
            if (!villa)
            {
                for (int floor = 1; floor < floors; floor++)
                {
                    mesh.Box(new Vector3(-3, floor * 3.2f + .1f, -depth / 2 - .6f), new Vector3(5, .22f, 1.5f), ivory);
                    mesh.Box(new Vector3(-3, floor * 3.2f + .7f, -depth / 2 - 1.2f), new Vector3(5, 1, .12f), glass);
                    mesh.Beam(new Vector3(-5.5f, floor * 3.2f + 1.2f, -depth / 2 - 1.2f), new Vector3(-.5f, floor * 3.2f + 1.2f, -depth / 2 - 1.2f), .07f, bronze);
                }
            }
            if (style == 3 || style == 5)
            {
                mesh.Box(new Vector3(-3, 1.5f, -depth / 2 - .15f), new Vector3(5.4f, 2.5f, .15f), glass);
                mesh.Box(new Vector3(-3, 3.1f, -depth / 2 - .8f), new Vector3(6, .18f, 2), style == 3 ? clay : bronze);
            }
            mesh.Box(new Vector3(3, height + .75f, 4), new Vector3(2, 1, 1.5f), limestone);
        }
        return mesh;
    }

    private static Geometry TreeGeometry(bool low, bool flowering)
    {
        var mesh = new Geometry();
        mesh.Column(Vector3.zero, 4, .18f, wood, low ? 5 : 8);
        int branches = low ? 5 : 11;
        for (int i = 0; i < branches; i++)
        {
            float angle = i * 2.39996f;
            float radius = i < 5 ? 2.1f : 1.2f;
            Vector3 end = new Vector3(Mathf.Cos(angle) * radius, 4.5f + (i % 3) * .45f, Mathf.Sin(angle) * radius);
            mesh.Beam(new Vector3(0, 2.5f, 0), end, .09f, wood);
            mesh.Ellipsoid(end, new Vector3(1.65f, .9f, 1.5f), i % 3 == 0 ? paleFoliage : foliage, low ? 5 : 8, low ? 2 : 4);
            if (flowering && i % 2 == 0) mesh.Ellipsoid(end + Vector3.up * .55f, new Vector3(1.1f, .4f, 1), flowers, low ? 4 : 6, 2);
        }
        return mesh;
    }

    private static Geometry PalmGeometry(bool low)
    {
        var mesh = new Geometry();
        mesh.Column(Vector3.zero, 7, .19f, wood, low ? 5 : 9);
        int fronds = low ? 7 : 12;
        for (int i = 0; i < fronds; i++)
        {
            float angle = i * Mathf.PI * 2 / fronds;
            Vector3 direction = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            Vector3 side = Vector3.Cross(Vector3.up, direction);
            for (int j = 0; j < (low ? 4 : 9); j++)
            {
                float fraction = (j + .5f) / (low ? 4 : 9);
                Vector3 center = Vector3.up * (7.1f + Mathf.Sin(fraction * Mathf.PI) - fraction * .8f) + direction * fraction * 3.4f;
                float blade = Mathf.Sin(fraction * Mathf.PI) * .7f;
                Vector3 tip = center + direction * .45f;
                mesh.Quad(center - direction * .15f, center + side * blade - Vector3.up * .15f, tip, center - side * blade - Vector3.up * .15f, foliage);
                mesh.Quad(center - side * blade - Vector3.up * .15f, tip, center + side * blade - Vector3.up * .15f, center - direction * .15f, foliage);
            }
        }
        return mesh;
    }

    private static void CreatePrototypes()
    {
        buildings = new GameObject[6];
        for (int i = 0; i < buildings.Length; i++)
        {
            float height = (i < 3 ? 2 : i == 3 ? 3 : i == 4 ? 5 : 7) * 3.2f;
            buildings[i] = SavePrototype(new[] { "Courtyard villa", "Limestone villa", "Garden residence", "Neighborhood shops", "Balcony apartments", "Business district" }[i], Architecture(i, true), Architecture(i, false), new Bounds(new Vector3(0, height / 2, 0), new Vector3(i < 3 ? 12 : 15, height, i < 3 ? 12 : 14)));
        }
        shadeTree = SavePrototype("Shade tree", TreeGeometry(false, false), TreeGeometry(true, false));
        floweringTree = SavePrototype("Flowering ornamental", TreeGeometry(false, true), TreeGeometry(true, true));
        palm = SavePrototype("Date palm", PalmGeometry(false), PalmGeometry(true));
        var shrubHigh = new Geometry();
        var shrubLow = new Geometry();
        for (int i = 0; i < 5; i++) shrubHigh.Ellipsoid(new Vector3(Mathf.Sin(i * 2.4f) * .5f, .55f, Mathf.Cos(i * 2.4f) * .5f), new Vector3(.65f, .55f, .65f), i % 2 == 0 ? foliage : paleFoliage);
        shrubLow.Ellipsoid(new Vector3(0, .55f, 0), new Vector3(1, .55f, 1), foliage, 6, 3);
        shrub = SavePrototype("Trimmed shrub", shrubHigh, shrubLow);
        var planterMesh = new Geometry();
        planterMesh.Box(new Vector3(0, .35f, 0), new Vector3(1.6f, .7f, 1.6f), limestone);
        planterMesh.Box(new Vector3(0, .72f, 0), new Vector3(1.35f, .06f, 1.35f), gravel);
        for (int i = 0; i < 7; i++) planterMesh.Ellipsoid(new Vector3(Mathf.Sin(i) * .45f, .95f, Mathf.Cos(i) * .45f), new Vector3(.35f, .3f, .35f), i % 2 == 0 ? flowers : foliage, 6, 3);
        planter = SavePrototype("Flower planter", planterMesh, planterMesh);
        var benchMesh = new Geometry();
        for (int i = 0; i < 5; i++) benchMesh.Box(new Vector3(0, .5f, i * .12f - .24f), new Vector3(2, .08f, .1f), wood);
        for (int i = 0; i < 3; i++) benchMesh.Box(new Vector3(0, .7f + i * .14f, .3f), new Vector3(2, .1f, .06f), wood);
        foreach (float x in new[] { -.75f, .75f }) benchMesh.Box(new Vector3(x, .25f, 0), new Vector3(.1f, .5f, .6f), bronze);
        bench = SavePrototype("Slatted bench", benchMesh, benchMesh);
    }

    private static void ReadLayout()
    {
        Roads.Clear();
        Occupied.Clear();
        foreach (var filter in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
        {
            if (filter.name.StartsWith("Asphalt /"))
            {
                Vector3[] vertices = filter.sharedMesh.vertices;
                for (int i = 2; i < vertices.Length; i += 2)
                {
                    Vector3 a = filter.transform.TransformPoint(vertices[i - 2]);
                    Vector3 b = filter.transform.TransformPoint(vertices[i - 1]);
                    Vector3 c = filter.transform.TransformPoint(vertices[i]);
                    Vector3 d = filter.transform.TransformPoint(vertices[i + 1]);
                    Roads.Add(new Corridor { Start = (a + b) / 2, End = (c + d) / 2, HalfWidth = Vector3.Distance(a, b) / 2 });
                }
            }
            else if (filter.name.StartsWith("Architecture /") || filter.name.Contains("Sculpted waterfront"))
            {
                var renderer = filter.GetComponent<Renderer>();
                if (renderer) Occupied.Add(renderer.bounds);
            }
        }
        if (Roads.Count == 0) throw new InvalidOperationException("Existing asphalt meshes were not found. No city changes applied.");
    }

    private static float RoadClearance(Vector3 point)
    {
        float nearest = float.MaxValue;
        point.y = 0;
        foreach (Corridor road in Roads)
        {
            Vector3 start = new Vector3(road.Start.x, 0, road.Start.z);
            Vector3 end = new Vector3(road.End.x, 0, road.End.z);
            Vector3 segment = end - start;
            float fraction = Mathf.Clamp01(Vector3.Dot(point - start, segment) / segment.sqrMagnitude);
            nearest = Mathf.Min(nearest, Vector3.Distance(point, start + fraction * segment) - road.HalfWidth);
        }
        return nearest;
    }

    private static bool PlotAvailable(Vector3 point, float radius, float roadMargin = 5)
    {
        if (RoadClearance(point) < radius + roadMargin) return false;
        foreach (Bounds bounds in Occupied)
        {
            float x = Mathf.Max(bounds.min.x - point.x, 0, point.x - bounds.max.x);
            float z = Mathf.Max(bounds.min.z - point.z, 0, point.z - bounds.max.z);
            if (x * x + z * z < (radius + 2) * (radius + 2)) return false;
        }
        return true;
    }

    private static GameObject Place(GameObject prefab, Vector3 position, Quaternion rotation, float scale = 1)
    {
        var result = (GameObject)PrefabUtility.InstantiatePrefab(prefab, sceneryRoot);
        result.transform.SetPositionAndRotation(position, rotation);
        result.transform.localScale = Vector3.one * scale;
        return result;
    }

    private static void AddPlot(Vector3 position, Quaternion rotation, int style)
    {
        GameObject building = Place(buildings[style], position, rotation);
        NewBuildings.Add(building);
        Bounds bounds = new Bounds(position + Vector3.up * 12, new Vector3(19, 24, 19));
        Occupied.Add(bounds);
        buildingCount++;
        var garden = new Geometry();
        garden.Box(new Vector3(0, .06f, 0), new Vector3(21, .12f, 22), gravel);
        garden.Box(new Vector3(0, .14f, -8.8f), new Vector3(20, .12f, 3), paving);
        if (style < 3)
        {
            garden.Box(new Vector3(-8, .19f, 0), new Vector3(3, .12f, 16), grass);
            garden.Box(new Vector3(9.8f, .65f, 0), new Vector3(.25f, 1.3f, 20), limestone);
            garden.Box(new Vector3(-9.8f, .65f, 0), new Vector3(.25f, 1.3f, 20), limestone);
            garden.Box(new Vector3(-4, .65f, -10), new Vector3(11, 1.3f, .25f), limestone);
            garden.Box(new Vector3(8, .65f, -10), new Vector3(3, 1.3f, .25f), limestone);
            for (int bar = 0; bar < 10; bar++) garden.Box(new Vector3(2 + bar * .42f, .75f, -10), new Vector3(.06f, 1.5f, .08f), bronze);
        }
        GameObject plot = garden.Save("Garden and arrival court", "Plot_" + buildingCount);
        plot.transform.SetParent(sceneryRoot, false);
        plot.transform.SetPositionAndRotation(position, rotation);
        if (buildingCount % 2 == 0)
        {
            Place(style < 3 ? shadeTree : palm, position + rotation * new Vector3(-8, 0, 6), rotation, .85f);
            treeCount++;
        }
        Place(planter, position + rotation * new Vector3(-7, .16f, -9), rotation);
        Place(planter, position + rotation * new Vector3(7, .16f, -9), rotation);
        shrubCount += 2;
    }

    private static void PopulateFrontages()
    {
        // Evenly spaced plots follow each road's tangent. Clearance is checked against every road and occupied plot.
        float accumulated = 0;
        foreach (Corridor segment in Roads)
        {
            accumulated += Vector3.Distance(segment.Start, segment.End);
            if (accumulated < 27) continue;
            accumulated = 0;
            Vector3 direction = (segment.End - segment.Start).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, direction);
            Vector3 center = (segment.Start + segment.End) * .5f;
            foreach (int side in new[] { -1, 1 })
            {
                Vector3 position = center + right * side * (segment.HalfWidth + 19);
                position.y = 0;
                if (position.x < -460 || !PlotAvailable(position, 15, 3)) continue;
                int style = position.z < -70 ? buildingCount % 3 : position.x > 80 ? 3 + buildingCount % 3 : 3 + buildingCount % 2;
                AddPlot(position, Quaternion.LookRotation(right * side), style);
            }
        }
        // Interior rows create block depth without encroaching on intersections.
        for (int z = -340; z <= 340; z += 29)
        for (int x = -390; x <= 390; x += 29)
        {
            Vector3 position = new Vector3(x, 0, z);
            if (x * x / (410f * 410) + z * z / (365f * 365) > 1 || RoadClearance(position) > 100 || !PlotAvailable(position, 15)) continue;
            int style = z < 0 ? buildingCount % 3 : 3 + buildingCount % 3;
            AddPlot(position, Quaternion.Euler(0, x > 0 ? -90 : 90, 0), style);
        }
    }

    private static void PopulateLandscape()
    {
        float accumulated = 0;
        foreach (Corridor segment in Roads)
        {
            accumulated += Vector3.Distance(segment.Start, segment.End);
            if (accumulated < 16) continue;
            accumulated = 0;
            Vector3 direction = (segment.End - segment.Start).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, direction);
            foreach (int side in new[] { -1, 1 })
            {
                Vector3 position = (segment.Start + segment.End) * .5f + right * side * (segment.HalfWidth + 6.5f);
                position.y = 0;
                if (!PlotAvailable(position, 2, 2)) continue;
                var prototype = treeCount % 5 == 0 ? floweringTree : treeCount % 3 == 0 ? palm : shadeTree;
                Place(prototype, position, Quaternion.Euler(0, treeCount * 137.5f, 0), .85f + (treeCount % 4) * .06f);
                treeCount++;
                for (int j = -1; j <= 1; j += 2)
                {
                    Vector3 shrubPosition = position + direction * j * 3.2f;
                    if (!PlotAvailable(shrubPosition, 1, 2)) continue;
                    Place(shrub, shrubPosition, Quaternion.identity, .8f);
                    shrubCount++;
                }
                if (treeCount % 5 == 0) Place(bench, position + direction * 4, Quaternion.LookRotation(right * side));
            }
        }
    }

    private static void CreateParks()
    {
        foreach (Vector3 desired in new[] { new Vector3(-85, 0, -85), new Vector3(95, 0, 90), new Vector3(-260, 0, -100) })
        {
            Vector3 center = desired;
            bool found = false;
            for (int z = -20; z <= 20 && !found; z += 10)
            for (int x = -20; x <= 20 && !found; x += 10)
            {
                center = desired + new Vector3(x, 0, z);
                found = PlotAvailable(center, 23);
            }
            if (!found) continue;
            var park = new Geometry();
            park.Box(new Vector3(0, .06f, 0), new Vector3(38, .12f, 38), gravel);
            park.Box(new Vector3(0, .14f, 0), new Vector3(31, .12f, 31), grass);
            park.Box(new Vector3(0, .22f, 0), new Vector3(3, .06f, 38), paving);
            park.Box(new Vector3(0, .23f, 0), new Vector3(38, .06f, 3), paving);
            for (int i = 0; i < 10; i++) park.Box(new Vector3(-4 + i * .9f, 3, 0), new Vector3(.2f, .2f, 8), wood);
            foreach (int x in new[] { -4, 4 }) foreach (int z in new[] { -4, 4 }) park.Column(new Vector3(x, .2f, z), 2.8f, .12f, bronze);
            GameObject ground = park.Save("Neighborhood park and pergola", "Park_" + parkCount);
            ground.transform.SetParent(sceneryRoot, false);
            ground.transform.position = center;
            for (int i = 0; i < 12; i++)
            {
                float angle = i * Mathf.PI * 2 / 12;
                Vector3 position = center + new Vector3(Mathf.Cos(angle) * 15, .15f, Mathf.Sin(angle) * 15);
                Place(i % 3 == 0 ? floweringTree : shadeTree, position, Quaternion.Euler(0, i * 30, 0));
                treeCount++;
            }
            foreach (int side in new[] { -1, 1 }) Place(bench, center + new Vector3(side * 6, .2f, 0), Quaternion.Euler(0, side * 90, 0));
            Occupied.Add(new Bounds(center + Vector3.up * 3, new Vector3(40, 6, 40)));
            parkCount++;
        }
    }

    private static void CreateSkyline()
    {
        var skylineMaterials = new[] {
            Material("Distant warm stone", new Color(.52f, .51f, .46f)),
            Material("Distant blue glass", new Color(.31f, .42f, .47f), .35f),
            Material("Distant pale concrete", new Color(.64f, .62f, .56f))
        };
        for (int layer = 0; layer < 3; layer++)
        for (int sector = 0; sector < 16; sector++)
        {
            var cluster = new Geometry();
            for (int i = 0; i < 8; i++)
            {
                float angle = (sector + i / 8f) * Mathf.PI * 2 / 16;
                float distance = 550 + layer * 210 + Random.Range(-25f, 25f);
                float height = 18 + Random.value * (layer == 1 ? 110 : 65);
                if (i % 6 == 0) height *= 1.5f;
                Vector3 position = new Vector3(Mathf.Cos(angle) * distance, 0, Mathf.Sin(angle) * distance * .87f);
                float width = 13 + Random.value * 15;
                Material material = skylineMaterials[(sector + i) % skylineMaterials.Length];
                cluster.Box(position + Vector3.up * height / 2, new Vector3(width, height, width * .75f), material);
                cluster.Box(position + Vector3.up * (height + 1), new Vector3(width * .7f, 2, width * .55f), material);
                // A limited number of silhouette tiers adds character without distant window geometry.
                if (i % 4 == 0) cluster.Box(position + Vector3.up * (height + 6), new Vector3(width * .35f, 12, width * .35f), material);
                skylineCount++;
            }
            GameObject group = cluster.Save("Skyline layer " + layer + " sector " + sector, "Skyline_" + layer + "_" + sector);
            group.transform.SetParent(sceneryRoot, false);
            foreach (Renderer renderer in group.GetComponentsInChildren<Renderer>())
            {
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
        }
    }

    private static string ProtectedSnapshot()
    {
        var builder = new StringBuilder();
        var driver = Object.FindFirstObjectByType<DesertDrive.DrivingSimulator>();
        if (!driver) throw new InvalidOperationException("Driving simulator is missing.");
        foreach (Component component in driver.GetComponentsInChildren<Component>(true))
            if (component) builder.Append(EditorJsonUtility.ToJson(component));
        foreach (MeshFilter filter in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None).OrderBy(f => f.name))
        {
            if (!filter.name.StartsWith("Asphalt /")) continue;
            builder.Append(filter.name).Append(EditorJsonUtility.ToJson(filter.transform)).Append(filter.sharedMesh.GetInstanceID());
        }
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(builder.ToString())));
    }

    [MenuItem("Desert Drive/Enrich Existing Scenery")]
    public static void Build()
    {
        string protectedBefore = ProtectedSnapshot();
        var previous = GameObject.Find(RootName);
        if (previous) Object.DestroyImmediate(previous);
        sceneryRoot = new GameObject(RootName).transform;
        buildingCount = treeCount = shrubCount = skylineCount = parkCount = 0;
        NewBuildings.Clear();
        Random.InitState(20261117);
        ReadLayout();
        PrepareMaterials();
        CreatePrototypes();
        CreateParks();
        PopulateFrontages();
        PopulateLandscape();
        CreateSkyline();
        RenderSettings.fogDensity = .00042f;
        RenderSettings.fogColor = new Color(.67f, .69f, .70f);
        if (RenderSettings.sun)
        {
            RenderSettings.sun.transform.rotation = Quaternion.Euler(32, -55, 0);
            RenderSettings.sun.color = new Color(1, .91f, .79f);
            RenderSettings.sun.intensity = 1.3f;
        }
        RenderSettings.ambientSkyColor = new Color(.51f, .58f, .68f);
        RenderSettings.ambientEquatorColor = new Color(.60f, .56f, .49f);
        string protectedAfter = ProtectedSnapshot();
        if (protectedBefore != protectedAfter) throw new InvalidOperationException("Protected gameplay or road data changed unexpectedly.");
        AssetDatabase.SaveAssets();
        EditorSceneManager.SaveOpenScenes();
        File.WriteAllText(ReviewFolder + "/scenery-report.txt", $"Added buildings {buildingCount}\nTrees {treeCount}\nShrubs and planters {shrubCount}\nParks {parkCount}\nSkyline silhouettes {skylineCount}\nProtected gameplay and road snapshot matched {protectedAfter}\n" + Validate());
    }

    public static string Validate()
    {
        ReadLayout();
        Transform root = GameObject.Find(RootName)?.transform;
        if (!root) return "Scenery root is missing.";
        int missing = 0;
        long triangles = 0;
        foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>())
        {
            if (!filter.sharedMesh) { missing++; continue; }
            triangles += filter.sharedMesh.triangles.Length / 3;
            var renderer = filter.GetComponent<Renderer>();
            if (!renderer || renderer.sharedMaterials.Any(m => !m || !m.shader || m.shader.name == "Hidden/InternalErrorShader")) missing++;
        }
        int encroachments = 0;
        foreach (BoxCollider collider in root.GetComponentsInChildren<BoxCollider>())
        {
            Bounds bounds = collider.bounds;
            float radius = new Vector2(bounds.extents.x, bounds.extents.z).magnitude;
            if (RoadClearance(bounds.center) < radius + 1) encroachments++;
        }
        string result = $"Scenery renderers {root.GetComponentsInChildren<Renderer>().Length}\nTriangles across all LOD levels {triangles}\nLOD groups {root.GetComponentsInChildren<LODGroup>().Length}\nMissing meshes or materials {missing}\nNew building road-clearance failures {encroachments}\n";
        File.WriteAllText(ReviewFolder + "/validation.txt", result);
        return result;
    }

    public static void CaptureViews(string phase)
    {
        Directory.CreateDirectory(ReviewFolder);
        void Capture(string name, Vector3 from, Vector3 to, bool overhead = false)
        {
            AbuDhabiOverhaul.Capture("scenery-" + phase + "-" + name, from, to, overhead);
            File.Copy("Artifacts/CityReview/scenery-" + phase + "-" + name + ".png", ReviewFolder + "/" + phase + "-" + name + ".png", true);
        }
        Capture("boulevard", new Vector3(5, 2, -65), new Vector3(5, 4, 100));
        Capture("overhead", new Vector3(0, 1050, -100), Vector3.zero, true);
        Capture("commercial", new Vector3(260, 3, 10), new Vector3(145, 6, 140));
        Capture("residential", new Vector3(-140, 3, -140), new Vector3(-210, 5, -45));
        Capture("waterfront", new Vector3(-470, 10, -35), new Vector3(-320, 60, 170));
        Capture("north-horizon", new Vector3(5, 2, 280), new Vector3(5, 12, 650));
        Capture("south-horizon", new Vector3(-5, 2, -280), new Vector3(-5, 12, -650));
        var camera = Camera.main;
        if (camera) Capture("cockpit", camera.transform.position, camera.transform.position + camera.transform.forward * 20 - Vector3.up * 2);
    }
}

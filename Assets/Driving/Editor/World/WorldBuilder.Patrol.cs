using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DesertDrive;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// Installs the user's Nissan Patrol FBX as the drivable vehicle:
// recolours it (pearl white Patrol), merges sub-meshes by finish, replaces the static steering wheel and
// gauges with a rotating wheel and a live instrument cluster, and seats the VR camera at the driver's eye.
public static partial class WorldBuilder
{
    const string VehicleFolder = "Assets/Driving/Vehicle";
    const string ModelName = "Nissan Patrol model";

    struct Finish { public string Key; public Color Col; public float Metal, Smooth; public bool Glass; public float Emit; }

    static readonly Dictionary<string, Finish> Finishes = new Dictionary<string, Finish>
    {
        { "Paint", new Finish { Key = "Patrol Pearl White", Col = new Color(.93f, .93f, .91f), Metal = .08f, Smooth = .84f } },
        { "Black", new Finish { Key = "Patrol Satin Black Trim", Col = new Color(.05f, .05f, .055f), Smooth = .45f } },
        { "Chrome", new Finish { Key = "Patrol Chrome", Col = new Color(.82f, .83f, .84f), Metal = 1, Smooth = .88f } },
        { "Tyre", new Finish { Key = "Patrol Tyre", Col = new Color(.05f, .05f, .05f), Smooth = .18f } },
        { "Alloy", new Finish { Key = "Patrol Machined Alloy", Col = new Color(.72f, .73f, .74f), Metal = .85f, Smooth = .62f } },
        { "Glass", new Finish { Key = "Patrol Tinted Glass", Col = new Color(.09f, .12f, .14f, .38f), Smooth = .96f, Glass = true } },
        { "Mirror", new Finish { Key = "Patrol Mirror Glass", Col = new Color(.62f, .66f, .70f), Metal = 1, Smooth = .97f } },
        { "TailLamp", new Finish { Key = "Patrol Tail Lamp", Col = new Color(.62f, .03f, .03f), Smooth = .9f, Emit = .35f } },
        { "Amber", new Finish { Key = "Patrol Amber Lamp", Col = new Color(.95f, .52f, .06f), Smooth = .9f, Emit = .2f } },
        { "Lens", new Finish { Key = "Patrol Headlamp", Col = new Color(.90f, .91f, .92f), Metal = .7f, Smooth = .95f } },
        { "Dash", new Finish { Key = "Patrol Dashboard Charcoal", Col = new Color(.12f, .12f, .13f), Smooth = .25f } },
        { "DarkTrim", new Finish { Key = "Patrol Interior Dark Grey", Col = new Color(.19f, .19f, .2f), Smooth = .3f } },
        { "Panel", new Finish { Key = "Patrol Interior Warm Grey", Col = new Color(.55f, .52f, .48f), Smooth = .25f } },
        { "Leather", new Finish { Key = "Patrol Beige Leather", Col = new Color(.72f, .64f, .53f), Smooth = .35f } },
        { "Headliner", new Finish { Key = "Patrol Headliner", Col = new Color(.82f, .79f, .72f), Smooth = .1f } },
        { "Aluminium", new Finish { Key = "Patrol Satin Aluminium", Col = new Color(.62f, .62f, .62f), Metal = .8f, Smooth = .55f } },
        { "PlateWhite", new Finish { Key = "Patrol Plate White", Col = new Color(.96f, .96f, .95f), Smooth = .5f } },
        { "PlateRed", new Finish { Key = "Patrol Plate Red", Col = new Color(.62f, .06f, .09f), Smooth = .5f } },
    };

    // Source material -> finish, from per-material mask renders (driver view and three exterior views).
    static string FinishFor(string src)
    {
        switch (src)
        {
            case "dbl_Group_025": case "dbl_Group_017": return "Paint";
            case "dbl_Group_012": case "dbl_Group_031": case "dbl_Group_041": case "dbl_Group_019": case "dbl_Group_013": return "Black";
            case "dbl_Group_020": return "Tyre";
            case "dbl_Group_015": return "Alloy";
            case "dbl_Group_024": case "dbl_Group_033": case "dbl_Group_037": return "Glass";
            case "dbl_Group_028": case "dbl_Group_004": return "Mirror";
            case "dbl_Group_038": case "dbl_Group_006": return "TailLamp";
            case "dbl_Group_021": case "dbl_Group_001": return "Amber";
            case "dbl_Group_026": case "dbl_Group_027": return "Lens";
            case "dbl_Group_039": case "dbl_Group_042": case "dbl_Group_043": case "dbl_Group_040": case "dbl_Group_008": case "dbl_Group_009": case "dbl_Group_044": return "Chrome";
            case "dbl_Group_029": case "dbl_Group_035": case "dbl_Group_036": return "Dash";
            case "dbl_Group_005": case "dbl_Group_007": case "dbl_Group_003": case "dbl_Group_045": case "dbl_Group_014": case "dbl_Group_018": case "dbl_Group_022": case "dbl_Group_016": case "dbl_Group_011": return "DarkTrim";
            case "dbl_Group_030": return "Panel";
            case "dbl_Group_002": case "dbl_Group_023": return "Leather";
            case "dbl_Group_032": case "dbl_Group_010": return "Headliner";
            case "dbl_Group_034": return "Aluminium";
            case "dbl_Plate 17_004": return "PlateRed";
            case "dbl_Plate 17_001": case "dbl_Plate 17_002": case "dbl_Plate 17_005": case "dbl_Plate 17a_001": case "dbl_Plate 17a_002": return "PlateWhite";
            default: return "Black"; // plate lettering and unnamed parts
        }
    }

    static Material FinishMaterial(Finish f)
    {
        EnsureFolder(VehicleFolder + "/Materials");
        string path = VehicleFolder + "/Materials/" + f.Key + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", f.Col);
        m.SetFloat("_Metallic", f.Metal);
        m.SetFloat("_Smoothness", f.Smooth);
        m.enableInstancing = true;
        if (f.Glass)
        {
            m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 0);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One); m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)RenderQueue.Transparent;
        }
        if (f.Emit > 0)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", f.Col * f.Emit);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }
        EditorUtility.SetDirty(m);
        return m;
    }

    // 3x3 symmetric eigen-decomposition (Jacobi); returns the eigenvector of the smallest eigenvalue.
    static Vector3 PlaneNormal(List<Vector3> pts, out Vector3 mean)
    {
        mean = Vector3.zero;
        foreach (var p in pts) mean += p;
        mean /= Mathf.Max(1, pts.Count);
        double[,] a = new double[3, 3];
        foreach (var p in pts)
        {
            Vector3 d = p - mean;
            float[] v = { d.x, d.y, d.z };
            for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) a[i, j] += v[i] * v[j];
        }
        double[,] e = { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } };
        for (int sweep = 0; sweep < 50; sweep++)
            for (int p = 0; p < 2; p++)
                for (int q = p + 1; q < 3; q++)
                {
                    if (Math.Abs(a[p, q]) < 1e-12) continue;
                    double th = .5 * Math.Atan2(2 * a[p, q], a[q, q] - a[p, p]);
                    double c = Math.Cos(th), s = Math.Sin(th);
                    for (int k = 0; k < 3; k++)
                    {
                        double akp = a[k, p], akq = a[k, q];
                        a[k, p] = c * akp - s * akq; a[k, q] = s * akp + c * akq;
                    }
                    for (int k = 0; k < 3; k++)
                    {
                        double apk = a[p, k], aqk = a[q, k];
                        a[p, k] = c * apk - s * aqk; a[q, k] = s * apk + c * aqk;
                    }
                    for (int k = 0; k < 3; k++)
                    {
                        double ekp = e[k, p], ekq = e[k, q];
                        e[k, p] = c * ekp - s * ekq; e[k, q] = s * ekp + c * ekq;
                    }
                }
        int min = 0;
        for (int i = 1; i < 3; i++) if (a[i, i] < a[min, min]) min = i;
        return new Vector3((float)e[0, min], (float)e[1, min], (float)e[2, min]).normalized;
    }

    static string CarInstall()
    {
        var log = new StringBuilder();
        var driver = FindDriver();
        var root = driver.transform;
        var sim = (DrivingSimulator)driver;
        if (!sim.wheel || !sim.vehicle) throw new InvalidOperationException("DrivingSimulator references incomplete.");

        // 1. Remove a previous install, hide the placeholder box-car visuals (physics stays).
        foreach (var n in new[] { ModelName, "Steering column", "Patrol live cluster", "Infotainment screen" })
            foreach (Transform t in root.Cast<Transform>().Where(t => t.name == n).ToArray())
            {
                if (sim.wheel.IsChildOf(t)) sim.wheel.SetParent(root, true);
                if (sim.instructions && sim.instructions.transform.IsChildOf(t)) sim.instructions.transform.SetParent(root, true);
                Object.DestroyImmediate(t.gameObject);
            }
        string[] placeholders = { "Hood", "Roof", "Door", "Red sill", "Wheel", "Dashboard", "Dashboard trim", "Instrument binnacle" };
        int hidden = 0;
        foreach (Transform t in root.Cast<Transform>())
            if (placeholders.Contains(t.name) && t.gameObject.activeSelf) { t.gameObject.SetActive(false); hidden++; }
        var chassis = root.Find("Chassis");
        if (chassis)
        {
            var mr = chassis.GetComponent<MeshRenderer>(); if (mr) mr.enabled = false;
            chassis.localPosition = new Vector3(0, .2f + .65f, 0);
            chassis.localScale = new Vector3(1.95f, 1.3f, 5.05f);
            // DrivingSimulator sets velocity directly each physics step (its own accel/brake/grip model);
            // contact friction on the sliding box chassis otherwise stops the car almost instantly.
            string pmPath = VehicleFolder + "/Materials/Patrol Chassis Frictionless.physicMaterial";
            var pm = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(pmPath);
            if (!pm) { pm = new PhysicsMaterial("Patrol Chassis Frictionless"); EnsureFolder(VehicleFolder + "/Materials"); AssetDatabase.CreateAsset(pm, pmPath); }
            pm.dynamicFriction = 0; pm.staticFriction = 0; pm.bounciness = 0;
            pm.frictionCombine = PhysicsMaterialCombine.Minimum; pm.bounceCombine = PhysicsMaterialCombine.Minimum;
            var box = chassis.GetComponent<BoxCollider>();
            if (box) box.sharedMaterial = pm;
        }
        if (sim.display && sim.display.GetComponent<MeshRenderer>()) sim.display.GetComponent<MeshRenderer>().enabled = false;
        log.AppendLine($"Hid {hidden} placeholder parts; chassis collider resized to Patrol body 1.95 x 1.3 x 5.05 m.");

        // 2. Instantiate and fit the model: front to +Z, true scale, tyres on the collider's base.
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PatrolFbx);
        var model = (GameObject)Object.Instantiate(prefab, root);
        model.name = ModelName;
        model.transform.localRotation = Quaternion.Euler(0, -90, 0);
        model.transform.localScale = Vector3.one * PatrolScale;
        model.transform.localPosition = Vector3.zero;
        var filters = model.GetComponentsInChildren<MeshFilter>(true);
        Bounds lb = new Bounds(); bool first = true;
        foreach (var mf in filters)
        {
            var m2r = root.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            foreach (var v in mf.sharedMesh.vertices) { var p = m2r.MultiplyPoint3x4(v); if (first) { lb = new Bounds(p, Vector3.zero); first = false; } else lb.Encapsulate(p); }
        }
        model.transform.localPosition = new Vector3(-lb.center.x, .2f - lb.min.y, -lb.center.z);
        log.AppendLine($"Model fitted: {lb.size.x:F2} w x {lb.size.y:F2} h x {lb.size.z:F2} l m (real Y61/Y62 Patrol ~2.0 x 1.9 x 5.1).");

        // Root-local vertex positions per mesh.
        var meshVerts = new Dictionary<MeshFilter, Vector3[]>();
        foreach (var mf in filters)
        {
            var m2r = root.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            meshVerts[mf] = mf.sharedMesh.vertices.Select(v => m2r.MultiplyPoint3x4(v)).ToArray();
        }
        MeshFilter Group(string name) => filters.First(f => f.name == name);
        List<Vector3> SubVerts(MeshFilter mf, int sub) => mf.sharedMesh.GetIndices(sub).Distinct().Select(i => meshVerts[mf][i]).ToList();

        // 3. Locate the steering wheel: hub/spokes sub-mesh plus nearby rim vertices; fit its plane.
        var g3 = Group("Group_003");
        var hub = SubVerts(g3, 15);
        Vector3 hubC = hub.Aggregate(Vector3.zero, (a, b) => a + b) / hub.Count;
        var rimPts = SubVerts(g3, 12).Where(p => Vector3.Distance(p, hubC) < .3f).ToList();
        var fitPts = rimPts.Count > 30 ? rimPts : hub.Concat(rimPts).ToList();
        Vector3 axis = PlaneNormal(fitPts, out Vector3 wheelC);
        if (axis.z < 0) axis = -axis; // points forward, into the dash
        float radius = fitPts.Select(p => { var d = p - wheelC; return (d - Vector3.Dot(d, axis) * axis).magnitude; }).OrderBy(x => x).ElementAt(Mathf.Clamp(fitPts.Count * 8 / 10, 0, fitPts.Count - 1));
        radius = Mathf.Clamp(radius, .17f, .22f);
        log.AppendLine($"Steering wheel centre {wheelC.ToString("F3")} axis {axis.ToString("F2")} rim radius {radius:F3} m (from {fitPts.Count} pts)");

        // 4. Instrument binnacle: located from the model's own red gauge needles behind the wheel.
        Vector3 eye = wheelC + Vector3.up * .44f - new Vector3(axis.x, 0, axis.z).normalized * .56f;
        var g1 = Group("Group_001");
        var needlePts = SubVerts(g1, 5).Where(p => { var d = p - wheelC; return d.magnitude < .5f && Vector3.Dot(d, axis) > .05f; }).ToList();
        Vector3 clusterC = wheelC + axis * .28f + Vector3.up * .1f;
        float clusterW = .32f;
        if (needlePts.Count > 6)
        {
            clusterC = needlePts.Aggregate(Vector3.zero, (a, b) => a + b) / needlePts.Count;
            clusterW = Mathf.Clamp(needlePts.Max(p => p.x) - needlePts.Min(p => p.x) + .13f, .26f, .34f);
        }
        clusterC += (eye - clusterC).normalized * .015f; // just in front of the old dials
        Vector3 clusterN = (eye - clusterC).normalized;   // dials face the driver's eye
        log.AppendLine($"Cluster centre {clusterC.ToString("F3")} facing eye, width {clusterW:F2} ({needlePts.Count} needle verts)");

        // 5. Rebuild meshes: drop the static wheel and the gauge glass, merge sub-meshes by finish.
        EnsureFolder(VehicleFolder + "/Processed");
        var finishMats = new Dictionary<string, Material>();
        int removedTris = 0;
        foreach (var mf in filters)
        {
            var src = mf.sharedMesh;
            var mr = mf.GetComponent<MeshRenderer>();
            var groups = new Dictionary<string, List<int>>();
            var verts = meshVerts[mf];
            for (int s = 0; s < src.subMeshCount; s++)
            {
                var mat = mr.sharedMaterials[Mathf.Min(s, mr.sharedMaterials.Length - 1)];
                string fin = FinishFor(mat ? mat.name : "");
                var idx = src.GetIndices(s);
                for (int t = 0; t < idx.Length; t += 3)
                {
                    bool drop = true;
                    for (int k = 0; k < 3; k++)
                    {
                        Vector3 d = verts[idx[t + k]] - wheelC;
                        float ax = Vector3.Dot(d, axis), rad = (d - ax * axis).magnitude;
                        bool inWheel = rad < radius + .05f && ax > -.08f && ax < .07f;
                        bool inHubStack = rad < .1f && ax > -.08f && ax < .32f;
                        if (!inWheel && !inHubStack) { drop = false; break; }
                    }
                    if (!drop && (fin == "Glass" || fin == "TailLamp"))
                    {
                        Vector3 c = (verts[idx[t]] + verts[idx[t + 1]] + verts[idx[t + 2]]) / 3;
                        drop = Vector3.Distance(c, clusterC) < clusterW * .62f && Vector3.Dot(c - clusterC, clusterN) < .03f;
                    }
                    if (drop) { removedTris++; continue; }
                    if (!groups.TryGetValue(fin, out var list)) groups[fin] = list = new List<int>();
                    list.Add(idx[t]); list.Add(idx[t + 1]); list.Add(idx[t + 2]);
                }
            }
            var mesh = new Mesh { name = "Patrol " + mf.name, indexFormat = src.vertexCount > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.vertices = src.vertices; mesh.normals = src.normals;
            if (src.uv != null && src.uv.Length == src.vertexCount) mesh.uv = src.uv;
            var keys = groups.Keys.OrderBy(k => Finishes[k].Glass ? 1 : 0).ToList();
            mesh.subMeshCount = keys.Count;
            for (int i = 0; i < keys.Count; i++) mesh.SetTriangles(groups[keys[i]], i);
            mesh.RecalculateBounds();
            string safe = mf.name.Replace('#', '_').Replace(' ', '_');
            string path = VehicleFolder + "/Processed/" + safe + ".asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
            mf.sharedMesh = mesh;
            mr.sharedMaterials = keys.Select(k => finishMats.TryGetValue(k, out var m) ? m : finishMats[k] = FinishMaterial(Finishes[k])).ToArray();
            mr.shadowCastingMode = ShadowCastingMode.On;
            mr.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
        }
        log.AppendLine($"Removed {removedTris} static wheel/gauge-glass triangles; car now uses {finishMats.Count} finishes, {filters.Sum(f => f.sharedMesh.subMeshCount)} draw calls.");

        // 6. New steering wheel on the existing animated transform.
        var cockpitMat = CityMaterial("WB_Cockpit", null, 0, 1, 0, CullMode.Back);
        var column = new GameObject("Steering column").transform;
        column.SetParent(root, false);
        column.localPosition = wheelC;
        column.localRotation = Quaternion.LookRotation(axis, Vector3.up);
        sim.wheel.SetParent(column, false);
        sim.wheel.localPosition = Vector3.zero;
        sim.wheel.localRotation = Quaternion.identity;
        sim.wheel.localScale = Vector3.one;
        foreach (Transform c in sim.wheel.Cast<Transform>().ToArray()) Object.DestroyImmediate(c.gameObject);
        AddMeshChild(sim.wheel, "Leather steering wheel", SteeringWheelMesh(radius), cockpitMat);
        AddMeshChild(column, "Column shroud", ColumnMesh(), cockpitMat);

        // 7. Live instrument cluster in the binnacle.
        BuildCluster(root, sim, clusterC, clusterN, clusterW, log);

        // 8. Infotainment screen for route guidance, set into the centre of the dash below the windscreen line.
        Vector3 screenPos = new Vector3(-.02f, clusterC.y - .01f, clusterC.z + .05f);
        var screen = new GameObject("Infotainment screen").transform;
        screen.SetParent(root, false);
        screen.localPosition = screenPos;
        Vector3 toEye = eye - screenPos; toEye.y = 0;
        screen.localRotation = Quaternion.LookRotation(-toEye.normalized, Vector3.up) * Quaternion.Euler(-18, 0, 0);
        screen.localScale = Vector3.one * .85f;
        AddMeshChild(screen, "Screen bezel", ScreenMesh(), GlowMaterial());
        var ins = sim.instructions;
        if (ins) {
        ins.transform.SetParent(screen, false);
        ins.transform.localPosition = new Vector3(0, .002f, -.012f);
        ins.transform.localRotation = Quaternion.identity;
        ins.transform.localScale = Vector3.one;
        ins.characterSize = .0032f; ins.fontSize = 64; ins.anchor = TextAnchor.MiddleCenter; ins.alignment = TextAlignment.Center;
        ins.color = new Color(.92f, .95f, 1f);
        }

        // 9. Driver's eye (left-hand drive): above and behind the wheel, centred on the column.
        var origin = sim.head ? sim.head.parent : null;
        if (origin && origin != root)
        {
            origin.localPosition = eye;
            origin.localRotation = Quaternion.identity;
            sim.head.localPosition = Vector3.zero;
            var cam = sim.head.GetComponent<Camera>();
            if (cam) { cam.nearClipPlane = .03f; if (cam.farClipPlane < 2200) cam.farClipPlane = 2200; }
        }
        log.AppendLine($"Driver eye at {eye.ToString("F3")} (car-local; ground is y=0.2).");

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
        File.WriteAllText(ReviewDir + "/patrol-install.txt", log.ToString());
        return log.ToString();
    }

    static void AddMeshChild(Transform parent, string name, Mesh mesh, Material mat)
    {
        if (!AssetDatabase.Contains(mesh))
        {
            string path = VehicleFolder + "/Processed/" + name.Replace(' ', '_') + ".asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
        }
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
    }

    static Mesh ToMeshSimple(MB b, string name)
    {
        var m = new Mesh { name = name };
        m.SetVertices(b.V); m.SetNormals(b.N); m.SetColors(b.C); m.SetTriangles(b.T, 0);
        m.RecalculateBounds();
        return m;
    }

    // Wheel lies in local XY, facing the driver at -Z. Thick leather rim with thumb grips, three satin spokes,
    // padded airbag boss and an emblem; rotated by DrivingSimulator via this transform's local Z.
    static Mesh SteeringWheelMesh(float R)
    {
        var b = new MB();
        Color leather = new Color(.07f, .065f, .06f), stitch = new Color(.32f, .28f, .22f), satin = new Color(.66f, .66f, .67f), boss = new Color(.09f, .09f, .095f);
        int seg = 48, ring = 10;
        float tube = .019f;
        int s0 = b.V.Count;
        for (int i = 0; i <= seg; i++)
        {
            float a = i * Mathf.PI * 2 / seg;
            float grip = Mathf.Pow(Mathf.Abs(Mathf.Cos(a)), 6); // fuller at 9 and 3 o'clock
            float tr = tube * (1 + .22f * grip);
            Vector3 c = new Vector3(Mathf.Cos(a) * R, Mathf.Sin(a) * R, 0);
            Vector3 radial = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0);
            for (int j = 0; j <= ring; j++)
            {
                float t = j * Mathf.PI * 2 / ring;
                Vector3 n = radial * Mathf.Cos(t) + Vector3.forward * Mathf.Sin(t) * 1.15f;
                Color col = j == ring / 2 + 2 ? stitch : leather;
                b.Vert(c + n.normalized * tr, n.normalized, MB.Col(col, .32f));
            }
        }
        for (int i = 0; i < seg; i++)
            for (int j = 0; j < ring; j++)
            {
                int a = s0 + i * (ring + 1) + j, c2 = a + ring + 1;
                b.T.Add(a); b.T.Add(c2); b.T.Add(c2 + 1);
                b.T.Add(a); b.T.Add(c2 + 1); b.T.Add(a + 1);
            }
        // Spokes: two swept down toward 4 and 8 o'clock, one at 6; leather with satin inserts and switch pads.
        foreach (float sign in new[] { 1f, -1f })
        {
            Vector3 inner = new Vector3(sign * .05f, -.012f, .014f), outer = new Vector3(sign * (R - .01f) * .97f, -(R - .01f) * .22f, .004f);
            b.Beam(inner, outer, .044f, .016f, leather * 1.4f, .3f);
            b.Beam(inner + new Vector3(0, .012f, -.009f), outer + new Vector3(0, .01f, -.009f), .012f, .004f, satin, .7f);
            b.Box(new Vector3(sign * .095f, -.02f, -.009f), new Vector3(.04f, .028f, .01f), new Color(.05f, .05f, .05f), .4f, 1 | 4 | 8 | 16 | 32);
            for (int k = 0; k < 3; k++) b.Box(new Vector3(sign * (.082f + k * .013f), -.02f, -.0145f), new Vector3(.008f, .008f, .003f), new Color(.75f, .75f, .76f), .5f, 1);
        }
        b.Beam(new Vector3(0, -.045f, .014f), new Vector3(0, -R + .01f, .004f), .05f, .016f, leather * 1.4f, .3f);
        // Rounded airbag boss.
        b.Blob(new Vector3(0, -.006f, .004f), new Vector3(.066f, .052f, .03f), 18, 8, boss, boss * 1.25f, new Rng(1), 0, .3f);
        int n2 = 20;
        for (int i = 0; i < n2; i++)
        {
            float a0 = i * Mathf.PI * 2 / n2, a1 = (i + 1) * Mathf.PI * 2 / n2;
            Vector3 i0 = new Vector3(Mathf.Cos(a0), Mathf.Sin(a0), 0) * .019f, i1 = new Vector3(Mathf.Cos(a1), Mathf.Sin(a1), 0) * .019f;
            Vector3 o0 = i0 * 1.25f, o1 = i1 * 1.25f;
            float z = -.031f;
            b.Quad(new Vector3(i0.x, i0.y, z), new Vector3(o0.x, o0.y, z), new Vector3(o1.x, o1.y, z), new Vector3(i1.x, i1.y, z), satin * 1.2f, .85f);
        }
        b.Rect(-.03f, -.0055f, .03f, .0055f, -.0315f, satin * 1.2f, .85f);
        return ToMeshSimple(b, "Patrol steering wheel");
    }

    static Mesh ColumnMesh()
    {
        var b = new MB();
        b.M = Matrix4x4.TRS(Vector3.zero, Quaternion.Euler(90, 0, 0), Vector3.one); // cylinder along +Z (into dash)
        b.Cyl(new Vector3(0, .02f, 0), .2f, .045f, .06f, 12, new Color(.1f, .1f, .105f), .25f, false);
        b.M = Matrix4x4.identity;
        return ToMeshSimple(b, "Patrol steering column");
    }

    static Material GlowMaterial()
    {
        string path = VehicleFolder + "/Materials/Cluster Backlit.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", Color.white);
        m.SetFloat("_Surface", 0);
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material ArrowMaterial(string name, Color c)
    {
        string path = VehicleFolder + "/Materials/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Unlit")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", c);
        EditorUtility.SetDirty(m);
        return m;
    }

    static Mesh ScreenMesh()
    {
        var b = new MB();
        b.Rect(-.13f, -.08f, .13f, .08f, 0, new Color(.6f, .6f, .62f), 0);       // frame
        b.Rect(-.122f, -.072f, .122f, .072f, -.002f, new Color(.02f, .04f, .07f), 0); // display
        b.Rect(-.122f, .052f, .122f, .072f, -.003f, new Color(.04f, .18f, .32f), 0); // header bar
        b.Quad(new Vector3(-.13f, -.08f, .012f), new Vector3(.13f, -.08f, .012f), new Vector3(.13f, .08f, .012f), new Vector3(-.13f, .08f, .012f), new Color(.05f, .05f, .05f), 0); // back
        return ToMeshSimple(b, "Infotainment display");
    }

    // Twin-dial cluster (tachometer left, speedometer right) with a central digital speed panel.
    static void BuildCluster(Transform root, DrivingSimulator sim, Vector3 c, Vector3 n, float width, StringBuilder log)
    {
        var cluster = new GameObject("Patrol live cluster").transform;
        cluster.SetParent(root, false);
        Vector3 up = Vector3.ProjectOnPlane(Vector3.up, n).normalized;
        cluster.localPosition = c + n * .006f;
        cluster.localRotation = Quaternion.LookRotation(-n, up);
        float s = width / .34f;
        var glow = GlowMaterial();
        float R = .062f * s, dx = .098f * s;

        var face = new MB();
        // Binnacle backing panel.
        face.Rect(-width / 2, -.075f * s, width / 2, .075f * s, .004f, new Color(.015f, .015f, .02f), 0);
        Dial(face, new Vector3(-dx, 0, 0), R, 0, 8, 1, 6.5f, s);
        Dial(face, new Vector3(dx, 0, 0), R, 0, 200, 20, 999, s);
        // Centre digital panel.
        face.Rect(-.034f * s, -.045f * s, .034f * s, .03f * s, -.001f, new Color(.03f, .06f, .09f), 0);
        var faceMesh = ToMeshSimple(face, "Patrol cluster face");
        AddMeshChild(cluster, "Cluster dials", faceMesh, glow);

        Transform Needle(string name, Vector3 at)
        {
            var pivot = new GameObject(name).transform;
            pivot.SetParent(cluster, false);
            pivot.localPosition = at + new Vector3(0, 0, -.004f);
            var nb = new MB();
            nb.Quad(new Vector3(-.0028f * s, -.012f * s, 0), new Vector3(-.0009f * s, R * .9f, 0), new Vector3(.0009f * s, R * .9f, 0), new Vector3(.0028f * s, -.012f * s, 0), new Color(1f, .22f, .08f), 0);
            for (int i = 0; i < 12; i++)
            {
                float a0 = i * Mathf.PI / 6, a1 = (i + 1) * Mathf.PI / 6;
                nb.Tri(new Vector3(0, 0, -.001f), new Vector3(Mathf.Cos(a0), Mathf.Sin(a0), 0) * .008f * s + new Vector3(0, 0, -.001f), new Vector3(Mathf.Cos(a1), Mathf.Sin(a1), 0) * .008f * s + new Vector3(0, 0, -.001f), new Color(.12f, .12f, .13f), 0);
            }
            // Tris above wind clockwise from the driver: flip winding for the cap.
            for (int i = nb.T.Count - 36; i < nb.T.Count; i += 3) { int tmp = nb.T[i + 1]; nb.T[i + 1] = nb.T[i + 2]; nb.T[i + 2] = tmp; }
            AddMeshChild(pivot, name + " mesh", ToMeshSimple(nb, name), glow);
            pivot.localRotation = Quaternion.Euler(0, 0, 120);
            return pivot;
        }
        var speedNeedle = Needle("Speed needle", new Vector3(dx, 0, 0));
        var rpmNeedle = Needle("Rpm needle", new Vector3(-dx, 0, 0));

        TextMesh Label(string name, string text, Vector3 at, float size, Color col, TextAnchor anchor = TextAnchor.MiddleCenter)
        {
            var go = new GameObject(name);
            go.transform.SetParent(cluster, false);
            go.transform.localPosition = at + new Vector3(0, 0, -.003f);
            var tm = go.AddComponent<TextMesh>();
            tm.text = text; tm.fontSize = 64; tm.characterSize = size * s; tm.anchor = anchor; tm.alignment = TextAlignment.Center; tm.color = col;
            return tm;
        }
        // Dial numerals.
        for (int v = 0; v <= 200; v += 40)
        {
            float a = (120 - v / 200f * 240) * Mathf.Deg2Rad;
            Label("Speed " + v, v.ToString(), new Vector3(dx, 0, 0) + new Vector3(-Mathf.Sin(a), Mathf.Cos(a), 0) * R * .68f, .0011f, new Color(.95f, .95f, .95f));
        }
        for (int v = 0; v <= 8; v++)
        {
            float a = (120 - v / 8f * 240) * Mathf.Deg2Rad;
            Label("Rpm " + v, v.ToString(), new Vector3(-dx, 0, 0) + new Vector3(-Mathf.Sin(a), Mathf.Cos(a), 0) * R * .68f, .0011f, v >= 7 ? new Color(1, .3f, .25f) : new Color(.95f, .95f, .95f));
        }
        Label("Speed unit", "km/h", new Vector3(dx, -R * .45f, 0), .0006f, new Color(.7f, .75f, .8f));
        Label("Rpm unit", "x1000 r/min", new Vector3(-dx, -R * .45f, 0), .0005f, new Color(.7f, .75f, .8f));
        var speedText = Label("Digital speed", "0", new Vector3(0, .004f * s, 0), .0036f, Color.white);
        Label("Digital unit", "km/h", new Vector3(0, -.021f * s, 0), .0008f, new Color(.7f, .8f, .9f));
        var gearText = Label("Gear", "D", new Vector3(0, -.036f * s, 0), .0009f, new Color(.4f, .85f, 1f));
        Label("Brand", "PATROL", new Vector3(0, .062f * s, 0), .0006f, new Color(.75f, .75f, .78f));

        // Turn-signal arrows.
        var on = ArrowMaterial("Indicator On", new Color(.2f, 1f, .3f));
        var off = ArrowMaterial("Indicator Off", new Color(.03f, .1f, .04f));
        Renderer Arrow(string name, float sign)
        {
            var ab = new MB();
            float x0 = sign * .018f * s, x1 = sign * .03f * s, y = .045f * s, h = .007f * s;
            Vector3 tip = new Vector3(sign * .036f * s, y, 0);
            if (sign < 0) { ab.Tri(tip, new Vector3(x1, y + h * 1.6f, 0), new Vector3(x1, y - h * 1.6f, 0), Color.white); ab.Rect(x1, y - h * .6f, x0, y + h * .6f, 0, Color.white); }
            else { ab.Tri(tip, new Vector3(x1, y - h * 1.6f, 0), new Vector3(x1, y + h * 1.6f, 0), Color.white); ab.Rect(x0, y - h * .6f, x1, y + h * .6f, 0, Color.white); }
            var go = new GameObject(name);
            go.transform.SetParent(cluster, false);
            go.transform.localPosition = new Vector3(0, 0, -.003f);
            var mesh = ToMeshSimple(ab, name);
            string path = VehicleFolder + "/Processed/" + name.Replace(' ', '_') + ".asset";
            AssetDatabase.DeleteAsset(path); AssetDatabase.CreateAsset(mesh, path);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = off; mr.shadowCastingMode = ShadowCastingMode.Off;
            return mr;
        }
        var left = Arrow("Left indicator", -1);
        var right = Arrow("Right indicator", 1);

        var dash = cluster.gameObject.AddComponent<PatrolDashboard>();
        dash.vehicle = sim.vehicle; dash.simulator = sim;
        dash.speedNeedle = speedNeedle; dash.rpmNeedle = rpmNeedle;
        dash.speedText = speedText; dash.gearText = gearText;
        dash.leftArrow = left; dash.rightArrow = right; dash.arrowOn = on; dash.arrowOff = off;
        var relay = cluster.gameObject.AddComponent<AudioSource>();
        relay.playOnAwake = false; relay.spatialBlend = .6f; relay.volume = .6f;
        dash.relay = relay;
        log.AppendLine("Live cluster: tachometer, speedometer (0-200 km/h), digital km/h, gear D, indicator arrows with relay tick.");
    }

    // Dial face: dark disc, chrome bezel, graduated ticks (major every 'major'), red zone from 'red'.
    static void Dial(MB b, Vector3 c, float R, float min, float max, float major, float red, float s)
    {
        int n = 40;
        for (int i = 0; i < n; i++)
        {
            float a0 = i * Mathf.PI * 2 / n, a1 = (i + 1) * Mathf.PI * 2 / n;
            Vector3 p0 = new Vector3(Mathf.Cos(a0), Mathf.Sin(a0), 0), p1 = new Vector3(Mathf.Cos(a1), Mathf.Sin(a1), 0);
            b.Tri(c, c + p1 * R, c + p0 * R, new Color(.025f, .027f, .033f), 0);
            b.Quad(c + p1 * R + new Vector3(0, 0, -.0015f), c + p1 * (R + .005f * s) + new Vector3(0, 0, -.0015f), c + p0 * (R + .005f * s) + new Vector3(0, 0, -.0015f), c + p0 * R + new Vector3(0, 0, -.0015f), new Color(.72f, .73f, .75f), 0);
        }
        int steps = Mathf.RoundToInt((max - min) / major) * 2;
        for (int k = 0; k <= steps; k++)
        {
            float v = min + k * major / 2;
            float frac = (v - min) / (max - min);
            float a = (120 - frac * 240) * Mathf.Deg2Rad;
            Vector3 dir = new Vector3(-Mathf.Sin(a), Mathf.Cos(a), 0), side = new Vector3(dir.y, -dir.x, 0);
            bool maj = k % 2 == 0;
            float r0 = R * (maj ? .8f : .87f), r1 = R * .95f, w = (maj ? .0016f : .0009f) * s;
            Color col = v >= red ? new Color(1f, .25f, .2f) : new Color(.95f, .95f, .95f);
            Vector3 z = new Vector3(0, 0, -.001f);
            b.Quad(c + dir * r0 - side * w + z, c + dir * r1 - side * w + z, c + dir * r1 + side * w + z, c + dir * r0 + side * w + z, col, 0);
        }
    }
}

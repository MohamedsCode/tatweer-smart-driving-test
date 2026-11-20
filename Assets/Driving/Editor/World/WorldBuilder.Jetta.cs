using System.Collections.Generic;
using System.Linq;
using System.Text;
using Tatweer;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// Driver car: VW Jetta GLI 2025 (Sketchfab "geyges", Sketchfab Standard licence: used inside the app, source files
// not redistributed - the model folder is gitignored). Ported from the GITEXVR setup: hidden parts a driver never
// sees, windows removed, steering wheel turned about its own rim axis (PCA), seat 0.25 m above / 0.62 m behind the
// wheel centre, live cluster laid over the car's digital instrument screen, mirrors on the car's own mirror glass.
// The Patrol visuals are switched off (not deleted), so the change is reversible.
public static partial class WorldBuilder
{
    const string JettaPath = "Assets/Driving/ThirdParty/volkswagen_jetta_gli_2025/scene.gltf";
    const string JettaName = "VW Jetta GLI model";
    static readonly string[] JettaSkip = { "INT_AIRBAGS_6", "BRAKES_130", "INT_TRUNK_96", "Ext_Headlight#Material_Atlas_AO_146", "Ext_Taillight#Material_Atlas_AO_AR_159" };

    static string QaJettaInstall()
    {
        var log = new StringBuilder();
        var sim = Object.FindFirstObjectByType<DrivingSimulator>(); var car = sim.transform;
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(JettaPath);
        if (!prefab) return "Jetta model not found (it is not in git: copy it from the GITEXVR assets).";
        var patrol = car.Find("Nissan Patrol model");
        Bounds patrolB = CarLocalBounds(car, patrol);

        // ---- textures: Quest compression
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Driving/ThirdParty/volkswagen_jetta_gli_2025" }))
        {
            var ti = AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid)) as TextureImporter; if (!ti) continue;
            var a = ti.GetPlatformTextureSettings("Android");
            if (a.overridden && a.maxTextureSize == 1024) continue;
            a.overridden = true; a.maxTextureSize = 1024; a.format = ti.textureType == TextureImporterType.NormalMap ? TextureImporterFormat.ASTC_5x5 : TextureImporterFormat.ASTC_6x6;
            ti.SetPlatformTextureSettings(a); ti.SaveAndReimport();
        }

        // ---- the model
        var old = car.Find(JettaName); if (old) Object.DestroyImmediate(old.gameObject);
        foreach (Transform t in sim.wheel.Cast<Transform>().ToArray()) if (t.name.StartsWith("INT_STEERING_WHEEL")) Object.DestroyImmediate(t.gameObject);   // re-run
        var holder = new GameObject(JettaName).transform; holder.SetParent(car, false);
        var inst = (GameObject)Object.Instantiate(prefab, holder);
        inst.name = "Jetta";
        inst.transform.localRotation = Quaternion.Euler(0, 180, 0);          // imported facing -z
        foreach (var an in inst.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(an);
        int hiddenTris = 0;
        foreach (var t in inst.GetComponentsInChildren<Transform>(true).ToArray())
            if (t && JettaSkip.Contains(t.name)) { hiddenTris += Tris(t); Object.DestroyImmediate(t.gameObject); }
        foreach (var r in inst.GetComponentsInChildren<Renderer>(true).ToArray())
        {
            if (!r) continue;
            bool glass = r.sharedMaterials.Any(m => m && (m.name.StartsWith("Windows") || m.name.StartsWith("Glass_Clear")));
            if (glass) { hiddenTris += Tris(r.transform); Object.DestroyImmediate(r.gameObject); continue; }
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = true;
        }
        // pearl-white paint
        var paintSrc = inst.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).FirstOrDefault(m => m && m.name.StartsWith("Gris_Franela"));
        if (paintSrc)
        {
            string pp = "Assets/Driving/Traffic/Mat_JettaPearl.mat";
            var paint = AssetDatabase.LoadAssetAtPath<Material>(pp);
            if (!paint) { paint = new Material(paintSrc); AssetDatabase.CreateAsset(paint, pp); }
            paint.CopyPropertiesFromMaterial(paintSrc);
            if (paint.HasProperty("baseColorFactor")) paint.SetColor("baseColorFactor", new Color(.93f, .93f, .91f, 1));
            EditorUtility.SetDirty(paint);
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
                r.sharedMaterials = r.sharedMaterials.Select(m => m == paintSrc ? paint : m).ToArray();
        }
        // Tyres on the road at ride height. The raycast springs settle the body where wheels x springRate x
        // compression = mass x g; the road is then this far above the car root (car-local y). Centred on the chassis.
        var vc = car.GetComponent<VehicleController>();
        var body = car.GetComponent<Rigidbody>();
        float roadLocalY = vc && body ? vc.wheelAnchors[0].y - vc.restLength + body.mass * Physics.gravity.magnitude / (vc.wheelAnchors.Length * vc.springRate) : patrolB.min.y;
        Bounds jb = CarLocalBounds(car, holder);
        holder.localPosition = new Vector3(-jb.center.x, roadLocalY - jb.min.y - .006f, patrolB.center.z - jb.center.z);   // 6 mm tyre squash
        jb = CarLocalBounds(car, holder);
        log.AppendLine($"Jetta placed: {jb.size.x:0.00} x {jb.size.y:0.00} x {jb.size.z:0.00} m, hidden {hiddenTris} unseen triangles, visible {Tris(holder)} triangles.");

        // ---- switch the Patrol visuals off
        if (patrol) patrol.gameObject.SetActive(false);
        foreach (var n in new[] { "Hood", "Dashboard", "Dashboard trim", "Roof", "Door", "Red sill", "Wheel" })
            foreach (Transform c in car) if (c.name == n) c.gameObject.SetActive(false);
        var chassis = car.Find("Chassis");
        if (chassis) { var cr = chassis.GetComponent<Renderer>(); if (cr) cr.enabled = false; chassis.localScale = new Vector3(jb.size.x - .2f, chassis.localScale.y, jb.size.z - .08f); chassis.localPosition = new Vector3(0, chassis.localPosition.y, jb.center.z); }

        // ---- steering wheel: the Jetta wheel turns about its own rim axis
        var jWheel = inst.GetComponentsInChildren<Transform>(true).First(t => t.name == "INT_STEERING_WHEEL_43");
        RimFrame(car, jWheel, out var rimCentre, out var rimNormal, out float rimR);
        var column = car.Find("Steering column");
        foreach (var r in column.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
        column.localPosition = rimCentre;
        column.localRotation = Quaternion.LookRotation(rimNormal, Vector3.up);         // +Z into the dash
        sim.wheel.localPosition = Vector3.zero; sim.wheel.localRotation = Quaternion.identity;
        jWheel.SetParent(sim.wheel, true);
        var grab = Object.FindFirstObjectByType<SteeringWheelGrab>();
        if (grab) { grab.column = column; grab.rimRadius = rimR; EditorUtility.SetDirty(grab); }
        log.AppendLine($"Steering wheel: centre {rimCentre:0.000}, axis {rimNormal:0.00}, rim radius {rimR:0.000} m.");

        // ---- seat: eye 0.25 m above and 0.62 m behind the wheel centre
        var origin = sim.head.parent;
        origin.localPosition = new Vector3(rimCentre.x, rimCentre.y + .25f, rimCentre.z - .62f);
        log.AppendLine($"Seat (XR origin) at {origin.localPosition:0.000}.");

        // ---- live cluster in place of the car's static "Welcome" instrument screen
        var cluster = car.Find("Patrol live cluster");
        var ipScreen = inst.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name.StartsWith("Int#IP_Screen_Welcome"));
        if (cluster && ipScreen)
        {
            RimFrame(car, ipScreen, out var sc, out var sn, out _);
            var sb = CarLocalBounds(car, ipScreen);
            cluster.localRotation = Quaternion.identity; cluster.localScale = Vector3.one;
            float unscaledW = CarLocalBounds(car, cluster).size.x;
            float scale = sb.size.x * .97f / Mathf.Max(.05f, unscaledW);
            cluster.localScale = Vector3.one * scale;
            cluster.localRotation = Quaternion.LookRotation(sn, Vector3.up);
            cluster.localPosition = sc - sn * (sb.size.z * .5f + .003f);
            ipScreen.gameObject.SetActive(false);
            foreach (var tx in cluster.GetComponentsInChildren<TMPro.TMP_Text>(true)) if (tx.name == "Brand") { tx.text = "GLI"; EditorUtility.SetDirty(tx); }
            log.AppendLine($"Live cluster replaces the instrument screen at {sc:0.000}, {sb.size.x:0.000} m wide (scale {scale:0.00}).");
        }
        // The route text screen of the old dash is not used: the HUD navigation card carries the route, and the
        // Jetta keeps its own centre display.
        var screen = car.Find("Infotainment screen"); if (screen) screen.gameObject.SetActive(false);

        // ---- mirrors fitted to the car's own mirror glass. The Jetta's glass is part of texture-atlas meshes (one
        // atlas cell per glass); its triangles give the exact outline. The reflecting plane keeps the GITEXVR aim
        // (how a driver would set the mirrors), sits just in front of the real glass, and the outline is projected
        // onto it along the driver's line of sight - so from the seat the reflection fills the glass exactly.
        Vector3 eye = origin.localPosition;
        var mirrorSpecs = new (string name, string atlas, Rect cell, Vector3 seed, Vector3 aim, float convex, int w)[]
        {
            ("Left door mirror", "Ext_Door_FL#Material_Atlas", new Rect(.05f, .90f, .05f, .05f), new Vector3(-.935f, 1.037f, .555f), new Vector3(-.12f, -.04f, -1f), 1.08f, 256),
            ("Right door mirror", "Ext_Door_FR#Material_Atlas", new Rect(.05f, .90f, .05f, .05f), new Vector3(.912f, 1.043f, .563f), new Vector3(.14f, -.04f, -1f), 1.3f, 256),
            ("Interior mirror", "Int#Material_Atlas", new Rect(.90f, .80f, .05f, .05f), new Vector3(-.01f, 1.25f, .415f), new Vector3(0, -.03f, -1f), 1f, 320),
        };
        foreach (var ms in mirrorSpecs)
        {
            var mt = car.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == ms.name); if (!mt) continue;
            var vm = mt.GetComponentInChildren<VehicleMirror>(true); if (!vm) continue;
            var housing = mt.Find("Housing"); if (housing) housing.gameObject.SetActive(false);
            Vector3 seed = ms.seed + holder.localPosition;
            var glassTris = GlassTriangles(car, inst.transform, ms.atlas, ms.cell, seed, eye);
            if (glassTris.Count < 9) { log.AppendLine($"{ms.name}: glass not found ({glassTris.Count / 3} triangles) - left as it was."); continue; }
            Vector3 c = Vector3.zero; foreach (var q in glassTris) c += q; c /= glassTris.Count;
            Vector3 n = ((eye - c).normalized + ms.aim.normalized).normalized;              // towards the driver
            float front = float.MinValue; foreach (var q in glassTris) front = Mathf.Max(front, Vector3.Dot(q - c, n));
            Vector3 planeP = c + n * (Mathf.Max(0, front) + .0015f);
            var proj = new List<Vector3>(glassTris.Count);                                   // outline projected along the eye rays
            foreach (var q in glassTris) { Vector3 dir = q - eye; float t = Vector3.Dot(planeP - eye, n) / Vector3.Dot(dir, n); proj.Add(eye + dir * t); }
            var rot = Quaternion.LookRotation(-n, Vector3.up);                                // local -Z = glass normal (VehicleMirror)
            var inv = Quaternion.Inverse(rot);
            float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
            foreach (var q in proj) { var l = inv * (q - planeP); minX = Mathf.Min(minX, l.x); maxX = Mathf.Max(maxX, l.x); minY = Mathf.Min(minY, l.y); maxY = Mathf.Max(maxY, l.y); }
            Vector3 centre = planeP + rot * new Vector3((minX + maxX) * .5f, (minY + maxY) * .5f, 0);
            var size = new Vector2(maxX - minX, maxY - minY);
            vm.transform.SetPositionAndRotation(car.TransformPoint(centre), car.rotation * rot);
            vm.transform.localScale = Vector3.one;
            vm.glassSize = size; vm.convexity = ms.convex; vm.width = ms.w; vm.height = Mathf.Max(32, Mathf.RoundToInt(ms.w * size.y / size.x / 4f) * 4);
            if (vm.glass)
            {
                var mf = vm.glass.GetComponent<MeshFilter>();
                if (mf) mf.sharedMesh = GlassFromOutline(ms.name, proj, centre, rot, size);
            }
            EditorUtility.SetDirty(vm);
            float tilt = Vector3.Angle(n, PlaneNormal(glassTris, eye));
            log.AppendLine($"{ms.name}: fitted to the car's glass ({glassTris.Count / 3} triangles), {size.x * 100:0.0} x {size.y * 100:0.0} cm at {centre:0.000}, aim {tilt:0.0} deg off the glass plane, RT {vm.width}x{vm.height}.");
        }

        // ---- parts the driver can never see (from the seat or in the mirrors) go on a layer the driver's camera and
        // the mirror cameras skip; the intro miniature (built from the renderers) still shows the whole car.
        int hiddenTrisDriver = 0;
        foreach (var r in inst.GetComponentsInChildren<MeshRenderer>(true))
        {
            string pn = r.transform.parent ? r.transform.parent.name : "";
            bool hide = pn.StartsWith("Rim_BELVEDERE_18_") || pn.StartsWith("Tire_FL") || pn.StartsWith("Tire_FR")
                     || pn.StartsWith("Ext_Body_Exhaust") || pn.StartsWith("Ext_Trunk_Lid_Light") || pn.StartsWith("Int#Carpet_Trunk");
            if (!hide) continue;
            r.gameObject.layer = VehicleMirror.DriverHiddenLayer;
            var mf = r.GetComponent<MeshFilter>(); if (mf && mf.sharedMesh) hiddenTrisDriver += (int)(mf.sharedMesh.GetIndexCount(0) / 3);
        }
        var headCam = sim.head ? sim.head.GetComponent<Camera>() : null;
        if (headCam) { headCam.cullingMask &= ~(1 << VehicleMirror.DriverHiddenLayer); EditorUtility.SetDirty(headCam); }
        log.AppendLine($"Hidden from the driver's view and mirrors: {hiddenTrisDriver} triangles (front wheels, rims, exhaust, trunk lights, trunk carpet).");

        // ---- intro miniature
        var intro = Object.FindFirstObjectByType<IntroSequence>();
        if (intro) { intro.carModel = holder; EditorUtility.SetDirty(intro); }
        AssetDatabase.SaveAssets(); SaveSceneNow();
        return log.ToString();
    }

    static int Tris(Transform t) { int n = 0; foreach (var mf in t.GetComponentsInChildren<MeshFilter>(true)) if (mf.sharedMesh) n += (int)mf.sharedMesh.GetIndexCount(0) / 3 * Mathf.Max(1, mf.sharedMesh.subMeshCount); return n; }

    static Bounds CarLocalBounds(Transform car, Transform t)
    {
        var b = new Bounds(); bool f = false;
        if (!t) return b;
        foreach (var mf in t.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!mf.sharedMesh || !mf.gameObject.activeInHierarchy && t.gameObject.activeSelf) continue;
            var mb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                var c = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                var p = car.InverseTransformPoint(mf.transform.TransformPoint(c));
                if (!f) { b = new Bounds(p, Vector3.zero); f = true; } else b.Encapsulate(p);
            }
        }
        return b;
    }

    // Rim centre / plane normal (pointing into the dash) / radius from the wheel's vertices (PCA, smallest axis).
    static void RimFrame(Transform car, Transform wheel, out Vector3 centre, out Vector3 normal, out float radius)
    {
        var pts = new List<Vector3>();
        foreach (var mf in wheel.GetComponentsInChildren<MeshFilter>(true))
            if (mf.sharedMesh) foreach (var v in mf.sharedMesh.vertices) pts.Add(car.InverseTransformPoint(mf.transform.TransformPoint(v)));
        Vector3 mean = Vector3.zero; foreach (var p in pts) mean += p; mean /= Mathf.Max(1, pts.Count);
        float xx = 0, xy = 0, xz = 0, yy = 0, yz = 0, zz = 0;
        foreach (var p in pts) { var d = p - mean; xx += d.x * d.x; xy += d.x * d.y; xz += d.x * d.z; yy += d.y * d.y; yz += d.y * d.z; zz += d.z * d.z; }
        // smallest eigenvector by inverse-free power iteration on (trace*I - C)
        float tr = xx + yy + zz;
        Vector3 v3 = new Vector3(.1f, .2f, 1f);
        for (int it = 0; it < 80; it++)
        {
            var w = new Vector3((tr - xx) * v3.x - xy * v3.y - xz * v3.z, -xy * v3.x + (tr - yy) * v3.y - yz * v3.z, -xz * v3.x - yz * v3.y + (tr - zz) * v3.z);
            v3 = w.normalized;
        }
        normal = Vector3.Dot(v3, Vector3.forward) < 0 ? -v3 : v3;            // into the dash (forward)
        // centre: midpoint of the extents within the rim plane
        Vector3 u = Vector3.Cross(Vector3.up, normal).normalized, upv = Vector3.Cross(normal, u);
        float minU = float.MaxValue, maxU = float.MinValue, minV = float.MaxValue, maxV = float.MinValue;
        foreach (var p in pts) { var d = p - mean; float a = Vector3.Dot(d, u), b = Vector3.Dot(d, upv); minU = Mathf.Min(minU, a); maxU = Mathf.Max(maxU, a); minV = Mathf.Min(minV, b); maxV = Mathf.Max(maxV, b); }
        centre = mean + u * (minU + maxU) * .5f + upv * (minV + maxV) * .5f;
        radius = Mathf.Max(maxU - minU, maxV - minV) * .5f * .95f;
    }

    // Triangles (car-local, 3 vertices each) of the atlas meshes under 'atlasPrefix' whose centroid UV lies in 'cell',
    // within 0.2 m of 'seed', facing the driver.
    static List<Vector3> GlassTriangles(Transform car, Transform model, string atlasPrefix, Rect cell, Vector3 seed, Vector3 eye)
    {
        var res = new List<Vector3>();
        foreach (var mf in model.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!mf.sharedMesh || !mf.transform.parent || !mf.transform.parent.name.StartsWith(atlasPrefix)) continue;
            var mesh = mf.sharedMesh; var v = mesh.vertices; var uv = mesh.uv; var tr = mesh.triangles;
            if (uv.Length != v.Length) continue;
            var w = new Vector3[v.Length]; for (int i = 0; i < v.Length; i++) w[i] = car.InverseTransformPoint(mf.transform.TransformPoint(v[i]));
            for (int t = 0; t < tr.Length; t += 3)
            {
                Vector3 a = w[tr[t]], b = w[tr[t + 1]], c = w[tr[t + 2]], cen = (a + b + c) / 3f;
                if ((cen - seed).sqrMagnitude > .04f) continue;
                var u = (uv[tr[t]] + uv[tr[t + 1]] + uv[tr[t + 2]]) / 3f;
                if (!cell.Contains(u)) continue;
                var nrm = Vector3.Cross(b - a, c - a); if (nrm.sqrMagnitude < 1e-12f) continue;
                if (Mathf.Abs(Vector3.Dot(nrm.normalized, (eye - cen).normalized)) < .6f) continue;
                res.Add(a); res.Add(b); res.Add(c);
            }
        }
        return res;
    }

    static Vector3 PlaneNormal(List<Vector3> tris, Vector3 eye)
    {
        Vector3 n = Vector3.zero;
        for (int i = 0; i < tris.Count; i += 3) { var x = Vector3.Cross(tris[i + 1] - tris[i], tris[i + 2] - tris[i]); if (Vector3.Dot(x, eye - tris[i]) < 0) x = -x; n += x; }
        return n.normalized;
    }

    // Mirror glass mesh from the projected outline triangles, in the VehicleMirror's local frame (glass at z = 0,
    // facing -Z). UVs follow the mirror shader's convention: u = 0.5 - x / width, v = 0.5 + y / height.
    static Mesh GlassFromOutline(string name, List<Vector3> proj, Vector3 centre, Quaternion rot, Vector2 size)
    {
        string path = $"Assets/Driving/Vehicle/Processed/Jetta_{name.Replace(' ', '_')}_glass.asset";
        var inv = Quaternion.Inverse(rot);
        var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var idx = new List<int>();
        for (int i = 0; i < proj.Count; i += 3)
        {
            var l0 = inv * (proj[i] - centre); var l1 = inv * (proj[i + 1] - centre); var l2 = inv * (proj[i + 2] - centre);
            l0.z = l1.z = l2.z = 0;
            if (Vector3.Cross(l1 - l0, l2 - l0).z > 0) { var tmp = l1; l1 = l2; l2 = tmp; }          // wind to face -Z
            foreach (var l in new[] { l0, l1, l2 }) { idx.Add(verts.Count); verts.Add(l); uvs.Add(new Vector2(.5f - l.x / size.x, .5f + l.y / size.y)); }
        }
        var m = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        bool create = !m; if (create) m = new Mesh();
        m.Clear(); m.name = "Jetta " + name + " glass";
        m.SetVertices(verts); m.SetUVs(0, uvs); m.SetTriangles(idx, 0);
        m.SetNormals(Enumerable.Repeat(Vector3.back, verts.Count).ToList());
        m.RecalculateBounds();
        if (create) AssetDatabase.CreateAsset(m, path); else EditorUtility.SetDirty(m);
        return m;
    }

}

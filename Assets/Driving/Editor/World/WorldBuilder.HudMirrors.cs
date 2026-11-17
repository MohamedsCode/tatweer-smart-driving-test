using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DesertDrive;
using DesertDrive.RoadRules;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// Head-up speed-limit display, 120 km/h top speed, and efficient functional mirrors for the Patrol.
public static partial class WorldBuilder
{
    static string CarHudMirrors()
    {
        var log = new StringBuilder();
        var sim = (DrivingSimulator)FindDriver();
        var root = sim.transform;
        var dash = sim.GetComponentInChildren<PatrolDashboard>(true);
        var cam = sim.head ? sim.head.GetComponent<Camera>() : Camera.main;

        // ---------------------------------------------------------------- top speed
        var cfg = AssetDatabase.LoadAssetAtPath<RoadRulesConfig>(RulesFolder + "/RoadRulesConfig.asset");
        if (cfg) { cfg.vehicleMaxSpeedKmh = 120; EditorUtility.SetDirty(cfg); }
        sim.maxSpeed = 120;
        EditorUtility.SetDirty(sim);
        log.AppendLine("Vehicle top speed set to 120 km/h (speed-sensitive steering above ~43 km/h).");

        // ---------------------------------------------------------------- HUD speed limit (top-left of view)
        if (dash)
        {
            foreach (var n in new[] { "Speed limit roundel", "Overspeed lamp" })
            { var t = dash.transform.Find(n); if (t) Object.DestroyImmediate(t.gameObject); }
            var oldHud = cam.transform.Find("HUD speed limit"); if (oldHud) Object.DestroyImmediate(oldHud.gameObject);
            var glow = AssetDatabase.LoadAssetAtPath<Material>(VehicleFolder + "/Materials/Cluster Backlit.mat");
            var mats = LampMaterials();
            var hud = new GameObject("HUD speed limit").transform;
            hud.SetParent(cam.transform, false);
            // 0.5 m ahead, up and to the left (about 19 deg left, 13 deg up): in front of all cockpit geometry, outside the road view.
            hud.localPosition = new Vector3(-.17f, .115f, .5f);
            hud.localRotation = Quaternion.identity;
            var rb = new MB();
            Disc(rb, Vector3.zero, .03f, new Color(.86f, .06f, .07f), 32);
            Disc(rb, new Vector3(0, 0, -.0006f), .0235f, Color.white, 32);
            EnsureFolder(VehicleFolder + "/Processed");
            var roundelMesh = ToMeshSimple(rb, "HUD speed limit roundel");
            AssetDatabase.DeleteAsset(VehicleFolder + "/Processed/HUD_roundel.asset");
            AssetDatabase.CreateAsset(roundelMesh, VehicleFolder + "/Processed/HUD_roundel.asset");
            var roundel = new GameObject("Roundel"); roundel.transform.SetParent(hud, false);
            roundel.AddComponent<MeshFilter>().sharedMesh = roundelMesh;
            var rmr = roundel.AddComponent<MeshRenderer>(); rmr.sharedMaterial = glow; rmr.shadowCastingMode = ShadowCastingMode.Off;
            var tg = new GameObject("Limit value"); tg.transform.SetParent(roundel.transform, false); tg.transform.localPosition = new Vector3(0, .001f, -.0012f);
            var tm = tg.AddComponent<TextMesh>(); tm.fontSize = 96; tm.characterSize = .0016f; tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center; tm.color = new Color(.04f, .04f, .04f); tm.fontStyle = FontStyle.Bold; tm.text = "40";
            // Halo behind the roundel: amber when over the limit, red when it persists (hidden when legal).
            var hb = new MB(); Disc(hb, Vector3.zero, .037f, Color.white, 32);
            var haloMesh = ToMeshSimple(hb, "HUD overspeed halo");
            AssetDatabase.DeleteAsset(VehicleFolder + "/Processed/HUD_halo.asset");
            AssetDatabase.CreateAsset(haloMesh, VehicleFolder + "/Processed/HUD_halo.asset");
            var halo = new GameObject("Overspeed halo"); halo.transform.SetParent(hud, false); halo.transform.localPosition = new Vector3(0, 0, .002f);
            halo.AddComponent<MeshFilter>().sharedMesh = haloMesh;
            var hmr = halo.AddComponent<MeshRenderer>(); hmr.sharedMaterial = mats["AmberOn"]; hmr.enabled = false; hmr.shadowCastingMode = ShadowCastingMode.Off;
            dash.limitRoundel = roundel; dash.limitText = tm;
            dash.overspeedLamp = hmr; dash.lampAmber = mats["AmberOn"]; dash.lampRed = mats["RedOn"]; dash.lampOff = mats["Black"];
            EditorUtility.SetDirty(dash);
            log.AppendLine("Speed limit moved from the cluster to a head-up roundel at the top-left of the view (0.5 m, ~19 deg left / 13 deg up).");
        }

        // ---------------------------------------------------------------- mirrors
        var model = root.Find(ModelName);
        if (!model) throw new System.InvalidOperationException("Patrol model missing - run car-install first.");
        foreach (var n in new[] { "Rear mirror camera", "Mirror surfaces" }) { var t = root.Find(n); if (t) Object.DestroyImmediate(t.gameObject); }
        var oldSys = root.GetComponent<RearMirrorSystem>(); if (oldSys) Object.DestroyImmediate(oldSys);

        var glassPts = new List<Vector3>();
        foreach (var mf in model.GetComponentsInChildren<MeshFilter>(true))
        {
            var mr = mf.GetComponent<MeshRenderer>(); var mesh = mf.sharedMesh;
            var m2r = root.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            var v = mesh.vertices;
            for (int s = 0; s < mesh.subMeshCount && s < mr.sharedMaterials.Length; s++)
                if (mr.sharedMaterials[s] && mr.sharedMaterials[s].name == Finishes["Mirror"].Key)
                    foreach (int i in mesh.GetIndices(s).Distinct()) glassPts.Add(m2r.MultiplyPoint3x4(v[i]));
        }
        Vector3 eye = cam.transform.parent.localPosition;
        // Door mirrors: take the driver-side glass, then find the passenger-side glass at the mirrored position
        // (other chrome/mirror-finished parts further forward are excluded).
        var leftAll = glassPts.Where(p => p.x < -.6f).ToList();
        Vector3 lc = leftAll.Count > 0 ? leftAll.Aggregate(Vector3.zero, (a, b) => a + b) / leftAll.Count : new Vector3(-1, 1.55f, .65f);
        var left = leftAll.Where(p => Vector3.Distance(p, lc) < .35f).ToList();
        Vector3 rc0 = new Vector3(-lc.x, lc.y, lc.z);
        var clusters = new Dictionary<string, List<Vector3>> {
            { "Left door mirror", left },
            { "Interior mirror", glassPts.Where(p => Mathf.Abs(p.x) <= .6f).ToList() },
            { "Right door mirror", glassPts.Where(p => p.x > .6f && Vector3.Distance(p, rc0) < .35f).ToList() } };
        // Horizontal crop of the (mirrored) rear image each mirror shows: [start, end] in 0..1, left to right.
        var crops = new Dictionary<string, Vector2> { { "Left door mirror", new Vector2(0f, .4f) }, { "Interior mirror", new Vector2(.28f, .72f) }, { "Right door mirror", new Vector2(.6f, 1f) } };

        var camGo = new GameObject("Rear mirror camera");
        camGo.transform.SetParent(root, false);
        camGo.transform.localPosition = new Vector3(0, 1.75f, -2.95f);   // just behind the tailgate/spare wheel, above the bumper
        camGo.transform.localRotation = Quaternion.Euler(4, 180, 0);
        var rc = camGo.AddComponent<Camera>();
        rc.fieldOfView = 34; rc.nearClipPlane = .3f; rc.farClipPlane = 220; rc.depth = -10;
        rc.clearFlags = CameraClearFlags.Skybox;
        rc.stereoTargetEye = StereoTargetEyeMask.None;
        rc.enabled = false;

        var surfaces = new GameObject("Mirror surfaces").transform;
        surfaces.SetParent(root, false);
        var renderers = new List<Renderer>();
        EnsureFolder(VehicleFolder + "/Materials/Mirrors");
        const float imgW = 512, imgH = 160;
        foreach (var kv in clusters)
        {
            if (kv.Value.Count < 4) { log.AppendLine($"{kv.Key}: no glass found"); continue; }
            Vector3 n = PlaneNormal(kv.Value, out Vector3 c);
            if (Vector3.Dot(n, eye - c) < 0) n = -n;               // face the driver
            Vector3 view = -n;
            Vector3 r = Vector3.Cross(Vector3.up, view).normalized, u = Vector3.Cross(view, r).normalized;
            float w = (kv.Value.Max(p => Vector3.Dot(p - c, r)) - kv.Value.Min(p => Vector3.Dot(p - c, r))) * .94f;
            float h = (kv.Value.Max(p => Vector3.Dot(p - c, u)) - kv.Value.Min(p => Vector3.Dot(p - c, u))) * .9f;
            Vector3 cc = c + n * .006f;
            var mesh = new Mesh { name = kv.Key + " surface" };
            mesh.vertices = new[] { cc - r * w / 2 - u * h / 2, cc - r * w / 2 + u * h / 2, cc + r * w / 2 + u * h / 2, cc + r * w / 2 - u * h / 2 };
            mesh.uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            string mp = VehicleFolder + "/Processed/" + kv.Key.Replace(' ', '_') + ".asset";
            AssetDatabase.DeleteAsset(mp); AssetDatabase.CreateAsset(mesh, mp);
            // Crop: horizontally flipped (mirror image) and vertically sized to the mirror's aspect ratio.
            var crop = crops[kv.Key];
            float cw = crop.y - crop.x;
            float hFrac = Mathf.Clamp01(cw * imgW / Mathf.Max(w / Mathf.Max(h, .01f), .5f) / imgH);
            string matPath = VehicleFolder + "/Materials/Mirrors/" + kv.Key + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (!mat) { mat = new Material(Shader.Find("Universal Render Pipeline/Unlit")); AssetDatabase.CreateAsset(mat, matPath); }
            mat.SetColor("_BaseColor", new Color(.88f, .9f, .92f));
            mat.SetTextureScale("_BaseMap", new Vector2(-cw, hFrac));
            mat.SetTextureOffset("_BaseMap", new Vector2(1 - crop.x, .52f - hFrac / 2));
            EditorUtility.SetDirty(mat);
            var go = new GameObject(kv.Key); go.transform.SetParent(surfaces, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
            renderers.Add(mr);
            log.AppendLine($"{kv.Key}: {w * 100:0} x {h * 100:0} cm at {c.ToString("F2")}, showing {crop.x:0.00}-{crop.y:0.00} of the rear image");
        }
        var sys = root.gameObject.AddComponent<RearMirrorSystem>();
        sys.rearCamera = rc; sys.mirrorSurfaces = renderers.ToArray();
        log.AppendLine("Mirrors: one 512x160 rear camera at 36 Hz (no shadows/MSAA/post, 220 m far clip, LOD bias 0.45) shared by all three mirrors.");

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
        return log.ToString();
    }

    static string SkyOnly()
    {
        Atmosphere();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
        return "Sky regenerated (" + RenderSettings.skybox.name + "), fog colour " + RenderSettings.fogColor;
    }

    static string HudCapture()
    {
        var cam = Camera.main;
        var car = FindDriver().transform;
        Vector3 eye = cam.transform.position;
        // Render through the real camera so head-attached objects (HUD) appear as the driver sees them.
        var rt = new RenderTexture(1600, 1000, 24) { antiAliasing = 4 };
        var prevT = cam.targetTexture; float prevFov = cam.fieldOfView;
        cam.fieldOfView = 70; cam.targetTexture = rt;
        cam.Render(); cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(1600, 1000, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1600, 1000), 0, 0); tex.Apply();
        RenderTexture.active = null; cam.targetTexture = prevT; cam.fieldOfView = prevFov;
        Directory.CreateDirectory(RulesReviewDir);
        File.WriteAllBytes(RulesReviewDir + "/10-driver-view-hud.png", tex.EncodeToPNG());
        Object.DestroyImmediate(tex); rt.Release(); Object.DestroyImmediate(rt);
        // Mirror check: render the rear camera once and show the mirrors from the driver's eye looking left/up.
        var sys = car.GetComponent<RearMirrorSystem>();
        if (sys && sys.rearCamera)
        {
            var mrt = new RenderTexture(512, 160, 16);
            sys.rearCamera.targetTexture = mrt; sys.rearCamera.Render();
            var block = new MaterialPropertyBlock();
            foreach (var r in sys.mirrorSurfaces) { r.GetPropertyBlock(block); block.SetTexture("_BaseMap", mrt); r.SetPropertyBlock(block); }
            Shot("../RoadRules/11-interior-mirror", eye, eye + car.forward * 1 + car.right * .45f + Vector3.up * .32f, 60);
            Shot("../RoadRules/12-left-mirror", eye, eye + car.forward * 1 - car.right * 1.0f - Vector3.up * .15f, 60);
            Shot("../RoadRules/13-right-mirror", eye, eye + car.forward * 1 + car.right * 1.45f - Vector3.up * .2f, 60);
            foreach (var r in sys.mirrorSurfaces) r.SetPropertyBlock(null);
            sys.rearCamera.targetTexture = null; mrt.Release(); Object.DestroyImmediate(mrt);
        }
        Shot("../RoadRules/14-sky", eye + Vector3.up * 3, eye + Vector3.up * 3 + car.forward * 50 + Vector3.up * 18, 80);
        return "HUD/mirror/sky views captured.";
    }
}

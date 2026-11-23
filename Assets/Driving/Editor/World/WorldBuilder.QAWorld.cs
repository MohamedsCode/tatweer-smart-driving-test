using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Tatweer;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

// Phase 7: environment / vehicle fixes.
public static partial class WorldBuilder
{
    static string QaOp5(string op)
    {
        switch (op)
        {
            case "qa-seat-probe": return QaSeat(false);
            case "qa-seat-move": return QaSeat(true);
            case "qa-voice-install": return QaVoiceInstall();
            case "qa-voice-verify": return QaVoiceVerify();
            case "qa-tutorial-install": return QaTutorialInstall();
            case "qa-immersion-install": return QaImmersionInstall();
            case "qa-traffic-install": return QaTrafficInstall();
            case "qa-branding-install": return QaBrandingInstall();
            case "qa-lane-markings": return QaLaneMarkings();
            case "qa-road-capture": return QaRoadCapture();
            case "qa-materials-cc0": return QaMaterialsCC0();
            case "qa-signal-fix": return QaSignalFix();
            case "qa-signal-capture": return QaSignalCapture();
            case "qa-widen-collectors": return QaWidenCollectors();
            case "qa-widen-fixups": return QaWidenFixups();
            case "qa-crossing-recenter": return QaCrossingRecenter();
            case "qa-ped-skin": return QaPedSkin();
            case "qa-jetta-install": return QaJettaInstall();
            case "qa-world-text": return QaWorldText();
            case "qa-kit-info": return QaKitInfo();
            case "qa-shots": return QaShots();
            case "qa-sky": return QaSky();
            case "qa-perf-car": return QaPerfCar();
            case "qa-car-merge": return QaCarMerge();
            case "qa-foveation": return QaFoveation();
            case "qa-ui-install": return QaUiInstall();
            case "qa-apk": return QaApk();
            case "qa-sign-inventory": return QaSignInventory();
            case "qa-sign-kit": return QaSignKit();
            case "qa-sign-audit": return QaSignAudit();
            case "qa-sign-fix": return QaSignFix();
            case "qa-max-speed": return QaMaxSpeed();
            case "qa-arms-install": return QaArmsInstall();
            case "qa-cluster-fix": return QaClusterFix();
            case "qa-gltf-report": return QaGltfReport();
            case "qa-mesh-audit": return QaMeshAudit();
            case "qa-mesh-cull": return QaMeshCull();
            case "qa-mesh-cull-keepall": return QaMeshCullKeepAll();
            case "qa-mesh-cull-invert": return QaMeshCullInvert();
            case "qa-car-unmerge": return QaCarUnmerge();
            case "qa-signal-polish": return QaSignalPolish();
            case "qa-signal-preview": return QaSignalPreview();
            case "qa-traffic-v2": return QaTrafficV2();
            default: return null;
        }
    }

    // Driver's seat volume (car-local): seat column centred on the steering column, cushion to headrest.
    static readonly Bounds DriverSeatBox = new Bounds(new Vector3(-.52f, 1.17f, .0f), new Vector3(.66f, 1.44f, .8f));   // search volume (reporting)
    // Seatback, headrest, headrest posts, inboard trim: whole pieces inside the seat column (excludes door trim at x < -0.80).
    static readonly Bounds SeatBackColumn = new Bounds(new Vector3(-.52f, 1.22f, -.03f), new Vector3(.56f, 1.34f, .62f));
    const float SeatShiftBack = .38f;   // metres toward the rear (-Z)

    // The seat is merged into the model's combined meshes. Find whole connected pieces (shared vertices)
    // lying inside the driver's seat volume, and translate only those vertices backward.
    static string QaSeat(bool apply)
    {
        var sim = (DrivingSimulator)FindDriver();
        var root = sim.transform; var model = root.Find(ModelName);
        var sb = new StringBuilder();
        Vector3 eye = sim.head.parent.localPosition;
        sb.AppendLine($"Eye (camera origin) {eye.ToString("F3")} car-local; seat box centre {DriverSeatBox.center.ToString("F2")} size {DriverSeatBox.size.ToString("F2")}");
        int movedPieces = 0, movedVerts = 0;
        var seatTrisWorld = new List<Vector3>();   // seat triangles (world, after the move when applying) for the clearance test
        foreach (var mf in model.GetComponentsInChildren<MeshFilter>(true))
        {
            var mesh = mf.sharedMesh; var mr = mf.GetComponent<MeshRenderer>(); if (!mesh || !mr) continue;
            var m2r = root.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            var r2m = m2r.inverse;
            var v = mesh.vertices;
            var lv = v.Select(p => m2r.MultiplyPoint3x4(p)).ToArray();
            // union-find over vertices; also weld coincident positions so split normals/UV seams join
            var parent = Enumerable.Range(0, v.Length).ToArray();
            int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            void Union(int a, int b) { a = Find(a); b = Find(b); if (a != b) parent[a] = b; }
            var weld = new Dictionary<Vector3Int, int>();
            for (int i = 0; i < v.Length; i++)
            {
                var k = new Vector3Int(Mathf.RoundToInt(lv[i].x * 2000), Mathf.RoundToInt(lv[i].y * 2000), Mathf.RoundToInt(lv[i].z * 2000));
                if (weld.TryGetValue(k, out int j)) Union(i, j); else weld[k] = i;
            }
            var triSub = new List<(int a, int b, int c, int sub)>();
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var idx = mesh.GetIndices(s);
                for (int t = 0; t < idx.Length; t += 3) { Union(idx[t], idx[t + 1]); Union(idx[t], idx[t + 2]); triSub.Add((idx[t], idx[t + 1], idx[t + 2], s)); }
            }
            var comps = new Dictionary<int, List<int>>();
            for (int i = 0; i < v.Length; i++) { int r = Find(i); if (!comps.TryGetValue(r, out var l)) comps[r] = l = new List<int>(); l.Add(i); }
            var triCount = new Dictionary<int, int>(); var subOf = new Dictionary<int, HashSet<string>>();
            foreach (var t in triSub)
            {
                int r = Find(t.a); triCount[r] = triCount.TryGetValue(r, out int n) ? n + 1 : 1;
                if (!subOf.TryGetValue(r, out var hs)) subOf[r] = hs = new HashSet<string>();
                hs.Add(mr.sharedMaterials[Mathf.Min(t.sub, mr.sharedMaterials.Length - 1)].name.Replace("Patrol ", ""));
            }
            var moveSet = new HashSet<int>();
            foreach (var kv in comps)
            {
                if (!triCount.ContainsKey(kv.Key)) continue;
                var b = new Bounds(lv[kv.Value[0]], Vector3.zero); foreach (int i in kv.Value) b.Encapsulate(lv[i]);
                int inside = kv.Value.Count(i => DriverSeatBox.Contains(lv[i]));
                float frac = inside / (float)kv.Value.Count;
                if (frac < .2f || triCount[kv.Key] < 4) continue;
                // Seat envelope: x -0.87..-0.19 (inboard of the door trim), y 0.6..1.9, z -0.22..0.65.
                // Parts above cushion height (backrest, headrest) must lie behind z 0.2 (excludes column/dash parts);
                // pieces entirely at the door side (max x < -0.77: door panel, belt, pillar trim) stay with the body.
                bool inEnvelope = b.min.x > -.87f && b.max.x < -.19f && b.min.y > .6f && b.max.y < 1.9f && b.min.z > -.22f && b.max.z < .65f;
                bool upperOk = b.max.y <= 1.1f || b.max.z < .2f;
                bool doorSide = b.max.x < -.77f;
                bool seat = inEnvelope && upperOk && !doorSide && kv.Value.Count < 2000;
                sb.AppendLine($"{(seat ? "SEAT " : "     ")}{mf.name} piece: {triCount[kv.Key]} tris, {kv.Value.Count} verts, {frac * 100:0}% inside, bounds min {b.min.ToString("F2")} max {b.max.ToString("F2")} [{string.Join(",", subOf[kv.Key])}]");
                if (seat) foreach (int i in kv.Value) moveSet.Add(i);
            }
            Vector3 shift = apply ? new Vector3(0, 0, -SeatShiftBack) : Vector3.zero;
            foreach (var t in triSub)
                if (moveSet.Contains(t.a))
                    foreach (int i in new[] { t.a, t.b, t.c }) seatTrisWorld.Add(root.TransformPoint(lv[i] + shift));
            if (!apply || moveSet.Count == 0) continue;
            var mesh2 = Object.Instantiate(mesh); mesh2.name = mesh.name.Replace("(Clone)", "");
            var nv = mesh2.vertices;
            foreach (int i in moveSet) nv[i] = r2m.MultiplyPoint3x4(lv[i] + new Vector3(0, 0, -SeatShiftBack));
            mesh2.vertices = nv; mesh2.RecalculateBounds();
            string path = VehicleFolder + "/Processed/" + mf.name.Replace('#', '_').Replace(' ', '_') + "_seat.asset";
            AssetDatabase.DeleteAsset(path); AssetDatabase.CreateAsset(mesh2, path);
            mf.sharedMesh = mesh2;
            movedVerts += moveSet.Count; movedPieces++;
        }
        // Head clearance: a 0.10 m head sphere at the eye moved back 0..0.30 m, leaning +-6 cm sideways / +-5 cm up-down.
        var probe = new GameObject("seat clearance probe");
        var pm = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        pm.SetVertices(seatTrisWorld); pm.SetTriangles(Enumerable.Range(0, seatTrisWorld.Count).ToArray(), 0);
        var mc = probe.AddComponent<MeshCollider>(); mc.sharedMesh = pm;
        Physics.SyncTransforms();
        float clearBack = -1;
        for (float d = 0; d <= .301f; d += .025f)
        {
            bool hit = false;
            foreach (var o in new[] { Vector3.zero, new Vector3(.06f, 0, 0), new Vector3(-.06f, 0, 0), new Vector3(0, .05f, 0), new Vector3(0, -.05f, 0) })
            {
                Vector3 c = root.TransformPoint(eye + o + new Vector3(0, 0, -d));
                foreach (var h in Physics.OverlapSphere(c, .10f)) if (h == mc) hit = true;
            }
            if (hit) break;
            clearBack = d;
        }
        Object.DestroyImmediate(probe);
        sb.AppendLine(clearBack < 0 ? "Head sphere already intersects the seat at the resting eye position."
                                    : $"Head (0.10 m sphere, +-6 cm lean) can move back {clearBack * 100:0} cm before touching the seat{(clearBack >= .3f ? " (or more)" : "")}.");
        if (apply)
        {
            sb.AppendLine($"Moved driver seat pieces back {SeatShiftBack:0.00} m ({movedVerts} vertices in {movedPieces} meshes). Camera, wheel, dashboard and mirrors untouched.");
            SaveSceneNow();
            File.WriteAllText(QaDir + "/seat-move.txt", sb.ToString());
        }
        return sb.ToString();
    }

    // ------------------------------------------------------------------ instructor voice (Piper en_GB-cori-high, see Tools/Voice)
    const string VoiceRoot = "Assets/Driving/Resources/Voice";
    const string VoiceStaging = "../tts_work/out";          // generated by Tools/Voice/generate_voice.py

    // Every clip the runtime loads by name (DrivingSimulator.Say, InstructionManager.Play, InstructorWarningManager.Warn).
    static readonly string[] VoiceIds =
    {
        "welcome",
        "Instructions/intro", "Instructions/instr1", "Instructions/instr2", "Instructions/instr3", "Instructions/instr4", "Instructions/instr5",
        "Instructions/instr_success", "Instructions/instr_fail", "Instructions/instr_reroute", "Instructions/results_pass", "Instructions/results_fail",
        "Rules/collision", "Rules/lane_indicate", "Rules/lane_side", "Rules/lane_solid", "Rules/lane_stay", "Rules/ped_ahead", "Rules/ped_contact",
        "Rules/ped_failyield", "Rules/ped_giveway", "Rules/ped_slow", "Rules/speed_l1", "Rules/speed_l2", "Rules/stop_ahead", "Rules/stop_complete",
        "Rules/stop_good", "Rules/stop_violation", "Rules/tl_ahead", "Rules/tl_amber", "Rules/tl_red_stop", "Rules/tl_red_violation", "Rules/tl_wait_green",
    };

    static string QaVoiceInstall()
    {
        var sb = new StringBuilder();
        string staging = Path.GetFullPath(VoiceStaging);
        foreach (var id in VoiceIds) if (!File.Exists(Path.Combine(staging, id + ".ogg"))) throw new FileNotFoundException("Missing generated clip " + id);
        // Old SAPI recordings (backed up outside the project) are removed so each id resolves to exactly one clip.
        int removed = 0;
        foreach (var guid in AssetDatabase.FindAssets("t:AudioClip", new[] { VoiceRoot }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (path.EndsWith(".wav")) { AssetDatabase.DeleteAsset(path); removed++; }
        }
        foreach (var id in VoiceIds)
        {
            string dst = VoiceRoot + "/" + id + ".ogg";
            Directory.CreateDirectory(Path.GetDirectoryName(dst));
            File.Copy(Path.Combine(staging, id + ".ogg"), dst, true);
        }
        AssetDatabase.Refresh();
        foreach (var id in VoiceIds)
        {
            var imp = (AudioImporter)AssetImporter.GetAtPath(VoiceRoot + "/" + id + ".ogg");
            imp.forceToMono = true; imp.loadInBackground = false;
            var set = new AudioImporterSampleSettings
            {
                loadType = AudioClipLoadType.DecompressOnLoad, compressionFormat = AudioCompressionFormat.Vorbis,
                quality = .5f, sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate, preloadAudioData = true,
            };
            imp.defaultSampleSettings = set;
            imp.SetOverrideSampleSettings("Android", set);
            imp.SaveAndReimport();
        }
        sb.AppendLine($"Removed {removed} old SAPI .wav clips; installed {VoiceIds.Length} Piper (en_GB-cori-high) mono OGG clips, Vorbis q0.5, 22.05 kHz, decompress on load.");
        return sb.ToString() + QaVoiceVerify();
    }

    static string QaVoiceVerify()
    {
        var sb = new StringBuilder();
        int missing = 0; long bytes = 0; float total = 0;
        foreach (var id in VoiceIds)
        {
            var clip = Resources.Load<AudioClip>("Voice/" + id);
            string path = clip ? AssetDatabase.GetAssetPath(clip) : "";
            if (!clip) { missing++; sb.AppendLine("MISSING " + id); continue; }
            total += clip.length; bytes += new FileInfo(path).Length;
            if (!path.EndsWith(".ogg") || clip.channels != 1) sb.AppendLine($"UNEXPECTED {id}: {path} channels {clip.channels}");
        }
        var stray = AssetDatabase.FindAssets("t:AudioClip", new[] { VoiceRoot }).Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => !VoiceIds.Any(id => p == VoiceRoot + "/" + id + ".ogg")).ToList();
        foreach (var p in stray) sb.AppendLine("UNREFERENCED " + p);
        var route = AssetDatabase.LoadAssetAtPath<InstructionRoute>("Assets/Driving/Instructions/FiveInstructionRoute.asset");
        if (route)
        {
            foreach (var st in route.steps) if (!Resources.Load<AudioClip>("Voice/Instructions/" + st.voiceId)) { missing++; sb.AppendLine("MISSING route step clip " + st.voiceId); }
            if (!Resources.Load<AudioClip>("Voice/Instructions/" + route.introVoiceId)) { missing++; sb.AppendLine("MISSING intro " + route.introVoiceId); }
        }
        sb.Insert(0, $"Voice verify: {VoiceIds.Length - missing}/{VoiceIds.Length} clips load, {stray.Count} unreferenced, {total:0.0} s total speech, {bytes / 1024f:0} KB on disk." + (char)10);
        File.WriteAllText(QaDir + "/voice-verify.txt", sb.ToString());
        return sb.ToString();
    }

    // ------------------------------------------------------------------ controller tutorial (Meta Quest 2 Touch models)
    static string QaTutorialInstall()
    {
        const string dir = "Assets/Driving/Tutorial/Controllers";
        var texPath = dir + "/OculusTouchForQuest2_AlbedoRoughness.tga";
        var ti = (TextureImporter)AssetImporter.GetAtPath(texPath);
        ti.maxTextureSize = 1024; ti.sRGBTexture = true; ti.mipmapEnabled = true; ti.alphaSource = TextureImporterAlphaSource.None;
        ti.textureCompression = TextureImporterCompression.Compressed;
        ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Android", overridden = true, maxTextureSize = 1024, format = TextureImporterFormat.ASTC_6x6 });
        ti.SaveAndReimport();
        foreach (var side in new[] { "Left", "Right" })
        {
            var mi = (ModelImporter)AssetImporter.GetAtPath(dir + "/OculusTouchForQuest2_" + side + ".fbx");
            mi.materialImportMode = ModelImporterMaterialImportMode.None; mi.importAnimation = false; mi.importCameras = false; mi.importLights = false;
            mi.SaveAndReimport();
        }
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
        string matPath = dir + "/Quest2 Controller.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (!mat) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, matPath); }
        mat.SetTexture("_BaseMap", tex); mat.SetColor("_BaseColor", Color.white); mat.SetFloat("_Smoothness", .45f); mat.SetFloat("_Metallic", 0);
        mat.EnableKeyword("_EMISSION"); mat.SetTexture("_EmissionMap", tex); mat.SetColor("_EmissionColor", new Color(.32f, .32f, .32f));
        mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);

        var sim = (DrivingSimulator)FindDriver();
        var root = GameObject.Find("XR Experience");
        var tut = root.GetComponent<ControllerTutorial>(); if (!tut) tut = root.AddComponent<ControllerTutorial>();
        tut.simulator = sim;
        tut.leftControllerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(dir + "/OculusTouchForQuest2_Left.fbx");
        tut.rightControllerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(dir + "/OculusTouchForQuest2_Right.fbx");
        tut.controllerMaterial = mat;
        var wheelMf = sim.wheel.GetComponentInChildren<MeshFilter>();
        if (wheelMf) { tut.steeringWheelMesh = wheelMf.sharedMesh; tut.steeringWheelMaterial = wheelMf.GetComponent<MeshRenderer>().sharedMaterial; }
        EditorUtility.SetDirty(tut);
        SaveSceneNow();
        return $"Controller tutorial installed on XR Experience: Quest 2 Touch models (L/R), texture 1024 ASTC 6x6, wheel mesh {(wheelMf ? wheelMf.sharedMesh.name : "none")}.";
    }

    // ------------------------------------------------------------------ immersion: wheel grab, haptics, audio + mixer
    static string QaImmersionInstall()
    {
        var log = new StringBuilder();
        var sim = (DrivingSimulator)FindDriver();
        var root = GameObject.Find("XR Experience");
        var grab = root.GetComponent<SteeringWheelGrab>() ?? root.AddComponent<SteeringWheelGrab>();
        if (!grab) grab = root.AddComponent<SteeringWheelGrab>();
        grab.simulator = sim; grab.column = sim.wheel.parent;
        var hap = root.GetComponent<HapticsManager>(); if (!hap) hap = root.AddComponent<HapticsManager>(); hap.simulator = sim;
        var amb = root.GetComponent<AmbientAudio>(); if (!amb) amb = root.AddComponent<AmbientAudio>(); amb.simulator = sim;

        // audio import: mono Vorbis; long loops compressed in memory, short clips decompressed on load
        foreach (var guid in AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/Driving/Resources/Audio" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var imp = (AudioImporter)AssetImporter.GetAtPath(path);
            bool longLoop = path.Contains("city_bed") || path.Contains("wind");
            var set = new AudioImporterSampleSettings { loadType = longLoop ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad, compressionFormat = AudioCompressionFormat.Vorbis, quality = longLoop ? .35f : .5f, sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate, preloadAudioData = true };
            imp.forceToMono = true; imp.defaultSampleSettings = set; imp.SetOverrideSampleSettings("Android", set); imp.SaveAndReimport();
        }

        // AudioMixer with priority groups (created through the editor's mixer controller).
        const string mixerPath = "Assets/Driving/Audio/SimulatorMixer.mixer";
        EnsureFolder("Assets/Driving/Audio");
        var mixer = AssetDatabase.LoadAssetAtPath<UnityEngine.Audio.AudioMixer>(mixerPath);
        try
        {
            if (!mixer)
            {
                var asm = typeof(Editor).Assembly;
                var ctrl = asm.GetType("UnityEditor.Audio.AudioMixerController");
                const System.Reflection.BindingFlags BF = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
                var m = ctrl.GetMethod("CreateMixerControllerAtPath", BF).Invoke(null, new object[] { mixerPath });
                var master = ctrl.GetProperty("masterGroup", BF).GetValue(m);
                var snapshot = ctrl.GetProperty("TargetSnapshot", BF)?.GetValue(m) ?? ctrl.GetProperty("startSnapshot", BF).GetValue(m);
                var createGroup = ctrl.GetMethods(BF).First(x => x.Name == "CreateNewGroup");
                var addChild = ctrl.GetMethods(BF).First(x => x.Name == "AddChildToParent");
                foreach (var (name, db) in new[] { ("Voice", 0f), ("Warnings", -1.5f), ("Vehicle", -5f), ("Ambience", -9f) })
                {
                    var g = createGroup.Invoke(m, createGroup.GetParameters().Length == 2 ? new object[] { name, false } : new object[] { name });
                    addChild.Invoke(m, new object[] { g, master });
                    var setVol = g.GetType().GetMethods(BF).FirstOrDefault(x => x.Name == "SetValueForVolume");
                    setVol?.Invoke(g, new object[] { m, snapshot, db });
                }
                EditorUtility.SetDirty((Object)m);
                AssetDatabase.SaveAssets();
                mixer = AssetDatabase.LoadAssetAtPath<UnityEngine.Audio.AudioMixer>(mixerPath);
            }
        }
        catch (System.Exception e) { log.AppendLine("Mixer creation failed (" + e.GetBaseException().Message + "); sounds use direct volumes."); }
        if (mixer)
        {
            UnityEngine.Audio.AudioMixerGroup G(string n) => mixer.FindMatchingGroups("Master/" + n).FirstOrDefault();
            amb.voiceGroup = G("Voice"); amb.warningGroup = G("Warnings"); amb.vehicleGroup = G("Vehicle"); amb.ambienceGroup = G("Ambience");
            log.AppendLine("Mixer " + mixerPath + ": " + string.Join(", ", mixer.FindMatchingGroups("Master").Select(g => g.name)));
        }
        var intro = root.GetComponent<IntroSequence>(); if (!intro) intro = root.AddComponent<IntroSequence>();
        intro.simulator = sim; intro.head = sim.head; intro.carModel = sim.transform.Find(ModelName);
        EditorUtility.SetDirty(intro);
        EditorUtility.SetDirty(grab); EditorUtility.SetDirty(hap); EditorUtility.SetDirty(amb);
        SaveSceneNow();
        log.AppendLine("Installed SteeringWheelGrab (column " + grab.column.name + "), HapticsManager, AmbientAudio.");
        return log.ToString();
    }

    // ------------------------------------------------------------------ AI traffic (4 cars from the city's own car generator)
    static string QaTrafficInstall()
    {
        var log = new StringBuilder();
        const string folder = "Assets/Driving/Traffic";
        EnsureFolder(folder);
        var old = GameObject.Find("AI Traffic"); if (old) Object.DestroyImmediate(old);
        var root = new GameObject("AI Traffic");
        var mgr = root.AddComponent<TrafficManager>();
        var cityMat = AssetDatabase.FindAssets("WB_City t:Material").Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<Material>).FirstOrDefault(m => m && m.name == "WB_City");
        var engineClip = Resources.Load<AudioClip>("Audio/Ambience/engine");
        var amb = Object.FindFirstObjectByType<AmbientAudio>();
        var mixer = AssetDatabase.LoadAssetAtPath<UnityEngine.Audio.AudioMixer>("Assets/Driving/Audio/SimulatorMixer.mixer");
        var vehicleGroup = mixer ? mixer.FindMatchingGroups("Master/Vehicle").FirstOrDefault() : null;
        // pick seeds that give an SUV, a saloon, a pickup-style and another SUV
        int[] wantTypes = { 1, 0 }; var seeds = new List<int>(); int seed = 11;   // kept deliberately low: one car per loop
        foreach (int want in wantTypes) { while (new Rng(seed).Pick(new[] { 0, 1, 1, 1, 2, 0 }) != want || seeds.Contains(seed)) seed++; seeds.Add(seed); seed++; }
        var plan = new (int loop, bool rev, float start, float kmh)[] { (0, false, .1f, 38f), (1, false, .3f, 45f) };
        var assigns = new List<TrafficManager.Assignment>();
        for (int i = 0; i < seeds.Count; i++)
        {
            var g = new G(new MB(), new MB(), 0);
            Car(g, Vector3.zero, 0, new Rng(seeds[i]));
            var mesh = PackedMesh(g.S, "AI car " + i, false);
            AssetDatabase.DeleteAsset($"{folder}/AICar_{i}.asset"); AssetDatabase.CreateAsset(mesh, $"{folder}/AICar_{i}.asset");
            var go = new GameObject("AI car " + i); go.transform.SetParent(root.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = cityMat;
            var lod = go.AddComponent<LODGroup>(); lod.SetLODs(new[] { new LOD(.012f, new Renderer[] { mr }) }); lod.RecalculateBounds();
            var box = go.AddComponent<BoxCollider>(); box.center = mesh.bounds.center; box.size = mesh.bounds.size;
            var rb = go.AddComponent<Rigidbody>(); rb.isKinematic = true; rb.interpolation = RigidbodyInterpolation.Interpolate; rb.useGravity = false;
            var car = go.AddComponent<TrafficCar>();
            car.halfLength = mesh.bounds.extents.z; car.halfWidth = mesh.bounds.extents.x;
            var snd = new GameObject("Engine"); snd.transform.SetParent(go.transform, false); snd.transform.localPosition = new Vector3(0, .8f, 1.6f);
            var src = snd.AddComponent<AudioSource>(); src.clip = engineClip; src.loop = true; src.playOnAwake = true; src.spatialBlend = 1; src.minDistance = 3; src.maxDistance = 45;
            src.rolloffMode = AudioRolloffMode.Logarithmic; src.volume = .5f; src.dopplerLevel = .3f; src.priority = 180; src.outputAudioMixerGroup = vehicleGroup;
            assigns.Add(new TrafficManager.Assignment { car = car, loop = plan[i].loop, reverse = plan[i].rev, start = plan[i].start, cruiseKmh = plan[i].kmh });
            log.AppendLine($"AI car {i}: seed {seeds[i]}, {mesh.vertexCount} verts, loop {(plan[i].loop == 0 ? "inner ring" : "perimeter")}{(plan[i].rev ? " (reverse)" : "")}, {plan[i].kmh} km/h");
        }
        mgr.cars = assigns.ToArray();
        SaveSceneNow();
        return log.ToString();
    }

    // ------------------------------------------------------------------ TATWEER logo: UI material, splash screen, app icon
    static string QaBrandingInstall()
    {
        const string logoPath = "Assets/Driving/Branding/TatweerLogo.png", iconPath = "Assets/Driving/Branding/TatweerIcon.png";
        var ti = (TextureImporter)AssetImporter.GetAtPath(logoPath);
        ti.textureType = TextureImporterType.Sprite; ti.spriteImportMode = SpriteImportMode.Single; ti.alphaIsTransparency = true;
        ti.mipmapEnabled = true; ti.wrapMode = TextureWrapMode.Clamp; ti.filterMode = FilterMode.Trilinear; ti.maxTextureSize = 1024;
        ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Android", overridden = true, maxTextureSize = 1024, format = TextureImporterFormat.ASTC_4x4 });
        ti.SaveAndReimport();
        var ii = (TextureImporter)AssetImporter.GetAtPath(iconPath);
        ii.textureType = TextureImporterType.Default; ii.mipmapEnabled = false; ii.maxTextureSize = 512; ii.npotScale = TextureImporterNPOTScale.None; ii.SaveAndReimport();
        var logo = AssetDatabase.LoadAssetAtPath<Texture2D>(logoPath);
        var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(iconPath);
        var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(logoPath);

        var mat = AssetDatabase.LoadAssetAtPath<Material>(UiResources + "/UILogo.mat");
        if (!mat) { mat = new Material(Shader.Find("Tatweer/UIOverlay")); AssetDatabase.CreateAsset(mat, UiResources + "/UILogo.mat"); }
        mat.shader = Shader.Find("Tatweer/UIOverlay"); mat.mainTexture = logo; mat.SetTexture("_MainTex", logo); mat.renderQueue = 4005; mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);

        PlayerSettings.SetIconsForTargetGroup(BuildTargetGroup.Unknown, new[] { icon });
        PlayerSettings.SplashScreen.show = true;
        PlayerSettings.SplashScreen.backgroundColor = new Color(.035f, .05f, .075f);
        PlayerSettings.SplashScreen.unityLogoStyle = PlayerSettings.SplashScreen.UnityLogoStyle.LightOnDark;
        PlayerSettings.SplashScreen.drawMode = PlayerSettings.SplashScreen.DrawMode.UnityLogoBelow;
        if (sprite) PlayerSettings.SplashScreen.logos = new[] { PlayerSettings.SplashScreenLogo.Create(2.5f, sprite) };
        AssetDatabase.SaveAssets();
        EditorApplication.ExecuteMenuItem("File/Save Project");
        return $"Logo {logo.width}x{logo.height} (ASTC 4x4 on Android), UI material UILogo, app icon {icon.width}x{icon.height}, splash logo {(sprite ? "set" : "missing")}.";
    }
}

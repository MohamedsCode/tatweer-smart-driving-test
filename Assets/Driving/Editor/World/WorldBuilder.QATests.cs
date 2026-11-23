using System.IO;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

// Phase 8 test launchers (play-mode tests are pumped by PlayModePump).
public static partial class WorldBuilder
{
    static string QaOp4(string op)
    {
        switch (op)
        {
            case "qa-physics-test-start": return StartTest<Tatweer.VehiclePhysicsTest>("QA physics test", "Artifacts/QA/physics-test.txt");
            case "qa-test-cleanup":
            {
                PlayModePump.Active = false;
                PlayerSettings.runInBackground = false;
                foreach (var n in new[] { "QA physics test", "QA session test", "QA signal test", "Road rules self-test", "QA voice test", "QA controls test", "QA brake probe", "QA immersion test", "QA AI safety test", "QA observation test", "QA navigation test", "QA edge-case test", "QA pause probe" }) { var t = GameObject.Find(n); if (t) Object.DestroyImmediate(t); }
                SaveSceneNow();
                return "Test objects removed, scene saved.";
            }
            case "qa-physics-world": return QaPhysicsWorld();
            case "qa-controls-test-start": return StartTest<Tatweer.ControlsTutorialTest>("QA controls test", "Artifacts/QA/controls-test.txt");
            case "qa-immersion-test-start": return StartTest<Tatweer.ImmersionTest>("QA immersion test", "Artifacts/QA/immersion-test.txt");
            case "qa-ai-safety-test-start": return StartTest<Tatweer.AiSafetyTest>("QA AI safety test", "Artifacts/QA/ai-safety-test.txt");
            case "qa-observation-test-start": return StartTest<Tatweer.ObservationTest>("QA observation test", "Artifacts/QA/observation-test.txt");
            case "qa-navigation-test-start": return StartTest<Tatweer.NavigationTest>("QA navigation test", "Artifacts/QA/navigation-test.txt");
            case "qa-edge-case-test-start": return StartTest<Tatweer.EdgeCaseTest>("QA edge-case test", "Artifacts/QA/edge-case-test.txt");
            case "qa-pause-probe-start": return StartTest<Tatweer.PauseProbeTest>("QA pause probe", "Artifacts/QA/pause-probe.txt");
            case "qa-ui-layout-test-start": return StartTest<Tatweer.UiLayoutTest>("QA UI layout test", "Artifacts/QA/ui-layout-test.txt");
            case "qa-arms-test-start": return StartTest<Tatweer.DriverArmsTest>("QA driver arms test", "Artifacts/QA/arms-test.txt");
            case "qa-cluster-probe": return StartTest<Tatweer.ClusterProbe>("QA cluster probe", "Artifacts/QA/cluster/probe.txt");
            case "qa-brake-probe": return StartTest<Tatweer.BrakeProbe>("QA brake probe", "Artifacts/QA/brake-probe.txt");
            case "qa-voice-test-start": return StartTest<Tatweer.VoicePlaybackTest>("QA voice test", "Artifacts/QA/voice-playback.txt");
            case "qa-session-test-start": return StartTest<Tatweer.SessionFlowTest>("QA session test", "Artifacts/QA/session-test.txt");
            default: return QaOp5(op);
        }
    }

    // Raised footways, kerbs, medians and junction corners were visual only (car sank into them / ignored kerbs).
    // Adds static, readable collision copies of those surfaces and lifts the chassis box so the raycast
    // suspension rides up kerbs instead of the body hitting them like walls.
    static string QaPhysicsWorld()
    {
        var log = new System.Text.StringBuilder();
        const string folder = "Assets/Driving/World/Collision";
        EnsureFolder("Assets/Driving/World"); EnsureFolder(folder);
        var oldRoot = GameObject.Find("Raised surface colliders"); if (oldRoot) Object.DestroyImmediate(oldRoot);
        var root = new GameObject("Raised surface colliders"); root.isStatic = true;
        string[] raisedMats = { "WB_SidewalkPavers", "WB_CurbBlackWhite", "WB_IrrigatedLawn", "JunctionPavers", "WB_Pavers" };
        string[] ribbonNames = { "Stone promenade", "Raised curb", "Median edge", "Planted median" };
        var sources = new System.Collections.Generic.List<MeshFilter>();
        var city = GameObject.Find("ABU DHABI / curated city");
        foreach (var mf in city.GetComponentsInChildren<MeshFilter>(true)) if (System.Array.IndexOf(ribbonNames, mf.name) >= 0) sources.Add(mf);
        var streets = GameObject.Find("STREETSCAPE / refinements");
        if (streets)
            foreach (var mf in streets.GetComponentsInChildren<MeshFilter>(true))
            {
                var mr = mf.GetComponent<MeshRenderer>(); if (!mr || !mr.sharedMaterial) continue;
                if (mf.name.StartsWith("Road surface")) continue;            // combined visual tiles duplicate the ribbons
                string m = mr.sharedMaterial.name;
                if (System.Array.Exists(raisedMats, x => m.StartsWith(x)) || mf.name.Contains("corner") || mf.name.Contains("Corner") || mf.name.Contains("curb") || mf.name.Contains("Curb")) sources.Add(mf);
            }
        var pads = GameObject.Find("Junction footway pads"); if (pads) sources.Add(pads.GetComponent<MeshFilter>());
        int n = 0; long tris = 0;
        foreach (var mf in sources)
        {
            var src = mf.sharedMesh; if (!src) continue;
            Mesh copy;
            try { copy = new Mesh { name = "Collision " + mf.name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; var v = src.vertices; var w = mf.transform.localToWorldMatrix; for (int i = 0; i < v.Length; i++) v[i] = w.MultiplyPoint3x4(v[i]); copy.vertices = v; copy.triangles = src.triangles; copy.RecalculateBounds(); }
            catch (System.Exception e) { log.AppendLine("skip " + mf.name + ": " + e.Message); continue; }
            if (copy.triangles.Length == 0) continue;
            AssetDatabase.CreateAsset(copy, $"{folder}/Collision_{n:000}_{mf.name.Replace(' ', '_').Replace('/', '_')}.asset");
            var go = new GameObject("Collision " + mf.name); go.transform.SetParent(root.transform, false); go.isStatic = true;
            go.AddComponent<MeshCollider>().sharedMesh = copy;
            n++; tris += copy.triangles.Length / 3;
        }
        log.AppendLine($"Raised-surface colliders: {n} static mesh colliders, {tris:N0} triangles (footways, kerbs, medians, junction corners).");
        var sim = (Tatweer.DrivingSimulator)FindDriver();
        var chassis = sim.transform.Find("Chassis");
        if (chassis)
        {
            chassis.localPosition = new Vector3(0, .45f + .53f, 0);
            chassis.localScale = new Vector3(1.95f, 1.06f, 5.05f);
            log.AppendLine("Chassis collider: bottom raised to 0.25 m above the road (box 1.95 x 1.06 x 5.05 m) so kerbs meet the wheels, not the body.");
        }
        SaveSceneNow();
        return log.ToString();
    }

    static string StartTest<T>(string name, string output) where T : Component
    {
        var old = GameObject.Find(name); if (old) Object.DestroyImmediate(old);
        if (File.Exists(output)) File.Delete(output);
        PlayerSettings.runInBackground = true;
        new GameObject(name).AddComponent<T>();
        PlayModePump.Active = true;
        return name + " added; enter play mode to run.";
    }
}


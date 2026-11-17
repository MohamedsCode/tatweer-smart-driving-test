using System.IO;
using System.Linq;
using System.Text;
using DesertDrive;
using DesertDrive.RoadRules;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// Phase 4/6: XR UI (HUD + menus), instruction route data, destination marker.
public static partial class WorldBuilder
{
    const string InstructionsFolder = "Assets/Driving/Instructions";
    const string UiResources = "Assets/Driving/Resources/UI";

    static string QaOp3(string op)
    {
        switch (op)
        {
            case "qa-route": return QaRoute();
            case "qa-ui": return QaUi();
            default: return QaOp4(op);
        }
    }

    static int SegBetween(RoadNetworkData d, int a, int b) => System.Array.FindIndex(d.segments, s => (s.nodeA == a && s.nodeB == b) || (s.nodeA == b && s.nodeB == a));

    // Point on a segment 'dist' metres from 'fromNode', in the outer (kerb-side) lane for travel away from that node.
    static (Vector3 pos, Vector3 dir) LanePoint(RoadNetworkData d, int seg, int fromNode, float dist, float laneFrac = .5f)
    {
        var s = d.segments[seg];
        bool aToB = s.nodeA == fromNode;
        float along = aToB ? dist : s.length - dist;
        var p = SegPoint(s, along, out var tan);
        Vector3 dir = aToB ? tan : -tan;
        Vector3 right = Vector3.Cross(Vector3.up, dir);
        float lat = Mathf.Lerp(s.laneDividerOffset, s.edgeLineOffset, laneFrac);
        return (p + right * lat, dir);
    }

    static string QaRoute()
    {
        var d = AssetDatabase.LoadAssetAtPath<RoadNetworkData>(RulesFolder + "/RoadNetwork.asset");
        var sim = (DrivingSimulator)FindDriver();
        EnsureFolder(InstructionsFolder);
        string path = InstructionsFolder + "/FiveInstructionRoute.asset";
        var route = AssetDatabase.LoadAssetAtPath<InstructionRoute>(path);
        if (!route) { route = ScriptableObject.CreateInstance<InstructionRoute>(); AssetDatabase.CreateAsset(route, path); }

        int sStart = SegBetween(d, 20, 18), sEast = SegBetween(d, 20, 12), sLocal = SegBetween(d, 12, 0), sPerim = SegBetween(d, 0, 1);
        int aSignal = System.Array.FindIndex(d.approaches, a => a.node == 12 && a.segment == sEast);
        int aStop = System.Array.FindIndex(d.approaches, a => a.node == 0 && a.segment == sLocal && a.control == ApproachControl.Stop);
        int zebra = System.Array.FindIndex(d.crossings, c => c.segment == sLocal && c.node < 0 && c.type == CrossingType.Zebra);
        if (sStart < 0 || sEast < 0 || sLocal < 0 || sPerim < 0 || aSignal < 0 || aStop < 0 || zebra < 0) throw new System.InvalidOperationException("Route references not found in the road network.");
        var zc = d.crossings[zebra];
        float zebraFromN12 = Vector3.Distance(Flat(zc.center), Flat(d.nodes[12].position));
        var r2 = LanePoint(d, sEast, 20, 38); var r3 = LanePoint(d, sLocal, 12, 34); var r4 = LanePoint(d, sLocal, 12, zebraFromN12 + 22); var r5 = LanePoint(d, sPerim, 0, 30);
        var dest = LanePoint(d, sPerim, 0, 118, .85f);
        Vector3 startPos = sim.vehicle.position, startFwd = sim.transform.forward;

        route.introText = "Welcome. I will give you five driving instructions. Complete at least four to pass.";
        route.introVoiceId = "intro";
        route.passThreshold = 4;
        route.steps = new[]
        {
            new InstructionStep { title = "Turn right at the junction", prompt = "Drive to the central junction and turn right.", voiceId = "instr1", kind = InstructionKind.Turn,
                node = 20, exitSegment = sEast, routeSegments = new[] { sStart, sEast }, resumePosition = startPos, resumeForward = startFwd,
                successText = "you turned right at the junction.", failText = "you did not turn right at the central junction.", timeLimit = 120 },
            new InstructionStep { title = "Stop at the red light", prompt = "Continue straight. Stop at the red light at the next junction, then go when it turns green.", voiceId = "instr2", kind = InstructionKind.StopAtRedLight,
                node = 12, approach = aSignal, routeSegments = new[] { sEast, sLocal }, resumePosition = r2.pos, resumeForward = r2.dir,
                successText = "you stopped at the red light and waited for green.", failText = "you did not stop correctly at the red light.", timeLimit = 150 },
            new InstructionStep { title = "Give way at the crossing", prompt = "Pedestrian crossing ahead. Give way to anyone crossing.", voiceId = "instr3", kind = InstructionKind.YieldAtCrossing,
                crossing = zebra, routeSegments = new[] { sLocal }, resumePosition = r3.pos, resumeForward = r3.dir,
                successText = "you gave way to the pedestrian.", failText = "you did not give way to the pedestrian.", timeLimit = 120 },
            new InstructionStep { title = "Stop sign, then turn left", prompt = "At the end of this road, stop completely at the stop sign, then turn left.", voiceId = "instr4", kind = InstructionKind.StopSignTurn,
                node = 0, approach = aStop, exitSegment = sPerim, routeSegments = new[] { sLocal, sPerim }, resumePosition = r4.pos, resumeForward = r4.dir,
                successText = "you stopped at the stop sign and turned left.", failText = "you did not turn left onto the perimeter road.", timeLimit = 120 },
            new InstructionStep { title = "Stop at the destination", prompt = "Pull over and stop at the marked destination on the right.", voiceId = "instr5", kind = InstructionKind.ReachDestination,
                destination = dest.pos, destinationRadius = 7f, routeSegments = new[] { sPerim }, resumePosition = r5.pos, resumeForward = r5.dir,
                successText = "you stopped at the destination.", failText = "you did not stop at the destination.", timeLimit = 120 },
        };
        EditorUtility.SetDirty(route);
        AssetDatabase.SaveAssets();
        var sb = new StringBuilder("Five-instruction route built from the real network:\n");
        for (int i = 0; i < route.steps.Length; i++)
        {
            var s = route.steps[i];
            sb.AppendLine($"{i + 1}. {s.title} [{s.kind}] node {s.node} approach {s.approach} crossing {s.crossing} exit seg {s.exitSegment} route segs {string.Join(",", s.routeSegments)} resume {s.resumePosition.ToString("F0")}");
        }
        sb.AppendLine($"Destination {dest.pos.ToString("F1")} (outer lane, 118 m north of the stop-sign junction).");
        File.WriteAllText(QaDir + "/route.txt", sb.ToString());
        return sb.ToString();
    }

    static Vector3 Flat(Vector3 v) { v.y = 0; return v; }

    static string QaUi()
    {
        var log = new StringBuilder();
        var sim = (DrivingSimulator)FindDriver();
        EnsureFolder("Assets/Driving/Resources"); EnsureFolder(UiResources);

        // Overlay materials loaded at runtime from Resources (keeps their shaders in the build).
        var panel = AssetDatabase.LoadAssetAtPath<Material>(UiResources + "/UIOverlayPanel.mat");
        if (!panel) { panel = new Material(Shader.Find("DesertDrive/UIOverlay")); AssetDatabase.CreateAsset(panel, UiResources + "/UIOverlayPanel.mat"); }
        panel.shader = Shader.Find("DesertDrive/UIOverlay"); panel.enableInstancing = true; panel.renderQueue = 4000;
        var font = TMP_Settings.defaultFontAsset;
        var text = AssetDatabase.LoadAssetAtPath<Material>(UiResources + "/UIOverlayText.mat");
        if (!text) { text = new Material(font.material); AssetDatabase.CreateAsset(text, UiResources + "/UIOverlayText.mat"); }
        text.shader = Shader.Find("TextMeshPro/Mobile/Distance Field Overlay");
        text.SetTexture("_MainTex", font.material.GetTexture("_MainTex"));
        text.SetFloat("_TextureWidth", font.material.GetFloat("_TextureWidth")); text.SetFloat("_TextureHeight", font.material.GetFloat("_TextureHeight"));
        text.SetFloat("_GradientScale", font.material.GetFloat("_GradientScale"));
        text.renderQueue = 4010; text.enableInstancing = true;
        EditorUtility.SetDirty(panel); EditorUtility.SetDirty(text);

        // Experience root.
        var old = GameObject.Find("XR Experience"); if (old) Object.DestroyImmediate(old);
        var root = new GameObject("XR Experience");
        var hud = root.AddComponent<VRHud>(); hud.head = sim.head; hud.vehicle = sim.transform;
        var menu = root.AddComponent<VRMenu>(); menu.simulator = sim; menu.head = sim.head;
        var im = root.AddComponent<InstructionManager>();
        im.route = AssetDatabase.LoadAssetAtPath<InstructionRoute>(InstructionsFolder + "/FiveInstructionRoute.asset");
        im.simulator = sim;
        var voice = root.AddComponent<AudioSource>(); voice.playOnAwake = false; voice.spatialBlend = 0; im.voice = voice;
        im.destinationMarker = DestinationMarker(root.transform);
        im.destinationMarker.SetActive(false);
        if (!sim.voice) { sim.voice = sim.gameObject.AddComponent<AudioSource>(); sim.voice.playOnAwake = false; sim.voice.spatialBlend = 0; }
        EditorUtility.SetDirty(sim);
        log.AppendLine("XR Experience installed: VRHud (speed limit upper-left, progress upper-right, warning popup), VRMenu (welcome / pause / results, laser + buttons), InstructionManager (5-step route), destination marker.");
        SaveSceneNow();
        return log.ToString();
    }

    static GameObject DestinationMarker(Transform parent)
    {
        var go = new GameObject("Destination marker"); go.transform.SetParent(parent, false);
        var mat = CockpitUnlitMaterial("Destination Marker", 0); mat.SetColor("_Color", Color.white); EditorUtility.SetDirty(mat);
        var b = new VBuf();
        Color ring = new Color(.2f, .95f, .75f), post = new Color(.85f, .7f, .42f);
        var o = new System.Collections.Generic.List<Vector3>(); var i2 = new System.Collections.Generic.List<Vector3>();
        for (int k = 0; k < 48; k++) { float a = -k * Mathf.PI * 2 / 48; o.Add(new Vector3(Mathf.Cos(a) * 3.2f, .07f, Mathf.Sin(a) * 3.2f)); i2.Add(new Vector3(Mathf.Cos(a) * 2.8f, .07f, Mathf.Sin(a) * 2.8f)); }
        b.Strip(i2, o, ring, ring, true);
        b.Box(new Vector3(3.6f, 0, 0), new Vector3(3.6f, 3.2f, 0), .12f, .12f, Vector3.forward, post);
        var plate = Lift(RoundLoop(1.6f, .5f, .08f), .02f).Select(p => new Vector3(3.6f + p.x, 2.9f + p.y, p.z)).ToList();
        b.Cap(plate, new Color(.05f, .07f, .1f), true); b.Cap(plate.Select(p => p + new Vector3(0, 0, .02f)).ToList(), new Color(.05f, .07f, .1f), false);
        b.TwoSided();
        var mesh = b.ToMesh("Destination marker");
        EnsureFolder(InstructionsFolder);
        AssetDatabase.DeleteAsset(InstructionsFolder + "/DestinationMarker.asset");
        AssetDatabase.CreateAsset(mesh, InstructionsFolder + "/DestinationMarker.asset");
        AddMeshChild(go.transform, "Ring and post", mesh, mat);
        CockpitText(go.transform, "Label", "DESTINATION", .2f, ring, new Vector3(3.6f, 2.9f, -.005f), 1.5f, FontStyles.Bold);
        return go;
    }
}

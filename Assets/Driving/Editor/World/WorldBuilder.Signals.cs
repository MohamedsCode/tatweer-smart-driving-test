using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Tatweer;
using Tatweer.RoadRules;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// Traffic-signal visibility fix. Kerb-side ("Near-side") and median heads were mounted behind or through their
// poles, so the pole hid the lamps from approaching drivers. Each head is re-mounted on the traffic side of its
// pole (housing clear of the pole), its housing / backboard / visors in the static furniture mesh move with it, and
// a pair of brackets ties it to the pole. Overhead heads hang below their mast arms and are already clear.
// Signal timing and controllers are untouched (only transforms and geometry move).
public static partial class WorldBuilder
{
    static string QaSignalFix()
    {
        var log = new StringBuilder();
        var root = GameObject.Find(RulesRootName); if (!root) return "Road rules root not found.";
        var furnitureT = root.transform.Find("Signal poles and sign plates"); if (!furnitureT) return "Signal furniture mesh not found.";
        var mf = furnitureT.GetComponent<MeshFilter>(); var mesh = mf.sharedMesh; var tr = mf.transform;
        var verts = mesh.vertices;
        var world = verts.Select(v => tr.TransformPoint(v)).ToArray();
        var moved = new bool[verts.Length];
        var brackets = new MB();
        int fixedHeads = 0, alreadyClear = 0;
        var heads = Object.FindObjectsByType<TrafficLightController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (var h in heads)
        {
            if (h.name == "Overhead head") continue;
            var ht = h.transform;
            Vector3 u = -ht.forward; u.y = 0; u.Normalize();             // towards the approaching drivers
            // pole axis: the pole's base ring (cylinder vertices at ground level) within 0.7 m horizontally
            Vector3 hp = ht.position; Vector2 sum = Vector2.zero; int n = 0; float maxR = 0;
            for (int i = 0; i < world.Length; i++)
            {
                var w = world[i];
                if (w.y > .35f) continue;
                Vector2 d = new Vector2(w.x - hp.x, w.z - hp.z);
                if (d.sqrMagnitude > .7f * .7f) continue;
                sum += new Vector2(w.x, w.z); n++;
            }
            if (n < 6) { log.AppendLine($"  {h.transform.parent.name}/{h.name}: pole not found"); continue; }
            Vector3 pole = new Vector3(sum.x / n, 0, sum.y / n);
            for (int i = 0; i < world.Length; i++) { var w = world[i]; if (w.y > .35f) continue; float r = new Vector2(w.x - pole.x, w.z - pole.z).magnitude; if (r < .5f) maxR = Mathf.Max(maxR, r); }
            float poleR = Mathf.Clamp(maxR, .08f, .16f);
            // housing depth: 0.13 behind the head origin (+ backboard 0.035); clear the pole by 6 cm
            Vector3 target = pole + u * (poleR + .17f + .06f); target.y = hp.y;
            Vector3 delta = target - hp; delta.y = 0;
            if (delta.magnitude < .05f) { alreadyClear++; continue; }
            // move this head's housing geometry (local box around the head) with it
            var toLocal = Matrix4x4.TRS(hp, ht.rotation, Vector3.one).inverse;
            int mv = 0;
            for (int i = 0; i < world.Length; i++)
            {
                if (moved[i]) continue;
                Vector3 l = toLocal.MultiplyPoint3x4(world[i]);
                if (Mathf.Abs(l.x) < .33f && Mathf.Abs(l.y) < .66f && l.z > -.31f && l.z < .07f) { world[i] += delta; moved[i] = true; mv++; }
            }
            Undo.RecordObject(ht, "Signal re-mount");
            ht.position = target;
            // brackets from the pole surface to the housing back, near the top and bottom of the housing
            foreach (float dy in new[] { .38f, -.38f })
            {
                Vector3 a = pole + u * (poleR * .6f) + Vector3.up * (hp.y + dy);
                Vector3 b = target + u * .12f + Vector3.up * dy;
                brackets.Beam(a, b, .07f, .05f, PoleGrey, .4f);
            }
            fixedHeads++;
        }
        for (int i = 0; i < verts.Length; i++) verts[i] = tr.InverseTransformPoint(world[i]);
        mesh.vertices = verts; mesh.RecalculateBounds(); EditorUtility.SetDirty(mesh);
        var oldB = root.transform.Find("Signal brackets"); if (oldB) Object.DestroyImmediate(oldB.gameObject);
        if (brackets.V.Count > 0)
        {
            var bm = new Mesh { name = "Signal brackets" };
            bm.SetVertices(brackets.V); bm.SetNormals(brackets.N); bm.SetColors(brackets.C); bm.SetTriangles(brackets.T, 0); bm.RecalculateBounds();
            const string path = "Assets/Driving/RoadRules/Meshes/SignalBrackets.asset";
            AssetDatabase.DeleteAsset(path); AssetDatabase.CreateAsset(bm, path);
            var go = new GameObject("Signal brackets"); go.transform.SetParent(root.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = bm;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = furnitureT.GetComponent<MeshRenderer>().sharedMaterial;
            go.isStatic = true;
        }
        AssetDatabase.SaveAssets(); SaveSceneNow();
        log.Insert(0, $"Signal heads re-mounted clear of their poles: {fixedHeads} (already clear: {alreadyClear}); overhead heads unchanged.\n");
        return log.ToString();
    }

    // Driver's-eye views of signalised approaches (kerb lane, eye 1.45 m) at 50, 30 and 15 m from the stop line.
    static string QaSignalCapture()
    {
        var net = Object.FindFirstObjectByType<RoadNetwork>(); var d = net.data;
        Directory.CreateDirectory("Artifacts/Signals");
        var sb = new StringBuilder(); int shot = 0;
        var picks = d.approaches.Select((a, i) => (a, i)).Where(x => x.a.control == ApproachControl.Signal).Where((x, k) => k % 7 == 0).Take(4);
        foreach (var (ap, ai) in picks)
            foreach (float dist in new[] { 50f, 30f, 15f })
            {
                var s = d.segments[ap.segment];
                Vector3 eye = ap.stopPoint + ap.rightDir * (s.LaneCentre(s.Lanes - 1) - .15f) - ap.travelDir * dist + Vector3.up * 1.45f;
                var go = new GameObject("Signal review camera"); var cam = go.AddComponent<Camera>();
                cam.transform.position = eye; cam.transform.rotation = Quaternion.LookRotation(ap.travelDir + Vector3.up * .08f, Vector3.up);
                cam.fieldOfView = 70; cam.farClipPlane = 1500; cam.nearClipPlane = .1f;
                var rt = new RenderTexture(1200, 800, 24) { antiAliasing = 4 }; cam.targetTexture = rt; cam.Render();
                RenderTexture.active = rt; var tex = new Texture2D(1200, 800, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1200, 800), 0, 0); tex.Apply(); RenderTexture.active = null;
                string name = $"Artifacts/Signals/approach-{ai}-{dist:0}m.png";
                File.WriteAllBytes(name, tex.EncodeToPNG());
                Object.DestroyImmediate(tex); rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(go);
                sb.AppendLine(name); shot++;
            }
        return sb.ToString();
    }
}

using System.IO;
using System.Text;
using UnityEngine;

// Editor captures driven by a text file (works through the file job runner, without the MCP bridge).
// Temp/shot.txt lines: name|eye(x,y,z)|look(x,y,z)|fov[|world]  - coordinates are car-local unless "world" is given.
// Images go to Artifacts/QA/golden/<name>.png.
public static partial class WorldBuilder
{
    static string QaShots()
    {
        var sim = Object.FindFirstObjectByType<Tatweer.DrivingSimulator>();
        var car = sim ? sim.transform : null;
        var sb = new StringBuilder();
        Directory.CreateDirectory("Artifacts/QA/golden");
        foreach (var raw in File.ReadAllLines("Temp/shot.txt"))
        {
            var line = raw.Trim(); if (line.Length == 0) continue;
            var p = line.Split('|');
            Vector3 V(string s) { var f = s.Split(','); return new Vector3(float.Parse(f[0]), float.Parse(f[1]), float.Parse(f[2])); }
            bool world = p.Length > 4 && p[4] == "world";
            Vector3 eye = world || !car ? V(p[1]) : car.TransformPoint(V(p[1]));
            Vector3 look = world || !car ? V(p[2]) : car.TransformPoint(V(p[2]));
            var go = new GameObject("shot cam"); var cam = go.AddComponent<Camera>();
            cam.fieldOfView = float.Parse(p[3]); cam.nearClipPlane = .03f; cam.farClipPlane = 3000;
            cam.transform.position = eye; cam.transform.LookAt(look);
            const int W = 1400, H = 860;
            var rt = new RenderTexture(W, H, 24) { antiAliasing = 4 };
            cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt; var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
            File.WriteAllBytes("Artifacts/QA/golden/" + p[0] + ".png", tex.EncodeToPNG());
            RenderTexture.active = null; cam.targetTexture = null;
            Object.DestroyImmediate(rt); Object.DestroyImmediate(go); Object.DestroyImmediate(tex);
            sb.Append(p[0]).Append(' ');
        }
        return sb.ToString();
    }
}

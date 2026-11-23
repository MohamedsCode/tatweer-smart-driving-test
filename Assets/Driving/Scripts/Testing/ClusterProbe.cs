#if UNITY_EDITOR
using System.Collections;
using System.IO;
using UnityEngine;

namespace Tatweer
{
    // Diagnostic (op qa-cluster-probe): driver's-eye close-ups of the instrument cluster with the left indicator lit,
    // as is and with each candidate occluder hidden (arms, wheel, cluster HUD). Artifacts/QA/cluster/*.png.
    public class ClusterProbe : MonoBehaviour
    {
        IEnumerator Start()
        {
            yield return new WaitForSecondsRealtime(1f);
            var sim = FindFirstObjectByType<DrivingSimulator>();
            if (IntroSequence.Instance) IntroSequence.Instance.SkipNow();
            sim.TutorialDone = true; sim.StartSession();
            yield return new WaitForSeconds(2.5f);
            typeof(DrivingSimulator).GetField("indicator", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(sim, -1);
            var dash = FindFirstObjectByType<PatrolDashboard>();
            var cam = sim.head.GetComponent<Camera>();
            Vector3 target = dash.leftArrow ? (dash.leftArrow.bounds.center + dash.rightArrow.bounds.center) * .5f : sim.wheel.position;
            Directory.CreateDirectory("Artifacts/QA/cluster");
            var arms = FindFirstObjectByType<DriverArms>();
            var hud = GameObject.Find("Cluster HUD (limit + progress)");
            string info = $"arrows L {(dash.leftArrow ? dash.leftArrow.bounds.center.ToString("F3") : "-")} R {(dash.rightArrow ? dash.rightArrow.bounds.center.ToString("F3") : "-")}, eye {cam.transform.position:F3}\n";
            foreach (var (name, hide) in new (string, GameObject)[] { ("normal", null), ("no-arms", arms ? arms.gameObject : null), ("no-wheel", sim.wheel.gameObject), ("no-cluster-hud", hud) })
            {
                if (hide) hide.SetActive(false);
                // wait for a lit phase of the relay
                for (int i = 0; i < 60 && !(dash.leftArrow && dash.leftArrow.sharedMaterial == dash.arrowOn); i++) yield return null;
                yield return null;
                Shot(cam, target, name);
                if (hide) hide.SetActive(true);
                yield return new WaitForSeconds(.3f);
            }
            File.WriteAllText("Artifacts/QA/cluster/probe.txt", "Cluster probe done\n" + info);
        }

        static void Shot(Camera src, Vector3 target, string name)
        {
            var go = new GameObject("probe cam"); var cam = go.AddComponent<Camera>();
            cam.CopyFrom(src); cam.stereoTargetEye = StereoTargetEyeMask.None;
            cam.transform.SetPositionAndRotation(src.transform.position, Quaternion.LookRotation(target - src.transform.position, src.transform.up));
            cam.fieldOfView = 16;
            var rt = new RenderTexture(1200, 700, 24) { antiAliasing = 4 };
            cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1200, 700, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1200, 700), 0, 0); tex.Apply();
            RenderTexture.active = null; cam.targetTexture = null;
            File.WriteAllBytes("Artifacts/QA/cluster/" + name + ".png", tex.EncodeToPNG());
            Destroy(tex); rt.Release(); Destroy(rt); Destroy(go);
        }
    }
}
#endif

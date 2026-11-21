#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Text;
using UnityEngine;

namespace Tatweer
{
    // Diagnostic: start a drive, pause, step frames and resume, logging each step (Artifacts/QA/pause-probe.txt).
    public class PauseProbeTest : MonoBehaviour
    {
        readonly StringBuilder log = new StringBuilder();
        void Log(string s) { log.AppendLine($"{Time.realtimeSinceStartup:0.00} f{Time.frameCount} {s}"); File.WriteAllText("Artifacts/QA/pause-probe.txt", log.ToString()); }

        IEnumerator Start()
        {
            yield return new WaitForSecondsRealtime(1f);
            var sim = FindFirstObjectByType<DrivingSimulator>();
            if (IntroSequence.Instance) IntroSequence.Instance.SkipNow();
            Log("intro skipped, state " + sim.State);
            sim.TutorialDone = true; sim.StartSession();
            yield return new WaitForSecondsRealtime(2f);
            Log("driving, state " + sim.State);
            sim.PauseSession();
            Log("PauseSession returned, timeScale " + Time.timeScale + ", panel " + VRMenu.Instance.CurrentPanel);
            yield return null;
            Log("after yield null");
            for (int i = 0; i < 5; i++) { yield return null; }
            Log("after 5 more frames");
            yield return new WaitForSecondsRealtime(.5f);
            Log("after realtime wait");
            bool ok = VRMenu.Instance.TestPress("Resume");
            Log("pressed Resume " + ok + ", state " + sim.State + ", timeScale " + Time.timeScale);
            yield return new WaitForSecondsRealtime(.5f);
            Log("DONE");
        }
    }
}
#endif

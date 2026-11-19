#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Tatweer.RoadRules;
using UnityEngine;

namespace Tatweer
{
    // Editor-only: plays the real session's voice sequence (welcome, intro, five instruction prompts with
    // success/fail feedback, results) and checks every expected clip actually plays, in order, with no
    // two voice sources ever audible at the same time. Results: Artifacts/QA/voice-playback.txt
    public class VoicePlaybackTest : MonoBehaviour
    {
        readonly List<string> played = new List<string>();
        readonly StringBuilder log = new StringBuilder();
        readonly StringBuilder timeline = new StringBuilder();
        int overlapFrames, pass, fail;
        AudioSource[] sources;

        IEnumerator Start()
        {
            yield return new WaitForSecondsRealtime(1f);
            if (Tatweer.IntroSequence.Instance) Tatweer.IntroSequence.Instance.SkipNow();   // tests start from the welcome state
            yield return null;
            var sim = FindFirstObjectByType<DrivingSimulator>();
            var im = InstructionManager.Instance;
            var ins = InstructorWarningManager.Instance;
            sources = new[] { sim.voice, im.voice, ins.voice };
            Report("Welcome prompt plays on launch", played.Contains("welcome") || (sim.voice.clip && sim.voice.clip.name == "welcome"), sim.voice.clip ? sim.voice.clip.name : "none");
            sim.TutorialDone = true;                      // tutorial covered by ControlsTutorialTest
            VRMenu.Instance.TestPress("Start Driving");
            sim.TestSetInputOverride(true); sim.Car.brake = 1;
            float t0 = Time.realtimeSinceStartup;
            while (im.Current < 0 && Time.realtimeSinceStartup - t0 < 20) yield return null;
            // Resolve the five instructions in turn (alternating success / failure so both feedback clips play).
            for (int i = 0; i < 5; i++)
            {
                float t1 = Time.realtimeSinceStartup;
                while ((im.Current != i || im.PhaseName != "Active") && Time.realtimeSinceStartup - t1 < 30) yield return null;
                while (im.Speaking && Time.realtimeSinceStartup - t1 < 30) yield return null;   // let the prompt finish
                im.TestResolve(i != 3);
                yield return null;
            }
            float t2 = Time.realtimeSinceStartup;
            while (sim.State != SessionState.Results && Time.realtimeSinceStartup - t2 < 40) yield return null;
            float t3 = Time.realtimeSinceStartup;
            while (im.Speaking && Time.realtimeSinceStartup - t3 < 15) yield return null;
            bool resultsShown = sim.State == SessionState.Results;
            // One rule warning through the warning channel.
            sim.TestForceDriving();
            ins.Warn("speed_l1", "You are exceeding the speed limit. Please slow down.", WarningPriority.Medium, 0);
            float t4 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t4 < 4) yield return null;

            bool alertSilent = !ins.voice.isPlaying && !played.Contains("speed_l1") && !played.Contains("instr_success") && !played.Contains("instr_fail");
            Report("Mistakes and outcomes are popups only (no voice for warnings, success or failure)", alertSilent, $"warning voice playing {ins.voice.isPlaying}");
            var expected = new[] { "intro", "instr1", "instr2", "instr3", "instr4", "instr5", "results_pass" };
            int k = 0; foreach (var c in played) if (k < expected.Length && c == expected[k]) k++;
            Report("Every expected clip was started, in order", k == expected.Length, $"played [{string.Join(", ", played)}]");
            Report("Session result is Success (4/5) and the pass clip started", played.Contains("results_pass") && resultsShown, $"results shown {resultsShown}; realtime {Time.realtimeSinceStartup:0} s vs game time {Time.time:0} s");
            Report("No two voices audible at the same time", overlapFrames == 0, $"{overlapFrames} overlapping frames");
            log.Insert(0, $"Voice playback test: {pass} passed, {fail} failed\n\n");
            File.WriteAllText("Artifacts/QA/voice-timeline.txt", timeline.ToString());
            File.WriteAllText("Artifacts/QA/voice-playback.txt", log.ToString());
        }

        readonly Dictionary<AudioSource, (bool playing, AudioClip clip)> last = new Dictionary<AudioSource, (bool, AudioClip)>();

        void Update()
        {
            if (sources == null) return;
            int playing = 0;
            foreach (var s in sources)
            {
                if (!s) continue;
                bool p = s.isPlaying && s.clip;
                last.TryGetValue(s, out var prev);
                if (prev.clip != s.clip || prev.playing != (s.isPlaying && s.clip)) timeline.AppendLine($"t={Time.time:0.00} {s.gameObject.name}: clip {(s.clip ? s.clip.name : "none")} playing {s.isPlaying} pos {s.time:0.00}");
                // A clip was started (Play() assigns and starts it). Note: when play mode is driven by PlayModePump the
                // editor is paused between steps and Unity pauses audio output, so isPlaying is only true for one frame;
                // the order of started clips is what this test can verify. Audible playback needs an unpaused editor or the headset.
                if (s.clip && (prev.clip != s.clip || (p && !prev.playing))) played.Add(s.clip.name);
                last[s] = (p, s.clip);
                if (p) playing++;
            }
            if (playing > 1) overlapFrames++;
        }

        void Report(string name, bool ok, string detail)
        {
            if (ok) pass++; else fail++;
            log.AppendLine($"[{(ok ? "PASS" : "FAIL")}] {name}  ({detail})");
        }
    }
}
#endif

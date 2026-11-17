using System.Collections.Generic;
using UnityEngine;

namespace DesertDrive.RoadRules
{
    public enum WarningPriority { Low = 0, Medium = 1, High = 2 }

    // Single owner of rule-related warnings (voice + XR popup). Never overlaps audio:
    // higher priority interrupts lower, equal/lower priority queues briefly, repeats are rate-limited per id.
    // Instruction prompts (InstructionManager) keep precedence over Low/Medium warnings and are paused
    // only for High-priority safety warnings. Text is shown in the XR warning popup (VRHud), never on the car.
    [DefaultExecutionOrder(-40)]
    public class InstructorWarningManager : MonoBehaviour
    {
        public static InstructorWarningManager Instance { get; private set; }
        public AudioSource voice;
        [Tooltip("Legacy cockpit subtitle (unused; warnings appear in the XR popup).")]
        public TextMesh subtitle;
        public Renderer subtitleBacking;
        public DrivingSimulator simulator;
        public float queueTimeout = 4f;

        struct Pending { public string id, text; public WarningPriority priority; public float time; }
        readonly List<Pending> queue = new List<Pending>();
        readonly Dictionary<string, float> lastPlayed = new Dictionary<string, float>();
        readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        WarningPriority currentPriority;
        AudioSource pausedRoute;

        public string LastText { get; private set; }

        void Awake()
        {
            Instance = this;
            if (!simulator) simulator = FindFirstObjectByType<DrivingSimulator>();
            if (!voice) { voice = gameObject.AddComponent<AudioSource>(); voice.playOnAwake = false; voice.spatialBlend = 0; }
            if (subtitle) subtitle.gameObject.SetActive(false);
            if (subtitleBacking) subtitleBacking.enabled = false;
            DrivingSimulator.RestartListeners += ResetState;
        }

        void OnDestroy() { DrivingSimulator.RestartListeners -= ResetState; }

        AudioSource RouteVoice()
        {
            var im = DesertDrive.InstructionManager.Instance;
            if (im && im.voice && im.voice.isPlaying) return im.voice;
            if (simulator && simulator.voice && simulator.voice.isPlaying) return simulator.voice;
            return null;
        }

        AudioClip Clip(string id)
        {
            if (!clips.TryGetValue(id, out var c)) clips[id] = c = Resources.Load<AudioClip>("Voice/Rules/" + id);
            return c;
        }

        // Returns true if the warning was played or queued.
        public bool Warn(string id, string text, WarningPriority priority, float cooldown = 8f)
        {
            if (simulator && simulator.State != SessionState.Driving) return false;
            if (lastPlayed.TryGetValue(id, out float t) && Time.time - t < cooldown) return false;
            foreach (var p in queue) if (p.id == id) return false;
            bool busy = voice.isPlaying || RouteVoice();
            if (!busy) { Play(id, text, priority); return true; }
            if (voice.isPlaying && priority > currentPriority) { Play(id, text, priority); return true; }
            if (!voice.isPlaying && priority == WarningPriority.High) { Play(id, text, priority); return true; }
            queue.Add(new Pending { id = id, text = text, priority = priority, time = Time.time });
            queue.Sort((a, b) => b.priority.CompareTo(a.priority));
            if (queue.Count > 3) queue.RemoveAt(queue.Count - 1);
            return true;
        }

        void Play(string id, string text, WarningPriority priority)
        {
            voice.Stop();
            var route = RouteVoice();
            if (priority == WarningPriority.High && route) { route.Pause(); pausedRoute = route; }
            var clip = Clip(id);
            currentPriority = priority;
            lastPlayed[id] = Time.time;
            LastText = text;
            if (clip) { voice.clip = clip; voice.Play(); }
            else Debug.LogWarning("[Instructor] Missing voice clip Resources/Voice/Rules/" + id + " (text only).");
            if (DesertDrive.VRHud.Instance)
                DesertDrive.VRHud.Instance.ShowWarning(text, priority == WarningPriority.High ? DesertDrive.HudTone.High : priority == WarningPriority.Medium ? DesertDrive.HudTone.Medium : DesertDrive.HudTone.Low, (clip ? clip.length : 2f) + 1.5f);
        }

        void Update()
        {
            if (!voice.isPlaying && pausedRoute) { pausedRoute.UnPause(); pausedRoute = null; }
            // An instruction prompt started while a low/medium warning is speaking: yield to the instruction.
            if (voice.isPlaying && currentPriority < WarningPriority.High && RouteVoice() && !pausedRoute) voice.Stop();
            queue.RemoveAll(p => Time.time - p.time > queueTimeout);
            bool busy = voice.isPlaying || RouteVoice();
            if (!busy && queue.Count > 0)
            {
                var next = queue[0];
                queue.RemoveAt(0);
                Play(next.id, next.text, next.priority);
            }
        }

        public void ResetState() { queue.Clear(); lastPlayed.Clear(); if (voice) voice.Stop(); pausedRoute = null; LastText = null; }
    }
}

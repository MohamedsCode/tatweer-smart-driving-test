using System.Collections.Generic;
using UnityEngine;

namespace DesertDrive.RoadRules
{
    public enum WarningPriority { Low = 0, Medium = 1, High = 2 }

    // Single owner of rule-related voice prompts. Never overlaps audio:
    // higher priority interrupts lower, equal/lower priority queues briefly, repeats are rate-limited per id.
    // Route-navigation prompts from DrivingSimulator keep precedence over Low/Medium warnings and are paused
    // only for High-priority safety warnings.
    [DefaultExecutionOrder(-40)]
    public class InstructorWarningManager : MonoBehaviour
    {
        public static InstructorWarningManager Instance { get; private set; }
        public AudioSource voice;
        public TextMesh subtitle;
        public Renderer subtitleBacking;
        public DrivingSimulator simulator;
        public float queueTimeout = 4f;

        struct Pending { public string id, text; public WarningPriority priority; public float time; }
        readonly List<Pending> queue = new List<Pending>();
        readonly Dictionary<string, float> lastPlayed = new Dictionary<string, float>();
        readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        WarningPriority currentPriority;
        float subtitleUntil;
        bool simPausedByUs;

        void Awake()
        {
            Instance = this;
            if (!simulator) simulator = FindFirstObjectByType<DrivingSimulator>();
            if (!voice) { voice = gameObject.AddComponent<AudioSource>(); voice.playOnAwake = false; voice.spatialBlend = 0; }
            ShowSubtitle(false);
        }

        AudioClip Clip(string id)
        {
            if (!clips.TryGetValue(id, out var c)) clips[id] = c = Resources.Load<AudioClip>("Voice/Rules/" + id);
            return c;
        }

        // Returns true if the warning was played or queued.
        public bool Warn(string id, string text, WarningPriority priority, float cooldown = 8f)
        {
            if (lastPlayed.TryGetValue(id, out float t) && Time.time - t < cooldown) return false;
            foreach (var p in queue) if (p.id == id) return false;
            bool busy = voice.isPlaying || (simulator && simulator.voice && simulator.voice.isPlaying);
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
            if (priority == WarningPriority.High && simulator && simulator.voice && simulator.voice.isPlaying)
            {
                simulator.voice.Pause();
                simPausedByUs = true;
            }
            var clip = Clip(id);
            currentPriority = priority;
            lastPlayed[id] = Time.time;
            if (clip) { voice.clip = clip; voice.Play(); }
            else Debug.LogWarning("[Instructor] Missing voice clip Resources/Voice/Rules/" + id + " (subtitle only).");
            if (subtitle)
            {
                subtitle.text = text;
                subtitle.color = priority == WarningPriority.High ? new Color(1f, .45f, .4f) : priority == WarningPriority.Medium ? new Color(1f, .78f, .3f) : new Color(.85f, .93f, 1f);
                subtitleUntil = Time.time + (clip ? clip.length : 2f) + 1.5f;
                ShowSubtitle(true);
            }
        }

        void ShowSubtitle(bool on)
        {
            if (subtitle) subtitle.gameObject.SetActive(on);
            if (subtitleBacking) subtitleBacking.enabled = on;
        }

        void Update()
        {
            if (subtitle && subtitle.gameObject.activeSelf && Time.time > subtitleUntil) ShowSubtitle(false);
            if (!voice.isPlaying && simPausedByUs && simulator && simulator.voice) { simulator.voice.UnPause(); simPausedByUs = false; }
            // Route navigation started while a low/medium warning is speaking: yield to the route prompt.
            if (voice.isPlaying && currentPriority < WarningPriority.High && simulator && simulator.voice && simulator.voice.isPlaying && !simPausedByUs) voice.Stop();
            queue.RemoveAll(p => Time.time - p.time > queueTimeout);
            bool busy = voice.isPlaying || (simulator && simulator.voice && simulator.voice.isPlaying);
            if (!busy && queue.Count > 0)
            {
                var next = queue[0];
                queue.RemoveAt(0);
                Play(next.id, next.text, next.priority);
            }
        }

        public void ResetState() { queue.Clear(); lastPlayed.Clear(); voice.Stop(); ShowSubtitle(false); }
    }
}

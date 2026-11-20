using System.Collections.Generic;
using UnityEngine;

namespace Tatweer.RoadRules
{
    public enum WarningPriority { Low = 0, Medium = 1, High = 2 }

    // Single owner of rule-related warnings (voice + XR popup). Never overlaps audio:
    // Alerts are visual popups only (no voice); repeats are rate-limited per id.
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
            var im = Tatweer.InstructionManager.Instance;
            if (im && im.voice && im.voice.isPlaying) return im.voice;
            if (simulator && simulator.voice && simulator.voice.isPlaying) return simulator.voice;
            return null;
        }

        AudioClip Clip(string id)
        {
            if (!clips.TryGetValue(id, out var c)) clips[id] = c = Resources.Load<AudioClip>("Voice/Rules/" + id);
            return c;
        }

        // Rule alerts are visual only (HUD popup, priority-coloured, cooled down per id). The instructor's voice is
        // reserved for the driving instructions, so she never talks over herself or nags about mistakes.
        // "Ahead" notices the active instruction already gives (voice + navigation card) are not repeated as popups.
        static readonly System.Collections.Generic.HashSet<string> CoveredByInstruction = new System.Collections.Generic.HashSet<string> { "tl_ahead", "tl_wait_green", "stop_ahead", "ped_ahead" };

        public bool Warn(string id, string text, WarningPriority priority, float cooldown = 8f)
        {
            if (simulator && simulator.State != SessionState.Driving) return false;
            var imNow = Tatweer.InstructionManager.Instance;
            if (CoveredByInstruction.Contains(id) && imNow && imNow.Current >= 0) return true;
            if (lastPlayed.TryGetValue(id, out float t) && Time.time - t < cooldown) return false;
            lastPlayed[id] = Time.time;
            currentPriority = priority;
            LastText = text;
            if (Tatweer.VRHud.Instance)
                Tatweer.VRHud.Instance.ShowWarning(text, priority == WarningPriority.High ? Tatweer.HudTone.High : priority == WarningPriority.Medium ? Tatweer.HudTone.Medium : Tatweer.HudTone.Low, priority == WarningPriority.High ? 4f : 3f);
            if (priority == WarningPriority.High) Tatweer.UiKit.PlayAlertSound();       // audible without a voice
            return true;
        }

        public void ResetState() { queue.Clear(); lastPlayed.Clear(); if (voice) voice.Stop(); pausedRoute = null; LastText = null; }
    }
}

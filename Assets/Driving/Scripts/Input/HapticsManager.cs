using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

namespace Tatweer
{
    // Event-based Touch controller haptics through the XR haptic impulse API (mapped to the OpenXR haptic
    // output action by the OpenXR plugin). Short, comfortable pulses with per-event cooldowns; no continuous
    // vibration and nothing during ordinary steering. Can be switched off in the menus (PlayerPrefs "Haptics").
    [DefaultExecutionOrder(-60)]
    public class HapticsManager : MonoBehaviour
    {
        public enum Kind { Grab, Release, HardBrake, Curb, Collision, Success, UiSelect, UiHover, Bump, Rumble }
        public static HapticsManager Instance { get; private set; }
        public DrivingSimulator simulator;
        public bool Enabled { get; private set; } = true;
        public float hardBrakeDecel = 6.5f;     // m/s^2 that counts as unusually hard braking

        struct Spec { public float amp, dur, cooldown; }
        static readonly Dictionary<Kind, Spec> Specs = new Dictionary<Kind, Spec>
        {
            { Kind.Grab, new Spec { amp = .18f, dur = .03f, cooldown = .2f } },
            { Kind.Release, new Spec { amp = .1f, dur = .02f, cooldown = .2f } },
            { Kind.HardBrake, new Spec { amp = .3f, dur = .09f, cooldown = 2.5f } },
            { Kind.Curb, new Spec { amp = .22f, dur = .05f, cooldown = .8f } },
            { Kind.Collision, new Spec { amp = .5f, dur = .14f, cooldown = .6f } },
            { Kind.Success, new Spec { amp = .25f, dur = .1f, cooldown = 1f } },
            { Kind.UiSelect, new Spec { amp = .12f, dur = .025f, cooldown = .1f } },
            { Kind.UiHover, new Spec { amp = .05f, dur = .012f, cooldown = .06f } },
            { Kind.Bump, new Spec { amp = .2f, dur = .045f, cooldown = .12f } },        // wheel over a kerb edge / road joint
            { Kind.Rumble, new Spec { amp = .11f, dur = .03f, cooldown = .1f } },       // rumble strip: short, repeated taps
        };
        readonly Dictionary<Kind, float> last = new Dictionary<Kind, float>();
        float prevSpeed;
        public int PulsesSent { get; private set; }     // for tests
        public Kind LastKind { get; private set; }

        void Awake()
        {
            Instance = this;
            Enabled = PlayerPrefs.GetInt("Haptics", 1) == 1;
        }

        void Start()
        {
            if (!simulator) simulator = FindFirstObjectByType<DrivingSimulator>();
            if (simulator && simulator.Car) simulator.Car.Impact += OnImpact;
        }

        void OnDestroy() { if (simulator && simulator.Car) simulator.Car.Impact -= OnImpact; }

        public void SetEnabled(bool on) { Enabled = on; PlayerPrefs.SetInt("Haptics", on ? 1 : 0); PlayerPrefs.Save(); }

        // strength 0..1 scales amplitude and duration within comfortable limits.
        public void Pulse(XRNode node, Kind kind, float strength = 1f)
        {
            if (!Enabled) return;
            var s = Specs[kind];
            if (last.TryGetValue(kind, out float t) && Time.unscaledTime - t < s.cooldown) return;
            last[kind] = Time.unscaledTime;
            float amp = Mathf.Clamp(s.amp * Mathf.Lerp(.6f, 1.4f, strength), 0, .8f), dur = Mathf.Clamp(s.dur * Mathf.Lerp(.7f, 1.6f, strength), .01f, .25f);
            PulsesSent++; LastKind = kind;
            var d = InputDevices.GetDeviceAtXRNode(node);
            if (d.isValid && d.TryGetHapticCapabilities(out var caps) && caps.supportsImpulse) d.SendHapticImpulse(0, amp, dur);
        }

        public void PulseBoth(Kind kind, float strength = 1f)
        {
            if (!Enabled) return;
            var s = Specs[kind];
            if (last.TryGetValue(kind, out float t) && Time.unscaledTime - t < s.cooldown) return;
            Pulse(XRNode.LeftHand, kind, strength);
            last.Remove(kind);
            Pulse(XRNode.RightHand, kind, strength);
        }

        void OnImpact(float kmh, Collision c)
        {
            if (!simulator || simulator.State != SessionState.Driving) return;
            if (kmh < 4f) PulseBoth(Kind.Curb, .5f);
            else PulseBoth(Kind.Collision, Mathf.Clamp01((kmh - 4f) / 30f));
        }

        void FixedUpdate()
        {
            if (!simulator || !simulator.Car || simulator.State != SessionState.Driving) { prevSpeed = 0; return; }
            float v = simulator.Car.SpeedKmh / 3.6f;
            float decel = (prevSpeed - v) / Time.fixedDeltaTime;
            if (decel > hardBrakeDecel && prevSpeed > 8f && simulator.Car.brake > .6f) Pulse(XRNode.LeftHand, Kind.HardBrake);
            prevSpeed = v;
        }
    }
}

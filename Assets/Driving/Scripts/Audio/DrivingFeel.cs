using Tatweer.RoadRules;
using UnityEngine;

namespace Tatweer
{
    // What the road feels like through the car (audio + short controller pulses; nothing here touches the physics):
    //  - tyre squeal when the tyres work near their grip limit (hard cornering or an emergency stop)
    //  - a thump through the wheel that rolls over a kerb edge or drops off one (per wheel, left / right hand)
    //  - rumble strips: the profiled edge and centre lines of the fast roads (arterials, boulevards) buzz when a wheel
    //    rides on them - an early "you are drifting" cue
    //  - road joints: occasional patched joints in the asphalt, "ta-dum" as the front then the rear axle crosses
    //  - space: the cabin picks up a little echo between tall buildings and under structures (reverb on the listener)
    // All sounds are synthesised here once at start-up (offline, no assets). Haptics follow the in-game setting and
    // stay short (no continuous vibration).
    [DefaultExecutionOrder(120)]
    public class DrivingFeel : MonoBehaviour
    {
        public DrivingSimulator simulator;
        public float squealStart = .66f, squealFull = .95f;      // cornering tops out at ~.75 (soft limit), full ABS stop ~.97
        public int BumpsPlayed { get; private set; }
        public int JointsPlayed { get; private set; }
        public float RumbleLevel { get; private set; }
        public float SquealLevel { get; private set; }
        public float Enclosure { get; private set; }

        VehicleController car;
        AudioSource squeal, rumble, bump;
        AudioClip squealClip, rumbleClip, thumpClip, jointClip;
        AudioReverbFilter reverb;
        RoadNetwork net;
        int lastSeg = -1; float lastAlong; float rearJointAt = -1;
        float nextProbe, enclosureTarget;
        float lastRumblePulse;
        const int Rate = 22050;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            var sim = FindFirstObjectByType<DrivingSimulator>();
            if (!sim || FindFirstObjectByType<DrivingFeel>()) return;
            sim.gameObject.AddComponent<DrivingFeel>().simulator = sim;
        }

        void Start()
        {
            if (!simulator) simulator = FindFirstObjectByType<DrivingSimulator>();
            car = simulator ? simulator.Car : null;
            if (!car) { enabled = false; return; }
            net = RoadNetwork.Instance;
            squealClip = MakeSqueal(); rumbleClip = MakeRumble(); thumpClip = MakeThump(.32f, 62f, .9f); jointClip = MakeThump(.18f, 95f, .45f);
            var t = car.transform;
            squeal = Loop("Tyre squeal", t, new Vector3(0, .4f, .3f), squealClip);
            rumble = Loop("Rumble strip", t, new Vector3(0, .4f, 1.2f), rumbleClip);
            bump = Source("Wheel impacts", t, new Vector3(0, .4f, .6f));
            car.WheelBump += OnWheelBump;
            var listener = FindFirstObjectByType<AudioListener>();
            if (listener)
            {
                reverb = listener.GetComponent<AudioReverbFilter>();
                if (!reverb) reverb = listener.gameObject.AddComponent<AudioReverbFilter>();
                reverb.reverbPreset = AudioReverbPreset.User;
                reverb.dryLevel = 0; reverb.room = -10000; reverb.roomHF = -1200; reverb.decayHFRatio = .6f;
                reverb.reflectionsLevel = -10000; reverb.reverbLevel = -10000; reverb.diffusion = 80; reverb.density = 70;
                reverb.enabled = false;
            }
        }

        void OnDestroy() { if (car) car.WheelBump -= OnWheelBump; }

        bool Driving => simulator && simulator.State == SessionState.Driving && !simulator.Paused;

        // ------------------------------------------------------------------ per-frame
        void Update()
        {
            if (!car) return;
            float dt = Time.deltaTime;
            bool live = Driving && car.Grounded;
            float speed = car.SpeedKmh / 3.6f;

            // tyre squeal
            float sq = live && speed > 3f ? Mathf.InverseLerp(squealStart, squealFull, car.GripUsage) : 0;
            SquealLevel = Mathf.MoveTowards(SquealLevel, sq, dt * (sq > SquealLevel ? 6f : 3f));
            Drive(squeal, SquealLevel * .5f, .92f + SquealLevel * .14f + Mathf.Sin(Time.time * 7.3f) * .015f);

            // rumble strips + road joints (needs the road network)
            float rum = 0;
            if (live && net && speed > 4f)
            {
                var loc = net.PlayerLocation;
                if (loc.valid && !loc.inJunction)
                {
                    var seg = net.data.segments[loc.segment];
                    float travel = Mathf.Sign(Vector3.Dot(net.Player.forward, loc.tangent));
                    float s = loc.lateral * travel;
                    bool fast = seg.type == RoadType.PerimeterArterial || seg.type == RoadType.DowntownBoulevard;
                    if (fast)
                    {
                        float half = Mathf.Abs(car.wheelAnchors[0].x);
                        float right = s + half, left = s - half;
                        float median = net.MedianHalfAt(seg, loc.along);
                        bool onEdge = Mathf.Abs(right - seg.edgeLineOffset) < .17f, onCentre = Mathf.Abs(left - median) < .17f;
                        if (onEdge || onCentre)
                        {
                            rum = 1;
                            if (Time.time - lastRumblePulse > .11f)
                            {
                                lastRumblePulse = Time.time;
                                HapticsManager.Instance?.Pulse(onEdge ? UnityEngine.XR.XRNode.RightHand : UnityEngine.XR.XRNode.LeftHand, HapticsManager.Kind.Rumble, Mathf.Clamp01(speed / 25f));
                            }
                        }
                    }
                    Joints(loc, travel, speed);
                }
                else lastSeg = -1;
            }
            else lastSeg = -1;
            RumbleLevel = Mathf.MoveTowards(RumbleLevel, rum, dt * 12f);
            // the strip's grooves sit ~0.3 m apart: buzz frequency follows road speed (clip pulses at 50 Hz)
            Drive(rumble, RumbleLevel * .45f, Mathf.Clamp(speed / .3f / 50f, .35f, 2.4f));

            if (rearJointAt > 0 && Time.time >= rearJointAt) { rearJointAt = -1; PlayJoint(.75f); }

            // space / echo
            if (Time.time >= nextProbe) { nextProbe = Time.time + .3f; enclosureTarget = Probe(); }
            Enclosure = Mathf.MoveTowards(Enclosure, enclosureTarget, dt * .8f);
            ApplyReverb(Enclosure);
        }

        static void Drive(AudioSource s, float volume, float pitch)
        {
            if (!s) return;
            s.volume = volume; s.pitch = pitch;
            if (volume > .002f && !s.isPlaying) s.Play();
            else if (volume <= .002f && s.isPlaying) s.Pause();
        }

        // Patched joints across the carriageway at pseudo-random spots 60-110 m apart (stable per segment).
        void Joints(RoadLocation loc, float travel, float speed)
        {
            if (loc.segment != lastSeg) { lastSeg = loc.segment; lastAlong = loc.along; return; }
            float a0 = lastAlong, a1 = loc.along; lastAlong = a1;
            if (speed < 7f || Mathf.Abs(a1 - a0) > 10f) return;
            float lo = Mathf.Min(a0, a1), hi = Mathf.Max(a0, a1);
            // joints at j_k = k * 85 + hash offset
            int k0 = Mathf.FloorToInt(lo / 85f), k1 = Mathf.FloorToInt(hi / 85f);
            for (int k = k0; k <= k1; k++)
            {
                float j = k * 85f + Hash(loc.segment, k) * 50f;
                if (j > lo && j <= hi)
                {
                    PlayJoint(1f);
                    rearJointAt = Time.time + car.wheelBase / Mathf.Max(speed, 1f);
                    HapticsManager.Instance?.PulseBoth(HapticsManager.Kind.Bump, .25f);
                }
            }
        }

        static float Hash(int a, int b) { uint h = (uint)(a * 73856093) ^ (uint)(b * 19349663); h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15; return (h & 0xffff) / 65535f; }

        void PlayJoint(float v)
        {
            if (!bump || !jointClip) return;
            bump.pitch = Random.Range(.94f, 1.06f);
            bump.PlayOneShot(jointClip, .55f * v);
            JointsPlayed++;
        }

        readonly float[] wheelBumpAt = new float[8];
        void OnWheelBump(int wheel, float step)
        {
            if (!Driving || !bump || wheel < 0 || wheel >= wheelBumpAt.Length) return;
            if (Mathf.Abs(step) < .05f || Time.time - wheelBumpAt[wheel] < .35f) return;          // one thump per kerb edge per wheel
            wheelBumpAt[wheel] = Time.time;
            float h = Mathf.Abs(step);
            float strength = Mathf.Clamp01((h - .03f) / .14f);
            bump.pitch = step > 0 ? Random.Range(.95f, 1.05f) : Random.Range(.82f, .9f);     // drops sound deeper
            bump.PlayOneShot(thumpClip, Mathf.Lerp(.35f, .9f, strength));
            BumpsPlayed++;
            var hand = wheel % 2 == 0 ? UnityEngine.XR.XRNode.LeftHand : UnityEngine.XR.XRNode.RightHand;
            HapticsManager.Instance?.Pulse(hand, HapticsManager.Kind.Bump, strength);
        }

        // Rough enclosure 0..1 from a few rays around the car: buildings close on both sides (street canyon) and
        // anything overhead (underpass, shade structures).
        float Probe()
        {
            var t = car.transform;
            Vector3 o = t.position + Vector3.up * 2.2f;
            int mask = Physics.DefaultRaycastLayers & ~(1 << 30);              // rays start above the car, so it never hits itself
            // only big structures count (building colliders), not palm trunks or poles
            float side(Vector3 dir) => Physics.Raycast(o + Vector3.up * 5f, dir, out var hit, 42f, mask, QueryTriggerInteraction.Ignore) && !hit.rigidbody && hit.collider.bounds.size.y > 8f ? 1f - hit.distance / 42f : 0f;
            float l = side(-t.right), r = side(t.right);
            float canyon = Mathf.Min(l, r) * 1.5f + Mathf.Max(l, r) * .25f;             // both sides built up = street canyon
            float over = Physics.Raycast(o, Vector3.up, out var oh, 14f, mask, QueryTriggerInteraction.Ignore) && !oh.rigidbody ? 1f - oh.distance / 14f * .5f : 0f;
            return Mathf.Clamp01(Mathf.Max(canyon, over));
        }

        void ApplyReverb(float e)
        {
            if (!reverb) return;
            bool on = e > .02f;
            if (reverb.enabled != on) reverb.enabled = on;
            if (!on) return;
            // subtle: the cabin is closed, so only a hint of the street's reflections comes through
            reverb.room = Mathf.Lerp(-3200f, -1500f, e);
            reverb.reflectionsLevel = Mathf.Lerp(-2600f, -1200f, e);
            reverb.reverbLevel = Mathf.Lerp(-2800f, -1300f, e);
            reverb.decayTime = Mathf.Lerp(.7f, 1.6f, e);
            reverb.reflectionsDelay = Mathf.Lerp(.03f, .012f, e);
        }

        // ------------------------------------------------------------------ sources and synthesis
        AudioSource Source(string name, Transform parent, Vector3 local)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false); go.transform.localPosition = local;
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false; s.spatialBlend = .8f; s.minDistance = .6f; s.maxDistance = 10f; s.dopplerLevel = 0;
            var amb = AmbientAudio.Instance; if (amb && amb.vehicleGroup) s.outputAudioMixerGroup = amb.vehicleGroup;
            return s;
        }

        AudioSource Loop(string name, Transform parent, Vector3 local, AudioClip clip)
        {
            var s = Source(name, parent, local); s.clip = clip; s.loop = true; s.volume = 0; return s;
        }

        // 1 s seamless loop: rubber squeal = a few narrow tones (integer Hz, so the loop is seamless) with chatter.
        static AudioClip MakeSqueal()
        {
            var d = new float[Rate];
            float[] f = { 980, 1460, 1940, 2410 }; float[] a = { .5f, .28f, .14f, .07f };
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, v = 0;
                for (int k = 0; k < f.Length; k++)
                    v += a[k] * Mathf.Sin(2 * Mathf.PI * (f[k] * t) + 2.2f * Mathf.Sin(2 * Mathf.PI * (7 + k * 4) * t));
                v *= .7f + .3f * Mathf.Sin(2 * Mathf.PI * 23 * t) * Mathf.Sin(2 * Mathf.PI * 3 * t);     // chatter
                d[i] = v * .55f;
            }
            var c = AudioClip.Create("tyre_squeal", d.Length, 1, Rate, false); c.SetData(d, 0); return c;
        }

        // 1 s loop of 50 groove impacts (each a short low "thud" with grit); pitch scales the buzz with speed.
        static AudioClip MakeRumble()
        {
            var d = new float[Rate];
            var rnd = new System.Random(5);
            int period = Rate / 50;
            for (int i = 0; i < d.Length; i++)
            {
                int p = i % period; float tp = p / (float)Rate;
                float env = Mathf.Exp(-tp * 160f);
                float v = Mathf.Sin(2 * Mathf.PI * 110 * tp) * env + ((float)rnd.NextDouble() - .5f) * env * .5f;
                d[i] = v * .6f;
            }
            var c = AudioClip.Create("rumble_strip", d.Length, 1, Rate, false); c.SetData(d, 0); return c;
        }

        // Short impact: a low decaying tone plus a click of grit.
        static AudioClip MakeThump(float seconds, float freq, float grit)
        {
            int n = Mathf.RoundToInt(seconds * Rate);
            var d = new float[n]; var rnd = new System.Random(9);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float body = Mathf.Sin(2 * Mathf.PI * freq * t * (1 - t * .8f)) * Mathf.Exp(-t * 22f);
                float click = ((float)rnd.NextDouble() - .5f) * Mathf.Exp(-t * 260f) * grit;
                d[i] = Mathf.Clamp((body * .8f + click) * Mathf.Min(1, t * 900f), -1, 1);
            }
            var c = AudioClip.Create("road_thump", n, 1, Rate, false); c.SetData(d, 0); return c;
        }
    }
}

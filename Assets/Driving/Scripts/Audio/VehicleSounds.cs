using UnityEngine;

namespace Tatweer
{
    // Short vehicle sound effects, synthesised offline (Tools/Audio/generate_vehicle_fx.py):
    //  - turn-signal relay tick / tock, in sync with the dashboard indicator lamp
    //  - the driver's door closing when a drive starts
    //  - a rubber thump when a tyre strikes a kerb, a heavier one for collisions
    // Routed to the mixer's Vehicle group; positioned in the cabin.
    [DefaultExecutionOrder(110)]
    public class VehicleSounds : MonoBehaviour
    {
        public static VehicleSounds Instance { get; private set; }
        public DrivingSimulator simulator;
        public int TicksPlayed { get; private set; }
        public int DoorsPlayed { get; private set; }
        public int ThumpsPlayed { get; private set; }

        AudioSource dash, door, wheel;
        AudioClip tick, tock, doorClose, kerbThump, kerbScrub;
        bool lastPhase; int lastIndicator; float lastThump = -10;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            var sim = FindFirstObjectByType<DrivingSimulator>();
            if (!sim || FindFirstObjectByType<VehicleSounds>()) return;
            var s = sim.gameObject.AddComponent<VehicleSounds>(); s.simulator = sim;
        }

        void Awake() { Instance = this; }

        void Start()
        {
            if (!simulator || !simulator.Car) { enabled = false; return; }
            const string path = "Audio/Vehicle/";
            tick = Resources.Load<AudioClip>(path + "indicator_tick"); tock = Resources.Load<AudioClip>(path + "indicator_tock");
            doorClose = Resources.Load<AudioClip>(path + "door_close");
            kerbThump = Resources.Load<AudioClip>(path + "kerb_thump"); kerbScrub = Resources.Load<AudioClip>(path + "kerb_scrub");
            var car = simulator.Car.transform;
            dash = Source("Indicator relay", car, new Vector3(-.35f, 1.15f, .55f), .55f);
            door = Source("Driver door", car, new Vector3(-.85f, 1.1f, -.1f), .8f);
            wheel = Source("Tyres", car, new Vector3(0, .4f, .6f), .9f);
            DrivingSimulator.SessionStarted += OnSessionStarted;
            simulator.Car.Impact += OnImpact;
        }

        void OnDestroy()
        {
            DrivingSimulator.SessionStarted -= OnSessionStarted;
            if (simulator && simulator.Car) simulator.Car.Impact -= OnImpact;
        }

        AudioSource Source(string name, Transform parent, Vector3 local, float volume)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false); go.transform.localPosition = local;
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false; s.spatialBlend = .85f; s.minDistance = .5f; s.maxDistance = 8f; s.volume = volume; s.dopplerLevel = 0;
            var amb = AmbientAudio.Instance; if (amb && amb.vehicleGroup) s.outputAudioMixerGroup = amb.vehicleGroup;
            return s;
        }

        // The driver's door closes when the driver gets in: once per user (intro seat entry), not at every restart.
        bool doorDone;
        public void PlayDoorClose()
        {
            if (!doorClose || !door) return;
            door.pitch = 1f; door.PlayOneShot(doorClose); DoorsPlayed++; doorDone = true;
        }
        public void PlayDoorOpen()
        {
            if (!doorClose || !door) return;
            door.pitch = 1.35f; door.PlayOneShot(doorClose, .35f);      // a lighter latch click
        }

        void OnSessionStarted()
        {
            if (doorDone) return;
            PlayDoorClose();
        }

        void OnImpact(float kmh, Collision c)
        {
            if (simulator.State != SessionState.Driving || Time.time - lastThump < .25f || !wheel) return;
            lastThump = Time.time;
            if (kmh < 4f)
            {
                wheel.pitch = Random.Range(.92f, 1.06f);
                wheel.PlayOneShot(kerbThump, Mathf.Lerp(.35f, .8f, kmh / 4f));
                if (kerbScrub) wheel.PlayOneShot(kerbScrub, .35f);
            }
            else
            {
                wheel.pitch = Random.Range(.7f, .8f);
                wheel.PlayOneShot(kerbThump, 1f);
            }
            ThumpsPlayed++;
        }

        void Update()
        {
            if (!dash || !tick) return;
            int ind = simulator.Indicator;
            bool phase = ind != 0 && simulator.Blink % .8f < .4f;      // same phase as the dashboard lamp
            if (ind != lastIndicator) { lastIndicator = ind; lastPhase = false; }
            if (ind != 0 && phase != lastPhase && !simulator.Paused)
            {
                dash.PlayOneShot(phase ? tick : tock, .8f);
                TicksPlayed++;
            }
            lastPhase = phase;
        }
    }
}

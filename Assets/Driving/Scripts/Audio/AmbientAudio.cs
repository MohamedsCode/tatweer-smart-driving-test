using UnityEngine;
using UnityEngine.Audio;

namespace Tatweer
{
    // Quiet city ambience and vehicle sound. Priority (AudioMixer groups, highest first): instructor voice,
    // warnings, vehicle, ambience. Ambience and vehicle sounds duck automatically while any voice is speaking so
    // the instructor is always the clearest sound. Outside sounds are muffled (cabin low-pass) because the player
    // sits inside the car. Levels: Off / Low / Normal (PlayerPrefs "Ambience").
    [DefaultExecutionOrder(150)]
    public class AmbientAudio : MonoBehaviour
    {
        public static AmbientAudio Instance { get; private set; }
        public DrivingSimulator simulator;
        public AudioMixerGroup voiceGroup, warningGroup, vehicleGroup, ambienceGroup;
        [Header("Base volumes (deliberately low)")]
        AudioLowPassFilter windLp;
        public float bedVolume = .14f, windVolume = .075f, birdVolume = .22f, engineVolume = .16f, roadVolume = .2f, speedWindVolume = .25f;
        [Header("Gain while the instructor speaks (graded: the car itself barely dips, so it never 'pumps')")]
        public float duckAmbience = .45f, duckTraffic = .5f, duckVehicle = .75f;
        public float duckAttack = .15f, duckRelease = .6f, duckHold = .25f;     // hold bridges gaps between sentences

        AudioSource bed, wind, engine, road, bird, speedWind;
        AudioLowPassFilter roadLp, speedWindLp;
        PatrolDashboard dash;
        AudioClip[] birds;
        float duck = 1, open = 1, lastSpeech = -9, nextBird, level = 1;
        public float TrafficGain { get; private set; } = 1f;               // read by AI traffic engines
        // Intro control: the engine is off until ignition (0..1 ramps), the city bed is lowered in the showroom.
        public float EngineLevel = 1f, CityLevel = 1f;
        static readonly string[] LevelNames = { "Off", "Low", "Normal" };
        int levelIndex = 2;
        public string LevelName => LevelNames[levelIndex];
        public float Duck => duck;

        void Awake()
        {
            Instance = this;
            levelIndex = Mathf.Clamp(PlayerPrefs.GetInt("Ambience", 2), 0, 2);
            level = levelIndex == 0 ? 0 : levelIndex == 1 ? .55f : 1f;
        }

        void Start()
        {
            if (!simulator) simulator = FindFirstObjectByType<DrivingSimulator>();
            var path = "Audio/Ambience/";
            bed = Loop("City ambience", Resources.Load<AudioClip>(path + "city_bed"), ambienceGroup, transform, 0, true);
            wind = Loop("Wind", Resources.Load<AudioClip>(path + "wind"), ambienceGroup, transform, 0, true);
            birds = new[] { Resources.Load<AudioClip>(path + "bird_1"), Resources.Load<AudioClip>(path + "bird_2"), Resources.Load<AudioClip>(path + "bird_3"), Resources.Load<AudioClip>(path + "bird_4") };
            var birdGo = new GameObject("Bird emitter"); birdGo.transform.SetParent(transform, false);
            bird = birdGo.AddComponent<AudioSource>(); Setup(bird, ambienceGroup, 1f); bird.minDistance = 4; bird.maxDistance = 60; bird.rolloffMode = AudioRolloffMode.Logarithmic;
            var car = simulator ? simulator.vehicle.transform : transform;
            engine = Loop("Engine", Resources.Load<AudioClip>(path + "engine"), vehicleGroup, car, .35f, false);
            engine.transform.localPosition = new Vector3(0, 1f, 1.9f);
            road = Loop("Road noise", Resources.Load<AudioClip>(path + "road"), vehicleGroup, car, .2f, false);
            road.transform.localPosition = new Vector3(0, .5f, 0);
            // cabin muffling for the outside world
            foreach (var s in new[] { bed, wind }) { var lp = s.gameObject.AddComponent<AudioLowPassFilter>(); lp.cutoffFrequency = 2200; }
            windLp = wind.GetComponent<AudioLowPassFilter>();
            // air over the body: silent in town, rises with speed squared (separate from the outdoor breeze)
            speedWind = Loop("Speed wind", wind.clip, vehicleGroup, car, .3f, false);
            speedWind.transform.localPosition = new Vector3(0, 1.3f, .8f);
            speedWindLp = speedWind.gameObject.AddComponent<AudioLowPassFilter>(); speedWindLp.cutoffFrequency = 700;
            roadLp = road.gameObject.AddComponent<AudioLowPassFilter>(); roadLp.cutoffFrequency = 700;
            bird.minDistance = 8;
            dash = FindFirstObjectByType<PatrolDashboard>();
            bed.time = Random.Range(0, bed.clip ? bed.clip.length : 0); bed.Play(); wind.Play(); engine.Play(); road.Play();
            if (speedWind.clip) { speedWind.time = Random.Range(0, speedWind.clip.length); speedWind.Play(); }
            nextBird = Time.time + Random.Range(6, 14);
            if (voiceGroup || warningGroup) RouteVoices();
        }

        AudioSource Loop(string name, AudioClip clip, AudioMixerGroup g, Transform parent, float spatial, bool startRandom)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            var s = go.AddComponent<AudioSource>(); Setup(s, g, spatial);
            s.clip = clip; s.loop = true; s.volume = 0;
            return s;
        }

        static void Setup(AudioSource s, AudioMixerGroup g, float spatial)
        {
            s.playOnAwake = false; s.spatialBlend = spatial; s.outputAudioMixerGroup = g; s.dopplerLevel = 0; s.priority = 200;
        }

        // Instructor and warning voices go to their own (louder, never ducked) groups.
        void RouteVoices()
        {
            if (simulator && simulator.voice) simulator.voice.outputAudioMixerGroup = voiceGroup;
            if (InstructionManager.Instance && InstructionManager.Instance.voice) InstructionManager.Instance.voice.outputAudioMixerGroup = voiceGroup;
            if (RoadRules.InstructorWarningManager.Instance && RoadRules.InstructorWarningManager.Instance.voice) RoadRules.InstructorWarningManager.Instance.voice.outputAudioMixerGroup = warningGroup;
        }

        public void CycleLevel()
        {
            levelIndex = (levelIndex + 2) % 3;          // Normal -> Low -> Off -> Normal
            level = levelIndex == 0 ? 0 : levelIndex == 1 ? .55f : 1f;
            PlayerPrefs.SetInt("Ambience", levelIndex); PlayerPrefs.Save();
        }

        bool VoiceSpeaking()
        {
            if (simulator && simulator.voice && simulator.voice.isPlaying) return true;
            var im = InstructionManager.Instance; if (im && im.voice && im.voice.isPlaying) return true;
            var w = RoadRules.InstructorWarningManager.Instance; if (w && w.voice && w.voice.isPlaying) return true;
            return false;
        }

        void Update()
        {
            if (!simulator) return;
            float dt = Time.unscaledDeltaTime, now = Time.unscaledTime;
            if (VoiceSpeaking()) lastSpeech = now;
            bool duckOn = now - lastSpeech < duckHold;
            open = Mathf.MoveTowards(open, duckOn ? 0f : 1f, dt / (duckOn ? duckAttack : duckRelease));
            duck = Mathf.Lerp(duckAmbience, 1f, open);
            float dV = Mathf.Lerp(duckVehicle, 1f, open);
            TrafficGain = Mathf.Lerp(duckTraffic, 1f, open);
            bool paused = simulator.State == SessionState.Paused;
            float a = level * duck * (paused ? .5f : 1f), run = paused ? 0f : 1f;
            var car = simulator.Car;
            float kmh = car ? car.SpeedKmh : 0, load = car ? car.throttle : 0;
            bed.volume = bedVolume * a * CityLevel;
            // outdoor breeze, subtle: it swells with the same gusts that bend the trees (Wind.hlsl WindGust at the car),
            // brightens a little in a gust and drifts gently across the stereo field; muffled by the cabin
            Vector3 wp = car ? car.transform.position : transform.position;
            float t = Time.timeSinceLevelLoad;
            float gust = .55f + .45f * Mathf.Sin(t * .21f + wp.x * .011f + wp.z * .017f) * Mathf.Sin(t * .13f + wp.x * .007f - wp.z * .009f + 1.3f);
            float flutter = .85f + .15f * Mathf.Sin(t * .9f + 1.7f) * Mathf.Sin(t * 1.7f);
            wind.volume = windVolume * a * CityLevel * Mathf.Lerp(.55f, 1.6f, gust) * flutter;
            wind.pitch = .94f + .1f * gust;
            wind.panStereo = .25f * Mathf.Sin(t * .07f);
            if (windLp) windLp.cutoffFrequency = Mathf.Lerp(1100f, 2600f, gust);
            // engine pitch follows the tachometer (same automatic-gearbox RPM the driver sees), modest range
            float rpm = dash ? dash.Rpm : (kmh < 1 ? 750f : 1300f + kmh * 25f);
            float rpmN = Mathf.InverseLerp(750f, 5200f, rpm);
            engine.pitch = Mathf.Lerp(engine.pitch, Mathf.Lerp(.92f, 1.9f, rpmN), 1 - Mathf.Exp(-8 * dt));
            engine.volume = engineVolume * Mathf.Lerp(.6f, 1.25f, Mathf.Max(rpmN * .6f, load)) * dV * run * EngineLevel;
            // tyres: low rumble in town, brighter hiss with speed
            float sN = Mathf.Clamp01(kmh / 80f);
            road.volume = roadVolume * Mathf.Pow(sN, .7f) * dV * run; road.pitch = .8f + .35f * sN;
            roadLp.cutoffFrequency = Mathf.Lerp(700f, 4000f, sN);
            float w = Mathf.Clamp01((kmh - 25f) / 75f);
            speedWind.volume = speedWindVolume * w * w * dV * run; speedWind.pitch = .75f + .45f * w;
            speedWindLp.cutoffFrequency = Mathf.Lerp(700f, 2600f, w);
            // occasional distant bird, placed in the world near the player (localized, never constant)
            if (Time.time > nextBird && level > 0 && birds.Length > 0)
            {
                nextBird = Time.time + Random.Range(12f, 30f);
                if (kmh > 40f) return;                                              // birds are heard when slow / stopped
                Vector3 p = simulator.vehicle.position + Quaternion.Euler(0, Random.Range(0, 360f), 0) * Vector3.forward * Random.Range(15f, 35f) + Vector3.up * Random.Range(4f, 9f);
                bird.transform.position = p;
                bird.PlayOneShot(birds[Random.Range(0, birds.Length)], birdVolume * a * Random.Range(.6f, 1f));
            }
        }
    }
}

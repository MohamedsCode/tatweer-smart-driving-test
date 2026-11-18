using UnityEngine;
using UnityEngine.Audio;

namespace DesertDrive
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
        public float bedVolume = .14f, windVolume = .07f, birdVolume = .09f, engineVolume = .16f, roadVolume = .2f;
        public float duckTo = .4f;

        AudioSource bed, wind, engine, road, bird;
        AudioClip[] birds;
        float duck = 1, nextBird, level = 1;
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
            bed.time = Random.Range(0, bed.clip ? bed.clip.length : 0); bed.Play(); wind.Play(); engine.Play(); road.Play();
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
            float dt = Time.unscaledDeltaTime;
            duck = Mathf.MoveTowards(duck, VoiceSpeaking() ? duckTo : 1f, dt * (VoiceSpeaking() ? 3f : .8f));
            bool paused = simulator.State == SessionState.Paused;
            float a = level * duck * (paused ? .5f : 1f);
            var car = simulator.Car;
            float kmh = car ? car.SpeedKmh : 0;
            bed.volume = bedVolume * a;
            wind.volume = windVolume * a * (1 + kmh / 120f);                  // a little more air at speed
            // engine: pitch follows a simple automatic-gearbox RPM model; volume rises gently with load
            float load = car ? car.throttle : 0;
            float band = Mathf.Repeat(kmh, 22f) / 22f;
            float rpmN = kmh < 1 ? 0 : .25f + .55f * band + .2f * load;
            engine.pitch = Mathf.Lerp(engine.pitch, 1f + rpmN * 1.6f, 1 - Mathf.Exp(-6 * dt));
            engine.volume = engineVolume * Mathf.Lerp(.55f, 1.4f, Mathf.Max(rpmN, load * .6f)) * duck * (paused ? 0 : 1);
            road.volume = roadVolume * Mathf.Clamp01(kmh / 90f) * duck * (paused ? 0 : 1);
            road.pitch = .85f + .3f * Mathf.Clamp01(kmh / 120f);
            // occasional distant bird, placed in the world near the player (localized, never constant)
            if (Time.time > nextBird && level > 0 && birds.Length > 0)
            {
                nextBird = Time.time + Random.Range(12f, 30f);
                Vector3 p = simulator.vehicle.position + Quaternion.Euler(0, Random.Range(0, 360f), 0) * Vector3.forward * Random.Range(15f, 35f) + Vector3.up * Random.Range(4f, 9f);
                bird.transform.position = p;
                bird.PlayOneShot(birds[Random.Range(0, birds.Length)], birdVolume * a * Random.Range(.6f, 1f));
            }
        }
    }
}

using UnityEngine;

namespace Tatweer
{
    // Comfort vignette: a soft dark ring fixed to the driver's view that narrows during sharp turns and hard
    // braking / acceleration, the moments most likely to cause motion sickness in VR. It is invisible when driving
    // calmly. Levels: Off / Low / Normal (PlayerPrefs "ComfortVignette", default Normal).
    [DefaultExecutionOrder(120)]
    public class ComfortVignette : MonoBehaviour
    {
        public static ComfortVignette Instance { get; private set; }
        public DrivingSimulator simulator;
        public int Level { get; private set; } = 2;
        public float Strength => strength;
        public static readonly string[] LevelNames = { "Off", "Low", "Normal" };
        public string LevelName => LevelNames[Level];

        Transform ring; MeshRenderer ringR; Rigidbody rb;
        float strength, prevSpeed; bool hasPrev;
        const string Pref = "ComfortVignette";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            var sim = FindFirstObjectByType<DrivingSimulator>();
            if (!sim || FindFirstObjectByType<ComfortVignette>()) return;
            var v = sim.gameObject.AddComponent<ComfortVignette>(); v.simulator = sim;
        }

        void Awake() { Instance = this; Level = Mathf.Clamp(PlayerPrefs.GetInt(Pref, 2), 0, 2); }

        public void CycleLevel() { Level = (Level + 2) % 3; PlayerPrefs.SetInt(Pref, Level); PlayerPrefs.Save(); }

        void Start()
        {
            if (!simulator || !simulator.head) { enabled = false; return; }
            rb = simulator.Car ? simulator.Car.GetComponent<Rigidbody>() : null;
            var go = new GameObject("Comfort vignette") { layer = UiKit.UiLayer };
            ring = go.transform; ring.SetParent(simulator.head, false);
            ring.localPosition = new Vector3(0, 0, .3f);
            go.AddComponent<MeshFilter>().sharedMesh = RingMesh();
            ringR = go.AddComponent<MeshRenderer>(); ringR.sharedMaterial = UiKit.PanelMaterial; ringR.sortingOrder = -20;
            ringR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; ringR.receiveShadows = false;
            ringR.enabled = false;
        }

        void LateUpdate()
        {
            if (!ring) return;
            float target = 0;
            bool driving = simulator.State == SessionState.Driving && !simulator.Paused;
            if (driving && rb && Level > 0)
            {
                float v = simulator.Car.SignedSpeed;
                float dt = Mathf.Max(Time.deltaTime, 1e-3f);
                float accel = hasPrev ? Mathf.Abs(v - prevSpeed) / dt : 0;
                prevSpeed = v; hasPrev = true;
                float yaw = Mathf.Abs(rb.angularVelocity.y);
                float moving = Mathf.InverseLerp(1.5f, 4f, Mathf.Abs(v));
                float turn = Mathf.InverseLerp(.3f, 1f, yaw) * moving;
                float lon = Mathf.InverseLerp(3.6f, 8f, accel) * moving;
                target = Mathf.Max(turn, lon) * (Level == 1 ? .6f : 1f);
            }
            else hasPrev = false;
            strength = Mathf.MoveTowards(strength, target, (target > strength ? 3.5f : 1.4f) * Time.deltaTime);
            bool show = strength > .01f;
            if (ringR.enabled != show) ringR.enabled = show;
            if (!show) return;
            // narrows the clear aperture from beyond the field of view (~60 deg) to ~38 deg at full strength
            ring.localScale = Vector3.one * Mathf.Lerp(1f, .52f, strength);
            UiKit.SetColor(ringR, new Color(0, 0, 0, Mathf.Lerp(.5f, .92f, strength)));
        }

        // Annulus at 0.3 m: transparent inside 0.52 m radius, fading to opaque by 0.8 m, opaque to 3 m.
        static Mesh RingMesh()
        {
            const int seg = 72;
            float[] radii = { .52f, .8f, 3f }; float[] alpha = { 0, 1, 1 };
            var v = new Vector3[seg * radii.Length]; var c = new Color[v.Length]; var tr = new System.Collections.Generic.List<int>();
            for (int r = 0; r < radii.Length; r++)
                for (int i = 0; i < seg; i++)
                {
                    float a = i * Mathf.PI * 2 / seg;
                    v[r * seg + i] = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0) * radii[r];
                    c[r * seg + i] = new Color(1, 1, 1, alpha[r]);
                }
            for (int r = 0; r < radii.Length - 1; r++)
                for (int i = 0; i < seg; i++)
                {
                    int j = (i + 1) % seg, a0 = r * seg + i, a1 = r * seg + j, b0 = a0 + seg, b1 = a1 + seg;
                    tr.Add(a0); tr.Add(b0); tr.Add(a1); tr.Add(a1); tr.Add(b0); tr.Add(b1);
                }
            var m = new Mesh { name = "Comfort vignette" }; m.vertices = v; m.colors = c; m.SetTriangles(tr, 0);
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 10);
            return m;
        }
    }
}

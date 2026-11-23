using TMPro;
using UnityEngine;

namespace Tatweer
{
    // Live instrument cluster: analog tachometer + speedometer (needles), central display with digital km/h,
    // gear (P / R / D + automatic gear number) and indicator arrows with an audible relay. Reads the vehicle's
    // real velocity from VehicleController; markings are unlit so the cluster reads the same in sun and shade.
    public class PatrolDashboard : MonoBehaviour
    {
        public Rigidbody vehicle;
        public MonoBehaviour simulator;
        public Transform speedNeedle, rpmNeedle;
        public TextMeshPro digitalSpeed, gearLabel, unitLabel;
        public Renderer leftArrow, rightArrow;
        public Material arrowOn, arrowOff;
        public float speedoMax = 180, tachoMax = 8000, sweep = 240;
        public AudioSource relay;

        [Header("Legacy fields (older editor tools; not used at runtime)")]
        public TextMesh speedText, gearText, limitText;
        public GameObject limitRoundel;
        public Renderer overspeedLamp;
        public Material lampAmber, lampRed, lampOff;
        [Tooltip("Set by SpeedWarningController; the limit itself is shown in the XR HUD, not on the dash.")]
        public int speedLimit;
        public int overspeedLevel;

        DrivingSimulator sim;
        VehicleController car;
        float shownSpeed, shownRpm;
        public float Rpm => shownRpm;                       // shared with the engine sound
        // Ignition: both needles sweep to full scale and back (cockpit wake-up in the intro). -1 = idle.
        float wakeT = -1f;
        public bool Waking => wakeT >= 0;
        public void Wake() { wakeT = 0f; }
        int shownKmh = -1; string shownGear = "";
        public int DisplayedKmh => shownKmh;      // digital readout (tests)
        public string DisplayedGear => shownGear;
        bool lastLit, leftWas, rightWas;
        AudioClip tick, tock;
        static readonly float[] GearTop = { 0, 22, 42, 64, 88, 112, 999 };   // km/h shift points, 6-speed automatic

        void Awake()
        {
            sim = simulator as DrivingSimulator;
            car = vehicle ? vehicle.GetComponent<VehicleController>() : null;
            tick = MakeClick("relay tick", 2400, .9f);
            tock = MakeClick("relay tock", 1700, .7f);
        }

        static AudioClip MakeClick(string name, float freq, float amp)
        {
            int rate = 44100, n = rate / 40;
            var data = new float[n];
            var rnd = new System.Random(7);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float env = Mathf.Exp(-t * 260);
                data[i] = amp * env * (Mathf.Sin(2 * Mathf.PI * freq * t) * .6f + ((float)rnd.NextDouble() * 2 - 1) * .4f);
            }
            var clip = AudioClip.Create(name, n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        void Update()
        {
            if (!car && vehicle) car = vehicle.GetComponent<VehicleController>();
            float kmh = car ? car.SpeedKmh : vehicle ? Vector3.ProjectOnPlane(vehicle.linearVelocity, Vector3.up).magnitude * 3.6f : 0;
            shownSpeed = Mathf.Lerp(shownSpeed, kmh, 1 - Mathf.Exp(-Time.deltaTime * 10));

            var gear = car ? car.Gear : VehicleGear.Drive;
            int auto = 1; while (auto < 6 && shownSpeed > GearTop[auto]) auto++;
            float lo = GearTop[auto - 1], hi = Mathf.Min(GearTop[auto], 130);
            float inGear = Mathf.Clamp01((shownSpeed - lo) / Mathf.Max(1, hi - lo));
            float load = car ? car.throttle : 0;
            float rpm = gear == VehicleGear.Park ? 700 : shownSpeed < 1 ? 750 + load * 600 : 1300 + inGear * (1700 + 1800 * load) + load * 400;
            shownRpm = Mathf.Lerp(shownRpm, rpm, 1 - Mathf.Exp(-Time.deltaTime * 6));

            float sweepF = 0;
            if (wakeT >= 0)
            {
                wakeT += Time.unscaledDeltaTime;
                const float up = .55f, hold = .15f, down = .6f;
                sweepF = wakeT < up ? Mathf.SmoothStep(0, 1, wakeT / up) : wakeT < up + hold ? 1 : Mathf.SmoothStep(1, 0, (wakeT - up - hold) / down);
                if (wakeT > up + hold + down) wakeT = -1;
            }
            float spF = Mathf.Max(Mathf.Clamp01(shownSpeed / speedoMax), sweepF), rpF = Mathf.Max(Mathf.Clamp01(shownRpm / tachoMax), sweepF);
            if (speedNeedle) speedNeedle.localRotation = Quaternion.Euler(0, 0, sweep / 2 - spF * sweep);
            if (rpmNeedle) rpmNeedle.localRotation = Quaternion.Euler(0, 0, sweep / 2 - rpF * sweep);

            int k = Mathf.RoundToInt(kmh);
            if (digitalSpeed && k != shownKmh) { shownKmh = k; digitalSpeed.SetText("{0}", k); }
            if (digitalSpeed) digitalSpeed.color = overspeedLevel == 2 ? new Color(1f, .35f, .3f) : overspeedLevel == 1 ? new Color(1f, .74f, .25f) : Color.white;
            string g = gear == VehicleGear.Park ? "P" : gear == VehicleGear.Reverse ? "R" : "D" + auto;
            if (gearLabel && g != shownGear) { shownGear = g; gearLabel.text = gear == VehicleGear.Drive ? $"D<size=70%><color=#9AA6B8>{auto}</color></size>" : g; }

            int indicator = sim ? sim.Indicator : 0;
            float blink = sim ? sim.Blink : Time.time;
            bool phase = blink % .8f < .4f;
            bool leftLit = indicator == -1 && phase, rightLit = indicator == 1 && phase;
            if (leftArrow && leftLit != leftWas) { leftArrow.sharedMaterial = leftLit ? arrowOn : arrowOff; leftWas = leftLit; }
            if (rightArrow && rightLit != rightWas) { rightArrow.sharedMaterial = rightLit ? arrowOn : arrowOff; rightWas = rightLit; }
            bool lit = leftLit || rightLit;
            // the relay sound is played once by VehicleSounds (mixer-routed); playing it here too doubled every tick
            lastLit = lit;
        }
    }
}

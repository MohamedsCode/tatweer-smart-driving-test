using System.Reflection;
using UnityEngine;

namespace DesertDrive
{
    // Live instrument cluster for the Patrol cockpit: analog speedometer and tachometer needles,
    // digital km/h readout, gear indicator, and turn-signal arrows with an audible relay tick.
    // Reads the vehicle Rigidbody and the DrivingSimulator's indicator state; changes no gameplay.
    public class PatrolDashboard : MonoBehaviour
    {
        public Rigidbody vehicle;
        public MonoBehaviour simulator;
        public Transform speedNeedle, rpmNeedle;
        public TextMesh speedText, gearText;
        public Renderer leftArrow, rightArrow;
        public Material arrowOn, arrowOff;
        public float speedoMax = 200, tachoMax = 8000, sweep = 240;
        public AudioSource relay;

        [Header("Speed limit (set by SpeedWarningController)")]
        public int speedLimit;
        public int overspeedLevel;            // 0 legal, 1 amber warning, 2 persistent (red)
        public TextMesh limitText;
        public GameObject limitRoundel;
        public Renderer overspeedLamp;
        public Material lampAmber, lampRed, lampOff;
        int shownLimit = -1, shownLevel = -1;

        FieldInfo indicatorField, blinkField;
        float shownSpeed, shownRpm;
        bool lastLit;
        AudioClip tick, tock;

        void Awake()
        {
            if (simulator)
            {
                var t = simulator.GetType();
                indicatorField = t.GetField("indicator", BindingFlags.NonPublic | BindingFlags.Instance);
                blinkField = t.GetField("blink", BindingFlags.NonPublic | BindingFlags.Instance);
            }
            tick = MakeClick("relay tick", 2400, .9f);
            tock = MakeClick("relay tock", 1700, .7f);
        }

        // Short synthesized relay click (no audio asset or network needed).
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
            float kmh = vehicle ? Vector3.ProjectOnPlane(vehicle.linearVelocity, Vector3.up).magnitude * 3.6f : 0;
            shownSpeed = Mathf.Lerp(shownSpeed, kmh, 1 - Mathf.Exp(-Time.deltaTime * 8));
            // Plausible automatic-gearbox engine speed: idle plus a gentle rise per gear.
            float gearSpan = 22f;
            float inGear = Mathf.Repeat(shownSpeed, gearSpan) / gearSpan;
            float rpm = shownSpeed < .5f ? 750 : 1100 + inGear * 1500 + Mathf.Min(shownSpeed, 120) * 4;
            shownRpm = Mathf.Lerp(shownRpm, rpm, 1 - Mathf.Exp(-Time.deltaTime * 5));

            if (speedNeedle) speedNeedle.localRotation = Quaternion.Euler(0, 0, sweep / 2 - Mathf.Clamp01(shownSpeed / speedoMax) * sweep);
            if (rpmNeedle) rpmNeedle.localRotation = Quaternion.Euler(0, 0, sweep / 2 - Mathf.Clamp01(shownRpm / tachoMax) * sweep);
            if (speedText)
            {
                speedText.text = Mathf.RoundToInt(kmh).ToString();
                speedText.color = overspeedLevel == 2 ? new Color(1f, .3f, .25f) : overspeedLevel == 1 ? new Color(1f, .72f, .15f) : Color.white;
            }
            if (speedLimit != shownLimit)
            {
                shownLimit = speedLimit;
                if (limitText) limitText.text = speedLimit > 0 ? speedLimit.ToString() : "";
                if (limitRoundel) limitRoundel.SetActive(speedLimit > 0);
            }
            if (overspeedLevel != shownLevel)
            {
                shownLevel = overspeedLevel;
                if (overspeedLamp)
                {
                    overspeedLamp.enabled = overspeedLevel > 0;     // halo only while over the limit
                    if (overspeedLevel > 0) overspeedLamp.sharedMaterial = overspeedLevel == 2 ? lampRed : lampAmber;
                }
            }
            if (gearText) gearText.text = "D"; // automatic transmission, always in Drive while driving

            int indicator = indicatorField != null ? (int)indicatorField.GetValue(simulator) : 0;
            float blink = blinkField != null ? (float)blinkField.GetValue(simulator) : Time.time;
            bool phase = blink % 1 < .5f;
            bool leftLit = indicator == -1 && phase, rightLit = indicator == 1 && phase;
            if (leftArrow) leftArrow.sharedMaterial = leftLit ? arrowOn : arrowOff;
            if (rightArrow) rightArrow.sharedMaterial = rightLit ? arrowOn : arrowOff;
            bool lit = leftLit || rightLit;
            if (indicator != 0 && lit != lastLit && relay) relay.PlayOneShot(lit ? tick : tock, .5f);
            lastLit = lit;
        }
    }
}

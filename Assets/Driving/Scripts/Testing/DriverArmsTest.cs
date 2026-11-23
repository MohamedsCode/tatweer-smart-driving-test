#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Text;
using UnityEngine;

namespace Tatweer
{
    // Driver arms (op qa-arms-test-start): the hands must stay on the wheel grips through every steering input and
    // driving state. Checks every frame: socket-to-grip distance, reach shortfall, elbow angle range, NaN; captures the
    // driver's view at centre / full left / full right. Writes Artifacts/QA/arms-test.txt and Artifacts/QA/arms/*.png.
    [DefaultExecutionOrder(300)]   // samples after DriverArms (200) has solved the frame
    public class DriverArmsTest : MonoBehaviour
    {
        bool tracking;
        void LateUpdate() { if (tracking && arms) Track(); }
        readonly StringBuilder log = new StringBuilder(); int pass, fail;
        DriverArms arms; DrivingSimulator sim; VehicleController car;
        float worstGap, worstReach, minElbow = 999, maxElbow; int frames; bool nan;

        IEnumerator Start()
        {
            yield return new WaitForSecondsRealtime(1f);
            sim = FindFirstObjectByType<DrivingSimulator>();
            if (IntroSequence.Instance) IntroSequence.Instance.SkipNow();
            arms = FindFirstObjectByType<DriverArms>(); car = sim.Car;
            if (!arms) { Report("Driver arms installed", false, "no DriverArms in the scene"); Finish(); yield break; }
            Directory.CreateDirectory("Artifacts/QA/arms");

            Reset(); yield return Watch(.6f);
            Report("Welcome (parked): hands on the wheel at 9 and 3", worstGap < .003f, $"worst socket-grip gap {worstGap * 1000:0.0} mm");

            sim.TutorialDone = true; sim.StartSession(); sim.TestSetInputOverride(true);
            yield return new WaitForSeconds(.8f);
            car.handbrake = false;
            // steering sweep while stopped: small, full, sudden reversals, release
            Reset();
            foreach (var (s, t) in new[] { (.1f, .5f), (-.1f, .5f), (.5f, .6f), (1f, .8f), (-1f, .8f), (1f, .25f), (-1f, .25f), (0f, .8f) })
            { car.steerInput = s; yield return Watch(t); }
            Report("Stationary steering sweep (small, full, sudden reversals, release): hands never leave the grips", worstGap < .003f && worstReach < .001f && !nan,
                $"{frames} frames, worst gap {worstGap * 1000:0.0} mm, reach short {worstReach * 1000:0.0} mm, elbow {minElbow:0}-{maxElbow:0} deg");
            Report("Elbows stay in a natural range (no hyper-extension, no collapse)", minElbow > 80 && maxElbow < 176, $"elbow {minElbow:0}-{maxElbow:0} deg");

            // captures: centre, full left, full right
            foreach (var (s, n) in new[] { (0f, "centre"), (-1f, "full-left"), (1f, "full-right"), (.35f, "slight-right") })
            { car.steerInput = s; yield return new WaitForSeconds(.4f); Capture("arms-" + n); }
            car.steerInput = 0;

            // driving: accelerate, steer, brake, reverse
            Reset();
            car.throttle = .6f; car.brake = 0;
            for (float t = 0; t < 4f; t += Time.deltaTime) { car.steerInput = Mathf.Sin(t * 2.2f) * .6f; yield return null; }
            car.throttle = 0; car.brake = 1;
            for (float t = 0; t < 2.5f; t += Time.deltaTime) { car.steerInput = Mathf.Sin(t * 3f) * .4f; yield return null; }
            car.brake = 0; car.RequestGear(VehicleGear.Reverse); car.throttle = .6f;
            for (float t = 0; t < 2f; t += Time.deltaTime) { car.steerInput = .8f; yield return null; }
            car.throttle = 0; car.brake = 1; car.RequestGear(VehicleGear.Drive);
            Report("Driving, braking and reversing while steering: hands stay on the wheel", worstGap < .003f && worstReach < .001f && !nan, $"{frames} frames, worst gap {worstGap * 1000:0.0} mm");

            // wheel and car steering come from one value
            car.steerInput = .5f; yield return new WaitForSeconds(.2f);
            float wheelDeg = Mathf.DeltaAngle(0, sim.wheel.localEulerAngles.z);
            Report("Wheel mesh angle follows the car's steering value (one authoritative steering state)", Mathf.Abs(wheelDeg + .5f * sim.steeringWheelLockDeg) < 1f, $"steer 0.5 -> wheel {wheelDeg:0.0} deg (lock {sim.steeringWheelLockDeg})");

            // restart
            sim.TestSetInputOverride(false); sim.RestartSession(); yield return new WaitForSeconds(.8f);
            Reset(); yield return Watch(.5f);
            Report("After Restart: arms aligned on the wheel", worstGap < .003f, $"worst gap {worstGap * 1000:0.0} mm");
            Finish();
        }

        void Reset() { worstGap = worstReach = 0; minElbow = 999; maxElbow = 0; frames = 0; nan = false; tracking = true; }
        IEnumerator Watch(float s) { for (float t = 0; t < s; t += Time.deltaTime) yield return null; }

        // runs after DriverArms (order 200) solved this frame
        void Track()
        {
            frames++;
            foreach (var m in new[] { arms.left, arms.right })
            {
                if (!m.grip || !m.socket) continue;
                worstGap = Mathf.Max(worstGap, Vector3.Distance(m.socket.position, m.grip.position));
                worstReach = Mathf.Max(worstReach, m.LastReachError);
                float e = Vector3.Angle(m.upper.position - m.fore.position, m.hand.position - m.fore.position);
                minElbow = Mathf.Min(minElbow, e); maxElbow = Mathf.Max(maxElbow, e);
                if (float.IsNaN(m.hand.position.x)) nan = true;
            }
        }

        void Capture(string name)
        {
            var cam = sim.head ? sim.head.GetComponent<Camera>() : Camera.main; if (!cam) return;
            var rt = new RenderTexture(1600, 1000, 24) { antiAliasing = 4 };
            var prevT = cam.targetTexture; float prevFov = cam.fieldOfView;
            cam.fieldOfView = 80; cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1600, 1000, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1600, 1000), 0, 0); tex.Apply();
            RenderTexture.active = null; cam.targetTexture = prevT; cam.fieldOfView = prevFov;
            File.WriteAllBytes("Artifacts/QA/arms/" + name + ".png", tex.EncodeToPNG());
            Destroy(tex); rt.Release(); Destroy(rt);
        }

        void Report(string name, bool ok, string detail)
        {
            if (ok) pass++; else fail++;
            log.AppendLine($"[{(ok ? "PASS" : "FAIL")}] {name}  ({detail})");
            File.WriteAllText("Artifacts/QA/arms-progress.txt", log.ToString());
        }
        void Finish() { log.Insert(0, $"Driver arms test: {pass} passed, {fail} failed\n\n"); File.WriteAllText("Artifacts/QA/arms-test.txt", log.ToString()); }
    }
}
#endif

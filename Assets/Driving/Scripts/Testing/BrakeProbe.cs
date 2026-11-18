#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Text;
using UnityEngine;

namespace DesertDrive
{
    // Editor-only diagnostic: accelerate, brake to rest, then log the vehicle state for several seconds.
    public class BrakeProbe : MonoBehaviour
    {
        IEnumerator Start()
        {
            yield return new WaitForSeconds(1f);
            if (DesertDrive.IntroSequence.Instance) DesertDrive.IntroSequence.Instance.SkipNow();   // tests start from the welcome state
            yield return null;
            var sim = FindFirstObjectByType<DrivingSimulator>(); var car = sim.Car; var rb = sim.vehicle;
            sim.TutorialDone = true; sim.StartSession(); sim.TestSetInputOverride(true);
            if (InstructionManager.Instance) InstructionManager.Instance.ResetAll();
            var sb = new StringBuilder();
            car.throttle = 1; car.brake = 0; car.steerInput = 0;
            yield return new WaitForSeconds(3f);
            car.throttle = 0; car.brake = 1;
            for (float t = 0; t < 6f; t += .25f)
            {
                yield return new WaitForSeconds(.25f);
                sb.AppendLine($"t={t:0.00} kmh={car.SpeedKmh:0.00} signed={car.SignedSpeed:0.000} v={rb.linearVelocity.ToString("F3")} w={rb.angularVelocity.ToString("F3")} grounded={car.Grounded} gear={car.Gear} pos={rb.position.ToString("F2")} kinematic={rb.isKinematic} sleeping={rb.IsSleeping()}");
            }
            File.WriteAllText("Artifacts/QA/brake-probe.txt", sb.ToString());
        }
    }
}
#endif

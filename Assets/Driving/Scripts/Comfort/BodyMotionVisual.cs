using UnityEngine;

namespace Tatweer
{
    // Mild, believable body movement without moving the player's view: the car's visual parts (body, wheel, cluster,
    // mirrors) pitch under braking / acceleration and roll in corners about the driver's eye point. The Rigidbody,
    // the Chassis collider and the XR origin are never rotated, so the horizon stays level (VR comfort).
    // Gameplay-tuned: <= 1 deg nose-down, <= 0.6 deg nose-up, <= 1.2 deg roll, tilt rate capped at 6 deg/s.
    [DefaultExecutionOrder(100)]
    public class BodyMotionVisual : MonoBehaviour
    {
        public float pitchPerMs2 = .11f, rollPerMs2 = .17f;                 // deg per m/s^2
        public float maxPitchDown = 1f, maxPitchUp = .6f, maxRoll = 1.2f;   // deg
        public float frequency = 1.4f, dampingRatio = .75f, maxTiltRate = 6f;
        public static readonly string[] Tilted = { "VW Jetta GLI model", "Steering column", "Patrol live cluster", "Mirrors" };
        public Transform Pivot { get; private set; }
        public Vector2 Angles => angle;                                      // (pitch, roll) deg, for tests
        Rigidbody rb; float prevV, aLong, aLat; bool havePrev; Vector2 angle, rate;

        void Start()
        {
            var sim = GetComponent<DrivingSimulator>(); rb = sim ? sim.vehicle : null;
            if (!rb) { enabled = false; return; }
            var origin = sim.head ? sim.head.parent : null;
            Pivot = new GameObject("Body tilt pivot").transform; Pivot.SetParent(rb.transform, false);
            Pivot.localPosition = origin && origin.parent == rb.transform ? origin.localPosition : new Vector3(-.35f, 1.36f, -.13f);
            foreach (var n in Tilted) { var c = rb.transform.Find(n); if (c) c.SetParent(Pivot, true); }
        }

        void FixedUpdate()
        {
            if (!rb) return;
            float dt = Time.fixedDeltaTime;
            Vector3 fwd = Vector3.ProjectOnPlane(rb.transform.forward, Vector3.up).normalized;
            float v = Vector3.Dot(rb.linearVelocity, fwd);
            float a = havePrev ? (v - prevV) / dt : 0; prevV = v; havePrev = true;
            float lat = v * rb.angularVelocity.y;                            // centripetal, + = to the right
            a = Mathf.Clamp(a, -10f, 5f); lat = Mathf.Clamp(lat, -7f, 7f);   // impacts / resets clip to the driving range
            float k = 1 - Mathf.Exp(-dt / .12f); aLong += (a - aLong) * k; aLat += (lat - aLat) * k;
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime; if (dt <= 0 || !Pivot) return;       // paused
            var target = new Vector2(Mathf.Clamp(-aLong * pitchPerMs2, -maxPitchUp, maxPitchDown),  // +X = nose down
                                     Mathf.Clamp(aLat * rollPerMs2, -maxRoll, maxRoll));           // lean out of the turn
            float w = 2 * Mathf.PI * frequency; int n = Mathf.Clamp(Mathf.CeilToInt(dt * 120f), 1, 12); float h = dt / n;
            for (int i = 0; i < n; i++)
            {
                rate += (w * w * (target - angle) - 2 * dampingRatio * w * rate) * h;
                rate = Vector2.ClampMagnitude(rate, maxTiltRate); angle += rate * h;
            }
            Pivot.localRotation = Quaternion.Euler(angle.x, 0, angle.y);
        }

        // Session reset: level the body at once.
        public void ResetMotion() { angle = rate = Vector2.zero; aLong = aLat = 0; havePrev = false; if (Pivot) Pivot.localRotation = Quaternion.identity; }
    }
}

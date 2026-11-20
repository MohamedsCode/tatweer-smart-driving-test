using System;
using UnityEngine;

namespace Tatweer
{
    public enum VehicleGear { Park, Drive, Reverse }

    // The ONLY component that moves the player's car during normal play.
    //
    // Model (single-track "bicycle" vehicle on a raycast suspension; Quest-friendly, no WheelColliders):
    //  * Four spring-damper rays carry the body so it rides over curbs instead of hitting them like walls.
    //  * Longitudinal: power-limited engine (strong launch that tapers toward the 120 km/h limiter),
    //    aerodynamic + rolling resistance, engine braking, brake pressure that builds over ~0.15 s.
    //  * Lateral: tyre grip removes sideways slip up to a friction limit (mu * g), so the car can slide after
    //    a hard impact but always settles.
    //  * Yaw: the tyres drive the yaw rate toward the kinematic rate v * tan(delta) / wheelbase, limited by grip.
    //    This is what stops collision-induced spin: after any impact the yaw rate returns to what the steering
    //    asks for (zero when straight) within a fraction of a second.
    //
    // Pitch and roll are frozen on the Rigidbody on purpose: there is no roll/pitch suspension model and a
    // pitching/rolling horizon is a strong motion-sickness trigger in a seated VR cockpit. Yaw is fully physical.
    [DefaultExecutionOrder(-80)]
    [RequireComponent(typeof(Rigidbody))]
    public class VehicleController : MonoBehaviour
    {
        [Header("Inputs (written by DrivingSimulator)")]
        [Range(-1, 1)] public float steerInput;
        [Range(0, 1)] public float throttle;
        [Range(0, 1)] public float brake;
        public bool handbrake = true;            // parked / session not running

        [Header("Engine")]
        public float maxSpeedKmh = 120f;         // electronic limiter
        public float launchAccel = 4.6f;         // m/s^2, traction-limited launch
        public float powerPerMass = 120f;        // W/kg -> a = P/(m v) once past the traction limit
        public float limiterOvershootKmh = 8f;   // engine force fades smoothly into the limiter
        public float reverseMaxKmh = 18f;
        public float reverseAccel = 2.2f;

        [Header("Resistance and brakes")]
        public float rollingResistance = .12f;   // m/s^2
        public float aeroDrag = .00055f;         // m/s^2 per (m/s)^2
        public float engineBraking = .45f;       // m/s^2 off-throttle
        public float maxBrakeDecel = 9.0f;       // m/s^2 (~0.92 g, ABS-equipped SUV on dry asphalt)
        public float brakeBuildRate = 7f;        // pressure units per second

        [Header("Steering and grip")]
        public float wheelBase = 2.85f;
        public float maxSteerDeg = 33f;
        public float highSpeedSteerRef = 17f;    // m/s at which available steer angle halves
        public float tyreMu = .95f;
        public float lateralStiffness = 14f;     // 1/s, how fast sideways slip is removed (before the grip limit)
        public float yawResponse = 9f;           // 1/s
        public float maxYawAccel = 9f;           // rad/s^2 the tyres can produce
        public float maxYawRate = 2.2f;          // rad/s hard safety clamp (a car at the grip limit is < 1.5)

        [Header("Suspension (raycast)")]
        public Vector3[] wheelAnchors = { new Vector3(-.8f, .75f, 1.45f), new Vector3(.8f, .75f, 1.45f), new Vector3(-.8f, .75f, -1.45f), new Vector3(.8f, .75f, -1.45f) };
        public float restLength = .63f, maxLength = .95f;
        public float springRate = 82000f, damperRate = 7400f;

        [Header("Safeguards")]
        public float stuckSeconds = 3.5f;

        public bool externalControl;             // editor self-test drives the body directly
        public VehicleGear Gear { get; private set; } = VehicleGear.Park;
        public float SignedSpeed { get; private set; }        // m/s along the car's forward axis
        public float SpeedKmh => Mathf.Abs(SignedSpeed) * 3.6f;
        public bool Grounded { get; private set; }
        public bool NeedsRecovery { get; private set; }       // stuck/wedged; DrivingSimulator offers a reset
        public float LastImpactKmh { get; private set; }
        public float WheelSteerAngle { get; private set; }    // degrees, for the steering wheel animation
        public event Action<float, Collision> Impact;         // impact speed (km/h) along the contact normal

        Rigidbody rb;
        float brakePressure, stuckTime, contactUntil;
        readonly RaycastHit[] hits = new RaycastHit[6];
        int groundedWheels;

        void Awake()
        {
            rb = GetComponent<Rigidbody>();
            rb.maxAngularVelocity = maxYawRate;
            rb.angularDamping = .5f;
            rb.linearDamping = 0;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
        }

        // The scene / start poses do not have to sit exactly at ride height: put the car where the springs carry
        // its weight before the first physics step, so it never drops onto the road when the app starts.
        void Start()
        {
            var p = rb.position; float y = SettledHeight(p.y);
            if (Mathf.Abs(y - p.y) > .002f) { p.y = y; rb.position = p; transform.position = p; Physics.SyncTransforms(); }
        }

        // Root height at which the raycast springs hold the car's weight on the surface under its wheels
        // (static equilibrium: wheels x springRate x compression = mass x g). Falls back to 'fallback' off the road.
        public float SettledHeight(float fallback)
        {
            if (wheelAnchors == null || wheelAnchors.Length == 0 || !rb) return fallback;
            float sum = 0; int n = 0;
            foreach (var a in wheelAnchors)
            {
                Vector3 origin = transform.TransformPoint(a) + Vector3.up * .5f;
                int c = Physics.RaycastNonAlloc(origin, Vector3.down, hits, maxLength + 2.5f, ~0, QueryTriggerInteraction.Ignore);
                float best = float.MaxValue, ground = 0;
                for (int i = 0; i < c; i++)
                {
                    if (hits[i].rigidbody == rb || hits[i].collider.attachedRigidbody == rb) continue;
                    if (hits[i].distance < best) { best = hits[i].distance; ground = hits[i].point.y; }
                }
                if (best == float.MaxValue) continue;
                sum += ground; n++;
            }
            if (n == 0) return fallback;
            float compression = rb.mass * Physics.gravity.magnitude / (wheelAnchors.Length * springRate);
            return sum / n - (wheelAnchors[0].y - restLength + compression);
        }

        public void SetGear(VehicleGear g) { Gear = g; }

        // Driver-selected gear (Drive / Reverse). Only accepted at (near) standstill and not while parked.
        public bool RequestGear(VehicleGear g)
        {
            if (g == VehicleGear.Park || Gear == VehicleGear.Park || Mathf.Abs(SignedSpeed) > .6f) return false;
            Gear = g;
            return true;
        }

        // Hard reset of all motion state (session start/restart, recovery).
        public void ResetTo(Vector3 position, Quaternion rotation)
        {
            rb.isKinematic = true;
            transform.SetPositionAndRotation(position, rotation);
            position.y = SettledHeight(position.y);           // at ride height: no drop or bounce after a reset
            rb.position = position; rb.rotation = rotation;
            transform.SetPositionAndRotation(position, rotation);
            rb.isKinematic = false;
            rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
            steerInput = throttle = brake = 0; brakePressure = 0;
            stuckTime = 0; NeedsRecovery = false; SignedSpeed = 0; LastImpactKmh = 0;
            Gear = handbrake ? VehicleGear.Park : VehicleGear.Drive;
        }

        public void StopImmediately()
        {
            rb.linearVelocity = new Vector3(0, Mathf.Min(0, rb.linearVelocity.y), 0);
            rb.angularVelocity = Vector3.zero;
            brakePressure = 1;
        }

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            Suspension(dt);
            if (!Sane()) return;
            Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            Vector3 v = rb.linearVelocity;
            float vLong = Vector3.Dot(v, fwd), vLat = Vector3.Dot(v, right);
            SignedSpeed = vLong;
            if (externalControl) { UpdateSteerAngle(vLong); return; }

            if (handbrake) Gear = VehicleGear.Park;
            else if (Gear == VehicleGear.Park) Gear = VehicleGear.Drive;
            // Right trigger = accelerator (forward in Drive, backward in Reverse), left trigger = brake in every gear.
            // Braking takes priority: any brake input cuts the throttle.
            float accelPedal = brake > .05f ? 0f : throttle, brakePedal = brake;
            if (Gear == VehicleGear.Park) { accelPedal = 0; brakePedal = 1; }
            brakePressure = Mathf.MoveTowards(brakePressure, brakePedal, brakeBuildRate * dt);

            float speedAbs = Mathf.Abs(vLong);
            if (Grounded)
            {
                // ---- longitudinal
                float drive = 0;
                if (Gear == VehicleGear.Drive && accelPedal > 0)
                {
                    float vl = (maxSpeedKmh + limiterOvershootKmh) / 3.6f;
                    float fade = vLong > 0 ? Mathf.Max(0, 1 - Mathf.Pow(vLong / vl, 6)) : 1;
                    drive = accelPedal * Mathf.Min(launchAccel, powerPerMass / Mathf.Max(vLong, .5f)) * fade;
                }
                else if (Gear == VehicleGear.Reverse && accelPedal > 0)
                {
                    float fade = vLong < 0 ? Mathf.Max(0, 1 - Mathf.Pow(-vLong / (reverseMaxKmh / 3.6f), 4)) : 1;
                    drive = -accelPedal * reverseAccel * fade;
                }
                float resist = speedAbs > .05f ? rollingResistance + aeroDrag * vLong * vLong + (accelPedal < .05f ? engineBraking : 0) : 0;
                float stopping = resist + brakePressure * maxBrakeDecel;
                float newLong = vLong + drive * dt;
                float dec = stopping * dt;
                if (Mathf.Abs(newLong) <= dec) newLong = 0; else newLong -= Mathf.Sign(newLong) * dec;
                if (newLong > maxSpeedKmh / 3.6f) newLong = maxSpeedKmh / 3.6f;
                if (newLong < -reverseMaxKmh / 3.6f) newLong = -reverseMaxKmh / 3.6f;

                // ---- lateral grip (friction-limited)
                float latChange = -vLat * Mathf.Min(1, lateralStiffness * dt);
                float maxLat = tyreMu * 9.81f * dt * Mathf.Clamp01(groundedWheels / 4f + .25f);
                latChange = Mathf.Clamp(latChange, -maxLat, maxLat);
                // Standstill hold (no creeping on the frictionless chassis). Applied INSTEAD of the velocity change:
                // queuing a velocity change and then zeroing the velocity in the same step made the car oscillate
                // at +-0.19 m/s (0.7 km/h) indefinitely.
                bool hold = accelPedal < .05f && Mathf.Abs(newLong) < .05f && Mathf.Abs(vLat) < .3f && brakePressure > .05f;
                if (hold) { var lv = rb.linearVelocity; rb.linearVelocity = new Vector3(0, lv.y, 0); }
                else rb.AddForce(fwd * (newLong - vLong) + right * latChange, ForceMode.VelocityChange);

                // ---- yaw from the tyres
                float delta = UpdateSteerAngle(vLong) * Mathf.Deg2Rad;
                float targetYaw = vLong * Mathf.Tan(delta) / wheelBase;
                float gripYaw = tyreMu * 9.81f / Mathf.Max(speedAbs, 1f);
                targetYaw = Mathf.Clamp(targetYaw, -gripYaw, gripYaw);
                float yaw = rb.angularVelocity.y;
                float yawAccel = Mathf.Clamp((targetYaw - yaw) * yawResponse, -maxYawAccel, maxYawAccel);
                rb.AddTorque(Vector3.up * yawAccel, ForceMode.Acceleration);

                if (hold) rb.angularVelocity = new Vector3(0, rb.angularVelocity.y * .5f, 0);
            }
            else UpdateSteerAngle(vLong);

            // ---- safeguards against abnormal states
            var av = rb.angularVelocity;
            if (Mathf.Abs(av.y) > maxYawRate) rb.angularVelocity = new Vector3(0, Mathf.Sign(av.y) * maxYawRate, 0);
            bool pushing = throttle > .5f && brake < .05f && speedAbs < .8f && Time.time < contactUntil;
            stuckTime = pushing ? stuckTime + dt : Mathf.Max(0, stuckTime - dt * 2);
            NeedsRecovery = stuckTime > stuckSeconds;
        }

        float UpdateSteerAngle(float vLong)
        {
            float scale = 1f / (1f + (vLong / highSpeedSteerRef) * (vLong / highSpeedSteerRef));
            WheelSteerAngle = steerInput * maxSteerDeg * Mathf.Max(scale, .18f);
            return WheelSteerAngle;
        }

        void Suspension(float dt)
        {
            groundedWheels = 0;
            float up = Vector3.Dot(rb.linearVelocity, Vector3.up);
            float force = 0;
            foreach (var a in wheelAnchors)
            {
                Vector3 origin = transform.TransformPoint(a);
                int n = Physics.RaycastNonAlloc(origin, Vector3.down, hits, maxLength, ~0, QueryTriggerInteraction.Ignore);
                float best = float.MaxValue;
                for (int i = 0; i < n; i++)
                {
                    if (hits[i].rigidbody == rb || hits[i].collider.attachedRigidbody == rb) continue;
                    if (hits[i].distance < best) best = hits[i].distance;
                }
                if (best > maxLength) continue;
                groundedWheels++;
                float compression = restLength - best;
                if (compression <= 0) continue;
                force += springRate * compression - damperRate * up;
            }
            Grounded = groundedWheels > 0;
            if (force > 0) rb.AddForce(Vector3.up * force, ForceMode.Force);
        }

        bool Sane()
        {
            var p = rb.position; var v = rb.linearVelocity;
            if (float.IsNaN(p.x + p.y + p.z + v.x + v.y + v.z) || v.sqrMagnitude > 60 * 60)
            {
                Debug.LogWarning("[Vehicle] Abnormal physics state (NaN or runaway velocity); motion cleared.");
                rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
                NeedsRecovery = true;
                return false;
            }
            return true;
        }

        void OnCollisionEnter(Collision c)
        {
            if (c.contactCount == 0) return;
            Vector3 n = c.GetContact(0).normal;
            Vector3 nh = Vector3.ProjectOnPlane(n, Vector3.up);
            if (nh.magnitude < .5f) return;                      // ground / curb top contact, not an impact
            contactUntil = Time.time + .5f;
            float impact = Mathf.Abs(Vector3.Dot(c.relativeVelocity, nh.normalized)) * 3.6f;
            LastImpactKmh = impact;
            Impact?.Invoke(impact, c);
        }

        void OnCollisionStay(Collision c)
        {
            if (c.contactCount > 0 && Vector3.ProjectOnPlane(c.GetContact(0).normal, Vector3.up).magnitude >= .5f) contactUntil = Time.time + .25f;
        }
    }
}

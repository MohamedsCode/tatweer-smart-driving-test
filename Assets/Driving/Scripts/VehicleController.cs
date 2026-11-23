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
        public float maxSpeedKmh = 70f;          // electronic limiter (vehicle top speed; road limits are separate)
        public float launchAccel = 4.6f;         // m/s^2, traction-limited launch
        public float powerPerMass = 80f;         // W/kg at the wheels -> a = P/(m v) above ~60 km/h (compact sedan, ~110 kW)
        public float limiterOvershootKmh = 6f;   // drive force reaches zero just above the limiter...
        public float limiterTaperKmh = 10f;      // ...fading smoothly over this band, so the car eases into the top speed
        public float slowAboveKmh = 60f;         // above this the car only creeps up to the top speed...
        [Range(0, 1)] public float highSpeedAccelScale = .2f;   // ...at this fraction of the normal pull (0-60 4.3 s, 60-70 ~5 s)
        public float slowBlendKmh = 4f;          // blended in over the last few km/h before slowAboveKmh (no step)
        public float reverseMaxKmh = 10f;        // low manoeuvring speed
        public float reverseAccel = 1.5f;

        [Header("Resistance and brakes")]
        public float rollingResistance = .12f;   // m/s^2
        public float aeroDrag = .00055f;         // m/s^2 per (m/s)^2
        public float engineBraking = .45f;       // m/s^2 off-throttle
        public float maxBrakeDecel = 9.8f;       // m/s^2 at full pedal (~1 g, within the 1.05 tyre limit; was 9.0)
        public float brakeBuildRate = 9f;        // pressure units per second (full pressure in 0.11 s; was 0.14 s)

        [Header("Steering and grip")]
        public float wheelBase = 2.85f;
        public float maxSteerDeg = 33f;
        public float highSpeedSteerRef = 25f;    // m/s at which available steer angle halves (was 17: too little lock at speed)
        public float tyreMu = 1.05f;              // modern road tyre on dry asphalt
        public float lateralStiffness = 30f;     // 1/s: side slip removed in ~35 ms (was 16.4: floaty, boat-like drift)
        public float yawResponse = 15f;          // 1/s: heading follows the wheel in ~65 ms (was 9.9)
        public float maxYawAccel = 7f;           // rad/s^2: softer snap-back after impacts (steering needs < 5)
        public float maxYawRate = 2.2f;          // rad/s hard safety clamp (a car at the grip limit is < 1.5)

        [Header("Suspension (raycast)")]
        public Vector3[] wheelAnchors = { new Vector3(-.8f, .75f, 1.45f), new Vector3(.8f, .75f, 1.45f), new Vector3(-.8f, .75f, -1.45f), new Vector3(.8f, .75f, -1.45f) };
        public float restLength = .63f, maxLength = .95f;
        public float springRate = 82000f, damperRate = 9400f;   // damping ratio ~0.7: ~5% overshoot (was ~13%)

        [Header("Safeguards")]
        public float stuckSeconds = 3.5f;

        [Header("Comfort and collision limits (gameplay-tuned, not measured car data)")]
        public float maxLateralAccel = 9.5f;        // m/s^2 cornering limit (~0.97 g, tyre-limited; was 7)
        public float throttleRiseRate = 2.5f;       // pedal units/s: full throttle builds over 0.4 s (no lurch)
        public float throttleFallRate = 6f;
        public float impactYawMargin = .6f;         // rad/s a collision may add on top of the steering-demanded yaw
        public float maxDepenetrationSpeed = 1.5f;  // m/s PhysX push-out cap (Unity default 10)
        public float maxRiseSpeed = 1.2f;           // m/s cap on upward body speed (no launches)
        public float kerbClimbRate = .6f;           // m/s (+ |v| * maxRampGrade): how fast the ground under a wheel may rise
        public float maxRampGrade = .15f;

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
        float brakePressure, stuckTime, contactUntil, throttleSmoothed, lastTargetYaw;
        readonly RaycastHit[] hits = new RaycastHit[6];
        int groundedWheels;
        readonly float[] wheelGround = new float[8];
        readonly bool[] wheelHad = new bool[8];
        public float LongitudinalAccel { get; private set; }   // m/s^2, filtered 0.1 s (vignette / body motion)
        // Feel (audio / haptics only, no effect on the physics):
        public float GripUsage { get; private set; }            // 0..1+: combined lateral + braking acceleration / tyre limit
        public event Action<int, float> WheelBump;              // wheel index (0 FL, 1 FR, 2 RL, 3 RR), step height (m)
        readonly float[] wheelRaw = new float[8];

        void Awake()
        {
            rb = GetComponent<Rigidbody>();
            rb.maxAngularVelocity = maxYawRate;
            rb.angularDamping = .5f;
            rb.linearDamping = 0;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.maxDepenetrationVelocity = maxDepenetrationSpeed;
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
                    if (hits[i].rigidbody) continue;            // own chassis, AI cars, pedestrians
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
            throttleSmoothed = 0; LongitudinalAccel = 0; for (int i = 0; i < wheelHad.Length; i++) wheelHad[i] = false;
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
            LongitudinalAccel += ((vLong - SignedSpeed) / dt - LongitudinalAccel) * (1 - Mathf.Exp(-dt / .1f));
            SignedSpeed = vLong;
            if (externalControl) { UpdateSteerAngle(vLong); return; }

            if (handbrake) Gear = VehicleGear.Park;
            else if (Gear == VehicleGear.Park) Gear = VehicleGear.Drive;
            // Right trigger = accelerator (forward in Drive, backward in Reverse), left trigger = brake in every gear.
            // Braking takes priority: any brake input cuts the throttle.
            float brakePedal = Gear == VehicleGear.Park ? 1f : brake;
            if (brake > .05f || Gear == VehicleGear.Park) throttleSmoothed = 0;          // the brake still cuts at once
            else throttleSmoothed = Mathf.MoveTowards(throttleSmoothed, throttle, (throttle > throttleSmoothed ? throttleRiseRate : throttleFallRate) * dt);
            float accelPedal = throttleSmoothed;
            brakePressure = Mathf.MoveTowards(brakePressure, brakePedal, brakeBuildRate * dt);

            float speedAbs = Mathf.Abs(vLong);
            if (Grounded)
            {
                // ---- longitudinal
                float drive = 0;
                if (Gear == VehicleGear.Drive && accelPedal > 0)
                {
                    // smooth fade to zero force just above the limiter: acceleration tapers off and the car settles at the
                    // top speed with no clamp-induced step (the clamp below is only a backstop)
                    float vZero = (maxSpeedKmh + limiterOvershootKmh) / 3.6f, band = limiterTaperKmh / 3.6f;
                    float fade = vLong > 0 ? Mathf.SmoothStep(0, 1, Mathf.Clamp01((vZero - vLong) / band)) : 1;
                    float kmhNow = vLong * 3.6f;
                    fade *= 1f - (1f - highSpeedAccelScale) * Mathf.SmoothStep(0, 1, Mathf.Clamp01((kmhNow - (slowAboveKmh - slowBlendKmh)) / slowBlendKmh));
                    drive = accelPedal * Mathf.Min(launchAccel, powerPerMass / Mathf.Max(vLong, .5f)) * fade;
                }
                else if (Gear == VehicleGear.Reverse && accelPedal > 0)
                {
                    float fade = vLong < 0 ? Mathf.Max(0, 1 - Mathf.Pow(-vLong / (reverseMaxKmh / 3.6f), 4)) : 1;
                    drive = -accelPedal * reverseAccel * fade;
                }
                float resist = speedAbs > .05f ? rollingResistance + aeroDrag * vLong * vLong + (accelPedal < .05f ? engineBraking : 0) : 0;
                float stopping = resist + brakePressure * maxBrakeDecel;
                float traction = Mathf.Clamp01(groundedWheels / 4f + .25f);
                float newLong = vLong + drive * traction * dt;
                float dec = stopping * dt;
                if (Mathf.Abs(newLong) <= dec) newLong = 0; else newLong -= Mathf.Sign(newLong) * dec;
                if (newLong > maxSpeedKmh / 3.6f) newLong = maxSpeedKmh / 3.6f;
                if (newLong < -reverseMaxKmh / 3.6f) newLong = -reverseMaxKmh / 3.6f;

                // ---- lateral grip (friction-limited)
                float latChange = -vLat * (1 - Mathf.Exp(-lateralStiffness * dt));
                float maxLat = tyreMu * 9.81f * dt * traction;
                latChange = Mathf.Clamp(latChange, -maxLat, maxLat);
                // Standstill hold (no creeping on the frictionless chassis). Applied INSTEAD of the velocity change:
                // queuing a velocity change and then zeroing the velocity in the same step made the car oscillate
                // at +-0.19 m/s (0.7 km/h) indefinitely.
                bool hold = accelPedal < .05f && Mathf.Abs(newLong) < .05f && Mathf.Abs(vLat) < .3f && brakePressure > .05f
                            && Time.time >= contactUntil;   // while something pushes, brake through forces instead of zeroing
                if (hold) { var lv = rb.linearVelocity; rb.linearVelocity = new Vector3(0, lv.y, 0); }
                else rb.AddForce(fwd * (newLong - vLong) + right * latChange, ForceMode.VelocityChange);

                // ---- yaw from the tyres
                float delta = UpdateSteerAngle(vLong) * Mathf.Deg2Rad;
                float kinYaw = vLong * Mathf.Tan(delta) / wheelBase;
                // cornering limit: linear (the car goes exactly where the wheels point) up to ~80% of grip, then a short
                // knee into the tyre limit instead of a hard clamp (the old 4th-power knee bled response from 50% grip)
                // grip limit from the car's TOTAL horizontal speed: using only the forward component let a slide (which
                // lowers the forward speed) raise the allowed yaw rate and feed the slide
                float vH = Mathf.Sqrt(vLong * vLong + vLat * vLat);
                float gripYaw = Mathf.Min(tyreMu * 9.81f, maxLateralAccel) * traction / Mathf.Max(vH, 1f);
                float x = kinYaw / gripYaw, x2 = x * x, x4 = x2 * x2;
                float targetYaw = gripYaw * x / Mathf.Pow(1 + x4 * x4, .125f);
                lastTargetYaw = targetYaw;
                float yaw = rb.angularVelocity.y;
                // a collision may add at most impactYawMargin on top of the steering demand (no camera-whipping spins)
                rb.maxAngularVelocity = Mathf.Min(maxYawRate, Mathf.Abs(targetYaw) + impactYawMargin);
                if (Time.time < contactUntil && Mathf.Abs(yaw - targetYaw) > impactYawMargin)
                { yaw = targetYaw + Mathf.Sign(yaw - targetYaw) * impactYawMargin; rb.angularVelocity = new Vector3(0, yaw, 0); }
                float yawGain = (1 - Mathf.Exp(-yawResponse * dt)) / dt;
                float yawAccel = Mathf.Clamp((targetYaw - yaw) * yawGain, -maxYawAccel * traction, maxYawAccel * traction);
                rb.AddTorque(Vector3.up * yawAccel, ForceMode.Acceleration);

                if (hold) rb.angularVelocity = new Vector3(0, rb.angularVelocity.y * Mathf.Exp(-35f * dt), 0);
                float latA = Mathf.Abs(rb.angularVelocity.y * speedAbs), longA = speedAbs > .5f ? brakePressure * maxBrakeDecel : 0;
                GripUsage = Mathf.Sqrt(latA * latA + longA * longA) / (tyreMu * 9.81f);
            }
            else { UpdateSteerAngle(vLong); GripUsage = 0; }

            // ---- safeguards against abnormal states
            var av = rb.angularVelocity;
            if (Mathf.Abs(av.y) > maxYawRate) rb.angularVelocity = new Vector3(0, Mathf.Sign(av.y) * maxYawRate, 0);
            var lv2 = rb.linearVelocity;
            if (lv2.y > maxRiseSpeed) rb.linearVelocity = new Vector3(lv2.x, maxRiseSpeed, lv2.z);   // no launches
            bool pushing = throttle > .5f && brake < .05f && speedAbs < .8f && Time.time < contactUntil;
            stuckTime = pushing ? stuckTime + dt : Mathf.Max(0, stuckTime - dt * 2);
            NeedsRecovery = stuckTime > stuckSeconds;
        }

        float UpdateSteerAngle(float vLong)
        {
            float scale = 1f / (1f + (vLong / highSpeedSteerRef) * (vLong / highSpeedSteerRef));
            WheelSteerAngle = steerInput * maxSteerDeg * Mathf.Max(scale, .25f);
            return WheelSteerAngle;
        }

        void Suspension(float dt)
        {
            groundedWheels = 0;
            float up = Vector3.Dot(rb.linearVelocity, Vector3.up), speed = Mathf.Abs(SignedSpeed), force = 0;
            for (int w = 0; w < wheelAnchors.Length; w++)
            {
                Vector3 origin = transform.TransformPoint(wheelAnchors[w]);
                int n = Physics.RaycastNonAlloc(origin, Vector3.down, hits, maxLength, ~0, QueryTriggerInteraction.Ignore);
                float best = float.MaxValue;
                for (int i = 0; i < n; i++) { if (hits[i].rigidbody) continue; if (hits[i].distance < best) best = hits[i].distance; }   // never stand on moving bodies
                if (best > maxLength) { wheelHad[w] = false; continue; }
                // A ray "wheel" sees a kerb face as an instant step: let the ground under a wheel rise no faster than a
                // tyre rolling up an edge (m/s, so independent of the timestep). Drops and first contact are immediate.
                float ground = origin.y - best;
                // an abrupt change of the surface under a rolling wheel (kerb edge, drop) - reported for sound / haptics
                if (wheelHad[w] && speed > .4f && Mathf.Abs(ground - wheelRaw[w]) > .035f) WheelBump?.Invoke(w, ground - wheelRaw[w]);
                wheelRaw[w] = ground;
                if (wheelHad[w] && ground > wheelGround[w])
                    ground = Mathf.Min(ground, wheelGround[w] + (kerbClimbRate + speed * maxRampGrade) * dt);
                wheelGround[w] = ground; wheelHad[w] = true;
                groundedWheels++;
                float compression = restLength - (origin.y - ground);
                if (compression <= 0) continue;
                force += Mathf.Max(0, springRate * compression - damperRate * up);   // a wheel pushes, never pulls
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

        // Runs right after PhysX resolved the contact (same step): the spin a hit may add on top of the steering demand
        // is capped before the camera ever sees it.
        void LimitImpactYaw()
        {
            if (externalControl || !rb) return;
            float yaw = rb.angularVelocity.y;
            if (Mathf.Abs(yaw - lastTargetYaw) > impactYawMargin)
                rb.angularVelocity = new Vector3(0, lastTargetYaw + Mathf.Sign(yaw - lastTargetYaw) * impactYawMargin, 0);
        }

        void OnCollisionEnter(Collision c)
        {
            if (c.contactCount == 0) return;
            Vector3 n = c.GetContact(0).normal;
            Vector3 nh = Vector3.ProjectOnPlane(n, Vector3.up);
            if (nh.magnitude < .5f) return;                      // ground / curb top contact, not an impact
            contactUntil = Time.time + .5f;
            LimitImpactYaw();
            float impact = Mathf.Abs(Vector3.Dot(c.relativeVelocity, nh.normalized)) * 3.6f;
            LastImpactKmh = impact;
            Impact?.Invoke(impact, c);
        }

        void OnCollisionStay(Collision c)
        {
            if (c.contactCount > 0 && Vector3.ProjectOnPlane(c.GetContact(0).normal, Vector3.up).magnitude >= .5f) { contactUntil = Time.time + .25f; LimitImpactYaw(); }
        }
    }
}

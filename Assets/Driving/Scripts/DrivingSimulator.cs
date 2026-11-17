using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using CommonUsages = UnityEngine.XR.CommonUsages;

namespace DesertDrive
{
    public enum SessionState { Welcome, Driving, Paused, Results }

    // Driver input and session flow (welcome -> driving -> results, pause, restart, new user).
    // Vehicle motion is owned exclusively by VehicleController; this class only writes its inputs.
    [DefaultExecutionOrder(-70)]
    public class DrivingSimulator : MonoBehaviour
    {
        public Rigidbody vehicle;
        public Transform wheel, head;
        public AudioSource voice;
        [Tooltip("Legacy cockpit text objects (no longer used for UI; kept so older editor tools still resolve).")]
        public TextMesh display, instructions;
        [Tooltip("Route sample points used by editor performance estimates only (navigation lives in InstructionRoute).")]
        public Vector3[] checkpoints;
        public float maxSpeed = 120, sensitivity = 1;
        public string[] routeInstructions;
        public float steeringWheelLockDeg = 200f;
        public float collisionWarningKmh = 6f;

        // Road-rules integration hooks.
        public static System.Func<string> ReportProvider;
        public static event System.Action RestartListeners;
        public static event System.Action SessionStarted;

        public SessionState State { get; private set; } = SessionState.Welcome;
        public int Score => score;
        public int Mistakes => mistakes;
        public int Indicator => indicator;
        public bool Running => running;
        public bool Paused => paused;
        public float Blink => blink;
        public VehicleController Car { get; private set; }
        public Vector3 SeatOffset => seatOffset;

        // Field names kept stable (editor self-test and older tools use them).
        int indicator, checkpoint, score = 100, mistakes;
        bool running, paused;
        float blink, steer, lastCollision = -10, recenterHold, lastRecoveryPrompt = -99;
        bool xBefore, yBefore, aBefore, bBefore, menuBefore, gripBefore;
        Quaternion neutral;
        Vector3 start; Quaternion startRotation;
        Vector3 eyeLocal, seatOffset;
        Transform origin;
        bool testInputOverride;

        void Awake()
        {
            Car = vehicle.GetComponent<VehicleController>();
            if (!Car) Car = vehicle.gameObject.AddComponent<VehicleController>();
            Car.maxSpeedKmh = maxSpeed;
            Car.Impact += OnImpact;
            start = vehicle.position; startRotation = vehicle.rotation;
            origin = head ? head.parent : null;
            if (origin) eyeLocal = origin.localPosition;
            Application.targetFrameRate = 72;
        }

        void Start()
        {
            SetDeviceTrackingOrigin();
            EnterWelcome();
        }

        // ------------------------------------------------------------------ session flow
        void EnterWelcome()
        {
            SetPaused(false);
            ResetSession();
            State = SessionState.Welcome;
            running = false;
            Car.handbrake = true;
            if (VRMenu.Instance) VRMenu.Instance.ShowWelcome();
            if (VRHud.Instance) VRHud.Instance.SetDrivingOverlayVisible(false);
            Say("welcome");
        }

        public void StartSession()
        {
            SetPaused(false);
            ResetSession();
            Recenter();
            State = SessionState.Driving;
            running = true;
            Car.handbrake = false;
            if (VRMenu.Instance) VRMenu.Instance.Hide();
            if (VRHud.Instance) VRHud.Instance.SetDrivingOverlayVisible(true);
            SessionStarted?.Invoke();
            if (InstructionManager.Instance) InstructionManager.Instance.Begin();
        }

        public void RestartSession() => StartSession();

        public void NewUser()
        {
            PlayerPrefs.DeleteKey("LastScore");
            seatOffset = Vector3.zero;
            EnterWelcome();
        }

        public void PauseSession()
        {
            if (State != SessionState.Driving) return;
            State = SessionState.Paused;
            SetPaused(true);
            if (VRMenu.Instance) VRMenu.Instance.ShowPause();
        }

        public void ResumeSession()
        {
            if (State != SessionState.Paused) return;
            State = SessionState.Driving;
            SetPaused(false);
            if (VRMenu.Instance) VRMenu.Instance.Hide();
        }

        // Called by InstructionManager when all five instructions are resolved.
        public void FinishSession(string summary, bool passed)
        {
            State = SessionState.Results;
            running = false;
            Car.handbrake = true;     // brakes the car smoothly to a stop and holds it
            PlayerPrefs.SetInt("LastScore", score); PlayerPrefs.Save();
            if (VRHud.Instance) VRHud.Instance.SetDrivingOverlayVisible(false);
            if (VRMenu.Instance) VRMenu.Instance.ShowResults(summary, passed);
        }

        void ResetSession()
        {
            Car.handbrake = true;
            Car.ResetTo(start, startRotation);
            indicator = 0; checkpoint = 0; score = 100; mistakes = 0; steer = 0; blink = 0;
            lastCollision = -10;
            if (voice) voice.Stop();
            RestartListeners?.Invoke();
            if (InstructionManager.Instance) InstructionManager.Instance.ResetAll();
            if (VRHud.Instance) VRHud.Instance.ClearAll();
        }

        void SetPaused(bool p)
        {
            paused = p;
            Time.timeScale = p ? 0f : 1f;
            AudioListener.pause = p;
        }

        // Legacy entry point (keyboard R, older tools).
        public void Restart() => RestartSession();

        public void ApplyPenalty(int points) { if (points <= 0) return; score = Mathf.Max(0, score - points); mistakes++; }

        // Pedestrian contact etc.: stop the car and pause the drive with an explanation.
        public void SafetyStop(string message)
        {
            Car.StopImmediately();
            if (State != SessionState.Driving) return;
            State = SessionState.Paused;
            SetPaused(true);
            if (VRMenu.Instance) VRMenu.Instance.ShowPause(message);
        }

        public void Say(string id)
        {
            var clip = Resources.Load<AudioClip>("Voice/" + id);
            if (clip && voice) { voice.Stop(); voice.clip = clip; voice.Play(); }
        }

        // ------------------------------------------------------------------ seated view
        // Places the tracked head exactly at the designed driver's eye point (plus the user's seat adjustment)
        // and aligns the view yaw with the car. Head tracking stays fully 6DoF afterwards.
        public void Recenter()
        {
            if (!origin || !head) return;
            Vector3 camFwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (camFwd.sqrMagnitude > 1e-4f)
            {
                float delta = Vector3.SignedAngle(camFwd, Vector3.ProjectOnPlane(transform.forward, Vector3.up), Vector3.up);
                origin.RotateAround(head.position, Vector3.up, delta);
            }
            Vector3 target = transform.TransformPoint(eyeLocal + seatOffset);
            origin.position += target - head.position;
        }

        public void AdjustSeat(Vector3 delta)
        {
            seatOffset += delta;
            seatOffset = new Vector3(0, Mathf.Clamp(seatOffset.y, -.12f, .12f), Mathf.Clamp(seatOffset.z, -.12f, .12f));
            if (origin) origin.position += transform.TransformVector(delta);
        }

        static void SetDeviceTrackingOrigin()
        {
            var subs = new List<XRInputSubsystem>();
            SubsystemManager.GetSubsystems(subs);
            foreach (var s in subs) s.TrySetTrackingOriginMode(TrackingOriginModeFlags.Device);
        }

        public void ResetVehicleToRoad()
        {
            var net = RoadRules.RoadNetwork.Instance;
            Vector3 p = vehicle.position; Quaternion r = vehicle.rotation;
            if (net && net.data)
            {
                var loc = net.Locate(p);
                if (loc.valid)
                {
                    var seg = net.data.segments[loc.segment];
                    float travel = Vector3.Dot(transform.forward, loc.tangent) >= 0 ? 1 : -1;
                    Vector3 dir = loc.tangent * travel;
                    float lane = (seg.laneDividerOffset + seg.edgeLineOffset) * .5f;
                    Vector3 centre = p - Vector3.Cross(Vector3.up, loc.tangent) * loc.lateral;
                    p = centre + Vector3.Cross(Vector3.up, dir) * lane;
                    r = Quaternion.LookRotation(dir, Vector3.up);
                }
            }
            p.y = start.y;
            bool hb = Car.handbrake;
            Car.ResetTo(p, r);
            Car.handbrake = hb;
            if (VRHud.Instance) VRHud.Instance.ShowInfo("Vehicle reset to the road.");
        }

        // ------------------------------------------------------------------ per-frame input
        void Update()
        {
            var right = InputDevices.GetDeviceAtXRNode(XRNode.RightHand); var left = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            right.TryGetFeatureValue(CommonUsages.trigger, out float rt); left.TryGetFeatureValue(CommonUsages.trigger, out float lt);
            right.TryGetFeatureValue(CommonUsages.gripButton, out bool grip); right.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion rot);
            left.TryGetFeatureValue(CommonUsages.primaryButton, out bool x); left.TryGetFeatureValue(CommonUsages.secondaryButton, out bool y);
            right.TryGetFeatureValue(CommonUsages.primaryButton, out bool a); right.TryGetFeatureValue(CommonUsages.secondaryButton, out bool b);
            left.TryGetFeatureValue(CommonUsages.menuButton, out bool menu);
            left.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 stickL);
            right.TryGetFeatureValue(CommonUsages.primary2DAxisClick, out bool stickClickR);
            var k = Keyboard.current;
            bool kPause = k != null && (k.pKey.wasPressedThisFrame || k.escapeKey.wasPressedThisFrame);
            bool kRestart = k != null && k.rKey.wasPressedThisFrame;
            bool kRecenter = k != null && k.fKey.wasPressedThisFrame;
            bool kNewUser = k != null && k.nKey.wasPressedThisFrame;
            if (k != null) { x |= k.qKey.isPressed; y |= k.eKey.isPressed; }

            // Menus are driven by VRMenu (laser / A / Enter). Here: pause toggle, restart, recenter shortcuts.
            if (((b && !bBefore) || (menu && !menuBefore) || kPause))
            {
                if (State == SessionState.Driving) PauseSession();
                else if (State == SessionState.Paused) ResumeSession();
            }
            if (kRestart && State != SessionState.Welcome) RestartSession();
            if (kNewUser) NewUser();
            recenterHold = stickClickR ? recenterHold + Time.unscaledDeltaTime : 0;
            if (kRecenter || recenterHold > .8f) { recenterHold = -999; Recenter(); }
            if (!stickClickR && recenterHold < 0) recenterHold = 0;
            bBefore = b; menuBefore = menu;

            bool driving = State == SessionState.Driving;
            if (driving)
            {
                if (x && !xBefore) indicator = indicator == -1 ? 0 : -1;
                if (y && !yBefore) indicator = indicator == 1 ? 0 : 1;
            }
            xBefore = x; yBefore = y; aBefore = a;

            if (grip && !gripBefore) neutral = rot; gripBefore = grip;
            float target = grip ? Mathf.Clamp(-Mathf.DeltaAngle(0, (Quaternion.Inverse(neutral) * rot).eulerAngles.z) / 35 * sensitivity, -1, 1) : 0;
            if (Mathf.Abs(stickL.x) > .15f && !grip) target = stickL.x;
            if (k != null) { if (k.aKey.isPressed) target = -1; if (k.dKey.isPressed) target = 1; rt = Mathf.Max(rt, k.wKey.isPressed ? 1 : 0); lt = Mathf.Max(lt, k.sKey.isPressed ? 1 : 0); }
            // Keyboard steering ramps like a hand on the wheel; analog inputs pass through with light smoothing.
            float rate = Mathf.Abs(target) > Mathf.Abs(steer) ? 2.4f : 3.5f;
            steer = Mathf.MoveTowards(steer, Mathf.Abs(target) < .04f ? 0 : target, Time.deltaTime * rate);

            if (!testInputOverride)
            {
                Car.steerInput = driving ? steer : 0;
                Car.throttle = driving ? rt : 0;
                Car.brake = driving ? lt : 1;
            }
            if (wheel) wheel.localRotation = Quaternion.Euler(0, 0, -Car.steerInput * steeringWheelLockDeg);
            blink += Time.deltaTime;

            if (driving && Car.NeedsRecovery && Time.time - lastRecoveryPrompt > 6)
            {
                lastRecoveryPrompt = Time.time;
                ResetVehicleToRoad();
            }
        }

        void OnImpact(float kmh, Collision c)
        {
            if (State != SessionState.Driving || kmh < collisionWarningKmh || Time.time - lastCollision < 3) return;
            lastCollision = Time.time;
            score = Mathf.Max(0, score - 5); mistakes++;
            var ins = RoadRules.InstructorWarningManager.Instance;
            if (ins) ins.Warn("collision", "Collision! Slow down and keep a safe distance.", RoadRules.WarningPriority.High, 3);
        }

        // ---- editor self-test hooks
        public void TestSetInputOverride(bool on) { testInputOverride = on; }
        public void TestForceDriving() { State = SessionState.Driving; running = true; paused = false; Time.timeScale = 1; Car.handbrake = false; }
    }
}

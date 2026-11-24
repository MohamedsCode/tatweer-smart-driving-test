using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using CommonUsages = UnityEngine.XR.CommonUsages;

namespace Tatweer
{
    public enum SessionState { Welcome, Driving, Paused, Results }
    public enum SteeringMode { Thumbstick, Tilt }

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
        public float maxSpeed = 70, sensitivity = 1;   // vehicle top speed (km/h); road limits are separate
        public string[] routeInstructions;
        public float steeringWheelLockDeg = 60f;   // visual wheel rotation at full steer (driver arms keep 9-and-3, clear of the cluster)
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
        bool indicatorArmed;
        bool running, paused;
        float nextPedalLog, blink, steer, lastCollision = -10, recenterHold, lastRecoveryPrompt = -99, gearHold, reverseHold, forwardHold;
        bool gripBefore, throttleArmed;
        float wheelReleasedAt = -99;
        public const float StickDeadzone = .12f;
        // Automatic reverse on the brake trigger (no extra button). While stopped, a FRESH, firm left-trigger press held
        // for reverseHoldSeconds selects R. Holding the brake you stopped with never reverses, so waiting at a red light
        // is safe; releasing and lightly re-pressing doesn't reverse either.
        [Header("Reverse on the brake trigger")]
        public float reverseHoldSeconds = 1.5f;     // sustained firm press while stationary before R engages
        public float reverseTriggerLevel = .85f;    // "firm" press (normal holding at a light is usually lighter)
        public float forwardHoldSeconds = .3f;      // right trigger held at a standstill in R before D engages
        public const float StopDeadband = .25f;     // m/s: |speed| below this counts as stopped (no gear oscillation)
        public float ReverseArming => reverseHold / Mathf.Max(.01f, reverseHoldSeconds);   // 0..1 progress (HUD / tests)
        public SteeringMode Steering { get; private set; } = SteeringMode.Thumbstick;
        public bool TutorialDone { get; set; }
        public float SteerValue => steer;                 // current steering (-1..1) before the driving gate
        public float? PhysicalSteer { get; set; }         // set by SteeringWheelGrab while the wheel is held
        Quaternion neutral;
        Vector3 start; Quaternion startRotation;
        Vector3 eyeLocal, seatOffset;
        Transform origin;
        bool resumeTriggerWas; float pausedAt;
        bool testInputOverride, reverseHintShown, reverseReleased, reverseArmHintShown;

        void Awake()
        {
            if (!DriverInput.Instance) gameObject.AddComponent<DriverInput>();
            Steering = PlayerPrefs.GetInt("SteeringMode", 0) == 1 ? SteeringMode.Tilt : SteeringMode.Thumbstick;
            Car = vehicle.GetComponent<VehicleController>();
            if (!Car) Car = vehicle.gameObject.AddComponent<VehicleController>();
            Car.maxSpeedKmh = maxSpeed;
            Car.Impact += OnImpact;
            if (!GetComponent<BodyMotionVisual>()) gameObject.AddComponent<BodyMotionVisual>();
            start = vehicle.position; startRotation = vehicle.rotation;
            origin = head ? head.parent : null;
            if (origin) eyeLocal = origin.localPosition;
            Application.targetFrameRate = 72;
        }

        void Start()
        {
            SetDeviceTrackingOrigin();
            // Branded intro first (skippable), then the welcome menu.
            if (IntroSequence.Instance && IntroSequence.Instance.playOnStart) { ResetSession(); IntroSequence.Instance.Play(EnterWelcome); }
            else EnterWelcome();
        }

        // ------------------------------------------------------------------ session flow
        void EnterWelcome()
        {
            if (State == SessionState.Results || State == SessionState.Paused || State == SessionState.Driving) ScreenFade.Blink(head);
            SetPaused(false);
            ResetSession();
            State = SessionState.Welcome;
            running = false;
            Car.handbrake = true;
            if (ControllerTutorial.Instance) ControllerTutorial.Instance.Close();
            if (VRMenu.Instance) VRMenu.Instance.ShowWelcome();
            if (VRHud.Instance) VRHud.Instance.SetDrivingOverlayVisible(false);
            Say("welcome");
        }

        public void StartSession()
        {
            ScreenFade.Blink(head);                 // recenter + car reset happen behind a brief black frame
            SetPaused(false);
            ResetSession();
            Recenter();
            State = SessionState.Driving;
            running = true;
            Car.handbrake = false;
            throttleArmed = false;
            if (DriverInput.Instance) DriverInput.Instance.ResetStates();
            if (ControllerTutorial.Instance) ControllerTutorial.Instance.Close();
            if (VRMenu.Instance) VRMenu.Instance.Hide();
            if (VRHud.Instance) VRHud.Instance.SetDrivingOverlayVisible(true);
            SessionStarted?.Invoke();
            if (InstructionManager.Instance) InstructionManager.Instance.Begin();
        }

        public void RestartSession() => StartSession();

        // Welcome "Start Driving": each user's first drive goes through the controller tutorial.
        public void StartFromWelcome()
        {
            if (!TutorialDone && ControllerTutorial.Instance) ControllerTutorial.Instance.Begin();
            else StartSession();
        }

        public void ReplayTutorial() { if (ControllerTutorial.Instance) ControllerTutorial.Instance.Begin(); }

        public void ToggleSteeringMode()
        {
            Steering = Steering == SteeringMode.Thumbstick ? SteeringMode.Tilt : SteeringMode.Thumbstick;
            PlayerPrefs.SetInt("SteeringMode", Steering == SteeringMode.Tilt ? 1 : 0); PlayerPrefs.Save();
        }

        // Pause menu "Exit to Menu": back to the welcome card, keeping this user's seat and tutorial state.
        public void ExitToMenu() => EnterWelcome();

        public void NewUser()
        {
            PlayerPrefs.DeleteKey("LastScore");
            seatOffset = Vector3.zero;
            TutorialDone = false;
            if (Steering != SteeringMode.Thumbstick) ToggleSteeringMode();   // the tutorial teaches thumbstick steering
            EnterWelcome();
        }

        public void PauseSession()
        {
            if (State != SessionState.Driving) return;
            State = SessionState.Paused;
            SetPaused(true); pausedAt = Time.unscaledTime;
            if (VRMenu.Instance) VRMenu.Instance.ShowPause();
        }

        public void ResumeSession()
        {
            if (State != SessionState.Paused) return;
            State = SessionState.Driving;
            SetPaused(false);
            throttleArmed = false;                                   // the trigger that clicked "Resume" must not drive the car
            if (DriverInput.Instance) DriverInput.Instance.ResetStates();
            if (VRMenu.Instance) VRMenu.Instance.Hide();
        }

        // Safety: the drive pauses (and stays paused until Resume) when the headset loses focus (Quest menu, headset
        // removed, boundary) or a hand controller disconnects - otherwise the car would coast on with no brake.
        void OnEnable() { InputDevices.deviceDisconnected += OnDeviceLost; }
        void OnDisable() { InputDevices.deviceDisconnected -= OnDeviceLost; }
        bool LifecyclePauseApplies => !Application.isEditor || XRSettings.isDeviceActive;
        void OnApplicationFocus(bool focus) { if (!focus && LifecyclePauseApplies) PauseSession(); }
        void OnApplicationPause(bool pausedByOs) { if (pausedByOs && LifecyclePauseApplies) PauseSession(); }
        void OnDeviceLost(UnityEngine.XR.InputDevice d) { if ((d.characteristics & InputDeviceCharacteristics.Controller) != 0) PauseSession(); }
        public void TestLifecycle(bool focusLost) { if (focusLost) PauseSession(); }

        // Called by InstructionManager when all five instructions are resolved.
        public void FinishSession(string summary, bool passed)
        {
            State = SessionState.Results;
            running = false;
            Car.handbrake = true;     // brakes the car smoothly to a stop and holds it
            PlayerPrefs.SetInt("LastScore", score); PlayerPrefs.Save();
            if (VRHud.Instance) VRHud.Instance.SetDrivingOverlayVisible(false);
            StartCoroutine(ShowResultsWhenStopped(summary, passed));
        }

        // Bring the car to a safe stop first, then present the assessment card.
        System.Collections.IEnumerator ShowResultsWhenStopped(string summary, bool passed)
        {
            float t0 = Time.time;
            while (Car.SpeedKmh > .5f && Time.time - t0 < 4f) yield return null;
            yield return new WaitForSeconds(.4f);
            if (VRHud.Instance) VRHud.Instance.HideWarning();
            if (State == SessionState.Results && VRMenu.Instance) VRMenu.Instance.ShowResults(summary, passed);
        }

        void ResetSession()
        {
            Car.handbrake = true;
            Car.ResetTo(start, startRotation);
            var body = GetComponent<BodyMotionVisual>(); if (body) body.ResetMotion();
            indicator = 0; indicatorArmed = false; checkpoint = 0; score = 100; mistakes = 0; steer = 0; blink = 0; gearHold = 0; reverseHold = forwardHold = 0; reverseReleased = false;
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
        public void Recenter() => AlignHead(transform.TransformPoint(eyeLocal + seatOffset), transform.forward);

        // Moves the tracking origin (never the camera) so the tracked head ends up at worldEye looking along
        // worldForward: yaw about the head, then a translation. Call only behind black (ScreenFade) for comfort.
        public void AlignHead(Vector3 worldEye, Vector3 worldForward)
        {
            if (!origin || !head) return;
            Vector3 camFwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            Vector3 want = Vector3.ProjectOnPlane(worldForward, Vector3.up);
            if (camFwd.sqrMagnitude > 1e-4f && want.sqrMagnitude > 1e-4f)
            {
                float delta = Vector3.SignedAngle(camFwd, want, Vector3.up);
                origin.RotateAround(head.position, Vector3.up, delta);
            }
            origin.position += worldEye - head.position;
        }

        public void AdjustSeat(Vector3 delta)
        {
            var before = seatOffset;
            seatOffset = new Vector3(0, Mathf.Clamp(seatOffset.y + delta.y, -.12f, .12f), Mathf.Clamp(seatOffset.z + delta.z, -.12f, .12f));
            if (origin) origin.position += transform.TransformVector(seatOffset - before);   // never past the clamp
        }

        static void SetDeviceTrackingOrigin()
        {
            var subs = new List<XRInputSubsystem>();
            SubsystemManager.GetSubsystems(subs);
            foreach (var s in subs) s.TrySetTrackingOriginMode(TrackingOriginModeFlags.Device);
        }

        public void ResetVehicleToRoad()
        {
            ScreenFade.Blink(head);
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
                    float lane = seg.LaneCentre(seg.Lanes - 1);          // kerb-side lane
                    Vector3 centre = p - Vector3.Cross(Vector3.up, loc.tangent) * loc.lateral;
                    p = centre + Vector3.Cross(Vector3.up, dir) * lane;
                    r = Quaternion.LookRotation(dir, Vector3.up);
                }
            }
            p.y = start.y;
            bool hb = Car.handbrake;
            Car.ResetTo(p, r);
            Car.handbrake = hb;
            if (VRHud.Instance) VRHud.Instance.ShowInfo("Car reset");
        }

        // ------------------------------------------------------------------ per-frame input
        void Update()
        {
            var inp = DriverInput.Instance;
            if (!inp) return;
            bool kRestart = inp.KeyRestart, kRecenter = inp.KeyRecenter, kNewUser = inp.KeyNewUser;

            // Pause toggle (B / Menu / P / Esc), restart and recenter shortcuts. Menus themselves are driven by VRMenu.
            if (inp.BPressed || inp.MenuPressed)
            {
                if (State == SessionState.Driving) PauseSession();
                else if (State == SessionState.Paused) ResumeSession();
            }
            // The accelerator also resumes a paused drive (the pause card may be out of view): a fresh right-trigger press,
            // unless the right laser is on a pause-menu button (then the trigger clicks that button). As with Resume, the
            // throttle stays disarmed until the trigger is released, so the car never lurches off.
            bool rtDown = inp.RightTrigger > .6f;
            if (State == SessionState.Paused && rtDown && !resumeTriggerWas && Time.unscaledTime - pausedAt > .4f
                && !(VRMenu.Instance && VRMenu.Instance.CurrentPanel == "Pause" && VRMenu.Instance.RightLaserOnButton)
                && (!VRMenu.Instance || VRMenu.Instance.CurrentPanel == "Pause" || VRMenu.Instance.CurrentPanel == ""))
                ResumeSession();
            resumeTriggerWas = rtDown;
            if (kRestart && State != SessionState.Welcome) RestartSession();
            if (kNewUser) NewUser();
            recenterHold = inp.RightStickClick ? recenterHold + Time.unscaledDeltaTime : 0;
            if (kRecenter || recenterHold > .8f) { recenterHold = -999; Recenter(); }
            if (!inp.RightStickClick && recenterHold < 0) recenterHold = 0;

            bool driving = State == SessionState.Driving;
            if (driving)
            {
                if (inp.XPressed) { indicator = indicator == -1 ? 0 : -1; blink = 0; indicatorArmed = false; }   // lamp + tick at once
                if (inp.YPressed) { indicator = indicator == 1 ? 0 : 1; blink = 0; indicatorArmed = false; }
            }

            // ---- steering target
            float target;
            float speedKmh = Car ? Car.SpeedKmh : 0;
            if (Steering == SteeringMode.Tilt && !inp.KeyboardSteer)
            {
                // Optional mode: hold the right grip and twist the controller like a wheel.
                if (inp.RightGrip && !gripBefore) neutral = inp.RightRotation;
                target = inp.RightGrip ? Mathf.Clamp(-Mathf.DeltaAngle(0, (Quaternion.Inverse(neutral) * inp.RightRotation).eulerAngles.z) / 35 * sensitivity, -1, 1) : 0;
            }
            else
            {
                // Default: right thumbstick with a small deadzone and a gentle response curve for fine control.
                float sx = inp.RightStick.x;
                float mag = Mathf.InverseLerp(StickDeadzone, 1f, Mathf.Abs(sx));
                target = Mathf.Sign(sx) * Mathf.Pow(mag, 1.2f) * sensitivity;
            }
            gripBefore = inp.RightGrip;
            target = Mathf.Clamp(target, -1, 1);
            // Speed-sensitive response: quick at parking speeds, calmer at speed; always returns to centre when released.
            float speedT = Mathf.Clamp01(speedKmh / 100f);
            if (PhysicalSteer.HasValue) { steer = Mathf.Clamp(PhysicalSteer.Value, -1, 1); wheelReleasedAt = Time.time; }   // hands on the wheel take priority
            else
            {
                bool turningIn = Mathf.Abs(target) > Mathf.Abs(steer) && (steer == 0 || Mathf.Sign(target) == Mathf.Sign(steer));
                float rate = turningIn ? Mathf.Lerp(4.2f, 2.8f, speedT) : Mathf.Lerp(5f, 3.6f, speedT);   // was 3.4-1.7: sluggish at speed
                // just let go of the wheel: unwind gently, like a real wheel self-centring
                if (Time.time - wheelReleasedAt < 1.2f && !turningIn) rate = Mathf.Min(rate, 1.6f);
                steer = Mathf.MoveTowards(steer, Mathf.Abs(target) < .02f ? 0 : target, Time.deltaTime * rate);
            }

            // ---- pedals (analog). After a session starts, the throttle is ignored until the trigger has been released once.
            float rt = inp.RightTrigger, lt = inp.LeftTrigger;
            // (suppressed frames read as zero and must not count as a release)
            if (!throttleArmed && rt < .1f && !inp.Suppressed) throttleArmed = true;
            if (!throttleArmed) rt = 0;

            // ---- gear: automatic reverse on the brake trigger
            //  D, moving: left trigger only brakes (never reverses while rolling).
            //  D, stopped: release the left trigger, then squeeze it firmly and hold -> R (dash shows R, short chime + chip).
            //  R: left trigger backs up (low speed), right trigger brakes; stopped with the right trigger held -> D.
            if (driving)
            {
                float dt = Time.deltaTime;
                bool stopped = Mathf.Abs(Car.SignedSpeed) < StopDeadband;
                if (Car.Gear == VehicleGear.Drive)
                {
                    forwardHold = 0;
                    if (!stopped) { reverseReleased = false; reverseHold = 0; }
                    else if (lt < .15f) { if (!inp.Suppressed) reverseReleased = true; reverseHold = 0; }
                    else if (reverseReleased && lt >= reverseTriggerLevel && rt < .1f)
                    {
                        reverseHold += dt;
                        if (reverseHold > .5f && !reverseArmHintShown && VRHud.Instance) { reverseArmHintShown = true; VRHud.Instance.ShowInfo("Keep holding to reverse", 1.2f); }
                        if (reverseHold >= reverseHoldSeconds && Car.RequestGear(VehicleGear.Reverse)) GearChanged();
                    }
                    else reverseHold = 0;                     // light pressure: just holding the brake
                }
                else if (Car.Gear == VehicleGear.Reverse)
                {
                    reverseHold = 0; reverseReleased = false;
                    if (stopped && rt > .2f && lt < .1f) { forwardHold += dt; if (forwardHold >= forwardHoldSeconds && Car.RequestGear(VehicleGear.Drive)) GearChanged(); }
                    else forwardHold = 0;
                }
                if (inp.KeyboardReverseToggle && Car.RequestGear(Car.Gear == VehicleGear.Reverse ? VehicleGear.Drive : VehicleGear.Reverse)) GearChanged();   // editor shortcut (V)
            }

            if (!testInputOverride)
            {
                Car.steerInput = driving ? steer : 0;
                bool rev = Car.Gear == VehicleGear.Reverse;   // in R the triggers swap roles: left backs up, right brakes
                Car.throttle = driving ? (rev ? lt : rt) : 0;
                Car.brake = driving ? (rev ? rt : lt) : 1;
            }
            // pedal diagnostics (logcat "[Pedals]"): twice a second while either trigger is pressed or the gear is R
            if ((lt > .05f || rt > .05f || inp.RawLeftXR > .05f || inp.RawLeftAction > .05f || Car.Gear == VehicleGear.Reverse) && Time.unscaledTime >= nextPedalLog)
            {
                nextPedalLog = Time.unscaledTime + .5f;
                Debug.Log($"[Pedals] state {State} driving {driving} gear {Car.Gear} speed {Car.SignedSpeed * 3.6f:0.0} | LT {lt:0.00} (xr {inp.RawLeftXR:0.00}, action {inp.RawLeftAction:0.00}) RT {rt:0.00} armed {throttleArmed} | car brake {Car.brake:0.00} throttle {Car.throttle:0.00} override {testInputOverride} handbrake {Car.handbrake}");
            }
            // The real wheel shows the steering input; in the welcome/tutorial state it moves while the car stays parked.
            if (wheel) wheel.localRotation = Quaternion.Euler(0, 0, -(driving ? Car.steerInput : State == SessionState.Welcome ? steer : 0) * steeringWheelLockDeg);
            blink += Time.deltaTime;
            // Self-cancelling stalk (as in a real car): once the wheel has turned well into the signalled direction,
            // unwinding it to near centre switches the indicator off. Lane changes (small steering) keep it on.
            if (driving && indicator != 0 && !testInputOverride)
            {
                float sDir = steer * indicator;
                if (sDir > .35f) indicatorArmed = true;
                else if (indicatorArmed && sDir < .08f) { indicator = 0; indicatorArmed = false; }
            }

            if (driving && Car.NeedsRecovery && Time.time - lastRecoveryPrompt > 6)
            {
                lastRecoveryPrompt = Time.time;
                ResetVehicleToRoad();
            }
        }

        void GearChanged()
        {
            gearHold = 0; reverseHold = 0; forwardHold = 0; reverseReleased = false; reverseArmHintShown = false;
            if (!VRHud.Instance) return;
            if (Car.Gear == VehicleGear.Reverse) { VRHud.Instance.Notify("gear_r", reverseHintShown ? "Reverse" : "Reverse · right trigger brakes", RoadRules.WarningPriority.Low); reverseHintShown = true; }
            else VRHud.Instance.Notify("gear_d", "Drive", RoadRules.WarningPriority.Low);
        }

        void OnImpact(float kmh, Collision c)
        {
            if (State != SessionState.Driving || kmh < collisionWarningKmh || Time.time - lastCollision < 3) return;
            lastCollision = Time.time;
            // An AI car that drives into the (nearly) stationary player is the AI's fault: no penalty.
            var ai = c.collider ? c.collider.GetComponentInParent<TrafficCar>() : null;
            if (ai && Car.SpeedKmh < 5f && ai.SpeedMs > .5f)
            {
                if (VRHud.Instance) VRHud.Instance.ShowInfo("Light contact · no penalty", 1.6f);
                return;
            }
            score = Mathf.Max(0, score - 5); mistakes++;
            var ins = RoadRules.InstructorWarningManager.Instance;
            if (ins) ins.Warn("collision", "Collision. Keep your distance", RoadRules.WarningPriority.High, 3);
        }

        // ---- editor self-test hooks
        public void TestSetInputOverride(bool on) { testInputOverride = on; }
        public void TestSetIndicator(int dir) { indicator = dir; blink = 0; }
        public void TestForceDriving() { State = SessionState.Driving; running = true; paused = false; Time.timeScale = 1; Car.handbrake = false; }
    }
}

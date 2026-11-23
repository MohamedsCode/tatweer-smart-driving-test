using UnityEngine;
using UnityEngine.XR;
using CommonUsages = UnityEngine.XR.CommonUsages;

namespace Tatweer
{
    // Physical steering: reach toward the Patrol's wheel, hold either grip button and turn it, one- or two-handed.
    // Steering follows each hand's angle around the wheel axis RELATIVE to where it grabbed, so grabbing or
    // releasing never makes the wheel jump. While grabbed it overrides the thumbstick; on release control returns
    // to the thumbstick from the current angle (the simulator's normal smoothing / return-to-centre applies).
    // A generous grab zone around the rim keeps it reachable from different seats; Reach Assist widens it further.
    [DefaultExecutionOrder(-75)]
    public class SteeringWheelGrab : MonoBehaviour
    {
        public static SteeringWheelGrab Instance { get; private set; }
        public DrivingSimulator simulator;
        public Transform column;              // wheel hub frame: +Z into the dash, +X driver's right, +Y up
        public float rimRadius = .19f;
        public float grabBand = .14f;         // distance from the rim (in the wheel plane) that still counts as "on the wheel"
        public float grabDepth = .2f;         // distance in front of / behind the wheel plane
        public float smoothing = 22f;
        public bool reachAssist;              // larger grab zone for users who cannot reach comfortably

        public bool Grabbed => left.grabbing || right.grabbing;
        public bool AnyHandNear => left.near || right.near;
        public float WheelAngle { get; private set; }   // degrees, + = clockwise as seen by the driver (steer right)

        class Hand
        {
            public XRNode node; public bool valid, near, grabbing, gripWas; public Vector3 pos;
            public float angle0, wheel0, lastAngle, accum; public Transform marker; public MeshRenderer markerR;
        }
        readonly Hand left = new Hand { node = XRNode.LeftHand }, right = new Hand { node = XRNode.RightHand };
        MeshRenderer rimGlow; bool armsChecked, hasArms;
        float glow;

        void Awake()
        {
            Instance = this;
            reachAssist = PlayerPrefs.GetInt("ReachAssist", 0) == 1;
        }

        void Start()
        {
            if (!simulator) simulator = FindFirstObjectByType<DrivingSimulator>();
            if (!column && simulator && simulator.wheel) column = simulator.wheel.parent;
            if (!column) { enabled = false; return; }
            // Subtle rim highlight (shown when a hand can grab, stronger while held).
            rimGlow = UiKit.Shape(column, "Wheel grab highlight", UiKit.Ring(rimRadius - .012f, rimRadius + .012f), new Color(1, 1, 1, 0), new Vector3(0, 0, -.035f), 30);
            rimGlow.gameObject.layer = 0;
            foreach (var h in new[] { left, right })
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(go.GetComponent<Collider>());
                go.name = (h == left ? "Left" : "Right") + " hand marker";
                go.transform.SetParent(transform, false);
                go.transform.localScale = Vector3.one * .03f;
                h.marker = go.transform; h.markerR = go.GetComponent<MeshRenderer>();
                h.markerR.sharedMaterial = UiKit.PanelMaterial; h.markerR.sortingOrder = 31;
                h.markerR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                go.SetActive(false);
            }
        }

        public void SetReachAssist(bool on) { reachAssist = on; PlayerPrefs.SetInt("ReachAssist", on ? 1 : 0); PlayerPrefs.Save(); }

        // Angle of a world point around the wheel axis (0 = top, +90 = driver's right).
        float HandAngle(Vector3 world)
        {
            Vector3 l = column.InverseTransformPoint(world);
            return Mathf.Atan2(l.x, l.y) * Mathf.Rad2Deg;
        }

        bool Near(Vector3 world)
        {
            Vector3 l = column.InverseTransformPoint(world);
            float r = new Vector2(l.x, l.y).magnitude;
            float band = grabBand * (reachAssist ? 2f : 1f), depth = grabDepth * (reachAssist ? 1.8f : 1f);
            return Mathf.Abs(r - rimRadius) < band && Mathf.Abs(l.z) < depth;
        }

        void Update()
        {
            if (!column || !simulator) return;
            var origin = simulator.head ? simulator.head.parent : null;
            float lockDeg = simulator.steeringWheelLockDeg;
            // Current wheel angle = what the car is steering now (continuity when grabbing).
            float current = simulator.SteerValue * lockDeg;
            bool allow = simulator.State == SessionState.Driving || simulator.State == SessionState.Welcome;
            var inp = DriverInput.Instance;

            foreach (var h in new[] { left, right })
            {
                if (testMode) continue;
                var dev = InputDevices.GetDeviceAtXRNode(h.node);
                h.valid = origin && dev.isValid && dev.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 p);
                if (h.valid) { dev.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 pp); h.pos = origin.TransformPoint(pp); }
                bool grip = h.valid && dev.TryGetFeatureValue(CommonUsages.gripButton, out bool g) && g;
                if (inp && h.node == XRNode.RightHand && h.valid) grip |= inp.RightGrip;
                h.near = allow && h.valid && Near(h.pos);
                // Tilt-steering mode uses the right grip itself; leave that hand to it.
                bool tiltOwnsRight = h.node == XRNode.RightHand && simulator.Steering == SteeringMode.Tilt && !h.grabbing;
                if (grip && !h.gripWas && h.near && !tiltOwnsRight)
                {
                    h.grabbing = true; h.angle0 = h.lastAngle = HandAngle(h.pos); h.accum = 0; h.wheel0 = current;
                    if (HapticsManager.Instance) HapticsManager.Instance.Pulse(h.node, HapticsManager.Kind.Grab);
                }
                if (h.grabbing && (!grip || !allow || !h.valid))
                {
                    h.grabbing = false;
                    if (HapticsManager.Instance) HapticsManager.Instance.Pulse(h.node, HapticsManager.Kind.Release);
                }
                h.gripWas = grip;
                if (h.marker)
                {
                    bool show = h.valid && allow;
                    if (h.marker.gameObject.activeSelf != show) h.marker.gameObject.SetActive(show);
                    if (show)
                    {
                        h.marker.position = h.pos;
                        UiKit.SetColor(h.markerR, h.grabbing ? UiKit.Success : h.near ? UiKit.Accent : UiKit.WithAlpha(UiKit.Text, .55f));
                    }
                }
            }

            if (Grabbed)
            {
                float sum = 0; int n = 0;
                foreach (var h in new[] { left, right })
                    if (h.grabbing)
                    {
                        // accumulate frame to frame: a hand turning the rim past 180 deg keeps winding, never wraps
                        float ang = HandAngle(h.pos); h.accum += Mathf.DeltaAngle(h.lastAngle, ang); h.lastAngle = ang;
                        sum += h.wheel0 + h.accum; n++;
                    }
                float target = Mathf.Clamp(sum / n, -lockDeg, lockDeg);
                WheelAngle = Mathf.Lerp(WheelAngle, target, 1 - Mathf.Exp(-smoothing * Time.deltaTime));
                simulator.PhysicalSteer = WheelAngle / lockDeg;
            }
            else
            {
                WheelAngle = current;
                simulator.PhysicalSteer = null;
            }

            // with the permanent driver arms on the wheel the rim highlight would be a second, conflicting hand cue
            if (!armsChecked) { armsChecked = true; hasArms = FindFirstObjectByType<DriverArms>(); }
            float want = hasArms ? 0f : Grabbed ? .55f : AnyHandNear ? .3f : 0f;
            glow = Mathf.MoveTowards(glow, want, Time.deltaTime * 2.5f);
            if (rimGlow) { rimGlow.enabled = glow > .01f; if (rimGlow.enabled) UiKit.SetColor(rimGlow, UiKit.WithAlpha(Grabbed ? UiKit.Success : UiKit.Accent, glow)); }
        }

        // ---- self-test hooks (editor): simulate a hand on the rim at an angle with the grip held.
        bool testMode;
        public void TestEnd() { testMode = false; left.grabbing = right.grabbing = false; }
        public void TestGrab(bool rightHand, float angleDeg, bool grip)
        {
            testMode = true;
            var h = rightHand ? right : left;
            float a = angleDeg * Mathf.Deg2Rad;
            Vector3 world = column.TransformPoint(new Vector3(Mathf.Sin(a), Mathf.Cos(a), 0) * rimRadius);
            float current = simulator.SteerValue * simulator.steeringWheelLockDeg;
            if (grip && !h.grabbing) { h.grabbing = true; h.angle0 = h.lastAngle = HandAngle(world); h.accum = 0; h.wheel0 = current; }
            if (!grip) h.grabbing = false;
            h.pos = world; h.valid = true; h.near = Near(world);
        }
    }
}

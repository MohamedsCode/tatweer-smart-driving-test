using UnityEngine;

namespace Tatweer
{
    // First-person driver arms that ALWAYS hold the steering wheel (visual only; the controllers only provide input).
    //
    // Each hand follows a grip target parented to the rotating wheel mesh (9 and 3 o'clock), so the wheel, the hands and
    // the car's steering all come from the one authoritative steering value the simulator writes to the wheel. The arm
    // is solved with an analytic two-bone IK from a fixed shoulder (car frame) with the elbow bending down and outward;
    // the hand is placed rigidly from the grip socket authored inside the fist (ARMS_SPEC.md):
    //     handRot = grip.rotation * Inverse(socket.localRotation),  handPos = grip.position - handRot * socket.localPosition
    // Half of the wrist's roll about the forearm goes to the forearm, so the wrist never candy-wraps.
    // Cost: two 40-bone skinned meshes (5.6k tris each) and a handful of vector ops per frame.
    [DefaultExecutionOrder(200)]
    public class DriverArms : MonoBehaviour
    {
        [System.Serializable]
        public class Arm
        {
            public Transform upper, fore, hand, socket, grip;
            public Vector3 elbowHintLocal;        // in the car frame: where the elbow should point (down and outward)
            [HideInInspector] public Quaternion upperRest, foreRest, handRest; [HideInInspector] public Vector3 shoulderRest;
            [HideInInspector] public Vector3 upperAlong, upperHinge, foreAlong, foreHinge;
            [HideInInspector] public float a, b; [HideInInspector] public bool ready;
            public float LastReachError { get; set; }   // metres the hand is short of its grip (0 when reachable)
        }

        public Transform car;                       // the vehicle body (arms are car-locked, never head-locked)
        public Arm left = new Arm(), right = new Arm();
        [Range(0, 1)] public float forearmTwistShare = .5f;
        public float maxProtraction = .12f;         // m a shoulder may reach forward (as a driver does turning hard)
        public float reachSlack = .025f;             // keep the elbow this far from fully straight
        public float MaxReachError => Mathf.Max(left.LastReachError, right.LastReachError);

        void Awake() { Init(left); Init(right); }

        static void Init(Arm m)
        {
            if (!m.upper || !m.fore || !m.hand || !m.socket) return;
            m.upperRest = m.upper.localRotation; m.foreRest = m.fore.localRotation; m.handRest = m.hand.localRotation;
            if (m.upper.parent) m.shoulderRest = m.upper.parent.localPosition;
            Vector3 r = m.upper.position, e = m.fore.position, w = m.hand.position;
            m.a = Vector3.Distance(r, e); m.b = Vector3.Distance(e, w);
            Vector3 hinge = Vector3.Cross(e - r, w - e).normalized;
            m.upperAlong = m.upper.InverseTransformDirection(e - r).normalized; m.upperHinge = m.upper.InverseTransformDirection(hinge);
            m.foreAlong = m.fore.InverseTransformDirection(w - e).normalized; m.foreHinge = m.fore.InverseTransformDirection(hinge);
            m.ready = m.a > .05f && m.b > .05f && hinge.sqrMagnitude > .5f;
        }

        void LateUpdate()
        {
            Solve(left); Solve(right);
        }

        // Editor checks: bind from the current (rest) pose and solve once.
        public void SolveNow() { Init(left); Init(right); Solve(left); Solve(right); }

        void Solve(Arm m)
        {
            if (!m.ready || !m.grip) return;
            m.upper.localRotation = m.upperRest; m.fore.localRotation = m.foreRest; m.hand.localRotation = m.handRest;
            var shoulder = m.upper.parent; if (shoulder) shoulder.localPosition = m.shoulderRest;

            Quaternion handRot = m.grip.rotation * Quaternion.Inverse(m.socket.localRotation);
            Vector3 handPos = m.grip.position - handRot * Vector3.Scale(m.socket.localPosition, m.hand.lossyScale);

            // out of comfortable reach: the shoulder comes forward (protraction) instead of the hand leaving the wheel
            Vector3 toHand = handPos - m.upper.position; float reach = m.a + m.b - reachSlack, over = toHand.magnitude - reach;
            if (over > 0 && shoulder) shoulder.position += toHand.normalized * Mathf.Min(over, maxProtraction);

            Vector3 root = m.upper.position, toT = handPos - root;
            float dist = toT.magnitude, c = Mathf.Clamp(dist, Mathf.Abs(m.a - m.b) + 1e-3f, m.a + m.b - 1e-3f);
            m.LastReachError = Mathf.Max(0, dist - c);
            Vector3 d = toT / Mathf.Max(dist, 1e-5f);
            Vector3 hint = (car ? car.TransformPoint(m.elbowHintLocal) : root + Vector3.down) - root;
            Vector3 p = hint - Vector3.Dot(hint, d) * d;
            if (p.sqrMagnitude < 1e-8f) p = Vector3.ProjectOnPlane(Vector3.down, d);
            p.Normalize();
            float cosA = Mathf.Clamp((m.a * m.a + c * c - m.b * m.b) / (2 * m.a * c), -1, 1), sinA = Mathf.Sqrt(1 - cosA * cosA);
            Vector3 elbow = root + d * (m.a * cosA) + p * (m.a * sinA), wrist = root + d * c;
            Vector3 hinge = Vector3.Cross(elbow - root, wrist - elbow).normalized;

            m.upper.rotation = Frame(hinge, elbow - root) * Quaternion.Inverse(Frame(m.upperHinge, m.upperAlong));
            m.fore.rotation = Frame(hinge, wrist - elbow) * Quaternion.Inverse(Frame(m.foreHinge, m.foreAlong));

            // share the wrist roll with the forearm (swing-twist about the forearm axis)
            if (forearmTwistShare > 0)
            {
                Quaternion want = Quaternion.Inverse(m.fore.rotation) * handRot;            // hand in the forearm frame
                Quaternion delta = want * Quaternion.Inverse(m.handRest);                   // change from the rest pose
                Vector3 axis = m.foreAlong; Vector3 v = new Vector3(delta.x, delta.y, delta.z);
                Vector3 proj = Vector3.Dot(v, axis) * axis;
                var twist = new Quaternion(proj.x, proj.y, proj.z, delta.w);
                float n = Mathf.Sqrt(twist.x * twist.x + twist.y * twist.y + twist.z * twist.z + twist.w * twist.w);
                if (n > 1e-5f) { twist = new Quaternion(twist.x / n, twist.y / n, twist.z / n, twist.w / n); m.fore.rotation = m.fore.rotation * Quaternion.Slerp(Quaternion.identity, twist, forearmTwistShare); }
            }
            m.hand.rotation = handRot;
        }

        // rotation whose local "forward" is the hinge and local "up" the bone direction (orthogonalised)
        static Quaternion Frame(Vector3 hinge, Vector3 along)
        {
            along.Normalize();
            Vector3 h = hinge - Vector3.Dot(hinge, along) * along;
            return Quaternion.LookRotation(h.sqrMagnitude > 1e-8f ? h.normalized : Vector3.Cross(along, Vector3.right), along);
        }
    }
}

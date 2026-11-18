using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using CommonUsages = UnityEngine.XR.CommonUsages;

namespace DesertDrive
{
    // Single source of controller input for driving, menus and the tutorial.
    // Each control is read through the Input System (OpenXR Touch profile bindings, the project's active input
    // backend) AND the XR InputDevices API, taking the stronger value, so a control works if either path reports it.
    // Desktop keyboard mapping is merged in for editor testing.
    [DefaultExecutionOrder(-90)]
    public class DriverInput : MonoBehaviour
    {
        public static DriverInput Instance { get; private set; }

        public float RightTrigger { get; private set; }
        public float LeftTrigger { get; private set; }
        public Vector2 RightStick { get; private set; }
        public Vector2 LeftStick { get; private set; }
        public bool A { get; private set; }
        public bool B { get; private set; }
        public bool X { get; private set; }
        public bool Y { get; private set; }
        public bool Menu { get; private set; }
        public bool RightGrip { get; private set; }
        public bool RightStickClick { get; private set; }
        public Quaternion RightRotation { get; private set; } = Quaternion.identity;
        public bool KeyboardSteer { get; private set; }   // A/D held (digital)
        public bool KeyboardReverseToggle { get; private set; }
        public bool Suppressed => Time.frameCount <= suppressUntilFrame;
        public bool KeyRestart { get; private set; }      // R
        public bool KeyNewUser { get; private set; }      // N
        public bool KeyRecenter { get; private set; }     // F
        bool vWas, rWas, nWas, fWas;

        // Edges (true only on the frame the control went down).
        public bool APressed { get; private set; }
        public bool BPressed { get; private set; }
        public bool XPressed { get; private set; }
        public bool YPressed { get; private set; }
        public bool MenuPressed { get; private set; }

        InputAction rTrig, lTrig, rStick, lStick, aBtn, bBtn, xBtn, yBtn, menuBtn, rGrip, rStickClick, rRot;
        bool aWas, bWas, xWas, yWas, menuWas;
        int suppressUntilFrame;

        void Awake()
        {
            Instance = this;
            rTrig = Act("RightTrigger", "<XRController>{RightHand}/trigger");
            lTrig = Act("LeftTrigger", "<XRController>{LeftHand}/trigger");
            rStick = Act("RightStick", "<XRController>{RightHand}/thumbstick", InputActionType.Value, "Vector2");
            lStick = Act("LeftStick", "<XRController>{LeftHand}/thumbstick", InputActionType.Value, "Vector2");
            aBtn = Act("A", "<XRController>{RightHand}/primaryButton", InputActionType.Button);
            bBtn = Act("B", "<XRController>{RightHand}/secondaryButton", InputActionType.Button);
            xBtn = Act("X", "<XRController>{LeftHand}/primaryButton", InputActionType.Button);
            yBtn = Act("Y", "<XRController>{LeftHand}/secondaryButton", InputActionType.Button);
            menuBtn = Act("Menu", "<XRController>{LeftHand}/menu", InputActionType.Button);
            rGrip = Act("RightGrip", "<XRController>{RightHand}/gripPressed", InputActionType.Button);
            rStickClick = Act("RightStickClick", "<XRController>{RightHand}/thumbstickClicked", InputActionType.Button);
            rRot = Act("RightRotation", "<XRController>{RightHand}/deviceRotation", InputActionType.Value, "Quaternion");
        }

        static InputAction Act(string name, string path, InputActionType type = InputActionType.Value, string controlType = "Axis")
        {
            var a = new InputAction(name, type, path, expectedControlType: type == InputActionType.Button ? "Button" : controlType);
            a.Enable();
            return a;
        }

        void OnDestroy()
        {
            foreach (var a in new[] { rTrig, lTrig, rStick, lStick, aBtn, bBtn, xBtn, yBtn, menuBtn, rGrip, rStickClick, rRot }) a?.Dispose();
        }

        // Clears edges and holds analog inputs at zero for a few frames (menu -> gameplay transitions).
        public void ResetStates(int frames = 3)
        {
            suppressUntilFrame = Time.frameCount + frames;
            APressed = BPressed = XPressed = YPressed = MenuPressed = false;
        }

        void Update()
        {
            var right = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            var left = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            right.TryGetFeatureValue(CommonUsages.trigger, out float rt);
            left.TryGetFeatureValue(CommonUsages.trigger, out float lt);
            right.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 rs);
            left.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 ls);
            right.TryGetFeatureValue(CommonUsages.primaryButton, out bool a);
            right.TryGetFeatureValue(CommonUsages.secondaryButton, out bool b);
            left.TryGetFeatureValue(CommonUsages.primaryButton, out bool x);
            left.TryGetFeatureValue(CommonUsages.secondaryButton, out bool y);
            left.TryGetFeatureValue(CommonUsages.menuButton, out bool menu);
            right.TryGetFeatureValue(CommonUsages.gripButton, out bool grip);
            right.TryGetFeatureValue(CommonUsages.primary2DAxisClick, out bool click);
            bool haveRot = right.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion rot);

            rt = Mathf.Max(rt, rTrig.ReadValue<float>());
            lt = Mathf.Max(lt, lTrig.ReadValue<float>());
            rs = Stronger(rs, rStick.ReadValue<Vector2>());
            ls = Stronger(ls, lStick.ReadValue<Vector2>());
            a |= aBtn.IsPressed(); b |= bBtn.IsPressed(); x |= xBtn.IsPressed(); y |= yBtn.IsPressed();
            menu |= menuBtn.IsPressed(); grip |= rGrip.IsPressed(); click |= rStickClick.IsPressed();
            if (!haveRot && rRot.activeControl != null) { rot = rRot.ReadValue<Quaternion>(); haveRot = true; }

            // Desktop keyboard (editor testing): W accelerate, S brake, A/D steer, Q/E indicators, Enter confirm, P/Esc pause, V reverse.
            var k = Keyboard.current;
            KeyboardSteer = false; KeyboardReverseToggle = false; KeyRestart = KeyNewUser = KeyRecenter = false;
            if (k != null)
            {
                if (k.wKey.isPressed) rt = 1;
                if (k.sKey.isPressed) lt = 1;
                if (k.aKey.isPressed) { rs.x = -1; KeyboardSteer = true; }
                if (k.dKey.isPressed) { rs.x = 1; KeyboardSteer = true; }
                x |= k.qKey.isPressed; y |= k.eKey.isPressed;
                a |= k.enterKey.isPressed || k.numpadEnterKey.isPressed;
                b |= k.pKey.isPressed || k.escapeKey.isPressed;
                // Edges tracked here from isPressed (works for every keyboard device, including test/virtual ones).
                bool v = k.vKey.isPressed, r = k.rKey.isPressed, n = k.nKey.isPressed, f = k.fKey.isPressed;
                KeyboardReverseToggle = v && !vWas; KeyRestart = r && !rWas; KeyNewUser = n && !nWas; KeyRecenter = f && !fWas;
                vWas = v; rWas = r; nWas = n; fWas = f;
            }

            if (Time.frameCount <= suppressUntilFrame) { rt = lt = 0; rs = ls = Vector2.zero; a = b = x = y = menu = false; }
            RightTrigger = Mathf.Clamp01(rt); LeftTrigger = Mathf.Clamp01(lt);
            RightStick = rs; LeftStick = ls;
            RightGrip = grip; RightStickClick = click; if (haveRot) RightRotation = rot;
            APressed = a && !aWas; BPressed = b && !bWas; XPressed = x && !xWas; YPressed = y && !yWas; MenuPressed = menu && !menuWas;
            A = a; B = b; X = x; Y = y; Menu = menu;
            aWas = a; bWas = b; xWas = x; yWas = y; menuWas = menu;
        }

        static Vector2 Stronger(Vector2 p, Vector2 q) => q.sqrMagnitude > p.sqrMagnitude ? q : p;

        // Short haptic pulse (tutorial confirmations).
        public static void Pulse(XRNode node, float amplitude = .4f, float seconds = .08f)
        {
            var d = InputDevices.GetDeviceAtXRNode(node);
            if (d.isValid && d.TryGetHapticCapabilities(out var caps) && caps.supportsImpulse) d.SendHapticImpulse(0, amplitude, seconds);
        }
    }
}

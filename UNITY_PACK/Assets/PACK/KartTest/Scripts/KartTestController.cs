using System;
using PhysX5ForUnity;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PACK.KartTest
{
    /// <summary>
    /// New-Input-System controller for the PhysX kart test. It also animates the
    /// visible steering wheel and provides a native-actor reset for fast tuning.
    /// </summary>
    [DefaultExecutionOrder(42)]
    public sealed class KartTestController : MonoBehaviour
    {
        [Header("PhysX vehicle")]
        public PhysxVehicle vehicle;

        [Header("Steering wheel visual")]
        public Transform steeringWheelPivot;
        public Vector3 steeringWheelAxisLocal = Vector3.forward;
        [Min(0.0f)] public float steeringWheelDegrees = 210.0f;

        [Header("Input response")]
        [Min(0.0f)] public float steerResponse = 5.5f;
        [Min(0.0f)] public float steerReturnResponse = 7.0f;

        [Header("Reset pose")]
        public Vector3 resetPosition;
        public Vector3 resetEulerAngles = new Vector3(0.0f, 90.0f, 0.0f);
        public float autoResetBelowY = -3.0f;

        [Header("Live input (read only)")]
        [Range(0.0f, 1.0f)] public float throttle;
        [Range(0.0f, 1.0f)] public float brake;
        [Range(0.0f, 1.0f)] public float handbrake;
        [Range(-1.0f, 1.0f)] public float steer;

        // PhysX Vehicle2 defines eAUTOMATIC_GEAR as the unsigned sentinel 0xFF.
        private const int AutomaticGear = 0xFF;

        private Quaternion _steeringWheelRestRotation;
        private float _steerTarget;
        private Vector3 _previousPosition;
        private float _displaySpeedKph;
        private string _displayGear = "-";
        private bool _initialPoseApplied;
        private GUIStyle _titleStyle;
        private GUIStyle _labelStyle;

        private void Awake()
        {
            if (vehicle == null)
            {
                vehicle = GetComponent<PhysxVehicle>();
            }

            if (steeringWheelPivot != null)
            {
                _steeringWheelRestRotation = steeringWheelPivot.localRotation;
            }

            _previousPosition = transform.position;
        }

        private void Update()
        {
            ReadInput();
            UpdateSteeringWheel();
            UpdateDisplayedSpeed();

            bool keyboardReset = Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame;
            bool gamepadReset = Gamepad.current != null && Gamepad.current.buttonNorth.wasPressedThisFrame;
            if (keyboardReset || gamepadReset)
            {
                ResetKart();
            }
        }

        private void FixedUpdate()
        {
            if (vehicle == null || !vehicle.IsFinalized)
            {
                _displayGear = "-";
                return;
            }

            _displayGear = FormatGear(vehicle.GetDriveState().currentGear);

            if (!_initialPoseApplied)
            {
                _initialPoseApplied = true;
                ResetKart();
                return;
            }

            vehicle.SetCommands(brake, handbrake, throttle, steer);
            if (vehicle.driveType == PhysxVehicle.VehicleDriveType.Engine)
            {
                vehicle.SetTransmissionCommand(AutomaticGear, 0.0f);
            }

            if (transform.position.y < autoResetBelowY)
            {
                ResetKart();
            }
        }

        private void ReadInput()
        {
            float keyboardThrottle = 0.0f;
            float keyboardBrake = 0.0f;
            float keyboardSteer = 0.0f;
            float keyboardHandbrake = 0.0f;

            Keyboard keyboard = Keyboard.current;
            if (keyboard != null)
            {
                keyboardThrottle = keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed ? 1.0f : 0.0f;
                keyboardBrake = keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed ? 1.0f : 0.0f;
                keyboardSteer = (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed ? 1.0f : 0.0f)
                    - (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed ? 1.0f : 0.0f);
                keyboardHandbrake = keyboard.spaceKey.isPressed ? 1.0f : 0.0f;
            }

            float gamepadThrottle = 0.0f;
            float gamepadBrake = 0.0f;
            float gamepadSteer = 0.0f;
            float gamepadHandbrake = 0.0f;
            Gamepad gamepad = Gamepad.current;
            if (gamepad != null)
            {
                gamepadThrottle = gamepad.rightTrigger.ReadValue();
                gamepadBrake = gamepad.leftTrigger.ReadValue();
                gamepadSteer = gamepad.leftStick.x.ReadValue();
                gamepadHandbrake = gamepad.buttonSouth.isPressed ? 1.0f : 0.0f;
            }

            throttle = Mathf.Max(keyboardThrottle, gamepadThrottle);
            brake = Mathf.Max(keyboardBrake, gamepadBrake);
            handbrake = Mathf.Max(keyboardHandbrake, gamepadHandbrake);
            _steerTarget = Mathf.Abs(gamepadSteer) > Mathf.Abs(keyboardSteer) ? gamepadSteer : keyboardSteer;

            float response = Mathf.Abs(_steerTarget) > 0.001f ? steerResponse : steerReturnResponse;
            steer = Mathf.MoveTowards(steer, _steerTarget, response * Time.unscaledDeltaTime);
        }

        private void UpdateSteeringWheel()
        {
            if (steeringWheelPivot == null)
            {
                return;
            }

            Vector3 axis = steeringWheelAxisLocal.sqrMagnitude > 1e-6f
                ? steeringWheelAxisLocal.normalized
                : Vector3.forward;
            steeringWheelPivot.localRotation = _steeringWheelRestRotation
                * Quaternion.AngleAxis(-steer * steeringWheelDegrees, axis);
        }

        private void UpdateDisplayedSpeed()
        {
            float dt = Time.unscaledDeltaTime;
            if (dt <= 1e-5f)
            {
                return;
            }

            float instantaneousKph = Vector3.Distance(transform.position, _previousPosition) / dt * 3.6f;
            _displaySpeedKph = Mathf.Lerp(_displaySpeedKph, instantaneousKph, 1.0f - Mathf.Exp(-5.0f * dt));
            _previousPosition = transform.position;
        }

        private string FormatGear(int gearIndex)
        {
            if (vehicle == null || vehicle.driveType != PhysxVehicle.VehicleDriveType.Engine)
            {
                return gearIndex.ToString();
            }

            int neutralGear = vehicle.gearbox != null ? vehicle.gearbox.neutralGear : 1;
            if (gearIndex == neutralGear)
            {
                return "N";
            }

            if (gearIndex < neutralGear)
            {
                int reverseGear = neutralGear - gearIndex;
                return reverseGear == 1 ? "R" : $"R{reverseGear}";
            }

            return (gearIndex - neutralGear).ToString();
        }

        public void ResetKart()
        {
            Quaternion rotation = Quaternion.Euler(resetEulerAngles);
            transform.SetPositionAndRotation(resetPosition, rotation);

            if (vehicle != null && vehicle.IsFinalized && vehicle.VehiclePtr != IntPtr.Zero)
            {
                IntPtr actor = Physx.GetVehicleActor(vehicle.VehiclePtr);
                if (actor != IntPtr.Zero)
                {
                    PxTransformData pose = new PxTransformData(resetPosition, rotation);
                    Physx.SetRigidActorPose(actor, ref pose, true);
                    Vector3 zero = Vector3.zero;
                    Physx.SetLinearVelocity(actor, ref zero);
                    Physx.SetAngularVelocity(actor, ref zero);
                    vehicle.SetCommands(0.0f, 0.0f, 0.0f, 0.0f);
                }
            }

            throttle = 0.0f;
            brake = 0.0f;
            handbrake = 0.0f;
            steer = 0.0f;
            _steerTarget = 0.0f;
            _displaySpeedKph = 0.0f;
            _previousPosition = resetPosition;
        }

        private void OnGUI()
        {
            EnsureGuiStyles();
            const float width = 390.0f;
            GUI.Box(new Rect(14.0f, 14.0f, width, 187.0f), GUIContent.none);
            GUI.Label(new Rect(28.0f, 24.0f, width - 28.0f, 28.0f), "PHYSX KART TUNING TRACK", _titleStyle);
            string vehicleState = vehicle == null ? "MISSING" : vehicle.IsFinalized ? "READY" : "WAITING";
            GUI.Label(new Rect(28.0f, 55.0f, width - 28.0f, 22.0f),
                $"PhysX {vehicleState,-7}   Gear {_displayGear,-2}   Speed {_displaySpeedKph,5:0.0} km/h   Steer {steer,5:0.00}", _labelStyle);
            GUI.Label(new Rect(28.0f, 78.0f, width - 28.0f, 22.0f),
                $"Throttle  {throttle,4:0.00}     Brake  {brake,4:0.00}     Handbrake  {handbrake,4:0.00}", _labelStyle);
            GUI.Label(new Rect(28.0f, 103.0f, width - 28.0f, 22.0f),
                "W/S or triggers: throttle/brake   A/D or stick: steer", _labelStyle);
            GUI.Label(new Rect(28.0f, 127.0f, width - 28.0f, 22.0f),
                "Space / gamepad A: handbrake", _labelStyle);
            GUI.Label(new Rect(28.0f, 151.0f, width - 28.0f, 22.0f),
                "R / gamepad Y: reset to start", _labelStyle);
            GUI.Label(new Rect(28.0f, 175.0f, width - 28.0f, 22.0f),
                "Click the Game view before using keyboard controls", _labelStyle);
        }

        private void EnsureGuiStyles()
        {
            if (_titleStyle != null)
            {
                return;
            }

            _titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 16,
                fontStyle = FontStyle.Bold,
                normal = { textColor = new Color(0.95f, 0.78f, 0.2f) }
            };
            _labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                normal = { textColor = Color.white }
            };
        }
    }
}

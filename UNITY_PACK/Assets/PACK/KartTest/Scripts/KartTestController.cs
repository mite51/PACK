using System;
using System.IO;
using PhysX5ForUnity;
using UnityEngine;
using UnityEngine.InputSystem;
using UNDPWR.Gameplay;

namespace PACK.KartTest
{
    /// <summary>Local input and tuning UI. KartPhysxSimulationDriver owns physics timing.</summary>
    [DefaultExecutionOrder(-30)]
    public sealed class KartTestController : MonoBehaviour
    {
        public PhysxVehicle vehicle;
        public KartStats stats = new KartStats();
        [Tooltip("Optional versioned JSON profile, compatible with ovphysx_tuner.")]
        public TextAsset initialProfile;
        [Tooltip("Unity-side feel overrides on top of the stats. All-default values reproduce the Python reference.")]
        public KartHandling handling = KartHandling.Loose;
        public Transform steeringWheelPivot;
        public Vector3 steeringWheelAxisLocal = Vector3.forward;
        public float steeringWheelDegrees = 210;
        [Tooltip("Runtime reset point. Captured from the vehicle's scene pose on entering Play Mode.")]
        public Vector3 resetPosition;
        public Vector3 resetEulerAngles = new Vector3(0, 90, 0);
        public float autoResetBelowY = -3;
        [Tooltip("Interpolate the kart's rendered pose between 120 Hz physics ticks (sets the vehicle's PhysX interpolation).")]
        public bool interpolateVisual = true;
        public float throttle, brake, handbrake, steer;
        public KartNativeAdapter Adapter { get; private set; }
        public KartInput Input { get; private set; }
        public bool UseScriptedInput { get; set; }
        public KartInput ScriptedInput { get; set; }
        public bool IsSettling => _settleSteps > 0;
        public double SimulationTime { get; private set; }
        public event Action<KartTestController, KartBodyState> AfterStep;
        private KartStats _staged;
        private bool _resetRequested = true, _showTuning = true, _sliderPending;
        private int _settleSteps;
        private Quaternion _wheelRest;
        private Vector3[] _wheelPositions;
        private Quaternion[] _wheelRotations;
        private string _message = "Default 100 cc profile";
        private KartEffects _effects;
        private string ProfilePath => Path.Combine(Application.persistentDataPath, "kart-profile.json");

        private void Awake()
        {
            if (vehicle == null) vehicle = GetComponent<PhysxVehicle>();
            // Capture the authored world pose before the native vehicle starts simulating.
            resetPosition = vehicle.transform.position;
            resetEulerAngles = vehicle.transform.eulerAngles;
            KartNativeAdapter.ConfigureChassis(vehicle);
            if (initialProfile != null) stats = KartStats.FromJson(initialProfile.text);
            _staged = stats.Copy();
            if (enabled) _effects = GetComponent<KartEffects>() ?? gameObject.AddComponent<KartEffects>();
            vehicle.interpolation = interpolateVisual ? PhysxInterpolationMode.Interpolate : PhysxInterpolationMode.None;
            if (steeringWheelPivot != null) _wheelRest = steeringWheelPivot.localRotation;
            vehicle.CollectWheels();
            _wheelPositions = new Vector3[vehicle.Wheels.Count];
            _wheelRotations = new Quaternion[vehicle.Wheels.Count];
            for (int i = 0; i < vehicle.Wheels.Count; i++)
            { _wheelPositions[i] = vehicle.Wheels[i].transform.localPosition; _wheelRotations[i] = vehicle.Wheels[i].transform.localRotation; }
        }

        public static KartInput ReadDeviceInput()
        {
            var input = new KartInput();
            var k = Keyboard.current;
            if (k != null)
            {
                input.Forward = k.wKey.isPressed || k.upArrowKey.isPressed ? 1 : 0;
                input.Backward = k.sKey.isPressed || k.downArrowKey.isPressed ? 1 : 0;
                input.Steer = (k.dKey.isPressed || k.rightArrowKey.isPressed ? 1 : 0) - (k.aKey.isPressed || k.leftArrowKey.isPressed ? 1 : 0);
                input.Drift = k.spaceKey.isPressed;
                input.Boost = k.leftShiftKey.isPressed || k.rightShiftKey.isPressed;
                input.Handbrake = k.leftCtrlKey.isPressed || k.rightCtrlKey.isPressed ? 1 : 0;
            }
            var pad = Gamepad.current;
            if (pad != null)
            {
                input.Forward = Mathf.Max(input.Forward, pad.rightTrigger.ReadValue());
                input.Backward = Mathf.Max(input.Backward, pad.leftTrigger.ReadValue());
                if (Mathf.Abs(pad.leftStick.x.ReadValue()) > Mathf.Abs(input.Steer)) input.Steer = pad.leftStick.x.ReadValue();
                input.Drift |= pad.buttonSouth.isPressed; input.Boost |= pad.rightShoulder.isPressed;
                input.Handbrake = Mathf.Max(input.Handbrake, pad.buttonWest.isPressed ? 1 : 0);
            }
            return input;
        }

        private void Update()
        {
            Input = UseScriptedInput ? ScriptedInput : ReadDeviceInput();
            throttle = Input.Forward; brake = Input.Backward; handbrake = Input.Handbrake; steer = Input.Steer;
            if (Keyboard.current != null)
            {
                if (Keyboard.current.rKey.wasPressedThisFrame) ResetKart();
                if (Keyboard.current.tabKey.wasPressedThisFrame) _showTuning = !_showTuning;
                if (Keyboard.current.enterKey.wasPressedThisFrame) ApplyStats(_staged);
            }
            if (Gamepad.current != null && Gamepad.current.buttonNorth.wasPressedThisFrame) ResetKart();
            if (steeringWheelPivot != null)
                steeringWheelPivot.localRotation = _wheelRest * Quaternion.AngleAxis(
                    -(Adapter?.Controller.Output.Steer ?? 0) * steeringWheelDegrees, steeringWheelAxisLocal.normalized);
        }

        public void ApplyStats(KartStats value)
        { value.Validate(); stats = value.Copy(); _staged = stats.Copy(); ResetKart(); }
        public void ResetKart() => _resetRequested = true;

        /// <summary>Remember the current position and orientation for resets during this play session.</summary>
        public void SetResetPositionToCurrent()
        {
            if (Adapter == null || !vehicle.IsFinalized) return;
            var pose = SimBody.GetPose(Adapter.Actor);
            resetPosition = pose.Position;
            resetEulerAngles = pose.Rotation.eulerAngles;
            _message = "Reset point set to current position and rotation";
        }

        public void BeforePhysicsStep(float dt)
        {
            if (!enabled || vehicle == null || !vehicle.IsFinalized || vehicle.externalSceneMembership) return;
            if (_resetRequested || Adapter == null || Adapter.ReadBody().Position.y < autoResetBelowY)
            {
                _resetRequested = false;
                // Rebuild with authored wheel poses for a fresh drivetrain, as in the Python tuner.
                for (int i = 0; i < vehicle.Wheels.Count; i++)
                { vehicle.Wheels[i].transform.localPosition = _wheelPositions[i]; vehicle.Wheels[i].transform.localRotation = _wheelRotations[i]; }
                Quaternion resetRotation = Quaternion.Euler(resetEulerAngles);
                vehicle.transform.SetPositionAndRotation(resetPosition, resetRotation);
                vehicle.Recreate();
                Adapter = new KartNativeAdapter(vehicle, stats, handling);
                // Recreate starts the native actor at the origin; move the actor as well as its visual.
                SimBody.Teleport(Adapter.Actor, resetPosition, resetRotation, Vector3.zero, Vector3.zero);
                vehicle.SnapInterpolation();
                if (_effects != null) _effects.Clear();
                _settleSteps = KartStats.TickRate; SimulationTime = 0;
            }
            if (_settleSteps > 0)
            { vehicle.SetCommands(0, 0, 0, 0); _settleSteps--; return; }
            Input = UseScriptedInput ? ScriptedInput : ReadDeviceInput();
            Adapter.BeforeStep(Input, dt);
            SimulationTime += dt;
        }

        public void AfterPhysicsStep()
        {
            Adapter?.AfterStep();
            if (Adapter == null || IsSettling || SimulationTime <= 0) return;
            var body = Adapter.ReadBody();
            if (_effects != null) _effects.Sample(Adapter.Controller.Output, body, Adapter.Controller.State.Charge, Time.fixedDeltaTime);
            AfterStep?.Invoke(this, body);
        }

        private void OnGUI()
        {
            if (!_showTuning)
            {
                if (GUI.Button(new Rect(14, 14, 170, 30), "KART TUNER · Show")) _showTuning = true;
                return;
            }
            if (Adapter == null) return;
            var c = Adapter.Controller; var o = c.Output; var body = Adapter.ReadBody();
            GUILayout.BeginArea(new Rect(14, 14, 370, 820), GUI.skin.box);
            GUILayout.BeginHorizontal();
            GUILayout.Label($"KART TUNER   {stats.engine_cc} cc   {body.Speed:0.0} km/h");
            bool hideRequested = GUILayout.Button("Hide", GUILayout.Width(55));
            GUILayout.EndHorizontal();
            string boost = o.BoostSource == 1 ? "BOOSTING" : o.BoostSource == 2 ? "MINI-TURBO" : Input.Boost && c.State.Fuel == 0 ? "EMPTY · release to refill" : o.Refilling ? "REFILLING" : "READY";
            GUILayout.Label($"{(c.State.Direction > 0 ? "Forward" : "Reverse")}   Fuel {c.FuelFraction:P0}   {boost}");
            Rect fuel = GUILayoutUtility.GetRect(340, 12); GUI.Box(fuel, GUIContent.none);
            Color old = GUI.color; GUI.color = Color.cyan;
            GUI.DrawTexture(new Rect(fuel.x, fuel.y, fuel.width * c.FuelFraction, fuel.height), Texture2D.whiteTexture); GUI.color = old;
            GUILayout.Label($"Drift {c.State.Charge:0.00}s   Slip {body.Slip:0.0}°   Rear grip {c.State.RearGrip:P0}");
            GUILayout.Label("W/S pedals · A/D steer · Space drift · Shift boost");
            GUILayout.Label("Ctrl handbrake · R reset · Tab tuning · C camera");
            if (_showTuning)
            {
                GUILayout.Space(8);
                // Only stat edits may schedule an apply/reset; other GUI controls must not do so.
                bool previousChanged = GUI.changed;
                GUI.changed = false;
                int[] classes = { 50, 100, 150, 200 };
                _staged.engine_cc = classes[GUILayout.SelectionGrid(Array.IndexOf(classes, _staged.engine_cc), new[] { "50 cc", "100 cc", "150 cc", "200 cc" }, 4)];
                Slider("Top speed", ref _staged.top_speed); Slider("Acceleration", ref _staged.acceleration);
                Slider("Braking", ref _staged.braking); Slider("Steering", ref _staged.steering);
                Slider("Grip", ref _staged.grip); Slider("Drift", ref _staged.drift);
                Slider("Boost", ref _staged.boost); Slider("Assists", ref _staged.assists);
                if (GUI.changed) _sliderPending = true;
                GUI.changed |= previousChanged;
                if (_sliderPending && Event.current.rawType == EventType.MouseUp)
                { _sliderPending = false; ApplyStats(_staged); }
                // Handling overrides apply live (the controller holds this instance); no reset needed.
                GUILayout.Space(4);
                GUILayout.Label($"Handling   steer limit at speed {o.SteeringLimit * Mathf.Rad2Deg:0.0}°");
                bool handlingChanged = GUI.changed; GUI.changed = false;
                Slider("Steer floor", ref handling.SteerLimitFloor, 0, 1);
                Slider("Steer grip ×", ref handling.SteerLimitGripScale, .5f, 4);
                Slider("Counter-oversteer", ref handling.CounterOversteer, 0, 1);
                Slider("Slip recovery", ref handling.SlipRecovery, 0, 1);
                GUI.changed |= handlingChanged; // handling edits must not schedule a stat apply/reset
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Loose handling")) SetHandling(KartHandling.Loose);
                if (GUILayout.Button("Reference handling")) SetHandling(KartHandling.Reference);
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Apply / reset")) ApplyStats(_staged);
                if (GUILayout.Button("Default")) ApplyStats(new KartStats());
                if (GUILayout.Button("Random")) _staged = KartStats.Randomized(Environment.TickCount, _staged.engine_cc);
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Save profile")) TryProfile(() => { File.WriteAllText(ProfilePath, stats.ToJson()); _message = "Saved " + ProfilePath; });
                if (GUILayout.Button("Load profile")) TryProfile(() => { ApplyStats(KartStats.FromJson(File.ReadAllText(ProfilePath))); _message = "Profile loaded"; });
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Reset kart")) ResetKart();
                if (GUILayout.Button("Set reset here")) SetResetPositionToCurrent();
                GUILayout.EndHorizontal();
                GUILayout.Label(IsSettling ? "Settling suspension…" : _message);
            }
            GUILayout.EndArea();
            if (hideRequested) _showTuning = false;
        }
        private static void Slider(string label, ref float value, float min = 0, float max = 1)
        {
            GUILayout.BeginHorizontal(); GUILayout.Label($"{label}  {value:0.00}", GUILayout.Width(135));
            value = GUILayout.HorizontalSlider(value, min, max); GUILayout.EndHorizontal();
        }
        private void SetHandling(KartHandling value)
        {
            handling = value.Copy();
            if (Adapter != null) Adapter.Controller.Handling = handling;
        }
        private void TryProfile(Action action)
        { try { action(); } catch (Exception e) { _message = e.Message; Debug.LogWarning(e.Message); } }
    }
}

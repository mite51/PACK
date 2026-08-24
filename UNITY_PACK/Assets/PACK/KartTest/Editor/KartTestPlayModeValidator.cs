using System;
using PhysX5ForUnity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace PACK.KartTest.Editor
{
    /// <summary>Play Mode smoke test for the generated native PhysX setup.</summary>
    internal static class KartTestPlayModeValidator
    {
        private const string ScenePath = "Assets/PACK/KartTest/Scenes/KartRoundTrackTest.unity";
        private const double TimeoutSeconds = 12.0;
        private const double DriveSeconds = 4.0;

        private static double _launchTime;
        private static double _driveStartTime;
        private static bool _exitEditorOnFinish;
        private static bool _driveStarted;
        private static bool _physxErrorLogged;
        private static bool _createdTestKeyboard;
        private static bool _wStateObserved;
        private static bool _aStateObserved;
        private static float _peakThrottle;
        private static float _peakSteer;
        private static float _peakSteeringWheelDegrees;
        private static Vector3 _initialPosition;
        private static Vector3 _initialForward;
        private static Quaternion _initialWheelRotation;
        private static Quaternion _initialSteeringWheelRotation;
        private static Keyboard _testKeyboard;
        private static KartTestController _controller;
        private static PhysxVehicle _vehicle;
        private static PhysxVehicleWheelAttachment _wheel;

        public static void RunFromCommandLine()
        {
            Begin(exitEditorOnFinish: true);
        }

        public static void RunInEditor()
        {
            Begin(exitEditorOnFinish: false);
        }

        private static void Begin(bool exitEditorOnFinish)
        {
            _exitEditorOnFinish = exitEditorOnFinish;
            _launchTime = EditorApplication.timeSinceStartup;
            _driveStartTime = 0.0;
            _driveStarted = false;
            _physxErrorLogged = false;
            _createdTestKeyboard = false;
            _wStateObserved = false;
            _aStateObserved = false;
            _peakThrottle = 0.0f;
            _peakSteer = 0.0f;
            _peakSteeringWheelDegrees = 0.0f;
            _testKeyboard = null;
            _controller = null;
            _vehicle = null;
            _wheel = null;
            Application.logMessageReceived += OnLogMessage;
            EditorApplication.update += ValidateUpdate;
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            EditorApplication.EnterPlaymode();
        }

        private static void ValidateUpdate()
        {
            double now = EditorApplication.timeSinceStartup;
            if (now - _launchTime > TimeoutSeconds)
            {
                Finish(false, "Timed out waiting for a drivable finalized vehicle.");
                return;
            }

            if (!EditorApplication.isPlaying)
            {
                return;
            }

            if (_vehicle == null)
            {
                _controller = UnityEngine.Object.FindAnyObjectByType<KartTestController>();
                if (_controller == null || _controller.vehicle == null)
                {
                    return;
                }

                _vehicle = _controller.vehicle;
                PhysxVehicleWheelAttachment[] wheels = _vehicle.GetComponentsInChildren<PhysxVehicleWheelAttachment>();
                if (wheels.Length > 0)
                {
                    _wheel = wheels[0];
                }
            }

            if (!_vehicle.IsFinalized)
            {
                return;
            }

            if (!_driveStarted)
            {
                _driveStarted = true;
                _driveStartTime = now;
                _initialPosition = _vehicle.transform.position;
                _initialForward = _vehicle.transform.forward;
                if (_wheel != null && _wheel.wheelVisual != null)
                {
                    _initialWheelRotation = _wheel.wheelVisual.rotation;
                }
                if (_controller.steeringWheelPivot != null)
                {
                    _initialSteeringWheelRotation = _controller.steeringWheelPivot.localRotation;
                }
                _controller.ResetKart();
                _initialPosition = _vehicle.transform.position;

                // Use a dedicated virtual keyboard. Queueing state to the headless
                // editor's physical keyboard does not reliably persist into the
                // next player update, while a temporary device exercises the same
                // Keyboard.current/W-key path as the Game view.
                _testKeyboard = InputSystem.AddDevice<Keyboard>();
                _createdTestKeyboard = true;

                // Exercise the same W-key path used in the Game view. Keeping this
                // as an Input System state event catches controller/input regressions
                // that direct PhysxVehicle.SetCommands calls would bypass.
                InputSystem.QueueStateEvent(_testKeyboard, new KeyboardState(Key.W));
                InputSystem.Update();
            }

            // A headless editor can promote its built-in keyboard back to current
            // between player loops. Keep the dedicated device current and W held.
            // Add A briefly to exercise front-wheel and steering-wheel animation.
            if (_testKeyboard != null)
            {
                _testKeyboard.MakeCurrent();
                double driveElapsed = now - _driveStartTime;
                bool exerciseSteering = driveElapsed >= 1.5 && driveElapsed < 2.5;
                KeyboardState state = exerciseSteering
                    ? new KeyboardState(Key.W, Key.A)
                    : new KeyboardState(Key.W);
                InputSystem.QueueStateEvent(_testKeyboard, state);
                InputSystem.Update();
                _wStateObserved |= _testKeyboard.wKey.isPressed;
                _aStateObserved |= _testKeyboard.aKey.isPressed;
            }

            _peakThrottle = Mathf.Max(_peakThrottle, _controller.throttle);
            _peakSteer = Mathf.Max(_peakSteer, Mathf.Abs(_controller.steer));
            if (_controller.steeringWheelPivot != null)
            {
                _peakSteeringWheelDegrees = Mathf.Max(
                    _peakSteeringWheelDegrees,
                    Quaternion.Angle(
                        _initialSteeringWheelRotation,
                        _controller.steeringWheelPivot.localRotation));
            }

            if (now - _driveStartTime < DriveSeconds)
            {
                return;
            }

            float distance = Vector3.Distance(_initialPosition, _vehicle.transform.position);
            float forwardDistance = Vector3.Dot(
                _vehicle.transform.position - _initialPosition,
                _initialForward);
            float wheelDegrees = _wheel != null && _wheel.wheelVisual != null
                ? Quaternion.Angle(_initialWheelRotation, _wheel.wheelVisual.rotation)
                : 0.0f;
            bool passed = _wStateObserved
                && _aStateObserved
                && distance > 0.15f
                && forwardDistance > 0.15f
                && wheelDegrees > 1.0f
                && _peakSteer > 0.25f
                && _peakSteeringWheelDegrees > 5.0f
                && !_physxErrorLogged;
            Finish(
                passed,
                $"finalized={_vehicle.IsFinalized}, W pressed={_wStateObserved}, " +
                $"observed throttle={_peakThrottle:F2}, distance={distance:F3} m, " +
                $"forward distance={forwardDistance:F3} m, " +
                $"wheel rotation delta={wheelDegrees:F2} deg, " +
                $"A pressed={_aStateObserved}, peak steer={_peakSteer:F2}, " +
                $"steering-wheel delta={_peakSteeringWheelDegrees:F2} deg, " +
                $"PhysX errors={_physxErrorLogged}.");
        }

        private static void OnLogMessage(string condition, string stackTrace, LogType type)
        {
            if (type == LogType.Error && condition.IndexOf("PhysX", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                _physxErrorLogged = true;
            }
        }

        private static void Finish(bool passed, string details)
        {
            if (_testKeyboard != null)
            {
                InputSystem.QueueStateEvent(_testKeyboard, new KeyboardState());
                InputSystem.Update();
                if (_createdTestKeyboard)
                {
                    InputSystem.RemoveDevice(_testKeyboard);
                }
                _testKeyboard = null;
            }

            Application.logMessageReceived -= OnLogMessage;
            EditorApplication.update -= ValidateUpdate;
            string message = "[KartTestPlayModeValidator] " + (passed ? "PASS: " : "FAIL: ") + details;
            if (passed) Debug.Log(message); else Debug.LogError(message);
            if (_exitEditorOnFinish)
            {
                EditorApplication.Exit(passed ? 0 : 2);
            }
            else
            {
                EditorApplication.ExitPlaymode();
            }
        }
    }
}

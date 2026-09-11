using UnityEngine;

namespace PACK.KartTest
{
    /// <summary>Simple damped chase camera used by the kart tuning scene.</summary>
    [DefaultExecutionOrder(100)]
    public sealed class KartFollowCamera : MonoBehaviour
    {
        public Transform target;
        public Vector3 localOffset = new Vector3(0.0f, 3.2f, -6.0f);
        public Vector3 localLookAtOffset = new Vector3(0.0f, 0.45f, 1.0f);
        [Min(0.01f)] public float positionSmoothTime = 0.18f;
        [Min(0.0f)] public float rotationSharpness = 10.0f;

        [Header("Position range")]
        [Tooltip("Below this distance to the ideal position the camera holds still, killing low-smooth-time jitter.")]
        [Min(0.0f)] public float minPositionError = 0.05f;
        [Tooltip("The camera is never allowed to lag further than this behind the ideal position, capping high-smooth-time drift.")]
        [Min(0.01f)] public float maxPositionLag = 2.0f;

        [Header("Track surface alignment")]
        [Tooltip("Probes the track under the kart so the camera up follows the surface instead of the kart when it tumbles.")]
        public LayerMask surfaceMask = ~0;
        [Min(0.0f)] public float surfaceProbeHeight = 2.0f;
        [Min(0.0f)] public float surfaceProbeDistance = 8.0f;

        [Header("Fixed-step target interpolation")]
        [Tooltip("Interpolates the last two PhysX poses so a render-rate camera does not follow 50 Hz steps.")]
        public bool interpolateFixedStepTarget = true;

        private Vector3 _velocity;
        private Vector3 _previousTargetPosition;
        private Vector3 _currentTargetPosition;
        private Quaternion _previousTargetRotation;
        private Quaternion _currentTargetRotation;
        private bool _hasTargetPose;
        private Vector3 _surfaceNormal = Vector3.up;
        private bool _topView;
        private Camera _camera;
        private float _baseFov;

        private void Start()
        {
            _camera = GetComponent<Camera>();
            if (_camera != null) _baseFov = _camera.fieldOfView;
            SnapToTarget();
        }

        // This script executes after PhysxVehicle (order 40), so each sample is
        // the completed native pose copied into the Unity transform this tick.
        private void FixedUpdate()
        {
            if (target == null)
            {
                _hasTargetPose = false;
                return;
            }

            if (!_hasTargetPose)
            {
                ResetTargetPoseSamples();
                return;
            }

            _previousTargetPosition = _currentTargetPosition;
            _previousTargetRotation = _currentTargetRotation;
            _currentTargetPosition = target.position;
            _currentTargetRotation = target.rotation;
        }

        private void LateUpdate()
        {
            if (target == null)
            {
                return;
            }

            if (!_hasTargetPose)
            {
                ResetTargetPoseSamples();
            }

            GetRenderTargetPose(out Vector3 targetPosition, out Quaternion targetRotation);
            Quaternion frame = ComputeChaseFrame(targetPosition, targetRotation);
            if (UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.cKey.wasPressedThisFrame)
                _topView = !_topView;
            var effects = target.GetComponent<KartEffects>();
            float boost = effects != null ? effects.BoostIntensity : 0;
            if (_camera != null) _camera.fieldOfView = _baseFov + 12 * boost;

            Vector3 offset = _topView ? new Vector3(0, 24, -.01f) : localOffset + new Vector3(0, .3f, -1.2f) * boost;
            Vector3 desiredPosition = targetPosition + frame * offset;
            transform.position = ResolveFollowPosition(desiredPosition);

            Vector3 lookPoint = targetPosition + frame * localLookAtOffset;
            Vector3 lookDirection = lookPoint - transform.position;
            if (lookDirection.sqrMagnitude > 1e-6f)
            {
                Quaternion desiredRotation = Quaternion.LookRotation(lookDirection.normalized, _surfaceNormal);
                float blend = 1.0f - Mathf.Exp(-rotationSharpness * Time.unscaledDeltaTime);
                transform.rotation = Quaternion.Slerp(transform.rotation, desiredRotation, blend);
            }
        }

        public void SnapToTarget()
        {
            if (target == null)
            {
                return;
            }

            ResetTargetPoseSamples();
            Quaternion frame = ComputeChaseFrame(_currentTargetPosition, _currentTargetRotation);
            transform.position = _currentTargetPosition + frame * localOffset;

            Vector3 lookPoint = _currentTargetPosition + frame * localLookAtOffset;
            Vector3 lookDirection = lookPoint - transform.position;
            if (lookDirection.sqrMagnitude > 1e-6f)
            {
                transform.rotation = Quaternion.LookRotation(lookDirection.normalized, _surfaceNormal);
            }

            _velocity = Vector3.zero;
        }

        // Holds the camera still inside the jitter dead zone, damps toward the
        // ideal position otherwise, then hard-caps how far it is allowed to lag.
        private Vector3 ResolveFollowPosition(Vector3 desiredPosition)
        {
            Vector3 toDesired = desiredPosition - transform.position;
            if (toDesired.magnitude <= minPositionError)
            {
                _velocity = Vector3.zero;
                return transform.position;
            }

            Vector3 smoothed = Vector3.SmoothDamp(
                transform.position,
                desiredPosition,
                ref _velocity,
                positionSmoothTime,
                Mathf.Infinity,
                Time.unscaledDeltaTime);

            Vector3 lag = desiredPosition - smoothed;
            if (lag.magnitude > maxPositionLag)
            {
                smoothed = desiredPosition - lag.normalized * maxPositionLag;
                // The position was clamped, so drop the stale damping velocity to
                // avoid an overshoot when the camera re-enters the allowed band.
                _velocity = Vector3.zero;
            }

            return smoothed;
        }

        // Builds an orientation from the kart heading and the track surface normal
        // so a tumbling kart does not roll or pitch the camera with it.
        private Quaternion ComputeChaseFrame(Vector3 targetPosition, Quaternion targetRotation)
        {
            _surfaceNormal = ProbeSurfaceNormal(targetPosition);

            Vector3 flatForward = Vector3.ProjectOnPlane(targetRotation * Vector3.forward, _surfaceNormal);
            var effects = target != null ? target.GetComponent<KartEffects>() : null;
            if (effects != null && effects.Body.ForwardSpeed > 3)
            {
                Vector3 travel = Vector3.ProjectOnPlane(effects.Body.Velocity, _surfaceNormal).normalized;
                flatForward = Vector3.Slerp(flatForward, travel, Mathf.Clamp01(Mathf.Abs(effects.Body.Slip) / 60) * .6f);
            }
            if (flatForward.sqrMagnitude < 1e-6f)
            {
                // Kart nose points along the surface normal (e.g. stood on end);
                // fall back to the kart up axis, then the current camera heading.
                flatForward = Vector3.ProjectOnPlane(targetRotation * Vector3.up, _surfaceNormal);
                if (flatForward.sqrMagnitude < 1e-6f)
                {
                    flatForward = Vector3.ProjectOnPlane(transform.forward, _surfaceNormal);
                    if (flatForward.sqrMagnitude < 1e-6f)
                    {
                        return Quaternion.LookRotation(Vector3.forward, _surfaceNormal);
                    }
                }
            }

            return Quaternion.LookRotation(flatForward.normalized, _surfaceNormal);
        }

        // Casts straight down through the kart to read the track normal. On a miss
        // (airborne) the last valid normal is retained so the camera stays steady.
        private Vector3 ProbeSurfaceNormal(Vector3 targetPosition)
        {
            Vector3 origin = targetPosition + Vector3.up * surfaceProbeHeight;
            float distance = surfaceProbeHeight + surfaceProbeDistance;
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, distance, surfaceMask, QueryTriggerInteraction.Ignore))
            {
                return hit.normal;
            }

            return _surfaceNormal;
        }

        private void ResetTargetPoseSamples()
        {
            if (target == null)
            {
                _hasTargetPose = false;
                return;
            }

            _previousTargetPosition = target.position;
            _currentTargetPosition = target.position;
            _previousTargetRotation = target.rotation;
            _currentTargetRotation = target.rotation;
            _hasTargetPose = true;
            _velocity = Vector3.zero;
        }

        private void GetRenderTargetPose(out Vector3 position, out Quaternion rotation)
        {
            if (!interpolateFixedStepTarget || Time.fixedDeltaTime <= 1e-6f)
            {
                position = _currentTargetPosition;
                rotation = _currentTargetRotation;
                return;
            }

            // Standard one-fixed-step-delayed interpolation. Time.fixedTime is
            // the latest completed physics time; render time advances between it
            // and the next tick, yielding a continuous alpha in [0, 1].
            float alpha = Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime);
            position = Vector3.Lerp(_previousTargetPosition, _currentTargetPosition, alpha);
            rotation = Quaternion.Slerp(_previousTargetRotation, _currentTargetRotation, alpha);
        }
    }
}

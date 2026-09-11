using System;
using System.Linq;
using PhysX5ForUnity;
using UnityEngine;

namespace PACK.KartTest
{
    /// <summary>
    /// Starts each PhysX step while filtering PxErrorCode::eDEBUG_INFO messages.
    /// Warnings and real native errors remain visible in the Unity console.
    /// </summary>
    [DefaultExecutionOrder(-20)]
    public sealed class KartPhysxSimulationDriver : MonoBehaviour
    {
        private const string DebugInfoPrefix = "PhysX Error [1]";
        private KartTestController[] _controllers;
        private void Start()
        {
            Time.fixedDeltaTime = 1f / KartStats.TickRate;
            Time.maximumDeltaTime = 12f / KartStats.TickRate;
            _controllers = FindObjectsByType<KartTestController>();
        }

        private void FixedUpdate()
        {
            if (!Application.isPlaying)
            {
                return;
            }

            string messages = Physx.GetPhysxErrorString();
            if (!string.IsNullOrWhiteSpace(messages))
            {
                string actionable = string.Join(
                    Environment.NewLine,
                    messages.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                        .Where(line => line.IndexOf(DebugInfoPrefix, StringComparison.OrdinalIgnoreCase) < 0));
                if (!string.IsNullOrWhiteSpace(actionable))
                {
                    Debug.LogError("PhysX Errors: " + actionable);
                }
            }

            Physx.StepPhysicsFetchResults();
            foreach (var controller in _controllers)
                if (controller != null && controller.isActiveAndEnabled) controller.BeforePhysicsStep(Time.fixedDeltaTime);
            Physx.StepPhysicsStart(Time.fixedDeltaTime);
            Physx.StepPhysicsFetchResults();
            foreach (var controller in _controllers)
                if (controller != null && controller.isActiveAndEnabled) controller.AfterPhysicsStep();
        }
    }
}

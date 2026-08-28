using PhysX5ForUnity;
using UnityEngine;

namespace PACK.KartTest
{
    /// <summary>
    /// Keeps the vehicle's simulating wheels from colliding with the drivable surface, then restores
    /// PhysX's process-global collision group table when the scene tears down.
    /// </summary>
    /// <remarks>
    /// The suspension raycast and tire model already resolve a wheel against the road, so a wheel
    /// that is also a simulation shape must not <i>also</i> collide with it: otherwise the road is
    /// resolved twice, the car rides high and contact friction fights the handling model. The
    /// drivable surface is authored into <see cref="roadGroup"/> and each simulating wheel into its
    /// own <see cref="PhysxVehicleWheelAttachment.collisionGroup"/>; this component disables those
    /// pairs before the first step. It runs ahead of <see cref="KartPhysxSimulationDriver"/>.
    /// <para>
    /// The group table lives in PhysXExtensions, not in the scene, so it survives leaving Play mode.
    /// Resetting on teardown stops this scene's filtering from leaking into whatever runs next.
    /// </para>
    /// </remarks>
    [DefaultExecutionOrder(-30)]
    public sealed class KartWheelRoadFilter : MonoBehaviour
    {
        [Tooltip("Collision group the drivable surface (ground) shapes are authored into. Simulating " +
                 "wheels are disabled against this group so the road is not resolved twice.")]
        public int roadGroup = 1;

        private bool _applied;

        private void OnEnable()
        {
            if (!PhysxCollisionGroups.IsValidGroup(roadGroup))
            {
                Debug.LogError(
                    $"KartWheelRoadFilter: road group {roadGroup} is out of range; valid groups are " +
                    $"0..{PhysxCollisionGroups.MaxGroups - 1}. Not filtering.", this);
                return;
            }

            PhysxVehicleWheelAttachment[] wheels = FindObjectsByType<PhysxVehicleWheelAttachment>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (PhysxVehicleWheelAttachment wheel in wheels)
            {
                if (wheel.isSimulationShape && PhysxCollisionGroups.IsValidGroup(wheel.collisionGroup))
                {
                    PhysxCollisionGroups.SetPairCollides(wheel.collisionGroup, roadGroup, false);
                    _applied = true;
                }
            }
        }

        private void OnDisable()
        {
            if (!_applied)
            {
                return;
            }
            PhysxCollisionGroups.ResetToDefault();
            _applied = false;
        }
    }
}

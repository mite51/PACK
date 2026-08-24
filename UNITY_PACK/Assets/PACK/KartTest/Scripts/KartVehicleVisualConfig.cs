using UnityEngine;

namespace PACK.KartTest
{
    public enum KartVehicleForwardAxis
    {
        Automatic,
        PositiveZ,
        NegativeZ,
        PositiveX,
        NegativeX
    }

    /// <summary>
    /// Selects the artwork used by the generated PhysX vehicle. Physics tuning
    /// remains in the separate Kart_* assets, so changing cars does not replace
    /// engine, tire, suspension, gearbox, or clutch settings.
    /// </summary>
    [CreateAssetMenu(fileName = "Kart_VehicleVisual", menuName = "PACK/Kart Test/Vehicle Visual")]
    public sealed class KartVehicleVisualConfig : ScriptableObject
    {
        [Header("Vehicle prefab")]
        public GameObject vehiclePrefab;
        public KartVehicleForwardAxis forwardAxis = KartVehicleForwardAxis.PositiveZ;
        [Min(0.01f)] public float uniformScale = 1.0f;

        [Header("Optional name overrides")]
        [Tooltip("Leave blank to detect names such as Car_01_Wheel_FL automatically.")]
        public string frontLeftWheelName;
        public string frontRightWheelName;
        public string rearLeftWheelName;
        public string rearRightWheelName;
        [Tooltip("Leave blank to find an object containing 'SteeringWheel'.")]
        public string steeringWheelName;

        [Header("Steering wheel")]
        [Tooltip("Local mesh axis to rotate around. Zero uses the thinnest mesh axis or an axis locator.")]
        public Vector3 steeringWheelAxisLocal = Vector3.zero;
        [Tooltip("Creates a small low-poly steering wheel when the selected car has no separate wheel mesh.")]
        public bool generateSteeringWheelIfMissing = true;
        public Vector3 generatedSteeringWheelOffset = Vector3.zero;
        [Min(0.1f)] public float generatedSteeringWheelScale = 1.0f;

        public string GetWheelNameOverride(int roleIndex)
        {
            switch (roleIndex)
            {
                case 0: return frontLeftWheelName;
                case 1: return frontRightWheelName;
                case 2: return rearLeftWheelName;
                case 3: return rearRightWheelName;
                default: return string.Empty;
            }
        }

        public bool TryGetForwardVector(out Vector3 forward)
        {
            switch (forwardAxis)
            {
                case KartVehicleForwardAxis.PositiveZ:
                    forward = Vector3.forward;
                    return true;
                case KartVehicleForwardAxis.NegativeZ:
                    forward = Vector3.back;
                    return true;
                case KartVehicleForwardAxis.PositiveX:
                    forward = Vector3.right;
                    return true;
                case KartVehicleForwardAxis.NegativeX:
                    forward = Vector3.left;
                    return true;
                default:
                    forward = Vector3.zero;
                    return false;
            }
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;
using PhysX5ForUnity;

namespace PACK.Benchmarks
{
    /// <summary>
    /// Builds the current representative four-wheel native vehicle without authored assets.
    /// Keep this builder aligned with the production vehicle as that model gains fidelity.
    /// </summary>
    internal static class PackBenchmarkVehicleBuilder
    {
        private static readonly Dictionary<Color32, Material> VisualMaterials =
            new Dictionary<Color32, Material>();

        public static PhysxVehicle Build(
            PhysxScene scene,
            Transform parent,
            int racerIndex,
            Vector3 spawnPosition,
            Quaternion spawnRotation,
            bool showMeshes)
        {
            Vector3 chassisHalfExtents = new Vector3(0.9f, 0.4f, 2.2f);
            const float wheelRadius = 0.35f;
            const float wheelHalfWidth = 0.15f;
            const float trackHalfWidth = 0.85f;
            const float wheelBaseHalf = 1.4f;
            const float wheelVerticalOffset = -0.35f;

            PhysxVehicleWheel wheelAsset = ScriptableObject.CreateInstance<PhysxVehicleWheel>();
            wheelAsset.radius = wheelRadius;
            wheelAsset.halfWidth = wheelHalfWidth;
            wheelAsset.mass = 20.0f;

            PhysxVehicleTire tireAsset = ScriptableObject.CreateInstance<PhysxVehicleTire>();
            PhysxVehicleSuspension suspensionAsset = ScriptableObject.CreateInstance<PhysxVehicleSuspension>();
            suspensionAsset.travelDistance = 0.25f;

            GameObject vehicleObject = new GameObject(string.Format("Racer {0:000}", racerIndex + 1));
            vehicleObject.SetActive(false);
            vehicleObject.transform.SetParent(parent, false);
            vehicleObject.transform.SetPositionAndRotation(spawnPosition, spawnRotation);

            if (showMeshes)
            {
                Color bodyColor = new Color(0.82f, 0.035f, 0.035f);
                CreateVisualPart(
                    vehicleObject.transform, PrimitiveType.Cube, "Chassis",
                    new Vector3(0.0f, 0.0f, 0.0f), 2.0f * chassisHalfExtents, bodyColor);
                CreateVisualPart(
                    vehicleObject.transform, PrimitiveType.Cube, "Cockpit",
                    new Vector3(0.0f, 0.52f, 0.35f), new Vector3(1.25f, 0.48f, 1.45f),
                    Color.Lerp(bodyColor, Color.white, 0.22f));
                CreateVisualPart(
                    vehicleObject.transform, PrimitiveType.Sphere, "Driver",
                    new Vector3(0.0f, 0.92f, 0.35f), new Vector3(0.62f, 0.62f, 0.62f),
                    new Color(0.05f, 0.28f, 0.95f));
                CreateVisualPart(
                    vehicleObject.transform, PrimitiveType.Cube, "Front Marker",
                    new Vector3(0.0f, 0.05f, -2.19f), new Vector3(1.55f, 0.18f, 0.16f),
                    new Color(1.0f, 0.82f, 0.16f));
            }

            PhysxBoxGeometry chassisGeometry = vehicleObject.AddComponent<PhysxBoxGeometry>();
            chassisGeometry.Size = 2.0f * chassisHalfExtents;

            PhysxVehicle vehicle = vehicleObject.AddComponent<PhysxVehicle>();
            vehicle.Scene = scene;
            vehicle.externalSceneMembership = true;
            vehicle.driveType = PhysxVehicle.VehicleDriveType.Direct;
            vehicle.useDirectWheelControl = false;
            vehicle.mass = 1500.0f;
            vehicle.boxHalfExtents = chassisHalfExtents;
            vehicle.centerOfMass = Vector3.zero;

            CreateWheel(vehicleObject.transform, "Wheel FL", new Vector3(-trackHalfWidth, wheelVerticalOffset, -wheelBaseHalf),
                0, 0, true, false, wheelAsset, tireAsset, suspensionAsset, showMeshes);
            CreateWheel(vehicleObject.transform, "Wheel FR", new Vector3(trackHalfWidth, wheelVerticalOffset, -wheelBaseHalf),
                0, 1, true, false, wheelAsset, tireAsset, suspensionAsset, showMeshes);
            CreateWheel(vehicleObject.transform, "Wheel RL", new Vector3(-trackHalfWidth, wheelVerticalOffset, wheelBaseHalf),
                1, 0, false, true, wheelAsset, tireAsset, suspensionAsset, showMeshes);
            CreateWheel(vehicleObject.transform, "Wheel RR", new Vector3(trackHalfWidth, wheelVerticalOffset, wheelBaseHalf),
                1, 1, false, true, wheelAsset, tireAsset, suspensionAsset, showMeshes);

            vehicleObject.SetActive(true);

            if (vehicle.IsFinalized)
            {
                IntPtr chassis = Physx.GetVehicleActor(vehicle.VehiclePtr);
                PxTransformData pose = new PxTransformData(spawnPosition, spawnRotation);
                Physx.SetRigidActorPose(chassis, ref pose, false);
            }

            return vehicle;
        }

        private static void CreateWheel(
            Transform parent,
            string wheelName,
            Vector3 localPosition,
            int axle,
            int indexInAxle,
            bool steering,
            bool handbrake,
            PhysxVehicleWheel wheelAsset,
            PhysxVehicleTire tireAsset,
            PhysxVehicleSuspension suspensionAsset,
            bool showMesh)
        {
            GameObject wheelObject = new GameObject(wheelName);
            wheelObject.transform.SetParent(parent, false);
            wheelObject.transform.localPosition = localPosition;

            Transform visualTarget = null;
            if (showMesh)
            {
                GameObject pivot = new GameObject("Wheel Pivot");
                pivot.transform.SetParent(wheelObject.transform, false);
                visualTarget = pivot.transform;

                GameObject visual = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                visual.name = "Visual";
                UnityEngine.Object.Destroy(visual.GetComponent<Collider>());
                visual.transform.SetParent(pivot.transform, false);
                visual.transform.localRotation = Quaternion.Euler(0.0f, 0.0f, 90.0f);
                visual.transform.localScale = new Vector3(
                    wheelAsset.radius * 2.0f,
                    wheelAsset.halfWidth,
                    wheelAsset.radius * 2.0f);
                Renderer renderer = visual.GetComponent<Renderer>();
                if (renderer != null)
                {
                    renderer.sharedMaterial = GetVisualMaterial(Color.black);
                }
            }

            PhysxVehicleWheelAttachment attachment = wheelObject.AddComponent<PhysxVehicleWheelAttachment>();
            attachment.wheel = wheelAsset;
            attachment.tire = tireAsset;
            attachment.suspension = suspensionAsset;
            attachment.axle = axle;
            attachment.indexInAxle = indexInAxle;
            attachment.isDriven = true;
            attachment.isSteering = steering;
            attachment.isHandbrake = handbrake;
            attachment.wheelVisual = visualTarget;
        }

        private static GameObject CreateVisualPart(
            Transform parent,
            PrimitiveType primitiveType,
            string name,
            Vector3 localPosition,
            Vector3 localScale,
            Color color)
        {
            GameObject part = GameObject.CreatePrimitive(primitiveType);
            part.name = name;
            UnityEngine.Object.Destroy(part.GetComponent<Collider>());
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPosition;
            part.transform.localScale = localScale;
            Renderer renderer = part.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = GetVisualMaterial(color);
            }
            return part;
        }

        private static Material GetVisualMaterial(Color color)
        {
            Color32 key = color;
            if (VisualMaterials.TryGetValue(key, out Material material) && material != null)
            {
                return material;
            }

            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
            {
                shader = Shader.Find("Unlit/Color");
            }

            if (shader == null)
            {
                shader = Shader.Find("Standard");
            }

            if (shader == null)
            {
                throw new InvalidOperationException("No compatible shader was found for benchmark vehicle visuals.");
            }

            material = new Material(shader)
            {
                name = string.Format("PACK Benchmark {0:X2}{1:X2}{2:X2}", key.r, key.g, key.b),
                hideFlags = HideFlags.HideAndDontSave
            };

            if (material.HasProperty("_BaseColor"))
            {
                material.SetColor("_BaseColor", color);
            }

            if (material.HasProperty("_Color"))
            {
                material.SetColor("_Color", color);
            }

            VisualMaterials[key] = material;
            return material;
        }
    }
}

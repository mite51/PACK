using System;
using UnityEngine;
using PhysX5ForUnity;

namespace PACK.Benchmarks
{
    /// <summary>Minimal native-actor helpers for the vehicle rollback benchmark.</summary>
    internal static class PackBenchmarkActors
    {
        private static IntPtr s_material;
        private static bool s_initialised;

        public static void EnsureInitialised()
        {
            if (s_initialised)
            {
                return;
            }

            if (!Physx.GetPhysXInitStatus())
            {
                Physx.InitializePhysX();
            }

            s_material = Physx.CreatePxMaterial(2.0f, 2.0f, 0.0f);
            s_initialised = true;
        }

        public static IntPtr CreateStaticBox(Vector3 position, Vector3 halfExtents, int collisionGroup = 0)
        {
            EnsureInitialised();
            IntPtr geometry = Physx.CreateBoxGeometry(halfExtents.x, halfExtents.y, halfExtents.z);
            IntPtr shape = Physx.CreateShape(geometry, s_material, true);
            // Assign the shape's simulation group so simulating vehicle wheels can be filtered
            // off the drivable surface via PhysxCollisionGroups.
            Physx.SetShapeSimulationFilterData(shape, (uint)collisionGroup, 0u, 0u, 0u);
            PxTransformData pose = new PxTransformData(position, Quaternion.identity);
            return Physx.CreateStaticRigidActor(IntPtr.Zero, ref pose, shape);
        }

        public static GameObject CreateVisualBox(string name, Vector3 position, Vector3 size, Color color)
        {
            GameObject gameObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
            gameObject.name = name;
            Collider collider = gameObject.GetComponent<Collider>();
            if (collider != null)
            {
                UnityEngine.Object.Destroy(collider);
            }

            gameObject.transform.position = position;
            gameObject.transform.localScale = size;
            Renderer renderer = gameObject.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.material.color = color;
            }

            return gameObject;
        }

        public static Camera EnsureCameraAndLight(Vector3 lookAt, float distance, float height)
        {
            Camera camera = Camera.main;
            if (camera == null)
            {
                GameObject cameraObject = new GameObject("Benchmark Camera");
                cameraObject.tag = "MainCamera";
                camera = cameraObject.AddComponent<Camera>();
            }

            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.12f, 0.17f, 0.23f);
            camera.fieldOfView = 55.0f;
            camera.nearClipPlane = 0.2f;
            camera.farClipPlane = 2000.0f;
            camera.transform.position = lookAt + new Vector3(0.0f, height, distance);
            camera.transform.LookAt(lookAt + Vector3.up * 0.4f);

            if (UnityEngine.Object.FindAnyObjectByType<Light>() == null)
            {
                GameObject lightObject = new GameObject("Benchmark Light");
                Light light = lightObject.AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 1.1f;
                lightObject.transform.rotation = Quaternion.Euler(50.0f, -30.0f, 0.0f);
            }

            return camera;
        }
    }
}

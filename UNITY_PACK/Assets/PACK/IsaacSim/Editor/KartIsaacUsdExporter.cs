using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PhysX5ForUnity;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace PACK.IsaacSim.Editor
{
    /// <summary>
    /// Exports the Kart round-track test as a self-contained, metre-scale ASCII USD stage.
    /// The exporter intentionally writes USDA directly so it does not require Unity's USD
    /// package or a local Isaac Sim installation.
    /// </summary>
    public static class KartIsaacUsdExporter
    {
        private const string TrackScenePath = "Assets/PACK/KartTest/Scenes/KartRoundTrackTest.unity";
        private const string VehiclePrefabPath = "Assets/PACK/Prefabs/Kart_PhysX_Vehicle.prefab";
        private const string DefaultOutputPath = "Assets/PACK/IsaacSim/KartRoundTrack";
        private const string StageFileName = "KartRoundTrack.usda";
        private const string StabilityStageFileName = "KartRoundTrack2.usda";
        private const float Gravity = 9.81f;
        private const float StabilityTireFriction = 1.2f;
        private const float StabilityRearLateralStiffness = 8000.0f;

        [MenuItem("PACK/Isaac Sim/Export Kart Round Track USD")]
        public static void ExportFromMenu()
        {
            Export();
            AssetDatabase.Refresh();
        }

        public static void ExportFromCommandLine()
        {
            Export();
            AssetDatabase.Refresh();
        }

        private static void Export()
        {
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string outputRelative = GetCommandLineValue("-kartUsdOutput") ?? DefaultOutputPath;
            string outputDirectory = Path.IsPathRooted(outputRelative)
                ? outputRelative
                : Path.GetFullPath(Path.Combine(projectRoot, outputRelative));
            Directory.CreateDirectory(outputDirectory);
            Directory.CreateDirectory(Path.Combine(outputDirectory, "Textures"));

            var summary = new ExportSummary
            {
                exportedAtUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                unityVersion = Application.unityVersion,
                sourceScene = TrackScenePath,
                sourceVehiclePrefab = VehiclePrefabPath,
                stage = StageFileName,
                stabilityVariantStage = StabilityStageFileName,
                stabilityVariantTireFrictionDefault = StabilityTireFriction,
                stabilityVariantRearLateralStiffnessGraph = new[] { 1.0f, StabilityRearLateralStiffness },
                stabilityVariantQueryFiltering = "Suspension queries ignore chassis and physical wheel shapes; wheel shapes ignore the ground surface.",
                attachmentReferenceFrame = "Vehicle prim (referenceFrameIsCenterOfMass=false)",
                trackCollisionOrientation = "PhysX-queryable outward faces (rightHanded)",
                runtimeDriveSchema = "PhysxVehicleDriveStandardAPI"
            };
            var materials = new MaterialRegistry(outputDirectory);
            var usd = new UsdWriter();
            WriteHeader(usd);

            Scene scene = EditorSceneManager.OpenScene(TrackScenePath, OpenSceneMode.Single);
            Transform trackRoot = FindTransform(scene, "OvalTrack_Environment");
            if (trackRoot == null)
                throw new InvalidOperationException("Could not find OvalTrack_Environment in " + TrackScenePath);

            PhysxVehicle sceneVehicle = FindComponentInScene<PhysxVehicle>(scene);
            SpawnPose spawn = sceneVehicle != null
                ? new SpawnPose(sceneVehicle.transform.position, sceneVehicle.transform.rotation)
                : new SpawnPose(new Vector3(0.0f, 1.0851325f, 20.0f), Quaternion.Euler(0.0f, 90.0f, 0.0f));

            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(VehiclePrefabPath);
            try
            {
                PhysxVehicle vehicle = prefabRoot.GetComponent<PhysxVehicle>();
                if (vehicle == null)
                    throw new InvalidOperationException("The target prefab has no PhysxVehicle component.");

                usd.Line("def Xform \"World\"");
                usd.Open();
                WritePhysicsScene(usd);
                WriteVehicleSharedData(usd, vehicle);
                WriteTrack(usd, trackRoot, materials, summary);
                WriteVehicle(usd, prefabRoot.transform, vehicle, spawn, materials, summary);
                WriteVehicleCollisionGroups(usd, summary.groundCollisionPrimPath);
                materials.WriteUsd(usd);
                WriteLighting(usd);
                usd.Close();

                File.WriteAllText(Path.Combine(outputDirectory, StageFileName), usd.ToString(), new UTF8Encoding(false));
                WriteStabilityVariant(outputDirectory);
                File.WriteAllText(
                    Path.Combine(outputDirectory, "export_manifest.json"),
                    JsonUtility.ToJson(summary, true) + Environment.NewLine,
                    new UTF8Encoding(false));
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }

            Debug.Log(
                $"Exported Isaac Sim kart stages to '{Path.Combine(outputDirectory, StageFileName)}' and " +
                $"'{Path.Combine(outputDirectory, StabilityStageFileName)}' " +
                $"({summary.trackMeshPrims} track mesh prims, {summary.vehicleMeshPrims} vehicle mesh prims, " +
                $"{summary.wheels.Length} wheels)."
            );
        }

        private static void WriteStabilityVariant(string outputDirectory)
        {
            var usd = new UsdWriter();
            usd.Raw("#usda 1.0\n");
            usd.Line("(");
            usd.Indent();
            usd.Line("defaultPrim = \"World\"");
            usd.Line("metersPerUnit = 1");
            usd.Line("upAxis = \"Y\"");
            usd.Line("subLayers = [@" + StageFileName + "@]");
            usd.Unindent();
            usd.Line(")");
            usd.Line();

            usd.Line("over \"World\"");
            usd.Open();
            usd.Line("over \"VehicleData\"");
            usd.Open();
            usd.Line("over \"TireFrictionTable\"");
            usd.Open();
            usd.Line("float defaultFrictionValue = " + F(StabilityTireFriction));
            usd.Line("float[] frictionValues = [" + F(StabilityTireFriction) + "]");
            usd.Close();
            usd.Close();
            usd.Line();

            usd.Line("over \"KartVehicle\"");
            usd.Open();
            usd.Line("custom string pack:tuningProfile = \"Correct wheel frames and slide recovery\"");
            usd.Line("custom string pack:tuningNote = \"Separates each nominal wheel-center pose from its maximum-compression suspension frame, uses the measured 0.475 m radius and baseline inertia/context, and adds a modest grip-limit increase, mild rear cornering stiffness, and self-query filtering.\"");
            WriteStabilityWheelOverride(usd, "Wheel0_FrontLeft", false);
            WriteStabilityWheelOverride(usd, "Wheel1_FrontRight", false);
            WriteStabilityWheelOverride(usd, "Wheel2_RearLeft", true);
            WriteStabilityWheelOverride(usd, "Wheel3_RearRight", true);
            usd.Close();
            usd.Close();

            File.WriteAllText(
                Path.Combine(outputDirectory, StabilityStageFileName),
                usd.ToString(),
                new UTF8Encoding(false));
        }

        private static void WriteStabilityWheelOverride(UsdWriter usd, string wheelName, bool overrideRearStiffness)
        {
            usd.Line();
            usd.Line("over \"" + wheelName + "\"");
            usd.Open();
            if (overrideRearStiffness)
                usd.Line("float2 physxVehicleTire:lateralStiffnessGraph = (1, " + F(StabilityRearLateralStiffness) + ")");
            usd.Line("prepend rel physxVehicleWheelAttachment:collisionGroup = </World/VehicleGroundQueryGroup>");
            usd.Close();
        }

        private static string GetCommandLineValue(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; ++i)
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            return null;
        }

        private static void WriteHeader(UsdWriter usd)
        {
            usd.Raw("#usda 1.0\n");
            usd.Line("(");
            usd.Indent();
            usd.Line("defaultPrim = \"World\"");
            usd.Line("metersPerUnit = 1");
            usd.Line("upAxis = \"Y\"");
            usd.Unindent();
            usd.Line(")");
            usd.Line();
        }

        private static void WritePhysicsScene(UsdWriter usd)
        {
            usd.Line("def PhysicsScene \"PhysicsScene\" (");
            usd.Indent();
            usd.Line("prepend apiSchemas = [\"PhysxSceneAPI\", \"PhysxVehicleContextAPI\"]");
            usd.Unindent();
            usd.Line(")");
            usd.Open();
            usd.Line("vector3f physics:gravityDirection = (0, -1, 0)");
            usd.Line("float physics:gravityMagnitude = 9.81");
            usd.Line("token physxVehicleContext:verticalAxis = \"posY\"");
            usd.Line("token physxVehicleContext:longitudinalAxis = \"posZ\"");
            usd.Line("token physxVehicleContext:updateMode = \"velocityChange\"");
            usd.Close();
            usd.Line();
        }

        private static void WriteVehicleSharedData(UsdWriter usd, PhysxVehicle vehicle)
        {
            float friction = vehicle.tireFrictionTable != null
                ? vehicle.tireFrictionTable.defaultFriction
                : 1.0f;

            usd.Line("def Scope \"VehicleData\"");
            usd.Open();
            usd.Line("def PhysxVehicleTireFrictionTable \"TireFrictionTable\"");
            usd.Open();
            usd.Line("float defaultFrictionValue = " + F(friction));
            usd.Line("float[] frictionValues = [" + F(friction) + "]");
            usd.Line("rel groundMaterials = </World/Looks/RoadPhysicsMaterial>");
            usd.Close();
            usd.Close();
            usd.Line();
        }

        private static void WriteTrack(
            UsdWriter usd,
            Transform trackRoot,
            MaterialRegistry materials,
            ExportSummary summary)
        {
            usd.Line("def Xform \"OvalTrack_Environment\"");
            usd.Open();
            Renderer[] renderers = trackRoot.GetComponentsInChildren<Renderer>(true)
                .Where(r => r.enabled && r.gameObject.activeInHierarchy)
                .OrderBy(r => HierarchyPath(r.transform), StringComparer.Ordinal)
                .ToArray();

            int meshIndex = 0;
            foreach (Renderer renderer in renderers)
            {
                MeshSnapshot mesh = ReadRendererMesh(renderer);
                if (mesh == null) continue;

                bool collision = renderer.GetComponent<PhysxStaticRigidActor>() != null;
                Matrix4x4 transform = renderer.localToWorldMatrix;
                Material[] rendererMaterials = renderer.sharedMaterials;
                for (int submesh = 0; submesh < mesh.submeshIndices.Length; ++submesh)
                {
                    int[] indices = mesh.submeshIndices[submesh];
                    if (indices == null || indices.Length < 3) continue;
                    Material material = rendererMaterials.Length > 0
                        ? rendererMaterials[Mathf.Min(submesh, rendererMaterials.Length - 1)]
                        : null;
                    string materialPath = materials.Register(material);
                    string name = $"{UsdName(renderer.name)}_{meshIndex++:D3}_s{submesh}";
                    if (collision && renderer.name == "Track_Ground_PhysicsMesh")
                        summary.groundCollisionPrimPath = "/World/OvalTrack_Environment/" + name;
                    WriteMesh(usd, name, mesh, indices, transform, materialPath, collision);
                    summary.trackMeshPrims++;
                    if (collision) summary.trackCollisionMeshPrims++;
                }
            }
            usd.Close();
            usd.Line();
        }

        private static void WriteVehicleCollisionGroups(UsdWriter usd, string groundCollisionPrimPath)
        {
            if (string.IsNullOrEmpty(groundCollisionPrimPath))
                throw new InvalidOperationException("Could not identify the exported track ground collision prim.");

            usd.Line("def PhysicsCollisionGroup \"VehicleChassisCollisionGroup\"");
            usd.Open();
            usd.Line("prepend rel collection:colliders:includes = </World/KartVehicle/ChassisCollision>");
            usd.Line("prepend rel physics:filteredGroups = </World/VehicleGroundQueryGroup>");
            usd.Close();
            usd.Line();

            usd.Line("def PhysicsCollisionGroup \"VehicleWheelCollisionGroup\"");
            usd.Open();
            usd.Line("prepend rel collection:colliders:includes = [");
            usd.Indent();
            usd.Line("</World/KartVehicle/Wheel0_FrontLeft/Collision>,");
            usd.Line("</World/KartVehicle/Wheel1_FrontRight/Collision>,");
            usd.Line("</World/KartVehicle/Wheel2_RearLeft/Collision>,");
            usd.Line("</World/KartVehicle/Wheel3_RearRight/Collision>");
            usd.Unindent();
            usd.Line("]");
            usd.Line("prepend rel physics:filteredGroups = [</World/VehicleGroundQueryGroup>, </World/GroundSurfaceCollisionGroup>]");
            usd.Close();
            usd.Line();

            usd.Line("def PhysicsCollisionGroup \"VehicleGroundQueryGroup\"");
            usd.Open();
            usd.Line("prepend rel physics:filteredGroups = [</World/VehicleChassisCollisionGroup>, </World/VehicleWheelCollisionGroup>]");
            usd.Close();
            usd.Line();

            usd.Line("def PhysicsCollisionGroup \"GroundSurfaceCollisionGroup\"");
            usd.Open();
            usd.Line("prepend rel collection:colliders:includes = <" + groundCollisionPrimPath + ">");
            usd.Line("prepend rel physics:filteredGroups = [</World/GroundSurfaceCollisionGroup>, </World/VehicleWheelCollisionGroup>]");
            usd.Close();
            usd.Line();
        }

        private static void WriteVehicle(
            UsdWriter usd,
            Transform prefabRoot,
            PhysxVehicle vehicle,
            SpawnPose spawn,
            MaterialRegistry materials,
            ExportSummary summary)
        {
            vehicle.CollectWheels();
            IReadOnlyList<PhysxVehicleWheelAttachment> wheels = vehicle.Wheels;
            if (wheels.Count != 4)
                throw new InvalidOperationException($"Expected four kart wheels, found {wheels.Count}.");

            Vector3 moi = vehicle.momentOfInertia;
            if (moi.x <= 0.0f || moi.y <= 0.0f || moi.z <= 0.0f)
            {
                Vector3 dimensions = vehicle.boxHalfExtents * 2.0f;
                float k = vehicle.mass / 12.0f;
                moi = new Vector3(
                    k * (dimensions.y * dimensions.y + dimensions.z * dimensions.z),
                    k * (dimensions.x * dimensions.x + dimensions.z * dimensions.z),
                    k * (dimensions.x * dimensions.x + dimensions.y * dimensions.y));
            }

            float wheelBase = EstimateWheelBase(prefabRoot, wheels);
            float trackWidth = EstimateTrackWidth(prefabRoot, wheels.Where(w => w.isSteering));
            int[] steeringWheelIds = wheels.Select((w, i) => new { w, i })
                .Where(x => x.w.isSteering).OrderBy(x => LocalPosition(prefabRoot, x.w.transform).x)
                .Select(x => x.i).ToArray();
            int[] drivenWheelIds = wheels.Select((w, i) => new { w, i })
                .Where(x => x.w.isDriven).Select(x => x.i).ToArray();
            int[] handbrakeWheelIds = wheels.Select((w, i) => new { w, i })
                .Where(x => x.w.isHandbrake).Select(x => x.i).ToArray();

            usd.Line("def Xform \"KartVehicle\" (");
            usd.Indent();
            usd.Line("prepend apiSchemas = [\"PhysicsRigidBodyAPI\", \"PhysicsMassAPI\", \"PhysxRigidBodyAPI\", \"PhysxVehicleAPI\", \"PhysxVehicleBrakesAPI:brakes0\", \"PhysxVehicleBrakesAPI:brakes1\", \"PhysxVehicleSteeringAPI\", \"PhysxVehicleMultiWheelDifferentialAPI\", \"PhysxVehicleDriveStandardAPI\", \"PhysxVehicleEngineAPI\", \"PhysxVehicleGearsAPI\", \"PhysxVehicleAutoGearBoxAPI\", \"PhysxVehicleClutchAPI\", \"PhysxVehicleControllerAPI\"]");
            usd.Line("customData = {");
            usd.Indent();
            usd.Line("dictionary physxVehicle = {");
            usd.Indent();
            usd.Line("bool referenceFrameIsCenterOfMass = 0");
            usd.Unindent();
            usd.Line("}");
            usd.Unindent();
            usd.Line("}");
            usd.Unindent();
            usd.Line(")");
            usd.Open();
            usd.Line("double3 xformOp:translate = " + V3d(spawn.position));
            usd.Line("quatf xformOp:orient = " + Q(spawn.rotation));
            usd.Line("uniform token[] xformOpOrder = [\"xformOp:translate\", \"xformOp:orient\"]");
            usd.Line("bool physics:rigidBodyEnabled = 1");
            usd.Line("float physics:mass = " + F(vehicle.mass));
            usd.Line("point3f physics:centerOfMass = " + V3(vehicle.centerOfMass));
            usd.Line("float3 physics:diagonalInertia = " + V3(moi));
            usd.Line("bool physxRigidBody:disableGravity = 1");
            usd.Line("bool physxVehicle:vehicleEnabled = 1");
            usd.Line("uniform token physxVehicle:suspensionLineQueryType = \"raycast\"");
            usd.Line("float physxVehicle:subStepThresholdLongitudinalSpeed = 5");
            usd.Line("int physxVehicle:lowForwardSpeedSubStepCount = 3");
            usd.Line("int physxVehicle:highForwardSpeedSubStepCount = 3");
            usd.Line("float physxVehicle:minActiveLongitudinalSlipDenominator = 0.1");
            usd.Line("float physxVehicle:minLateralSlipDenominator = 1");
            usd.Line("float physxVehicle:minPassiveLongitudinalSlipDenominator = 4");
            WriteStandardDrive(usd, vehicle);
            usd.Line("int[] physxVehicleMultiWheelDifferential:wheels = " + IntArray(drivenWheelIds));
            usd.Line("float[] physxVehicleMultiWheelDifferential:torqueRatios = " + EqualRatios(drivenWheelIds.Length));
            usd.Line("float[] physxVehicleMultiWheelDifferential:averageWheelSpeedRatios = " + EqualRatios(drivenWheelIds.Length));
            usd.Line("int[] physxVehicleSteering:wheels = " + IntArray(steeringWheelIds));
            usd.Line("float physxVehicleSteering:maxSteerAngle = " + F(vehicle.maxSteerAngle * Mathf.Deg2Rad));
            usd.Line("int[] physxVehicleBrakes:brakes0:wheels = [0, 1, 2, 3]");
            usd.Line("float physxVehicleBrakes:brakes0:maxBrakeTorque = " + F(vehicle.maxBrakeTorque));
            usd.Line("int[] physxVehicleBrakes:brakes1:wheels = " + IntArray(handbrakeWheelIds));
            usd.Line("float physxVehicleBrakes:brakes1:maxBrakeTorque = " + F(vehicle.maxHandbrakeTorque));
            usd.Line("float physxVehicleController:accelerator = 0");
            usd.Line("float physxVehicleController:brake0 = 0");
            usd.Line("float physxVehicleController:brake1 = 0");
            usd.Line("float physxVehicleController:steer = 0");
            usd.Line("int physxVehicleController:targetGear = 255");
            usd.Line("custom asset unity:sourcePrefab = @" + VehiclePrefabPath + "@");
            usd.Line();

            WriteChassisCollision(usd, vehicle);
            WriteVehicleRenderMeshes(usd, prefabRoot, null, materials, summary);

            var wheelManifests = new List<WheelManifest>();
            for (int i = 0; i < wheels.Count; ++i)
            {
                PhysxVehicleWheelAttachment attachment = wheels[i];
                Vector3 localPosition = LocalPosition(prefabRoot, attachment.transform);
                Quaternion localRotation = Quaternion.Inverse(prefabRoot.rotation) * attachment.transform.rotation;
                string side = localPosition.x < 0.0f ? "Left" : "Right";
                string axle = attachment.axle == 0 ? "Front" : "Rear";
                string wheelName = $"Wheel{i}_{axle}{side}";
                WriteWheel(usd, wheelName, i, prefabRoot, attachment, localPosition, localRotation, materials, summary);
                wheelManifests.Add(CreateWheelManifest(wheelName, i, attachment, localPosition));
            }
            WriteUnityVehicleData(usd, prefabRoot, vehicle, wheelBase, trackWidth);
            usd.Close();
            usd.Line();

            summary.spawnPosition = new[] { spawn.position.x, spawn.position.y, spawn.position.z };
            summary.spawnRotationQuaternion = new[] { spawn.rotation.x, spawn.rotation.y, spawn.rotation.z, spawn.rotation.w };
            summary.chassisMassKg = vehicle.mass;
            summary.chassisCenterOfMass = new[] { vehicle.centerOfMass.x, vehicle.centerOfMass.y, vehicle.centerOfMass.z };
            summary.chassisHalfExtents = new[] { vehicle.boxHalfExtents.x, vehicle.boxHalfExtents.y, vehicle.boxHalfExtents.z };
            summary.chassisMomentOfInertia = new[] { moi.x, moi.y, moi.z };
            summary.wheelBaseM = wheelBase;
            summary.trackWidthM = trackWidth;
            summary.standardDriveEnginePeakTorqueNm = vehicle.engine != null
                ? vehicle.engine.ToDesc().peakTorque
                : 0.0f;
            summary.maxBrakeTorqueNm = vehicle.maxBrakeTorque;
            summary.maxHandbrakeTorqueNm = vehicle.maxHandbrakeTorque;
            summary.maxSteerAngleDeg = vehicle.maxSteerAngle;
            summary.tireFrictionDefault = vehicle.tireFrictionTable != null ? vehicle.tireFrictionTable.defaultFriction : 1.0f;
            summary.vehicleLowSpeedSubsteps = 3;
            summary.vehicleHighSpeedSubsteps = 3;
            summary.wheelCollisionPrims = wheels.Count;
            summary.wheels = wheelManifests.ToArray();
        }

        private static void WriteChassisCollision(UsdWriter usd, PhysxVehicle vehicle)
        {
            Quaternion shapeRotation = Quaternion.Euler(vehicle.chassisShapeRotation);
            usd.Line("def Cube \"ChassisCollision\" (");
            usd.Indent();
            usd.Line("prepend apiSchemas = [\"PhysicsCollisionAPI\", \"PhysxCollisionAPI\"]");
            usd.Unindent();
            usd.Line(")");
            usd.Open();
            usd.Line("double size = 2");
            usd.Line("double3 xformOp:translate = " + V3d(vehicle.chassisShapeOffset));
            usd.Line("quatf xformOp:orient = " + Q(shapeRotation));
            usd.Line("float3 xformOp:scale = " + V3(vehicle.boxHalfExtents));
            usd.Line("uniform token[] xformOpOrder = [\"xformOp:translate\", \"xformOp:orient\", \"xformOp:scale\"]");
            usd.Line("bool physics:collisionEnabled = 1");
            usd.Line("rel material:binding:physics = </World/Looks/ChassisPhysicsMaterial>");
            usd.Line("token purpose = \"guide\"");
            usd.Close();
            usd.Line();
        }

        private static void WriteVehicleRenderMeshes(
            UsdWriter usd,
            Transform prefabRoot,
            PhysxVehicleWheelAttachment wheelFilter,
            MaterialRegistry materials,
            ExportSummary summary)
        {
            string scopeName = wheelFilter == null ? "Render" : "Render";
            usd.Line("def Scope \"" + scopeName + "\"");
            usd.Open();
            Renderer[] renderers = prefabRoot.GetComponentsInChildren<Renderer>(true)
                .Where(r => r.enabled && r.gameObject.activeInHierarchy)
                .OrderBy(r => HierarchyPath(r.transform), StringComparer.Ordinal)
                .ToArray();
            int meshIndex = 0;
            foreach (Renderer renderer in renderers)
            {
                PhysxVehicleWheelAttachment owner = FindWheelAncestor(renderer.transform, prefabRoot);
                if (owner != wheelFilter) continue;

                MeshSnapshot mesh = ReadRendererMesh(renderer);
                if (mesh == null) continue;
                Matrix4x4 basis = (wheelFilter == null ? prefabRoot : wheelFilter.transform).worldToLocalMatrix;
                Matrix4x4 transform = basis * renderer.localToWorldMatrix;
                Material[] rendererMaterials = renderer.sharedMaterials;
                for (int submesh = 0; submesh < mesh.submeshIndices.Length; ++submesh)
                {
                    int[] indices = mesh.submeshIndices[submesh];
                    if (indices == null || indices.Length < 3) continue;
                    Material material = rendererMaterials.Length > 0
                        ? rendererMaterials[Mathf.Min(submesh, rendererMaterials.Length - 1)]
                        : null;
                    string materialPath = materials.Register(material);
                    string name = $"{UsdName(renderer.name)}_{meshIndex++:D3}_s{submesh}";
                    WriteMesh(usd, name, mesh, indices, transform, materialPath, false);
                    summary.vehicleMeshPrims++;
                }
            }
            usd.Close();
            usd.Line();
        }

        private static void WriteStandardDrive(UsdWriter usd, PhysxVehicle vehicle)
        {
            if (vehicle.engine == null || vehicle.gearbox == null ||
                vehicle.autobox == null || vehicle.clutch == null)
            {
                throw new InvalidOperationException(
                    "PhysxVehicleDriveStandardAPI export requires engine, gearbox, autobox, and clutch assets.");
            }

            PxwVehicleEngineDesc engine = vehicle.engine.ToDesc();
            usd.Line("float physxVehicleEngine:moi = " + F(engine.moi));
            usd.Line("float physxVehicleEngine:peakTorque = " + F(engine.peakTorque));
            usd.Line("float physxVehicleEngine:idleRotationSpeed = " + F(engine.idleOmega));
            usd.Line("float physxVehicleEngine:maxRotationSpeed = " + F(engine.maxOmega));
            usd.Line("float physxVehicleEngine:dampingRateFullThrottle = " + F(engine.dampingRateFullThrottle));
            usd.Line("float physxVehicleEngine:dampingRateZeroThrottleClutchEngaged = " + F(engine.dampingRateZeroThrottleClutchEngaged));
            usd.Line("float physxVehicleEngine:dampingRateZeroThrottleClutchDisengaged = " + F(engine.dampingRateZeroThrottleClutchDisengaged));
            var curve = new StringBuilder("[");
            for (int i = 0; i < engine.nbTorquePoints; ++i)
            {
                if (i > 0) curve.Append(", ");
                curve.Append('(').Append(F(engine.torqueCurveX[i])).Append(", ").Append(F(engine.torqueCurveY[i])).Append(')');
            }
            curve.Append(']');
            usd.Line("float2[] physxVehicleEngine:torqueCurve = " + curve);

            PxwVehicleGearboxDesc gearbox = vehicle.gearbox.ToDesc();
            float[] ratios = gearbox.ratios.Take(gearbox.nbRatios)
                .Where((ratio, index) => index != gearbox.neutralGear)
                .ToArray();
            int autoRatioCount = Mathf.Max(0, ratios.Length - 2);
            usd.Line("float[] physxVehicleGears:ratios = " + FloatArray(ratios));
            usd.Line("float physxVehicleGears:ratioScale = " + F(gearbox.finalRatio));
            usd.Line("float physxVehicleGears:switchTime = " + F(gearbox.switchTime));
            usd.Line("float[] physxVehicleAutoGearBox:upRatios = " +
                FloatArray(Enumerable.Repeat(vehicle.autobox.upRatio, autoRatioCount)));
            usd.Line("float[] physxVehicleAutoGearBox:downRatios = " +
                FloatArray(Enumerable.Repeat(vehicle.autobox.downRatio, autoRatioCount)));
            usd.Line("float physxVehicleAutoGearBox:latency = " + F(vehicle.autobox.latency));
            usd.Line("float physxVehicleClutch:strength = " + F(vehicle.clutch.strength));
        }

        private static void WriteWheelCollision(UsdWriter usd, PxwVehicleWheelDesc wheel)
        {
            float halfWidth = wheel.halfWidth;
            usd.Line("def Cylinder \"Collision\" (");
            usd.Indent();
            usd.Line("prepend apiSchemas = [\"PhysicsCollisionAPI\", \"PhysxCollisionAPI\"]");
            usd.Unindent();
            usd.Line(")");
            usd.Open();
            usd.Line("uniform token axis = \"X\"");
            usd.Line("float3[] extent = [(-" + F(halfWidth) + ", -" + F(wheel.radius) + ", -" + F(wheel.radius) + "), (" +
                F(halfWidth) + ", " + F(wheel.radius) + ", " + F(wheel.radius) + ")]");
            usd.Line("double height = " + F(halfWidth * 2.0f));
            usd.Line("double radius = " + F(wheel.radius));
            usd.Line("float physxCollision:contactOffset = 0.02");
            usd.Line("float physxCollision:restOffset = 0");
            usd.Line("bool physics:collisionEnabled = 1");
            usd.Line("token purpose = \"guide\"");
            usd.Line("double3 xformOp:translate = (0, 0, 0)");
            usd.Line("quatf xformOp:orient = (1, 0, 0, 0)");
            usd.Line("float3 xformOp:scale = (1, 1, 1)");
            usd.Line("uniform token[] xformOpOrder = [\"xformOp:translate\", \"xformOp:orient\", \"xformOp:scale\"]");
            usd.Close();
            usd.Line();
        }

        private static void WriteWheel(
            UsdWriter usd,
            string name,
            int wheelId,
            Transform prefabRoot,
            PhysxVehicleWheelAttachment attachment,
            Vector3 localPosition,
            Quaternion localRotation,
            MaterialRegistry materials,
            ExportSummary summary)
        {
            PxwVehicleWheelDesc wheel = attachment.GetWheelDesc();
            PxwVehicleSuspensionDesc suspension = attachment.GetSuspensionDesc(prefabRoot, 0.0f);
            PxwVehicleTireDesc tire = attachment.GetTireDesc();
            if (tire.restLoad <= 0.0f) tire.restLoad = suspension.sprungMass * Gravity;
            float staticJounce = ComputeStaticJounce(suspension);
            float nominalDroopFromFrame = suspension.travelDist - staticJounce;
            Vector3 travelDirection = suspension.travelDir.sqrMagnitude > 1e-6f
                ? suspension.travelDir.normalized
                : Vector3.down;
            // The Unity prefab pivot was authored at the visible wheel center at nominal ride
            // height. PhysX Vehicle2 and Isaac Sim instead define suspensionFramePosition as
            // the wheel pose at maximum compression. Move the immutable suspension frame up
            // the travel axis while leaving the wheel Xform/mesh at its authored center.
            Vector3 suspensionFramePosition = localPosition - travelDirection * nominalDroopFromFrame;

            usd.Line("def Xform \"" + name + "\" (");
            usd.Indent();
            usd.Line("prepend apiSchemas = [\"PhysxVehicleWheelAttachmentAPI\", \"PhysxVehicleWheelAPI\", \"PhysxVehicleTireAPI\", \"PhysxVehicleSuspensionAPI\"]");
            usd.Unindent();
            usd.Line(")");
            usd.Open();
            usd.Line("double3 xformOp:translate = " + V3d(localPosition));
            usd.Line("quatf xformOp:orient = " + Q(localRotation));
            usd.Line("uniform token[] xformOpOrder = [\"xformOp:translate\", \"xformOp:orient\"]");
            usd.Line("int physxVehicleWheelAttachment:index = " + wheelId);
            usd.Line("vector3f physxVehicleWheelAttachment:suspensionTravelDirection = " + V3(travelDirection));
            usd.Line("point3f physxVehicleWheelAttachment:suspensionFramePosition = " + V3(suspensionFramePosition));
            usd.Line("quatf physxVehicleWheelAttachment:suspensionFrameOrientation = " + Q(localRotation));
            usd.Line("point3f physxVehicleWheelAttachment:wheelFramePosition = (0, 0, 0)");
            usd.Line("quatf physxVehicleWheelAttachment:wheelFrameOrientation = (1, 0, 0, 0)");
            usd.Line("float physxVehicleWheel:radius = " + F(wheel.radius));
            usd.Line("float physxVehicleWheel:width = " + F(wheel.halfWidth * 2.0f));
            usd.Line("float physxVehicleWheel:mass = " + F(wheel.mass));
            usd.Line("float physxVehicleWheel:moi = " + F(wheel.moi));
            usd.Line("float physxVehicleWheel:dampingRate = " + F(wheel.dampingRate));
            usd.Line("float physxVehicleSuspension:travelDistance = " + F(suspension.travelDist));
            usd.Line("float physxVehicleSuspension:springStrength = " + F(suspension.stiffness));
            usd.Line("float physxVehicleSuspension:springDamperRate = " + F(suspension.damping));
            usd.Line("float physxVehicleSuspension:sprungMass = " + F(suspension.sprungMass));
            usd.Line("float2 physxVehicleTire:lateralStiffnessGraph = (" + F(tire.latStiffX) + ", " + F(tire.latStiffY) + ")");
            usd.Line("float physxVehicleTire:longitudinalStiffness = " + F(tire.longStiff));
            usd.Line("float physxVehicleTire:camberStiffness = " + F(tire.camberStiff));
            usd.Line("float physxVehicleTire:restLoad = " + F(tire.restLoad));
            usd.Line("float2[] physxVehicleTire:frictionVsSlipGraph = [(" + F(tire.frictionVsSlip[0]) + ", " + F(tire.frictionVsSlip[1]) + "), (" + F(tire.frictionVsSlip[2]) + ", " + F(tire.frictionVsSlip[3]) + "), (" + F(tire.frictionVsSlip[4]) + ", " + F(tire.frictionVsSlip[5]) + ")]");
            usd.Line("rel physxVehicleTire:frictionTable = </World/VehicleData/TireFrictionTable>");
            usd.Line("custom float2[] unityVehicleTire:loadFilter = [(" + F(tire.loadFilter[0]) + ", " + F(tire.loadFilter[1]) + "), (" + F(tire.loadFilter[2]) + ", " + F(tire.loadFilter[3]) + ")]");
            usd.Line("custom int unityVehicleWheel:axle = " + attachment.axle);
            usd.Line("custom int unityVehicleWheel:indexInAxle = " + attachment.indexInAxle);
            usd.Line("custom bool unityVehicleWheel:isDriven = " + B(attachment.isDriven));
            usd.Line("custom bool unityVehicleWheel:isSteering = " + B(attachment.isSteering));
            usd.Line("custom bool unityVehicleWheel:isHandbrake = " + B(attachment.isHandbrake));
            usd.Line("custom point3f unityVehicleWheel:nominalCenterPosition = " + V3(localPosition));
            usd.Line("custom float unityVehicleWheel:staticJounce = " + F(staticJounce));
            usd.Line("custom float unityVehicleWheel:nominalDroopFromFrame = " + F(nominalDroopFromFrame));
            WriteWheelCollision(usd, wheel);
            WriteVehicleRenderMeshes(usd, prefabRoot, attachment, materials, summary);
            usd.Close();
            usd.Line();
        }

        private static void WriteUnityVehicleData(
            UsdWriter usd,
            Transform prefabRoot,
            PhysxVehicle vehicle,
            float wheelBase,
            float trackWidth)
        {
            usd.Line("def Scope \"UnityVehicleData\"");
            usd.Open();
            usd.Line("custom string driveModelInUnity = \"" + vehicle.driveType + "\"");
            usd.Line("custom string driveModelInThisStage = \"PhysxVehicleDriveStandardAPI\"");
            usd.Line("custom string driveMappingNote = \"The runnable USD maps the prefab engine, gearbox, autobox, clutch, and RWD differential into Isaac's Standard Drive schemas.\"");
            usd.Line("custom float wheelBase = " + F(wheelBase));
            usd.Line("custom float trackWidth = " + F(trackWidth));

            if (vehicle.engine != null)
            {
                PxwVehicleEngineDesc engine = vehicle.engine.ToDesc();
                usd.Line("custom float engineMoi = " + F(engine.moi));
                usd.Line("custom float enginePeakTorque = " + F(engine.peakTorque));
                usd.Line("custom float engineIdleOmega = " + F(engine.idleOmega));
                usd.Line("custom float engineMaxOmega = " + F(engine.maxOmega));
                usd.Line("custom float engineDampingFullThrottle = " + F(engine.dampingRateFullThrottle));
                usd.Line("custom float engineDampingZeroThrottleClutchEngaged = " + F(engine.dampingRateZeroThrottleClutchEngaged));
                usd.Line("custom float engineDampingZeroThrottleClutchDisengaged = " + F(engine.dampingRateZeroThrottleClutchDisengaged));
                var curve = new StringBuilder("[");
                for (int i = 0; i < engine.nbTorquePoints; ++i)
                {
                    if (i > 0) curve.Append(", ");
                    curve.Append('(').Append(F(engine.torqueCurveX[i])).Append(", ").Append(F(engine.torqueCurveY[i])).Append(')');
                }
                curve.Append(']');
                usd.Line("custom float2[] engineNormalizedTorqueCurve = " + curve);
            }
            if (vehicle.gearbox != null)
            {
                PxwVehicleGearboxDesc gearbox = vehicle.gearbox.ToDesc();
                usd.Line("custom float[] gearRatios = " + FloatArray(gearbox.ratios.Take(gearbox.nbRatios)));
                usd.Line("custom int neutralGear = " + gearbox.neutralGear);
                usd.Line("custom float finalDriveRatio = " + F(gearbox.finalRatio));
                usd.Line("custom float gearSwitchTime = " + F(gearbox.switchTime));
            }
            if (vehicle.autobox != null)
            {
                usd.Line("custom float autoboxUpRatio = " + F(vehicle.autobox.upRatio));
                usd.Line("custom float autoboxDownRatio = " + F(vehicle.autobox.downRatio));
                usd.Line("custom float autoboxLatency = " + F(vehicle.autobox.latency));
            }
            if (vehicle.clutch != null)
            {
                usd.Line("custom string clutchAccuracyMode = \"" + vehicle.clutch.accuracyMode + "\"");
                usd.Line("custom int clutchEstimateIterations = " + vehicle.clutch.estimateIterations);
                usd.Line("custom float clutchStrength = " + F(vehicle.clutch.strength));
            }

            MonoBehaviour controller = prefabRoot.GetComponents<MonoBehaviour>()
                .FirstOrDefault(c => c != null && c.GetType().FullName == "PACK.KartTest.KartTestController");
            if (controller != null)
            {
                SerializedObject serialized = new SerializedObject(controller);
                WriteSerializedFloat(usd, serialized, "highSpeedSteerStartKph");
                WriteSerializedFloat(usd, serialized, "highSpeedSteerFullKph");
                WriteSerializedFloat(usd, serialized, "highSpeedSteerMultiplier");
                WriteSerializedFloat(usd, serialized, "highSpeedSteerResponseMultiplier");
                WriteSerializedFloat(usd, serialized, "steerResponse");
                WriteSerializedFloat(usd, serialized, "steerReturnResponse");
                WriteSerializedFloat(usd, serialized, "steeringDeadzone");
                WriteSerializedFloat(usd, serialized, "stabilityAssistStartKph");
                WriteSerializedFloat(usd, serialized, "stabilityAssistFullKph");
                WriteSerializedFloat(usd, serialized, "lateralVelocityDamping");
                WriteSerializedFloat(usd, serialized, "yawRateDamping");
                WriteSerializedFloat(usd, serialized, "driftRecoveryStartSlipAngle");
                WriteSerializedFloat(usd, serialized, "driftRecoveryFullSlipAngle");
                WriteSerializedFloat(usd, serialized, "driftRecoveryLateralDamping");
                WriteSerializedFloat(usd, serialized, "driftRecoveryYawDamping");
            }
            usd.Close();
            usd.Line();
        }

        private static void WriteSerializedFloat(UsdWriter usd, SerializedObject serialized, string propertyName)
        {
            SerializedProperty property = serialized.FindProperty(propertyName);
            if (property != null)
                usd.Line("custom float controller:" + propertyName + " = " + F(property.floatValue));
        }

        private static void WriteMesh(
            UsdWriter usd,
            string name,
            MeshSnapshot mesh,
            int[] indices,
            Matrix4x4 transform,
            string materialPath,
            bool collision)
        {
            string schemas = collision
                ? "[\"MaterialBindingAPI\", \"PhysicsCollisionAPI\", \"PhysicsMeshCollisionAPI\"]"
                : "[\"MaterialBindingAPI\"]";
            usd.Line("def Mesh \"" + name + "\" (");
            usd.Indent();
            usd.Line("prepend apiSchemas = " + schemas);
            usd.Unindent();
            usd.Line(")");
            usd.Open();

            Vector3[] points = new Vector3[mesh.vertices.Length];
            Vector3[] normals = mesh.normals != null ? new Vector3[mesh.normals.Length] : null;
            Matrix4x4 normalTransform = transform.inverse.transpose;
            for (int i = 0; i < points.Length; ++i) points[i] = transform.MultiplyPoint3x4(mesh.vertices[i]);
            if (normals != null)
                for (int i = 0; i < normals.Length; ++i) normals[i] = normalTransform.MultiplyVector(mesh.normals[i]).normalized;

            usd.Line("point3f[] points = " + VectorArray(points));
            usd.Line("int[] faceVertexCounts = " + FaceCounts(indices.Length / 3));
            usd.Line("int[] faceVertexIndices = " + IntArray(indices));
            if (normals != null && normals.Length == points.Length)
            {
                usd.Line("normal3f[] normals = " + VectorArray(normals));
                usd.Line("uniform token normals:interpolation = \"vertex\"");
            }
            if (mesh.uv != null && mesh.uv.Length == points.Length)
            {
                usd.Line("texCoord2f[] primvars:st = " + UvArray(mesh.uv));
                usd.Line("uniform token primvars:st:interpolation = \"vertex\"");
            }
            usd.Line("uniform token subdivisionScheme = \"none\"");
            bool rightHanded = transform.determinant < 0.0f;
            // Unity triangle winding is left-handed, which is correct for USD rendering after
            // declaring the matching orientation. PhysX suspension raycasts, however, test the
            // cooked triangle front faces. Flip collision-mesh orientation so road tops and the
            // outward faces of closed colliders are queryable from the drivable side.
            if (collision) rightHanded = !rightHanded;
            usd.Line("uniform token orientation = \"" + (rightHanded ? "rightHanded" : "leftHanded") + "\"");
            usd.Line("rel material:binding = <" + materialPath + ">");
            if (collision)
            {
                usd.Line("bool physics:collisionEnabled = 1");
                usd.Line("uniform token physics:approximation = \"none\"");
                usd.Line("rel material:binding:physics = </World/Looks/RoadPhysicsMaterial>");
            }
            usd.Close();
            usd.Line();
        }

        private static void WriteLighting(UsdWriter usd)
        {
            usd.Line("def DistantLight \"Sun\"");
            usd.Open();
            usd.Line("float inputs:intensity = 1200");
            usd.Line("float inputs:angle = 0.6");
            usd.Line("color3f inputs:color = (1, 0.96, 0.9)");
            usd.Line("float3 xformOp:rotateXYZ = (55, -35, 0)");
            usd.Line("uniform token[] xformOpOrder = [\"xformOp:rotateXYZ\"]");
            usd.Close();
        }

        private static MeshSnapshot ReadRendererMesh(Renderer renderer)
        {
            Mesh mesh = null;
            Mesh baked = null;
            if (renderer is SkinnedMeshRenderer skinned)
            {
                baked = new Mesh { name = skinned.name + "_IsaacExport" };
                skinned.BakeMesh(baked, true);
                mesh = baked;
            }
            else
            {
                MeshFilter filter = renderer.GetComponent<MeshFilter>();
                if (filter != null) mesh = filter.sharedMesh;
            }
            if (mesh == null) return null;

            try
            {
                using (Mesh.MeshDataArray dataArray = Mesh.AcquireReadOnlyMeshData(mesh))
                {
                    Mesh.MeshData data = dataArray[0];
                    var snapshot = new MeshSnapshot
                    {
                        vertices = ReadVertices(data),
                        normals = data.HasVertexAttribute(VertexAttribute.Normal) ? ReadNormals(data) : null,
                        uv = data.HasVertexAttribute(VertexAttribute.TexCoord0) ? ReadUv(data) : null,
                        submeshIndices = new int[data.subMeshCount][]
                    };
                    for (int i = 0; i < data.subMeshCount; ++i)
                    {
                        SubMeshDescriptor submesh = data.GetSubMesh(i);
                        if (submesh.topology != MeshTopology.Triangles)
                        {
                            snapshot.submeshIndices[i] = Array.Empty<int>();
                            continue;
                        }
                        int[] indices = new int[submesh.indexCount];
                        if (data.indexFormat == IndexFormat.UInt16)
                        {
                            NativeArray<ushort> source = data.GetIndexData<ushort>();
                            for (int j = 0; j < indices.Length; ++j)
                                indices[j] = source[submesh.indexStart + j] + submesh.baseVertex;
                        }
                        else
                        {
                            NativeArray<uint> source = data.GetIndexData<uint>();
                            for (int j = 0; j < indices.Length; ++j)
                                indices[j] = (int)source[submesh.indexStart + j] + submesh.baseVertex;
                        }
                        snapshot.submeshIndices[i] = indices;
                    }
                    return snapshot;
                }
            }
            finally
            {
                if (baked != null) UnityEngine.Object.DestroyImmediate(baked);
            }
        }

        private static Vector3[] ReadVertices(Mesh.MeshData data)
        {
            var values = new NativeArray<Vector3>(data.vertexCount, Allocator.Temp);
            data.GetVertices(values);
            Vector3[] result = values.ToArray();
            values.Dispose();
            return result;
        }

        private static Vector3[] ReadNormals(Mesh.MeshData data)
        {
            var values = new NativeArray<Vector3>(data.vertexCount, Allocator.Temp);
            data.GetNormals(values);
            Vector3[] result = values.ToArray();
            values.Dispose();
            return result;
        }

        private static Vector2[] ReadUv(Mesh.MeshData data)
        {
            var values = new NativeArray<Vector2>(data.vertexCount, Allocator.Temp);
            data.GetUVs(0, values);
            Vector2[] result = values.ToArray();
            values.Dispose();
            return result;
        }

        private static WheelManifest CreateWheelManifest(
            string name,
            int wheelId,
            PhysxVehicleWheelAttachment attachment,
            Vector3 localPosition)
        {
            PxwVehicleWheelDesc wheel = attachment.GetWheelDesc();
            PxwVehicleSuspensionDesc suspension = attachment.GetSuspensionDesc(attachment.transform.root, 0.0f);
            PxwVehicleTireDesc tire = attachment.GetTireDesc();
            if (tire.restLoad <= 0.0f) tire.restLoad = suspension.sprungMass * Gravity;
            float staticJounce = ComputeStaticJounce(suspension);
            float nominalDroopFromFrame = suspension.travelDist - staticJounce;
            Vector3 travelDirection = suspension.travelDir.sqrMagnitude > 1e-6f
                ? suspension.travelDir.normalized
                : Vector3.down;
            Vector3 suspensionFramePosition = localPosition - travelDirection * nominalDroopFromFrame;
            return new WheelManifest
            {
                name = name,
                wheelIndex = wheelId,
                axle = attachment.axle,
                indexInAxle = attachment.indexInAxle,
                driven = attachment.isDriven,
                steering = attachment.isSteering,
                handbrake = attachment.isHandbrake,
                localPosition = new[] { localPosition.x, localPosition.y, localPosition.z },
                suspensionFramePosition = new[]
                {
                    suspensionFramePosition.x,
                    suspensionFramePosition.y,
                    suspensionFramePosition.z
                },
                radiusM = wheel.radius,
                widthM = wheel.halfWidth * 2.0f,
                massKg = wheel.mass,
                moiKgM2 = wheel.moi,
                dampingRate = wheel.dampingRate,
                suspensionTravelM = suspension.travelDist,
                springStrengthNm = suspension.stiffness,
                springDamperRateNsM = suspension.damping,
                sprungMassKg = suspension.sprungMass,
                staticJounceM = staticJounce,
                nominalDroopFromFrameM = nominalDroopFromFrame,
                tireLateralStiffnessGraph = new[] { tire.latStiffX, tire.latStiffY },
                tireLongitudinalStiffnessN = tire.longStiff,
                tireRestLoadN = tire.restLoad,
                tireFrictionVsSlip = (float[])tire.frictionVsSlip.Clone(),
                unityLoadFilter = (float[])tire.loadFilter.Clone()
            };
        }

        private static float ComputeStaticJounce(PxwVehicleSuspensionDesc suspension)
        {
            if (suspension.stiffness <= 0.0f || suspension.sprungMass <= 0.0f)
                return 0.0f;
            return Mathf.Clamp(
                suspension.sprungMass * Gravity / suspension.stiffness,
                0.0f,
                suspension.travelDist);
        }

        private static Transform FindTransform(Scene scene, string name)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
                Transform match = transforms.FirstOrDefault(t => t.name == name);
                if (match != null) return match;
            }
            return null;
        }

        private static T FindComponentInScene<T>(Scene scene) where T : Component
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                T component = root.GetComponentInChildren<T>(true);
                if (component != null) return component;
            }
            return null;
        }

        private static PhysxVehicleWheelAttachment FindWheelAncestor(Transform transform, Transform prefabRoot)
        {
            Transform current = transform;
            while (current != null && current != prefabRoot)
            {
                PhysxVehicleWheelAttachment attachment = current.GetComponent<PhysxVehicleWheelAttachment>();
                if (attachment != null) return attachment;
                current = current.parent;
            }
            return null;
        }

        private static Vector3 LocalPosition(Transform root, Transform child)
        {
            return root.InverseTransformPoint(child.position);
        }

        private static float EstimateWheelBase(Transform root, IReadOnlyList<PhysxVehicleWheelAttachment> wheels)
        {
            var axles = wheels.GroupBy(w => w.axle)
                .OrderBy(g => g.Key)
                .Select(g => g.Average(w => LocalPosition(root, w.transform).z))
                .ToArray();
            return axles.Length >= 2 ? Mathf.Abs((float)(axles[0] - axles[axles.Length - 1])) : 1.0f;
        }

        private static float EstimateTrackWidth(Transform root, IEnumerable<PhysxVehicleWheelAttachment> wheels)
        {
            float[] x = wheels.Select(w => LocalPosition(root, w.transform).x).ToArray();
            return x.Length >= 2 ? Mathf.Abs(x.Max() - x.Min()) : 1.0f;
        }

        private static string HierarchyPath(Transform transform)
        {
            var parts = new Stack<string>();
            Transform current = transform;
            while (current != null)
            {
                parts.Push(current.name);
                current = current.parent;
            }
            return string.Join("/", parts);
        }

        private static string UsdName(string value)
        {
            if (string.IsNullOrEmpty(value)) return "Unnamed";
            var result = new StringBuilder(value.Length + 1);
            if (!char.IsLetter(value[0]) && value[0] != '_') result.Append('_');
            foreach (char c in value)
                result.Append(char.IsLetterOrDigit(c) || c == '_' ? c : '_');
            return result.ToString();
        }

        private static string F(float value) => value.ToString("0.#########", CultureInfo.InvariantCulture);
        private static string B(bool value) => value ? "1" : "0";
        private static string V3(Vector3 v) => $"({F(v.x)}, {F(v.y)}, {F(v.z)})";
        private static string V3d(Vector3 v) => V3(v);
        private static string Q(Quaternion q) => $"({F(q.w)}, {F(q.x)}, {F(q.y)}, {F(q.z)})";

        private static string VectorArray(IEnumerable<Vector3> values)
        {
            return "[" + string.Join(", ", values.Select(V3)) + "]";
        }

        private static string UvArray(IEnumerable<Vector2> values)
        {
            return "[" + string.Join(", ", values.Select(v => $"({F(v.x)}, {F(v.y)})")) + "]";
        }

        private static string IntArray(IEnumerable<int> values) => "[" + string.Join(", ", values) + "]";
        private static string FloatArray(IEnumerable<float> values) => "[" + string.Join(", ", values.Select(F)) + "]";
        private static string FaceCounts(int faceCount) => "[" + string.Join(", ", Enumerable.Repeat("3", faceCount)) + "]";

        private static string EqualRatios(int count)
        {
            if (count <= 0) return "[]";
            return FloatArray(Enumerable.Repeat(1.0f / count, count));
        }

        private sealed class MeshSnapshot
        {
            public Vector3[] vertices;
            public Vector3[] normals;
            public Vector2[] uv;
            public int[][] submeshIndices;
        }

        private readonly struct SpawnPose
        {
            public readonly Vector3 position;
            public readonly Quaternion rotation;
            public SpawnPose(Vector3 position, Quaternion rotation)
            {
                this.position = position;
                this.rotation = rotation;
            }
        }

        private sealed class UsdWriter
        {
            private readonly StringBuilder _text = new StringBuilder(16 * 1024 * 1024);
            private int _indent;
            public void Indent() => _indent++;
            public void Unindent() => _indent--;
            public void Raw(string value) => _text.Append(value);
            public void Line(string value = "") => _text.Append(' ', _indent * 4).AppendLine(value);
            public void Open() { Line("{"); Indent(); }
            public void Close() { Unindent(); Line("}"); }
            public override string ToString() => _text.ToString();
        }

        private sealed class MaterialRegistry
        {
            private readonly string _outputDirectory;
            private readonly Dictionary<Material, MaterialInfo> _materials = new Dictionary<Material, MaterialInfo>();
            private readonly HashSet<string> _names = new HashSet<string>(StringComparer.Ordinal);
            private MaterialInfo _fallback;

            public MaterialRegistry(string outputDirectory) => _outputDirectory = outputDirectory;

            public string Register(Material material)
            {
                if (material == null)
                {
                    if (_fallback == null)
                    {
                        _fallback = new MaterialInfo
                        {
                            name = "DefaultMaterial",
                            color = new Color(0.5f, 0.5f, 0.5f, 1.0f),
                            metallic = 0.0f,
                            roughness = 0.65f
                        };
                    }
                    return "/World/Looks/" + _fallback.name;
                }

                if (_materials.TryGetValue(material, out MaterialInfo existing))
                    return "/World/Looks/" + existing.name;

                string assetPath = AssetDatabase.GetAssetPath(material);
                string guid = string.IsNullOrEmpty(assetPath) ? "" : AssetDatabase.AssetPathToGUID(assetPath);
                string suffix = string.IsNullOrEmpty(guid) ? "Runtime" : guid.Substring(0, 8);
                string name = UsdName(material.name) + "_" + suffix;
                int collision = 1;
                string baseName = name;
                while (!_names.Add(name)) name = baseName + "_" + collision++;

                Color color = material.HasProperty("_BaseColor") ? material.GetColor("_BaseColor")
                    : material.HasProperty("_Color") ? material.GetColor("_Color") : Color.gray;
                float metallic = material.HasProperty("_Metallic") ? material.GetFloat("_Metallic") : 0.0f;
                float smoothness = material.HasProperty("_Smoothness") ? material.GetFloat("_Smoothness")
                    : material.HasProperty("_Glossiness") ? material.GetFloat("_Glossiness") : 0.35f;
                Texture texture = material.HasProperty("_BaseMap") ? material.GetTexture("_BaseMap")
                    : material.HasProperty("_MainTex") ? material.GetTexture("_MainTex") : null;

                var info = new MaterialInfo
                {
                    name = name,
                    color = color,
                    metallic = Mathf.Clamp01(metallic),
                    roughness = 1.0f - Mathf.Clamp01(smoothness),
                    texture = CopyTexture(texture)
                };
                _materials.Add(material, info);
                return "/World/Looks/" + info.name;
            }

            private string CopyTexture(Texture texture)
            {
                if (texture == null) return null;
                string assetPath = AssetDatabase.GetAssetPath(texture);
                if (string.IsNullOrEmpty(assetPath)) return null;
                string extension = Path.GetExtension(assetPath).ToLowerInvariant();
                string[] supported = { ".png", ".jpg", ".jpeg", ".tga", ".bmp", ".exr", ".hdr" };
                if (!supported.Contains(extension)) return null;
                string guid = AssetDatabase.AssetPathToGUID(assetPath);
                string fileName = UsdName(Path.GetFileNameWithoutExtension(assetPath)) + "_" + guid.Substring(0, 8) + extension;
                string source = Path.GetFullPath(Path.Combine(Directory.GetParent(Application.dataPath).FullName, assetPath));
                string destination = Path.Combine(_outputDirectory, "Textures", fileName);
                File.Copy(source, destination, true);
                return "Textures/" + fileName;
            }

            public void WriteUsd(UsdWriter usd)
            {
                usd.Line("def Scope \"Looks\"");
                usd.Open();
                WritePhysicsMaterial(usd, "RoadPhysicsMaterial", 0.2f, 0.2f, 0.1f);
                WritePhysicsMaterial(usd, "ChassisPhysicsMaterial", 0.2f, 0.2f, 0.1f);
                if (_fallback != null) WriteMaterial(usd, _fallback);
                foreach (MaterialInfo material in _materials.Values.OrderBy(m => m.name, StringComparer.Ordinal))
                    WriteMaterial(usd, material);
                usd.Close();
                usd.Line();
            }

            private static void WritePhysicsMaterial(UsdWriter usd, string name, float staticFriction, float dynamicFriction, float restitution)
            {
                usd.Line("def Material \"" + name + "\" (");
                usd.Indent();
                usd.Line("prepend apiSchemas = [\"PhysicsMaterialAPI\"]");
                usd.Unindent();
                usd.Line(")");
                usd.Open();
                usd.Line("float physics:staticFriction = " + F(staticFriction));
                usd.Line("float physics:dynamicFriction = " + F(dynamicFriction));
                usd.Line("float physics:restitution = " + F(restitution));
                usd.Close();
            }

            private static void WriteMaterial(UsdWriter usd, MaterialInfo material)
            {
                usd.Line("def Material \"" + material.name + "\"");
                usd.Open();
                string materialPath = "/World/Looks/" + material.name;
                usd.Line("token outputs:surface.connect = <" + materialPath + "/Shader.outputs:surface>");
                usd.Line("def Shader \"Shader\"");
                usd.Open();
                usd.Line("uniform token info:id = \"UsdPreviewSurface\"");
                if (string.IsNullOrEmpty(material.texture))
                    usd.Line("color3f inputs:diffuseColor = (" + F(material.color.r) + ", " + F(material.color.g) + ", " + F(material.color.b) + ")");
                else
                    usd.Line("color3f inputs:diffuseColor.connect = <" + materialPath + "/Texture.outputs:rgb>");
                usd.Line("float inputs:metallic = " + F(material.metallic));
                usd.Line("float inputs:roughness = " + F(material.roughness));
                usd.Line("float inputs:opacity = " + F(material.color.a));
                usd.Line("token outputs:surface");
                usd.Close();
                if (!string.IsNullOrEmpty(material.texture))
                {
                    usd.Line("def Shader \"Primvar\"");
                    usd.Open();
                    usd.Line("uniform token info:id = \"UsdPrimvarReader_float2\"");
                    usd.Line("token inputs:varname = \"st\"");
                    usd.Line("float2 outputs:result");
                    usd.Close();
                    usd.Line("def Shader \"Texture\"");
                    usd.Open();
                    usd.Line("uniform token info:id = \"UsdUVTexture\"");
                    usd.Line("asset inputs:file = @" + material.texture + "@");
                    usd.Line("float2 inputs:st.connect = <" + materialPath + "/Primvar.outputs:result>");
                    usd.Line("token inputs:sourceColorSpace = \"sRGB\"");
                    usd.Line("float3 outputs:rgb");
                    usd.Close();
                }
                usd.Close();
            }

            private sealed class MaterialInfo
            {
                public string name;
                public Color color;
                public float metallic;
                public float roughness;
                public string texture;
            }
        }

        [Serializable]
        private sealed class ExportSummary
        {
            public string exportedAtUtc;
            public string unityVersion;
            public string sourceScene;
            public string sourceVehiclePrefab;
            public string stage;
            public string stabilityVariantStage;
            public float stabilityVariantTireFrictionDefault;
            public float[] stabilityVariantRearLateralStiffnessGraph;
            public string stabilityVariantQueryFiltering;
            public string attachmentReferenceFrame;
            public string trackCollisionOrientation;
            public string runtimeDriveSchema;
            public string groundCollisionPrimPath;
            public int trackMeshPrims;
            public int trackCollisionMeshPrims;
            public int vehicleMeshPrims;
            public int wheelCollisionPrims;
            public float[] spawnPosition;
            public float[] spawnRotationQuaternion;
            public float chassisMassKg;
            public float[] chassisCenterOfMass;
            public float[] chassisHalfExtents;
            public float[] chassisMomentOfInertia;
            public float wheelBaseM;
            public float trackWidthM;
            public float standardDriveEnginePeakTorqueNm;
            public float maxBrakeTorqueNm;
            public float maxHandbrakeTorqueNm;
            public float maxSteerAngleDeg;
            public float tireFrictionDefault;
            public int vehicleLowSpeedSubsteps;
            public int vehicleHighSpeedSubsteps;
            public WheelManifest[] wheels = Array.Empty<WheelManifest>();
        }

        [Serializable]
        private sealed class WheelManifest
        {
            public string name;
            public int wheelIndex;
            public int axle;
            public int indexInAxle;
            public bool driven;
            public bool steering;
            public bool handbrake;
            public float[] localPosition;
            public float[] suspensionFramePosition;
            public float radiusM;
            public float widthM;
            public float massKg;
            public float moiKgM2;
            public float dampingRate;
            public float suspensionTravelM;
            public float springStrengthNm;
            public float springDamperRateNsM;
            public float sprungMassKg;
            public float staticJounceM;
            public float nominalDroopFromFrameM;
            public float[] tireLateralStiffnessGraph;
            public float tireLongitudinalStiffnessN;
            public float tireRestLoadN;
            public float[] tireFrictionVsSlip;
            public float[] unityLoadFilter;
        }
    }
}

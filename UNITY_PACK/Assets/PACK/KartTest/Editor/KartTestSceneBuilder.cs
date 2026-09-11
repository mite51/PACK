using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PACK.KartTest.Network;
using PhysX5ForUnity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PACK.KartTest.Editor
{
    /// <summary>
    /// Builds the oval-track scene from a configurable vehicle prefab. Bounds
    /// and wheel locations are read from the selected artwork, so cars can be
    /// swapped without hand-editing serialized PhysX attachment data.
    /// </summary>
    public static class KartTestSceneBuilder
    {
        private const string RootFolder = "Assets/PACK/KartTest";
        private const string SceneFolder = RootFolder + "/Scenes";
        private const string TuningFolder = RootFolder + "/VehicleTuning";
        private const string GeneratedFolder = RootFolder + "/Generated";
        private const string MaterialsFolder = GeneratedFolder + "/Materials";
        private const string ScenePath = SceneFolder + "/KartRoundTrackTest.unity";
        private const string NetworkScenePath = SceneFolder + "/KartTrackNetworkTest.unity";
        private const string VisualConfigPath = TuningFolder + "/Kart_VehicleVisual.asset";
        private const string DefaultVehiclePrefabPath =
            "Assets/ithappy/Modular_Racing_Cars/Prefabs/Car_01/Car_01.prefab";
        private const string SteeringWheelMeshPath = GeneratedFolder + "/KartSteeringWheel_Mesh.asset";
        private const string LegacyRingMeshPath = GeneratedFolder + "/KartTrackRing.asset";
        private const string IntermediateOvalMeshPath = GeneratedFolder + "/KartTrackOval.asset";
        private const string OvalMeshPath = GeneratedFolder + "/KartTrackOval_Mesh.asset";

        private const float TrackTurnRadius = 20.0f;
        private const float TrackStraightHalfLength = 28.0f;
        private const float TrackWidth = 10.0f;
        private const int TrackSegments = 96;

        // Collision groups for the simulating cylinder wheels. The drivable surface goes in
        // RoadCollisionGroup and each wheel in WheelCollisionGroup; KartWheelRoadFilter disables
        // that pair at runtime so the road is not resolved twice (once by the tire model, once by
        // the contact solver). These match the benchmark's scheme (road 1, wheel 2). Barriers and
        // the chassis stay in the default group so wheels still hit obstacles and the chassis still
        // hits the ground.
        private const int RoadCollisionGroup = 1;
        private const int WheelCollisionGroup = 2;

        private static readonly string[] WheelRoleSuffixes =
        {
            "wheelfl",
            "wheelfr",
            "wheelrl",
            "wheelrr"
        };

        private static readonly string[][] LegacyWheelNames =
        {
            new[] { "wheel_front_left", "front_left_wheel", "wheel_fl" },
            new[] { "wheel_frong_right", "wheel_front_right", "front_right_wheel", "wheel_fr" },
            new[] { "wheel_rear_left", "rear_left_wheel", "wheel_rl" },
            new[] { "wheel_rear_right", "rear_right_wheel", "wheel_rr" }
        };

        private static readonly string[] WheelRoleNames =
        {
            "FrontLeft",
            "FrontRight",
            "RearLeft",
            "RearRight"
        };

        [MenuItem("PACK/Kart Test/Rebuild Oval Track Scene")]
        public static void BuildFromMenu()
        {
            BuildScene(true, false);
        }

        [MenuItem("PACK/Kart Test/Rebuild Network Track Scene")]
        public static void BuildNetworkFromMenu()
        {
            BuildScene(true, true);
        }

        [MenuItem("PACK/Kart Test/Use Selected Car Prefab and Rebuild")]
        private static void UseSelectedVehiclePrefab()
        {
            GameObject selectedPrefab = Selection.activeObject as GameObject;
            string selectedPath = AssetDatabase.GetAssetPath(selectedPrefab);
            if (selectedPrefab == null
                || string.IsNullOrEmpty(selectedPath)
                || PrefabUtility.GetPrefabAssetType(selectedPrefab) == PrefabAssetType.NotAPrefab)
            {
                EditorUtility.DisplayDialog(
                    "Select a car prefab",
                    "Select a complete vehicle prefab in the Project window, then run this command again.",
                    "OK");
                return;
            }

            KartVehicleVisualConfig config = GetOrCreateVehicleVisualConfig();
            Undo.RecordObject(config, "Change kart vehicle visual");
            config.vehiclePrefab = selectedPrefab;
            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();
            BuildScene(true, false);
        }

        [MenuItem("PACK/Kart Test/Use Selected Car Prefab and Rebuild", true)]
        private static bool ValidateUseSelectedVehiclePrefab()
        {
            GameObject selectedPrefab = Selection.activeObject as GameObject;
            return selectedPrefab != null
                && !string.IsNullOrEmpty(AssetDatabase.GetAssetPath(selectedPrefab))
                && PrefabUtility.GetPrefabAssetType(selectedPrefab) != PrefabAssetType.NotAPrefab;
        }

        public static void BuildFromCommandLine()
        {
            BuildScene(false, false);
        }

        public static void BuildNetworkFromCommandLine()
        {
            BuildScene(false, true);
        }

        private static void BuildScene(bool openWhenDone, bool networked)
        {
            string targetScenePath = networked ? NetworkScenePath : ScenePath;
            EnsureFolders();

            KartVehicleVisualConfig visualConfig = GetOrCreateVehicleVisualConfig();
            GameObject vehiclePrefab = visualConfig.vehiclePrefab;
            if (vehiclePrefab == null)
            {
                throw new InvalidOperationException(
                    $"No vehicle prefab is assigned in '{VisualConfigPath}'.");
            }

            PhysxScene physxScene = GetOrCreateKartPhysxScene();
            PhysxMaterial physxMaterial = GetOrCreateKartPhysxMaterial();
            if (physxScene == null || physxMaterial == null)
            {
                throw new InvalidOperationException(
                    "The PhysX default scene/material resources could not be found in the installed package.");
            }

            Material asphalt = GetOrCreateMaterial(
                MaterialsFolder + "/Track_Asphalt.mat", new Color(0.055f, 0.06f, 0.065f), 0.05f, 0.18f);
            Material grass = GetOrCreateMaterial(
                MaterialsFolder + "/Track_Grass.mat", new Color(0.12f, 0.28f, 0.075f), 0.0f, 0.08f);
            Material white = GetOrCreateMaterial(
                MaterialsFolder + "/Track_White.mat", new Color(0.92f, 0.92f, 0.88f), 0.0f, 0.25f);
            Material red = GetOrCreateMaterial(
                MaterialsFolder + "/Track_Red.mat", new Color(0.72f, 0.055f, 0.045f), 0.0f, 0.2f);
            Material vehicleInterior = GetOrCreateMaterial(
                MaterialsFolder + "/Vehicle_Interior.mat", new Color(0.025f, 0.028f, 0.032f), 0.15f, 0.38f);

            // Creating other assets can invalidate the original ScriptableObject
            // handles returned by CreateAsset. Persist everything, then reload the
            // two PhysX assets that will be serialized into every generated actor.
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            physxScene = AssetDatabase.LoadAssetAtPath<PhysxScene>(
                TuningFolder + "/Kart_PhysXScene.asset");
            physxMaterial = AssetDatabase.LoadAssetAtPath<PhysxMaterial>(
                TuningFolder + "/Kart_PhysXMaterial.asset");
            if (physxScene == null || physxMaterial == null)
            {
                throw new InvalidOperationException(
                    "The project-local PhysX scene/material assets could not be reloaded after import.");
            }

            Scene previousScene = SceneManager.GetActiveScene();
            bool previousSceneIsGeneratedScene = previousScene.IsValid()
                && string.Equals(previousScene.path, targetScenePath, StringComparison.OrdinalIgnoreCase);
            bool preservePreviousScene = !Application.isBatchMode
                && previousScene.IsValid()
                && previousScene.isLoaded
                && (!string.IsNullOrEmpty(previousScene.path) || previousScene.isDirty)
                && !previousSceneIsGeneratedScene;
            Scene scene = EditorSceneManager.NewScene(
                NewSceneSetup.EmptyScene,
                preservePreviousScene ? NewSceneMode.Additive : NewSceneMode.Single);
            SceneManager.SetActiveScene(scene);

            // Only the single-player scene drives PhysX directly and can set up wheel/road filtering
            // here; the networked scene runs its vehicles through UNDPWR's deterministic world, which
            // owns collision-group setup and teardown, so it keeps the safe non-simulating wheels.
            bool useSimulatingCylinderWheels = !networked;

            ConfigureLighting();
            if (!networked)
            {
                CreateSimulationStepping();
                CreateWheelRoadFilter();
            }
            CreateTrack(
                physxScene, physxMaterial, asphalt, grass, white, red,
                useSimulatingCylinderWheels ? RoadCollisionGroup : PhysxCollisionGroups.DefaultGroup);
            KartBuildResult kart = CreateKart(
                vehiclePrefab,
                visualConfig,
                vehicleInterior,
                physxScene,
                physxMaterial,
                useSimulatingCylinderWheels);
            KartFollowCamera camera = CreateCamera(kart.VehicleRoot);
            if (networked)
            {
                CreateNetworkBootstrap(kart, camera);
            }

            NormalizePhysxReferences(scene, physxScene, physxMaterial);
            ValidateScene(kart);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, targetScenePath))
            {
                throw new InvalidOperationException(
                    $"Could not save the generated kart test scene to '{targetScenePath}'.");
            }
            AddSceneToBuildSettings(targetScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log(
                $"[KartTestSceneBuilder] Built {targetScenePath}. " +
                $"Visual {vehiclePrefab.name}, " +
                $"Wheel radius {kart.WheelRadius:F3} m, track {kart.TrackWidth:F3} m, " +
                $"wheelbase {kart.Wheelbase:F3} m, chassis half extents {kart.ChassisHalfExtents}.");

            if (openWhenDone)
            {
                Selection.activeGameObject = kart.VehicleRoot;
            }
            else if (preservePreviousScene)
            {
                SceneManager.SetActiveScene(previousScene);
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static void EnsureFolders()
        {
            EnsureFolder("Assets", "PACK");
            EnsureFolder("Assets/PACK", "KartTest");
            EnsureFolder(RootFolder, "Scripts");
            EnsureFolder(RootFolder, "Editor");
            EnsureFolder(RootFolder, "Scenes");
            EnsureFolder(RootFolder, "VehicleTuning");
            EnsureFolder(RootFolder, "Generated");
            EnsureFolder(GeneratedFolder, "Materials");
        }

        private static void EnsureFolder(string parent, string child)
        {
            string path = parent + "/" + child;
            if (!AssetDatabase.IsValidFolder(path))
            {
                AssetDatabase.CreateFolder(parent, child);
            }
        }

        private static KartVehicleVisualConfig GetOrCreateVehicleVisualConfig()
        {
            KartVehicleVisualConfig config =
                AssetDatabase.LoadAssetAtPath<KartVehicleVisualConfig>(VisualConfigPath);
            if (config != null)
            {
                return config;
            }

            GameObject defaultPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(DefaultVehiclePrefabPath);
            if (defaultPrefab == null)
            {
                throw new FileNotFoundException(
                    "The default modular racing car prefab was not imported at " +
                    DefaultVehiclePrefabPath);
            }

            config = ScriptableObject.CreateInstance<KartVehicleVisualConfig>();
            config.name = "Kart_VehicleVisual";
            config.vehiclePrefab = defaultPrefab;
            config.forwardAxis = KartVehicleForwardAxis.PositiveZ;
            config.uniformScale = 1.0f;
            config.generateSteeringWheelIfMissing = true;
            config.generatedSteeringWheelScale = 1.0f;
            AssetDatabase.CreateAsset(config, VisualConfigPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(
                VisualConfigPath,
                ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            return AssetDatabase.LoadAssetAtPath<KartVehicleVisualConfig>(VisualConfigPath);
        }

        private static T FindPackageAsset<T>(string name) where T : UnityEngine.Object
        {
            string[] guids = AssetDatabase.FindAssets(name + " t:" + typeof(T).Name);
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                T asset = AssetDatabase.LoadAssetAtPath<T>(path);
                if (asset != null && string.Equals(asset.name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return asset;
                }
            }
            return null;
        }

        private static PhysxScene GetOrCreateKartPhysxScene()
        {
            const string path = TuningFolder + "/Kart_PhysXScene.asset";
            PhysxScene scene = AssetDatabase.LoadAssetAtPath<PhysxScene>(path);
            if (scene != null)
            {
                return scene;
            }

            if (AssetDatabase.LoadMainAssetAtPath(path) != null)
            {
                AssetDatabase.DeleteAsset(path);
            }

            scene = ScriptableObject.CreateInstance<PhysxScene>();
            scene.name = "Kart_PhysXScene";
            SerializedObject serializedScene = new SerializedObject(scene);
            serializedScene.FindProperty("m_gravity").vector3Value = new Vector3(0.0f, -9.81f, 0.0f);
            serializedScene.FindProperty("m_useGpu").boolValue = false;
            SerializedProperty contactEvents = serializedScene.FindProperty("m_enableContactEvents");
            if (contactEvents != null) contactEvents.boolValue = false;
            serializedScene.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.CreateAsset(scene, path);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(
                path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            return AssetDatabase.LoadAssetAtPath<PhysxScene>(path);
        }

        private static PhysxMaterial GetOrCreateKartPhysxMaterial()
        {
            const string path = TuningFolder + "/Kart_PhysXMaterial.asset";
            PhysxMaterial material = AssetDatabase.LoadAssetAtPath<PhysxMaterial>(path);
            if (material != null)
            {
                return material;
            }

            if (AssetDatabase.LoadMainAssetAtPath(path) != null)
            {
                AssetDatabase.DeleteAsset(path);
            }

            material = ScriptableObject.CreateInstance<PhysxRigidMaterial>();
            material.name = "Kart_PhysXMaterial";
            SerializedObject serializedMaterial = new SerializedObject(material);
            serializedMaterial.FindProperty("m_staticFriction").floatValue = 0.2f;
            serializedMaterial.FindProperty("m_dynamicFriction").floatValue = 0.1f;
            serializedMaterial.FindProperty("m_restitution").floatValue = 0.2f;
            serializedMaterial.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.CreateAsset(material, path);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(
                path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            return AssetDatabase.LoadAssetAtPath<PhysxMaterial>(path);
        }

        private static Material GetOrCreateMaterial(string path, Color color, float metallic, float smoothness)
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }

            material.name = Path.GetFileNameWithoutExtension(path);
            material.color = color;
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static void ConfigureLighting()
        {
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.42f, 0.48f, 0.58f);
            RenderSettings.ambientEquatorColor = new Color(0.23f, 0.25f, 0.28f);
            RenderSettings.ambientGroundColor = new Color(0.09f, 0.1f, 0.08f);
            RenderSettings.fog = true;
            RenderSettings.fogColor = new Color(0.55f, 0.64f, 0.73f);
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 55.0f;
            RenderSettings.fogEndDistance = 105.0f;

            GameObject lightObject = new GameObject("Track_DirectionalLight");
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(1.0f, 0.94f, 0.82f);
            light.intensity = 1.25f;
            light.shadows = LightShadows.Soft;
            lightObject.transform.rotation = Quaternion.Euler(48.0f, -32.0f, 0.0f);
            RenderSettings.sun = light;
        }

        private static void CreateSimulationStepping()
        {
            GameObject simulation = new GameObject("PhysX_Simulation_Stepping");
            simulation.AddComponent<KartPhysxSimulationDriver>();
            simulation.AddComponent<PhysxResultFetcher>();
        }

        private static void CreateWheelRoadFilter()
        {
            // Single-player only: this scene builds simulating cylinder wheels and drives PhysX
            // directly, so it owns the wheel/road filter. The networked scene keeps non-simulating
            // wheels and lets UNDPWR's deterministic world own collision-group setup and teardown.
            // The table is process-global, so this is set once at scene load and reset on teardown.
            GameObject filter = new GameObject("Kart_Wheel_Road_Filter");
            KartWheelRoadFilter wheelFilter = filter.AddComponent<KartWheelRoadFilter>();
            wheelFilter.roadGroup = RoadCollisionGroup;
        }

        private static void CreateTrack(
            PhysxScene scene,
            PhysxMaterial physxMaterial,
            Material asphalt,
            Material grass,
            Material white,
            Material red,
            int groundGroup)
        {
            GameObject root = new GameObject("OvalTrack_Environment");

            GameObject ground = CreatePhysicalBox(
                "Track_Ground_PhysicsMesh",
                new Vector3(0.0f, -0.3f, 0.0f),
                Quaternion.identity,
                new Vector3(128.0f, 0.6f, 80.0f),
                grass,
                scene,
                physxMaterial,
                groundGroup);
            ground.transform.SetParent(root.transform, true);

            Mesh ovalMesh = CreateOrUpdateOvalMesh();
            GameObject road = new GameObject("Track_Asphalt_Oval_Mesh");
            road.transform.SetParent(root.transform, false);
            road.transform.localPosition = new Vector3(0.0f, 0.015f, 0.0f);
            road.AddComponent<MeshFilter>().sharedMesh = ovalMesh;
            road.AddComponent<MeshRenderer>().sharedMaterial = asphalt;

            CreateLaneMarkings(root.transform, white);
            CreateStartLine(root.transform, white);
            CreateBarriers(root.transform, scene, physxMaterial, red, white);
        }

        private static void EvaluateOvalCenterline(
            float normalizedDistance,
            out Vector3 center,
            out Vector3 tangent,
            out Vector3 outward)
        {
            float straight = TrackStraightHalfLength;
            float radius = TrackTurnRadius;
            float halfTurnLength = Mathf.PI * radius;
            float perimeter = 4.0f * straight + 2.0f * halfTurnLength;
            float distance = Mathf.Repeat(normalizedDistance, 1.0f) * perimeter;

            if (distance < straight)
            {
                center = new Vector3(distance, 0.0f, radius);
                tangent = Vector3.right;
            }
            else if (distance < straight + halfTurnLength)
            {
                float angle = (distance - straight) / radius;
                center = new Vector3(
                    straight + Mathf.Sin(angle) * radius,
                    0.0f,
                    Mathf.Cos(angle) * radius);
                tangent = new Vector3(Mathf.Cos(angle), 0.0f, -Mathf.Sin(angle));
            }
            else if (distance < 3.0f * straight + halfTurnLength)
            {
                float alongBottom = distance - straight - halfTurnLength;
                center = new Vector3(straight - alongBottom, 0.0f, -radius);
                tangent = Vector3.left;
            }
            else if (distance < 3.0f * straight + 2.0f * halfTurnLength)
            {
                float angle = Mathf.PI + (distance - 3.0f * straight - halfTurnLength) / radius;
                center = new Vector3(
                    -straight + Mathf.Sin(angle) * radius,
                    0.0f,
                    Mathf.Cos(angle) * radius);
                tangent = new Vector3(Mathf.Cos(angle), 0.0f, -Mathf.Sin(angle));
            }
            else
            {
                float alongTop = distance - 3.0f * straight - 2.0f * halfTurnLength;
                center = new Vector3(-straight + alongTop, 0.0f, radius);
                tangent = Vector3.right;
            }

            tangent.Normalize();
            outward = Vector3.Cross(tangent, Vector3.up).normalized;
        }

        private static Mesh CreateOrUpdateOvalMesh()
        {
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(OvalMeshPath);
            if (mesh == null)
            {
                string sourcePath = AssetDatabase.LoadAssetAtPath<Mesh>(IntermediateOvalMeshPath) != null
                    ? IntermediateOvalMeshPath
                    : LegacyRingMeshPath;
                if (AssetDatabase.LoadAssetAtPath<Mesh>(sourcePath) != null)
                {
                    string moveError = AssetDatabase.MoveAsset(sourcePath, OvalMeshPath);
                    if (!string.IsNullOrEmpty(moveError))
                    {
                        throw new InvalidOperationException("Could not rename the generated track mesh: " + moveError);
                    }
                    mesh = AssetDatabase.LoadAssetAtPath<Mesh>(OvalMeshPath);
                }
            }

            bool isNew = mesh == null;
            if (isNew)
            {
                mesh = new Mesh();
                mesh.name = "KartTrackOval_Mesh";
            }
            else
            {
                mesh.Clear();
                mesh.name = "KartTrackOval_Mesh";
            }

            Vector3[] vertices = new Vector3[(TrackSegments + 1) * 2];
            Vector2[] uvs = new Vector2[vertices.Length];
            int[] triangles = new int[TrackSegments * 6];

            for (int i = 0; i <= TrackSegments; ++i)
            {
                float t = (float)i / TrackSegments;
                EvaluateOvalCenterline(t, out Vector3 center, out _, out Vector3 outward);
                vertices[i * 2] = center - outward * (TrackWidth * 0.5f);
                vertices[i * 2 + 1] = center + outward * (TrackWidth * 0.5f);
                uvs[i * 2] = new Vector2(0.0f, t * 18.0f);
                uvs[i * 2 + 1] = new Vector2(1.0f, t * 18.0f);

                if (i == TrackSegments) continue;
                int triangle = i * 6;
                int inner0 = i * 2;
                int outer0 = inner0 + 1;
                int inner1 = inner0 + 2;
                int outer1 = inner0 + 3;
                triangles[triangle] = inner0;
                triangles[triangle + 1] = outer0;
                triangles[triangle + 2] = outer1;
                triangles[triangle + 3] = inner0;
                triangles[triangle + 4] = outer1;
                triangles[triangle + 5] = inner1;
            }

            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();

            if (isNew)
            {
                AssetDatabase.CreateAsset(mesh, OvalMeshPath);
            }
            else
            {
                EditorUtility.SetDirty(mesh);
            }
            return mesh;
        }

        private static void CreateLaneMarkings(Transform parent, Material material)
        {
            const int dashCount = 48;
            for (int i = 0; i < dashCount; ++i)
            {
                float t = ((float)i + 0.5f) / dashCount;
                EvaluateOvalCenterline(t, out Vector3 center, out Vector3 tangent, out _);
                GameObject dash = CreateVisualBox(
                    $"Track_Centerline_Dash_{i:00}_Mesh",
                    center + Vector3.up * 0.035f,
                    Quaternion.LookRotation(tangent, Vector3.up),
                    new Vector3(0.12f, 0.025f, 1.75f),
                    material);
                dash.transform.SetParent(parent, true);
            }
        }

        private static void CreateStartLine(Transform parent, Material material)
        {
            const int tileCount = 10;
            float tileLength = TrackWidth / tileCount;
            EvaluateOvalCenterline(0.0f, out Vector3 center, out _, out Vector3 outward);
            for (int i = 0; i < tileCount; ++i)
            {
                float offset = -TrackWidth * 0.5f + (i + 0.5f) * tileLength;
                GameObject tile = CreateVisualBox(
                    $"Track_StartLine_Tile_{i:00}_Mesh",
                    center + outward * offset + Vector3.up * 0.045f,
                    Quaternion.LookRotation(outward, Vector3.up),
                    new Vector3(0.38f, 0.025f, tileLength * 0.92f),
                    material);
                tile.transform.SetParent(parent, true);
            }
        }

        private static void CreateBarriers(
            Transform parent,
            PhysxScene scene,
            PhysxMaterial physxMaterial,
            Material red,
            Material white)
        {
            float barrierOffset = TrackWidth * 0.5f + 0.35f;

            for (int i = 0; i < TrackSegments; ++i)
            {
                float t0 = (float)i / TrackSegments;
                float t1 = (float)(i + 1) / TrackSegments;
                float middle = ((float)i + 0.5f) / TrackSegments;
                EvaluateOvalCenterline(t0, out Vector3 center0, out _, out Vector3 outward0);
                EvaluateOvalCenterline(t1, out Vector3 center1, out _, out Vector3 outward1);
                EvaluateOvalCenterline(middle, out Vector3 center, out Vector3 tangent, out Vector3 outward);

                Vector3 inner0 = center0 - outward0 * barrierOffset;
                Vector3 inner1 = center1 - outward1 * barrierOffset;
                Vector3 outer0 = center0 + outward0 * barrierOffset;
                Vector3 outer1 = center1 + outward1 * barrierOffset;
                float innerLength = Vector3.Distance(inner0, inner1) * 1.04f;
                float outerLength = Vector3.Distance(outer0, outer1) * 1.04f;
                Quaternion rotation = Quaternion.LookRotation(tangent, Vector3.up);
                Material segmentMaterial = (i / 2) % 2 == 0 ? red : white;

                GameObject inner = CreatePhysicalBox(
                    $"Track_InnerBarrier_{i:00}_PhysicsMesh",
                    center - outward * barrierOffset + Vector3.up * 0.28f,
                    rotation,
                    new Vector3(0.34f, 0.56f, innerLength),
                    segmentMaterial,
                    scene,
                    physxMaterial);
                inner.transform.SetParent(parent, true);

                GameObject outer = CreatePhysicalBox(
                    $"Track_OuterBarrier_{i:00}_PhysicsMesh",
                    center + outward * barrierOffset + Vector3.up * 0.28f,
                    rotation,
                    new Vector3(0.34f, 0.56f, outerLength),
                    segmentMaterial,
                    scene,
                    physxMaterial);
                outer.transform.SetParent(parent, true);
            }
        }

        private static GameObject CreateVisualBox(
            string name,
            Vector3 position,
            Quaternion rotation,
            Vector3 size,
            Material material)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            UnityEngine.Object.DestroyImmediate(box.GetComponent<Collider>());
            box.transform.SetPositionAndRotation(position, rotation);
            box.transform.localScale = size;
            box.GetComponent<MeshRenderer>().sharedMaterial = material;
            return box;
        }

        private static GameObject CreatePhysicalBox(
            string name,
            Vector3 position,
            Quaternion rotation,
            Vector3 size,
            Material visualMaterial,
            PhysxScene scene,
            PhysxMaterial physxMaterial,
            int collisionGroup = PhysxCollisionGroups.DefaultGroup)
        {
            GameObject box = CreateVisualBox(name, position, rotation, size, visualMaterial);
            box.SetActive(false);
            PhysxBoxGeometry geometry = box.AddComponent<PhysxBoxGeometry>();
            geometry.Size = size;
            PhysxShape shape = box.AddComponent<PhysxShape>();
            shape.Material = physxMaterial;
            // Set the group before the actor activates and creates the native shape; the shape reads
            // its filter data once at creation and rejects a later change.
            shape.CollisionGroup = collisionGroup;
            PhysxStaticRigidActor actor = box.AddComponent<PhysxStaticRigidActor>();
            actor.Scene = scene;
            box.SetActive(true);
            return box;
        }

        private static KartBuildResult CreateKart(
            GameObject vehiclePrefab,
            KartVehicleVisualConfig visualConfig,
            Material vehicleInteriorMaterial,
            PhysxScene scene,
            PhysxMaterial physxMaterial,
            bool useSimulatingCylinderWheels)
        {
            GameObject vehicleRoot = new GameObject("Kart_PhysX_Vehicle");
            vehicleRoot.SetActive(false);

            GameObject visualRoot = PrefabUtility.InstantiatePrefab(vehiclePrefab) as GameObject;
            if (visualRoot == null)
            {
                throw new InvalidOperationException(
                    "Could not instantiate vehicle prefab " + AssetDatabase.GetAssetPath(vehiclePrefab));
            }
            PrefabUtility.UnpackPrefabInstance(visualRoot, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            visualRoot.name = "Kart_Visual_" + vehiclePrefab.name;
            visualRoot.transform.SetParent(vehicleRoot.transform, false);
            visualRoot.transform.localPosition = Vector3.zero;
            visualRoot.transform.localRotation = Quaternion.identity;
            visualRoot.transform.localScale *= Mathf.Max(0.01f, visualConfig.uniformScale);

            Transform[] wheelMeshes = FindWheelMeshes(visualRoot.transform, visualConfig);
            if (wheelMeshes.Any(wheel => wheel == null))
            {
                string missing = string.Join(", ", WheelRoleNames
                    .Where((name, index) => wheelMeshes[index] == null));
                throw new InvalidOperationException(
                    $"Vehicle prefab '{vehiclePrefab.name}' is missing wheel objects for: {missing}. " +
                    $"Expected names ending in Wheel_FL/FR/RL/RR, or set overrides in '{VisualConfigPath}'.");
            }
            if (wheelMeshes.Distinct().Count() != 4)
            {
                throw new InvalidOperationException(
                    $"Vehicle prefab '{vehiclePrefab.name}' did not resolve to four distinct wheel objects.");
            }

            Transform steeringWheelMesh = FindSteeringWheel(visualRoot.transform, visualConfig);

            // A named locator is the most reliable way to describe an angled steering
            // column. Its local +Z axis should point out of the steering wheel toward
            // the driver. Prefabs without a separate steering-wheel mesh get a small
            // generated low-poly wheel that follows the same animation path.
            Transform steeringAxisLocator = FindDescendant(visualRoot.transform, "steering_wheel_axis")
                ?? FindDescendant(visualRoot.transform, "steering_axis");
            Transform steeringColumnCover = FindDescendant(visualRoot.transform, "steering_column_cover");
            Transform vehicleForwardLocator = FindDescendant(visualRoot.transform, "vehicle_forward_axis")
                ?? FindDescendant(visualRoot.transform, "vehicle_forward");
            Transform rearSpoiler = FindDescendantContaining(visualRoot.transform, "spoiler");

            OrientModelForward(
                vehicleRoot.transform,
                visualRoot.transform,
                wheelMeshes,
                visualConfig,
                vehicleForwardLocator,
                steeringWheelMesh,
                rearSpoiler);
            wheelMeshes = SortWheelMeshesByPosition(vehicleRoot.transform, wheelMeshes);
            CenterModelOnBody(vehicleRoot.transform, visualRoot.transform, wheelMeshes, steeringWheelMesh);

            Vector3[] wheelCenters = wheelMeshes
                .Select(wheel => vehicleRoot.transform.InverseTransformPoint(GetRendererBounds(wheel).center))
                .ToArray();
            float wheelRadius = wheelMeshes.Average(GetWheelRadius);
            float wheelHalfWidth = wheelMeshes.Average(GetWheelHalfWidth);
            float wheelbase = Mathf.Abs((wheelCenters[0].z + wheelCenters[1].z) * 0.5f
                - (wheelCenters[2].z + wheelCenters[3].z) * 0.5f);
            float trackWidth = 0.5f * (
                Mathf.Abs(wheelCenters[0].x - wheelCenters[1].x)
                + Mathf.Abs(wheelCenters[2].x - wheelCenters[3].x));

            Debug.Log(
                "[KartTestSceneBuilder] Imported wheel centers: " +
                string.Join(", ", wheelCenters.Select((center, index) =>
                    $"{WheelRoleNames[index]}={center}")));

            Bounds bodyBounds = GetBodyBounds(visualRoot.transform, wheelMeshes, steeringWheelMesh);
            if (steeringWheelMesh == null)
            {
                if (!visualConfig.generateSteeringWheelIfMissing)
                {
                    throw new InvalidOperationException(
                        $"Vehicle prefab '{vehiclePrefab.name}' has no separate steering-wheel mesh. " +
                        $"Assign its name in '{VisualConfigPath}' or enable the generated fallback.");
                }

                steeringWheelMesh = CreateGeneratedSteeringWheel(
                    visualRoot.transform,
                    bodyBounds,
                    wheelCenters,
                    wheelRadius,
                    trackWidth,
                    visualConfig,
                    vehicleInteriorMaterial);
                Debug.Log(
                    $"[KartTestSceneBuilder] '{vehiclePrefab.name}' has no separate steering-wheel mesh; " +
                    "created Kart_SteeringWheel_Generated_Mesh.");
            }

            Vector3 chassisHalfExtents = new Vector3(
                Mathf.Max(wheelRadius * 0.75f, Mathf.Min(bodyBounds.extents.x * 0.82f, trackWidth * 0.44f)),
                Mathf.Max(wheelRadius * 0.38f, bodyBounds.extents.y * 0.55f),
                Mathf.Max(wheelRadius, Mathf.Min(bodyBounds.extents.z * 0.78f, wheelbase * 0.62f)));

            PhysxVehicleWheel wheelAsset = GetOrCreateWheelAsset(wheelRadius, wheelHalfWidth);
            PhysxVehicleTire tireAsset = GetOrCreateTireAsset();
            PhysxVehicleSuspension suspensionAsset = GetOrCreateSuspensionAsset();
            PhysxVehicleEngine engineAsset = GetOrCreateEngineAsset();
            PhysxVehicleGearbox gearboxAsset = GetOrCreateGearboxAsset();
            PhysxVehicleAutobox autoboxAsset = GetOrCreateAutoboxAsset();
            PhysxVehicleClutch clutchAsset = GetOrCreateClutchAsset();

            RenameBodyMeshes(visualRoot.transform);
            Transform steeringPivot = CreateSteeringWheelPivot(
                visualRoot.transform,
                steeringWheelMesh,
                steeringAxisLocator,
                steeringColumnCover,
                visualConfig.steeringWheelAxisLocal,
                out Vector3 steeringAxis);

            PhysxVehicleWheelAttachment[] attachments = new PhysxVehicleWheelAttachment[4];
            for (int i = 0; i < wheelMeshes.Length; ++i)
            {
                attachments[i] = CreateWheelAttachment(
                    vehicleRoot.transform,
                    wheelMeshes[i],
                    wheelCenters[i],
                    WheelRoleNames[i],
                    i < 2 ? 0 : 1,
                    i % 2,
                    i < 2,
                    i >= 2,
                    i >= 2,
                    wheelAsset,
                    tireAsset,
                    suspensionAsset,
                    useSimulatingCylinderWheels);
            }

            PhysxBoxGeometry chassisGeometry = vehicleRoot.AddComponent<PhysxBoxGeometry>();
            chassisGeometry.Size = chassisHalfExtents * 2.0f;

            PhysxVehicle vehicle = vehicleRoot.AddComponent<PhysxVehicle>();
            vehicle.Scene = scene;
            vehicle.chassisMaterial = physxMaterial;
            vehicle.chassisGeometry = chassisGeometry;
            vehicle.driveType = PhysxVehicle.VehicleDriveType.Engine;
            vehicle.differentialType = PxVehicleDifferentialType.eMULTIWHEEL;
            vehicle.useDirectWheelControl = false;
            vehicle.mass = 185.0f;
            vehicle.boxHalfExtents = chassisHalfExtents;
            KartNativeAdapter.ConfigureChassis(vehicle);
            // The normalized vehicle artwork faces root-local +Z. Use +X for the
            // lateral axis so the PhysX frame remains right-handed and forward
            // gears propel the car in the same direction as its bodywork.
            vehicle.longitudinalAxis = PxVehicleAxes.ePosZ;
            vehicle.lateralAxis = PxVehicleAxes.ePosX;
            vehicle.verticalAxis = PxVehicleAxes.ePosY;
            vehicle.maxBrakeTorque = new KartTune(new KartStats()).BrakeTorque;
            vehicle.maxHandbrakeTorque = 1200.0f;
            vehicle.maxSteerAngle = 29.0f;
            // Canonical parity setup steers without Ackermann so standalone matches the canonical
            // prefab and the Isaac reference (ackermann off, RWD, front steering).
            vehicle.ackermannEnabled = false;
            vehicle.ackermannStrength = 0.0f;
            vehicle.engine = engineAsset;
            vehicle.gearbox = gearboxAsset;
            vehicle.autobox = autoboxAsset;
            vehicle.clutch = clutchAsset;

            float averageWheelY = wheelCenters.Average(center => center.y);
            float spawnHeight = wheelRadius - averageWheelY + 0.08f;
            EvaluateOvalCenterline(0.0f, out Vector3 startCenter, out Vector3 startTangent, out _);
            Vector3 spawnPosition = startCenter + Vector3.up * spawnHeight;
            Quaternion spawnRotation = Quaternion.LookRotation(startTangent, Vector3.up);
            Vector3 spawnEuler = spawnRotation.eulerAngles;
            vehicleRoot.transform.SetPositionAndRotation(spawnPosition, spawnRotation);

            KartTestController controller = vehicleRoot.AddComponent<KartTestController>();
            controller.vehicle = vehicle;
            controller.steeringWheelPivot = steeringPivot;
            controller.steeringWheelAxisLocal = steeringAxis;
            controller.steeringWheelDegrees = 210.0f;
            controller.resetPosition = spawnPosition;
            controller.resetEulerAngles = spawnEuler;

            vehicleRoot.SetActive(true);

            return new KartBuildResult
            {
                VehicleRoot = vehicleRoot,
                Vehicle = vehicle,
                Controller = controller,
                Attachments = attachments,
                WheelRadius = wheelRadius,
                Wheelbase = wheelbase,
                TrackWidth = trackWidth,
                ChassisHalfExtents = chassisHalfExtents
            };
        }

        private static void OrientModelForward(
            Transform vehicle,
            Transform visualRoot,
            Transform[] wheels,
            KartVehicleVisualConfig visualConfig,
            Transform forwardLocator,
            Transform steeringWheel,
            Transform rearSpoiler)
        {
            Vector3 sourceForward;
            string source;
            if (visualConfig.TryGetForwardVector(out Vector3 configuredForward))
            {
                sourceForward = vehicle.InverseTransformDirection(
                    visualRoot.TransformDirection(configuredForward));
                source = $"visual config ({visualConfig.forwardAxis})";
            }
            else if (forwardLocator != null)
            {
                sourceForward = vehicle.InverseTransformDirection(forwardLocator.forward);
                source = forwardLocator.name + " local +Z";
            }
            else if (rearSpoiler != null && steeringWheel != null)
            {
                Vector3 steeringCenter = vehicle.InverseTransformPoint(GetRendererBounds(steeringWheel).center);
                Vector3 spoilerCenter = vehicle.InverseTransformPoint(GetRendererBounds(rearSpoiler).center);
                sourceForward = steeringCenter - spoilerCenter;
                source = "steering_wheel to spoiler geometry";
            }
            else
            {
                Vector3 namedFront = 0.5f * (
                    vehicle.InverseTransformPoint(GetRendererBounds(wheels[0]).center)
                    + vehicle.InverseTransformPoint(GetRendererBounds(wheels[1]).center));
                Vector3 namedRear = 0.5f * (
                    vehicle.InverseTransformPoint(GetRendererBounds(wheels[2]).center)
                    + vehicle.InverseTransformPoint(GetRendererBounds(wheels[3]).center));
                sourceForward = namedFront - namedRear;
                source = "front/rear wheel names";
            }

            sourceForward = Vector3.ProjectOnPlane(sourceForward, Vector3.up);
            if (sourceForward.sqrMagnitude < 1e-6f)
            {
                throw new InvalidOperationException("Vehicle model does not define a usable forward axis.");
            }

            Quaternion forwardCorrection = Quaternion.FromToRotation(sourceForward.normalized, Vector3.forward);
            visualRoot.localRotation = forwardCorrection * visualRoot.localRotation;
            Debug.Log($"[KartTestSceneBuilder] Vehicle forward resolved from {source}.");
        }

        private static Transform[] SortWheelMeshesByPosition(Transform vehicle, Transform[] wheels)
        {
            Transform[] frontToRear = wheels
                .OrderByDescending(wheel =>
                    vehicle.InverseTransformPoint(GetRendererBounds(wheel).center).z)
                .ToArray();
            Transform[] front = frontToRear.Take(2)
                .OrderBy(wheel => vehicle.InverseTransformPoint(GetRendererBounds(wheel).center).x)
                .ToArray();
            Transform[] rear = frontToRear.Skip(2)
                .OrderBy(wheel => vehicle.InverseTransformPoint(GetRendererBounds(wheel).center).x)
                .ToArray();
            return front.Concat(rear).ToArray();
        }

        private static void CenterModelOnBody(
            Transform vehicle,
            Transform visualRoot,
            Transform[] wheels,
            Transform steeringWheel)
        {
            Bounds bodyBounds = GetBodyBounds(visualRoot, wheels, steeringWheel);
            Vector3 centerInVehicle = vehicle.InverseTransformPoint(bodyBounds.center);
            visualRoot.localPosition -= centerInVehicle;
        }

        private static Bounds GetBodyBounds(Transform visualRoot, Transform[] wheels, Transform steeringWheel)
        {
            Renderer[] renderers = visualRoot.GetComponentsInChildren<Renderer>(true);
            bool hasBounds = false;
            Bounds bounds = default;
            foreach (Renderer renderer in renderers)
            {
                if (wheels.Any(wheel => renderer.transform == wheel || renderer.transform.IsChildOf(wheel))
                    || (steeringWheel != null
                        && (renderer.transform == steeringWheel
                            || renderer.transform.IsChildOf(steeringWheel))))
                {
                    continue;
                }

                if (!hasBounds)
                {
                    bounds = renderer.bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }

            if (!hasBounds)
            {
                throw new InvalidOperationException("The vehicle model contains no non-wheel body renderers.");
            }
            return bounds;
        }

        private static Bounds GetRendererBounds(Transform root)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
            {
                throw new InvalidOperationException("No renderer found under " + root.name);
            }
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; ++i)
            {
                bounds.Encapsulate(renderers[i].bounds);
            }
            return bounds;
        }

        private static float GetWheelRadius(Transform wheel)
        {
            Vector3 size = GetRendererBounds(wheel).size;
            float[] axes = { size.x, size.y, size.z };
            Array.Sort(axes);
            return 0.25f * (axes[1] + axes[2]);
        }

        private static float GetWheelHalfWidth(Transform wheel)
        {
            Vector3 size = GetRendererBounds(wheel).size;
            return 0.5f * Mathf.Min(size.x, Mathf.Min(size.y, size.z));
        }

        private static Transform[] FindWheelMeshes(
            Transform visualRoot,
            KartVehicleVisualConfig visualConfig)
        {
            Transform[] allTransforms = visualRoot.GetComponentsInChildren<Transform>(true);
            Transform[] wheels = new Transform[4];
            for (int roleIndex = 0; roleIndex < wheels.Length; ++roleIndex)
            {
                string overrideName = visualConfig.GetWheelNameOverride(roleIndex);
                if (!string.IsNullOrWhiteSpace(overrideName))
                {
                    wheels[roleIndex] = FindDescendant(visualRoot, overrideName.Trim());
                    continue;
                }

                foreach (string legacyName in LegacyWheelNames[roleIndex])
                {
                    wheels[roleIndex] = FindDescendant(visualRoot, legacyName);
                    if (wheels[roleIndex] != null)
                    {
                        break;
                    }
                }

                if (wheels[roleIndex] == null)
                {
                    string suffix = WheelRoleSuffixes[roleIndex];
                    wheels[roleIndex] = allTransforms.FirstOrDefault(transform =>
                        NormalizeObjectName(transform.name).EndsWith(
                            suffix,
                            StringComparison.OrdinalIgnoreCase));
                }
            }
            return wheels;
        }

        private static Transform FindSteeringWheel(
            Transform visualRoot,
            KartVehicleVisualConfig visualConfig)
        {
            if (!string.IsNullOrWhiteSpace(visualConfig.steeringWheelName))
            {
                Transform configured = FindDescendant(
                    visualRoot,
                    visualConfig.steeringWheelName.Trim());
                if (configured == null)
                {
                    throw new InvalidOperationException(
                        $"Configured steering-wheel object '{visualConfig.steeringWheelName}' " +
                        $"was not found under '{visualRoot.name}'.");
                }
                return configured;
            }

            return visualRoot.GetComponentsInChildren<Transform>(true)
                .FirstOrDefault(transform =>
                {
                    string normalized = NormalizeObjectName(transform.name);
                    return (normalized.Contains("steeringwheel") || normalized.Contains("steerwheel"))
                        && transform.GetComponentInChildren<Renderer>(true) != null;
                });
        }

        private static string NormalizeObjectName(string value)
        {
            return new string(value
                .Where(char.IsLetterOrDigit)
                .Select(char.ToLowerInvariant)
                .ToArray());
        }

        private static Transform FindDescendantContaining(Transform root, string token)
        {
            string normalizedToken = NormalizeObjectName(token);
            return root.GetComponentsInChildren<Transform>(true).FirstOrDefault(transform =>
                NormalizeObjectName(transform.name).Contains(normalizedToken));
        }

        private static Transform CreateGeneratedSteeringWheel(
            Transform visualRoot,
            Bounds bodyBounds,
            Vector3[] wheelCenters,
            float wheelRadius,
            float trackWidth,
            KartVehicleVisualConfig visualConfig,
            Material material)
        {
            Transform vehicle = visualRoot.parent;
            Renderer[] driverRenderers = visualRoot.GetComponentsInChildren<Renderer>(true)
                .Where(renderer => renderer.GetComponentsInParent<Transform>(true)
                    .Any(transform => NormalizeObjectName(transform.name).Contains("racer")))
                .ToArray();

            bool hasDriver = driverRenderers.Length > 0;
            Bounds driverBounds = default;
            if (hasDriver)
            {
                driverBounds = driverRenderers[0].bounds;
                for (int i = 1; i < driverRenderers.Length; ++i)
                {
                    driverBounds.Encapsulate(driverRenderers[i].bounds);
                }
            }

            Vector3 bodyCenter = vehicle.InverseTransformPoint(bodyBounds.center);
            Vector3 bodyMin = vehicle.InverseTransformPoint(bodyBounds.min);
            Vector3 bodyMax = vehicle.InverseTransformPoint(bodyBounds.max);
            Vector3 driverCenter = hasDriver
                ? vehicle.InverseTransformPoint(driverBounds.center)
                : new Vector3(bodyCenter.x, Mathf.Lerp(bodyMin.y, bodyMax.y, 0.7f), bodyCenter.z);
            Vector3 driverMin = hasDriver
                ? vehicle.InverseTransformPoint(driverBounds.min)
                : bodyMin;
            Vector3 driverMax = hasDriver
                ? vehicle.InverseTransformPoint(driverBounds.max)
                : bodyMax;

            float radius = Mathf.Max(
                0.11f,
                Mathf.Min(wheelRadius * 0.72f, trackWidth * 0.14f));
            radius *= Mathf.Max(0.1f, visualConfig.generatedSteeringWheelScale);

            float frontAxleZ = 0.5f * (wheelCenters[0].z + wheelCenters[1].z);
            float rearAxleZ = 0.5f * (wheelCenters[2].z + wheelCenters[3].z);
            float forwardDirection = Mathf.Sign(frontAxleZ - rearAxleZ);
            Vector3 localPosition = new Vector3(
                driverCenter.x,
                Mathf.Lerp(driverMin.y, driverMax.y, 0.38f),
                driverCenter.z + forwardDirection * Mathf.Max(radius * 1.35f, 0.22f));
            localPosition += visualConfig.generatedSteeringWheelOffset;

            Vector3 axisTowardDriver = driverCenter - localPosition;
            if (axisTowardDriver.sqrMagnitude < 1e-5f)
            {
                axisTowardDriver = new Vector3(0.0f, 0.4f, -forwardDirection);
            }

            GameObject steeringWheel = new GameObject("Kart_SteeringWheel_Generated_Mesh");
            steeringWheel.transform.SetParent(visualRoot, true);
            steeringWheel.transform.SetPositionAndRotation(
                vehicle.TransformPoint(localPosition),
                vehicle.rotation * Quaternion.LookRotation(axisTowardDriver.normalized, Vector3.up));
            float visualScale = Mathf.Max(0.0001f, visualRoot.lossyScale.x);
            steeringWheel.transform.localScale = Vector3.one * (radius / 0.48f / visualScale);
            steeringWheel.AddComponent<MeshFilter>().sharedMesh = GetOrCreateSteeringWheelMesh();
            steeringWheel.AddComponent<MeshRenderer>().sharedMaterial = material;
            return steeringWheel.transform;
        }

        private static Mesh GetOrCreateSteeringWheelMesh()
        {
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(SteeringWheelMeshPath);
            if (mesh != null)
            {
                return mesh;
            }

            const int ringSegments = 24;
            const int tubeSegments = 8;
            const float majorRadius = 0.42f;
            const float tubeRadius = 0.06f;
            List<Vector3> vertices = new List<Vector3>();
            List<int> triangles = new List<int>();

            for (int ring = 0; ring < ringSegments; ++ring)
            {
                float ringAngle = ring * Mathf.PI * 2.0f / ringSegments;
                Vector3 radial = new Vector3(Mathf.Cos(ringAngle), Mathf.Sin(ringAngle), 0.0f);
                Vector3 center = radial * majorRadius;
                for (int tube = 0; tube < tubeSegments; ++tube)
                {
                    float tubeAngle = tube * Mathf.PI * 2.0f / tubeSegments;
                    Vector3 normal = radial * Mathf.Cos(tubeAngle) + Vector3.forward * Mathf.Sin(tubeAngle);
                    vertices.Add(center + normal * tubeRadius);
                }
            }

            for (int ring = 0; ring < ringSegments; ++ring)
            {
                int nextRing = (ring + 1) % ringSegments;
                for (int tube = 0; tube < tubeSegments; ++tube)
                {
                    int nextTube = (tube + 1) % tubeSegments;
                    int a = ring * tubeSegments + tube;
                    int b = nextRing * tubeSegments + tube;
                    int c = nextRing * tubeSegments + nextTube;
                    int d = ring * tubeSegments + nextTube;
                    triangles.Add(a);
                    triangles.Add(b);
                    triangles.Add(c);
                    triangles.Add(a);
                    triangles.Add(c);
                    triangles.Add(d);
                }
            }

            AddSteeringWheelSpoke(vertices, triangles, 90.0f);
            AddSteeringWheelSpoke(vertices, triangles, 210.0f);
            AddSteeringWheelSpoke(vertices, triangles, 330.0f);

            mesh = new Mesh { name = "KartSteeringWheel_Mesh" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, SteeringWheelMeshPath);
            return mesh;
        }

        private static void AddSteeringWheelSpoke(
            List<Vector3> vertices,
            List<int> triangles,
            float angleDegrees)
        {
            float angle = angleDegrees * Mathf.Deg2Rad;
            Vector3 along = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0.0f);
            Vector3 across = new Vector3(-along.y, along.x, 0.0f);
            Vector3 center = along * 0.2f;
            Vector3 halfAlong = along * 0.18f;
            Vector3 halfAcross = across * 0.026f;
            Vector3 halfDepth = Vector3.forward * 0.026f;
            int start = vertices.Count;

            vertices.Add(center - halfAlong - halfAcross - halfDepth);
            vertices.Add(center + halfAlong - halfAcross - halfDepth);
            vertices.Add(center + halfAlong + halfAcross - halfDepth);
            vertices.Add(center - halfAlong + halfAcross - halfDepth);
            vertices.Add(center - halfAlong - halfAcross + halfDepth);
            vertices.Add(center + halfAlong - halfAcross + halfDepth);
            vertices.Add(center + halfAlong + halfAcross + halfDepth);
            vertices.Add(center - halfAlong + halfAcross + halfDepth);

            int[] boxTriangles =
            {
                0, 2, 1, 0, 3, 2,
                4, 5, 6, 4, 6, 7,
                0, 1, 5, 0, 5, 4,
                1, 2, 6, 1, 6, 5,
                2, 3, 7, 2, 7, 6,
                3, 0, 4, 3, 4, 7
            };
            triangles.AddRange(boxTriangles.Select(index => start + index));
        }

        private static void RenameBodyMeshes(Transform visualRoot)
        {
            RenameIfFound(visualRoot, "chassis", "Kart_Chassis_Mesh");
            RenameIfFound(visualRoot, "fender", "Kart_Fender_Mesh");
            RenameIfFound(visualRoot, "model_part19", "Kart_Body_Detail_Mesh");
            RenameIfFound(visualRoot, "seat", "Kart_Seat_Mesh");
            RenameIfFound(visualRoot, "spoiler", "Kart_Rear_Spoiler_Mesh");
            RenameIfFound(visualRoot, "steering_column_cover", "Kart_Steering_Column_Cover_Mesh");
        }

        private static void RenameIfFound(Transform root, string sourceName, string destinationName)
        {
            Transform transform = FindDescendant(root, sourceName);
            if (transform != null)
            {
                transform.name = destinationName;
            }
        }

        private static Transform CreateSteeringWheelPivot(
            Transform visualRoot,
            Transform steeringWheelMesh,
            Transform steeringAxisLocator,
            Transform steeringColumnCover,
            Vector3 configuredLocalAxis,
            out Vector3 rotationAxis)
        {
            Vector3 worldPosition = GetRendererBounds(steeringWheelMesh).center;
            Quaternion worldRotation = steeringWheelMesh.rotation;

            Vector3 worldAxis;
            if (configuredLocalAxis.sqrMagnitude > 1e-6f)
            {
                worldAxis = steeringWheelMesh.TransformDirection(configuredLocalAxis.normalized);
            }
            else if (steeringAxisLocator != null)
            {
                worldAxis = steeringAxisLocator.forward;
            }
            else if (steeringColumnCover != null)
            {
                worldAxis = worldPosition - GetRendererBounds(steeringColumnCover).center;
            }
            else
            {
                worldAxis = steeringWheelMesh.TransformDirection(FindThinnestMeshAxis(steeringWheelMesh));
            }

            if (worldAxis.sqrMagnitude < 1e-6f)
            {
                worldAxis = steeringWheelMesh.forward;
            }

            GameObject pivotObject = new GameObject("Kart_SteeringWheel_VisualPivot");
            Transform pivot = pivotObject.transform;
            pivot.SetParent(visualRoot, true);
            pivot.SetPositionAndRotation(worldPosition, worldRotation);
            rotationAxis = pivot.InverseTransformDirection(worldAxis.normalized).normalized;
            steeringWheelMesh.SetParent(pivot, true);
            steeringWheelMesh.name = "Kart_SteeringWheel_Mesh";
            Debug.Log($"[KartTestSceneBuilder] Steering wheel axis (pivot local): {rotationAxis}");
            return pivot;
        }

        private static Vector3 FindThinnestMeshAxis(Transform root)
        {
            MeshFilter meshFilter = root.GetComponentInChildren<MeshFilter>(true);
            if (meshFilter == null || meshFilter.sharedMesh == null)
            {
                return Vector3.forward;
            }

            Vector3 size = meshFilter.sharedMesh.bounds.size;
            if (size.x <= size.y && size.x <= size.z) return Vector3.right;
            if (size.y <= size.x && size.y <= size.z) return Vector3.up;
            return Vector3.forward;
        }

        private static PhysxVehicleWheelAttachment CreateWheelAttachment(
            Transform vehicleRoot,
            Transform wheelMesh,
            Vector3 center,
            string role,
            int axle,
            int indexInAxle,
            bool steering,
            bool driven,
            bool handbrake,
            PhysxVehicleWheel wheelAsset,
            PhysxVehicleTire tireAsset,
            PhysxVehicleSuspension suspensionAsset,
            bool useSimulatingCylinderWheels)
        {
            GameObject pivotObject = new GameObject($"Kart_Wheel_{role}_PhysicsPivot");
            Transform pivot = pivotObject.transform;
            pivot.SetParent(vehicleRoot, false);
            pivot.localPosition = center;
            pivot.localRotation = Quaternion.identity;

            GameObject alignmentObject = new GameObject($"Kart_Wheel_{role}_VisualAlignment");
            Transform alignment = alignmentObject.transform;
            alignment.SetParent(pivot, false);
            wheelMesh.SetParent(alignment, true);
            wheelMesh.name = $"Kart_Wheel_{role}_Mesh";

            PhysxVehicleWheelAttachment attachment = pivotObject.AddComponent<PhysxVehicleWheelAttachment>();
            attachment.wheel = wheelAsset;
            attachment.tire = tireAsset;
            attachment.suspension = suspensionAsset;
            attachment.axle = axle;
            attachment.indexInAxle = indexInAxle;
            attachment.isSteering = steering;
            attachment.isDriven = driven;
            attachment.isHandbrake = handbrake;
            attachment.travelDirectionLocal = Vector3.down;
            attachment.wheelVisual = pivot;
            if (useSimulatingCylinderWheels)
            {
                // Exercise the true-cylinder wheel path: a cylinder does not chatter as it spins the
                // way the cooked prism's facets do. It simulates, so it must be filtered off the
                // drivable surface (KartWheelRoadFilter disables WheelCollisionGroup vs
                // RoadCollisionGroup) while still colliding with barriers and other obstacles left in
                // the default group.
                attachment.geometryMode = PxwVehicleWheelGeometryMode.Cylinder;
                attachment.isSimulationShape = true;
                attachment.collisionGroup = WheelCollisionGroup;
            }
            return attachment;
        }

        private static Transform FindDescendant(Transform root, string exactName)
        {
            foreach (Transform transform in root.GetComponentsInChildren<Transform>(true))
            {
                if (string.Equals(transform.name, exactName, StringComparison.OrdinalIgnoreCase))
                {
                    return transform;
                }
            }
            return null;
        }

        private static T GetOrCreateAsset<T>(string path, Action<T> initialize) where T : ScriptableObject
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null)
            {
                return asset;
            }

            asset = ScriptableObject.CreateInstance<T>();
            asset.name = Path.GetFileNameWithoutExtension(path);
            initialize(asset);
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        private static PhysxVehicleWheel GetOrCreateWheelAsset(float radius, float halfWidth)
        {
            PhysxVehicleWheel wheel = GetOrCreateAsset(
                TuningFolder + "/Kart_Wheel.asset",
                (PhysxVehicleWheel asset) =>
            {
                asset.radius = radius;
                asset.halfWidth = halfWidth;
                asset.mass = 6.5f;
                asset.dampingRate = 0.15f;
                asset.moi = .7332824f;
            });

            // Radius and width describe the selected visual model. Keep the
            // tunable mass/MOI/damping values, but resync geometry after a swap.
            if (!Mathf.Approximately(wheel.radius, radius)
                || !Mathf.Approximately(wheel.halfWidth, halfWidth))
            {
                wheel.radius = radius;
                wheel.halfWidth = halfWidth;
                EditorUtility.SetDirty(wheel);
            }
            return wheel;
        }

        private static PhysxVehicleTire GetOrCreateTireAsset()
        {
            return GetOrCreateAsset(TuningFolder + "/Kart_Tire.asset", (PhysxVehicleTire asset) =>
            {
                asset.lateralStiffnessX = 1.25f;
                asset.lateralStiffnessY = 6500.0f;
                asset.longitudinalStiffness = 12000.0f;
                asset.restLoad = 49.59112f * 9.81f;
                asset.maxSlipForFriction = 1.0f;
                asset.frictionVsSlip = new AnimationCurve(
                    new Keyframe(0.0f, 1.0f),
                    new Keyframe(0.15f, 1.05f),
                    new Keyframe(1.0f, 1.0f));
            });
        }

        private static PhysxVehicleSuspension GetOrCreateSuspensionAsset()
        {
            return GetOrCreateAsset(TuningFolder + "/Kart_Suspension.asset", (PhysxVehicleSuspension asset) =>
            {
                asset.travelDistance = 0.07f;
                asset.stiffness = 11000.0f;
                asset.damping = 1200.0f;
                asset.sprungMass = 49.59112f;
            });
        }

        private static PhysxVehicleEngine GetOrCreateEngineAsset()
        {
            return GetOrCreateAsset(TuningFolder + "/Kart_Engine.asset", (PhysxVehicleEngine asset) =>
            {
                asset.moi = 0.12f;
                asset.peakTorque = new KartTune(new KartStats()).PeakTorque;
                asset.idleOmega = 0.0f;
                asset.maxOmega = 720.0f;
                asset.dampingRateFullThrottle = 0.02f;
                asset.dampingRateZeroThrottleClutchEngaged = 0.08f;
                asset.dampingRateZeroThrottleClutchDisengaged = 0.08f;
                asset.normalizedTorqueCurve = new AnimationCurve(
                    new Keyframe(0.0f, 1.0f),
                    new Keyframe(0.8f, 1.0f),
                    new Keyframe(1.0f, 0.7f));
            });
        }

        private static PhysxVehicleGearbox GetOrCreateGearboxAsset()
        {
            return GetOrCreateAsset(TuningFolder + "/Kart_Gearbox.asset", (PhysxVehicleGearbox asset) =>
            {
                asset.ratios = new[] { -1f, 0.0f, 1f };
                asset.neutralGear = 1;
                asset.finalRatio = new KartTune(new KartStats()).GearRatio;
                asset.switchTime = 0f;
            });
        }

        private static PhysxVehicleAutobox GetOrCreateAutoboxAsset()
        {
            return GetOrCreateAsset(TuningFolder + "/Kart_Autobox.asset", (PhysxVehicleAutobox asset) =>
            {
                asset.upRatio = 0.78f;
                asset.downRatio = 0.52f;
                asset.latency = 0.3f;
            });
        }

        private static PhysxVehicleClutch GetOrCreateClutchAsset()
        {
            return GetOrCreateAsset(TuningFolder + "/Kart_Clutch.asset", (PhysxVehicleClutch asset) =>
            {
                asset.accuracyMode = PhysxVehicleClutch.ClutchAccuracyMode.BestPossible;
                asset.estimateIterations = 5;
                asset.strength = 20.0f;
            });
        }

        private static KartFollowCamera CreateCamera(GameObject target)
        {
            GameObject cameraObject = new GameObject("Kart_Follow_Camera");
            cameraObject.tag = "MainCamera";
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.fieldOfView = 62.0f;
            camera.nearClipPlane = 0.08f;
            camera.farClipPlane = 180.0f;
            camera.allowHDR = true;
            cameraObject.AddComponent<AudioListener>();
            KartFollowCamera follow = cameraObject.AddComponent<KartFollowCamera>();
            follow.target = target.transform;
            follow.localOffset = new Vector3(0.0f, 3.0f, -5.8f);
            follow.localLookAtOffset = new Vector3(0.0f, 0.35f, 1.2f);
            follow.interpolateFixedStepTarget = true;
            follow.minPositionError = 0.05f;
            follow.maxPositionLag = 2.0f;
            follow.surfaceProbeHeight = 2.0f;
            follow.surfaceProbeDistance = 8.0f;
            follow.SnapToTarget();
            return follow;
        }

        private static void CreateNetworkBootstrap(
            KartBuildResult kart, KartFollowCamera camera)
        {
            GameObject bootstrapObject = new GameObject("Kart_Network_Bootstrap");
            KartNetworkBootstrap bootstrap =
                bootstrapObject.AddComponent<KartNetworkBootstrap>();
            bootstrap.tickRate = KartStats.TickRate;
            bootstrap.sessionSeed = 1u;
            bootstrap.maxPlayers = 8;
            bootstrap.vehicleTemplate = kart.Vehicle;
            bootstrap.followCamera = camera;
            bootstrap.startPosition = kart.Controller.resetPosition;
            bootstrap.startEulerAngles = kart.Controller.resetEulerAngles;
            bootstrap.rowSpacing = Mathf.Max(2.8f, kart.Wheelbase + 0.8f);
            bootstrap.columnSpacing = Mathf.Max(2.0f, kart.TrackWidth + 0.5f);
            bootstrap.autoResetBelowY = kart.Controller.autoResetBelowY;
        }

        private static void ValidateScene(KartBuildResult result)
        {
            if (result.Attachments == null || result.Attachments.Length != 4)
            {
                throw new InvalidOperationException("Kart scene must contain exactly four PhysX wheel attachments.");
            }
            if (result.Controller == null || result.Controller.steeringWheelPivot == null)
            {
                throw new InvalidOperationException("Kart controller is not connected to the steering wheel visual.");
            }
            if (result.WheelRadius <= 0.05f || result.Wheelbase <= 0.2f || result.TrackWidth <= 0.2f)
            {
                throw new InvalidOperationException(
                    $"Imported kart dimensions are not plausible for a PhysX vehicle: " +
                    $"radius={result.WheelRadius:F4}, wheelbase={result.Wheelbase:F4}, " +
                    $"track={result.TrackWidth:F4}.");
            }

            GameObject[] sceneRoots = result.VehicleRoot.scene.GetRootGameObjects();
            PhysxActor[] actors = sceneRoots
                .SelectMany(root => root.GetComponentsInChildren<PhysxActor>(true))
                .ToArray();
            PhysxShape[] shapes = sceneRoots
                .SelectMany(root => root.GetComponentsInChildren<PhysxShape>(true))
                .ToArray();
            if (actors.Any(actor => actor.Scene == null))
            {
                string missingActors = string.Join(", ", actors
                    .Where(actor => actor.Scene == null)
                    .Select(actor => actor.name)
                    .Take(12));
                throw new InvalidOperationException(
                    "Generated PhysX actor has no project-local PhysxScene reference: " + missingActors);
            }
            if (shapes.Any(shape => shape.Material == null))
            {
                throw new InvalidOperationException(
                    "Generated PhysX shape has no project-local PhysxMaterial reference.");
            }

            string[] forbiddenNames = { "model_part19", "wheel_frong_right" };
            foreach (Renderer renderer in result.VehicleRoot.GetComponentsInChildren<Renderer>(true))
            {
                if (forbiddenNames.Contains(renderer.gameObject.name))
                {
                    throw new InvalidOperationException("Unnormalized mesh name remains: " + renderer.gameObject.name);
                }
            }
        }

        private static void NormalizePhysxReferences(
            Scene generatedScene,
            PhysxScene physxScene,
            PhysxMaterial physxMaterial)
        {
            physxScene = AssetDatabase.LoadAssetAtPath<PhysxScene>(
                TuningFolder + "/Kart_PhysXScene.asset");
            physxMaterial = AssetDatabase.LoadAssetAtPath<PhysxMaterial>(
                TuningFolder + "/Kart_PhysXMaterial.asset");
            if (physxScene == null || physxMaterial == null)
            {
                throw new InvalidOperationException(
                    "Could not resolve persistent PhysX assets during final scene normalization.");
            }

            GameObject[] sceneRoots = generatedScene.GetRootGameObjects();
            PhysxActor[] actors = sceneRoots.SelectMany(
                    root => root.GetComponentsInChildren<PhysxActor>(true))
                .ToArray();
            Debug.Log(
                $"[KartTestSceneBuilder] Normalizing {actors.Length} actors to PhysX scene " +
                $"'{physxScene}' at '{AssetDatabase.GetAssetPath(physxScene)}' " +
                $"(persistent={EditorUtility.IsPersistent(physxScene)}).");
            foreach (PhysxActor actor in actors)
            {
                actor.Scene = physxScene;
            }
            foreach (PhysxShape shape in sceneRoots.SelectMany(
                         root => root.GetComponentsInChildren<PhysxShape>(true)))
            {
                shape.Material = physxMaterial;
            }
        }

        private static void AddSceneToBuildSettings(string scenePath)
        {
            List<EditorBuildSettingsScene> scenes = EditorBuildSettings.scenes.ToList();
            if (scenes.All(scene => !string.Equals(scene.path, scenePath, StringComparison.OrdinalIgnoreCase)))
            {
                scenes.Add(new EditorBuildSettingsScene(scenePath, true));
                EditorBuildSettings.scenes = scenes.ToArray();
            }
        }

        private sealed class KartBuildResult
        {
            public GameObject VehicleRoot;
            public PhysxVehicle Vehicle;
            public KartTestController Controller;
            public PhysxVehicleWheelAttachment[] Attachments;
            public float WheelRadius;
            public float Wheelbase;
            public float TrackWidth;
            public Vector3 ChassisHalfExtents;
        }
    }
}

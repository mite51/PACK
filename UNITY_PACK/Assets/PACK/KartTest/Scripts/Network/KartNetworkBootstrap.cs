using System;
using System.Collections.Generic;
using System.Linq;
using PhysX5ForUnity;
using UnityEngine;
using UnityEngine.SceneManagement;
using UNDPWR.Core;
using UNDPWR.Unity;

namespace PACK.KartTest.Network
{
    /// <summary>
    /// Converts the authored kart scene into one deterministic, fixed-size multiplayer world.
    /// The original vehicle is the template for every player slot, so vehicle art and all of
    /// the tuned PhysX assets remain shared and swappable through Kart_VehicleVisual.asset.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    [DisallowMultipleComponent]
    public sealed class KartNetworkBootstrap : MonoBehaviour
    {
        public const uint FirstVehicleStableId = 10u;
        private const uint FirstTrackStableId = 100u;

        [Header("Simulation")]
        public int tickRate = KartStats.TickRate;
        public uint sessionSeed = 1u;
        [Range(2, 8)] public int maxPlayers = 8;

        [Header("Scene references")]
        public PhysxVehicle vehicleTemplate;
        public KartFollowCamera followCamera;

        [Header("Starting grid")]
        public Vector3 startPosition;
        public Vector3 startEulerAngles;
        [Min(1.0f)] public float rowSpacing = 3.2f;
        [Min(0.5f)] public float columnSpacing = 2.2f;
        public float autoResetBelowY = -3.0f;

        private readonly HashSet<uint> _registeredIds = new HashSet<uint>();
        private DeterministicWorld _world;
        private PhysxScene _boundScene;
        private SimConfig _config;
        private PhysxVehicle[] _vehicles;
        private SimEntity[] _vehicleEntities;
        private Renderer[][] _renderers;
        private bool[][] _rendererDefaults;
        private Transform[] _steeringPivots;
        private Quaternion[] _steeringRestRotations;
        private Vector3[] _steeringAxes;
        private float[] _steeringDegrees;
        private float[] _steeringTargets;
        private float[] _steeringDisplayed;
        private KartNetworkMatch _match;
        private bool _tornDown;

        public DeterministicWorld World { get { return _world; } }
        public SimConfig Config { get { return _config; } }
        public IReadOnlyList<PhysxVehicle> Vehicles { get { return _vehicles; } }
        public IReadOnlyList<SimEntity> VehicleEntities { get { return _vehicleEntities; } }

        private void Awake()
        {
            Application.runInBackground = true;

            if (vehicleTemplate == null)
            {
                throw new InvalidOperationException(
                    "KartTrackNetworkTest requires a vehicle template reference.");
            }

            maxPlayers = Mathf.Clamp(maxPlayers, 2, 8);
            _config = SimConfig.Deterministic;
            _config.TickRate = tickRate = KartStats.TickRate;
            _config.SnapshotHistory = 64;
            _world = new DeterministicWorld(_config);
            _boundScene = SimActorBridge.CreateWorldScene(_world);

            DisableStandaloneStepping();
            BindAuthoredActorsToWorldScene();
            BuildVehiclePool();

            Time.fixedDeltaTime = _config.FixedDeltaTime;
        }

        private void Start()
        {
            RegisterWorldActors();
            SetPresentationMask(0u);
            FocusSeat(1u);

#if MIRROR
            BuildNetworkStack();
#else
            Debug.LogError(
                "[KartNetwork] Mirror is not active. Reimport Assets/Mirror or allow Unity to finish compiling.");
#endif
        }

        private void Update()
        {
            if (_steeringPivots == null)
            {
                return;
            }

            float amount = 8.0f * Time.unscaledDeltaTime;
            for (int i = 0; i < _steeringPivots.Length; ++i)
            {
                Transform pivot = _steeringPivots[i];
                if (pivot == null)
                {
                    continue;
                }
                _steeringDisplayed[i] = Mathf.MoveTowards(
                    _steeringDisplayed[i], _steeringTargets[i], amount);
                pivot.localRotation = _steeringRestRotations[i]
                    * Quaternion.AngleAxis(
                        -_steeringDisplayed[i] * _steeringDegrees[i],
                        _steeringAxes[i]);
            }
        }

        private void DisableStandaloneStepping()
        {
            foreach (PhysxSimulationStarter starter in FindSceneComponents<PhysxSimulationStarter>())
            {
                starter.enabled = false;
            }
            foreach (PhysxResultFetcher fetcher in FindSceneComponents<PhysxResultFetcher>())
            {
                fetcher.enabled = false;
            }
        }

        private void BindAuthoredActorsToWorldScene()
        {
            foreach (PhysxActor actor in FindSceneComponents<PhysxActor>())
            {
                actor.externalSceneMembership = true;
                actor.Scene = _boundScene;
            }
        }

        private void BuildVehiclePool()
        {
            GameObject templateRoot = vehicleTemplate.gameObject;
            templateRoot.SetActive(false);

            _vehicles = new PhysxVehicle[maxPlayers];
            _vehicleEntities = new SimEntity[maxPlayers];
            _renderers = new Renderer[maxPlayers][];
            _rendererDefaults = new bool[maxPlayers][];
            _steeringPivots = new Transform[maxPlayers];
            _steeringRestRotations = new Quaternion[maxPlayers];
            _steeringAxes = new Vector3[maxPlayers];
            _steeringDegrees = new float[maxPlayers];
            _steeringTargets = new float[maxPlayers];
            _steeringDisplayed = new float[maxPlayers];

            for (int slot = 0; slot < maxPlayers; ++slot)
            {
                GameObject root = slot == 0
                    ? templateRoot
                    : Instantiate(templateRoot);
                if (root.scene != gameObject.scene)
                {
                    SceneManager.MoveGameObjectToScene(root, gameObject.scene);
                }

                root.name = string.Format("Kart_Player_{0:00}", slot + 1);
                PhysxVehicle vehicle = root.GetComponent<PhysxVehicle>();
                if (vehicle == null)
                {
                    throw new InvalidOperationException(
                        "The kart vehicle template lost its PhysxVehicle component while cloning.");
                }

                foreach (PhysxActor actor in root.GetComponentsInChildren<PhysxActor>(true))
                {
                    actor.externalSceneMembership = true;
                    actor.Scene = _boundScene;
                }

                KartTestController controller = root.GetComponent<KartTestController>();
                KartNativeAdapter.ConfigureChassis(vehicle);
                if (controller != null)
                {
                    controller.enabled = false;
                    _steeringPivots[slot] = controller.steeringWheelPivot;
                    _steeringAxes[slot] = controller.steeringWheelAxisLocal.sqrMagnitude > 1e-6f
                        ? controller.steeringWheelAxisLocal.normalized
                        : Vector3.forward;
                    _steeringDegrees[slot] = controller.steeringWheelDegrees;
                    if (_steeringPivots[slot] != null)
                    {
                        _steeringRestRotations[slot] = _steeringPivots[slot].localRotation;
                    }
                }

                Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
                _renderers[slot] = renderers;
                _rendererDefaults[slot] = renderers.Select(renderer => renderer.enabled).ToArray();

                root.transform.SetPositionAndRotation(HoldingPosition(slot), StartRotation);
                root.SetActive(true);
                _vehicles[slot] = vehicle;
            }
        }

        private void RegisterWorldActors()
        {
            List<PhysxActor> trackActors = FindSceneComponents<PhysxActor>()
                .Where(actor => !(actor is PhysxVehicle))
                .OrderBy(actor => HierarchyPath(actor.transform), StringComparer.Ordinal)
                .ToList();

            for (int i = 0; i < trackActors.Count; ++i)
            {
                RegisterActor(FirstTrackStableId + (uint)i, trackActors[i]);
            }

            for (int slot = 0; slot < _vehicles.Length; ++slot)
            {
                uint stableId = FirstVehicleStableId + (uint)slot;
                PhysxVehicle vehicle = _vehicles[slot];
                if (vehicle == null || !vehicle.IsFinalized)
                {
                    throw new InvalidOperationException(string.Format(
                        "Kart player slot {0} did not finalize its PhysX vehicle.", slot + 1));
                }
                _vehicleEntities[slot] = SimActorBridge.Register(_world, stableId, vehicle);
                TrackRegistration(stableId, vehicle);
            }

            // RollbackEngine.Initialise snapshots the complete fixed vehicle pool, so every
            // registration must already exist in the native scene before match creation.
            _world.CommitPending();

            Debug.Log(string.Format(
                "[KartNetwork] Registered {0} track actors and {1} fixed vehicle slots.",
                trackActors.Count, _vehicles.Length));
        }

        private void RegisterActor(uint stableId, PhysxActor actor)
        {
            SimActorBridge.Register(_world, stableId, actor);
            TrackRegistration(stableId, actor);
        }

        private void TrackRegistration(uint stableId, PhysxActor actor)
        {
            _registeredIds.Add(stableId);
            actor.OnBeforeDestroy += delegate { ReleaseRegistration(stableId); };
        }

        private void ReleaseRegistration(uint stableId)
        {
            if (!_registeredIds.Remove(stableId)
                || _world == null
                || !_world.IsValid)
            {
                return;
            }
            _world.Unregister(stableId);
            _world.CommitPending();
        }

        public KartNetworkMatch CreateMatch(IList<uint> roster)
        {
            if (_match != null)
            {
                _match.Dispose();
            }
            _match = new KartNetworkMatch(this, roster);
            return _match;
        }

        public void ReleaseMatch(KartNetworkMatch match)
        {
            if (match != null)
            {
                match.Dispose();
            }
            if (ReferenceEquals(_match, match))
            {
                _match = null;
            }
        }

        public Vector3 SpawnPosition(int slot)
        {
            int row = slot / 2;
            float side = (slot & 1) == 0 ? -0.5f : 0.5f;
            Quaternion rotation = StartRotation;
            return startPosition
                - rotation * Vector3.forward * (row * rowSpacing)
                + rotation * Vector3.right * (side * columnSpacing);
        }

        public Quaternion StartRotation
        {
            get { return Quaternion.Euler(startEulerAngles); }
        }

        public Vector3 HoldingPosition(int slot)
        {
            // Park dormant fixed-pool vehicles on the authored ground, outside the oval.
            // Leaving them below the map would let gravity accelerate them forever and needlessly
            // grow their snapshot velocities during a long-running server session.
            return new Vector3(-55.0f + slot * 4.0f, startPosition.y, 33.0f);
        }

        public void SetVehicleSteerVisual(int slot, float steer)
        {
            if (_steeringTargets != null && slot >= 0 && slot < _steeringTargets.Length)
            {
                _steeringTargets[slot] = Mathf.Clamp(steer, -1.0f, 1.0f);
            }
        }

        public void SetPresentationMask(uint activeMask)
        {
            if (_renderers == null)
            {
                return;
            }
            for (int slot = 0; slot < _renderers.Length; ++slot)
            {
                bool active = (activeMask & (1u << slot)) != 0;
                for (int i = 0; i < _renderers[slot].Length; ++i)
                {
                    Renderer renderer = _renderers[slot][i];
                    if (renderer != null)
                    {
                        renderer.enabled = active && _rendererDefaults[slot][i];
                    }
                }
                if (!active)
                {
                    SetVehicleSteerVisual(slot, 0.0f);
                }
            }
        }

        public void FocusSeat(uint playerId)
        {
            int slot = (int)playerId - 1;
            if (followCamera == null || _vehicles == null || slot < 0 || slot >= _vehicles.Length)
            {
                return;
            }
            followCamera.target = _vehicles[slot].transform;
            followCamera.SnapToTarget();
        }

        private List<T> FindSceneComponents<T>() where T : Component
        {
            List<T> result = new List<T>();
            foreach (GameObject root in gameObject.scene.GetRootGameObjects())
            {
                result.AddRange(root.GetComponentsInChildren<T>(true));
            }
            return result;
        }

        private static string HierarchyPath(Transform transform)
        {
            string path = string.Format("{0}[{1}]", transform.name, transform.GetSiblingIndex());
            while (transform.parent != null)
            {
                transform = transform.parent;
                path = string.Format("{0}[{1}]/{2}",
                    transform.name, transform.GetSiblingIndex(), path);
            }
            return path;
        }

#if MIRROR
        private void BuildNetworkStack()
        {
            if (Mirror.NetworkManager.singleton != null)
            {
                Debug.LogError("[KartNetwork] A NetworkManager already exists in this scene.");
                return;
            }

            GameObject managerObject = new GameObject("Kart_Network_Manager");
            managerObject.SetActive(false);
            kcp2k.KcpTransport transport = managerObject.AddComponent<kcp2k.KcpTransport>();
            Mirror.Transport.active = transport;
            KartNetworkManager manager = managerObject.AddComponent<KartNetworkManager>();
            manager.transport = transport;
            manager.maxConnections = maxPlayers;
            manager.dontDestroyOnLoad = false;
            manager.maxPlayers = maxPlayers;
            managerObject.SetActive(true);

            GameObject hubObject = new GameObject("Kart_Network_Session_Hub");
            KartNetworkSessionHub hub = hubObject.AddComponent<KartNetworkSessionHub>();
            hub.bootstrap = this;
            hub.tickRate = _config.TickRate;
            hub.sessionSeed = sessionSeed;

            KartNetworkMenu menu = gameObject.AddComponent<KartNetworkMenu>();
            menu.address = "localhost";
        }
#endif

        private void OnApplicationQuit()
        {
            Teardown();
        }

        private void OnDestroy()
        {
            Teardown();
        }

        private void Teardown()
        {
            if (_tornDown)
            {
                return;
            }
            _tornDown = true;

            if (_match != null)
            {
                _match.Dispose();
                _match = null;
            }

            if (_world != null && _world.IsValid)
            {
                uint[] ids = _registeredIds.OrderBy(id => id).ToArray();
                _registeredIds.Clear();
                for (int i = 0; i < ids.Length; ++i)
                {
                    _world.Unregister(ids[i]);
                }
                _world.CommitPending();
                _world.Dispose();
            }
            _world = null;

            if (_boundScene != null)
            {
                Destroy(_boundScene);
                _boundScene = null;
            }
        }
    }
}

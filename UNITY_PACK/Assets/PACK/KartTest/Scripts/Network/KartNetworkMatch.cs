using System;
using System.Collections.Generic;
using PhysX5ForUnity;
using UnityEngine;
using UNDPWR.Core;
using UNDPWR.Gameplay;
using UNDPWR.Net;
using UNDPWR.Rollback;
using UNDPWR.Unity;

namespace PACK.KartTest.Network
{
    /// <summary>
    /// Mirror-independent deterministic kart match. Mirror only carries UNDPWR input and rebuild
    /// messages; the complete PhysX Vehicle2 state is predicted and rolled back locally.
    /// </summary>
    public sealed class KartNetworkMatch : ISimStepHandler, ISimStateProvider, IDisposable
    {
        public const uint ResetButton = 1u << 1;
        private const int AutomaticGear = 0xFF;

        private readonly KartNetworkBootstrap _bootstrap;
        private readonly SimConfig _config;
        private readonly SimNetConfig _network;
        private readonly DeterministicWorld _world;
        private readonly RollbackEngine _engine;
        private readonly SimActionQueue _actions = new SimActionQueue();
        private readonly List<uint> _roster = new List<uint>();
        private readonly PhysxVehicle[] _vehicles;
        private readonly SimEntity[] _entities;

        private ISimTransport _sessionTransport;
        private SimServerSession _serverSession;
        private SimClientSession _clientSession;
        private uint _localPlayerId;
        private uint _activeMask;
        private bool _presentationDirty = true;
        private bool _disposed;

        public KartNetworkMatch(KartNetworkBootstrap bootstrap, IList<uint> initialRoster)
        {
            if (bootstrap == null) throw new ArgumentNullException("bootstrap");
            _bootstrap = bootstrap;
            _config = bootstrap.Config;
            _network = SimNetConfig.Authoritative;
            _world = bootstrap.World;
            _vehicles = Copy(bootstrap.Vehicles);
            _entities = Copy(bootstrap.VehicleEntities);

            // Vehicles remain registered and physically present because Vehicle2's native step
            // list expects every registered chassis to stay in the scene. Normalize the pool to
            // its off-track parking area, then move this roster's slots onto the starting grid.
            for (int slot = 0; slot < _vehicles.Length; ++slot)
            {
                Teleport(slot, _bootstrap.HoldingPosition(slot), _bootstrap.StartRotation);
                ApplyNeutral(slot);
            }
            SetRoster(initialRoster);
            ReconcileVehicles();

            _engine = new RollbackEngine(_world, _roster.ToArray(), _network);
            _engine.AddHandler(this);
            _engine.SetStateProvider(this);
            _engine.Initialise();

            SyncPresentation();
        }

        public int CurrentTick { get { return _engine.CurrentTick; } }
        public int ConfirmedTick { get { return _engine.ConfirmedTick; } }
        public bool IsStalled { get { return _engine.IsStalled; } }
        public int PlayerCount { get { return _roster.Count; } }
        public uint ActiveMask { get { return _activeMask; } }
        public uint LocalPlayerId { get { return _localPlayerId; } }
        public bool CanSubmitLocalInput
        {
            get
            {
                if (_clientSession != null)
                {
                    return _clientSession.State == SimClientSessionState.Running
                        || _clientSession.State == SimClientSessionState.CatchingUp;
                }
                return _serverSession != null
                    && _localPlayerId != SimProtocol.ServerPeerId;
            }
        }
        public string SessionState
        {
            get
            {
                if (_clientSession != null) return _clientSession.State.ToString();
                if (_serverSession != null) return "Server";
                return "Stopped";
            }
        }
        public int LocalInputTick
        {
            get
            {
                return _serverSession != null
                    ? _serverSession.NextInputTick
                    : _engine.TargetTick + 1;
            }
        }

        public void AttachServerSession(ISimTransport transport, uint localPlayerId)
        {
            _localPlayerId = localPlayerId;
            _sessionTransport = transport;
            if (_clientSession != null)
            {
                _clientSession.StateChanged -= OnClientSessionStateChanged;
                _clientSession.Dispose();
                _clientSession = null;
            }
            CreateServerSession();
            if (localPlayerId != SimProtocol.ServerPeerId)
            {
                _bootstrap.FocusSeat(localPlayerId);
            }
        }

        public void AttachClientSession(
            ISimTransport transport, uint localPlayerId, long nowMicroseconds)
        {
            _localPlayerId = localPlayerId;
            _sessionTransport = transport;
            _serverSession = null;
            CreateClientSession(nowMicroseconds);
            _bootstrap.FocusSeat(localPlayerId);
        }

        public void Pump(long nowMicroseconds)
        {
            if (_serverSession != null)
            {
                _serverSession.Pump(nowMicroseconds);
            }
            else if (_clientSession != null)
            {
                _clientSession.Pump(nowMicroseconds);
            }
        }

        public void SubmitInput(SimInput input, long nowMicroseconds)
        {
            if (_clientSession != null)
            {
                SimClientSessionState state = _clientSession.State;
                if (input.PlayerId == _localPlayerId
                    && (state == SimClientSessionState.Running
                        || state == SimClientSessionState.CatchingUp))
                {
                    _clientSession.SubmitLocalInput(input, nowMicroseconds);
                }
            }
            else if (_serverSession != null && input.PlayerId != SimProtocol.ServerPeerId)
            {
                _serverSession.SubmitLocalInput(input);
            }
        }

        public bool Advance()
        {
            if (_clientSession != null)
            {
                return _clientSession.Advance();
            }
            return _serverSession != null && _serverSession.Advance();
        }

        public bool ProduceRebuild(IList<uint> newRoster, out SimRebuildState broadcast)
        {
            uint[] previous = _roster.ToArray();
            SetRoster(newRoster);
            if (!_engine.TryProduceRebuildState(_roster, ReconcileVehicles, out broadcast))
            {
                SetRoster(previous);
                return false;
            }
            FinishRebuild();
            return true;
        }

        public void ApplyRebuild(SimRebuildState state)
        {
            SetRoster(state.PlayerIds);
            _engine.PrepareForRebuild(ref state, ReconcileVehicles);
            FinishRebuild();
        }

        private void FinishRebuild()
        {
            if (_clientSession != null)
            {
                CreateClientSession(NowMicroseconds());
            }
            else if (_serverSession != null)
            {
                CreateServerSession();
            }
            _presentationDirty = true;
            SyncPresentation();
        }

        private void CreateServerSession()
        {
            _serverSession = new SimServerSession(
                _engine, _sessionTransport, _config, _network, _roster, _actions);
        }

        private void CreateClientSession(long nowMicroseconds)
        {
            if (_clientSession != null)
            {
                _clientSession.StateChanged -= OnClientSessionStateChanged;
                _clientSession.Dispose();
            }
            _clientSession = new SimClientSession(
                _engine, _sessionTransport, _config, _network,
                _localPlayerId, _roster, _actions);
            _clientSession.StateChanged += OnClientSessionStateChanged;
            _clientSession.Start(nowMicroseconds);
        }

        private void OnClientSessionStateChanged(SimClientSessionState state)
        {
            if (state == SimClientSessionState.Disconnected)
            {
                Debug.LogError(
                    "[KartNetwork] UNDPWR client handshake was rejected: "
                    + (_clientSession != null && !string.IsNullOrEmpty(_clientSession.DisconnectReason)
                        ? _clientSession.DisconnectReason
                        : "no rejection reason was supplied") + ".");
            }
        }

        private void SetRoster(IList<uint> roster)
        {
            _roster.Clear();
            if (roster != null)
            {
                for (int i = 0; i < roster.Count; ++i)
                {
                    uint playerId = roster[i];
                    if (playerId == 0 || playerId > _vehicles.Length)
                    {
                        throw new InvalidOperationException(string.Format(
                            "Player ID {0} has no fixed kart slot (capacity {1}).",
                            playerId, _vehicles.Length));
                    }
                    if (!_roster.Contains(playerId))
                    {
                        _roster.Add(playerId);
                    }
                }
            }
            _roster.Sort();
        }

        private void ReconcileVehicles()
        {
            uint desiredMask = 0u;
            for (int i = 0; i < _roster.Count; ++i)
            {
                desiredMask |= 1u << ((int)_roster[i] - 1);
            }

            for (int slot = 0; slot < _vehicles.Length; ++slot)
            {
                uint bit = 1u << slot;
                bool wasActive = (_activeMask & bit) != 0;
                bool shouldBeActive = (desiredMask & bit) != 0;
                if (wasActive == shouldBeActive)
                {
                    continue;
                }

                Teleport(slot,
                    shouldBeActive ? _bootstrap.SpawnPosition(slot) : _bootstrap.HoldingPosition(slot),
                    _bootstrap.StartRotation);
                ApplyNeutral(slot);
            }

            _activeMask = desiredMask;
            _presentationDirty = true;
        }

        void ISimStepHandler.OnBeforeStep(
            DeterministicWorld world, int tick, SimInputFrame inputs, bool isReplay)
        {
            for (int inputSlot = 0; inputSlot < inputs.PlayerCount; ++inputSlot)
            {
                SimInput input = inputs[inputSlot];
                int vehicleSlot = (int)input.PlayerId - 1;
                if (vehicleSlot < 0 || vehicleSlot >= _vehicles.Length)
                {
                    continue;
                }

                if ((input.Buttons & ResetButton) != 0
                    || UNDPWR.Gameplay.SimBody.GetPosition(_entities[vehicleSlot]).y
                        < _bootstrap.autoResetBelowY)
                {
                    Teleport(vehicleSlot,
                        _bootstrap.SpawnPosition(vehicleSlot),
                        _bootstrap.StartRotation);
                }

                SimVehicleCommand command = SimVehicleCommands.Decode(input);
                command.HasTransmission = true;
                command.TargetGear = AutomaticGear;
                command.Clutch = 0.0f;
                SimVehicleCommands.Apply(_vehicles[vehicleSlot], command);

                if (!isReplay)
                {
                    _bootstrap.SetVehicleSteerVisual(vehicleSlot, command.Steer);
                }
            }
        }

        void ISimStepHandler.OnAfterStep(
            DeterministicWorld world, int tick, bool isReplay)
        {
        }

        void ISimStateProvider.CaptureEntityState(ref SimStateWriter writer)
        {
        }

        void ISimStateProvider.RestoreEntityState(ref SimStateReader reader)
        {
        }

        void ISimStateProvider.CaptureGameState(ref SimStateWriter writer)
        {
            writer.WriteUInt(_activeMask);
        }

        void ISimStateProvider.RestoreGameState(ref SimStateReader reader)
        {
            _activeMask = reader.ReadUInt();
            _presentationDirty = true;
        }

        public void SyncPresentation()
        {
            if (!_presentationDirty)
            {
                return;
            }
            _bootstrap.SetPresentationMask(_activeMask);
            _presentationDirty = false;
        }

        public float LocalSpeedKph
        {
            get
            {
                int slot = (int)_localPlayerId - 1;
                return slot >= 0 && slot < _entities.Length
                    ? UNDPWR.Gameplay.SimBody.GetLinearVelocity(_entities[slot]).magnitude * 3.6f
                    : 0.0f;
            }
        }

        public string LocalGear
        {
            get
            {
                int slot = (int)_localPlayerId - 1;
                if (slot < 0 || slot >= _vehicles.Length || _vehicles[slot] == null)
                {
                    return "-";
                }
                PhysxVehicle vehicle = _vehicles[slot];
                int gear = vehicle.GetDriveState().currentGear;
                int neutral = vehicle.gearbox != null ? vehicle.gearbox.neutralGear : 1;
                if (gear == neutral) return "N";
                if (gear < neutral) return neutral - gear == 1 ? "R" : "R" + (neutral - gear);
                return (gear - neutral).ToString();
            }
        }

        private void Teleport(int slot, Vector3 position, Quaternion rotation)
        {
            SimEntity entity = _entities[slot];
            if (entity != null)
            {
                UNDPWR.Gameplay.SimBody.Teleport(
                    entity.BodyHandle, position, rotation, Vector3.zero, Vector3.zero);
            }
        }

        private void ApplyNeutral(int slot)
        {
            SimVehicleCommand neutral = new SimVehicleCommand();
            neutral.HasTransmission = true;
            neutral.TargetGear = AutomaticGear;
            SimVehicleCommands.Apply(_vehicles[slot], neutral);
            _bootstrap.SetVehicleSteerVisual(slot, 0.0f);
        }

        private static long NowMicroseconds()
        {
            return (long)(Time.realtimeSinceStartupAsDouble * 1000000.0);
        }

        private static T[] Copy<T>(IReadOnlyList<T> source)
        {
            T[] result = new T[source.Count];
            for (int i = 0; i < source.Count; ++i)
            {
                result[i] = source[i];
            }
            return result;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            if (_clientSession != null)
            {
                _clientSession.StateChanged -= OnClientSessionStateChanged;
                _clientSession.Dispose();
                _clientSession = null;
            }
            _serverSession = null;
            _engine.RemoveHandler(this);
            _engine.SetStateProvider(null);
            _activeMask = 0u;
            _presentationDirty = true;
            SyncPresentation();
        }
    }
}

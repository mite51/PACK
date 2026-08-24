#if MIRROR
using System.Collections.Generic;
using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;
using UNDPWR.Net;
using UNDPWR.Rollback;
using UNDPWR.Unity;

namespace PACK.KartTest.Network
{
    public struct KartMatchBootstrapMessage : NetworkMessage
    {
        public uint Seed;
        public int TickRate;
        public uint[] Roster;
        public uint LocalPlayerId;
    }

    public struct KartRebuildMessage : NetworkMessage
    {
        public byte[] State;
    }

    /// <summary>Owns the server or predictive-client UNDPWR match on this peer.</summary>
    public sealed class KartNetworkSessionHub : MonoBehaviour
    {
        public static KartNetworkSessionHub Instance { get; private set; }

        public KartNetworkBootstrap bootstrap;
        public int tickRate = 60;
        public uint sessionSeed = 1u;

        private readonly KartMirrorTransport _transport =
            new KartMirrorTransport(SimProtocol.ServerPeerId);
        private KartNetworkMatch _match;
        private uint _localPlayerId;

        public bool HasMatch { get { return _match != null; } }
        public int CurrentTick { get { return _match != null ? _match.CurrentTick : -1; } }
        public string SessionState { get { return _match != null ? _match.SessionState : "Stopped"; } }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
            StopMatch();
        }

        public void ConfigureServer()
        {
            _transport.SetClientPeerId(SimProtocol.ServerPeerId);
            _transport.RegisterServer();
        }

        public void ConfigureClient()
        {
            if (NetworkServer.active)
            {
                return;
            }
            _transport.RegisterClient();
            NetworkClient.RegisterHandler<KartMatchBootstrapMessage>(OnMatchBootstrap, false);
            NetworkClient.RegisterHandler<KartRebuildMessage>(OnRebuild, false);
        }

        public void BindConnection(uint playerId, NetworkConnectionToClient connection)
        {
            _transport.BindClient(playerId, connection);
        }

        public void UnbindConnection(NetworkConnectionToClient connection)
        {
            _transport.UnbindClient(connection);
        }

        public void HostStartMatch(
            uint[] roster,
            Dictionary<int, uint> connectionPlayers,
            uint localPlayerId)
        {
            StopMatch();
            _localPlayerId = localPlayerId;
            _match = bootstrap.CreateMatch(roster);
            _match.AttachServerSession(_transport, _localPlayerId);

            foreach (KeyValuePair<int, NetworkConnectionToClient> pair in NetworkServer.connections)
            {
                NetworkConnectionToClient connection = pair.Value;
                if (connection == NetworkServer.localConnection)
                {
                    continue;
                }
                uint playerId;
                if (connectionPlayers.TryGetValue(connection.connectionId, out playerId))
                {
                    connection.Send(BuildBootstrap(roster, playerId), Channels.Reliable);
                }
            }
        }

        public void HostJoin(
            NetworkConnectionToClient joiner, uint joinerId, uint[] newRoster)
        {
            if (_match == null)
            {
                return;
            }
            SimRebuildState rebuild;
            if (!_match.ProduceRebuild(newRoster, out rebuild))
            {
                Debug.LogError("[KartNetwork] Could not produce the join rebuild.");
                return;
            }

            byte[] payload = SimRebuildCodec.Encode(ref rebuild);
            joiner.Send(BuildBootstrap(newRoster, joinerId), Channels.Reliable);
            SendRebuildToRemotes(payload);
        }

        public void HostLeave(uint[] newRoster)
        {
            if (_match == null)
            {
                return;
            }
            SimRebuildState rebuild;
            if (!_match.ProduceRebuild(newRoster, out rebuild))
            {
                Debug.LogError("[KartNetwork] Could not produce the leave rebuild.");
                return;
            }
            SendRebuildToRemotes(SimRebuildCodec.Encode(ref rebuild));
        }

        private KartMatchBootstrapMessage BuildBootstrap(uint[] roster, uint localPlayerId)
        {
            return new KartMatchBootstrapMessage
            {
                Seed = sessionSeed,
                TickRate = tickRate,
                Roster = roster,
                LocalPlayerId = localPlayerId,
            };
        }

        private void SendRebuildToRemotes(byte[] payload)
        {
            KartRebuildMessage message = new KartRebuildMessage { State = payload };
            foreach (KeyValuePair<int, NetworkConnectionToClient> pair in NetworkServer.connections)
            {
                NetworkConnectionToClient connection = pair.Value;
                if (connection != NetworkServer.localConnection)
                {
                    connection.Send(message, Channels.Reliable);
                }
            }
        }

        private void OnMatchBootstrap(KartMatchBootstrapMessage message)
        {
            sessionSeed = message.Seed;
            tickRate = message.TickRate;
            _localPlayerId = message.LocalPlayerId;
            _transport.SetClientPeerId(_localPlayerId);

            StopMatch();
            _localPlayerId = message.LocalPlayerId;
            _transport.SetClientPeerId(_localPlayerId);
            _match = bootstrap.CreateMatch(message.Roster);
            _match.AttachClientSession(_transport, _localPlayerId, NowMicroseconds());
        }

        private void OnRebuild(KartRebuildMessage message)
        {
            if (_match == null || message.State == null)
            {
                return;
            }
            SimRebuildState rebuild = SimRebuildCodec.Decode(
                message.State, 0, message.State.Length);
            _match.ApplyRebuild(rebuild);
        }

        private void FixedUpdate()
        {
            if (_match == null)
            {
                return;
            }

            long now = NowMicroseconds();
            _match.Pump(now);
            if (_localPlayerId != SimProtocol.ServerPeerId && _match.CanSubmitLocalInput)
            {
                _match.SubmitInput(
                    ReadLocalInput(_localPlayerId, _match.LocalInputTick), now);
            }
            _match.Advance();
        }

        private void Update()
        {
            if (_match != null)
            {
                _match.SyncPresentation();
            }
        }

        private static SimInput ReadLocalInput(uint playerId, int tick)
        {
            float throttleBrake = 0.0f;
            float steer = 0.0f;
            uint buttons = 0u;

            Keyboard keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) throttleBrake += 1.0f;
                if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) throttleBrake -= 1.0f;
                if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) steer -= 1.0f;
                if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) steer += 1.0f;
                if (keyboard.spaceKey.isPressed) buttons |= SimVehicleCommands.HandbrakeButton;
                if (keyboard.rKey.wasPressedThisFrame) buttons |= KartNetworkMatch.ResetButton;
            }

            Gamepad gamepad = Gamepad.current;
            if (gamepad != null)
            {
                float gamepadThrottleBrake =
                    gamepad.rightTrigger.ReadValue() - gamepad.leftTrigger.ReadValue();
                if (Mathf.Abs(gamepadThrottleBrake) > Mathf.Abs(throttleBrake))
                {
                    throttleBrake = gamepadThrottleBrake;
                }
                float gamepadSteer = gamepad.leftStick.x.ReadValue();
                if (Mathf.Abs(gamepadSteer) > Mathf.Abs(steer))
                {
                    steer = gamepadSteer;
                }
                if (gamepad.buttonSouth.isPressed) buttons |= SimVehicleCommands.HandbrakeButton;
                if (gamepad.buttonNorth.wasPressedThisFrame) buttons |= KartNetworkMatch.ResetButton;
            }

            SimInput input = SimInput.Neutral(playerId, tick);
            input.AxisW = Mathf.Clamp(throttleBrake, -1.0f, 1.0f);
            input.AxisZ = Mathf.Clamp(steer, -1.0f, 1.0f);
            input.Buttons = buttons;
            return input;
        }

        private static long NowMicroseconds()
        {
            return (long)(Time.realtimeSinceStartupAsDouble * 1000000.0);
        }

        public void StopMatch()
        {
            if (_match != null)
            {
                KartNetworkMatch previous = _match;
                _match = null;
                if (bootstrap != null)
                {
                    bootstrap.ReleaseMatch(previous);
                }
                else
                {
                    previous.Dispose();
                }
            }
            _localPlayerId = SimProtocol.ServerPeerId;
            _transport.ResetInbox();
        }

        private void OnGUI()
        {
            if (_match == null)
            {
                return;
            }
            GUI.Box(new Rect(10.0f, 10.0f, 390.0f, 130.0f), "KART TRACK NETWORK TEST");
            GUI.Label(new Rect(24.0f, 36.0f, 360.0f, 20.0f), string.Format(
                "Player {0}   Players {1}   Session {2}",
                _localPlayerId == 0 ? "SERVER" : _localPlayerId.ToString(),
                _match.PlayerCount,
                _match.SessionState));
            GUI.Label(new Rect(24.0f, 59.0f, 360.0f, 20.0f), string.Format(
                "Tick {0} / confirmed {1}{2}   Gear {3}   Speed {4:0.0} km/h",
                _match.CurrentTick,
                _match.ConfirmedTick,
                _match.IsStalled ? " [STALLED]" : string.Empty,
                _match.LocalGear,
                _match.LocalSpeedKph));
            GUI.Label(new Rect(24.0f, 82.0f, 360.0f, 20.0f),
                "W/S: throttle/brake   A/D: steer   Space: handbrake");
            GUI.Label(new Rect(24.0f, 105.0f, 360.0f, 20.0f),
                "R: reset kart   Host can accept late joins and reconnects");
        }
    }
}
#endif

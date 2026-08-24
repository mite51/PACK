#if MIRROR
using System;
using System.Collections.Generic;
using System.Linq;
using Mirror;
using UnityEngine;
using UNDPWR.Net;

namespace PACK.KartTest.Network
{
    /// <summary>Mirror lobby lifecycle and stable fixed-seat allocation for the kart match.</summary>
    public sealed class KartNetworkManager : NetworkManager
    {
        private readonly Dictionary<int, uint> _connectionPlayers =
            new Dictionary<int, uint>();
        private bool _matchStarted;

        [HideInInspector] public int maxPlayers = 8;

        public int ConnectedCount { get { return _connectionPlayers.Count; } }
        public bool MatchStarted { get { return _matchStarted; } }

        public override void Awake()
        {
            base.Awake();
            autoCreatePlayer = false;
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            _connectionPlayers.Clear();
            _matchStarted = false;
            if (KartNetworkSessionHub.Instance != null)
            {
                KartNetworkSessionHub.Instance.ConfigureServer();
            }
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            if (KartNetworkSessionHub.Instance != null)
            {
                KartNetworkSessionHub.Instance.ConfigureClient();
            }
        }

        public override void OnStopServer()
        {
            _matchStarted = false;
            _connectionPlayers.Clear();
            if (KartNetworkSessionHub.Instance != null)
            {
                KartNetworkSessionHub.Instance.StopMatch();
            }
            base.OnStopServer();
        }

        public override void OnStopClient()
        {
            if (!NetworkServer.active && KartNetworkSessionHub.Instance != null)
            {
                KartNetworkSessionHub.Instance.StopMatch();
            }
            base.OnStopClient();
        }

        public override void OnServerConnect(NetworkConnectionToClient connection)
        {
            base.OnServerConnect(connection);

            uint playerId = AllocateSeat();
            if (playerId == 0u)
            {
                Debug.LogWarning("[KartNetwork] Connection rejected: all kart slots are occupied.");
                connection.Disconnect();
                return;
            }

            _connectionPlayers[connection.connectionId] = playerId;
            if (KartNetworkSessionHub.Instance != null)
            {
                KartNetworkSessionHub.Instance.BindConnection(playerId, connection);
                if (_matchStarted)
                {
                    KartNetworkSessionHub.Instance.HostJoin(
                        connection, playerId, RosterSnapshot());
                }
            }
        }

        public override void OnServerDisconnect(NetworkConnectionToClient connection)
        {
            bool removed = _connectionPlayers.Remove(connection.connectionId);
            if (KartNetworkSessionHub.Instance != null)
            {
                KartNetworkSessionHub.Instance.UnbindConnection(connection);
            }
            base.OnServerDisconnect(connection);

            if (removed && _matchStarted && KartNetworkSessionHub.Instance != null)
            {
                KartNetworkSessionHub.Instance.HostLeave(RosterSnapshot());
            }
        }

        public void StartMatch()
        {
            if (!NetworkServer.active || _matchStarted || KartNetworkSessionHub.Instance == null)
            {
                return;
            }
            uint[] roster = RosterSnapshot();
            if (roster.Length == 0)
            {
                return;
            }

            _matchStarted = true;
            uint localPlayerId = SimProtocol.ServerPeerId;
            if (NetworkServer.localConnection != null)
            {
                _connectionPlayers.TryGetValue(
                    NetworkServer.localConnection.connectionId, out localPlayerId);
            }
            KartNetworkSessionHub.Instance.HostStartMatch(
                roster, _connectionPlayers, localPlayerId);
        }

        private uint AllocateSeat()
        {
            for (uint id = 1u; id <= (uint)maxPlayers; ++id)
            {
                if (!_connectionPlayers.ContainsValue(id))
                {
                    return id;
                }
            }
            return 0u;
        }

        private uint[] RosterSnapshot()
        {
            return _connectionPlayers.Values.OrderBy(id => id).ToArray();
        }
    }
}
#endif

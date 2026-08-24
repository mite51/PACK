#if MIRROR
using System;
using System.Collections.Generic;
using Mirror;
using UNDPWR.Net;

namespace PACK.KartTest.Network
{
    public struct KartSimUnreliableMessage : NetworkMessage
    {
        public byte[] Data;
    }

    public struct KartSimReliableMessage : NetworkMessage
    {
        public byte[] Data;
    }

    /// <summary>Directed UNDPWR transport over Mirror's reliable and unreliable channels.</summary>
    public sealed class KartMirrorTransport : ISimTransport
    {
        private readonly Queue<SimTransportMessage> _inbox =
            new Queue<SimTransportMessage>();
        private readonly Dictionary<uint, NetworkConnectionToClient> _clients =
            new Dictionary<uint, NetworkConnectionToClient>();
        private readonly Dictionary<int, uint> _connectionPlayers =
            new Dictionary<int, uint>();
        private uint _localPeerId;
        private bool _registered;

        public KartMirrorTransport(uint localPeerId)
        {
            _localPeerId = localPeerId;
        }

        public uint LocalPeerId { get { return _localPeerId; } }

        public void SetClientPeerId(uint playerId)
        {
            if (playerId != SimProtocol.ServerPeerId
                && _localPeerId == SimProtocol.ServerPeerId
                && _registered
                && NetworkServer.active)
            {
                throw new InvalidOperationException(
                    "A registered server transport cannot become a client transport.");
            }
            _localPeerId = playerId;
        }

        public void RegisterServer()
        {
            NetworkServer.RegisterHandler<KartSimUnreliableMessage>(OnServerUnreliable, false);
            NetworkServer.RegisterHandler<KartSimReliableMessage>(OnServerReliable, false);
            _registered = true;
        }

        public void RegisterClient()
        {
            NetworkClient.RegisterHandler<KartSimUnreliableMessage>(OnClientUnreliable, false);
            NetworkClient.RegisterHandler<KartSimReliableMessage>(OnClientReliable, false);
            _registered = true;
        }

        public void BindClient(uint playerId, NetworkConnectionToClient connection)
        {
            if (connection == null) throw new ArgumentNullException("connection");
            _clients[playerId] = connection;
            _connectionPlayers[connection.connectionId] = playerId;
        }

        public void UnbindClient(NetworkConnectionToClient connection)
        {
            if (connection == null)
            {
                return;
            }
            uint playerId;
            if (_connectionPlayers.TryGetValue(connection.connectionId, out playerId))
            {
                _connectionPlayers.Remove(connection.connectionId);
                _clients.Remove(playerId);
            }
        }

        public void ResetInbox()
        {
            _inbox.Clear();
        }

        public void Send(
            uint recipientId, byte[] data, int offset, int length, SimDelivery delivery)
        {
            if (!_registered || data == null || offset < 0 || length < 0
                || offset + length > data.Length)
            {
                return;
            }

            byte[] framed = new byte[length];
            Buffer.BlockCopy(data, offset, framed, 0, length);
            int channel = delivery == SimDelivery.ReliableOrdered
                ? Channels.Reliable
                : Channels.Unreliable;

            if (_localPeerId == SimProtocol.ServerPeerId && NetworkServer.active)
            {
                NetworkConnectionToClient connection;
                if (!_clients.TryGetValue(recipientId, out connection))
                {
                    return;
                }
                if (delivery == SimDelivery.ReliableOrdered)
                {
                    connection.Send(new KartSimReliableMessage { Data = framed }, channel);
                }
                else
                {
                    connection.Send(new KartSimUnreliableMessage { Data = framed }, channel);
                }
            }
            else if (recipientId == SimProtocol.ServerPeerId && NetworkClient.active)
            {
                if (delivery == SimDelivery.ReliableOrdered)
                {
                    NetworkClient.Send(new KartSimReliableMessage { Data = framed }, channel);
                }
                else
                {
                    NetworkClient.Send(new KartSimUnreliableMessage { Data = framed }, channel);
                }
            }
        }

        public bool TryReceive(out SimTransportMessage message)
        {
            if (_inbox.Count == 0)
            {
                message = default(SimTransportMessage);
                return false;
            }
            message = _inbox.Dequeue();
            return true;
        }

        private void OnClientUnreliable(KartSimUnreliableMessage message)
        {
            Enqueue(SimProtocol.ServerPeerId, message.Data, SimDelivery.Unreliable);
        }

        private void OnClientReliable(KartSimReliableMessage message)
        {
            Enqueue(SimProtocol.ServerPeerId, message.Data, SimDelivery.ReliableOrdered);
        }

        private void OnServerUnreliable(
            NetworkConnectionToClient sender, KartSimUnreliableMessage message)
        {
            EnqueueAuthenticated(sender, message.Data, SimDelivery.Unreliable);
        }

        private void OnServerReliable(
            NetworkConnectionToClient sender, KartSimReliableMessage message)
        {
            EnqueueAuthenticated(sender, message.Data, SimDelivery.ReliableOrdered);
        }

        private void EnqueueAuthenticated(
            NetworkConnectionToClient sender, byte[] data, SimDelivery delivery)
        {
            uint playerId;
            if (sender != null
                && _connectionPlayers.TryGetValue(sender.connectionId, out playerId))
            {
                Enqueue(playerId, data, delivery);
            }
        }

        private void Enqueue(uint senderId, byte[] data, SimDelivery delivery)
        {
            if (data == null)
            {
                return;
            }
            SimTransportMessage message = new SimTransportMessage();
            message.SenderId = senderId;
            message.Payload = new ArraySegment<byte>(data, 0, data.Length);
            message.Delivery = delivery;
            _inbox.Enqueue(message);
        }
    }
}
#endif

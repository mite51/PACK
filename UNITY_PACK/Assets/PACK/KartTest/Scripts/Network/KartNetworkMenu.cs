#if MIRROR
using Mirror;
using UnityEngine;

namespace PACK.KartTest.Network
{
    /// <summary>Small host/join lobby kept in-scene so the test needs no separate menu scene.</summary>
    public sealed class KartNetworkMenu : MonoBehaviour
    {
        public string address = "localhost";

        private void OnGUI()
        {
            NetworkManager manager = NetworkManager.singleton;
            if (manager == null)
            {
                return;
            }

            const float x = 10.0f;
            float y = 150.0f;
            GUI.Box(new Rect(x, y, 280.0f, 160.0f), "Kart Network Lobby");
            y += 28.0f;

            bool serverActive = NetworkServer.active;
            bool clientActive = NetworkClient.active;
            if (!serverActive && !clientActive)
            {
                address = GUI.TextField(new Rect(x + 10.0f, y, 260.0f, 22.0f), address);
                manager.networkAddress = address;
                y += 29.0f;
                if (GUI.Button(new Rect(x + 10.0f, y, 80.0f, 28.0f), "Host"))
                {
                    manager.StartHost();
                }
                if (GUI.Button(new Rect(x + 100.0f, y, 80.0f, 28.0f), "Join"))
                {
                    manager.StartClient();
                }
                if (GUI.Button(new Rect(x + 190.0f, y, 80.0f, 28.0f), "Server"))
                {
                    manager.StartServer();
                }
                y += 36.0f;
                GUI.Label(new Rect(x + 10.0f, y, 260.0f, 42.0f),
                    "Host in one build/editor, then Join its address from another build.");
                return;
            }

            KartNetworkManager kart = manager as KartNetworkManager;
            if (serverActive && kart != null && !kart.MatchStarted)
            {
                GUI.Label(new Rect(x + 10.0f, y, 260.0f, 22.0f),
                    "Players in lobby: " + kart.ConnectedCount);
                y += 27.0f;
                if (GUI.Button(new Rect(x + 10.0f, y, 260.0f, 28.0f), "Start Match"))
                {
                    kart.StartMatch();
                }
                y += 36.0f;
            }
            else
            {
                GUI.Label(new Rect(x + 10.0f, y, 260.0f, 22.0f),
                    serverActive ? "Hosting match" : "Connected to " + manager.networkAddress);
                y += 29.0f;
            }

            if (GUI.Button(new Rect(x + 10.0f, y, 260.0f, 28.0f), "Disconnect"))
            {
                if (NetworkServer.active && NetworkClient.active) manager.StopHost();
                else if (NetworkClient.active) manager.StopClient();
                else if (NetworkServer.active) manager.StopServer();
            }
        }
    }
}
#endif

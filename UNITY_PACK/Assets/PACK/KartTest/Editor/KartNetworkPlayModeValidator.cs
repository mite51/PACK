#if MIRROR
using System;
using System.Reflection;
using Mirror;
using PACK.KartTest.Network;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UNDPWR.Rollback;

namespace PACK.KartTest.Editor
{
    /// <summary>Command-line host smoke test for the generated network scene.</summary>
    internal static class KartNetworkPlayModeValidator
    {
        private const string ScenePath =
            "Assets/PACK/KartTest/Scenes/KartTrackNetworkTest.unity";
        private const double TimeoutSeconds = 30.0;
        private const int JoinTick = 20;
        private const int LeaveTick = 50;
        private const int RequiredTicks = 90;

        private static double _startedAt;
        private static bool _hostRequested;
        private static bool _joinRebuilt;
        private static bool _leaveRebuilt;
        private static bool _runtimeError;

        public static void RunFromCommandLine()
        {
            _startedAt = EditorApplication.timeSinceStartup;
            _hostRequested = false;
            _joinRebuilt = false;
            _leaveRebuilt = false;
            _runtimeError = false;
            Application.logMessageReceived += OnLogMessage;
            EditorApplication.update += ValidateUpdate;
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            EditorApplication.EnterPlaymode();
        }

        private static void ValidateUpdate()
        {
            if (EditorApplication.timeSinceStartup - _startedAt > TimeoutSeconds)
            {
                Finish(false, "Timed out while starting the host match.");
                return;
            }
            if (!EditorApplication.isPlaying)
            {
                return;
            }

            KartNetworkManager manager = NetworkManager.singleton as KartNetworkManager;
            if (manager == null)
            {
                return;
            }
            if (!NetworkServer.active && !NetworkClient.active && !_hostRequested)
            {
                _hostRequested = true;
                manager.StartHost();
                return;
            }
            if (NetworkServer.active && manager.ConnectedCount > 0 && !manager.MatchStarted)
            {
                manager.StartMatch();
            }

            KartNetworkSessionHub hub = KartNetworkSessionHub.Instance;
            if (hub != null && hub.HasMatch && hub.CurrentTick >= JoinTick && !_joinRebuilt)
            {
                _joinRebuilt = true;
                if (!RebuildRoster(hub, new uint[] { 1u, 2u }, "join")) return;
            }
            if (hub != null && hub.HasMatch && hub.CurrentTick >= LeaveTick && !_leaveRebuilt)
            {
                _leaveRebuilt = true;
                if (!RebuildRoster(hub, new uint[] { 1u }, "leave")) return;
            }
            if (hub != null && hub.HasMatch && hub.CurrentTick >= RequiredTicks)
            {
                Finish(!_runtimeError, string.Format(
                    "Host simulated through tick {0} after join and leave rebuilds; runtime errors={1}.",
                    hub.CurrentTick, _runtimeError));
            }
        }

        private static bool RebuildRoster(
            KartNetworkSessionHub hub, uint[] roster, string operation)
        {
            try
            {
                FieldInfo field = typeof(KartNetworkSessionHub).GetField(
                    "_match", BindingFlags.Instance | BindingFlags.NonPublic);
                KartNetworkMatch match = field != null
                    ? field.GetValue(hub) as KartNetworkMatch
                    : null;
                SimRebuildState rebuild;
                if (match == null || !match.ProduceRebuild(roster, out rebuild))
                {
                    Finish(false, "Could not produce the " + operation + " roster rebuild.");
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                Finish(false, operation + " roster rebuild threw: " + ex);
                return false;
            }
        }

        private static void OnLogMessage(string condition, string stackTrace, LogType type)
        {
            if (type == LogType.Exception
                || (type == LogType.Error
                    && (condition.IndexOf("PhysX", StringComparison.OrdinalIgnoreCase) >= 0
                        || condition.IndexOf("KartNetwork", StringComparison.OrdinalIgnoreCase) >= 0)))
            {
                _runtimeError = true;
            }
        }

        private static void Finish(bool passed, string details)
        {
            Application.logMessageReceived -= OnLogMessage;
            EditorApplication.update -= ValidateUpdate;
            string message = "[KartNetworkPlayModeValidator] "
                + (passed ? "PASS: " : "FAIL: ") + details;
            if (passed) Debug.Log(message); else Debug.LogError(message);
            EditorApplication.Exit(passed ? 0 : 2);
        }
    }
}
#endif

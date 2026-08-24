using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace PACK.KartTest.Editor
{
    /// <summary>
    /// Creates the generated prefab-driven scene after these scripts compile in
    /// an open editor. One-shot files in Temp can request a rebuild and validation.
    /// </summary>
    [InitializeOnLoad]
    internal static class KartTestSceneAutoBuilder
    {
        private const string ScenePath = "Assets/PACK/KartTest/Scenes/KartRoundTrackTest.unity";
        private const string NetworkScenePath = "Assets/PACK/KartTest/Scenes/KartTrackNetworkTest.unity";
        private const string RebuildRequestFileName = "PACK_KartTest_Rebuild.request";
        private const string NetworkRebuildRequestFileName = "PACK_KartNetworkTest_Rebuild.request";
        private const string ValidationRequestFileName = "PACK_KartTest_Validate.request";
        private static bool _queued;

        private static string RebuildRequestPath => Path.GetFullPath(
            Path.Combine(Application.dataPath, "..", "Temp", RebuildRequestFileName));

        private static string ValidationRequestPath => Path.GetFullPath(
            Path.Combine(Application.dataPath, "..", "Temp", ValidationRequestFileName));

        private static string NetworkRebuildRequestPath => Path.GetFullPath(
            Path.Combine(Application.dataPath, "..", "Temp", NetworkRebuildRequestFileName));

        static KartTestSceneAutoBuilder()
        {
            QueueIfNeeded();
        }

        private static void QueueIfNeeded()
        {
            if (Application.isBatchMode
                || _queued
                || (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null
                    && AssetDatabase.LoadAssetAtPath<SceneAsset>(NetworkScenePath) != null
                    && !File.Exists(RebuildRequestPath)
                    && !File.Exists(NetworkRebuildRequestPath)
                    && !File.Exists(ValidationRequestPath)))
            {
                return;
            }

            _queued = true;
            EditorApplication.delayCall += BuildWhenReady;
        }

        private static void BuildWhenReady()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += BuildWhenReady;
                return;
            }

            try
            {
                bool buildLocal = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null
                    || File.Exists(RebuildRequestPath)
                    || File.Exists(ValidationRequestPath);
                bool buildNetwork = AssetDatabase.LoadAssetAtPath<SceneAsset>(NetworkScenePath) == null
                    || File.Exists(NetworkRebuildRequestPath);
                if (buildLocal)
                {
                    KartTestSceneBuilder.BuildFromCommandLine();
                }
                if (buildNetwork)
                {
                    KartTestSceneBuilder.BuildNetworkFromCommandLine();
                }
                if (File.Exists(ValidationRequestPath))
                {
                    EditorApplication.delayCall += KartTestPlayModeValidator.RunInEditor;
                }
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
            finally
            {
                if (File.Exists(RebuildRequestPath))
                {
                    File.Delete(RebuildRequestPath);
                }
                if (File.Exists(NetworkRebuildRequestPath))
                {
                    File.Delete(NetworkRebuildRequestPath);
                }
                if (File.Exists(ValidationRequestPath))
                {
                    File.Delete(ValidationRequestPath);
                }
            }
        }
    }
}

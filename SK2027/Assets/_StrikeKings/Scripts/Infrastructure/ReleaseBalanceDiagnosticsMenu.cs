#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using System.Threading;
using StrikeKings.Analytics;
using StrikeKings.Core;
using UnityEditor;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace StrikeKings.Infrastructure
{
    // Explicit editor-only, local export. No ordinary gameplay dependency and
    // no automatic publication during test runs or player sessions.
    internal static partial class ReleaseBalanceDiagnosticsMenu
    {
        private const string ContentPath = "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset";
        private const string Menu = "Tools/Strike Kings/Release Balance/";
        // Editor-only retained ownership: never silently discard a pending
        // cleanup or publication on a Play Mode transition without reload.
        // Publish clears these references after successful finalization.
        [NoAutoStaticsCleanup]
        private static AnalyticsBatchCoordinator active;
        [NoAutoStaticsCleanup]
        private static AnalyticsSettings policy;
        [NoAutoStaticsCleanup]
        private static string destination;

        [MenuItem(Menu + "Run Full Matrix and Save Diagnostics")]
        private static void Execute()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog("Release balance", "Exit Play Mode before running development diagnostics.", "OK");
                return;
            }
            if (active != null)
            {
                EditorUtility.DisplayDialog("Release balance", "A previous run is retained. Use Retry Cleanup / Save.", "OK");
                return;
            }

            var content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(ContentPath);
            if (content == null)
            {
                Debug.LogError("Release balance: release content asset was not found.");
                return;
            }

            string root = EditorUtility.OpenFolderPanel("Choose a local diagnostics destination", "", "");
            if (string.IsNullOrEmpty(root)) return;

            try
            {
                policy = new AnalyticsSettings(collectionEnabled: true, localPersistenceEnabled: true,
                    localExportEnabled: true);
                var plan = ReleaseBatchFactory.CreatePlan(content,
                    new[] { AIDifficulty.Easy, AIDifficulty.Medium, AIDifficulty.Hard }, 1, 2027,
                    Application.version, "1.1", "1.1.0");
                active = ReleaseBatchFactory.CreateCoordinator(content, plan, policy, continueOnFailure: true);
                destination = Path.Combine(root, "StrikeKings-Balance-" + active.LastSnapshot.BatchId.ToString("N"));
                Drive();
            }
            catch (Exception ex)
            {
                Debug.LogError("Release balance: " + ex.Message);
            }
            finally { EditorUtility.ClearProgressBar(); }
        }

        private static void Drive()
        {
            while (!active.LastSnapshot.IsTerminal)
            {
                var snapshot = active.LastSnapshot;
                if (snapshot.Status == AnalyticsBatchExecutionStatus.CleanupPending)
                {
                    Debug.LogError("Release balance cleanup is pending. Retained coordinator for explicit retry.");
                    return;
                }
                bool cancelled = EditorUtility.DisplayCancelableProgressBar("Strike Kings release balance",
                    $"{snapshot.AttemptedCount} / {snapshot.Plan.MatchCount} matches",
                    (float)snapshot.AttemptedCount / snapshot.Plan.MatchCount);
                var next = active.Advance(1, new CancellationToken(cancelled));
                if (!next.IsTerminal && next.Status != AnalyticsBatchExecutionStatus.Paused &&
                    next.Status != AnalyticsBatchExecutionStatus.CleanupPending)
                {
                    Debug.LogError("Release balance advance rejected: " + next.Status);
                    return;
                }
            }
            Publish();
        }

        [MenuItem(Menu + "Retry Cleanup / Save")]
        private static void Retry()
        {
            if (active == null || EditorApplication.isPlayingOrWillChangePlaymode) return;
            try
            {
                if (active.LastSnapshot.Status == AnalyticsBatchExecutionStatus.CleanupPending)
                {
                    active.RetryCleanup();
                    if (active.LastSnapshot.Status == AnalyticsBatchExecutionStatus.CleanupPending)
                    {
                        Debug.LogError("Release balance: cleanup remains pending; no new match started.");
                        return;
                    }
                }
                // Explicit retry finalizes the captured prefix rather than
                // silently resuming a potentially long experiment.
                if (!active.LastSnapshot.IsTerminal)
                    active.Advance(1, new CancellationToken(true));
                if (active.LastSnapshot.IsTerminal) Publish();
            }
            catch (Exception ex) { Debug.LogError("Release balance: " + ex.Message); }
        }

        private static void Publish()
        {
            var snapshot = active.LastSnapshot;
            var diagnostics = ReleaseBalanceDiagnostics.Build(snapshot);
            // Use the existing atomic batch archive for authoritative captures.
            // Keep derived diagnostics outside the immutable archive itself.
            var publication = new AnalyticsBatchPublisher(Path.Combine(destination, "archive"), policy)
                .Publish(snapshot, includeReports: false);
            if (!publication.IsPublished)
            {
                Debug.LogError("Release balance archive rejected: " + publication.Status +
                    " " + publication.CaptureFailure);
                return;
            }

            var utf8 = new UTF8Encoding(false);
            File.WriteAllText(Path.Combine(destination, "profile_summary.csv"), diagnostics.ProfileCsv, utf8);
            File.WriteAllText(Path.Combine(destination, "fighter_summary.csv"), diagnostics.FighterCsv, utf8);
            File.WriteAllText(Path.Combine(destination, "matchup_summary.csv"), diagnostics.MatchupCsv, utf8);
            Debug.Log($"Release balance {snapshot.Status}: {snapshot.SuccessfulCount}/{snapshot.Plan.MatchCount} " +
                "successful. Diagnostics saved to " + destination);
            active = null;
            policy = null;
            destination = null;
        }
    }
}
#endif

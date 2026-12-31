#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Profile;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace StrikeKings.Presentation
{
    public static class ReleaseWindowsBuildMenu
    {
        [MenuItem("Tools/Strike Kings/Release Build/Build Local Windows Player")]
        private static void BuildLocalPlayer()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling ||
                BuildPipeline.isBuildingPlayer)
            {
                EditorUtility.DisplayDialog("Local Windows build", "Exit Play Mode and finish compilation first.", "OK");
                return;
            }

            ReleaseBuildReadinessReport readiness;
            try
            {
                readiness = ReleaseBuildReadiness.Evaluate(ReleaseBuildConfigurationMenu.CaptureCurrent());
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                return;
            }
            Debug.Log(readiness.ToDisplayString());
            if (!readiness.CanBuild)
            {
                EditorUtility.DisplayDialog("Local Windows build",
                    "Resolve the blocking configuration issues first. See the Console.", "OK");
                return;
            }

            string parent = EditorUtility.OpenFolderPanel("Select an existing output folder outside the Unity project",
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "");
            if (string.IsNullOrEmpty(parent)) return;
            string folder;
            try
            {
                folder = ProposeOutputFolder(parent, Directory.GetParent(Application.dataPath).FullName,
                    DateTime.UtcNow, Guid.NewGuid());
            }
            catch (Exception exception)
            {
                EditorUtility.DisplayDialog("Local Windows build", exception.Message, "OK");
                return;
            }

            if (!EditorUtility.DisplayDialog("Build local Windows player",
                $"Profile: {readiness.Snapshot.ProfileName}\nWarnings: {readiness.WarningCount}\n\n" +
                $"Create standalone player in a new folder?\n{folder}\n\n" +
                "The player will not launch automatically or be published.", "Build", "Cancel")) return;

            bool createdFolder = false;
            try
            {
                // No existing outputs are removed or reused.
                if (Directory.Exists(folder) || File.Exists(folder))
                    throw new IOException("The output path already exists; choose a new build.");
                Directory.CreateDirectory(folder);
                createdFolder = true;
                var output = Path.Combine(folder, ReleaseWindowsBuildEvidence.ExecutableName);
                var profile = BuildProfile.GetActiveBuildProfile();
                var options = readiness.Snapshot.DevelopmentBuild ? BuildOptions.Development : BuildOptions.None;
                BuildReport report;
                if (profile != null)
                {
                    report = BuildPipeline.BuildPlayer(new BuildPlayerWithProfileOptions
                    {
                        buildProfile = profile,
                        locationPathName = output,
                        options = options
                    });
                }
                else
                {
                    report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                    {
                        scenes = readiness.Snapshot.Scenes.Where(s => s.Enabled).Select(s => s.Path).ToArray(),
                        locationPathName = output,
                        target = BuildTarget.StandaloneWindows64,
                        targetGroup = BuildTargetGroup.Standalone,
                        options = options
                    });
                }

                var evidence = report == null
                    ? ReleaseWindowsBuildEvidence.Inspect(BuildResult.Unknown, 0, 0, folder)
                    : ReleaseWindowsBuildEvidence.Inspect(report.summary.result, report.summary.totalErrors,
                        report.summary.totalWarnings, folder);

                var summary = report == null ? "No Unity BuildReport returned.\n" :
                    $"Build GUID: {report.summary.guid}\nTarget: {report.summary.platform}\n" +
                    $"Options: {report.summary.options}\nDuration: {report.summary.totalTime}\n" +
                    $"Size (bytes): {report.summary.totalSize}\n";
                var text = $"Strike Kings — local build evidence\nUTC: {DateTime.UtcNow:O}\n" +
                    $"Unity: {Application.unityVersion}\nOutput: {folder}\n" + summary +
                    readiness.ToDisplayString() + "\n" + evidence.Describe();
                File.WriteAllText(Path.Combine(folder, ReleaseWindowsBuildEvidence.ReportName), text);
                File.WriteAllText(Path.Combine(folder, ReleaseWindowsBuildEvidence.ChecklistName),
                    ReleaseWindowsBuildEvidence.CreateChecklist());
                Debug.Log(text);
                EditorUtility.DisplayDialog("Local Windows build",
                    evidence.ReadyForSmokeTest
                        ? "Build output is ready. Launch the executable manually and complete the smoke checklist."
                        : "Build output is incomplete or unsuccessful. Review the evidence file and Unity Console.",
                    "OK");
                EditorUtility.RevealInFinder(folder);
            }
            catch (Exception exception)
            {
                // Keep partial output and evidence for diagnostics; never report an exception as a success.
                Debug.LogException(exception);
                if (createdFolder && Directory.Exists(folder))
                {
                    try
                    {
                        File.WriteAllText(Path.Combine(folder, "StrikeKings-BuildException.txt"),
                            $"Build attempt failed or evidence export was interrupted.\nUTC: {DateTime.UtcNow:O}\n{exception}");
                    }
                    catch (Exception writeException) { Debug.LogException(writeException); }
                }
                EditorUtility.DisplayDialog("Local Windows build", "Build attempt interrupted. See the Console.", "OK");
            }
        }

        public static string ProposeOutputFolder(string parent, string projectRoot, DateTime utc, Guid attemptId)
        {
            if (string.IsNullOrWhiteSpace(parent)) throw new ArgumentException("Select an output folder.", nameof(parent));
            if (string.IsNullOrWhiteSpace(projectRoot)) throw new ArgumentException("Project root required.", nameof(projectRoot));
            string fullParent = Path.GetFullPath(parent);
            string fullRoot = Path.GetFullPath(projectRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string normalizedParent = fullParent.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (string.Equals(normalizedParent, fullRoot, StringComparison.OrdinalIgnoreCase) ||
                normalizedParent.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Choose an output folder outside the Unity project.", nameof(parent));
            if (!Directory.Exists(fullParent)) throw new DirectoryNotFoundException(fullParent);
            return Path.Combine(fullParent, $"StrikeKings-Smoke-{utc.ToUniversalTime():yyyyMMdd-HHmmss}-{attemptId:N}");
        }
    }
}
#endif

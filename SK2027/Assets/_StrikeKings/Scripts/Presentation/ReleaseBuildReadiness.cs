#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;

namespace StrikeKings.Presentation
{
    public enum ReleaseBuildIssueSeverity { Warning, Blocking }

    public sealed class ReleaseBuildSceneEntry
    {
        public string Path { get; }
        public bool Enabled { get; }

        public ReleaseBuildSceneEntry(string path, bool enabled)
        {
            Path = path ?? string.Empty;
            Enabled = enabled;
        }
    }

    public sealed class ReleaseBuildAssetStatus
    {
        public bool SceneExists { get; }
        public bool SceneValid { get; }
        public bool PrefabValid { get; }
        public bool ContentValid { get; }
        public string Details { get; }

        public ReleaseBuildAssetStatus(bool sceneExists, bool sceneValid, bool prefabValid, bool contentValid,
            string details = null)
        {
            SceneExists = sceneExists;
            SceneValid = sceneValid;
            PrefabValid = prefabValid;
            ContentValid = contentValid;
            Details = details ?? string.Empty;
        }
    }

    // Copy of the active editor configuration, independent of mutable
    // EditorBuildSettings and BuildProfile assets.
    public sealed class ReleaseBuildSnapshot
    {
        public string ProfileName { get; }
        public string CompanyName { get; }
        public string ProductName { get; }
        public string Version { get; }
        public BuildTarget ActiveTarget { get; }
        public bool WindowsSupportInstalled { get; }
        public bool InputSystemEnabled { get; }
        public bool DynamicInputUpdate { get; }
        public bool DevelopmentBuild { get; }
        public bool UniversalRenderPipeline { get; }
        public ReleaseBuildAssetStatus Assets { get; }
        public IReadOnlyList<ReleaseBuildSceneEntry> Scenes { get; }

        public ReleaseBuildSnapshot(string profileName, string companyName, string productName, string version,
            BuildTarget activeTarget, bool windowsSupportInstalled, bool inputSystemEnabled,
            bool dynamicInputUpdate, bool developmentBuild, bool universalRenderPipeline,
            ReleaseBuildAssetStatus assets, IEnumerable<ReleaseBuildSceneEntry> scenes)
        {
            ProfileName = profileName ?? string.Empty;
            CompanyName = companyName ?? string.Empty;
            ProductName = productName ?? string.Empty;
            Version = version ?? string.Empty;
            ActiveTarget = activeTarget;
            WindowsSupportInstalled = windowsSupportInstalled;
            InputSystemEnabled = inputSystemEnabled;
            DynamicInputUpdate = dynamicInputUpdate;
            DevelopmentBuild = developmentBuild;
            UniversalRenderPipeline = universalRenderPipeline;
            Assets = assets ?? throw new ArgumentNullException(nameof(assets));
            Scenes = Array.AsReadOnly((scenes ?? throw new ArgumentNullException(nameof(scenes))).ToArray());
            if (Scenes.Any(s => s == null)) throw new ArgumentException("Null scene entry.", nameof(scenes));
        }
    }

    public sealed class ReleaseBuildIssue
    {
        public string Code { get; }
        public ReleaseBuildIssueSeverity Severity { get; }
        public string Message { get; }

        internal ReleaseBuildIssue(string code, ReleaseBuildIssueSeverity severity, string message)
        {
            Code = code;
            Severity = severity;
            Message = message;
        }
    }

    public sealed class ReleaseBuildReadinessReport
    {
        public ReleaseBuildSnapshot Snapshot { get; }
        public IReadOnlyList<ReleaseBuildIssue> Issues { get; }
        public int BlockingCount => Issues.Count(i => i.Severity == ReleaseBuildIssueSeverity.Blocking);
        public int WarningCount => Issues.Count(i => i.Severity == ReleaseBuildIssueSeverity.Warning);
        public bool CanBuild => BlockingCount == 0;

        internal ReleaseBuildReadinessReport(ReleaseBuildSnapshot snapshot, IEnumerable<ReleaseBuildIssue> issues)
        {
            Snapshot = snapshot;
            Issues = Array.AsReadOnly(issues.ToArray());
        }

        public string ToDisplayString()
        {
            var text = new StringBuilder();
            text.AppendLine("Strike Kings — release configuration");
            text.AppendLine($"Profile: {Snapshot.ProfileName}");
            text.AppendLine($"Identity: {Snapshot.CompanyName} / {Snapshot.ProductName} / {Snapshot.Version}");
            text.AppendLine($"Active target: {Snapshot.ActiveTarget}");
            text.AppendLine($"Blocking: {BlockingCount}; warnings: {WarningCount}");
            text.AppendLine(CanBuild ? "Configuration passes readiness checks." : "Configuration is not ready.");
            foreach (var issue in Issues)
                text.AppendLine($"[{issue.Severity}] {issue.Code}: {issue.Message}");
            if (!string.IsNullOrEmpty(Snapshot.Assets.Details)) text.AppendLine(Snapshot.Assets.Details);
            text.AppendLine("This report does not certify a compiled player or a store release.");
            return text.ToString();
        }
    }

    public static class ReleaseBuildReadiness
    {
        public const string ReleaseScenePath = "Assets/_StrikeKings/Scenes/ReleaseFrontEnd.unity";
        public const string DevelopmentScenePath = "Assets/_StrikeKings/Scenes/Development.unity";
        public const string ReleasePrefabPath = "Assets/_StrikeKings/Prefabs/ReleaseFrontEnd.prefab";
        public const string ReleaseContentPath = "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset";
        public const string ExpectedCompany = "Resolve Synthesis";
        public const string ExpectedProduct = "Strike Kings";
        public const BuildTarget ExpectedTarget = BuildTarget.StandaloneWindows64;

        public static ReleaseBuildReadinessReport Evaluate(ReleaseBuildSnapshot snapshot)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            var issues = new List<ReleaseBuildIssue>();
            void Block(string code, string message) =>
                issues.Add(new ReleaseBuildIssue(code, ReleaseBuildIssueSeverity.Blocking, message));
            void Warn(string code, string message) =>
                issues.Add(new ReleaseBuildIssue(code, ReleaseBuildIssueSeverity.Warning, message));

            var assets = snapshot.Assets;
            if (!assets.SceneExists) Block("BR001", "Release front-end scene is missing.");
            if (!assets.SceneValid) Block("BR002", "Release scene wiring is invalid.");
            if (!assets.PrefabValid) Block("BR003", "Release front-end prefab wiring is invalid.");
            if (!assets.ContentValid) Block("BR004", "Approved release content is missing or invalid.");

            var enabled = snapshot.Scenes.Where(s => s.Enabled).ToArray();
            if (enabled.Length == 0 || !IsRelease(enabled[0].Path))
                Block("BR005", "ReleaseFrontEnd must be the first enabled scene.");
            if (enabled.Any(s => !IsRelease(s.Path)))
                Block("BR006", "Only the approved release front-end scene may be enabled in this build.");
            if (snapshot.Scenes.Count(s => IsRelease(s.Path)) > 1)
                Block("BR007", "Release front-end scene is registered more than once.");
            if (!snapshot.WindowsSupportInstalled)
                Block("BR008", "Windows standalone build support is not available in this Editor.");
            if (snapshot.ActiveTarget != ExpectedTarget)
                Block("BR009", "Switch the active build target to Windows standalone (64-bit).");
            if (!snapshot.InputSystemEnabled)
                Block("BR010", "The new Input System must be enabled.");
            if (!snapshot.DynamicInputUpdate)
                Block("BR011", "Input System must process events in Dynamic Update for the release UI.");
            if (!IsThreePartVersion(snapshot.Version))
                Block("BR012", "Use a three-part numeric player version, such as 0.0.1.");
            if (snapshot.CompanyName != ExpectedCompany || snapshot.ProductName != ExpectedProduct)
                Warn("BR013", "Company or product name differs from the approved release identity.");
            if (snapshot.DevelopmentBuild)
                Warn("BR014", "Development Build is enabled; review before preparing a distribution build.");
            if (!snapshot.UniversalRenderPipeline)
                Warn("BR015", "The current render pipeline is not the expected Universal Render Pipeline.");

            return new ReleaseBuildReadinessReport(snapshot, issues);
        }

        private static bool IsThreePartVersion(string version)
        {
            if (string.IsNullOrEmpty(version) || !string.Equals(version, version.Trim(), StringComparison.Ordinal))
                return false;
            var parts = version.Split('.');
            return parts.Length == 3 && parts.All(part => part.Length > 0 &&
                part.All(c => c >= '0' && c <= '9')) && Version.TryParse(version, out _);
        }

        private static bool IsRelease(string path) => string.Equals(path, ReleaseScenePath, StringComparison.Ordinal);

        // Pure, idempotent proposed scene-list change. Preserve existing
        // non-release scene entries as disabled; never delete scene assets.
        public static IReadOnlyList<ReleaseBuildSceneEntry> ProposeReleaseSceneList(IEnumerable<ReleaseBuildSceneEntry> scenes)
        {
            if (scenes == null) throw new ArgumentNullException(nameof(scenes));
            var result = new List<ReleaseBuildSceneEntry> { new ReleaseBuildSceneEntry(ReleaseScenePath, true) };
            foreach (var scene in scenes)
            {
                if (scene == null) throw new ArgumentException("Null scene entry.", nameof(scenes));
                if (!IsRelease(scene.Path) && !string.IsNullOrWhiteSpace(scene.Path))
                    result.Add(new ReleaseBuildSceneEntry(scene.Path, false));
            }
            return Array.AsReadOnly(result.ToArray());
        }
    }
}
#endif

using System.Linq;
using NUnit.Framework;
using StrikeKings.Presentation;
using UnityEditor;
using UnityEngine.SceneManagement;

public sealed class ReleaseBuildReadinessTests
{
    private static ReleaseBuildSceneEntry Release(bool enabled = true) =>
        new ReleaseBuildSceneEntry(ReleaseBuildReadiness.ReleaseScenePath, enabled);
    private static ReleaseBuildSceneEntry Development(bool enabled = true) =>
        new ReleaseBuildSceneEntry(ReleaseBuildReadiness.DevelopmentScenePath, enabled);

    private static ReleaseBuildSnapshot Snapshot(bool sceneExists = true, bool sceneValid = true,
        bool prefabValid = true, bool contentValid = true, bool windows = true, bool input = true,
        bool dynamicUpdate = true, bool dev = false, bool urp = true,
        BuildTarget target = BuildTarget.StandaloneWindows64, string version = "0.0.1",
        string company = ReleaseBuildReadiness.ExpectedCompany,
        string product = ReleaseBuildReadiness.ExpectedProduct,
        ReleaseBuildSceneEntry[] scenes = null) =>
        new ReleaseBuildSnapshot("Test profile", company, product, version, target, windows, input,
            dynamicUpdate, dev, urp, new ReleaseBuildAssetStatus(sceneExists, sceneValid, prefabValid, contentValid),
            scenes ?? new[] { Release(), Development(false) });

    [Test]
    public void ApprovedConfiguration_HasNoIssues()
    {
        var report = ReleaseBuildReadiness.Evaluate(Snapshot());
        Assert.That(report.CanBuild, Is.True);
        Assert.That(report.Issues, Is.Empty);
    }

    [TestCase("0.0.1", true)]
    [TestCase("1.2.3", true)]
    [TestCase("0.0.0", true)]
    [TestCase("1.2", false)]
    [TestCase("1.2.3.4", false)]
    [TestCase("v1.2.3", false)]
    [TestCase("1.2.3-beta", false)]
    [TestCase(" 1.2.3", false)]
    [TestCase("", false)]
    public void Version_RequiresThreeNumericParts(string version, bool valid)
    {
        var report = ReleaseBuildReadiness.Evaluate(Snapshot(version: version));
        Assert.That(report.CanBuild, Is.EqualTo(valid));
        Assert.That(report.Issues.Any(i => i.Code == "BR012"), Is.EqualTo(!valid));
    }

    [TestCase("BR001")]
    [TestCase("BR002")]
    [TestCase("BR003")]
    [TestCase("BR004")]
    [TestCase("BR005")]
    [TestCase("BR006")]
    [TestCase("BR007")]
    [TestCase("BR008")]
    [TestCase("BR009")]
    [TestCase("BR010")]
    [TestCase("BR011")]
    public void UnsafeConfiguration_ReportsBlockingIssue(string code)
    {
        var snapshot = Snapshot(
            sceneExists: code != "BR001", sceneValid: code != "BR002",
            prefabValid: code != "BR003", contentValid: code != "BR004",
            windows: code != "BR008", input: code != "BR010", dynamicUpdate: code != "BR011",
            target: code == "BR009" ? BuildTarget.StandaloneLinux64 : BuildTarget.StandaloneWindows64,
            scenes: code == "BR005" ? new[] { Release(false), Development(false) } :
                code == "BR006" ? new[] { Release(), Development() } :
                code == "BR007" ? new[] { Release(), Release(false) } : new[] { Release() });
        var report = ReleaseBuildReadiness.Evaluate(snapshot);
        Assert.That(report.CanBuild, Is.False);
        Assert.That(report.BlockingCount, Is.EqualTo(1));
        Assert.That(report.Issues.Single().Code, Is.EqualTo(code));
        Assert.That(report.Issues.Single().Severity, Is.EqualTo(ReleaseBuildIssueSeverity.Blocking));
    }

    [Test]
    public void DevelopmentFirst_IsNotAValidReleaseStartup()
    {
        var report = ReleaseBuildReadiness.Evaluate(Snapshot(scenes: new[] { Development(), Release() }));
        Assert.That(report.Issues.Select(i => i.Code), Is.EquivalentTo(new[] { "BR005", "BR006" }));
    }

    [Test]
    public void NonBlockingWarnings_DoNotClaimBuildFailure()
    {
        var report = ReleaseBuildReadiness.Evaluate(Snapshot(company: "Local", product: "Prototype",
            dev: true, urp: false));
        Assert.That(report.CanBuild, Is.True);
        Assert.That(report.WarningCount, Is.EqualTo(3));
        Assert.That(report.Issues.Select(i => i.Code), Is.EquivalentTo(new[] { "BR013", "BR014", "BR015" }));
    }

    [Test]
    public void ScenePlan_PreservesDevelopmentAndIsIdempotent()
    {
        const string extra = "Assets/Scenes/Test.unity";
        var original = new[] { Development(), Release(false), new ReleaseBuildSceneEntry(extra, true), Release() };
        var proposed = ReleaseBuildReadiness.ProposeReleaseSceneList(original);
        Assert.That(proposed.Select(s => s.Path), Is.EqualTo(new[]
        {
            ReleaseBuildReadiness.ReleaseScenePath, ReleaseBuildReadiness.DevelopmentScenePath, extra
        }));
        Assert.That(proposed.Select(s => s.Enabled), Is.EqualTo(new[] { true, false, false }));
        Assert.That(original[0].Enabled, Is.True);
        Assert.That(original[1].Enabled, Is.False);
        var second = ReleaseBuildReadiness.ProposeReleaseSceneList(proposed);
        Assert.That(second.Select(s => s.Path), Is.EqualTo(proposed.Select(s => s.Path)));
        Assert.That(second.Select(s => s.Enabled), Is.EqualTo(proposed.Select(s => s.Enabled)));
        Assert.That(ReleaseBuildReadiness.Evaluate(Snapshot(scenes: proposed.ToArray())).CanBuild, Is.True);
    }

    [Test]
    public void Snapshot_CopiesSceneEntryCollection()
    {
        var original = new[] { Release() };
        var snapshot = Snapshot(scenes: original);
        original[0] = Development();
        Assert.That(snapshot.Scenes.Single().Path, Is.EqualTo(ReleaseBuildReadiness.ReleaseScenePath));
    }

    [Test]
    public void InspectAssets_ApprovedAssetsPassWithoutChangingCurrentScene()
    {
        var active = SceneManager.GetActiveScene();
        int sceneCount = SceneManager.sceneCount;
        var assets = ReleaseBuildConfigurationMenu.InspectAssets();
        Assert.That(assets.SceneExists, Is.True, assets.Details);
        Assert.That(assets.SceneValid, Is.True, assets.Details);
        Assert.That(assets.PrefabValid, Is.True, assets.Details);
        Assert.That(assets.ContentValid, Is.True, assets.Details);
        Assert.That(SceneManager.GetActiveScene().handle, Is.EqualTo(active.handle));
        Assert.That(SceneManager.sceneCount, Is.EqualTo(sceneCount));
    }

    [Test]
    public void CaptureCurrent_ReadsEffectiveScenesAndPreservesProjectSettings()
    {
        var original = EditorBuildSettings.scenes;
        var active = SceneManager.GetActiveScene();
        string company = PlayerSettings.companyName;
        string product = PlayerSettings.productName;
        string version = PlayerSettings.bundleVersion;
        var snapshot = ReleaseBuildConfigurationMenu.CaptureCurrent();
        Assert.That(snapshot.Scenes.Select(s => s.Path), Is.EqualTo(original.Select(s => s.path)));
        Assert.That(snapshot.Scenes.Select(s => s.Enabled), Is.EqualTo(original.Select(s => s.enabled)));
        Assert.That(EditorBuildSettings.scenes.Select(s => s.path), Is.EqualTo(original.Select(s => s.path)));
        Assert.That(EditorBuildSettings.scenes.Select(s => s.enabled), Is.EqualTo(original.Select(s => s.enabled)));
        Assert.That(PlayerSettings.companyName, Is.EqualTo(company));
        Assert.That(PlayerSettings.productName, Is.EqualTo(product));
        Assert.That(PlayerSettings.bundleVersion, Is.EqualTo(version));
        Assert.That(SceneManager.GetActiveScene().handle, Is.EqualTo(active.handle));
    }
}

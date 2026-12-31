using System;
using System.IO;
using NUnit.Framework;
using StrikeKings.Presentation;
using UnityEditor.Build.Reporting;

public sealed class ReleaseWindowsBuildEvidenceTests
{
    [TestCase(BuildResult.Succeeded, 0, true, true, true, true)]
    [TestCase(BuildResult.Succeeded, 1, true, true, true, false)]
    [TestCase(BuildResult.Succeeded, 0, false, true, true, false)]
    [TestCase(BuildResult.Succeeded, 0, true, false, true, false)]
    [TestCase(BuildResult.Succeeded, 0, true, true, false, false)]
    [TestCase(BuildResult.Failed, 0, true, true, true, false)]
    [TestCase(BuildResult.Cancelled, 0, true, true, true, false)]
    [TestCase(BuildResult.Unknown, 0, true, true, true, false)]
    public void Readiness_RequiresSuccessfulBuildAndAllRequiredOutputs(BuildResult result, int errors,
        bool exe, bool data, bool dll, bool expected)
    {
        var evidence = new ReleaseWindowsBuildEvidence(result, errors, 0, exe, data, dll);
        Assert.That(evidence.ReadyForSmokeTest, Is.EqualTo(expected));
        StringAssert.Contains("Standalone player smoke test: NOT RUN", evidence.Describe());
    }

    [Test]
    public void Warnings_AreRetainedWithoutClaimingSmokeTestPassed()
    {
        var evidence = new ReleaseWindowsBuildEvidence(BuildResult.Succeeded, 0, 3, true, true, true);
        Assert.That(evidence.ReadyForSmokeTest, Is.True);
        StringAssert.Contains("warnings: 3", evidence.Describe());
        StringAssert.Contains("NOT RUN", evidence.Describe());
    }

    [Test]
    public void Inspect_ReportsActualFilesAndDoesNotModifyThem()
    {
        string folder = Path.Combine(Path.GetTempPath(), "SKTest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var empty = ReleaseWindowsBuildEvidence.Inspect(BuildResult.Succeeded, 0, 0, folder);
            Assert.That(empty.ReadyForSmokeTest, Is.False);
            var exe = Path.Combine(folder, ReleaseWindowsBuildEvidence.ExecutableName);
            File.WriteAllText(exe, "fixture");
            Directory.CreateDirectory(Path.Combine(folder, ReleaseWindowsBuildEvidence.DataDirectoryName));
            File.WriteAllText(Path.Combine(folder, "UnityPlayer.dll"), "fixture");
            var complete = ReleaseWindowsBuildEvidence.Inspect(BuildResult.Succeeded, 0, 1, folder);
            Assert.That(complete.ReadyForSmokeTest, Is.True);
            Assert.That(File.ReadAllText(exe), Is.EqualTo("fixture"));
            Assert.That(Directory.GetFiles(folder).Length, Is.EqualTo(2));
        }
        finally { Directory.Delete(folder, true); }
    }

    [Test]
    public void Inspect_FailedResultCannotPassEvenWithCompleteOutput()
    {
        string folder = Path.Combine(Path.GetTempPath(), "SKTest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllText(Path.Combine(folder, ReleaseWindowsBuildEvidence.ExecutableName), "fixture");
            Directory.CreateDirectory(Path.Combine(folder, ReleaseWindowsBuildEvidence.DataDirectoryName));
            File.WriteAllText(Path.Combine(folder, "UnityPlayer.dll"), "fixture");
            Assert.That(ReleaseWindowsBuildEvidence.Inspect(BuildResult.Failed, 1, 0, folder).ReadyForSmokeTest,
                Is.False);
        }
        finally { Directory.Delete(folder, true); }
    }

    [Test]
    public void Checklist_AllTenItemsArePending()
    {
        string checklist = ReleaseWindowsBuildEvidence.CreateChecklist();
        for (int i = 1; i <= 10; i++)
            StringAssert.Contains($"{i:00} [NOT RUN]", checklist);
        StringAssert.Contains("Overall smoke result: NOT RUN", checklist);
    }

    [Test]
    public void OutputPlan_RejectsProjectAndItsChildren()
    {
        string root = Path.Combine(Path.GetTempPath(), "SKProject-" + Guid.NewGuid().ToString("N"));
        Assert.Throws<ArgumentException>(() => ReleaseWindowsBuildMenu.ProposeOutputFolder(root, root,
            DateTime.UtcNow, Guid.NewGuid()));
        Assert.Throws<ArgumentException>(() => ReleaseWindowsBuildMenu.ProposeOutputFolder(
            Path.Combine(root, "Assets"), root, DateTime.UtcNow, Guid.NewGuid()));
    }

    [Test]
    public void OutputPlan_UsesUniqueNewFolderWithoutCreatingIt()
    {
        string parent = Path.GetTempPath();
        string root = Path.Combine(parent, "SKProject-" + Guid.NewGuid().ToString("N"));
        var time = new DateTime(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc);
        var first = ReleaseWindowsBuildMenu.ProposeOutputFolder(parent, root, time, Guid.NewGuid());
        var second = ReleaseWindowsBuildMenu.ProposeOutputFolder(parent, root, time, Guid.NewGuid());
        Assert.That(first, Is.Not.EqualTo(second));
        StringAssert.StartsWith("StrikeKings-Smoke-20261231-120000-", Path.GetFileName(first));
        Assert.That(Directory.Exists(first), Is.False);
    }

    [Test]
    public void OutputPlan_RejectsNonexistentParent()
    {
        string missing = Path.Combine(Path.GetTempPath(), "SKMissing-" + Guid.NewGuid().ToString("N"));
        Assert.Throws<DirectoryNotFoundException>(() => ReleaseWindowsBuildMenu.ProposeOutputFolder(missing,
            Path.Combine(Path.GetTempPath(), "SKProject"), DateTime.UtcNow, Guid.NewGuid()));
    }
}

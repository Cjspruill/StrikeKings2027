using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Presentation;
using UnityEditor.Build.Reporting;

public sealed class ReleaseAcceptanceAuditTests
{
    [TestCase("01 [PASS] description", ReleaseAcceptanceCheck.Passed)]
    [TestCase("01 [FAIL] description", ReleaseAcceptanceCheck.Failed)]
    [TestCase("01 [NOT RUN] description", ReleaseAcceptanceCheck.NotRun)]
    [TestCase("01 [NOT TESTED] description", ReleaseAcceptanceCheck.NotRun)]
    [TestCase(null, ReleaseAcceptanceCheck.NotRun)]
    [TestCase("", ReleaseAcceptanceCheck.Invalid)]
    [TestCase("01 [PASSED]", ReleaseAcceptanceCheck.Invalid)]
    [TestCase("01 [PASS]suffix", ReleaseAcceptanceCheck.Invalid)]
    [TestCase("01 [PASS]\n01 [FAIL]", ReleaseAcceptanceCheck.Invalid)]
    [TestCase("01 [PASS]\n01 malformed", ReleaseAcceptanceCheck.Invalid)]
    [TestCase("010 [PASS]", ReleaseAcceptanceCheck.Invalid)]
    [TestCase("02 [FAIL]\r\n01 [PASS]\r\n03 [NOT RUN]", ReleaseAcceptanceCheck.Passed)]
    public void ReadCheck_RejectsAmbiguousOrMissingRows(string text, ReleaseAcceptanceCheck expected)
    {
        Assert.That(ReleaseAcceptanceAudit.ReadCheck(text, "01"), Is.EqualTo(expected));
    }

    [TestCase(-1, ReleaseAcceptanceCheck.Passed, ReleaseAcceptanceOutcome.Passed)]
    [TestCase(5, ReleaseAcceptanceCheck.NotRun, ReleaseAcceptanceOutcome.ControllerDeferred)]
    [TestCase(5, ReleaseAcceptanceCheck.Failed, ReleaseAcceptanceOutcome.Blocked)]
    [TestCase(5, ReleaseAcceptanceCheck.Invalid, ReleaseAcceptanceOutcome.Blocked)]
    [TestCase(0, ReleaseAcceptanceCheck.NotRun, ReleaseAcceptanceOutcome.Pending)]
    [TestCase(9, ReleaseAcceptanceCheck.Failed, ReleaseAcceptanceOutcome.Blocked)]
    public void Gate_OnlyAllowsControllerDeferredWhenEverythingElsePasses(int index,
        ReleaseAcceptanceCheck replacement, ReleaseAcceptanceOutcome expected)
    {
        var checks = Enumerable.Repeat(ReleaseAcceptanceCheck.Passed, 10).ToArray();
        if (index >= 0) checks[index] = replacement;
        var report = new ReleaseAcceptanceReport(ReleaseAcceptanceCheck.Passed, ReleaseAcceptanceCheck.Passed,
            ReleaseAcceptanceCheck.Passed, checks);
        Assert.That(report.Outcome, Is.EqualTo(expected));
    }

    [TestCase(ReleaseAcceptanceCheck.NotRun, ReleaseAcceptanceOutcome.Pending)]
    [TestCase(ReleaseAcceptanceCheck.Failed, ReleaseAcceptanceOutcome.Blocked)]
    [TestCase(ReleaseAcceptanceCheck.Invalid, ReleaseAcceptanceOutcome.Blocked)]
    public void Gate_BuildAndBothAutomatedSuitesAreRequired(ReleaseAcceptanceCheck status,
        ReleaseAcceptanceOutcome expected)
    {
        var pass = ReleaseAcceptanceCheck.Passed;
        var checks = Enumerable.Repeat(pass, 10).ToArray();
        Assert.That(new ReleaseAcceptanceReport(status, pass, pass, checks).Outcome, Is.EqualTo(expected));
        Assert.That(new ReleaseAcceptanceReport(pass, status, pass, checks).Outcome, Is.EqualTo(expected));
        Assert.That(new ReleaseAcceptanceReport(pass, pass, status, checks).Outcome, Is.EqualTo(expected));
    }

    [Test]
    public void Gate_CopiesChecksAndRequiresExactlyTen()
    {
        var pass = ReleaseAcceptanceCheck.Passed;
        var checks = Enumerable.Repeat(pass, 10).ToArray();
        var report = new ReleaseAcceptanceReport(pass, pass, pass, checks);
        checks[5] = ReleaseAcceptanceCheck.Failed;
        Assert.That(report.SmokeChecks[5], Is.EqualTo(pass));
        Assert.Throws<ArgumentException>(() => new ReleaseAcceptanceReport(pass, pass, pass, checks.Take(9)));
    }

    [Test]
    public void GeneratedTemplates_DoNotAttestToAnyCompletedTests()
    {
        string automated = ReleaseAcceptanceAudit.CreateAutomatedRecord();
        var report = ReleaseAcceptanceAudit.Evaluate(null, automated,
            ReleaseWindowsBuildEvidence.CreateChecklist(), null);
        Assert.That(report.EditMode, Is.EqualTo(ReleaseAcceptanceCheck.NotRun));
        Assert.That(report.PlayMode, Is.EqualTo(ReleaseAcceptanceCheck.NotRun));
        Assert.That(report.SmokeChecks.All(c => c == ReleaseAcceptanceCheck.NotRun), Is.True);
        Assert.That(report.Outcome, Is.EqualTo(ReleaseAcceptanceOutcome.Pending));
    }

    [TestCase("Build result: Failed\nErrors: 0; warnings: 0", ReleaseAcceptanceCheck.Failed)]
    [TestCase("Build result: Cancelled\nErrors: 0; warnings: 0", ReleaseAcceptanceCheck.Failed)]
    [TestCase("Build result: Unknown\nErrors: 0; warnings: 0", ReleaseAcceptanceCheck.Invalid)]
    [TestCase("Build result: Succeeded\nErrors: -1; warnings: 0", ReleaseAcceptanceCheck.Invalid)]
    [TestCase("Build result: Succeeded\nErrors: 0; warnings: 9999999999", ReleaseAcceptanceCheck.Invalid)]
    [TestCase("Build result: Succeeded\nBuild result: Failed\nErrors: 0; warnings: 0", ReleaseAcceptanceCheck.Invalid)]
    [TestCase("Ready for manual smoke test: YES", ReleaseAcceptanceCheck.Invalid)]
    public void BuildRecord_RejectsFailureOrInvalidEvidence(string text, ReleaseAcceptanceCheck expected)
    {
        Assert.That(ReleaseAcceptanceAudit.ReadBuild(text, Path.GetTempPath()), Is.EqualTo(expected));
    }

    [Test]
    public void RealRecordFormat_RequiresCurrentFilesAndAllRecordedChecks()
    {
        string folder = Path.Combine(Path.GetTempPath(), "SKAcceptance-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string build = new ReleaseWindowsBuildEvidence(BuildResult.Succeeded, 0, 2, true, true, true).Describe();
            Assert.That(ReleaseAcceptanceAudit.ReadBuild(build, folder), Is.EqualTo(ReleaseAcceptanceCheck.Failed));
            File.WriteAllText(Path.Combine(folder, ReleaseWindowsBuildEvidence.ExecutableName), "fixture");
            File.WriteAllText(Path.Combine(folder, "UnityPlayer.dll"), "fixture");
            Directory.CreateDirectory(Path.Combine(folder, ReleaseWindowsBuildEvidence.DataDirectoryName));
            Assert.That(ReleaseAcceptanceAudit.ReadBuild(build, folder), Is.EqualTo(ReleaseAcceptanceCheck.Passed));
            string automated = ReleaseAcceptanceAudit.CreateAutomatedRecord().Replace("[NOT RUN]", "[PASS]");
            string smoke = ReleaseWindowsBuildEvidence.CreateChecklist().Replace("[NOT RUN]", "[PASS]")
                .Replace("06 [PASS]", "06 [NOT TESTED]");
            var report = ReleaseAcceptanceAudit.Evaluate(build, automated, smoke, folder);
            Assert.That(report.Outcome, Is.EqualTo(ReleaseAcceptanceOutcome.ControllerDeferred));
            Assert.That(report.Describe(), Does.Contain("physical controller testing is still required"));
            File.Delete(Path.Combine(folder, "UnityPlayer.dll"));
            Assert.That(ReleaseAcceptanceAudit.Evaluate(build, automated, smoke, folder).Outcome,
                Is.EqualTo(ReleaseAcceptanceOutcome.Blocked));
        }
        finally { Directory.Delete(folder, true); }
    }
}

using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;
using UnityEditor;

public sealed class AnalyticsReleaseMatchSessionTests
{
    private const string ContentPath = "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset";
    private const string First = "fighter_abraxas";
    private const string Second = "fighter_bones";

    private static ReleaseMatchContent Content()
    {
        var content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(ContentPath);
        Assert.That(content, Is.Not.Null);
        return content;
    }

    private static AnalyticsSettings Enabled(bool persist = true)
        => new AnalyticsSettings(collectionEnabled: true, localPersistenceEnabled: persist,
            developmentHiddenHandDetailsRequested: true);

    private static AnalyticsReleaseMatchSession PvE(AnalyticsSettings policy,
        MatchInputScheme scheme = MatchInputScheme.KeyboardMouse, int humanSeat = 0,
        bool timing = false, string gameVersion = "2027-test")
    {
        var content = Content();
        var source = scheme == MatchInputScheme.Gamepad ? LocalInputDevice.Gamepad(7) : LocalInputDevice.KeyboardMouse;
        return AnalyticsReleaseMatchSession.Start(hook => ReleaseMatchSession.StartPlayerVsAI(
            content, scheme, AIDifficulty.Medium, 123, First, Second, humanSeat, source,
            beforeInitialize: hook), policy, gameVersion, "1.1", "1.1.0", timing);
    }

    private static AnalyticsReleaseMatchSession Local(AnalyticsSettings policy,
        MatchInputScheme scheme = MatchInputScheme.SharedKeyboardMouse, bool timing = false)
    {
        var content = Content();
        var first = scheme == MatchInputScheme.TwoGamepads ? LocalInputDevice.Gamepad(7) : LocalInputDevice.KeyboardMouse;
        var second = scheme == MatchInputScheme.SharedKeyboardMouse
            ? LocalInputDevice.KeyboardMouse : LocalInputDevice.Gamepad(8);
        return AnalyticsReleaseMatchSession.Start(hook => ReleaseMatchSession.StartLocal(
            content, scheme, 123, First, Second, first, second, beforeInitialize: hook),
            policy, "2027-test", "1.1", "1.1.0", timing);
    }

    private static void AssertStartup(AnalyticsReleaseMatchSession observed)
    {
        var controller = observed.Session.Controller;
        Assert.That(observed.CaptureIssue, Is.Null);
        Assert.That(observed.IsCaptureAttached, Is.True);
        Assert.That(observed.StartInfo, Is.Not.Null);
        Assert.That(observed.Metadata, Is.Not.Null);
        Assert.That(observed.StartInfo.MatchId, Is.EqualTo(controller.MatchId));
        Assert.That(observed.StartInfo.Seed, Is.EqualTo(123));
        Assert.That(observed.StartInfo.GameVersion, Is.EqualTo("2027-test"));
        Assert.That(observed.StartInfo.RulesVersion, Is.EqualTo("1.1"));
        Assert.That(observed.StartInfo.ContentRevision, Is.EqualTo("1.1.0"));
        Assert.That(observed.StartInfo.CardDatabaseRevision, Is.EqualTo("1.1.0"));
        Assert.That(AnalyticsContentFingerprint.IsValid(observed.StartInfo.ContentFingerprint), Is.True);
        Assert.That(observed.StartInfo.MatchMode, Is.EqualTo(controller.Mode.ToString()));
        Assert.That(observed.StartInfo.InputScheme, Is.EqualTo(controller.Settings.InputScheme.ToString()));
        Assert.That(observed.StartInfo.PlayerOneFighterId, Is.EqualTo(First));
        Assert.That(observed.StartInfo.PlayerTwoFighterId, Is.EqualTo(Second));
        Assert.That(observed.Metadata.IsAutomatedPlaytest, Is.False);
        Assert.That(observed.AcceptedEventCount, Is.EqualTo(controller.GameplayEventCount));
    }

    [TestCase(MatchInputScheme.KeyboardMouse, 0)]
    [TestCase(MatchInputScheme.KeyboardMouse, 1)]
    [TestCase(MatchInputScheme.Gamepad, 0)]
    [TestCase(MatchInputScheme.Gamepad, 1)]
    public void PvE_StartCapturesActualHumanAndAiEnrollment(MatchInputScheme scheme, int humanSeat)
    {
        using var observed = PvE(Enabled(), scheme, humanSeat);
        AssertStartup(observed);
        var human = humanSeat == 0 ? observed.Metadata.PlayerOne : observed.Metadata.PlayerTwo;
        var ai = humanSeat == 0 ? observed.Metadata.PlayerTwo : observed.Metadata.PlayerOne;
        Assert.That(human.ControllerType, Is.EqualTo("Human"));
        Assert.That(ai.ControllerType, Is.EqualTo("AI"));
        Assert.That(ai.AIDifficulty, Is.EqualTo("Medium"));
    }

    [TestCase(MatchInputScheme.SharedKeyboardMouse)]
    [TestCase(MatchInputScheme.TwoGamepads)]
    [TestCase(MatchInputScheme.MixedKeyboardMouseAndGamepad)]
    public void Local_StartCapturesBothHumanSeats(MatchInputScheme scheme)
    {
        using var observed = Local(Enabled(), scheme);
        AssertStartup(observed);
        Assert.That(observed.Metadata.PlayerOne.ControllerType, Is.EqualTo("Human"));
        Assert.That(observed.Metadata.PlayerTwo.ControllerType, Is.EqualTo("Human"));
    }

    [Test]
    public void CollectionDisabled_StillStartsWithoutObserverOrCapture()
    {
        using var observed = Local(new AnalyticsSettings());
        Assert.That(observed.Session.Controller.Status, Is.EqualTo(MatchStatus.Active));
        Assert.That(observed.StartInfo, Is.Null);
        Assert.That(observed.Metadata, Is.Null);
        Assert.That(observed.IsCaptureAttached, Is.False);
        observed.Dispose();
        Assert.That(observed.Capture, Is.Null);
        Assert.That(observed.SaveCapture(null), Is.EqualTo(AnalyticsSaveResult.Disabled));
    }

    [Test]
    public void InvalidAnalyticsVersion_DoesNotPreventReleaseGameplay()
    {
        using var observed = PvE(Enabled(), gameVersion: "");
        Assert.That(observed.CaptureIssue, Is.Not.Null);
        Assert.That(observed.Session.Controller.Status, Is.EqualTo(MatchStatus.Active));
        Assert.That(observed.IsCaptureAttached, Is.False);
    }

    [Test]
    public void Disposal_PublishesAbortBeforeDetachingAndRetainsFrozenCapture()
    {
        using var observed = PvE(Enabled());
        AssertStartup(observed);
        var id = observed.Session.Controller.MatchId;
        observed.Dispose();
        Assert.That(observed.Session.IsDisposed, Is.True);
        Assert.That(observed.IsCaptureAttached, Is.False);
        var capture = observed.Capture;
        Assert.That(capture, Is.Not.Null);
        Assert.That(capture.MatchId, Is.EqualTo(id));
        Assert.That(capture.Reason, Is.EqualTo(AnalyticsCaptureCloseReason.Aborted));
        Assert.That(capture.HasTerminalEvent, Is.True);
        Assert.That(capture.IsPartial, Is.False);
        Assert.That(capture.LastFullyProcessedSequence, Is.EqualTo(capture.LastSequenceNumber));
        Assert.That(capture.EventTally.GetCount(GameplayEventType.MatchAborted), Is.EqualTo(1));
        Assert.That(capture.EventTally.GetCount(GameplayEventType.MatchCompleted), Is.Zero);
        observed.Dispose();
        Assert.That(observed.Capture, Is.SameAs(capture));
    }

    [Test]
    public void ActiveTiming_ExplicitSuspensionIsObservedWithoutMutatingGameplay()
    {
        using var observed = Local(Enabled(), timing: true);
        var controller = observed.Session.Controller;
        int events = controller.GameplayEventCount;
        Assert.That(observed.TrySetSessionSuspended(true), Is.True);
        Assert.That(observed.TrySetSessionSuspended(false), Is.True);
        Assert.That(controller.Status, Is.EqualTo(MatchStatus.Active));
        Assert.That(controller.GameplayEventCount, Is.EqualTo(events));
        observed.Dispose();
        Assert.That(observed.Capture.ActiveGameplayDuration.HasValue, Is.True);
        Assert.That(observed.Capture.ActiveGameplayDuration.Value,
            Is.LessThanOrEqualTo(observed.Capture.CapturedElapsedDuration.Value));
    }

    [Test]
    public void ObservedAndUnobservedSessions_HaveIdenticalSeededOpening()
    {
        using var observed = Local(Enabled());
        using var control = Local(new AnalyticsSettings());
        var a = observed.Session.Controller;
        var b = control.Session.Controller;
        Assert.That(a.OpeningPlayer.PlayerId, Is.EqualTo(b.OpeningPlayer.PlayerId));
        Assert.That(a.GameplayEventCount, Is.EqualTo(b.GameplayEventCount));
        foreach (var pair in new[] { (a.PlayerOne, b.PlayerOne), (a.PlayerTwo, b.PlayerTwo) })
        {
            Assert.That(pair.Item1.Cards.Deck.GetOrderedCards().Select(c => c.InstanceId),
                Is.EqualTo(pair.Item2.Cards.Deck.GetOrderedCards().Select(c => c.InstanceId)));
            Assert.That(pair.Item1.GetCardsInZone(CardZone.Hand).Select(c => c.InstanceId),
                Is.EqualTo(pair.Item2.GetCardsInZone(CardZone.Hand).Select(c => c.InstanceId)));
        }
        observed.Dispose();
        Assert.That(b.Status, Is.EqualTo(MatchStatus.Active));
    }

    private sealed class TempRoot : IDisposable
    {
        internal string Name { get; } = Path.Combine(Path.GetTempPath(), "SK-Release-Analytics-" + Guid.NewGuid().ToString("N"));
        public void Dispose() { if (Directory.Exists(Name)) Directory.Delete(Name, true); }
    }

    [Test]
    public void ExplicitPersistence_RejectsLiveCaptureThenStoresAbortedRecordOnce()
    {
        using var root = new TempRoot();
        var policy = Enabled();
        var storage = new AnalyticsLocalStorage(root.Name, policy);
        using var observed = Local(policy);
        Assert.That(observed.SaveCapture(storage), Is.EqualTo(AnalyticsSaveResult.CaptureNotClosed));
        Assert.That(Directory.Exists(root.Name), Is.False);
        observed.Dispose();
        Assert.That(Directory.Exists(root.Name), Is.False);
        Assert.That(observed.SaveCapture(storage), Is.EqualTo(AnalyticsSaveResult.Saved));
        Assert.That(observed.SaveCapture(storage), Is.EqualTo(AnalyticsSaveResult.AlreadyStored));
        Assert.That(storage.Load(observed.Capture.MatchId, out var stored), Is.EqualTo(AnalyticsLoadResult.Loaded));
        Assert.That(stored.Kind, Is.EqualTo(AnalyticsStoredCaptureKind.Aborted));
        Assert.That(stored.Capture.Metadata.IsAutomatedPlaytest, Is.False);
    }

    [Test]
    public void PersistenceDisabled_RespectsRecorderPolicyEvenWithEnabledStorage()
    {
        using var root = new TempRoot();
        using var observed = Local(Enabled(persist: false));
        observed.Dispose();
        Assert.That(observed.Capture, Is.Not.Null);
        Assert.That(observed.SaveCapture(new AnalyticsLocalStorage(root.Name, Enabled())),
            Is.EqualTo(AnalyticsSaveResult.Disabled));
        Assert.That(Directory.Exists(root.Name), Is.False);
    }

    [Test]
    public void StorageFailure_DoesNotAffectAnotherLiveReleaseSession()
    {
        using var root = new TempRoot();
        using var observed = Local(Enabled());
        using var other = Local(Enabled());
        observed.Dispose();
        Directory.CreateDirectory(root.Name);
        string blocked = Path.Combine(root.Name, "blocked");
        File.WriteAllText(blocked, "not a directory");
        int before = other.Session.Controller.GameplayEventCount;
        Assert.That(observed.SaveCapture(new AnalyticsLocalStorage(blocked, Enabled())),
            Is.EqualTo(AnalyticsSaveResult.StorageUnavailable));
        Assert.That(other.Session.Controller.Status, Is.EqualTo(MatchStatus.Active));
        Assert.That(other.Session.Controller.GameplayEventCount, Is.EqualTo(before));
        Assert.That(other.IsCaptureAttached, Is.True);
    }
}

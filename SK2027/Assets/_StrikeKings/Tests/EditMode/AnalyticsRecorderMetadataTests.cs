using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public class AnalyticsRecorderMetadataTests : MatchFoundationIntegrationFixture
{
    private static AnalyticsRecorder Enabled() =>
        new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true), "2027.0-test", "1.1-test");

    private static void AssertStart(AnalyticsRecorder recorder, MatchController c)
    {
        var start = recorder.StartInfo;
        Assert.That(start, Is.Not.Null);
        Assert.That(start.MatchId, Is.EqualTo(c.MatchId));
        Assert.That(start.Seed, Is.EqualTo(c.Settings.Seed));
        Assert.That(start.MatchMode, Is.EqualTo(c.Settings.Mode.ToString()));
        Assert.That(start.OpeningPlayerIndex, Is.EqualTo(
            ReferenceEquals(c.OpeningPlayer, c.PlayerOne) ? 0 : 1));
        Assert.That(start.PlayerOneFighterId, Is.EqualTo(c.PlayerOne.Fighter.FighterId));
        Assert.That(start.PlayerTwoFighterId, Is.EqualTo(c.PlayerTwo.Fighter.FighterId));
        Assert.That(start.PlayerOneStartingDurability, Is.EqualTo(c.PlayerOne.Fighter.StartingDurability));
        Assert.That(start.PlayerTwoStartingDurability, Is.EqualTo(c.PlayerTwo.Fighter.StartingDurability));
        Assert.That(start.GameVersion, Is.EqualTo(recorder.GameVersion));
        Assert.That(start.RulesVersion, Is.EqualTo(recorder.RulesVersion));
        Assert.That(start.StartedAtUtc.Offset, Is.EqualTo(TimeSpan.Zero));
    }

    private static void AssertParticipant(AnalyticsParticipantRecord participant,
        int index, string fighterId, int durability, bool ai, AIDifficulty difficulty)
    {
        Assert.That(participant.PlayerIndex, Is.EqualTo(index));
        Assert.That(participant.FighterId, Is.EqualTo(fighterId));
        Assert.That(participant.StartingDurability, Is.EqualTo(durability));
        Assert.That(participant.ControllerType, Is.EqualTo(ai ? "AI" : "Human"));
        Assert.That(participant.AIDifficulty, Is.EqualTo(ai ? difficulty.ToString() : string.Empty));
    }

    private static void AssertMetadata(AnalyticsRecorder recorder,
        bool automated, bool firstAI, bool secondAI, AIDifficulty difficulty)
    {
        Assert.That(recorder.HasInitializedMetadata, Is.True);
        var start = recorder.StartInfo;
        var metadata = recorder.Metadata;
        Assert.That(metadata.GameVersion, Is.EqualTo(start.GameVersion));
        Assert.That(metadata.RulesVersion, Is.EqualTo(start.RulesVersion));
        Assert.That(metadata.StartedAtUtc, Is.EqualTo(start.StartedAtUtc));
        Assert.That(metadata.IsAutomatedPlaytest, Is.EqualTo(automated));
        AssertParticipant(metadata.PlayerOne, 0, start.PlayerOneFighterId,
            start.PlayerOneStartingDurability, firstAI, difficulty);
        AssertParticipant(metadata.PlayerTwo, 1, start.PlayerTwoFighterId,
            start.PlayerTwoStartingDurability, secondAI, difficulty);
    }

    private MatchController CreatePve(EffectCatalogTestFixture catalog,
        AIDifficulty difficulty = AIDifficulty.Easy, int seed = 123)
    {
        var settings = CreateSettings("Abraxas", "Bones", MatchMode.PlayerVsAI, seed);
        return MatchController.CreateReactionAware(new MatchSettings(
            settings.Mode, MatchInputScheme.KeyboardMouse, difficulty, settings.Seed,
            settings.CardDatabase, settings.PlayerOneFighter, settings.PlayerTwoFighter,
            settings.ReactionClaimDurationSeconds, catalog.Catalog));
    }

    [TestCase(0)]
    [TestCase(1)]
    public void Metadata_LocalPvpCapturesCommittedStartupAndBothHumanSeats(int opener)
    {
        int seed = Enumerable.Range(0, 1000).First(x => new Random(x).Next(0, 2) == opener);
        var c = CreateMatch("Abraxas", "Bones", MatchMode.LocalPlayerVsPlayer, seed);
        using var recorder = Enabled();
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(recorder.StartInfo, Is.Null);
        Assert.That(recorder.Metadata, Is.Null);
        Assert.That(recorder.HasInitializedMetadata, Is.False);
        DateTimeOffset before = DateTimeOffset.UtcNow;
        Assert.That(c.InitializeMatch().Success, Is.True);
        DateTimeOffset after = DateTimeOffset.UtcNow;
        AssertStart(recorder, c);
        Assert.That(recorder.StartInfo.OpeningPlayerIndex, Is.EqualTo(opener));
        Assert.That(recorder.StartInfo.StartedAtUtc, Is.InRange(before, after));
        AssertMetadata(recorder, false, false, false, AIDifficulty.None);
        Assert.That(recorder.AcceptedEventCount, Is.EqualTo(4L));
    }

    [TestCase(AIDifficulty.Easy, 0)]
    [TestCase(AIDifficulty.Easy, 1)]
    [TestCase(AIDifficulty.Medium, 0)]
    [TestCase(AIDifficulty.Medium, 1)]
    [TestCase(AIDifficulty.Hard, 0)]
    [TestCase(AIDifficulty.Hard, 1)]
    public void Metadata_PveUsesExplicitHumanEnrollmentNotOpeningSeat(AIDifficulty difficulty, int humanIndex)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var c = CreatePve(catalog, difficulty);
        using var recorder = Enabled();
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        AssertStart(recorder, c);
        Assert.That(recorder.Metadata, Is.Null);
        Assert.That(recorder.TryInitializeParticipants(null), Is.False);
        var start = recorder.StartInfo;
        int humanId = humanIndex == 0 ? c.PlayerOne.PlayerId : c.PlayerTwo.PlayerId;
        var router = new LocalInputRouter(c, humanId, LocalInputDevice.KeyboardMouse);
        var host = new MatchDecisionHost(c, router);
        int count = c.GameplayEventCount;
        Assert.That(recorder.TryInitializeParticipants(host), Is.True);
        AssertMetadata(recorder, false, humanIndex != 0, humanIndex != 1, difficulty);
        Assert.That(recorder.StartInfo, Is.SameAs(start));
        Assert.That(c.GameplayEventCount, Is.EqualTo(count));
        var metadata = recorder.Metadata;
        Assert.That(recorder.TryInitializeParticipants(host), Is.False);
        Assert.That(recorder.Metadata, Is.SameAs(metadata));
    }

    [TestCase(AIDifficulty.Easy)]
    [TestCase(AIDifficulty.Medium)]
    [TestCase(AIDifficulty.Hard)]
    public void Metadata_DevelopmentBatchUsesTwoAiSeats(AIDifficulty difficulty)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var c = CreatePve(catalog, difficulty);
        using var recorder = Enabled();
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        AssertStart(recorder, c);
        Assert.That(recorder.Metadata, Is.Null);
        var host = MatchDecisionHost.CreateDevelopmentBatch(c);
        Assert.That(recorder.TryInitializeParticipants(host), Is.True);
        AssertMetadata(recorder, true, true, true, difficulty);
        Assert.That(recorder.StartInfo.MatchMode, Is.EqualTo(MatchMode.PlayerVsAI.ToString()));
    }

    [Test]
    public void Metadata_RejectsForeignHostAndNeverReplacesBoundMetadata()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var c = CreatePve(catalog);
        using var other = CreatePve(catalog);
        using var recorder = Enabled();
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(other.InitializeMatch().Success, Is.True);
        var foreign = MatchDecisionHost.CreateDevelopmentBatch(other);
        Assert.That(recorder.TryInitializeParticipants(foreign), Is.False);
        Assert.That(recorder.Metadata, Is.Null);
        var first = new MatchDecisionHost(c,
            new LocalInputRouter(c, c.PlayerOne.PlayerId, LocalInputDevice.KeyboardMouse));
        Assert.That(recorder.TryInitializeParticipants(first), Is.True);
        var original = recorder.Metadata;
        var conflicting = MatchDecisionHost.CreateDevelopmentBatch(c);
        Assert.That(recorder.TryInitializeParticipants(conflicting), Is.False);
        Assert.That(recorder.Metadata, Is.SameAs(original));
        AssertMetadata(recorder, false, false, true, c.Settings.Difficulty);
    }

    [Test]
    public void Metadata_DeferredParticipantInitializationUsesFrozenStartupDurability()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var c = CreatePve(catalog);
        using var recorder = Enabled();
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        var start = recorder.StartInfo;
        Assert.That(c.PlayerOne.ResourceResolver.TryApplyDamage(1).Success, Is.True);
        Assert.That(c.PlayerOne.Durability.CurrentDurability,
            Is.EqualTo(start.PlayerOneStartingDurability - 1));
        var host = MatchDecisionHost.CreateDevelopmentBatch(c);
        Assert.That(recorder.TryInitializeParticipants(host), Is.True);
        AssertMetadata(recorder, true, true, true, c.Settings.Difficulty);
        Assert.That(recorder.Metadata.PlayerOne.StartingDurability,
            Is.EqualTo(start.PlayerOneStartingDurability));
    }

    [Test]
    public void Metadata_DisabledCollectionDoesNotCaptureStartOrParticipants()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var c = CreatePve(catalog);
        using var recorder = new AnalyticsRecorder(new AnalyticsSettings(
            collectionEnabled: false, localPersistenceEnabled: true,
            localExportEnabled: true, developmentHiddenHandDetailsRequested: true),
            "2027.0-test", "1.1-test");
        Assert.That(recorder.TryAttach(c), Is.False);
        Assert.That(c.InitializeMatch().Success, Is.True);
        var host = MatchDecisionHost.CreateDevelopmentBatch(c);
        Assert.That(recorder.TryInitializeParticipants(host), Is.False);
        Assert.That(recorder.StartInfo, Is.Null);
        Assert.That(recorder.Metadata, Is.Null);
        Assert.That(recorder.HasInitializedMetadata, Is.False);
        Assert.That(recorder.AcceptedEventCount, Is.Zero);
    }

    [Test]
    public void Metadata_InitializationAbortDoesNotInventStartup()
    {
        var c = CreateMatch();
        using var recorder = Enabled();
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.Match.TryBeginInitialization(), Is.True);
        Assert.That(c.AbortMatch().Success, Is.True);
        Assert.That(recorder.HasTerminalEvent, Is.True);
        Assert.That(recorder.HasStarted, Is.False);
        Assert.That(recorder.StartInfo, Is.Null);
        Assert.That(recorder.Metadata, Is.Null);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Metadata_DetachedOrTerminalRecorderCannotInitializeDeferredParticipants(bool terminal)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var c = CreatePve(catalog);
        using var recorder = Enabled();
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        var host = MatchDecisionHost.CreateDevelopmentBatch(c);
        var start = recorder.StartInfo;
        if (terminal)
            Assert.That(c.AbortMatch().Success, Is.True);
        else
            Assert.That(recorder.TryDetach(), Is.True);
        Assert.That(recorder.TryInitializeParticipants(host), Is.False);
        Assert.That(recorder.Metadata, Is.Null);
        Assert.That(recorder.StartInfo, Is.SameAs(start));
    }

    [Test]
    public void Metadata_ReplayedStartupCannotReplaceSnapshotOrParticipantRecords()
    {
        var c = CreateMatch("Abraxas", "Bones", MatchMode.LocalPlayerVsPlayer);
        using var recorder = Enabled();
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        var start = recorder.StartInfo;
        var metadata = recorder.Metadata;
        var entry = c.CreateGameplayHistorySnapshot().Events[0];
        long count = recorder.AcceptedEventCount;
        ((IGameplayEventObserver)recorder).OnGameplayEvent(entry);
        Assert.That(c.InitializeMatch().Success, Is.False);
        Assert.That(recorder.StartInfo, Is.SameAs(start));
        Assert.That(recorder.Metadata, Is.SameAs(metadata));
        Assert.That(recorder.AcceptedEventCount, Is.EqualTo(count));
    }

    [Test]
    public void Metadata_LegacyConstructorUsesExplicitUnspecifiedVersions()
    {
        var c = CreateMatch("Abraxas", "Bones", MatchMode.LocalPlayerVsPlayer);
        using var recorder = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(recorder.Metadata.GameVersion, Is.EqualTo(AnalyticsRecorder.UnspecifiedVersion));
        Assert.That(recorder.Metadata.RulesVersion, Is.EqualTo(AnalyticsRecorder.UnspecifiedVersion));
    }

    [TestCase(null, "1.1")]
    [TestCase("", "1.1")]
    [TestCase("2027", null)]
    [TestCase("2027", " ")]
    public void Metadata_ExplicitVersionsMustBeNonblank(string game, string rules)
    {
        Assert.Throws<ArgumentException>(() => new AnalyticsRecorder(
            new AnalyticsSettings(collectionEnabled: true), game, rules));
    }

    private sealed class MetadataProbe : IGameplayEventObserver
    {
        private readonly Action callback;
        internal MetadataProbe(Action callback) { this.callback = callback; }
        public void OnGameplayEvent(GameplayEvent entry) => callback();
    }

    [Test]
    public void Metadata_HostBindingDuringObserverDeliveryIsRejected()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var c = CreatePve(catalog);
        using var recorder = Enabled();
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        var host = MatchDecisionHost.CreateDevelopmentBatch(c);
        bool invoked = false;
        bool rejected = false;
        var probe = new MetadataProbe(() =>
        {
            invoked = true;
            rejected = !recorder.TryInitializeParticipants(host);
        });
        Assert.That(c.RegisterGameplayObserver(probe), Is.True);
        Assert.That(c.PlayerOne.ResourceResolver.TryApplyDamage(1).Success, Is.True);
        Assert.That(invoked && rejected, Is.True);
        Assert.That(recorder.Metadata, Is.Null);
        Assert.That(c.UnregisterGameplayObserver(probe), Is.True);
        Assert.That(recorder.TryInitializeParticipants(host), Is.True);
        AssertMetadata(recorder, true, true, true, c.Settings.Difficulty);
    }

    [Test]
    public void Metadata_CaptureDoesNotAdvanceGameplayRandomness()
    {
        var c = CreateMatch("Abraxas", "Bones", MatchMode.LocalPlayerVsPlayer, 404);
        var control = CreateMatch("Abraxas", "Bones", MatchMode.LocalPlayerVsPlayer, 404);
        using var recorder = Enabled();
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(control.InitializeMatch().Success, Is.True);
        Assert.That(recorder.Metadata, Is.Not.Null);
        Assert.That(GetHandIds(c.PlayerOne), Is.EqualTo(GetHandIds(control.PlayerOne)));
        Assert.That(GetHandIds(c.PlayerTwo), Is.EqualTo(GetHandIds(control.PlayerTwo)));
        Assert.That(GetOrderedDeckIds(c.PlayerOne), Is.EqualTo(GetOrderedDeckIds(control.PlayerOne)));
        Assert.That(GetOrderedDeckIds(c.PlayerTwo), Is.EqualTo(GetOrderedDeckIds(control.PlayerTwo)));
        for (int i = 0; i < 8; i++)
        {
            Assert.That(c.Randomness.NextGameplay(1, 7), Is.EqualTo(control.Randomness.NextGameplay(1, 7)));
            Assert.That(c.Randomness.NextPlanning(1, 7), Is.EqualTo(control.Randomness.NextPlanning(1, 7)));
            Assert.That(c.Randomness.NextNonGameplay(1, 7), Is.EqualTo(control.Randomness.NextNonGameplay(1, 7)));
        }
        Assert.That(c.GameplayEventCount, Is.EqualTo(control.GameplayEventCount));
    }
}

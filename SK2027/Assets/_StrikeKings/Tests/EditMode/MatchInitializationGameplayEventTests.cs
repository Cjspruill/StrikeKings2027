using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;
using UnityEditor;

public class MatchInitializationGameplayEventTests
    : MatchFoundationIntegrationFixture
{
    private static MatchStartedGameplayEventPayload AssertStartupEvent(
        MatchController controller)
    {
        var snapshot = controller.CreateGameplayHistorySnapshot();

        Assert.That(snapshot.MatchId, Is.EqualTo(controller.MatchId));
        Assert.That(snapshot.Events.Count(e =>
            e.EventType == GameplayEventType.MatchStarted), Is.EqualTo(1));

        var started = snapshot.Events[0];
        Assert.That(started.EventType, Is.EqualTo(GameplayEventType.MatchStarted));
        Assert.That(started.SequenceNumber, Is.EqualTo(1));
        Assert.That(started.TurnNumber, Is.Zero);
        Assert.That(started.RoundNumber, Is.Zero);
        Assert.That(started.SourcePlayerIndex, Is.Null);
        Assert.That(started.TargetPlayerIndex, Is.Null);

        Assert.That(started.Payload, Is.TypeOf<MatchStartedGameplayEventPayload>());
        return (MatchStartedGameplayEventPayload)started.Payload;
    }

    [TestCase(MatchMode.PlayerVsAI, 0)]
    [TestCase(MatchMode.PlayerVsAI, 123)]
    [TestCase(MatchMode.LocalPlayerVsPlayer, 456)]
    public void MatchStarted_PublishesCommittedStartupMetadata(
        MatchMode mode, int seed)
    {
        var controller = CreateMatch("Abraxas", "Bones", mode, seed);

        Assert.That(controller.GameplayEventCount, Is.Zero);
        Assert.That(controller.InitializeMatch().Success, Is.True);
        Assert.That(controller.Status, Is.EqualTo(MatchStatus.Active));
        Assert.That(controller.TurnNumber, Is.EqualTo(1));
        Assert.That(controller.RoundNumber, Is.EqualTo(1));
        Assert.That(controller.PlayerOne.HandCount, Is.EqualTo(5));
        Assert.That(controller.PlayerTwo.HandCount, Is.EqualTo(5));

        var payload = AssertStartupEvent(controller);
        Assert.That(payload.Seed, Is.EqualTo(seed));
        Assert.That(payload.MatchMode, Is.EqualTo(mode.ToString()));
        Assert.That(payload.OpeningPlayerIndex,
            Is.EqualTo(ReferenceEquals(controller.OpeningPlayer, controller.PlayerOne)
                ? 0 : 1));
        Assert.That(payload.PlayerOneFighterId,
            Is.EqualTo(controller.PlayerOne.Fighter.FighterId));
        Assert.That(payload.PlayerTwoFighterId,
            Is.EqualTo(controller.PlayerTwo.Fighter.FighterId));
    }

    [Test]
    public void MatchStarted_ReactionAwareMatchSharesCommandIdentity()
    {
        using var catalog = new EffectCatalogTestFixture();
        var baseline = CreateSettings("Abraxas", "Bones", MatchMode.PlayerVsAI, 123);
        var settings = new MatchSettings(
            baseline.Mode, baseline.InputScheme, baseline.Difficulty, baseline.Seed,
            baseline.CardDatabase, baseline.PlayerOneFighter, baseline.PlayerTwoFighter,
            baseline.ReactionClaimDurationSeconds, catalog.Catalog);

        using var controller = MatchController.CreateReactionAware(settings);
        var processor = controller.ParticipantCommands;
        Assert.That(controller.GameplayEventCount, Is.Zero);

        Assert.That(controller.InitializeMatch().Success, Is.True);
        Assert.That(controller.MatchId, Is.EqualTo(processor.MatchId));
        AssertStartupEvent(controller);
    }

    [Test]
    public void MatchStarted_DuplicateInitializationDoesNotPublishAgain()
    {
        var controller = StartMatch();
        int count = controller.GameplayEventCount;

        Assert.That(controller.InitializeMatch().Outcome,
            Is.EqualTo(MatchInitializationOutcome.InvalidContext));
        Assert.That(controller.GameplayEventCount, Is.EqualTo(count));
        AssertStartupEvent(controller);
    }

    [Test]
    public void MatchStarted_InvalidCatalogPublishesNothingAndRepairPublishesOnce()
    {
        ApplyCatalog(CatalogDefinitions.Skip(1).ToArray());
        var controller = CreateMatch();

        Assert.That(controller.InitializeMatch().Outcome,
            Is.EqualTo(MatchInitializationOutcome.InvalidCatalog));
        Assert.That(controller.Status, Is.EqualTo(MatchStatus.NotStarted));
        Assert.That(controller.GameplayEventCount, Is.Zero);

        ApplyCatalog(CatalogDefinitions);
        Assert.That(controller.InitializeMatch().Success, Is.True);
        AssertStartupEvent(controller);
    }

    [Test]
    public void MatchStarted_DisposedBeforeStartupPublishesNothing()
    {
        var controller = CreateMatch();
        controller.Dispose();

        Assert.That(controller.InitializeMatch().Outcome,
            Is.EqualTo(MatchInitializationOutcome.InvalidContext));
        Assert.That(controller.GameplayEventCount, Is.Zero);
    }

    [Test]
    public void MatchStarted_IndependentMatchesHaveIndependentHistories()
    {
        var first = StartMatch(seed: 123);
        var second = CreateMatch(seed: 123);

        Assert.That(first.MatchId, Is.Not.EqualTo(second.MatchId));
        Assert.That(second.GameplayEventCount, Is.Zero);
        var firstPayload = AssertStartupEvent(first);

        Assert.That(second.InitializeMatch().Success, Is.True);
        var secondPayload = AssertStartupEvent(second);
        Assert.That(secondPayload.OpeningPlayerIndex,
            Is.EqualTo(firstPayload.OpeningPlayerIndex));
        Assert.That(GetOrderedDeckIds(second.PlayerOne),
            Is.EqualTo(GetOrderedDeckIds(first.PlayerOne)));
        Assert.That(GetOrderedDeckIds(second.PlayerTwo),
            Is.EqualTo(GetOrderedDeckIds(first.PlayerTwo)));
        Assert.That(GetHandIds(second.PlayerOne), Is.EqualTo(GetHandIds(first.PlayerOne)));
        Assert.That(GetHandIds(second.PlayerTwo), Is.EqualTo(GetHandIds(first.PlayerTwo)));
    }

    [Test]
    public void MatchStarted_PreviousHistorySnapshotRemainsUnchanged()
    {
        var controller = CreateMatch();
        var before = controller.CreateGameplayHistorySnapshot();

        Assert.That(before.Count, Is.Zero);
        Assert.That(controller.InitializeMatch().Success, Is.True);

        AssertStartupEvent(controller);
        Assert.That(before.Count, Is.Zero);
        Assert.That(before.MatchId, Is.EqualTo(controller.MatchId));
    }

    [Test]
    public void MatchStarted_SyntheticFighterWithoutIdDoesNotBlockInitialization()
    {
        var baseline = CreateSettings("Abraxas", "Bones", MatchMode.PlayerVsAI, 123);
        var synthetic = UnityEngine.Object.Instantiate(baseline.PlayerOneFighter);
        try
        {
            var serialized = new SerializedObject(synthetic);
            serialized.FindProperty("fighterId").stringValue = "";
            serialized.ApplyModifiedPropertiesWithoutUndo();

            var settings = new MatchSettings(
                baseline.Mode, baseline.InputScheme, baseline.Difficulty, baseline.Seed,
                baseline.CardDatabase, synthetic, baseline.PlayerTwoFighter);

            using var controller = MatchController.Create(settings);
            Assert.That(controller.InitializeMatch().Success, Is.True);

            var payload = AssertStartupEvent(controller);
            Assert.That(payload.PlayerOneFighterId, Is.EqualTo("__missing_fighter_id__"));
            Assert.That(payload.PlayerTwoFighterId,
                Is.EqualTo(baseline.PlayerTwoFighter.FighterId));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(synthetic);
        }
    }

    [Test]
    public void MatchStarted_OpeningIndexIsParticipantPositionNotPlayerId()
    {
        var settings = CreateSettings("Abraxas", "Bones", MatchMode.PlayerVsAI, 123);
        var zones = new CardZoneManager();

        using var first = new PlayerState(31, settings.PlayerOneFighter, zones, new Random(1));
        using var second = new PlayerState(82, settings.PlayerTwoFighter, zones, new Random(2));
        using var controller = new MatchController(settings, first, second);

        Assert.That(controller.InitializeMatch().Success, Is.True);

        var payload = AssertStartupEvent(controller);
        int expectedIndex = ReferenceEquals(controller.OpeningPlayer, first) ? 0 : 1;
        Assert.That(payload.OpeningPlayerIndex, Is.EqualTo(expectedIndex));
        Assert.That(payload.OpeningPlayerIndex, Is.Not.EqualTo(controller.OpeningPlayer.PlayerId));
    }
}

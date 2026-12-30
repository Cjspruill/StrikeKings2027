using System;
using NUnit.Framework;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    [Test]
    public void GameplayEventOwnership_ColdControllerHasStableIdentityAndEmptyHistory()
    {
        using var controller = MatchController.CreateReactionAware(
            CreateSettings("Abraxas", "Bones", MatchMode.PlayerVsAI, 123));

        Guid identity = controller.MatchId;

        Assert.That(identity, Is.Not.EqualTo(Guid.Empty));
        Assert.That(controller.MatchId, Is.EqualTo(identity));
        Assert.That(controller.GameplayEventCount, Is.Zero);
        Assert.That(controller.CreateGameplayHistorySnapshot(), Is.Not.Null);
        Assert.That(controller.GameplayEventCount, Is.Zero);
    }

    [Test]
    public void GameplayEventOwnership_LazyProcessorReusesExistingIdentity()
    {
        using var controller = MatchController.CreateReactionAware(
            CreateSettings("Abraxas", "Bones", MatchMode.PlayerVsAI, 123));

        Guid identity = controller.MatchId;
        var processor = controller.ParticipantCommands;

        Assert.That(processor.MatchId, Is.EqualTo(identity));
        Assert.That(controller.ParticipantCommands, Is.SameAs(processor));
        Assert.That(controller.MatchId, Is.EqualTo(identity));
        Assert.That(controller.GameplayEventCount, Is.Zero);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void GameplayEventOwnership_InitializationPreservesIdentity(
        bool createProcessorBeforeInitialization)
    {
        using var catalog = new EffectCatalogTestFixture();
        var baseline = CreateSettings("Abraxas", "Bones", MatchMode.PlayerVsAI, 123);
        var settings = new MatchSettings(
            baseline.Mode, baseline.InputScheme, baseline.Difficulty, baseline.Seed,
            baseline.CardDatabase, baseline.PlayerOneFighter,
            baseline.PlayerTwoFighter, baseline.ReactionClaimDurationSeconds,
            catalog.Catalog);

        using var controller = MatchController.CreateReactionAware(settings);
        Guid identity = controller.MatchId;
        CommandProcessor prior = createProcessorBeforeInitialization
            ? controller.ParticipantCommands
            : null;

        Assert.That(controller.InitializeMatch().Success, Is.True);
        Assert.That(controller.MatchId, Is.EqualTo(identity));
        Assert.That(controller.ParticipantCommands.MatchId, Is.EqualTo(identity));
        if (prior != null)
            Assert.That(controller.ParticipantCommands, Is.SameAs(prior));
    }

    [Test]
    public void GameplayEventOwnership_DecisionContextUsesControllerIdentity()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        ClearSchedulingFixtureHandSpecials(controller);

        var processor = controller.ParticipantCommands;
        int owner = controller.ActivePlayer.PlayerId;
        Assert.That(processor.RefreshDecision(100d), Is.True);

        var legal = processor.GetLegalActions(owner);
        Assert.That(legal.HasActions, Is.True);
        Assert.That(legal.Context.MatchId, Is.EqualTo(controller.MatchId));
        Assert.That(processor.MatchId, Is.EqualTo(controller.MatchId));
    }

    [Test]
    public void GameplayEventOwnership_DevelopmentHostUsesControllerIdentity()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);

        var host = MatchDecisionHost.CreateDevelopmentBatch(controller);

        Assert.That(host.MatchId, Is.EqualTo(controller.MatchId));
        Assert.That(host.MatchId, Is.EqualTo(controller.ParticipantCommands.MatchId));
    }

    [Test]
    public void GameplayEventOwnership_SameSeedDoesNotShareIdentityOrAlterOpeningState()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var first = StartEnumerationMatch(catalog);
        using var second = StartEnumerationMatch(catalog);

        Assert.That(first.MatchId, Is.Not.EqualTo(second.MatchId));
        Assert.That(first.ParticipantCommands.MatchId, Is.EqualTo(first.MatchId));
        Assert.That(second.ParticipantCommands.MatchId, Is.EqualTo(second.MatchId));
        Assert.That(first.OpeningPlayer.PlayerId, Is.EqualTo(second.OpeningPlayer.PlayerId));
        Assert.That(GetHandIds(first.PlayerOne), Is.EqualTo(GetHandIds(second.PlayerOne)));
        Assert.That(GetHandIds(first.PlayerTwo), Is.EqualTo(GetHandIds(second.PlayerTwo)));
        Assert.That(GetOrderedDeckIds(first.PlayerOne), Is.EqualTo(GetOrderedDeckIds(second.PlayerOne)));
        Assert.That(GetOrderedDeckIds(first.PlayerTwo), Is.EqualTo(GetOrderedDeckIds(second.PlayerTwo)));
    }

    [Test]
    public void GameplayEventOwnership_LegacyControllerHasIdentityWithoutCommandAuthority()
    {
        using var controller = CreateOwnershipMatch();

        Guid identity = controller.MatchId;

        Assert.That(identity, Is.Not.EqualTo(Guid.Empty));
        Assert.That(controller.CreateGameplayHistorySnapshot(), Is.Not.Null);
        Assert.Throws<InvalidOperationException>(() => new CommandProcessor(controller));
        Assert.That(controller.MatchId, Is.EqualTo(identity));
    }

    [Test]
    public void GameplayEventOwnership_AbortDoesNotReplaceMatchIdentity()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);

        Guid identity = controller.MatchId;
        var processor = controller.ParticipantCommands;

        Assert.That(controller.AbortMatch().Success, Is.True);
        Assert.That(controller.MatchId, Is.EqualTo(identity));
        Assert.That(processor.MatchId, Is.EqualTo(identity));
        Assert.That(controller.CreateGameplayHistorySnapshot(), Is.Not.Null);
    }
}

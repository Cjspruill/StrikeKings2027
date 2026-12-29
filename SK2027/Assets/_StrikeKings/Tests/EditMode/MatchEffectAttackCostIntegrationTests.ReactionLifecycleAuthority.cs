using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    private static int OpenLifecycleOwnReaction(
        MatchController controller, PlayerState owner, double now = 102d)
    {
        Assert.That(controller.PrepareOwnTurnReaction(owner.PlayerId, now),
            Is.EqualTo(MatchCommandOutcome.PendingReaction));
        return AssertScheduledDecision(controller, owner.PlayerId);
    }

    private static void AssertLifecycleDrained(
        MatchController controller, int windowId,
        ReactionWindowCloseReason reason, int specialCount)
    {
        Assert.That(controller.HasPendingReactionDecision, Is.False);
        Assert.That(controller.Reactions.HasPendingReaction, Is.False);
        Assert.That(controller.Reactions.HasPendingClosure, Is.False);
        Assert.That(controller.Reactions.HasPendingSpecialCommitment, Is.False);
        Assert.That(controller.Reactions.IsProcessingSelection, Is.False);
        Assert.That(controller.Reactions.CurrentWindowId, Is.Null);
        Assert.That(controller.ReactionScheduling.LastConsumedClosure, Is.Not.Null);

        var closure = controller.ReactionScheduling.LastConsumedClosure;
        Assert.That(closure.WindowId, Is.EqualTo(windowId));
        Assert.That(closure.Reason, Is.EqualTo(reason));
        Assert.That(closure.CommittedSpecialCount, Is.EqualTo(specialCount));
    }

    [Test]
    public void ReactionLifecycle_AlternateSchedulerCannotOpenOrAdvance()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartReactionAuthorityMatch(catalog);
        PlayerState owner = EnterReactionAuthorityAttackPhase(controller);
        var card = PrepareActualSpecialCard(controller, owner, SpecialType.Flow);
        var alternate = new ReactionOpportunityScheduler(controller);
        var context = new ReactionOpportunityContext(
            controller.Match, owner.PlayerId, SpecialActivationTiming.OwnTurnOpenPhase);

        Assert.That(alternate.TrySchedule(context, 102d),
            Is.EqualTo(MatchCommandOutcome.InvalidContext));
        Assert.That(alternate.TryAdvanceAndConsume(102d), Is.False);
        Assert.That(controller.HasPendingReactionDecision, Is.False);

        int id = OpenLifecycleOwnReaction(controller, owner);
        Assert.That(alternate.TryAdvanceAndConsume(1000d), Is.False);
        Assert.That(controller.Reactions.CurrentWindowId, Is.EqualTo(id));
        Assert.That(controller.Reactions.CurrentState, Is.EqualTo(ReactionWindowState.Available));
        SelectScheduledSpecial(controller, id, owner, card, 103d);
        Assert.That(controller.ReactionScheduling.TryAdvanceAndConsume(104d), Is.True);
        AssertLifecycleDrained(controller, id, ReactionWindowCloseReason.Resolved, 1);
    }

    [Test]
    public void ReactionLifecycle_ExternalCancelAndClosureConsumptionAreRejected()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartReactionAuthorityMatch(catalog);
        PlayerState owner = EnterReactionAuthorityAttackPhase(controller);
        var card = PrepareActualSpecialCard(controller, owner, SpecialType.Flow);
        int id = OpenLifecycleOwnReaction(controller, owner);
        var manager = controller.Reactions;

        Assert.That(manager.TryCancel(id), Is.False);
        Assert.That(manager.TryConsumeClosure(id, out _), Is.False);
        Assert.That(manager.TryClaim(id, owner.PlayerId, 103d), Is.True);
        Assert.That(manager.TryCancel(id), Is.False);
        Assert.That(manager.TryDecline(id, owner.PlayerId, 104d), Is.True);

        Assert.That(manager.TryConsumeClosure(id, out var stolen), Is.False);
        Assert.That(stolen, Is.Null);
        Assert.That(controller.HasPendingReactionDecision, Is.True);

        // Timed retry consumes its own closure and progresses normally.
        var pass = controller.CompleteAttackPhaseWithReactions(owner.PlayerId, 105d);
        Assert.That(pass.Success, Is.True);
        AssertLifecycleDrained(controller, id, ReactionWindowCloseReason.Declined, 0);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Cleanup));
        Assert.That(controller.ZoneManager.GetZone(card.InstanceId), Is.EqualTo(CardZone.Hand));
    }

    [Test]
    public void ReactionLifecycle_ClaimAndCommandsShareMonotonicTime()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartReactionAuthorityMatch(catalog);
        PlayerState owner = EnterReactionAuthorityAttackPhase(controller);
        PrepareActualSpecialCard(controller, owner, SpecialType.Flow);
        int id = OpenLifecycleOwnReaction(controller, owner);
        var manager = controller.Reactions;

        Assert.That(manager.TryClaim(id, owner.PlayerId, 101d), Is.False);
        Assert.That(manager.CurrentState, Is.EqualTo(ReactionWindowState.Available));
        Assert.That(manager.TryClaim(id, owner.PlayerId, 103d), Is.True);
        Assert.That(manager.TryDecline(id, owner.PlayerId, 102d), Is.False);
        Assert.That(manager.CurrentState, Is.EqualTo(ReactionWindowState.Claimed));

        Assert.That(controller.CompleteAttackPhaseWithReactions(owner.PlayerId, 102d).Outcome,
            Is.EqualTo(MatchCommandOutcome.InvalidContext));
        Assert.That(manager.TryDecline(id, owner.PlayerId, 104d), Is.True);
        Assert.That(controller.ReactionScheduling.TryAdvanceAndConsume(103d), Is.False);
        Assert.That(controller.ReactionScheduling.TryAdvanceAndConsume(105d), Is.True);
        AssertLifecycleDrained(controller, id, ReactionWindowCloseReason.Declined, 0);
    }

    [Test]
    public void ReactionLifecycle_InvalidatedClaimCannotStrandScheduler()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartReactionAuthorityMatch(catalog);
        PlayerState owner = EnterReactionAuthorityAttackPhase(controller);
        var card = PrepareActualSpecialCard(controller, owner, SpecialType.Flow);
        int id = OpenLifecycleOwnReaction(controller, owner);
        Assert.That(controller.Reactions.TryClaim(id, owner.PlayerId, 103d), Is.True);

        // Trusted low-level fixture mutation simulates a stale context;
        // public gameplay must use the protected controller commands.
        Assert.That(controller.Match.TryAdvancePhase(MatchPhase.Cleanup), Is.True);
        Assert.That(controller.ReactionScheduling.TryAdvanceAndConsume(104d), Is.True);
        AssertLifecycleDrained(controller, id, ReactionWindowCloseReason.Cancelled, 0);
        Assert.That(controller.ZoneManager.GetZone(card.InstanceId), Is.EqualTo(CardZone.Hand));
    }

    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public void ReactionLifecycle_AbortReleasesUnresolvedDecision(
        bool claim, bool decline)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartReactionAuthorityMatch(catalog);
        PlayerState owner = EnterReactionAuthorityAttackPhase(controller);
        var card = PrepareActualSpecialCard(controller, owner, SpecialType.Flow);
        int id = OpenLifecycleOwnReaction(controller, owner);

        if (claim)
            Assert.That(controller.Reactions.TryClaim(id, owner.PlayerId, 103d), Is.True);
        if (decline)
            Assert.That(controller.Reactions.TryDecline(id, owner.PlayerId, 104d), Is.True);

        Assert.That(controller.CanAbortMatch(), Is.True);
        Assert.That(controller.AbortMatch().Success, Is.True);
        Assert.That(controller.Status, Is.EqualTo(MatchStatus.Aborted));
        AssertLifecycleDrained(controller, id,
            decline ? ReactionWindowCloseReason.Declined : ReactionWindowCloseReason.Cancelled, 0);
        Assert.That(controller.ZoneManager.GetZone(card.InstanceId), Is.EqualTo(CardZone.Hand));
        Assert.That(controller.Reactions.TryConsumeClosure(id, out _), Is.False);
    }

    [Test]
    public void ReactionLifecycle_DisposeCancelsClaimedDecision()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartReactionAuthorityMatch(catalog);
        PlayerState owner = EnterReactionAuthorityAttackPhase(controller);
        PrepareActualSpecialCard(controller, owner, SpecialType.Flow);
        int id = OpenLifecycleOwnReaction(controller, owner);
        Assert.That(controller.Reactions.TryClaim(id, owner.PlayerId, 103d), Is.True);

        controller.Dispose();

        Assert.That(controller.Status, Is.EqualTo(MatchStatus.Aborted));
        Assert.That(controller.IsDisposed, Is.True);
        AssertLifecycleDrained(controller, id, ReactionWindowCloseReason.Cancelled, 0);
        Assert.DoesNotThrow(() => controller.Dispose());
    }

    [Test]
    public void ReactionLifecycle_AbortPreservesAlreadyFinalizedSpecial()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartReactionAuthorityMatch(catalog);
        PlayerState owner = EnterReactionAuthorityAttackPhase(controller);
        var card = PrepareActualSpecialCard(controller, owner, SpecialType.Flow);
        int id = OpenLifecycleOwnReaction(controller, owner);
        var result = SelectScheduledSpecial(controller, id, owner, card, 103d);
        Assert.That(controller.Reactions.HasPendingClosure, Is.True);

        Assert.That(controller.AbortMatch().Success, Is.True);
        AssertLifecycleDrained(controller, id, ReactionWindowCloseReason.Resolved, 1);
        Assert.That(controller.ReactionScheduling.LastConsumedClosure.SpecialFinalizations[0],
            Is.SameAs(result.Finalization));
        Assert.That(controller.ZoneManager.GetZone(card.InstanceId), Is.EqualTo(CardZone.DiscardPile));
    }

    [Test]
    public void ReactionLifecycle_BlocksAbortAndDisposeDuringCommittedSpecial()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartReactionAuthorityMatch(catalog);
        PlayerState owner = EnterReactionAuthorityAttackPhase(controller);
        var card = PrepareActualSpecialCard(controller, owner, SpecialType.Flow);
        int id = OpenLifecycleOwnReaction(controller, owner);
        var manager = controller.Reactions;
        Assert.That(manager.TryClaim(id, owner.PlayerId, 103d), Is.True);
        var choice = GetGregChoice(manager, id, owner, card);
        var committed = manager.TryCommitSelection(id, owner.PlayerId, choice);
        Assert.That(committed.WasCommitted, Is.True);

        Assert.That(controller.CanAbortMatch(), Is.False);
        Assert.That(controller.AbortMatch().Outcome, Is.EqualTo(MatchCommandOutcome.ResolutionInProgress));
        Assert.That(controller.Match.TryAbortMatch(), Is.False);
        Assert.Throws<InvalidOperationException>(() => controller.Dispose());
        Assert.That(manager.TryCancel(id), Is.False);
        Assert.That(manager.TryConsumeClosure(id, out _), Is.False);

        Assert.That(manager.TryCompleteSelection(id).Success, Is.True);
        Assert.That(controller.AbortMatch().Success, Is.True);
        AssertLifecycleDrained(controller, id, ReactionWindowCloseReason.Resolved, 1);
    }

    [Test]
    public void ReactionLifecycle_ExternalVictoryCancelsPendingWindow()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartReactionAuthorityMatch(catalog);
        PlayerState owner = EnterReactionAuthorityAttackPhase(controller);
        PlayerState opponent = GetFinisherDefender(controller);
        var card = PrepareActualSpecialCard(controller, owner, SpecialType.Flow);
        int id = OpenLifecycleOwnReaction(controller, owner);
        var damage = opponent.ResourceResolver.TryApplyDamage(
            opponent.Durability.CurrentDurability);
        Assert.That(damage.IsDefeated, Is.True);

        Assert.That(controller.ResolveResourceVictory(opponent, damage).IsMatchCompleted,
            Is.True);

        Assert.That(controller.Status, Is.EqualTo(MatchStatus.Completed));
        Assert.That(controller.Winner, Is.SameAs(owner));
        AssertLifecycleDrained(controller, id, ReactionWindowCloseReason.Cancelled, 0);
        Assert.That(controller.ZoneManager.GetZone(card.InstanceId), Is.EqualTo(CardZone.Hand));
    }

    [Test]
    public void ReactionLifecycle_FatalDigDeepFinalizesBeforeTerminalDrain()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartReactionAuthorityMatch(catalog);
        PlayerState owner = EnterReactionAuthorityAttackPhase(controller);
        PlayerState opponent = GetFinisherDefender(controller);
        var card = PrepareActualSpecialCard(controller, owner, SpecialType.DigDeep);

        foreach (CardZone zone in new[] { CardZone.DrawPile, CardZone.DiscardPile })
        {
            foreach (CardInstance item in owner.GetCardsInZone(zone).ToArray())
            {
                Assert.That(controller.ZoneManager.TryTransferCard(
                    item.InstanceId, zone, CardZone.Hand), Is.True);
            }
        }

        Assert.That(owner.DeckCount, Is.Zero);
        Assert.That(owner.DiscardCount, Is.Zero);
        Assert.That(owner.Energy.AvailableEnergy, Is.Zero);
        owner.Durability.ApplyDamage(owner.Durability.CurrentDurability - 5);
        int id = OpenLifecycleOwnReaction(controller, owner);

        var manager = controller.Reactions;
        Assert.That(manager.TryClaim(id, owner.PlayerId, 103d), Is.True);
        var selected = manager.TrySelectReactionChoice(id, owner.PlayerId,
            GetGregChoice(manager, id, owner, card));

        Assert.That(selected.WasFinalized, Is.True);
        Assert.That(selected.RequiresDeckExhaustionVictory, Is.True);
        Assert.That(selected.IsMatchCompleted, Is.True);
        Assert.That(controller.Status, Is.EqualTo(MatchStatus.Completed));
        Assert.That(controller.VictoryReason, Is.EqualTo(VictoryReason.DeckExhaustion));
        Assert.That(controller.Winner, Is.SameAs(opponent));
        Assert.That(controller.ZoneManager.GetZone(card.InstanceId), Is.EqualTo(CardZone.DiscardPile));
        AssertLifecycleDrained(controller, id, ReactionWindowCloseReason.Resolved, 1);
        Assert.That(controller.ReactionScheduling.LastConsumedClosure.SpecialFinalizations[0],
            Is.SameAs(selected.Finalization));
        Assert.That(controller.ResolveReactionSpecialVictory(selected.Finalization).IsMatchCompleted,
            Is.False);

        // A later timed retry must not consume or repeat the terminal evidence.
        Assert.That(controller.ReactionScheduling.TryAdvanceAndConsume(104d), Is.True);
        AssertLifecycleDrained(controller, id, ReactionWindowCloseReason.Resolved, 1);
    }
    private MatchController StartLifecycleCustomMatch(
        EffectCatalogTestFixture catalog, string fighter,
        MatchMode mode, MatchInputScheme input)
    {
        var baseline = CreateSettings(fighter, "Bones", mode, 123);
        var settings = new MatchSettings(
            mode, input, baseline.Difficulty, baseline.Seed,
            baseline.CardDatabase, baseline.PlayerOneFighter,
            baseline.PlayerTwoFighter, baseline.ReactionClaimDurationSeconds,
            catalog.Catalog);
        var controller = MatchController.CreateReactionAware(settings);
        Assert.That(controller.InitializeMatch().Success, Is.True);
        return controller;
    }

    [Test]
    public void ReactionLifecycle_AbortWhileAwaitingPassControlReadiness()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas",
            MatchMode.LocalPlayerVsPlayer, MatchInputScheme.SharedKeyboardMouse);
        PlayerState attacker = EnterReactionAuthorityAttackPhase(controller);
        PlayerState defender = GetFinisherDefender(controller);
        var card = PrepareActualSpecialCard(controller, defender, SpecialType.Intimidate,
            SpecialTrigger.AttackDeclared | SpecialTrigger.BeforeAttackResolution);
        var sequence = PrepareDamageSequence(controller, attacker, 12);

        Assert.That(controller.DeclareAttackSequenceWithReactions(
            attacker.PlayerId, defender.PlayerId, sequence, 102d).Outcome,
            Is.EqualTo(MatchCommandOutcome.PendingReaction));
        var manager = controller.Reactions;
        Assert.That(manager.CurrentState, Is.EqualTo(ReactionWindowState.AwaitingReadiness));
        Assert.That(manager.IsAwaitingReadiness, Is.True);
        int id = (int)manager.CurrentWindowId;
        Assert.That(manager.TryConfirmReadiness(id, defender.PlayerId, 101d), Is.False);
        Assert.That(manager.CurrentState, Is.EqualTo(ReactionWindowState.AwaitingReadiness));

        Assert.That(controller.AbortMatch().Success, Is.True);
        AssertLifecycleDrained(controller, id, ReactionWindowCloseReason.Cancelled, 0);
        Assert.That(controller.ZoneManager.GetZone(card.InstanceId), Is.EqualTo(CardZone.Hand));
    }

    [Test]
    public void ReactionLifecycle_GregAbortRetainsFirstFinalization()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Greg",
            MatchMode.PlayerVsAI, CreateSettings("Greg", "Bones", MatchMode.PlayerVsAI, 123).InputScheme);
        double time = 100d;

        // If Bones opens, complete his first turn using the timed
        // authority, without any Special opportunities.
        if (controller.ActivePlayer != controller.PlayerOne)
        {
            PlayerState first = controller.ActivePlayer;
            ClearSchedulingFixtureHandSpecials(controller);
            Assert.That(controller.ResolveBeginDrawWithReactions(first.PlayerId, time++).Success, Is.True);
            ClearSchedulingFixtureHandSpecials(controller);
            Assert.That(controller.CompleteEnergyPhaseWithReactions(first.PlayerId, time++).Success, Is.True);
            Assert.That(controller.CompleteAttackPhaseWithReactions(first.PlayerId, time++).Success, Is.True);
            Assert.That(controller.ResolveCleanupExchangeWithReactions(first.PlayerId, null, time++).Success, Is.True);
            int required = controller.GetRequiredCleanupDiscardCount(first.PlayerId).Value;
            var discard = controller.GetEligibleMandatoryCleanupCards(first.PlayerId)
                .Take(required).Select(card => card.InstanceId).ToArray();
            Assert.That(controller.ResolveMandatoryCleanupWithReactions(first.PlayerId, discard, time++).Success, Is.True);
            Assert.That(controller.CompleteEndPhaseWithReactions(first.PlayerId, time++).Success, Is.True);
        }

        PlayerState greg = controller.ActivePlayer;
        Assert.That(greg, Is.SameAs(controller.PlayerOne));
        ClearSchedulingFixtureHandSpecials(controller);
        Assert.That(controller.ResolveBeginDrawWithReactions(greg.PlayerId, time++).Success, Is.True);
        ClearSchedulingFixtureHandSpecials(controller);
        Assert.That(controller.CompleteEnergyPhaseWithReactions(greg.PlayerId, time++).Success, Is.True);

        var firstCard = PrepareActualSpecialCard(controller, greg, SpecialType.Flow);
        var secondCard = PrepareActualSpecialCard(controller, greg, SpecialType.Calculate);
        int id = OpenLifecycleOwnReaction(controller, greg, time++);
        var result = SelectScheduledSpecial(controller, id, greg, firstCard, time++);
        Assert.That(result.WindowContinues, Is.True);
        Assert.That(controller.Reactions.CurrentState, Is.EqualTo(ReactionWindowState.Claimed));

        Assert.That(controller.AbortMatch().Success, Is.True);
        AssertLifecycleDrained(controller, id, ReactionWindowCloseReason.Cancelled, 1);
        Assert.That(controller.ReactionScheduling.LastConsumedClosure.SpecialFinalizations[0],
            Is.SameAs(result.Finalization));
        Assert.That(controller.ZoneManager.GetZone(firstCard.InstanceId), Is.EqualTo(CardZone.DiscardPile));
        Assert.That(controller.ZoneManager.GetZone(secondCard.InstanceId), Is.EqualTo(CardZone.Hand));
    }

    [Test]
    public void ReactionLifecycle_LegacyManagerCanStillOpenCancelAndConsume()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartFinisherCatalogMatch(catalog);
        PlayerState owner = BeginTurn(controller);
        EnterAttackPhase(controller);
        PrepareActualSpecialCard(controller, owner, SpecialType.Flow);

        var manager = new ReactionManager(controller);
        var context = new ReactionOpportunityContext(
            controller.Match, owner.PlayerId, SpecialActivationTiming.OwnTurnOpenPhase);
        Assert.That(manager.OpenReaction(context, 100d), Is.EqualTo(ReactionOpenOutcome.Opened));
        int id = (int)manager.CurrentWindowId;
        Assert.That(manager.TryCancel(id), Is.True);
        Assert.That(manager.TryConsumeClosure(id, out var closure), Is.True);
        Assert.That(closure.Reason, Is.EqualTo(ReactionWindowCloseReason.Cancelled));
        Assert.That(manager.HasPendingReaction, Is.False);
    }

}

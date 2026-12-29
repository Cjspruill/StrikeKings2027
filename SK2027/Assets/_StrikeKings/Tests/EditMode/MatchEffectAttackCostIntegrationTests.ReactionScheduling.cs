using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    private static void ClearSchedulingFixtureHandSpecials(
        MatchController controller)
    {
        foreach (PlayerState player in new[]
                 { controller.PlayerOne, controller.PlayerTwo })
        {
            var specials = player.GetCardsInZone(CardZone.Hand)
                .Where(card => card.CardType == CardType.Special)
                .ToArray();

            foreach (CardInstance card in specials)
            {
                Assert.That(
                    controller.ZoneManager.TryTransferCard(
                        card.InstanceId,
                        CardZone.Hand,
                        CardZone.DiscardPile),
                    Is.True);
            }
        }
    }

    private static int AssertScheduledDecision(
        MatchController controller,
        int expectedPlayerId)
    {
        Assert.That(controller.HasPendingReactionDecision, Is.True);
        Assert.That(
            controller.Reactions.DecisionOwnerId,
            Is.EqualTo(expectedPlayerId));
        Assert.That(
            controller.Reactions.CurrentState,
            Is.EqualTo(ReactionWindowState.Available));

        return (int)controller.Reactions.CurrentWindowId;
    }

    private static void DeclineScheduledDecision(
        MatchController controller,
        int id,
        int playerId,
        double nowSeconds)
    {
        Assert.That(
            controller.Reactions.TryDecline(
                id, playerId, nowSeconds),
            Is.True);

        // The timed caller, NOT this helper, consumes closure.
        Assert.That(controller.Reactions.HasPendingClosure, Is.True);
    }

    private static ReactionSelectionResult SelectScheduledSpecial(
        MatchController controller,
        int id,
        PlayerState owner,
        CardInstance card,
        double nowSeconds)
    {
        var manager = controller.Reactions;

        Assert.That(manager.TryClaim(id, owner.PlayerId, nowSeconds), Is.True);

        var choice = manager.GetClaimedChoices(id, owner.PlayerId)
            .Single(offer => offer.CardInstanceId == card.InstanceId);

        var result = manager.TrySelectReactionChoice(
            id, owner.PlayerId, choice);

        Assert.That(result.Success, Is.True);

        return result;
    }

    [Test]
    public void ScheduledDeclaration_OffersBothPlayersOnce()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartFinisherCatalogMatch(catalog);

        PlayerState attacker = BeginTurn(controller);
        PlayerState defender = GetFinisherDefender(controller);

        ClearSchedulingFixtureHandSpecials(controller);

        PrepareActualSpecialCard(
            controller, attacker, SpecialType.Flow);
        PrepareActualSpecialCard(
            controller, defender, SpecialType.Intimidate,
            SpecialTrigger.AttackDeclared | SpecialTrigger.BeforeAttackResolution);

        var sequence = PrepareDamageSequence(controller, attacker, 12);
        EnterAttackPhase(controller);

        var first = controller.DeclareAttackSequenceWithReactions(
            attacker.PlayerId, defender.PlayerId, sequence, 100d);

        Assert.That(first.Outcome, Is.EqualTo(MatchCommandOutcome.PendingReaction));
        Assert.That(first.WasCommitted, Is.False);

        int ownId = AssertScheduledDecision(controller, attacker.PlayerId);

        var retry = controller.DeclareAttackSequenceWithReactions(
            attacker.PlayerId, defender.PlayerId, sequence, 101d);

        Assert.That(retry.Outcome, Is.EqualTo(MatchCommandOutcome.PendingReaction));
        Assert.That(controller.Reactions.CurrentWindowId, Is.EqualTo(ownId));

        DeclineScheduledDecision(controller, ownId, attacker.PlayerId, 101d);

        var next = controller.DeclareAttackSequenceWithReactions(
            attacker.PlayerId, defender.PlayerId, sequence, 102d);

        Assert.That(next.Outcome, Is.EqualTo(MatchCommandOutcome.PendingReaction));

        int opponentId = AssertScheduledDecision(controller, defender.PlayerId);

        Assert.That(opponentId, Is.Not.EqualTo(ownId));
        Assert.That(
            controller.ReactionScheduling.LastConsumedClosure.WindowId,
            Is.EqualTo(ownId));

        DeclineScheduledDecision(controller, opponentId, defender.PlayerId, 103d);

        var declared = controller.DeclareAttackSequenceWithReactions(
            attacker.PlayerId, defender.PlayerId, sequence, 104d);

        Assert.That(declared.Success, Is.True);
        Assert.That(controller.HasPendingReactionDecision, Is.False);

        Assert.That(
            controller.ReactionScheduling.LastConsumedClosure.Context.Timing,
            Is.EqualTo(SpecialActivationTiming.OpponentBeforeCommitment));

        var execution = BeginAttempt(controller, declared.Session, 0);
        FinishAttempt(controller, declared.Session, execution);
    }

    [Test]
    public void ScheduledDeclaration_OwnFlowCanMakeIntentLegal()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartFinisherCatalogMatch(catalog);

        PlayerState attacker = BeginTurn(controller);
        PlayerState defender = GetFinisherDefender(controller);

        ClearSchedulingFixtureHandSpecials(controller);

        var flow = PrepareActualSpecialCard(
            controller, attacker, SpecialType.Flow);

        var sequence = PrepareSequence(
            controller, attacker, 1, AttackTier.Tier1);

        EnterAttackPhase(controller);

        Assert.That(attacker.Energy.AvailableEnergy, Is.EqualTo(0));

        Assert.That(
            controller.CanDeclareAttackSequence(
                attacker.PlayerId, defender.PlayerId, sequence),
            Is.False);

        var result = controller.DeclareAttackSequenceWithReactions(
            attacker.PlayerId, defender.PlayerId, sequence, 100d);

        Assert.That(result.Outcome, Is.EqualTo(MatchCommandOutcome.PendingReaction));

        int id = AssertScheduledDecision(controller, attacker.PlayerId);

        SelectScheduledSpecial(controller, id, attacker, flow, 101d);

        var declared = controller.DeclareAttackSequenceWithReactions(
            attacker.PlayerId, defender.PlayerId, sequence, 102d);

        Assert.That(declared.Success, Is.True);
        Assert.That(controller.HasPendingReactionDecision, Is.False);

        var execution = BeginAttempt(controller, declared.Session, 0);
        FinishAttempt(controller, declared.Session, execution);
    }

    [Test]
    public void ScheduledDeclaration_IntimidateRevalidatesAndRejects()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartFinisherCatalogMatch(catalog);

        PlayerState attacker = BeginTurn(controller);
        PlayerState defender = GetFinisherDefender(controller);

        ClearSchedulingFixtureHandSpecials(controller);

        var intimidate = PrepareActualSpecialCard(
            controller, defender, SpecialType.Intimidate,
            SpecialTrigger.AttackDeclared | SpecialTrigger.BeforeAttackResolution);

        var sequence = PrepareDamageSequence(controller, attacker, 12);
        EnterAttackPhase(controller);

        var result = controller.DeclareAttackSequenceWithReactions(
            attacker.PlayerId, defender.PlayerId, sequence, 100d);

        Assert.That(result.Outcome, Is.EqualTo(MatchCommandOutcome.PendingReaction));

        int id = AssertScheduledDecision(controller, defender.PlayerId);

        SelectScheduledSpecial(controller, id, defender, intimidate, 101d);

        var rejected = controller.DeclareAttackSequenceWithReactions(
            attacker.PlayerId, defender.PlayerId, sequence, 102d);

        Assert.That(rejected.Outcome, Is.EqualTo(MatchCommandOutcome.PhaseRejected));
        Assert.That(rejected.WasCommitted, Is.False);
        Assert.That(controller.HasPendingReactionDecision, Is.False);

        Assert.That(
            controller.ZoneManager.GetZone(sequence.Selections[0].CardInstanceId),
            Is.EqualTo(CardZone.Hand));

        var retry = controller.DeclareAttackSequenceWithReactions(
            attacker.PlayerId, defender.PlayerId, sequence, 103d);

        Assert.That(retry.Outcome, Is.EqualTo(MatchCommandOutcome.PhaseRejected));
        Assert.That(controller.HasPendingReactionDecision, Is.False);
        Assert.That(
            controller.ReactionScheduling.LastConsumedClosure.WindowId,
            Is.EqualTo(id));
    }

    [Test]
    public void ScheduledNowOrNever_SharesPreCommitmentOpportunities()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartFinisherCatalogMatch(catalog);

        PlayerState attacker = BeginTurn(controller);
        PlayerState defender = GetFinisherDefender(controller);

        ClearSchedulingFixtureHandSpecials(controller);

        PrepareActualSpecialCard(
            controller, attacker, SpecialType.Flow);
        PrepareActualSpecialCard(
            controller, defender, SpecialType.Intimidate,
            SpecialTrigger.AttackDeclared | SpecialTrigger.BeforeAttackResolution);

        var sequence = PrepareDamageSequence(controller, attacker, 12);

        var nowOrNever = attacker.GetCardsInZone(CardZone.Hand)
            .Concat(attacker.GetCardsInZone(CardZone.DrawPile))
            .First(card => card.CardType == CardType.NowOrNever);

        if (controller.ZoneManager.GetZone(nowOrNever.InstanceId) ==
            CardZone.DrawPile)
        {
            Assert.That(
                controller.ZoneManager.TryTransferCard(
                    nowOrNever.InstanceId,
                    CardZone.DrawPile,
                    CardZone.Hand),
                Is.True);
        }

        PrepareEnergy(controller, attacker, 2);
        EnterAttackPhase(controller);

        var intent = controller.DeclareAttackSequenceWithReactions(
            attacker.PlayerId, defender.PlayerId, sequence, 100d);

        Assert.That(intent.Outcome, Is.EqualTo(MatchCommandOutcome.PendingReaction));

        int ownId = AssertScheduledDecision(controller, attacker.PlayerId);

        DeclineScheduledDecision(controller, ownId, attacker.PlayerId, 101d);

        var switched = controller.PlayNowOrNeverWithReactions(
            attacker.PlayerId, nowOrNever.InstanceId, 102d);

        Assert.That(switched.Outcome, Is.EqualTo(MatchCommandOutcome.PendingReaction));
        Assert.That(switched.WasCommitted, Is.False);

        int opponentId = AssertScheduledDecision(controller, defender.PlayerId);

        Assert.That(opponentId, Is.Not.EqualTo(ownId));

        DeclineScheduledDecision(controller, opponentId, defender.PlayerId, 103d);

        var result = controller.PlayNowOrNeverWithReactions(
            attacker.PlayerId, nowOrNever.InstanceId, 104d);

        Assert.That(result.Success, Is.True);
        Assert.That(result.WasCommitted, Is.True);
        Assert.That(result.WasFinalized, Is.True);
        Assert.That(controller.HasPendingReactionDecision, Is.False);

        Assert.That(
            controller.ZoneManager.GetZone(sequence.Selections[0].CardInstanceId),
            Is.EqualTo(CardZone.Hand));
    }

    [Test]
    public void ScheduledBeforeAttempt_DecliningOneAttemptDoesNotSkipNext()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartFinisherCatalogMatch(catalog);

        PlayerState attacker = BeginTurn(controller);

        ClearSchedulingFixtureHandSpecials(controller);

        PrepareActualSpecialCard(
            controller, attacker, SpecialType.Calculate,
            SpecialTrigger.OwnTurn | SpecialTrigger.BeforeAttackResolution);

        var sequence = PrepareDamageSequence(controller, attacker, 1, 1);
        EnterAttackPhase(controller);

        // Establish the live sequence using the existing fixture path.
        var session = Declare(controller, sequence);

        var first = controller.BeginAttackAttemptWithReactions(session, 0, 100d);

        Assert.That(first.Outcome, Is.EqualTo(MatchCommandOutcome.PendingReaction));
        Assert.That(first.WasDispatched, Is.False);

        int firstId = AssertScheduledDecision(controller, attacker.PlayerId);

        DeclineScheduledDecision(controller, firstId, attacker.PlayerId, 101d);

        var begin = controller.BeginAttackAttemptWithReactions(session, 0, 102d);

        Assert.That(begin.Success, Is.True);

        var execution = begin.OperationResult.Value.Execution;

        var contact = controller.ResolveAttackContactWithReactions(
            session, execution, 103d);

        Assert.That(contact.Success, Is.True);

        var finalized = controller.FinalizeAttackAttemptWithReactions(
            session, contact.OperationResult.Value.Attack, 104d);

        Assert.That(finalized.Success, Is.True);

        var second = controller.BeginAttackAttemptWithReactions(session, 1, 105d);

        Assert.That(second.Outcome, Is.EqualTo(MatchCommandOutcome.PendingReaction));

        int secondId = AssertScheduledDecision(controller, attacker.PlayerId);

        Assert.That(secondId, Is.Not.EqualTo(firstId));

        DeclineScheduledDecision(controller, secondId, attacker.PlayerId, 106d);

        begin = controller.BeginAttackAttemptWithReactions(session, 1, 107d);

        Assert.That(begin.Success, Is.True);

        execution = begin.OperationResult.Value.Execution;
        FinishAttempt(controller, session, execution);

        Assert.That(controller.HasPendingReactionDecision, Is.False);
        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void ScheduledBeforeDamage_TimeoutConsumesClosureAndResumesContact()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartFinisherCatalogMatch(catalog);

        PlayerState attacker = BeginTurn(controller);
        PlayerState defender = GetFinisherDefender(controller);

        ClearSchedulingFixtureHandSpecials(controller);

        var block = PrepareActualSpecialCard(
            controller, defender, SpecialType.Block,
            SpecialTrigger.BeforeDamage | SpecialTrigger.BeforeDefeat);

        var sequence = PrepareDamageSequence(controller, attacker, 12);
        EnterAttackPhase(controller);

        var session = Declare(controller, sequence);
        var execution = BeginAttempt(controller, session, 0);

        int before = defender.Durability.CurrentDurability;

        var first = controller.ResolveAttackContactWithReactions(
            session, execution, 100d);

        Assert.That(first.Outcome, Is.EqualTo(MatchCommandOutcome.PendingReaction));

        int id = AssertScheduledDecision(controller, defender.PlayerId);

        var retry = controller.ResolveAttackContactWithReactions(
            session, execution, 101d);

        Assert.That(retry.Outcome, Is.EqualTo(MatchCommandOutcome.PendingReaction));
        Assert.That(controller.Reactions.CurrentWindowId, Is.EqualTo(id));
        Assert.That(defender.Durability.CurrentDurability, Is.EqualTo(before));

        var backward = controller.ResolveAttackContactWithReactions(
            session, execution, 99d);

        Assert.That(backward.Outcome, Is.EqualTo(MatchCommandOutcome.InvalidContext));
        Assert.That(controller.Reactions.CurrentWindowId, Is.EqualTo(id));
        Assert.That(defender.Durability.CurrentDurability, Is.EqualTo(before));

        double expiredAt = 101d + controller.Settings.ReactionClaimDurationSeconds;

        var contact = controller.ResolveAttackContactWithReactions(
            session, execution, expiredAt);

        Assert.That(contact.Success, Is.True);
        Assert.That(controller.HasPendingReactionDecision, Is.False);
        Assert.That(
            controller.ReactionScheduling.LastConsumedClosure.Reason,
            Is.EqualTo(ReactionWindowCloseReason.Expired));

        var attack = contact.OperationResult.Value.Attack;

        Assert.That(attack.DurabilityLost, Is.EqualTo(12));
        Assert.That(
            controller.ZoneManager.GetZone(block.InstanceId),
            Is.EqualTo(CardZone.Hand));

        Assert.That(
            controller.FinalizeAttackAttemptWithReactions(
                session, attack, expiredAt + 1d).Success,
            Is.True);

        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void ScheduledBeforeDamage_ClaimedSelectionRemainsUntimed()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartFinisherCatalogMatch(catalog);

        PlayerState attacker = BeginTurn(controller);
        PlayerState defender = GetFinisherDefender(controller);

        ClearSchedulingFixtureHandSpecials(controller);

        var block = PrepareActualSpecialCard(
            controller, defender, SpecialType.Block,
            SpecialTrigger.BeforeDamage | SpecialTrigger.BeforeDefeat);

        var sequence = PrepareDamageSequence(controller, attacker, 12);
        EnterAttackPhase(controller);

        var session = Declare(controller, sequence);
        var execution = BeginAttempt(controller, session, 0);

        var first = controller.ResolveAttackContactWithReactions(
            session, execution, 100d);

        Assert.That(first.Outcome, Is.EqualTo(MatchCommandOutcome.PendingReaction));

        int id = AssertScheduledDecision(controller, defender.PlayerId);

        Assert.That(
            controller.Reactions.TryClaim(id, defender.PlayerId, 101d),
            Is.True);

        var stillClaimed = controller.ResolveAttackContactWithReactions(
            session, execution, 1000d);

        Assert.That(stillClaimed.Outcome, Is.EqualTo(MatchCommandOutcome.PendingReaction));
        Assert.That(controller.Reactions.CurrentWindowId, Is.EqualTo(id));
        Assert.That(
            controller.Reactions.CurrentState,
            Is.EqualTo(ReactionWindowState.Claimed));

        var choice = controller.Reactions.GetClaimedChoices(id, defender.PlayerId)
            .Single(offer => offer.CardInstanceId == block.InstanceId);

        Assert.That(
            controller.Reactions.TrySelectReactionChoice(
                id, defender.PlayerId, choice).Success,
            Is.True);

        var contact = controller.ResolveAttackContactWithReactions(
            session, execution, 1001d);

        Assert.That(contact.Success, Is.True);
        Assert.That(contact.OperationResult.Value.Attack.DurabilityLost, Is.EqualTo(7));

        Assert.That(
            controller.ReactionScheduling.LastConsumedClosure.CommittedSpecialCount,
            Is.EqualTo(1));

        FinalizeDamageAttack(controller, session, contact.OperationResult.Value.Attack);
    }

    [Test]
    public void ScheduledAfterDamage_OffersRecoveryBeforeFinalization()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartFinisherCatalogMatch(catalog);

        PlayerState attacker = BeginTurn(controller);
        PlayerState defender = GetFinisherDefender(controller);

        ClearSchedulingFixtureHandSpecials(controller);

        var adrenaline = PrepareActualSpecialCard(
            controller, defender, SpecialType.AdrenalineRush,
            SpecialTrigger.AfterDamage | SpecialTrigger.AfterAttackResolution);

        var sequence = PrepareDamageSequence(controller, attacker, 12);
        EnterAttackPhase(controller);

        var session = Declare(controller, sequence);
        var execution = BeginAttempt(controller, session, 0);
        var attack = ResolveDamageAttack(controller, session, execution);

        int before = defender.Durability.CurrentDurability;

        var first = controller.FinalizeAttackAttemptWithReactions(
            session, attack, 100d);

        Assert.That(first.Outcome, Is.EqualTo(MatchCommandOutcome.PendingReaction));
        Assert.That(first.WasDispatched, Is.False);

        int id = AssertScheduledDecision(controller, defender.PlayerId);

        SelectScheduledSpecial(controller, id, defender, adrenaline, 101d);

        Assert.That(defender.Durability.CurrentDurability, Is.EqualTo(before + 10));

        var finalization = controller.FinalizeAttackAttemptWithReactions(
            session, attack, 102d);

        Assert.That(finalization.Success, Is.True);
        Assert.That(controller.HasPendingReactionDecision, Is.False);
        Assert.That(controller.IsResolving, Is.False);
        Assert.That(
            controller.ReactionScheduling.LastConsumedClosure.Context.Timing,
            Is.EqualTo(SpecialActivationTiming.AfterIncomingAttackDamage));
    }

    [Test]
    public void ScheduledMiss_SkipsDefensiveAndAfterDamageWindows()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartFinisherCatalogMatch(catalog);

        PlayerState attacker = BeginTurn(controller);
        PlayerState defender = GetFinisherDefender(controller);

        ClearSchedulingFixtureHandSpecials(controller);

        var block = PrepareActualSpecialCard(
            controller, defender, SpecialType.Block,
            SpecialTrigger.BeforeDamage | SpecialTrigger.BeforeDefeat);

        PrepareActualSpecialCard(
            controller, defender, SpecialType.AdrenalineRush,
            SpecialTrigger.AfterDamage | SpecialTrigger.AfterAttackResolution);

        var sequence = PrepareAccuracySequence(controller, attacker, 5);
        EnterAttackPhase(controller);

        var session = Declare(controller, sequence);

        // Deterministic fixture-only roll modifier guarantees a miss.
        var begun = controller.BeginAttackAttempt(
            session, 0, effectRollModifier: -100);

        Assert.That(begun.Success, Is.True);

        var execution = begun.OperationResult.Value.Execution;

        Assert.That(execution.Accuracy.IsSuccessful, Is.False);

        var contact = controller.ResolveAttackContactWithReactions(
            session, execution, 100d);

        Assert.That(contact.Success, Is.True);
        Assert.That(contact.OperationResult.Value.Attack.IsMiss, Is.True);
        Assert.That(controller.HasPendingReactionDecision, Is.False);

        Assert.That(
            controller.FinalizeAttackAttemptWithReactions(
                session, contact.OperationResult.Value.Attack, 101d).Success,
            Is.True);

        Assert.That(controller.HasPendingReactionDecision, Is.False);
        Assert.That(controller.ReactionScheduling.LastOpenOutcome, Is.Null);
        Assert.That(
            controller.ZoneManager.GetZone(block.InstanceId),
            Is.EqualTo(CardZone.Hand));
        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void ScheduledDefeatingContact_SkipsAfterDamageWindow()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartFinisherCatalogMatch(catalog);

        PlayerState attacker = BeginTurn(controller);
        PlayerState defender = GetFinisherDefender(controller);

        ClearSchedulingFixtureHandSpecials(controller);

        PrepareActualSpecialCard(
            controller, defender, SpecialType.AdrenalineRush,
            SpecialTrigger.AfterDamage | SpecialTrigger.AfterAttackResolution);

        var sequence = PrepareDamageSequence(controller, attacker, 1000);
        EnterAttackPhase(controller);

        var session = Declare(controller, sequence);
        var execution = BeginAttempt(controller, session, 0);
        var attack = ResolveDamageAttack(controller, session, execution);

        Assert.That(attack.DefenderDefeated, Is.True);

        var result = controller.FinalizeAttackAttemptWithReactions(
            session, attack, 100d);

        Assert.That(result.Success, Is.True);
        Assert.That(result.IsMatchCompleted, Is.True);
        Assert.That(controller.HasPendingReactionDecision, Is.False);
        Assert.That(controller.ReactionScheduling.LastOpenOutcome, Is.Null);
        Assert.That(controller.IsResolving, Is.False);
    }

    [TestCase(double.NaN)]
    [TestCase(double.PositiveInfinity)]
    [TestCase(-1d)]
    public void ScheduledDeclaration_InvalidTimestampDoesNotDispatch(double time)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartFinisherCatalogMatch(catalog);

        PlayerState attacker = BeginTurn(controller);
        PlayerState defender = GetFinisherDefender(controller);

        ClearSchedulingFixtureHandSpecials(controller);

        var sequence = PrepareDamageSequence(controller, attacker, 12);
        EnterAttackPhase(controller);

        var result = controller.DeclareAttackSequenceWithReactions(
            attacker.PlayerId, defender.PlayerId, sequence, time);

        Assert.That(result.Outcome, Is.EqualTo(MatchCommandOutcome.InvalidContext));
        Assert.That(result.WasCommitted, Is.False);
        Assert.That(controller.HasPendingReactionDecision, Is.False);

        var valid = controller.DeclareAttackSequenceWithReactions(
            attacker.PlayerId, defender.PlayerId, sequence, 100d);

        Assert.That(valid.Success, Is.True);

        var execution = BeginAttempt(controller, valid.Session, 0);
        FinishAttempt(controller, valid.Session, execution);
    }
}

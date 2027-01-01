using NUnit.Framework;
using StrikeKings.Core;

public partial class AttackPhaseCommandTests
{
    [Test]
    public void AttackVictory_LethalSingleAttack_CompletesMatchUsingTransaction()
    {
        var session = CreateCommittedCommandSequence();

        var attack = ResolveCommandAttempt(
            session,
            0,
            effectDamageModifier: 10000);

        Assert.That(attack.DefenderDefeated, Is.True);

        var result = controller.FinalizeAttackAttempt(session, attack);

        Assert.That(result.Success, Is.True);
        Assert.That(result.IsMatchCompleted, Is.True);
        Assert.That(result.VictoryResolutionAttempted, Is.True);
        Assert.That(result.ResourceVictory, Is.Not.Null);

        Assert.That(
            result.Outcome,
            Is.EqualTo(MatchCommandOutcome.MatchCompleted));

        Assert.That(
            result.ResourceVictory.TransactionResult.Value,
            Is.EqualTo(attack.Damage.Transaction.Value));

        Assert.That(controller.Winner, Is.SameAs(playerOne));

        Assert.That(
            controller.VictoryReason,
            Is.EqualTo(VictoryReason.DurabilityDepleted));

        Assert.That(controller.IsTerminal, Is.True);
        Assert.That(controller.IsResolving, Is.False);
        Assert.That(controller.IsExecutingCommand, Is.False);
    }

    [TestCase(2)]
    [TestCase(3)]
    public void AttackVictory_LethalFirstAttack_DiscardsEveryRemainingCard(
        int attackCount)
    {
        var session = CreateCommittedCommandSequence(
            attackCount: attackCount,
            energyCount: attackCount);

        Assert.That(playerOne.Energy.AvailableEnergy, Is.EqualTo(attackCount));

        var attack = ResolveCommandAttempt(
            session,
            0,
            effectDamageModifier: 10000);

        var result = controller.FinalizeAttackAttempt(session, attack);

        Assert.That(result.IsMatchCompleted, Is.True);
        Assert.That(result.SequenceResult.IsInterrupted, Is.True);
        Assert.That(result.SequenceResult.FinalizedAttackCount, Is.EqualTo(1));
        Assert.That(result.SequenceResult.FinalizedEnergySpent, Is.EqualTo(1));

        Assert.That(
            result.SequenceResult.UnresolvedDiscardCount,
            Is.EqualTo(attackCount - 1));

        Assert.That(
            playerOne.GetZoneCount(CardZone.CommittedAttack),
            Is.Zero);

        Assert.That(
            playerOne.GetZoneCount(CardZone.Resolving),
            Is.Zero);

        Assert.That(
            result.SequenceResult.Cleanup.ResolutionReleased,
            Is.True);

        Assert.That(controller.Winner, Is.SameAs(playerOne));
        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void AttackVictory_NonlethalCompletion_DoesNotResolveVictory()
    {
        var session = CreateCommittedCommandSequence();

        var attack = ResolveCommandAttempt(session, 0);

        var result = controller.FinalizeAttackAttempt(session, attack);

        Assert.That(result.Success, Is.True);
        Assert.That(result.SequenceEnded, Is.True);
        Assert.That(result.IsMatchCompleted, Is.False);
        Assert.That(result.VictoryResolutionAttempted, Is.False);

        Assert.That(result.ResourceVictory, Is.Null);
        Assert.That(controller.Winner, Is.Null);
        Assert.That(controller.IsActive, Is.True);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Cleanup));
        Assert.That(result.AttackPhaseCompleted, Is.True);
    }

    [Test]
    public void AttackVictory_BiteDownPreventsDefeat_DoesNotResolveVictory()
    {
        var session = CreateCommittedCommandSequence();

        var begun = controller.BeginAttackAttempt(
            session,
            0,
            effectRollModifier: 100);

        Assert.That(begun.Success, Is.True);

        var contact = controller.ResolveAttackContact(
            session,
            begun.OperationResult.Value.Execution,
            effectDamageModifier: 10000,
            authorizedBiteDown: true);

        Assert.That(contact.Success, Is.True);

        var attack = contact.OperationResult.Value.Attack;

        Assert.That(attack.DefeatPrevented, Is.True);
        Assert.That(attack.DefenderDefeated, Is.False);

        var result = controller.FinalizeAttackAttempt(session, attack);

        Assert.That(result.Success, Is.True);
        Assert.That(result.SequenceResult.EndedByDefeat, Is.False);
        Assert.That(result.VictoryResolutionAttempted, Is.False);

        Assert.That(playerTwo.Durability.CurrentDurability, Is.EqualTo(5));
        Assert.That(controller.IsActive, Is.True);
        Assert.That(controller.Winner, Is.Null);
    }

    [Test]
    public void AttackVictory_LethalContact_DoesNotCompleteBeforeFinalization()
    {
        var session = CreateCommittedCommandSequence(
            attackCount: 2,
            energyCount: 2);

        var attack = ResolveCommandAttempt(
            session,
            0,
            effectDamageModifier: 10000);

        Assert.That(attack.DefenderDefeated, Is.True);
        Assert.That(controller.Winner, Is.Null);
        Assert.That(controller.IsTerminal, Is.False);
        Assert.That(controller.IsResolving, Is.True);

        Assert.That(
            playerOne.GetZoneCount(CardZone.Resolving),
            Is.EqualTo(1));

        Assert.That(
            playerOne.GetZoneCount(CardZone.CommittedAttack),
            Is.EqualTo(1));

        var result = controller.FinalizeAttackAttempt(session, attack);

        Assert.That(result.IsMatchCompleted, Is.True);
        Assert.That(controller.Winner, Is.SameAs(playerOne));
        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void AttackVictory_PendingFinalization_DefersVictoryUntilRetry()
    {
        var session = CreateCommittedCommandSequence();

        var attack = ResolveCommandAttempt(
            session,
            0,
            effectDamageModifier: 10000);

        var unrelated = RegisterCard(
            playerTwo,
            CardZone.Resolving,
            attackDefinition);

        var pending = controller.FinalizeAttackAttempt(session, attack);

        Assert.That(pending.Success, Is.False);
        Assert.That(pending.VictoryResolutionAttempted, Is.False);
        Assert.That(pending.SequenceEnded, Is.False);
        Assert.That(controller.Winner, Is.Null);
        Assert.That(controller.IsResolving, Is.True);

        Assert.That(
            zones.TryTransferCard(
                unrelated.InstanceId,
                CardZone.Resolving,
                CardZone.DiscardPile),
            Is.True);

        var retried = controller.FinalizeAttackAttempt(session, attack);

        Assert.That(retried.IsMatchCompleted, Is.True);
        Assert.That(retried.VictoryResolutionAttempted, Is.True);
        Assert.That(retried.SequenceResult.FinalizedAttackCount, Is.EqualTo(1));
        Assert.That(controller.Winner, Is.SameAs(playerOne));
    }

    [Test]
    public void AttackVictory_CompletedMatch_RejectsFurtherCommands()
    {
        var session = CreateCommittedCommandSequence();

        var attack = ResolveCommandAttempt(
            session,
            0,
            effectDamageModifier: 10000);

        Assert.That(
            controller.FinalizeAttackAttempt(session, attack).IsMatchCompleted,
            Is.True);

        Assert.That(
            controller.BeginAttackAttempt(session, 0).Outcome,
            Is.EqualTo(MatchCommandOutcome.InvalidContext));

        Assert.That(
            controller.CompleteAttackPhase(playerOne.PlayerId).Outcome,
            Is.EqualTo(MatchCommandOutcome.InvalidContext));

        Assert.That(
            controller.DeclareAttackSequence(
                playerOne.PlayerId,
                playerTwo.PlayerId,
                null).Outcome,
            Is.EqualTo(MatchCommandOutcome.InvalidContext));

        Assert.That(controller.Winner, Is.SameAs(playerOne));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void AttackVictory_ExternalDefeat_RequiresAuthorizedEvidence(
        bool defeatedAttacker)
    {
        var session = CreateCommittedCommandSequence();

        PlayerState defeated = defeatedAttacker
            ? playerOne
            : playerTwo;

        PlayerState expectedWinner = defeatedAttacker
            ? playerTwo
            : playerOne;

        // Simulate a separate trusted gameplay damage operation.
        var damage = defeated.ResourceResolver.TryApplyDamage(10000);

        Assert.That(damage.Success, Is.True);
        Assert.That(damage.IsDefeated, Is.True);

        var interrupted = controller.InterruptAttackSequence(session, 0);

        Assert.That(
            interrupted.Outcome,
            Is.EqualTo(MatchCommandOutcome.VictoryResolutionRejected));

        Assert.That(interrupted.SequenceEnded, Is.True);
        Assert.That(interrupted.SequenceResult.EndedByDefeat, Is.True);
        Assert.That(interrupted.VictoryResolutionAttempted, Is.True);

        Assert.That(
            interrupted.ResourceVictory.VictoryResult.Outcome,
            Is.EqualTo(VictoryResolutionOutcome.InvalidEvidence));

        Assert.That(controller.Winner, Is.Null);
        Assert.That(controller.IsResolving, Is.False);

        // Supply the genuine external transaction through the
        // existing authorized resource victory pipeline.
        var victory = controller.ResolveResourceVictory(
            defeated,
            damage);

        Assert.That(victory.IsMatchCompleted, Is.True);
        Assert.That(controller.Winner, Is.SameAs(expectedWinner));
    }

    [Test]
    public void AttackVictory_MissedAttack_DoesNotResolveVictory()
    {
        var session = CreateCommittedCommandSequence();

        var attack = ResolveCommandAttempt(
            session,
            0,
            effectRollModifier: -100);

        Assert.That(attack.IsMiss, Is.True);

        var result = controller.FinalizeAttackAttempt(session, attack);

        Assert.That(result.Success, Is.True);
        Assert.That(result.VictoryResolutionAttempted, Is.False);
        Assert.That(result.SequenceResult.IsCompleted, Is.True);
        Assert.That(controller.Winner, Is.Null);
    }

    [Test]
    public void AttackVictory_ExplicitInterruption_DoesNotResolveVictory()
    {
        var session = CreateCommittedCommandSequence(
            attackCount: 2);

        var result = controller.InterruptAttackSequence(session, 0);

        Assert.That(result.Success, Is.True);
        Assert.That(result.SequenceEnded, Is.True);
        Assert.That(result.VictoryResolutionAttempted, Is.False);
        Assert.That(result.SequenceResult.IsInterrupted, Is.True);
        Assert.That(controller.IsActive, Is.True);
    }

    [Test]
    public void AttackVictory_InsufficientEnergy_DoesNotResolveVictory()
    {
        var session = CreateCommittedCommandSequence(
            attackCount: 2,
            energyCount: 2);
        Assert.That(playerOne.ResourceResolver.TrySpendEnergy(1).Success, Is.True);

        var first = ResolveCommandAttempt(session, 0);

        Assert.That(
            controller.FinalizeAttackAttempt(session, first).Success,
            Is.True);

        var second = controller.BeginAttackAttempt(session, 1);

        Assert.That(second.Success, Is.False);
        Assert.That(second.SequenceEnded, Is.True);
        Assert.That(second.VictoryResolutionAttempted, Is.False);

        Assert.That(
            second.SequenceResult.TerminationReason,
            Is.EqualTo(AttackSequenceTerminationReason.InsufficientEnergy));

        Assert.That(controller.IsActive, Is.True);
        Assert.That(controller.Winner, Is.Null);
    }

    [Test]
    public void AttackVictory_SecondOfThreeAttacks_PreservesPreviousResults()
    {
        var session = CreateCommittedCommandSequence(
            attackCount: 3,
            energyCount: 3);

        var first = ResolveCommandAttempt(session, 0);

        var firstFinalized = controller.FinalizeAttackAttempt(
            session,
            first);

        Assert.That(firstFinalized.Success, Is.True);
        Assert.That(firstFinalized.SequenceEnded, Is.False);
        Assert.That(firstFinalized.VictoryResolutionAttempted, Is.False);

        var second = ResolveCommandAttempt(
            session,
            1,
            effectDamageModifier: 10000);

        var completed = controller.FinalizeAttackAttempt(
            session,
            second);

        Assert.That(completed.IsMatchCompleted, Is.True);
        Assert.That(completed.SequenceResult.FinalizedAttackCount, Is.EqualTo(2));
        Assert.That(completed.SequenceResult.UnresolvedDiscardCount, Is.EqualTo(1));

        Assert.That(
            completed.SequenceResult.FinalizedAttacks[0],
            Is.SameAs(first));

        Assert.That(
            completed.SequenceResult.LastFinalizedAttack,
            Is.SameAs(second));

        Assert.That(
            completed.ResourceVictory.TransactionResult.Value,
            Is.EqualTo(second.Damage.Transaction.Value));
    }

    [Test]
    public void AttackVictory_FullyBlockedDamage_DoesNotResolveVictory()
    {
        var session = CreateCommittedCommandSequence();

        var begun = controller.BeginAttackAttempt(
            session,
            0,
            effectRollModifier: 100);

        var contact = controller.ResolveAttackContact(
            session,
            begun.OperationResult.Value.Execution,
            defenseReaction: AttackDefenseReaction.Block);

        Assert.That(contact.Success, Is.True);

        var attack = contact.OperationResult.Value.Attack;

        Assert.That(attack.IsBlocked, Is.True);
        Assert.That(attack.IsContact, Is.True);
        Assert.That(attack.DurabilityLost, Is.Zero);

        var result = controller.FinalizeAttackAttempt(session, attack);

        Assert.That(result.Success, Is.True);
        Assert.That(result.VictoryResolutionAttempted, Is.False);
        Assert.That(controller.Winner, Is.Null);
    }
}

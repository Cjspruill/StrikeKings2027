using NUnit.Framework;
using StrikeKings.Core;

public partial class AttackPhaseCommandTests
{
    [Test]
    public void OrdinarySequenceCompletion_AdvancesToCleanup()
    {
        var session = CreateCommittedCommandSequence();

        var attack = ResolveCommandAttempt(session, 0);

        var result = controller.FinalizeAttackAttempt(session, attack);

        Assert.That(result.Success, Is.True);
        Assert.That(result.SequenceEnded, Is.True);
        Assert.That(result.AttackPhaseCompleted, Is.True);

        Assert.That(
            result.PhaseCompletion.PhaseBefore,
            Is.EqualTo(MatchPhase.Attack));

        Assert.That(
            result.PhaseCompletion.PhaseAfter,
            Is.EqualTo(MatchPhase.Cleanup));

        Assert.That(result.PhaseCompletion.TurnAdvanced, Is.False);
        Assert.That(controller.IsResolving, Is.False);

        Assert.That(
            controller.PhaseManager.LastAttackCompletionTurnNumber,
            Is.EqualTo(controller.TurnNumber));

        Assert.That(
            controller.PhaseManager.LastAttackCompletionReason,
            Is.EqualTo(AttackPhaseCompletionReason.Normal));
    }

    [Test]
    public void OrdinarySequenceCompletion_OnlyFinalAttackAdvancesPhase()
    {
        var session = CreateCommittedCommandSequence(
            attackCount: 2,
            energyCount: 2);

        var first = ResolveCommandAttempt(session, 0);

        var firstFinalized = controller.FinalizeAttackAttempt(
            session,
            first);

        Assert.That(firstFinalized.Success, Is.True);
        Assert.That(firstFinalized.AttackPhaseCompleted, Is.False);
        Assert.That(firstFinalized.PhaseCompletion, Is.Null);

        Assert.That(
            controller.CurrentPhase,
            Is.EqualTo(MatchPhase.Attack));

        Assert.That(controller.IsResolving, Is.True);

        var second = ResolveCommandAttempt(session, 1);

        var secondFinalized = controller.FinalizeAttackAttempt(
            session,
            second);

        Assert.That(secondFinalized.Success, Is.True);
        Assert.That(secondFinalized.AttackPhaseCompleted, Is.True);

        Assert.That(
            controller.CurrentPhase,
            Is.EqualTo(MatchPhase.Cleanup));
    }

    [Test]
    public void OrdinarySequenceInterruption_AdvancesToCleanup()
    {
        var session = CreateCommittedCommandSequence(
            attackCount: 2);

        var result = controller.InterruptAttackSequence(session, 0);

        Assert.That(result.Success, Is.True);
        Assert.That(result.SequenceResult.IsInterrupted, Is.True);
        Assert.That(result.AttackPhaseCompleted, Is.True);

        Assert.That(
            result.SequenceResult.UnresolvedDiscardCount,
            Is.EqualTo(2));

        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Cleanup));
        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void OrdinarySequenceInsufficientEnergy_AdvancesToCleanup()
    {
        var session = CreateCommittedCommandSequence(
            attackCount: 2,
            energyCount: 2);
        Assert.That(playerOne.ResourceResolver.TrySpendEnergy(1).Success, Is.True);

        var first = ResolveCommandAttempt(session, 0);

        controller.FinalizeAttackAttempt(session, first);

        var next = controller.BeginAttackAttempt(session, 1);

        Assert.That(next.Success, Is.False);
        Assert.That(next.SequenceEnded, Is.True);
        Assert.That(next.AttackPhaseCompleted, Is.True);

        Assert.That(
            next.SequenceResult.TerminationReason,
            Is.EqualTo(AttackSequenceTerminationReason.InsufficientEnergy));

        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Cleanup));
        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void OrdinarySequenceDefeat_DoesNotAttemptPhaseCompletion()
    {
        var session = CreateCommittedCommandSequence();

        var attack = ResolveCommandAttempt(
            session,
            0,
            effectDamageModifier: 10000);

        var result = controller.FinalizeAttackAttempt(session, attack);

        Assert.That(result.IsMatchCompleted, Is.True);
        Assert.That(result.AttackPhaseCompleted, Is.False);
        Assert.That(result.PhaseCompletion, Is.Null);
        Assert.That(controller.Winner, Is.SameAs(playerOne));
    }

    [Test]
    public void AttackPhaseCompletion_NoCommittedSequence_AllowsPass()
    {
        EnterAttack(playerOne);

        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);
        Assert.That(controller.CanCompleteAttackPhase(playerOne.PlayerId), Is.True);

        var result = controller.CompleteAttackPhase(playerOne.PlayerId);

        Assert.That(result.Success, Is.True);
        Assert.That(result.PhaseAfter, Is.EqualTo(MatchPhase.Cleanup));
    }

    [Test]
    public void AttackPhaseCompletion_CommitmentWithoutEvidence_BlocksPass()
    {
        EnterAttack(playerOne);

        Assert.That(controller.Match.TryBeginResolution(), Is.True);

        try
        {
            controller.Match.RecordAttackCommitment(playerOne.PlayerId);
        }
        finally
        {
            Assert.That(controller.Match.TryEndResolution(), Is.True);
        }

        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.True);

        Assert.That(
            controller.CanCompleteAttackPhase(playerOne.PlayerId),
            Is.False);

        Assert.That(
            controller.PhaseManager.TryCompleteAttackPhase(
                playerOne.PlayerId),
            Is.False);

        var result = controller.CompleteAttackPhase(playerOne.PlayerId);

        Assert.That(
            result.Outcome,
            Is.EqualTo(MatchCommandOutcome.PhaseRejected));

        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Attack));
    }

    [Test]
    public void AttackPhaseCompletion_CleanedSequence_AllowsManualCompletion()
    {
        var session = CreateCommittedCommandSequence();

        // Use the lower-level resolver deliberately, without
        // dispatching the automatic phase completion command.
        var interrupted = controller.Attacks.TryInterruptSequence(
            session,
            0);

        Assert.That(interrupted.Success, Is.True);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Attack));

        Assert.That(
            controller.CanCompleteAttackPhase(playerOne.PlayerId),
            Is.True);

        var result = controller.CompleteAttackPhase(playerOne.PlayerId);

        Assert.That(result.Success, Is.True);
        Assert.That(result.PhaseAfter, Is.EqualTo(MatchPhase.Cleanup));
    }

    [Test]
    public void AttackPhaseCompletion_ForeignMatchEvidence_IsRejected()
    {
        var foreignMatch = new MatchState(
            controller.Settings,
            playerOne,
            playerTwo);

        var session = CreateCommittedCommandSequence();

        Assert.That(
            controller.Attacks.TryInterruptSequence(session, 0).Success,
            Is.True);

        // Construct evidence with a different originating match
        // to verify the reference identity restriction.
        var foreignResult = new AttackSequenceResolutionResult(
            foreignMatch,
            session,
            session.LastCleanup.Value);

        Assert.That(
            controller.PhaseManager
                .TryCompleteAttackPhaseAfterOrdinarySequence(
                    playerOne.PlayerId,
                    foreignResult),
            Is.False);

        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Attack));

        Assert.That(
            controller.CompleteAttackPhase(playerOne.PlayerId).Success,
            Is.True);
    }

    [Test]
    public void AttackPhaseCompletion_DefeatEvidence_RequiresVictoryResolution()
    {
        var session = CreateCommittedCommandSequence();

        var attack = ResolveCommandAttempt(
            session,
            0,
            effectDamageModifier: 10000);

        // Bypass MatchController victory dispatch for this test.
        var finalized = controller.Attacks.TryFinalizeCurrentAttempt(
            session,
            attack);

        Assert.That(finalized.Success, Is.True);
        Assert.That(session.SequenceResult.EndedByDefeat, Is.True);

        Assert.That(
            controller.PhaseManager
                .TryCompleteAttackPhaseAfterOrdinarySequence(
                    playerOne.PlayerId,
                    session.SequenceResult),
            Is.False);

        var victory = controller.ResolveResourceVictory(
            playerTwo,
            attack.Damage.Transaction.Value);

        Assert.That(victory.IsMatchCompleted, Is.True);
    }

    [Test]
    public void AttackSequenceExclusivity_CompletedSequence_RejectsSecondDeclaration()
    {
        var session = CreateCommittedCommandSequence();

        var attack = ResolveCommandAttempt(session, 0);

        Assert.That(
            controller.FinalizeAttackAttempt(session, attack)
                .AttackPhaseCompleted,
            Is.True);

        var selection = CreateDeclarationSelection(playerOne);

        var second = controller.DeclareAttackSequence(
            playerOne.PlayerId,
            playerTwo.PlayerId,
            selection);

        Assert.That(second.Success, Is.False);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Cleanup));

        Assert.That(
            zones.GetZone(selection.Selections[0].CardInstanceId),
            Is.EqualTo(CardZone.Hand));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void AttackSequenceExclusivity_NowOrNeverAfterOrdinaryCommitment_IsRejected(
        bool matchingDice)
    {
        var session = CreateCommittedCommandSequence();

        // Leave the phase open while retaining the ordinary
        // sequence commitment marker.
        Assert.That(
            controller.Attacks.TryInterruptSequence(session, 0).Success,
            Is.True);

        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Attack));

        // The existing helper supplies attempted evidence directly.
        // This is not a legitimate second player action.
        var evidence = CreateAttempt(
            playerOne,
            firstDie: 1,
            secondDie: matchingDice ? 1 : 2);

        Assert.That(evidence.CostResult.Success, Is.True);

        var validation =
            controller.VictoryResolver.ResolveNowOrNeverVictory(
                evidence);

        Assert.That(
            validation.Outcome,
            Is.EqualTo(VictoryResolutionOutcome.InvalidContext));

        var result =
            controller.ResolveNowOrNeverOutcome(evidence);

        Assert.That(
            result.Outcome,
            Is.EqualTo(MatchCommandOutcome.VictoryResolutionRejected));

        Assert.That(controller.Winner, Is.Null);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Attack));
    }

    [Test]
    public void AttackSequenceExclusivity_FailedNowOrNeverCompletionAfterOrdinary_IsRejected()
    {
        var session = CreateCommittedCommandSequence();

        Assert.That(
            controller.Attacks.TryInterruptSequence(session, 0).Success,
            Is.True);

        var evidence = CreateAttempt(
            playerOne,
            firstDie: 1,
            secondDie: 2);

        var result =
            controller.CompleteAttackPhaseAfterFailedNowOrNever(
                playerOne.PlayerId,
                evidence);

        Assert.That(
            result.Outcome,
            Is.EqualTo(MatchCommandOutcome.PhaseRejected));

        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Attack));
    }

    [Test]
    public void AttackSequenceExclusivity_FailedNowOrNever_BlocksOrdinaryDeclaration()
    {
        EnterAttack(playerOne);

        var selection = CreateDeclarationSelection(playerOne);

        var evidence = CreateAttempt(
            playerOne,
            firstDie: 1,
            secondDie: 2);

        var nowOrNever = controller.ResolveNowOrNeverOutcome(evidence);

        Assert.That(nowOrNever.Success, Is.True);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Cleanup));

        var declaration = controller.DeclareAttackSequence(
            playerOne.PlayerId,
            playerTwo.PlayerId,
            selection);

        Assert.That(declaration.Success, Is.False);
    }

    [Test]
    public void AttackSequenceExclusivity_SuccessfulNowOrNever_BlocksOrdinaryDeclaration()
    {
        EnterAttack(playerOne);

        var selection = CreateDeclarationSelection(playerOne);

        var evidence = CreateAttempt(
            playerOne,
            firstDie: 1,
            secondDie: 1);

        var nowOrNever = controller.ResolveNowOrNeverOutcome(evidence);

        Assert.That(
            nowOrNever.Outcome,
            Is.EqualTo(MatchCommandOutcome.MatchCompleted));

        var declaration = controller.DeclareAttackSequence(
            playerOne.PlayerId,
            playerTwo.PlayerId,
            selection);

        Assert.That(
            declaration.Outcome,
            Is.EqualTo(MatchCommandOutcome.InvalidContext));
    }

    [Test]
    public void OrdinarySequencePendingFinalization_DoesNotAdvancePhase()
    {
        var session = CreateCommittedCommandSequence();

        var attack = ResolveCommandAttempt(session, 0);

        var unrelated = RegisterCard(
            playerTwo,
            CardZone.Resolving,
            attackDefinition);

        var pending = controller.FinalizeAttackAttempt(session, attack);

        Assert.That(pending.Success, Is.False);
        Assert.That(pending.PhaseCompletion, Is.Null);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Attack));

        Assert.That(
            zones.TryTransferCard(
                unrelated.InstanceId,
                CardZone.Resolving,
                CardZone.DiscardPile),
            Is.True);

        var retried = controller.FinalizeAttackAttempt(session, attack);

        Assert.That(retried.Success, Is.True);
        Assert.That(retried.AttackPhaseCompleted, Is.True);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Cleanup));
    }

    [Test]
    public void AttackPhaseCompletion_CleanedSequence_WrongPlayerIsRejected()
    {
        var session = CreateCommittedCommandSequence();

        Assert.That(
            controller.Attacks.TryInterruptSequence(session, 0).Success,
            Is.True);

        Assert.That(
            controller.CanCompleteAttackPhase(playerTwo.PlayerId),
            Is.False);

        var wrongPlayer = controller.CompleteAttackPhase(
            playerTwo.PlayerId);

        Assert.That(wrongPlayer.Success, Is.False);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Attack));

        Assert.That(
            controller.CompleteAttackPhase(playerOne.PlayerId).Success,
            Is.True);
    }
}

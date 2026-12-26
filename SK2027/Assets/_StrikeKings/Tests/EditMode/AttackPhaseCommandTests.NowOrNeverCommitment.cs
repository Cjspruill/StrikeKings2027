using System;
using System.Reflection;
using NUnit.Framework;
using StrikeKings.Core;

public partial class AttackPhaseCommandTests
{
    private void CleanNowOrNeverCommitmentTestFixture(
        NowOrNeverCommitment commitment)
    {
        // Test-only cleanup until the execution resolver
        // is implemented.
        Assert.That(
            zones.TryTransferCard(
                commitment.CardInstanceId,
                CardZone.CommittedAttack,
                CardZone.DiscardPile),
            Is.True);

        Assert.That(
            controller.Match.TryEndResolution(),
            Is.True);
    }

    [Test]
    public void NowOrNeverCommitmentResolver_NullValidator_Throws()
    {
        Assert.Throws<ArgumentNullException>(
            () => new NowOrNeverCommitmentResolver(null));
    }

    [Test]
    public void NowOrNeverCommitmentResolver_InitialState_IsInactive()
    {
        var resolver = controller.NowOrNeverCommitments;

        Assert.That(resolver.Match, Is.SameAs(controller.Match));
        Assert.That(resolver.ActiveCommitment, Is.Null);
        Assert.That(resolver.HasActiveCommitment, Is.False);
    }

    [TestCase(2)]
    [TestCase(3)]
    public void NowOrNeverCommitment_ValidDeclaration_CommitsWithoutSpendingEnergy(
        int energyCount)
    {
        EnterAttack(playerOne);

        var card = RegisterEligibleNowOrNever(energyCount);

        int handBefore = playerOne.HandCount;

        var result =
            controller.NowOrNeverCommitments.TryCommit(
                playerOne.PlayerId,
                card.InstanceId);

        Assert.That(result.Success, Is.True);

        try
        {
            var commitment = result.Commitment;

            Assert.That(commitment.Card, Is.SameAs(card));
            Assert.That(commitment.PlayerId, Is.EqualTo(playerOne.PlayerId));
            Assert.That(commitment.TurnNumber, Is.EqualTo(controller.TurnNumber));
            Assert.That(commitment.RoundNumber, Is.EqualTo(controller.RoundNumber));

            Assert.That(
                commitment.AvailableEnergyAtCommitment,
                Is.EqualTo(energyCount));

            Assert.That(
                zones.GetZone(card.InstanceId),
                Is.EqualTo(CardZone.CommittedAttack));

            Assert.That(playerOne.HandCount, Is.EqualTo(handBefore - 1));
            Assert.That(playerOne.Energy.AvailableEnergy, Is.EqualTo(energyCount));

            Assert.That(controller.Match.HasCommittedNowOrNeverThisTurn, Is.True);
            Assert.That(controller.Match.HasCommittedOrdinaryAttackThisTurn, Is.False);

            Assert.That(
                controller.NowOrNeverCommitments.ActiveCommitment,
                Is.SameAs(commitment));

            Assert.That(controller.NowOrNeverCommitments.HasActiveCommitment, Is.True);
            Assert.That(controller.IsResolving, Is.True);
        }
        finally
        {
            CleanNowOrNeverCommitmentTestFixture(result.Commitment);
        }
    }

    [Test]
    public void NowOrNeverCommitment_SecondCommitment_IsRejected()
    {
        EnterAttack(playerOne);

        var firstCard = RegisterEligibleNowOrNever();

        var secondCard = RegisterCard(
            playerOne,
            CardZone.Hand,
            nowOrNeverDefinition);

        var first = controller.NowOrNeverCommitments.TryCommit(
            playerOne.PlayerId,
            firstCard.InstanceId);

        Assert.That(first.Success, Is.True);

        try
        {
            var second = controller.NowOrNeverCommitments.TryCommit(
                playerOne.PlayerId,
                secondCard.InstanceId);

            Assert.That(second.Success, Is.False);

            Assert.That(
                second.Validation.Outcome,
                Is.EqualTo(NowOrNeverValidationOutcome.ResolutionInProgress));

            Assert.That(
                zones.GetZone(secondCard.InstanceId),
                Is.EqualTo(CardZone.Hand));

            Assert.That(
                controller.NowOrNeverCommitments.ActiveCommitment,
                Is.SameAs(first.Commitment));
        }
        finally
        {
            CleanNowOrNeverCommitmentTestFixture(first.Commitment);
        }
    }

    [Test]
    public void NowOrNeverCommitment_BlocksOrdinaryAttack()
    {
        EnterAttack(playerOne);

        var card = RegisterEligibleNowOrNever();
        var selection = CreateDeclarationSelection(playerOne);

        var committed = controller.NowOrNeverCommitments.TryCommit(
            playerOne.PlayerId,
            card.InstanceId);

        Assert.That(committed.Success, Is.True);

        try
        {
            var ordinary = controller.DeclareAttackSequence(
                playerOne.PlayerId,
                playerTwo.PlayerId,
                selection);

            Assert.That(
                ordinary.Outcome,
                Is.EqualTo(MatchCommandOutcome.ResolutionInProgress));

            Assert.That(ordinary.WasCommitted, Is.False);
        }
        finally
        {
            CleanNowOrNeverCommitmentTestFixture(committed.Commitment);
        }

        var retry = controller.DeclareAttackSequence(
            playerOne.PlayerId,
            playerTwo.PlayerId,
            selection);

        Assert.That(retry.Success, Is.False);

        Assert.That(
            retry.Validation.Value.Outcome,
            Is.EqualTo(AttackValidationOutcome.AttackAlreadyCommitted));
    }

    [Test]
    public void NowOrNeverCommitment_ExistingOrdinaryCommitment_IsRejected()
    {
        EnterAttack(playerOne);

        var card = RegisterEligibleNowOrNever();

        RecordTestAttackCommitment(
            AttackCommitmentKind.OrdinarySequence);

        var result = controller.NowOrNeverCommitments.TryCommit(
            playerOne.PlayerId,
            card.InstanceId);

        Assert.That(result.Success, Is.False);

        Assert.That(
            result.Validation.Outcome,
            Is.EqualTo(NowOrNeverValidationOutcome.AttackAlreadyCommitted));

        Assert.That(zones.GetZone(card.InstanceId), Is.EqualTo(CardZone.Hand));
        Assert.That(controller.IsResolving, Is.False);
    }

    [TestCase(0)]
    [TestCase(1)]
    public void NowOrNeverCommitment_InsufficientEnergy_DoesNotCommit(
        int energyCount)
    {
        EnterAttack(playerOne);

        var card = RegisterEligibleNowOrNever(energyCount);

        var result = controller.NowOrNeverCommitments.TryCommit(
            playerOne.PlayerId,
            card.InstanceId);

        Assert.That(
            result.Outcome,
            Is.EqualTo(NowOrNeverCommitmentOutcome.ValidationRejected));

        Assert.That(
            result.Validation.Outcome,
            Is.EqualTo(NowOrNeverValidationOutcome.InsufficientEnergy));

        Assert.That(zones.GetZone(card.InstanceId), Is.EqualTo(CardZone.Hand));
        Assert.That(playerOne.Energy.AvailableEnergy, Is.EqualTo(energyCount));
        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);
        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void NowOrNeverCommitment_WrongCardOwner_IsRejected()
    {
        EnterAttack(playerOne);

        var card = RegisterCard(
            playerTwo,
            CardZone.Hand,
            nowOrNeverDefinition);

        var result = controller.NowOrNeverCommitments.TryCommit(
            playerOne.PlayerId,
            card.InstanceId);

        Assert.That(
            result.Validation.Outcome,
            Is.EqualTo(NowOrNeverValidationOutcome.WrongCardOwner));

        Assert.That(result.Commitment, Is.Null);
        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void NowOrNeverCommitment_UnknownCard_IsRejected()
    {
        EnterAttack(playerOne);

        var result = controller.NowOrNeverCommitments.TryCommit(
            playerOne.PlayerId,
            int.MaxValue);

        Assert.That(
            result.Validation.Outcome,
            Is.EqualTo(NowOrNeverValidationOutcome.UnknownCard));

        Assert.That(result.Commitment, Is.Null);
        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void NowOrNeverCommitment_CardOutsideHand_IsRejected()
    {
        EnterAttack(playerOne);

        var card = RegisterCard(
            playerOne,
            CardZone.DiscardPile,
            nowOrNeverDefinition);

        var result = controller.NowOrNeverCommitments.TryCommit(
            playerOne.PlayerId,
            card.InstanceId);

        Assert.That(
            result.Validation.Outcome,
            Is.EqualTo(NowOrNeverValidationOutcome.CardNotInHand));

        Assert.That(
            zones.GetZone(card.InstanceId),
            Is.EqualTo(CardZone.DiscardPile));

        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void NowOrNeverCommitment_BeforeAttackPhase_IsRejected()
    {
        Activate(playerOne);

        var card = RegisterEligibleNowOrNever();

        var result = controller.NowOrNeverCommitments.TryCommit(
            playerOne.PlayerId,
            card.InstanceId);

        Assert.That(
            result.Validation.Outcome,
            Is.EqualTo(NowOrNeverValidationOutcome.IncorrectPhase));

        Assert.That(result.Commitment, Is.Null);
        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void NowOrNeverCommitment_ExistingResolution_PreservesOriginalLock()
    {
        EnterAttack(playerOne);

        var card = RegisterEligibleNowOrNever();

        Assert.That(controller.Match.TryBeginResolution(), Is.True);

        try
        {
            var result = controller.NowOrNeverCommitments.TryCommit(
                playerOne.PlayerId,
                card.InstanceId);

            Assert.That(
                result.Validation.Outcome,
                Is.EqualTo(NowOrNeverValidationOutcome.ResolutionInProgress));

            Assert.That(controller.IsResolving, Is.True);
            Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);
        }
        finally
        {
            controller.Match.TryEndResolution();
        }
    }

    [Test]
    public void NowOrNeverCommitment_TransferRejected_ReleasesResolutionLock()
    {
        EnterAttack(playerOne);

        var card = RegisterEligibleNowOrNever();

        var trigger = RegisterCard(
            playerOne,
            CardZone.Hand);

        NowOrNeverCommitmentResult? nested = null;

        zones.OnTransactionCommitted += changes =>
        {
            if (nested.HasValue)
                return;

            nested = controller.NowOrNeverCommitments.TryCommit(
                playerOne.PlayerId,
                card.InstanceId);
        };

        Assert.That(
            zones.TryTransferCard(
                trigger.InstanceId,
                CardZone.Hand,
                CardZone.DiscardPile),
            Is.True);

        Assert.That(nested.HasValue, Is.True);

        Assert.That(
            nested.Value.Outcome,
            Is.EqualTo(NowOrNeverCommitmentOutcome.TransferRejected));

        Assert.That(controller.IsResolving, Is.False);
        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);
        Assert.That(zones.GetZone(card.InstanceId), Is.EqualTo(CardZone.Hand));

        var retried = controller.NowOrNeverCommitments.TryCommit(
            playerOne.PlayerId,
            card.InstanceId);

        Assert.That(retried.Success, Is.True);

        CleanNowOrNeverCommitmentTestFixture(retried.Commitment);
    }

    [Test]
    public void NowOrNeverCommitment_Notification_ObservesConsistentState()
    {
        EnterAttack(playerOne);

        var card = RegisterEligibleNowOrNever();

        bool observed = false;
        AttackCommitmentKind observedKind = AttackCommitmentKind.None;
        CardZone? observedZone = null;
        NowOrNeverCommitment observedCommitment = null;
        NowOrNeverCommitmentResult? nested = null;

        zones.OnTransactionCommitted += changes =>
        {
            if (observed)
                return;

            observed = true;

            observedKind =
                controller.Match.CurrentAttackCommitmentKind;

            observedZone = zones.GetZone(card.InstanceId);

            observedCommitment =
                controller.NowOrNeverCommitments.ActiveCommitment;

            nested = controller.NowOrNeverCommitments.TryCommit(
                playerOne.PlayerId,
                card.InstanceId);
        };

        var result = controller.NowOrNeverCommitments.TryCommit(
            playerOne.PlayerId,
            card.InstanceId);

        Assert.That(result.Success, Is.True);

        try
        {
            Assert.That(observed, Is.True);

            Assert.That(
                observedKind,
                Is.EqualTo(AttackCommitmentKind.NowOrNever));

            Assert.That(
                observedZone,
                Is.EqualTo(CardZone.CommittedAttack));

            Assert.That(observedCommitment, Is.SameAs(result.Commitment));
            Assert.That(nested.HasValue, Is.True);
            Assert.That(nested.Value.Success, Is.False);
        }
        finally
        {
            CleanNowOrNeverCommitmentTestFixture(result.Commitment);
        }
    }

    [Test]
    public void NowOrNeverCommitment_Ownership_RejectsOtherCommitmentRecord()
    {
        EnterAttack(playerOne);

        var card = RegisterEligibleNowOrNever();

        var resolver = controller.NowOrNeverCommitments;

        var result = resolver.TryCommit(
            playerOne.PlayerId,
            card.InstanceId);

        Assert.That(result.Success, Is.True);

        try
        {
            var alternateRecord = new NowOrNeverCommitment(
                controller.Match,
                result.Validation);

            Assert.That(
                resolver.OwnsCurrentCommitment(result.Commitment),
                Is.True);

            Assert.That(
                resolver.OwnsCurrentCommitment(alternateRecord),
                Is.False);

            Assert.That(
                resolver.OwnsCurrentCommitment(null),
                Is.False);
        }
        finally
        {
            CleanNowOrNeverCommitmentTestFixture(result.Commitment);
        }
    }

    [Test]
    public void NowOrNeverCommitment_ReleasedResolution_IsNoLongerActive()
    {
        EnterAttack(playerOne);

        var card = RegisterEligibleNowOrNever();

        var result = controller.NowOrNeverCommitments.TryCommit(
            playerOne.PlayerId,
            card.InstanceId);

        Assert.That(result.Success, Is.True);

        CleanNowOrNeverCommitmentTestFixture(result.Commitment);

        Assert.That(controller.NowOrNeverCommitments.HasActiveCommitment, Is.False);
        Assert.That(controller.Match.HasCommittedNowOrNeverThisTurn, Is.True);
        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void NowOrNeverCommitment_BlocksOrdinaryPhaseCompletion()
    {
        EnterAttack(playerOne);

        var card = RegisterEligibleNowOrNever();

        var result = controller.NowOrNeverCommitments.TryCommit(
            playerOne.PlayerId,
            card.InstanceId);

        Assert.That(result.Success, Is.True);

        try
        {
            Assert.That(
                controller.CompleteAttackPhase(playerOne.PlayerId).Outcome,
                Is.EqualTo(MatchCommandOutcome.ResolutionInProgress));
        }
        finally
        {
            CleanNowOrNeverCommitmentTestFixture(result.Commitment);
        }

        Assert.That(
            controller.CompleteAttackPhase(playerOne.PlayerId).Outcome,
            Is.EqualTo(MatchCommandOutcome.PhaseRejected));
    }

    [Test]
    public void NowOrNeverCommitment_PlayerTwo_CanCommitOnOwnTurn()
    {
        EnterAttack(playerTwo);

        RegisterCard(playerTwo, CardZone.Energy);
        RegisterCard(playerTwo, CardZone.Energy);

        var card = RegisterCard(
            playerTwo,
            CardZone.Hand,
            nowOrNeverDefinition);

        var result = controller.NowOrNeverCommitments.TryCommit(
            playerTwo.PlayerId,
            card.InstanceId);

        Assert.That(result.Success, Is.True);

        try
        {
            Assert.That(
                result.Commitment.PlayerId,
                Is.EqualTo(playerTwo.PlayerId));

            Assert.That(playerTwo.Energy.AvailableEnergy, Is.EqualTo(2));
            Assert.That(controller.Match.HasCommittedNowOrNeverThisTurn, Is.True);
        }
        finally
        {
            CleanNowOrNeverCommitmentTestFixture(result.Commitment);
        }
    }

    [Test]
    public void NowOrNeverCommitment_RejectedDeclaration_AllowsCorrectedAttempt()
    {
        EnterAttack(playerOne);

        var card = RegisterEligibleNowOrNever(0);

        var rejected = controller.NowOrNeverCommitments.TryCommit(
            playerOne.PlayerId,
            card.InstanceId);

        Assert.That(rejected.Success, Is.False);

        RegisterCard(playerOne, CardZone.Energy);
        RegisterCard(playerOne, CardZone.Energy);

        var accepted = controller.NowOrNeverCommitments.TryCommit(
            playerOne.PlayerId,
            card.InstanceId);

        Assert.That(accepted.Success, Is.True);

        CleanNowOrNeverCommitmentTestFixture(accepted.Commitment);
    }

    [TestCase("TryCommit")]
    [TestCase("OwnsCurrentCommitment")]
    public void NowOrNeverCommitmentResolver_MethodIsRestrictedToCoreAssembly(
        string methodName)
    {
        MethodInfo method =
            typeof(NowOrNeverCommitmentResolver).GetMethod(
                methodName,
                BindingFlags.Instance |
                BindingFlags.Public |
                BindingFlags.NonPublic);

        Assert.That(method, Is.Not.Null);
        Assert.That(method.IsAssembly, Is.True);
        Assert.That(method.IsPublic, Is.False);
    }
}
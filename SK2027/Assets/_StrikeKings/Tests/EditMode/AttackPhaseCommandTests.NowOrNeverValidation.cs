using System;
using System.Reflection;
using NUnit.Framework;
using StrikeKings.Core;

public partial class AttackPhaseCommandTests
{
    private void RecordTestAttackCommitment(
        AttackCommitmentKind kind)
    {
        Assert.That(controller.Match.TryBeginResolution(), Is.True);

        try
        {
            controller.Match.RecordAttackCommitment(
                playerOne.PlayerId,
                kind);
        }
        finally
        {
            Assert.That(controller.Match.TryEndResolution(), Is.True);
        }
    }

    private CardInstance RegisterEligibleNowOrNever(
        int energyCount = 2)
    {
        for (int i = 0; i < energyCount; i++)
        {
            RegisterCard(playerOne, CardZone.Energy);
        }

        return RegisterCard(
            playerOne,
            CardZone.Hand,
            nowOrNeverDefinition);
    }

    [Test]
    public void AttackCommitmentKind_DefaultCommitment_IsOrdinarySequence()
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

        Assert.That(
            controller.Match.CurrentAttackCommitmentKind,
            Is.EqualTo(AttackCommitmentKind.OrdinarySequence));

        Assert.That(controller.Match.HasCommittedOrdinaryAttackThisTurn, Is.True);
        Assert.That(controller.Match.HasCommittedNowOrNeverThisTurn, Is.False);
    }

    [TestCase(AttackCommitmentKind.OrdinarySequence)]
    [TestCase(AttackCommitmentKind.NowOrNever)]
    public void AttackCommitmentKind_RecordsCorrectKind(
        AttackCommitmentKind kind)
    {
        EnterAttack(playerOne);

        RecordTestAttackCommitment(kind);

        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.True);

        Assert.That(
            controller.Match.CurrentAttackCommitmentKind,
            Is.EqualTo(kind));

        Assert.That(
            controller.Match.LastAttackCommitmentKind,
            Is.EqualTo(kind));

        Assert.That(
            controller.Match.HasCommittedOrdinaryAttackThisTurn,
            Is.EqualTo(kind == AttackCommitmentKind.OrdinarySequence));

        Assert.That(
            controller.Match.HasCommittedNowOrNeverThisTurn,
            Is.EqualTo(kind == AttackCommitmentKind.NowOrNever));
    }

    [TestCase(
        AttackCommitmentKind.OrdinarySequence,
        AttackCommitmentKind.OrdinarySequence)]
    [TestCase(
        AttackCommitmentKind.OrdinarySequence,
        AttackCommitmentKind.NowOrNever)]
    [TestCase(
        AttackCommitmentKind.NowOrNever,
        AttackCommitmentKind.OrdinarySequence)]
    [TestCase(
        AttackCommitmentKind.NowOrNever,
        AttackCommitmentKind.NowOrNever)]
    public void AttackCommitmentKind_SecondCommitment_IsRejected(
        AttackCommitmentKind first,
        AttackCommitmentKind second)
    {
        EnterAttack(playerOne);

        RecordTestAttackCommitment(first);

        Assert.Throws<InvalidOperationException>(
            () => RecordTestAttackCommitment(second));

        Assert.That(
            controller.Match.CurrentAttackCommitmentKind,
            Is.EqualTo(first));
    }

    [TestCase(AttackCommitmentKind.None)]
    [TestCase((AttackCommitmentKind)999)]
    public void AttackCommitmentKind_InvalidKind_IsRejected(
        AttackCommitmentKind kind)
    {
        EnterAttack(playerOne);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => RecordTestAttackCommitment(kind));

        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);

        Assert.That(
            controller.Match.CurrentAttackCommitmentKind,
            Is.EqualTo(AttackCommitmentKind.None));
    }

    [Test]
    public void AttackCommitmentKind_NewTurn_ClearsCurrentCommitment()
    {
        EnterAttack(playerOne);

        RecordTestAttackCommitment(AttackCommitmentKind.NowOrNever);

        Assert.That(
            controller.Match.TryAdvancePhase(MatchPhase.Cleanup),
            Is.True);

        Assert.That(
            controller.Match.TryAdvancePhase(MatchPhase.End),
            Is.True);

        Assert.That(
            controller.Match.TryBeginNextTurn(
                playerTwo.PlayerId,
                2,
                1),
            Is.True);

        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);

        Assert.That(
            controller.Match.CurrentAttackCommitmentKind,
            Is.EqualTo(AttackCommitmentKind.None));

        Assert.That(
            controller.Match.LastAttackCommitmentKind,
            Is.EqualTo(AttackCommitmentKind.NowOrNever));
    }

    [TestCase(2)]
    [TestCase(3)]
    public void NowOrNeverValidation_EligibleCard_DoesNotMutate(
        int energyCount)
    {
        EnterAttack(playerOne);

        var card = RegisterEligibleNowOrNever(energyCount);

        var result = controller.NowOrNeverValidation.ValidateDeclaration(
            playerOne.PlayerId,
            card.InstanceId);

        Assert.That(result.IsValid, Is.True);
        Assert.That(result.Card, Is.SameAs(card));
        Assert.That(result.AvailableEnergy, Is.EqualTo(energyCount));

        Assert.That(
            controller.CanDeclareNowOrNever(
                playerOne.PlayerId,
                card.InstanceId),
            Is.True);

        Assert.That(playerOne.Energy.AvailableEnergy, Is.EqualTo(energyCount));
        Assert.That(zones.GetZone(card.InstanceId), Is.EqualTo(CardZone.Hand));
        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);
        Assert.That(controller.IsResolving, Is.False);
    }

    [TestCase(0)]
    [TestCase(1)]
    public void NowOrNeverValidation_InsufficientEnergy_IsRejected(
        int energyCount)
    {
        EnterAttack(playerOne);

        var card = RegisterEligibleNowOrNever(energyCount);

        var result = controller.NowOrNeverValidation.ValidateDeclaration(
            playerOne.PlayerId,
            card.InstanceId);

        Assert.That(
            result.Outcome,
            Is.EqualTo(NowOrNeverValidationOutcome.InsufficientEnergy));

        Assert.That(result.AvailableEnergy, Is.EqualTo(energyCount));
        Assert.That(playerOne.Energy.AvailableEnergy, Is.EqualTo(energyCount));
        Assert.That(zones.GetZone(card.InstanceId), Is.EqualTo(CardZone.Hand));
    }

    [Test]
    public void NowOrNeverValidation_UnknownPlayer_IsRejected()
    {
        EnterAttack(playerOne);

        var card = RegisterEligibleNowOrNever();

        var result = controller.NowOrNeverValidation.ValidateDeclaration(
            999,
            card.InstanceId);

        Assert.That(
            result.Outcome,
            Is.EqualTo(NowOrNeverValidationOutcome.UnknownPlayer));
    }

    [Test]
    public void NowOrNeverValidation_WrongActivePlayer_IsRejected()
    {
        EnterAttack(playerOne);

        var card = RegisterCard(
            playerTwo,
            CardZone.Hand,
            nowOrNeverDefinition);

        var result = controller.NowOrNeverValidation.ValidateDeclaration(
            playerTwo.PlayerId,
            card.InstanceId);

        Assert.That(
            result.Outcome,
            Is.EqualTo(NowOrNeverValidationOutcome.PlayerNotActiveTurn));
    }

    [Test]
    public void NowOrNeverValidation_UnknownCard_IsRejected()
    {
        EnterAttack(playerOne);

        var result = controller.NowOrNeverValidation.ValidateDeclaration(
            playerOne.PlayerId,
            int.MaxValue);

        Assert.That(
            result.Outcome,
            Is.EqualTo(NowOrNeverValidationOutcome.UnknownCard));
    }

    [Test]
    public void NowOrNeverValidation_WrongCardOwner_IsRejected()
    {
        EnterAttack(playerOne);

        var card = RegisterCard(
            playerTwo,
            CardZone.Hand,
            nowOrNeverDefinition);

        var result = controller.NowOrNeverValidation.ValidateDeclaration(
            playerOne.PlayerId,
            card.InstanceId);

        Assert.That(
            result.Outcome,
            Is.EqualTo(NowOrNeverValidationOutcome.WrongCardOwner));
    }

    [Test]
    public void NowOrNeverValidation_OrdinaryAttackCard_IsRejected()
    {
        EnterAttack(playerOne);

        var card = RegisterCard(
            playerOne,
            CardZone.Hand,
            attackDefinition);

        var result = controller.NowOrNeverValidation.ValidateDeclaration(
            playerOne.PlayerId,
            card.InstanceId);

        Assert.That(
            result.Outcome,
            Is.EqualTo(NowOrNeverValidationOutcome.InvalidCardType));
    }

    [TestCase(CardZone.DrawPile)]
    [TestCase(CardZone.DiscardPile)]
    public void NowOrNeverValidation_CardOutsideHand_IsRejected(
        CardZone zone)
    {
        EnterAttack(playerOne);

        var card = RegisterCard(
            playerOne,
            zone,
            nowOrNeverDefinition);

        var result = controller.NowOrNeverValidation.ValidateDeclaration(
            playerOne.PlayerId,
            card.InstanceId);

        Assert.That(
            result.Outcome,
            Is.EqualTo(NowOrNeverValidationOutcome.CardNotInHand));
    }

    [Test]
    public void NowOrNeverValidation_UnstartedMatch_IsRejected()
    {
        var result = controller.NowOrNeverValidation.ValidateDeclaration(
            playerOne.PlayerId,
            1);

        Assert.That(
            result.Outcome,
            Is.EqualTo(NowOrNeverValidationOutcome.MatchInactive));
    }

    [Test]
    public void NowOrNeverValidation_BeforeAttackPhase_IsRejected()
    {
        Activate(playerOne);

        var card = RegisterEligibleNowOrNever();

        var result = controller.NowOrNeverValidation.ValidateDeclaration(
            playerOne.PlayerId,
            card.InstanceId);

        Assert.That(
            result.Outcome,
            Is.EqualTo(NowOrNeverValidationOutcome.IncorrectPhase));
    }

    [Test]
    public void NowOrNeverValidation_ResolutionLock_IsRejected()
    {
        EnterAttack(playerOne);

        var card = RegisterEligibleNowOrNever();

        Assert.That(controller.Match.TryBeginResolution(), Is.True);

        try
        {
            var result = controller.NowOrNeverValidation.ValidateDeclaration(
                playerOne.PlayerId,
                card.InstanceId);

            Assert.That(
                result.Outcome,
                Is.EqualTo(NowOrNeverValidationOutcome.ResolutionInProgress));

            Assert.That(
                controller.CanDeclareNowOrNever(
                    playerOne.PlayerId,
                    card.InstanceId),
                Is.False);
        }
        finally
        {
            controller.Match.TryEndResolution();
        }
    }

    [Test]
    public void NowOrNeverValidation_UnresolvedCards_IsRejected()
    {
        EnterAttack(playerOne);

        var card = RegisterEligibleNowOrNever();

        RegisterCard(
            playerTwo,
            CardZone.Resolving,
            attackDefinition);

        var result = controller.NowOrNeverValidation.ValidateDeclaration(
            playerOne.PlayerId,
            card.InstanceId);

        Assert.That(
            result.Outcome,
            Is.EqualTo(NowOrNeverValidationOutcome.UnresolvedCards));
    }

    [TestCase(AttackCommitmentKind.OrdinarySequence)]
    [TestCase(AttackCommitmentKind.NowOrNever)]
    public void NowOrNeverValidation_ExistingCommitment_IsRejected(
        AttackCommitmentKind kind)
    {
        EnterAttack(playerOne);

        var card = RegisterEligibleNowOrNever();

        RecordTestAttackCommitment(kind);

        var result = controller.NowOrNeverValidation.ValidateDeclaration(
            playerOne.PlayerId,
            card.InstanceId);

        Assert.That(
            result.Outcome,
            Is.EqualTo(NowOrNeverValidationOutcome.AttackAlreadyCommitted));

        Assert.That(
            controller.CanDeclareNowOrNever(
                playerOne.PlayerId,
                card.InstanceId),
            Is.False);
    }

    [Test]
    public void NowOrNeverValidation_UninitializedTurn_IsRejected()
    {
        Activate(playerOne);

        Assert.That(
            controller.Match.TryAdvancePhase(MatchPhase.EnergyPlacement),
            Is.True);

        Assert.That(
            controller.Match.TryAdvancePhase(MatchPhase.Attack),
            Is.True);

        var card = RegisterEligibleNowOrNever();

        var result = controller.NowOrNeverValidation.ValidateDeclaration(
            playerOne.PlayerId,
            card.InstanceId);

        Assert.That(
            result.Outcome,
            Is.EqualTo(NowOrNeverValidationOutcome.TurnUninitialized));
    }

    [Test]
    public void NowOrNeverValidation_UnresolvedTurnDraw_IsRejected()
    {
        Activate(playerOne);

        Assert.That(
            controller.TurnManager.TryInitializeCurrentTurn(),
            Is.True);

        Assert.That(
            controller.Match.TryAdvancePhase(MatchPhase.EnergyPlacement),
            Is.True);

        Assert.That(
            controller.Match.TryAdvancePhase(MatchPhase.Attack),
            Is.True);

        var card = RegisterEligibleNowOrNever();

        var result = controller.NowOrNeverValidation.ValidateDeclaration(
            playerOne.PlayerId,
            card.InstanceId);

        Assert.That(
            result.Outcome,
            Is.EqualTo(NowOrNeverValidationOutcome.TurnDrawNotResolved));
    }

    [Test]
    public void NowOrNeverValidation_DefeatedParticipant_IsRejected()
    {
        EnterAttack(playerOne);

        var card = RegisterEligibleNowOrNever();

        playerTwo.ResourceResolver.TryApplyDamage(10000);

        var result = controller.NowOrNeverValidation.ValidateDeclaration(
            playerOne.PlayerId,
            card.InstanceId);

        Assert.That(
            result.Outcome,
            Is.EqualTo(NowOrNeverValidationOutcome.ParticipantUnavailable));
    }

    [Test]
    public void OrdinaryDeclaration_NowOrNeverCommitment_IsRejected()
    {
        EnterAttack(playerOne);

        RegisterCard(playerOne, CardZone.Energy);

        var selection = CreateDeclarationSelection(playerOne);

        RecordTestAttackCommitment(AttackCommitmentKind.NowOrNever);

        var result = controller.DeclareAttackSequence(
            playerOne.PlayerId,
            playerTwo.PlayerId,
            selection);

        Assert.That(result.Success, Is.False);

        Assert.That(
            result.Validation.Value.Outcome,
            Is.EqualTo(AttackValidationOutcome.AttackAlreadyCommitted));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void NowOrNeverOutcome_OwnCommitmentKind_IsAccepted(
     bool matchingDice)
    {
        try
        {
            var commitment =
                CreateNowOrNeverExecutionCommitment(
                    playerOne);

            int selectedSeed = -1;

            for (int seed = 1; seed <= 1024; seed++)
            {
                var candidate =
                    new DiceService(
                        new RandomService(seed));

                if (candidate.RollTwoD6()
                        .HasMatchingDice == matchingDice)
                {
                    selectedSeed = seed;
                    break;
                }
            }

            Assert.Greater(selectedSeed, 0);

            var resolver =
                new NowOrNeverExecutionResolver(
                    controller.NowOrNeverCommitments,
                    new DiceService(
                        new RandomService(selectedSeed)));

            Assert.IsTrue(
                resolver.TryExecute(commitment).Success);

            var finalized =
                controller.NowOrNeverFinalizations
                    .TryFinalize(commitment);

            Assert.IsTrue(finalized.Success);

            Assert.IsTrue(
                controller.Match
                    .HasCommittedNowOrNeverThisTurn);

            var result =
                controller.ResolveNowOrNeverOutcome(
                    finalized.Finalization.VictoryEvidence);

            Assert.IsTrue(result.Success);

            Assert.AreEqual(
                matchingDice,
                result.IsMatchCompleted);

            if (matchingDice)
            {
                Assert.AreSame(
                    playerOne,
                    controller.Winner);

                Assert.AreEqual(
                    VictoryReason.NowOrNever,
                    controller.VictoryReason);
            }
            else
            {
                Assert.AreEqual(
                    MatchPhase.Cleanup,
                    controller.CurrentPhase);

                Assert.IsTrue(
                    result.FailedAttemptCompleted);
            }
        }
        finally
        {
            CleanNowOrNeverExecutionFixture();
        }
    }
    [Test]
    public void CanDeclareNowOrNever_PendingVictory_IsRejected()
    {
        Activate(playerOne);

        RegisterCard(
            playerTwo,
            CardZone.Resolving,
            attackDefinition);

        RegisterCard(
            playerOne,
            CardZone.DiscardPile);

        playerOne.Durability.ApplyDamage(50);

        controller.ResolveBeginDraw(playerOne.PlayerId);

        Assert.That(controller.HasPendingVictory, Is.True);

        Assert.That(
            controller.CanDeclareNowOrNever(
                playerOne.PlayerId,
                1),
            Is.False);
    }

    [Test]
    public void NowOrNeverValidator_ValidationMethod_IsInternal()
    {
        MethodInfo method = typeof(NowOrNeverValidator).GetMethod(
            "ValidateDeclaration",
            BindingFlags.Instance |
            BindingFlags.Public |
            BindingFlags.NonPublic);

        Assert.That(method, Is.Not.Null);
        Assert.That(method.IsAssembly, Is.True);
        Assert.That(method.IsPublic, Is.False);
    }

    [Test]
    public void MatchController_CanDeclareNowOrNever_IsInternal()
    {
        MethodInfo method = typeof(MatchController).GetMethod(
            "CanDeclareNowOrNever",
            BindingFlags.Instance |
            BindingFlags.Public |
            BindingFlags.NonPublic);

        Assert.That(method, Is.Not.Null);
        Assert.That(method.IsAssembly, Is.True);
        Assert.That(method.IsPublic, Is.False);
    }
}
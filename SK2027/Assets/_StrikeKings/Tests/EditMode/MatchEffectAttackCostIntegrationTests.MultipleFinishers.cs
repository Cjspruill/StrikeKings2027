using System;
using NUnit.Framework;
using UnityEditor;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    [TestCase(FinisherType.Staggered, FinisherType.Rocked)]
    [TestCase(FinisherType.Drained, FinisherType.Drained)]
    [TestCase(FinisherType.Staggered, FinisherType.Dazed)]
    [TestCase(FinisherType.Staggered, FinisherType.Winded)]
    [TestCase(FinisherType.Dazed, FinisherType.Stunned)]
    [TestCase(FinisherType.Winded, FinisherType.Confused)]
    [TestCase(FinisherType.Dazed, FinisherType.Dazed)]
    [TestCase(FinisherType.Winded, FinisherType.Winded)]
    [TestCase(FinisherType.Dazed, FinisherType.Winded)]
    [TestCase(FinisherType.Winded, FinisherType.Dazed)]
    public void BurnOut_MultipleFinishers_ResolveIndependently(
        FinisherType firstFinisher,
        FinisherType secondFinisher)
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        BeginTurn(controller);

        PlayerState defender =
            GetFinisherDefender(controller);

        PrepareEnergy(
            controller,
            defender,
            5);

        // An independent Special must survive
        // Finisher activation and replacement.
        var special = new EffectInstance(
            30001,
            defender.PlayerId,
            defender.PlayerId,
            catalog.GetSpecial(SpecialType.Calculate),
            controller.TurnNumber,
            controller.RoundNumber);

        Assert.That(
            defender.Effects.TryApplyEffect(special),
            Is.Not.EqualTo(
                EffectSlotChangeOutcome.Rejected));

        int originalHand =
            defender.HandCount;

        int originalEnergy =
            defender.Energy.AvailableEnergy;

        int originalDiscard =
            defender.DiscardCount;

        var session = StartMultipleFinisherChain(
            controller,
            catalog,
            firstFinisher,
            secondFinisher);

        var firstAttack = ResolveMultipleFinisherAttempt(
            controller,
            session,
            catalog,
            1);

        int handAfterFirst =
            defender.HandCount;

        int energyAfterFirst =
            defender.Energy.AvailableEnergy;

        EffectInstance activeAfterFirst =
            defender.Effects.ActiveFinisher;

        bool specialRetainedAfterFirst =
            ReferenceEquals(
                defender.Effects.ActiveSpecial,
                special);

        bool firstRecordedBeforeThird =
            session.TryGetFinisherEffectResolution(
                1, out var firstResolution);

        var secondAttack = ResolveMultipleFinisherAttempt(
            controller,
            session,
            catalog,
            2);

        Assert.That(
            firstAttack.FinisherQualification.Outcome,
            Is.EqualTo(
                FinisherQualificationOutcome.BurnOutQualified));

        Assert.That(
            secondAttack.FinisherQualification.Outcome,
            Is.EqualTo(
                FinisherQualificationOutcome.BurnOutQualified));

        Assert.That(firstRecordedBeforeThird, Is.True);
        Assert.That(firstResolution.Success, Is.True);

        Assert.That(
            session.TryGetFinisherEffectResolution(
                2, out var secondResolution),
            Is.True);

        Assert.That(secondResolution.Success, Is.True);

        Assert.That(
            firstResolution.HasCommittedActivation,
            Is.True);

        Assert.That(
            secondResolution.HasCommittedActivation,
            Is.True);

        var firstEffect =
            firstResolution.EffectResolution.Value;

        var secondEffect =
            secondResolution.EffectResolution.Value;

        // Every qualified activation receives
        // its own identity, even for repeated effects.
        Assert.That(
            firstEffect.ActivationId.HasValue,
            Is.True);

        Assert.That(
            secondEffect.ActivationId.HasValue,
            Is.True);

        Assert.That(
            firstEffect.ActivationId,
            Is.Not.EqualTo(secondEffect.ActivationId));

        int expectedHandAfterFirst =
            ExpectedFinisherResource(
                originalHand,
                firstFinisher,
                FinisherType.Dazed);

        int expectedEnergyAfterFirst =
            ExpectedFinisherResource(
                originalEnergy,
                firstFinisher,
                FinisherType.Winded);

        Assert.That(
            handAfterFirst,
            Is.EqualTo(expectedHandAfterFirst));

        Assert.That(
            energyAfterFirst,
            Is.EqualTo(expectedEnergyAfterFirst));

        int expectedFinalHand =
            ExpectedFinisherResource(
                expectedHandAfterFirst,
                secondFinisher,
                FinisherType.Dazed);

        int expectedFinalEnergy =
            ExpectedFinisherResource(
                expectedEnergyAfterFirst,
                secondFinisher,
                FinisherType.Winded);

        Assert.That(
            defender.HandCount,
            Is.EqualTo(expectedFinalHand));

        Assert.That(
            defender.Energy.AvailableEnergy,
            Is.EqualTo(expectedFinalEnergy));

        int expectedDiscard =
            originalDiscard +
            (originalHand - expectedFinalHand) +
            (originalEnergy - expectedFinalEnergy);

        Assert.That(
            defender.DiscardCount,
            Is.EqualTo(expectedDiscard));

        if (IsImmediateChainFinisher(firstFinisher))
        {
            Assert.That(activeAfterFirst, Is.Null);
        }
        else
        {
            Assert.That(activeAfterFirst, Is.Not.Null);

            Assert.That(
                activeAfterFirst.Finisher,
                Is.EqualTo(firstFinisher));

            // The second successful activation must
            // retire the original persistent instance.
            Assert.That(
                activeAfterFirst.IsExpired,
                Is.True);
        }

        if (IsImmediateChainFinisher(secondFinisher))
        {
            Assert.That(
                defender.Effects.ActiveFinisher,
                Is.Null);
        }
        else
        {
            Assert.That(
                defender.Effects.ActiveFinisher,
                Is.Not.Null);

            Assert.That(
                defender.Effects.ActiveFinisher.Finisher,
                Is.EqualTo(secondFinisher));

            Assert.That(
                defender.Effects.ActiveFinisher,
                Is.SameAs(secondEffect.Instance));
        }

        if (!IsImmediateChainFinisher(firstFinisher) &&
            !IsImmediateChainFinisher(secondFinisher))
        {
            EffectSlotChangeOutcome expectedSlotOutcome =
                firstFinisher == secondFinisher
                    ? EffectSlotChangeOutcome.Refreshed
                    : EffectSlotChangeOutcome.Replaced;

            Assert.That(
                secondEffect.SlotOutcome,
                Is.EqualTo(expectedSlotOutcome));
        }

        Assert.That(
            specialRetainedAfterFirst,
            Is.True);

        Assert.That(
            defender.Effects.ActiveSpecial,
            Is.SameAs(special));

        Assert.That(
            special.IsExpired,
            Is.False);

        Assert.That(
            session.SequenceResult.QualifiedFinisherCount,
            Is.EqualTo(2));

        Assert.That(
            session.SequenceResult.FinalizedAttackCount,
            Is.EqualTo(3));

        Assert.That(controller.IsResolving, Is.False);
    }

    [TestCase(SpecialType.Evade, 1, 0, FinisherType.None)]
    [TestCase(SpecialType.Evade, 2, 1, FinisherType.Staggered)]
    [TestCase(SpecialType.Block, 1, 2, FinisherType.Rocked)]
    [TestCase(SpecialType.Block, 2, 2, FinisherType.Rocked)]
    [TestCase(SpecialType.PerfectBlock, 1, 2, FinisherType.Rocked)]
    [TestCase(SpecialType.PerfectBlock, 2, 2, FinisherType.Rocked)]
    public void BurnOut_DefensiveContact_ControlsFinisherQualification(
        SpecialType defense,
        int defendedAttempt,
        int expectedQualifications,
        FinisherType expectedActiveFinisher)
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        BeginTurn(controller);

        PlayerState defender =
            GetFinisherDefender(controller);

        var session = StartMultipleFinisherChain(
            controller,
            catalog,
            FinisherType.Staggered,
            FinisherType.Rocked);

        var firstAttack = ResolveMultipleFinisherAttempt(
            controller,
            session,
            catalog,
            1,
            defendedAttempt == 1
                ? defense
                : SpecialType.None);

        var secondAttack = ResolveMultipleFinisherAttempt(
            controller,
            session,
            catalog,
            2,
            defendedAttempt == 2
                ? defense
                : SpecialType.None);

        AttackResult defendedAttack =
            defendedAttempt == 1
                ? firstAttack
                : secondAttack;

        if (defense == SpecialType.Evade)
        {
            Assert.That(
                defendedAttack.IsMiss,
                Is.True);

            Assert.That(
                defendedAttack.IsFinisherQualified,
                Is.False);
        }
        else
        {
            Assert.That(
                defendedAttack.IsBlocked,
                Is.True);

            Assert.That(
                defendedAttack.IsFinisherQualified,
                Is.True);
        }

        Assert.That(
            session.HasClaimedFinisherActivation(1),
            Is.EqualTo(firstAttack.IsFinisherQualified));

        Assert.That(
            session.HasClaimedFinisherActivation(2),
            Is.EqualTo(secondAttack.IsFinisherQualified));

        Assert.That(
            session.SequenceResult.QualifiedFinisherCount,
            Is.EqualTo(expectedQualifications));

        Assert.That(
            session.SequenceResult.FinalizedAttackCount,
            Is.EqualTo(3));

        if (expectedActiveFinisher == FinisherType.None)
        {
            Assert.That(
                defender.Effects.ActiveFinisher,
                Is.Null);
        }
        else
        {
            Assert.That(
                defender.Effects.ActiveFinisher,
                Is.Not.Null);

            Assert.That(
                defender.Effects.ActiveFinisher.Finisher,
                Is.EqualTo(expectedActiveFinisher));
        }

        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void InterruptedMultipleFinisherChain_PreservesResolvedEffect()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        BeginTurn(controller);

        PlayerState defender =
            GetFinisherDefender(controller);

        var session = StartMultipleFinisherChain(
            controller,
            catalog,
            FinisherType.Staggered,
            FinisherType.Rocked);

        ResolveMultipleFinisherAttempt(
            controller,
            session,
            catalog,
            1);

        EffectInstance appliedFinisher =
            defender.Effects.ActiveFinisher;

        int unresolvedCardId =
            session.Chain.Sequence.Selections[2]
                .CardInstanceId;

        var interrupted =
            controller.InterruptAttackSequence(
                session,
                2);

        Assert.That(interrupted.Success, Is.True);

        Assert.That(
            session.SequenceResult.IsInterrupted,
            Is.True);

        Assert.That(
            session.SequenceResult.TerminationReason,
            Is.EqualTo(
                AttackSequenceTerminationReason
                    .ExplicitInterruption));

        Assert.That(
            session.SequenceResult.FinalizedAttackCount,
            Is.EqualTo(2));

        Assert.That(
            session.SequenceResult.QualifiedFinisherCount,
            Is.EqualTo(1));

        Assert.That(
            session.SequenceResult.UnresolvedDiscardCount,
            Is.EqualTo(1));

        Assert.That(
            controller.ZoneManager.GetZone(
                unresolvedCardId),
            Is.EqualTo(CardZone.DiscardPile));

        Assert.That(
            session.HasClaimedFinisherActivation(1),
            Is.True);

        Assert.That(
            session.HasClaimedFinisherActivation(2),
            Is.False);

        Assert.That(
            defender.Effects.ActiveFinisher,
            Is.SameAs(appliedFinisher));

        Assert.That(
            appliedFinisher.Finisher,
            Is.EqualTo(FinisherType.Staggered));

        Assert.That(
            appliedFinisher.IsExpired,
            Is.False);

        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void MultipleFinishers_StaleFinalizationCannotRepeatWinded()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        BeginTurn(controller);

        PlayerState defender =
            GetFinisherDefender(controller);

        PrepareEnergy(
            controller,
            defender,
            5);

        var session = StartMultipleFinisherChain(
            controller,
            catalog,
            FinisherType.Winded,
            FinisherType.Winded);

        var firstAttack = ResolveMultipleFinisherAttempt(
            controller,
            session,
            catalog,
            1);

        int energyAfterFirst =
            defender.Energy.AvailableEnergy;

        bool firstRecorded =
            session.TryGetFinisherEffectResolution(
                1, out var firstResolution);

        var execution = BeginAttempt(
            controller,
            session,
            2);

        var currentAttack = ResolveDamageAttack(
            controller,
            session,
            execution);

        // Attempt to finalize the previously
        // resolved Finisher instead of the current one.
        var stale = controller.FinalizeAttackAttempt(
            session,
            firstAttack);

        int energyAfterStale =
            defender.Energy.AvailableEnergy;

        bool currentClaimedPrematurely =
            session.HasClaimedFinisherActivation(2);

        bool currentAttackPreserved =
            ReferenceEquals(
                session.CurrentAttackResult,
                currentAttack);

        FinalizeDamageAttack(
            controller,
            session,
            currentAttack);

        Assert.That(firstRecorded, Is.True);

        Assert.That(
            energyAfterFirst,
            Is.EqualTo(3));

        Assert.That(stale.Success, Is.False);

        Assert.That(
            energyAfterStale,
            Is.EqualTo(3));

        Assert.That(
            currentClaimedPrematurely,
            Is.False);

        Assert.That(
            currentAttackPreserved,
            Is.True);

        Assert.That(
            defender.Energy.AvailableEnergy,
            Is.EqualTo(1));

        Assert.That(
            session.TryGetFinisherEffectResolution(
                1, out var preserved),
            Is.True);

        Assert.That(
            preserved.EffectResolution.Value.ActivationId,
            Is.EqualTo(
                firstResolution.EffectResolution
                    .Value.ActivationId));

        Assert.That(
            session.TryGetFinisherEffectResolution(
                2, out var secondResolution),
            Is.True);

        Assert.That(secondResolution.Success, Is.True);

        Assert.That(
            secondResolution.EffectResolution
                .Value.ActivationId,
            Is.Not.EqualTo(
                firstResolution.EffectResolution
                    .Value.ActivationId));

        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void DefeatingFinalFinisher_ExpiresPreviousEffectWithoutActivation()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        BeginTurn(controller);

        PlayerState defender =
            GetFinisherDefender(controller);

        var session = StartMultipleFinisherChain(
            controller,
            catalog,
            FinisherType.Staggered,
            FinisherType.Rocked,
            finalDamage: 1000);

        var firstAttack = ResolveMultipleFinisherAttempt(
            controller,
            session,
            catalog,
            1);

        EffectInstance initialFinisher =
            defender.Effects.ActiveFinisher;

        var finalAttack = ResolveMultipleFinisherAttempt(
            controller,
            session,
            catalog,
            2);

        Assert.That(
            firstAttack.IsFinisherQualified,
            Is.True);

        Assert.That(
            finalAttack.IsFinisherQualified,
            Is.True);

        Assert.That(
            finalAttack.DefenderDefeated,
            Is.True);

        Assert.That(
            session.HasClaimedFinisherActivation(1),
            Is.True);

        Assert.That(
            session.HasClaimedFinisherActivation(2),
            Is.False);

        Assert.That(
            session.SequenceResult.QualifiedFinisherCount,
            Is.EqualTo(2));

        Assert.That(
            initialFinisher.IsExpired,
            Is.True);

        Assert.That(
            defender.Effects.ActiveFinisher,
            Is.Null);

        Assert.That(
            controller.Status,
            Is.EqualTo(MatchStatus.Completed));

        Assert.That(controller.IsResolving, Is.False);
    }

    // -------------------------------------------------
    // Helpers
    // -------------------------------------------------

    private AttackChainResolutionSession
        StartMultipleFinisherChain(
            MatchController controller,
            EffectCatalogTestFixture catalog,
            FinisherType firstFinisher,
            FinisherType secondFinisher,
            int finalDamage = 1)
    {
        var original = PrepareDamageSequence(
            controller,
            controller.ActivePlayer,
            1,
            1,
            finalDamage);

        ConfigureChainFinisher(
            controller,
            original.Selections[1].CardInstanceId,
            firstFinisher);

        ConfigureChainFinisher(
            controller,
            original.Selections[2].CardInstanceId,
            secondFinisher);

        var sequence = new AttackSequenceSelection(
            new[]
            {
                original.Selections[0],

                new AttackSelection(
                    original.Selections[1].CardInstanceId,
                    AttackTier.Tier3),

                new AttackSelection(
                    original.Selections[2].CardInstanceId,
                    AttackTier.Tier3)
            });

        EnterAttackPhase(controller);

        ActivateSpecial(
            controller,
            catalog.GetSpecial(
                SpecialType.BurnOut));

        var session = Declare(
            controller,
            sequence);

        var openingExecution =
            BeginAttempt(controller, session, 0);

        FinishAttempt(
            controller,
            session,
            openingExecution);

        return session;
    }

    private AttackResult ResolveMultipleFinisherAttempt(
        MatchController controller,
        AttackChainResolutionSession session,
        EffectCatalogTestFixture catalog,
        int attemptIndex,
        SpecialType defense = SpecialType.None)
    {
        var execution = BeginAttempt(
            controller,
            session,
            attemptIndex);

        if (defense != SpecialType.None)
        {
            ActivateDefense(
                controller,
                session,
                execution,
                catalog,
                defense);
        }

        var attack = ResolveDamageAttack(
            controller,
            session,
            execution);

        FinalizeDamageAttack(
            controller,
            session,
            attack);

        return attack;
    }

    private static void ConfigureChainFinisher(
        MatchController controller,
        int cardInstanceId,
        FinisherType finisher)
    {
        CardInstance card =
            controller.ZoneManager.GetCard(
                cardInstanceId);

        var serialized =
            new SerializedObject(card.Definition);

        serialized.FindProperty("finisherType")
            .intValue = (int)finisher;

        serialized.FindProperty("eligibleTiers")
            .intValue = (int)AttackTier.Tier3;

        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private static bool IsImmediateChainFinisher(
        FinisherType finisher)
    {
        return finisher == FinisherType.Dazed ||
               finisher == FinisherType.Winded;
    }

    private static int ExpectedFinisherResource(
        int available,
        FinisherType activated,
        FinisherType resourceEffect)
    {
        return activated == resourceEffect
            ? Math.Max(0, available - 2)
            : available;
    }
}
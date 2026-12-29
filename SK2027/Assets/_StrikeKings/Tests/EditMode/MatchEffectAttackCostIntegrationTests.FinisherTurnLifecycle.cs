using System.Linq;
using NUnit.Framework;
using UnityEditor;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    [TestCase(SpecialType.None, 4, 8)]
    [TestCase(SpecialType.Evade, 0, 4)]
    [TestCase(SpecialType.Block, 0, 8)]
    public void EarnedStaggered_ConsumedByFirstContact(
        SpecialType defense,
        int expectedFirstDamage,
        int expectedSecondDamage)
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        PlayerState affected =
            EarnPersistentFinisherAndAdvance(
                controller,
                FinisherType.Staggered,
                out EffectInstance staggered);

        var sequence = PrepareDamageSequence(
            controller,
            affected,
            8, 8);

        EnterAttackPhase(controller);

        var session = Declare(
            controller,
            sequence);

        var firstExecution =
            BeginAttempt(controller, session, 0);

        if (defense != SpecialType.None)
        {
            ActivateDefense(
                controller,
                session,
                firstExecution,
                catalog,
                defense);
        }

        var firstAttack = ResolveDamageAttack(
            controller,
            session,
            firstExecution);

        FinalizeDamageAttack(
            controller,
            session,
            firstAttack);

        bool consumedAfterFirst =
       staggered.HasConsumedSingleUse;

        var secondExecution =
            BeginAttempt(controller, session, 1);

        var secondAttack = ResolveDamageAttack(
            controller,
            session,
            secondExecution);

        FinalizeDamageAttack(
            controller,
            session,
            secondAttack);

        Assert.That(
            firstAttack.DurabilityLost,
            Is.EqualTo(expectedFirstDamage));

        Assert.That(
            secondAttack.DurabilityLost,
            Is.EqualTo(expectedSecondDamage));

        Assert.That(
      consumedAfterFirst,
      Is.EqualTo(defense != SpecialType.Evade));

        Assert.That(staggered.IsExpired, Is.True);

        Assert.That(
            affected.Effects.ActiveFinisher,
            Is.Null);

        Assert.That(
            session.SequenceResult.FinalizedAttackCount,
            Is.EqualTo(2));

        Assert.That(controller.IsResolving, Is.False);
    }

    [TestCase(FinisherType.Drained, false, 1)]
    [TestCase(FinisherType.Drained, true, 2)]
    [TestCase(FinisherType.Paralyzed, false, 0)]
    [TestCase(FinisherType.Paralyzed, true, 0)]
    public void EarnedEnergyRestriction_ModifiesNextTurnPlacement(
        FinisherType finisher,
        bool deepBreathActive,
        int expectedPlacements)
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        PlayerState affected =
            EarnPersistentFinisherAndAdvance(
                controller,
                finisher,
                out EffectInstance restriction);

        var energyCards = affected
            .GetCardsInZone(CardZone.DrawPile)
            .Where(card =>
                card.CardType == CardType.Energy)
            .Take(3)
            .ToArray();

        Assert.That(
            energyCards.Length,
            Is.EqualTo(3));

        foreach (CardInstance card in energyCards)
        {
            Assert.That(
                controller.ZoneManager.TryTransferCard(
                    card.InstanceId,
                    CardZone.DrawPile,
                    CardZone.Hand),
                Is.True);
        }

        if (deepBreathActive)
        {
            ActivateSpecial(
                controller,
                catalog.GetSpecial(
                    SpecialType.DeepBreath));
        }

        int successfulPlacements = 0;

        for (int i = 0; i < energyCards.Length; i++)
        {
            var result =
                controller.ResolveEnergyPlacement(
                    affected.PlayerId,
                    energyCards[i].InstanceId);

            bool expectedSuccess =
                i < expectedPlacements;

            Assert.That(
                result.Success,
                Is.EqualTo(expectedSuccess));

            if (result.Success)
                successfulPlacements++;

            Assert.That(
                controller.ZoneManager.GetZone(
                    energyCards[i].InstanceId),
                Is.EqualTo(
                    expectedSuccess
                        ? CardZone.Energy
                        : CardZone.Hand));
        }

        Assert.That(
            successfulPlacements,
            Is.EqualTo(expectedPlacements));

        Assert.That(
            affected.Energy.AvailableEnergy,
            Is.EqualTo(expectedPlacements));

        Assert.That(
            restriction.IsExpired,
            Is.False);

        FinishTurn(controller);

        Assert.That(
            restriction.IsExpired,
            Is.True);

        Assert.That(
            affected.Effects.ActiveFinisher,
            Is.Null);

        // Advance through the opponent's turn.
        BeginTurn(controller);

        FinishTurn(controller);

        // The affected player's next unrestricted turn.
        BeginTurn(controller);

        Assert.That(
            controller.ActivePlayer,
            Is.SameAs(affected));

        Assert.That(
            affected.Energy.PlacementAllowance,
            Is.EqualTo(2));

        Assert.That(
            affected.Effects.ActiveFinisher,
            Is.Null);
    }

    [TestCase(0, 0)]
    [TestCase(1, 2)]
    [TestCase(5, 5)]
    public void EarnedRocked_ModifiesNextAttackAccuracy(
        int baseAccuracy,
        int expectedAccuracy)
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        PlayerState affected =
            EarnPersistentFinisherAndAdvance(
                controller,
                FinisherType.Rocked,
                out EffectInstance rocked);

        var sequence = PrepareAccuracySequence(
            controller,
            affected,
            baseAccuracy);

        EnterAttackPhase(controller);

        var session = Declare(
            controller,
            sequence);

        var execution = BeginAttempt(
            controller,
            session,
            0);

        int actualThreshold =
            execution.Accuracy.Threshold
                .EffectiveThreshold;

        bool wasRolled =
            execution.Accuracy.WasRolled;

        FinishAttempt(
            controller,
            session,
            execution);

        Assert.That(
            actualThreshold,
            Is.EqualTo(expectedAccuracy));

        Assert.That(
            wasRolled,
            Is.EqualTo(expectedAccuracy > 0));

        Assert.That(
            rocked.IsExpired,
            Is.True);

        Assert.That(
            affected.Effects.ActiveFinisher,
            Is.Null);

        Assert.That(
            controller.CurrentPhase,
            Is.EqualTo(MatchPhase.Cleanup));

        Assert.That(controller.IsResolving, Is.False);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void EarnedStunned_SuppressesLinksOnNextAttackPhase(
        bool burnOutActive)
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        PlayerState affected =
            EarnPersistentFinisherAndAdvance(
                controller,
                FinisherType.Stunned,
                out EffectInstance stunned);

        PlayerState defender =
            GetFinisherDefender(controller);

        var sequence = PrepareFinisherSequence(
            controller,
            affected,
            FinisherType.Staggered);

        EnterAttackPhase(controller);

        if (burnOutActive)
        {
            ActivateSpecial(
                controller,
                catalog.GetSpecial(
                    SpecialType.BurnOut));
        }

        var session = Declare(
            controller,
            sequence);

        var first = BeginAttempt(
            controller,
            session,
            0);

        FinishAttempt(
            controller,
            session,
            first);

        var second = BeginAttempt(
            controller,
            session,
            1);

        bool secondLinked =
            second.Link.IsLinked;

        int secondLinkModifier =
            second.Accuracy.Threshold.LinkModifier;

        FinishAttempt(
            controller,
            session,
            second);

        var third = BeginAttempt(
            controller,
            session,
            2);

        bool thirdLinked =
            third.Link.IsLinked;

        int thirdLinkModifier =
            third.Accuracy.Threshold.LinkModifier;

        var finalAttack = ResolveDamageAttack(
            controller,
            session,
            third);

        FinalizeDamageAttack(
            controller,
            session,
            finalAttack);

        Assert.That(secondLinked, Is.False);
        Assert.That(thirdLinked, Is.False);

        Assert.That(
            secondLinkModifier,
            Is.Zero);

        Assert.That(
            thirdLinkModifier,
            Is.Zero);

        Assert.That(
            finalAttack.IsContact,
            Is.True);

        Assert.That(
            finalAttack.IsFinisherQualified,
            Is.False);

        Assert.That(
            session.HasClaimedFinisherActivation(2),
            Is.False);

        Assert.That(
            defender.Effects.ActiveFinisher,
            Is.Null);

        Assert.That(
            session.SequenceResult.FinalizedAttackCount,
            Is.EqualTo(3));

        Assert.That(stunned.IsExpired, Is.True);

        Assert.That(
            affected.Effects.ActiveFinisher,
            Is.Null);

        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void EarnedConfused_BlocksSpecialButPermitsNowOrNever()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        PlayerState affected =
            EarnPersistentFinisherAndAdvance(
                controller,
                FinisherType.Confused,
                out EffectInstance confused);

        PrepareEnergy(
            controller,
            affected,
            3);

        CardInstance nowOrNever =
            PrepareTargetingNowOrNever(
                controller,
                affected);

        CardInstance special = affected
            .GetCardsInZone(CardZone.DrawPile)
            .First(card =>
                card.CardType == CardType.Special);

        var serialized =
            new SerializedObject(special.Definition);

        serialized.FindProperty("specialType")
            .intValue = (int)SpecialType.Flow;

        serialized.FindProperty("triggers")
            .intValue = (int)SpecialTrigger.OwnTurn;

        serialized.FindProperty("energyCost")
            .intValue = 0;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        Assert.That(
            controller.ZoneManager.TryTransferCard(
                special.InstanceId,
                CardZone.DrawPile,
                CardZone.Hand),
            Is.True);

        EnterAttackPhase(controller);

        var commitment =
            controller.SpecialCards
                .TryCommitOpenPhaseSpecial(
                    affected.PlayerId,
                    special.InstanceId,
                    controller.TurnNumber,
                    controller.RoundNumber,
                    SpecialActivationTiming.OwnTurnOpenPhase);

        Assert.That(commitment.Success, Is.False);

        Assert.That(
            commitment.Validation.Outcome,
            Is.EqualTo(
                SpecialActivationValidationOutcome
                    .SpecialsPrevented));

        Assert.That(
            controller.ZoneManager.GetZone(
                special.InstanceId),
            Is.EqualTo(CardZone.Hand));

        Assert.That(
            affected.Effects.ActiveSpecial,
            Is.Null);

        Assert.That(
            affected.Energy.AvailableEnergy,
            Is.EqualTo(3));

        Assert.That(
            controller.CanDeclareNowOrNever(
                affected.PlayerId,
                nowOrNever.InstanceId),
            Is.True);

        Assert.That(confused.IsExpired, Is.False);

        Assert.That(
            controller.CompleteAttackPhase(
                affected.PlayerId).Success,
            Is.True);

        FinishCleanupAndAdvance(controller);

        Assert.That(confused.IsExpired, Is.True);

        Assert.That(
            affected.Effects.ActiveFinisher,
            Is.Null);

        Assert.That(controller.IsResolving, Is.False);
    }

    // -------------------------------------------------
    // Earn a Finisher through actual attack resolution.
    // -------------------------------------------------

    private PlayerState EarnPersistentFinisherAndAdvance(
        MatchController controller,
        FinisherType finisher,
        out EffectInstance instance)
    {
        BeginTurn(controller);

        PlayerState attacker =
            controller.ActivePlayer;

        PlayerState defender =
            GetFinisherDefender(controller);

        var sequence = PrepareFinisherSequence(
            controller,
            attacker,
            finisher);

        EnterAttackPhase(controller);

        var execution = BeginFinalFinisherAttempt(
            controller,
            sequence,
            out var session);

        var attack = ResolveDamageAttack(
            controller,
            session,
            execution);

        Assert.That(
            attack.IsFinisherQualified,
            Is.True);

        FinalizeDamageAttack(
            controller,
            session,
            attack);

        instance =
            defender.Effects.ActiveFinisher;

        Assert.That(instance, Is.Not.Null);

        Assert.That(
            instance.Finisher,
            Is.EqualTo(finisher));

        Assert.That(instance.IsExpired, Is.False);

        Assert.That(
            session.HasClaimedFinisherActivation(2),
            Is.True);

        FinishCleanupAndAdvance(controller);

        Assert.That(
            controller.ActivePlayer,
            Is.SameAs(defender));

        Assert.That(instance.IsExpired, Is.False);

        BeginTurn(controller);

        Assert.That(
            defender.Effects.ActiveFinisher,
            Is.SameAs(instance));

        Assert.That(instance.IsExpired, Is.False);

        return defender;
    }
}
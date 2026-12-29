using System.Linq;
using NUnit.Framework;
using UnityEditor;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    private static AttackSequenceSelection
        PrepareAccuracySequence(
            MatchController controller,
            PlayerState player,
            params int[] thresholds)
    {
        var tiers = new[]
        {
            AttackTier.Tier1,
            AttackTier.Tier2,
            AttackTier.Tier3
        };

        var sequence = PrepareSequence(
            controller,
            player,
            0,
            tiers.Take(thresholds.Length).ToArray());

        for (int i = 0; i < thresholds.Length; i++)
        {
            CardInstance card =
                controller.ZoneManager.GetCard(
                    sequence.Selections[i].CardInstanceId);

            var serialized =
                new SerializedObject(card.Definition);

            serialized.FindProperty("accuracy")
                .intValue = thresholds[i];

            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        return sequence;
    }

    private static PlayerState PrepareRockedTurn(
        MatchController controller,
        EffectData definition)
    {
        PlayerState source =
            BeginTurn(controller);

        PlayerState target =
            controller.Match.GetOpponent(
                source.PlayerId);

        var instance = new EffectInstance(
            10000,
            source.PlayerId,
            target.PlayerId,
            definition,
            controller.TurnNumber,
            controller.RoundNumber);

        Assert.That(
            target.Effects.TryApplyEffect(instance),
            Is.Not.EqualTo(
                EffectSlotChangeOutcome.Rejected));

        FinishTurn(controller);

        Assert.AreSame(
            target,
            BeginTurn(controller));

        return target;
    }

    private static void FinishCleanupAndAdvance(
        MatchController controller)
    {
        int playerId =
            controller.ActivePlayer.PlayerId;

        Assert.AreEqual(
            MatchPhase.Cleanup,
            controller.CurrentPhase);

        Assert.IsTrue(
            controller.ResolveCleanupExchange(
                playerId,
                null).Success);

        int required =
            controller.GetRequiredCleanupDiscardCount(
                playerId).Value;

        int[] selection =
            controller.GetEligibleMandatoryCleanupCards(
                    playerId)
                .Take(required)
                .Select(card => card.InstanceId)
                .ToArray();

        Assert.IsTrue(
            controller.ResolveMandatoryCleanup(
                playerId,
                selection).Success);

        Assert.IsTrue(
            controller.CompleteEndPhase(
                playerId).Success);
    }

    [TestCase(0, false)]
    [TestCase(1, true)]
    [TestCase(5, true)]
    public void Calculate_ConsumesOnlyActualRoll(
        int threshold,
        bool expectedConsumption)
    {
        using var catalog =
            new EffectCatalogTestFixture();

        MatchController controller = StartMatch();

        PlayerState player =
            BeginTurn(controller);

        var sequence =
            PrepareAccuracySequence(
                controller,
                player,
                threshold);

        EnterAttackPhase(controller);

        ActivateSpecial(
            controller,
            catalog.GetSpecial(
                SpecialType.Calculate));

        EffectInstance effect =
            player.Effects.ActiveSpecial;

        var session =
            Declare(controller, sequence);

        var execution =
            BeginAttempt(
                controller,
                session,
                0);

        bool consumed =
            effect.HasConsumedSingleUse;

        var accuracy = execution.Accuracy;

        FinishAttempt(
            controller,
            session,
            execution);

        Assert.AreEqual(
            expectedConsumption,
            accuracy.WasRolled);

        Assert.AreEqual(
            expectedConsumption,
            consumed);

        Assert.AreEqual(
            expectedConsumption ? 1 : 0,
            accuracy.AppliedRollModifier);
    }

    [Test]
    public void Calculate_PreservedAcrossConsecutiveAutoHits()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        MatchController controller = StartMatch();

        PlayerState player =
            BeginTurn(controller);

        var sequence =
            PrepareAccuracySequence(
                controller,
                player,
                0,
                1,
                2);

        EnterAttackPhase(controller);

        ActivateSpecial(
            controller,
            catalog.GetSpecial(
                SpecialType.Calculate));

        EffectInstance effect =
            player.Effects.ActiveSpecial;

        var session =
            Declare(controller, sequence);

        var first =
            BeginAttempt(
                controller,
                session,
                0);

        bool firstConsumed =
            effect.HasConsumedSingleUse;

        FinishAttempt(
            controller,
            session,
            first);

        var second =
            BeginAttempt(
                controller,
                session,
                1);

        bool secondConsumed =
            effect.HasConsumedSingleUse;

        FinishAttempt(
            controller,
            session,
            second);

        var third =
            BeginAttempt(
                controller,
                session,
                2);

        bool thirdConsumed =
            effect.HasConsumedSingleUse;

        FinishAttempt(
            controller,
            session,
            third);

        Assert.IsTrue(first.Accuracy.WasBypassed);
        Assert.IsFalse(firstConsumed);

        Assert.IsTrue(second.Accuracy.WasBypassed);
        Assert.IsFalse(secondConsumed);

        Assert.IsTrue(third.Accuracy.WasRolled);
        Assert.IsTrue(thirdConsumed);

        Assert.AreEqual(
            1,
            third.Accuracy.AppliedRollModifier);
    }

    [Test]
    public void Calculate_CannotApplyToSecondRoll()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        MatchController controller = StartMatch();

        PlayerState player =
            BeginTurn(controller);

        var sequence =
            PrepareAccuracySequence(
                controller,
                player,
                1,
                2);

        EnterAttackPhase(controller);

        ActivateSpecial(
            controller,
            catalog.GetSpecial(
                SpecialType.Calculate));

        var session =
            Declare(controller, sequence);

        var first =
            BeginAttempt(
                controller,
                session,
                0);

        FinishAttempt(
            controller,
            session,
            first);

        var second =
            BeginAttempt(
                controller,
                session,
                1);

        FinishAttempt(
            controller,
            session,
            second);

        Assert.IsTrue(first.Accuracy.WasRolled);
        Assert.IsTrue(second.Accuracy.WasRolled);

        Assert.AreEqual(
            1,
            first.Accuracy.AppliedRollModifier);

        Assert.AreEqual(
            0,
            second.Accuracy.AppliedRollModifier);
    }

    [Test]
    public void Calculate_IsConsumedOnMiss()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        int seed =
            Enumerable.Range(1, 1000)
                .First(value =>
                    new RandomService(value)
                        .NextGameplay(1, 7) == 1);

        MatchController controller =
            StartMatch(seed: seed);

        PlayerState player =
            BeginTurn(controller);

        var sequence =
            PrepareAccuracySequence(
                controller,
                player,
                5);

        EnterAttackPhase(controller);

        ActivateSpecial(
            controller,
            catalog.GetSpecial(
                SpecialType.Calculate));

        EffectInstance effect =
            player.Effects.ActiveSpecial;

        var session =
            Declare(controller, sequence);

        var execution =
            BeginAttempt(
                controller,
                session,
                0);

        bool consumed =
            effect.HasConsumedSingleUse;

        FinishAttempt(
            controller,
            session,
            execution);

        Assert.AreEqual(
            1,
            execution.Accuracy.RawRoll);

        Assert.IsFalse(
            execution.Accuracy.IsSuccessful);

        Assert.IsTrue(consumed);
    }

    [TestCase(0, 0, false)]
    [TestCase(2, 3, true)]
    [TestCase(5, 5, true)]
    public void Rocked_ModifiesThresholdWithinLimits(
        int baseThreshold,
        int expectedThreshold,
        bool expectedRoll)
    {
        using var catalog =
            new EffectCatalogTestFixture();

        MatchController controller = StartMatch();

        PlayerState player =
            PrepareRockedTurn(
                controller,
                catalog.GetFinisher(
                    FinisherType.Rocked));

        var sequence =
            PrepareAccuracySequence(
                controller,
                player,
                baseThreshold);

        EnterAttackPhase(controller);

        var session =
            Declare(controller, sequence);

        var execution =
            BeginAttempt(
                controller,
                session,
                0);

        FinishAttempt(
            controller,
            session,
            execution);

        Assert.AreEqual(
            1,
            execution.Accuracy.Threshold
                .ThresholdModifier);

        Assert.AreEqual(
            expectedThreshold,
            execution.Accuracy.Threshold
                .EffectiveThreshold);

        Assert.AreEqual(
            expectedRoll,
            execution.Accuracy.WasRolled);
    }

    [Test]
    public void Rocked_AndCalculate_Coexist()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        MatchController controller = StartMatch();

        PlayerState player =
            PrepareRockedTurn(
                controller,
                catalog.GetFinisher(
                    FinisherType.Rocked));

        var sequence =
            PrepareAccuracySequence(
                controller,
                player,
                2);

        EnterAttackPhase(controller);

        ActivateSpecial(
            controller,
            catalog.GetSpecial(
                SpecialType.Calculate));

        var session =
            Declare(controller, sequence);

        var execution =
            BeginAttempt(
                controller,
                session,
                0);

        FinishAttempt(
            controller,
            session,
            execution);

        Assert.AreEqual(
            3,
            execution.Accuracy.Threshold
                .EffectiveThreshold);

        Assert.AreEqual(
            1,
            execution.Accuracy.AppliedRollModifier);
    }

    [Test]
    public void Calculate_CombinesWithGigatrossKickBonus()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        MatchController controller =
            StartMatch("Gigatross", "Bones");

        PlayerState player =
            BeginTurn(controller);

        if (!ReferenceEquals(
            player,
            controller.PlayerOne))
        {
            FinishTurn(controller);
            player = BeginTurn(controller);
        }

        var sequence =
            PrepareAccuracySequence(
                controller,
                player,
                3);

        CardInstance card =
            controller.ZoneManager.GetCard(
                sequence.Selections[0].CardInstanceId);

        var serialized =
            new SerializedObject(card.Definition);

        serialized.FindProperty("classification")
            .intValue = (int)AttackClassification.Kick;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        EnterAttackPhase(controller);

        ActivateSpecial(
            controller,
            catalog.GetSpecial(
                SpecialType.Calculate));

        EffectInstance effect =
            player.Effects.ActiveSpecial;

        var session =
            Declare(controller, sequence);

        var execution =
            BeginAttempt(
                controller,
                session,
                0);

        bool consumed =
            effect.HasConsumedSingleUse;

        FinishAttempt(
            controller,
            session,
            execution);

        Assert.AreEqual(
            2,
            execution.Accuracy.AppliedRollModifier);

        Assert.IsTrue(consumed);
    }

    [Test]
    public void SideStep_DefensiveUsePreservesFutureRollBonus()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        MatchController controller = StartMatch();

        PlayerState attacker =
            BeginTurn(controller);

        PlayerState defender =
            controller.Match.GetOpponent(
                attacker.PlayerId);

        var initialSequence =
            PrepareAccuracySequence(
                controller,
                attacker,
                0);

        EnterAttackPhase(controller);

        var initialSession =
            Declare(
                controller,
                initialSequence);

        var incoming =
            BeginAttempt(
                controller,
                initialSession,
                0);

        var defense =
            controller.Effects.TryResolveDefenseEffect(
                defender.PlayerId,
                catalog.GetSpecial(
                    SpecialType.SideStep),
                initialSession,
                incoming);

        Assert.AreEqual(
            EffectResolutionOutcome.Resolved,
            defense.Outcome);

        EffectInstance sideStep =
            defender.Effects.ActiveSpecial;

        var contact =
            controller.ResolveAttackContact(
                initialSession,
                incoming);

        Assert.IsTrue(contact.Success);

        AttackResult incomingAttack =
            contact.OperationResult.Value.Attack;

        Assert.IsTrue(
    sideStep.HasConsumedDefenseUse);

        Assert.IsFalse(
            sideStep.HasConsumedSingleUse);

        Assert.IsTrue(
            controller.FinalizeAttackAttempt(
                initialSession,
                incomingAttack).Success);

        FinishCleanupAndAdvance(controller);

        Assert.AreSame(
            defender,
            BeginTurn(controller));

        var returnSequence =
            PrepareAccuracySequence(
                controller,
                defender,
                1);

        EnterAttackPhase(controller);

        var returnSession =
            Declare(
                controller,
                returnSequence);

        var outgoing =
            BeginAttempt(
                controller,
                returnSession,
                0);

        bool consumed =
            sideStep.HasConsumedSingleUse;

        FinishAttempt(
            controller,
            returnSession,
            outgoing);

        Assert.AreEqual(
            1,
            outgoing.Accuracy.AppliedRollModifier);

        Assert.IsTrue(consumed);
    }
}
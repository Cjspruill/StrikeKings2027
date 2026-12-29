using System.Linq;
using NUnit.Framework;
using UnityEditor;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    private static AttackSequenceSelection
        PrepareDamageSequence(
            MatchController controller,
            PlayerState player,
            params int[] damages)
    {
        var sequence =
            PrepareAccuracySequence(
                controller,
                player,
                new int[damages.Length]);

        for (int i = 0; i < damages.Length; i++)
        {
            CardInstance card =
                controller.ZoneManager.GetCard(
                    sequence.Selections[i].CardInstanceId);

            var serialized =
                new SerializedObject(card.Definition);

            serialized.FindProperty("damage")
                .intValue = damages[i];

            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        return sequence;
    }

    private static EffectInstance ActivateDamageBonus(
        MatchController controller,
        EffectCatalogTestFixture catalog,
        SpecialType special)
    {
        PlayerState player =
            controller.ActivePlayer;

        if (special == SpecialType.AdrenalineRush)
        {
            Assert.IsTrue(
                player.ResourceResolver
                    .TryApplyDamage(12).Success);

            int before =
                player.Durability.CurrentDurability;

            var resolution =
                controller.Effects.TryResolveResourceEffect(
                    player.PlayerId,
                    player.PlayerId,
                    catalog.GetSpecial(
                        SpecialType.AdrenalineRush),
                    controller.TurnNumber,
                    controller.RoundNumber);

            Assert.AreEqual(
                EffectResolutionOutcome.Resolved,
                resolution.Outcome);

            Assert.AreEqual(
                before + 10,
                player.Durability.CurrentDurability);
        }
        else
        {
            ActivateSpecial(
                controller,
                catalog.GetSpecial(
                    SpecialType.FightOrFlight,
                    FightOrFlightChoice.Fight));
        }

        Assert.IsNotNull(
            player.Effects.ActiveSpecial);

        return player.Effects.ActiveSpecial;
    }

    private static PlayerState PrepareStaggeredTurn(
        MatchController controller,
        EffectCatalogTestFixture catalog,
        bool targetPlayerOne = false)
    {
        PlayerState source =
            BeginTurn(controller);

        if (targetPlayerOne &&
            ReferenceEquals(
                source,
                controller.PlayerOne))
        {
            FinishTurn(controller);

            source = BeginTurn(controller);
        }

        PlayerState target =
            controller.Match.GetOpponent(
                source.PlayerId);

        var instance = new EffectInstance(
            10000,
            source.PlayerId,
            target.PlayerId,
            catalog.GetFinisher(
                FinisherType.Staggered),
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

    private static AttackResult ResolveDamageAttack(
        MatchController controller,
        AttackChainResolutionSession session,
        AttackAttemptExecution execution,
        AttackDefenseReaction reaction =
            AttackDefenseReaction.None)
    {
        var result =
            controller.ResolveAttackContact(
                session,
                execution,
                reaction);

        Assert.IsTrue(result.Success);

        Assert.IsTrue(
            result.OperationResult.HasValue);

        AttackResult attack =
            result.OperationResult.Value.Attack;

        Assert.IsNotNull(attack);

        return attack;
    }

    private static void FinalizeDamageAttack(
        MatchController controller,
        AttackChainResolutionSession session,
        AttackResult attack)
    {
        Assert.IsTrue(
            controller.FinalizeAttackAttempt(
                session,
                attack).Success);
    }

    [TestCase(
        SpecialType.FightOrFlight,
        AttackDefenseReaction.None,
        12)]
    [TestCase(
        SpecialType.FightOrFlight,
        AttackDefenseReaction.Evade,
        0)]
    [TestCase(
        SpecialType.FightOrFlight,
        AttackDefenseReaction.PerfectBlock,
        2)]
    [TestCase(
        SpecialType.AdrenalineRush,
        AttackDefenseReaction.None,
        12)]
    [TestCase(
        SpecialType.AdrenalineRush,
        AttackDefenseReaction.Evade,
        0)]
    [TestCase(
        SpecialType.AdrenalineRush,
        AttackDefenseReaction.PerfectBlock,
        2)]
    public void DamageBonus_ConsumesOnResolvedAttack(
        SpecialType special,
        AttackDefenseReaction reaction,
        int expectedDamage)
    {
        using var catalog =
            new EffectCatalogTestFixture();

        MatchController controller = StartMatch();

        PlayerState player =
            BeginTurn(controller);

        var sequence =
            PrepareDamageSequence(
                controller,
                player,
                7);

        EnterAttackPhase(controller);

        EffectInstance bonus =
            ActivateDamageBonus(
                controller,
                catalog,
                special);

        var session =
            Declare(controller, sequence);

        var execution =
            BeginAttempt(
                controller,
                session,
                0);

        AttackResult attack =
            ResolveDamageAttack(
                controller,
                session,
                execution,
                reaction);

        bool consumed =
            bonus.HasConsumedSingleUse;

        FinalizeDamageAttack(
            controller,
            session,
            attack);

        Assert.AreEqual(
            5,
            attack.Damage.Evaluation.Magnitude
                .FlatDamageModifier);

        Assert.AreEqual(
            expectedDamage,
            attack.CalculatedDamage);

        Assert.IsTrue(consumed);
    }

    [TestCase(SpecialType.FightOrFlight)]
    [TestCase(SpecialType.AdrenalineRush)]
    public void DamageBonus_CannotApplyTwice(
        SpecialType special)
    {
        using var catalog =
            new EffectCatalogTestFixture();

        MatchController controller = StartMatch();

        PlayerState player =
            BeginTurn(controller);

        var sequence =
            PrepareDamageSequence(
                controller,
                player,
                4,
                4);

        EnterAttackPhase(controller);

        ActivateDamageBonus(
            controller,
            catalog,
            special);

        var session =
            Declare(controller, sequence);

        var firstExecution =
            BeginAttempt(
                controller,
                session,
                0);

        AttackResult first =
            ResolveDamageAttack(
                controller,
                session,
                firstExecution);

        FinalizeDamageAttack(
            controller,
            session,
            first);

        var secondExecution =
            BeginAttempt(
                controller,
                session,
                1);

        AttackResult second =
            ResolveDamageAttack(
                controller,
                session,
                secondExecution);

        FinalizeDamageAttack(
            controller,
            session,
            second);

        Assert.AreEqual(
            9,
            first.CalculatedDamage);

        Assert.AreEqual(
            4,
            second.CalculatedDamage);
    }

    [TestCase(
        AttackDefenseReaction.None,
        3,
        true)]
    [TestCase(
        AttackDefenseReaction.Block,
        0,
        true)]
    [TestCase(
        AttackDefenseReaction.PerfectBlock,
        0,
        true)]
    [TestCase(
        AttackDefenseReaction.Evade,
        0,
        false)]
    [TestCase(
        AttackDefenseReaction.SideStep,
        0,
        false)]
    public void Staggered_ConsumesOnlyOnContact(
        AttackDefenseReaction reaction,
        int expectedDamage,
        bool expectedConsumption)
    {
        using var catalog =
            new EffectCatalogTestFixture();

        MatchController controller = StartMatch();

        PlayerState player =
            PrepareStaggeredTurn(
                controller,
                catalog);

        var sequence =
            PrepareDamageSequence(
                controller,
                player,
                7);

        EnterAttackPhase(controller);

        EffectInstance stagger =
            player.Effects.ActiveFinisher;

        var session =
            Declare(controller, sequence);

        var execution =
            BeginAttempt(
                controller,
                session,
                0);

        AttackResult attack =
            ResolveDamageAttack(
                controller,
                session,
                execution,
                reaction);

        bool consumed =
            stagger.HasConsumedSingleUse;

        FinalizeDamageAttack(
            controller,
            session,
            attack);

        Assert.IsTrue(
            attack.Damage.Evaluation.Magnitude
                .IsHalved);

        Assert.AreEqual(
            expectedDamage,
            attack.CalculatedDamage);

        Assert.AreEqual(
            expectedConsumption,
            consumed);
    }

    [Test]
    public void Miss_ConsumesFightButPreservesStaggered()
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
            PrepareStaggeredTurn(
                controller,
                catalog);

        var sequence =
            PrepareDamageSequence(
                controller,
                player,
                7,
                7);

        CardInstance firstCard =
            controller.ZoneManager.GetCard(
                sequence.Selections[0].CardInstanceId);

        var serialized =
            new SerializedObject(firstCard.Definition);

        serialized.FindProperty("accuracy")
            .intValue = 5;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        EnterAttackPhase(controller);

        EffectInstance fight =
            ActivateDamageBonus(
                controller,
                catalog,
                SpecialType.FightOrFlight);

        EffectInstance stagger =
            player.Effects.ActiveFinisher;

        var session =
            Declare(controller, sequence);

        var firstExecution =
            BeginAttempt(
                controller,
                session,
                0);

        AttackResult first =
            ResolveDamageAttack(
                controller,
                session,
                firstExecution);

        bool fightConsumed =
            fight.HasConsumedSingleUse;

        bool staggerConsumedOnMiss =
            stagger.HasConsumedSingleUse;

        FinalizeDamageAttack(
            controller,
            session,
            first);

        var secondExecution =
            BeginAttempt(
                controller,
                session,
                1);

        AttackResult second =
            ResolveDamageAttack(
                controller,
                session,
                secondExecution);

        bool staggerConsumedOnContact =
            stagger.HasConsumedSingleUse;

        FinalizeDamageAttack(
            controller,
            session,
            second);

        Assert.IsTrue(first.IsMiss);

        Assert.IsTrue(fightConsumed);

        Assert.IsFalse(staggerConsumedOnMiss);

        Assert.IsTrue(second.IsContact);

        Assert.AreEqual(
            3,
            second.CalculatedDamage);

        Assert.IsTrue(staggerConsumedOnContact);
    }

    [Test]
    public void Titan_Fight_Staggered_Block_UsesApprovedOrder()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        MatchController controller =
            StartMatch("Titan", "Bones");

        PlayerState player =
            PrepareStaggeredTurn(
                controller,
                catalog,
                targetPlayerOne: true);

        PrepareEnergy(
            controller,
            player,
            1);

        var sequence =
            PrepareDamageSequence(
                controller,
                player,
                7);

        EnterAttackPhase(controller);

        EffectInstance fight =
            ActivateDamageBonus(
                controller,
                catalog,
                SpecialType.FightOrFlight);

        EffectInstance stagger =
            player.Effects.ActiveFinisher;

        var session =
            Declare(controller, sequence);

        var execution =
            BeginAttempt(
                controller,
                session,
                0);

        AttackResult attack =
            ResolveDamageAttack(
                controller,
                session,
                execution,
                AttackDefenseReaction.Block);

        bool fightConsumed =
            fight.HasConsumedSingleUse;

        bool staggerConsumed =
            stagger.HasConsumedSingleUse;

        FinalizeDamageAttack(
            controller,
            session,
            attack);

        var evaluation =
            attack.Damage.Evaluation;

        Assert.AreEqual(
            10,
            evaluation.Magnitude.FlatDamageModifier);

        Assert.AreEqual(
            17,
            evaluation.Magnitude
                .DamageAfterFlatModifiers);

        Assert.AreEqual(
            8,
            evaluation.Magnitude.DamageAfterMultiplier);

        Assert.AreEqual(
            5,
            evaluation.DefensiveReduction);

        Assert.AreEqual(
            3,
            evaluation.FinalDamage);

        Assert.IsTrue(fightConsumed);
        Assert.IsTrue(staggerConsumed);
    }

    [Test]
    public void DefeatingContact_ConsumesDamageBonus()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        MatchController controller = StartMatch();

        PlayerState player =
            BeginTurn(controller);

        var sequence =
            PrepareDamageSequence(
                controller,
                player,
                1000);

        EnterAttackPhase(controller);

        EffectInstance bonus =
            ActivateDamageBonus(
                controller,
                catalog,
                SpecialType.FightOrFlight);

        var session =
            Declare(controller, sequence);

        var execution =
            BeginAttempt(
                controller,
                session,
                0);

        AttackResult attack =
            ResolveDamageAttack(
                controller,
                session,
                execution);

        bool consumed =
            bonus.HasConsumedSingleUse;

        FinalizeDamageAttack(
            controller,
            session,
            attack);

        Assert.IsTrue(attack.DefenderDefeated);
        Assert.IsTrue(consumed);
    }

    [Test]
    public void InvalidContactResolution_DoesNotConsumeBonus()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        MatchController controller = StartMatch();

        PlayerState player =
            BeginTurn(controller);

        var sequence =
            PrepareDamageSequence(
                controller,
                player,
                7);

        EnterAttackPhase(controller);

        EffectInstance bonus =
            ActivateDamageBonus(
                controller,
                catalog,
                SpecialType.FightOrFlight);

        var session =
            Declare(controller, sequence);

        var execution =
            BeginAttempt(
                controller,
                session,
                0);

        var invalid =
            controller.ResolveAttackContact(
                session,
                execution,
                (AttackDefenseReaction)999);

        bool consumedAfterInvalid =
            bonus.HasConsumedSingleUse;

        AttackResult attack =
            ResolveDamageAttack(
                controller,
                session,
                execution);

        bool consumedAfterValid =
            bonus.HasConsumedSingleUse;

        FinalizeDamageAttack(
            controller,
            session,
            attack);

        Assert.IsFalse(invalid.Success);

        Assert.IsFalse(consumedAfterInvalid);

        Assert.IsTrue(consumedAfterValid);

        Assert.AreEqual(
            12,
            attack.CalculatedDamage);
    }

    [Test]
    public void ReplacedDamageBonus_IsNotAppliedAtContact()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        MatchController controller = StartMatch();

        PlayerState player =
            BeginTurn(controller);

        var sequence =
            PrepareDamageSequence(
                controller,
                player,
                7);

        EnterAttackPhase(controller);

        ActivateDamageBonus(
            controller,
            catalog,
            SpecialType.FightOrFlight);

        var session =
            Declare(controller, sequence);

        var execution =
            BeginAttempt(
                controller,
                session,
                0);

        ActivateSpecial(
            controller,
            catalog.GetSpecial(
                SpecialType.BurnOut));

        AttackResult attack =
            ResolveDamageAttack(
                controller,
                session,
                execution);

        FinalizeDamageAttack(
            controller,
            session,
            attack);

        Assert.AreEqual(
            0,
            attack.Damage.Evaluation.Magnitude
                .FlatDamageModifier);

        Assert.AreEqual(
            7,
            attack.CalculatedDamage);
    }
}
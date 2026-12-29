using System.Linq;
using NUnit.Framework;
using UnityEditor;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    private static EffectInstance ActivateDefense(
        MatchController controller,
        AttackChainResolutionSession session,
        AttackAttemptExecution execution,
        EffectCatalogTestFixture catalog,
        SpecialType special)
    {
        int defenderId =
            execution.Context.DefenderId;

        var resolution =
            controller.Effects.TryResolveDefenseEffect(
                defenderId,
                catalog.GetSpecial(special),
                session,
                execution);

        Assert.AreEqual(
            EffectResolutionOutcome.Resolved,
            resolution.Outcome);

        return controller.Match
            .GetPlayer(defenderId)
            .Effects.ActiveSpecial;
    }

    private static EffectInstance ArmBiteDown(
        MatchController controller,
        PlayerState defender,
        EffectCatalogTestFixture catalog)
    {
        var resolution =
            controller.Effects.TryResolvePersistentEffect(
                defender.PlayerId,
                defender.PlayerId,
                catalog.GetSpecial(
                    SpecialType.BiteDown),
                controller.TurnNumber,
                controller.RoundNumber);

        Assert.AreEqual(
            EffectResolutionOutcome.Resolved,
            resolution.Outcome);

        EffectInstance effect =
            defender.Effects.ActiveSpecial;

        Assert.IsNotNull(effect);

        Assert.IsFalse(effect.HasProtectedChain);

        return effect;
    }

    [TestCase(
        SpecialType.Evade,
        AttackDefenseReaction.Evade,
        0,
        false)]
    [TestCase(
        SpecialType.Block,
        AttackDefenseReaction.Block,
        7,
        true)]
    [TestCase(
        SpecialType.PerfectBlock,
        AttackDefenseReaction.PerfectBlock,
        2,
        true)]
    [TestCase(
        SpecialType.SideStep,
        AttackDefenseReaction.SideStep,
        0,
        false)]
    public void ActiveDefense_IsAutomaticallyApplied(
        SpecialType special,
        AttackDefenseReaction expectedReaction,
        int expectedDamage,
        bool expectedContact)
    {
        using var catalog =
            new EffectCatalogTestFixture();

        MatchController controller = StartMatch();

        PlayerState attacker =
            BeginTurn(controller);

        var sequence =
            PrepareDamageSequence(
                controller,
                attacker,
                12);

        EnterAttackPhase(controller);

        var session =
            Declare(controller, sequence);

        var execution =
            BeginAttempt(
                controller,
                session,
                0);

        EffectInstance defense =
            ActivateDefense(
                controller,
                session,
                execution,
                catalog,
                special);

        AttackResult attack =
            ResolveDamageAttack(
                controller,
                session,
                execution);

        bool consumed =
            defense.HasConsumedDefenseUse;

        bool singleUseConsumed =
            defense.HasConsumedSingleUse;

        FinalizeDamageAttack(
            controller,
            session,
            attack);

        Assert.AreEqual(
            expectedReaction,
            attack.Contact.DefenseReaction);

        Assert.AreEqual(
            expectedDamage,
            attack.CalculatedDamage);

        Assert.AreEqual(
            expectedContact,
            attack.IsContact);

        Assert.IsTrue(consumed);

        Assert.AreEqual(
            special != SpecialType.SideStep,
            singleUseConsumed);
    }

    [TestCase(SpecialType.Evade, 0)]
    [TestCase(SpecialType.Block, 7)]
    [TestCase(SpecialType.PerfectBlock, 2)]
    [TestCase(SpecialType.SideStep, 0)]
    public void ActiveDefense_CannotApplyToNextAttempt(
        SpecialType special,
        int firstDamage)
    {
        using var catalog =
            new EffectCatalogTestFixture();

        MatchController controller = StartMatch();

        PlayerState attacker =
            BeginTurn(controller);

        var sequence =
            PrepareDamageSequence(
                controller,
                attacker,
                12,
                12);

        EnterAttackPhase(controller);

        var session =
            Declare(controller, sequence);

        var firstExecution =
            BeginAttempt(
                controller,
                session,
                0);

        ActivateDefense(
            controller,
            session,
            firstExecution,
            catalog,
            special);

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
            firstDamage,
            first.CalculatedDamage);

        Assert.AreEqual(
            12,
            second.CalculatedDamage);

        Assert.AreEqual(
            AttackDefenseReaction.None,
            second.Contact.DefenseReaction);
    }

    [Test]
    public void ReplacedDefense_DoesNotStackReductions()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        MatchController controller = StartMatch();

        PlayerState attacker =
            BeginTurn(controller);

        var sequence =
            PrepareDamageSequence(
                controller,
                attacker,
                20);

        EnterAttackPhase(controller);

        var session =
            Declare(controller, sequence);

        var execution =
            BeginAttempt(
                controller,
                session,
                0);

        EffectInstance block =
            ActivateDefense(
                controller,
                session,
                execution,
                catalog,
                SpecialType.Block);

        EffectInstance perfectBlock =
            ActivateDefense(
                controller,
                session,
                execution,
                catalog,
                SpecialType.PerfectBlock);

        AttackResult attack =
            ResolveDamageAttack(
                controller,
                session,
                execution);

        bool blockConsumed =
            block.HasConsumedDefenseUse;

        bool perfectBlockConsumed =
            perfectBlock.HasConsumedDefenseUse;

        FinalizeDamageAttack(
            controller,
            session,
            attack);

        Assert.AreEqual(
            AttackDefenseReaction.PerfectBlock,
            attack.Contact.DefenseReaction);

        Assert.AreEqual(
            10,
            attack.CalculatedDamage);

        Assert.IsFalse(blockConsumed);

        Assert.IsTrue(perfectBlockConsumed);
    }

    [Test]
    public void InvalidExecution_DoesNotBindBiteDown()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        MatchController controller = StartMatch();

        PlayerState attacker =
            BeginTurn(controller);

        PlayerState defender =
            controller.Match.GetOpponent(
                attacker.PlayerId);

        var sequence =
            PrepareDamageSequence(
                controller,
                attacker,
                1);

        EnterAttackPhase(controller);

        var session =
            Declare(controller, sequence);

        EffectInstance biteDown =
            ArmBiteDown(
                controller,
                defender,
                catalog);

        var execution =
            BeginAttempt(
                controller,
                session,
                0);

        var invalid =
            controller.ResolveAttackContact(
                session,
                null);

        bool protectedAfterInvalid =
            biteDown.HasProtectedChain;

        AttackResult attack =
            ResolveDamageAttack(
                controller,
                session,
                execution);

        bool protectedAfterValid =
            biteDown.HasProtectedChain;

        FinalizeDamageAttack(
            controller,
            session,
            attack);

        Assert.IsFalse(invalid.Success);

        Assert.IsFalse(protectedAfterInvalid);

        Assert.IsTrue(protectedAfterValid);
    }

    [Test]
    public void BiteDown_PreventsDefeatMultipleTimesInChain()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        MatchController controller = StartMatch();

        PlayerState attacker =
            BeginTurn(controller);

        PlayerState defender =
            controller.Match.GetOpponent(
                attacker.PlayerId);

        var sequence =
            PrepareDamageSequence(
                controller,
                attacker,
                1000,
                1000,
                1000);

        EnterAttackPhase(controller);

        var session =
            Declare(controller, sequence);

        EffectInstance biteDown =
            ArmBiteDown(
                controller,
                defender,
                catalog);

        for (int i = 0; i < 3; i++)
        {
            var execution =
                BeginAttempt(
                    controller,
                    session,
                    i);

            AttackResult attack =
                ResolveDamageAttack(
                    controller,
                    session,
                    execution);

            bool prevented =
                attack.DefeatPrevented;

            int durability =
                defender.Durability.CurrentDurability;

            bool consumed =
                biteDown.HasConsumedSingleUse;

            FinalizeDamageAttack(
                controller,
                session,
                attack);

            Assert.IsTrue(prevented);

            Assert.AreEqual(5, durability);

            Assert.IsFalse(consumed);
        }

        Assert.IsTrue(defender.IsActive);

        Assert.IsFalse(defender.IsDefeated);
    }

    [Test]
    public void BiteDown_NonlethalDamageDoesNotRestoreDurability()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        MatchController controller = StartMatch();

        PlayerState attacker =
            BeginTurn(controller);

        PlayerState defender =
            controller.Match.GetOpponent(
                attacker.PlayerId);

        int before =
            defender.Durability.CurrentDurability;

        var sequence =
            PrepareDamageSequence(
                controller,
                attacker,
                7);

        EnterAttackPhase(controller);

        var session =
            Declare(controller, sequence);

        ArmBiteDown(
            controller,
            defender,
            catalog);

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

        FinalizeDamageAttack(
            controller,
            session,
            attack);

        Assert.IsFalse(attack.DefeatPrevented);

        Assert.AreEqual(
            before - 7,
            defender.Durability.CurrentDurability);
    }

    [Test]
    public void BiteDown_MissedChainCannotProtectIndependentAttack()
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

        PlayerState attacker =
            BeginTurn(controller);

        PlayerState defender =
            controller.Match.GetOpponent(
                attacker.PlayerId);

        var sequence =
            PrepareDamageSequence(
                controller,
                attacker,
                1000,
                1000);

        CardInstance firstCard =
            controller.ZoneManager.GetCard(
                sequence.Selections[0].CardInstanceId);

        var serialized =
            new SerializedObject(firstCard.Definition);

        serialized.FindProperty("accuracy")
            .intValue = 5;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        EnterAttackPhase(controller);

        var session =
            Declare(controller, sequence);

        ArmBiteDown(
            controller,
            defender,
            catalog);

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

        Assert.IsTrue(first.IsMiss);

        Assert.IsFalse(second.IsLinked);

        Assert.IsFalse(second.DefeatPrevented);

        Assert.IsTrue(second.DefenderDefeated);
    }

    [Test]
    public void BiteDown_TierMismatchEndsChainProtection()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        MatchController controller = StartMatch();

        PlayerState attacker =
            BeginTurn(controller);

        PlayerState defender =
            controller.Match.GetOpponent(
                attacker.PlayerId);

        var original =
            PrepareDamageSequence(
                controller,
                attacker,
                1000,
                1000);

        var sequence =
            new AttackSequenceSelection(
                new[]
                {
                    new AttackSelection(
                        original.Selections[0]
                            .CardInstanceId,
                        AttackTier.Tier1),

                    new AttackSelection(
                        original.Selections[1]
                            .CardInstanceId,
                        AttackTier.Tier1)
                });

        EnterAttackPhase(controller);

        var session =
            Declare(controller, sequence);

        ArmBiteDown(
            controller,
            defender,
            catalog);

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

        Assert.IsTrue(first.DefeatPrevented);

        Assert.IsFalse(second.IsLinked);

        Assert.IsFalse(second.DefeatPrevented);

        Assert.IsTrue(second.DefenderDefeated);
    }

    [Test]
    public void ActiveBlock_CannotCombineWithExplicitBiteDown()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        MatchController controller = StartMatch();

        PlayerState attacker =
            BeginTurn(controller);

        var sequence =
            PrepareDamageSequence(
                controller,
                attacker,
                1000);

        EnterAttackPhase(controller);

        var session =
            Declare(controller, sequence);

        var execution =
            BeginAttempt(
                controller,
                session,
                0);

        ActivateDefense(
            controller,
            session,
            execution,
            catalog,
            SpecialType.Block);

        var contact =
            controller.ResolveAttackContact(
                session,
                execution,
                authorizedBiteDown: true);

        Assert.IsTrue(contact.Success);

        AttackResult attack =
            contact.OperationResult.Value.Attack;

        FinalizeDamageAttack(
            controller,
            session,
            attack);

        Assert.IsTrue(attack.IsBlocked);

        Assert.IsFalse(attack.DefeatPrevented);

        Assert.IsTrue(attack.DefenderDefeated);
    }
}
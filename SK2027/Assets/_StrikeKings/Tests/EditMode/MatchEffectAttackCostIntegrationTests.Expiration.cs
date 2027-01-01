using System.Linq;
using NUnit.Framework;
using UnityEditor;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    [TestCase(SpecialType.Evade, true)]
    [TestCase(SpecialType.Block, true)]
    [TestCase(SpecialType.PerfectBlock, true)]
    [TestCase(SpecialType.SideStep, false)]
    public void AttackFinalization_ExpiresCorrectDefenseEffects(
        SpecialType special,
        bool expectedExpiration)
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
                7,
                7);

        EnterAttackPhase(controller);

        var session =
            Declare(controller, sequence);

        var firstExecution =
            BeginAttempt(
                controller,
                session,
                0);

        EffectInstance defense =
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

        bool expiredAfterFirst =
            defense.IsExpired;

        EffectInstance remaining =
            defender.Effects.ActiveSpecial;

        var secondExecution =
            BeginAttempt(
                controller,
                session,
                1);

        FinishAttempt(
            controller,
            session,
            secondExecution);

        Assert.AreEqual(
            expectedExpiration,
            expiredAfterFirst);

        if (expectedExpiration)
        {
            Assert.IsNull(remaining);
        }
        else
        {
            Assert.AreSame(defense, remaining);
        }
    }

    [Test]
    public void BiteDown_ExpiresOnlyWhenProtectedChainEnds()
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
                1000);

        EnterAttackPhase(controller);

        var session =
            Declare(controller, sequence);

        EffectInstance biteDown =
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

        bool expiredAfterFirst =
            biteDown.IsExpired;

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

        Assert.IsTrue(second.DefeatPrevented);

        Assert.IsFalse(expiredAfterFirst);

        Assert.IsTrue(biteDown.IsExpired);

        Assert.IsNull(
            defender.Effects.ActiveSpecial);

        Assert.AreEqual(
            5,
            defender.Durability.CurrentDurability);
    }

    [Test]
    public void Miss_ImmediatelyExpiresProtectedChain()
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

        var session =
            Declare(controller, sequence);

        EffectInstance biteDown =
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

        bool expiredBeforeNextAttempt =
            biteDown.IsExpired;

        EffectInstance remaining =
            defender.Effects.ActiveSpecial;

        var secondExecution =
            BeginAttempt(
                controller,
                session,
                1);

        FinishAttempt(
            controller,
            session,
            secondExecution);

        Assert.IsTrue(first.IsMiss);

        Assert.IsTrue(
            expiredBeforeNextAttempt);

        Assert.IsNull(remaining);
    }

    [Test]
    public void TierMismatch_ExpiresChainDuringPreparation()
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
                7,
                7);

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

        EffectInstance biteDown =
            ArmBiteDown(
                controller,
                defender,
                catalog);

        var firstExecution =
            BeginAttempt(
                controller,
                session,
                0);

        FinishAttempt(
            controller,
            session,
            firstExecution);

        bool expiredAfterFirst =
            biteDown.IsExpired;

        var secondExecution =
            BeginAttempt(
                controller,
                session,
                1);

        bool expiredBeforeContact =
            biteDown.IsExpired;

        EffectInstance remaining =
            defender.Effects.ActiveSpecial;

        FinishAttempt(
            controller,
            session,
            secondExecution);

        Assert.IsFalse(expiredAfterFirst);

        Assert.AreEqual(
            AttackLinkOutcome.TierMismatch,
            secondExecution.Link.Outcome);

        Assert.IsTrue(expiredBeforeContact);

        Assert.IsNull(remaining);
    }

    [Test]
    public void InterruptedSequence_ExpiresProtectedChain()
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
                7,
                7);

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

        FinishAttempt(
            controller,
            session,
            execution);

        Assert.IsFalse(biteDown.IsExpired);

        Assert.IsTrue(
            controller.InterruptAttackSequence(
                session,
                1).Success);

        Assert.IsTrue(biteDown.IsExpired);

        Assert.IsNull(
            defender.Effects.ActiveSpecial);

        Assert.IsFalse(controller.Match.IsResolving);
    }

    [Test]
    public void InsufficientEnergy_ExpiresProtectedChain()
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
                7,
                7);

        CardInstance secondCard =
            controller.ZoneManager.GetCard(
                sequence.Selections[1].CardInstanceId);

        var serialized =
            new SerializedObject(secondCard.Definition);

        serialized.FindProperty("energyCost")
            .intValue = 1;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        PrepareEnergy(controller, attacker, 1);
        EnterAttackPhase(controller);

        var session =
            Declare(controller, sequence);
        Assert.That(attacker.ResourceResolver.TrySpendEnergy(1).Success, Is.True);

        EffectInstance biteDown =
            ArmBiteDown(
                controller,
                defender,
                catalog);

        var firstExecution =
            BeginAttempt(
                controller,
                session,
                0);

        FinishAttempt(
            controller,
            session,
            firstExecution);

        Assert.IsFalse(biteDown.IsExpired);

        var second =
            controller.BeginAttackAttempt(
                session,
                1);

        Assert.IsTrue(
            second.OperationResult.HasValue);

        Assert.IsTrue(
            second.OperationResult.Value
                .SequenceInterrupted);

        Assert.IsTrue(biteDown.IsExpired);

        Assert.IsNull(
            defender.Effects.ActiveSpecial);

        Assert.IsFalse(controller.Match.IsResolving);
    }

    [Test]
    public void DefeatingAttack_ExpiresDefenseBeforeVictory()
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
                1000);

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

        AttackResult attack =
            ResolveDamageAttack(
                controller,
                session,
                execution);

        FinalizeDamageAttack(
            controller,
            session,
            attack);

        Assert.IsTrue(
            attack.DefenderDefeated);

        Assert.IsTrue(block.IsExpired);

        Assert.IsNull(
            defender.Effects.ActiveSpecial);

        Assert.IsTrue(controller.IsTerminal);
    }

    [Test]
    public void AbandonedAttempt_ExpiresUnconsumedDefense()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        MatchController controller =
            StartMatch("Neteru", "Bones");

        PlayerState attacker =
            BeginTurn(controller);

        if (!ReferenceEquals(
            attacker,
            controller.PlayerOne))
        {
            FinishTurn(controller);
            attacker = BeginTurn(controller);
        }

        PlayerState defender =
            controller.Match.GetOpponent(
                attacker.PlayerId);

        PrepareEnergy(
            controller,
            attacker,
            1);

        var sequence =
            PrepareDamageSequence(
                controller,
                attacker,
                7);

        CardInstance card =
            controller.ZoneManager.GetCard(
                sequence.Selections[0].CardInstanceId);

        var serialized =
            new SerializedObject(card.Definition);

        serialized.FindProperty("energyCost")
            .intValue = 1;

        serialized.ApplyModifiedPropertiesWithoutUndo();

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
                SpecialType.Block);

        // Simulate loss of Energy before deferred payment.
        Assert.IsTrue(
            attacker.ResourceResolver
                .TrySpendEnergy(1).Success);

        var contact =
            controller.ResolveAttackContact(
                session,
                execution);

        Assert.IsTrue(
            contact.OperationResult.HasValue);

        Assert.IsTrue(
            contact.OperationResult.Value
                .SequenceInterrupted);

        Assert.IsFalse(
            defense.HasConsumedDefenseUse);

        Assert.IsTrue(defense.IsExpired);

        Assert.IsNull(
            defender.Effects.ActiveSpecial);

        Assert.AreEqual(
            CardZone.DiscardPile,
            controller.ZoneManager.GetZone(
                card.InstanceId));

        Assert.IsFalse(controller.Match.IsResolving);
    }
}

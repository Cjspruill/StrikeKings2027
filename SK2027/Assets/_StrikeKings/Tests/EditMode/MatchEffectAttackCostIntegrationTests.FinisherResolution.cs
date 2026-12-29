using System.Linq;
using NUnit.Framework;
using UnityEditor;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    [TestCase(FinisherType.Staggered)]
    [TestCase(FinisherType.Confused)]
    [TestCase(FinisherType.Dazed)]
    [TestCase(FinisherType.Drained)]
    [TestCase(FinisherType.Paralyzed)]
    [TestCase(FinisherType.Rocked)]
    [TestCase(FinisherType.Winded)]
    [TestCase(FinisherType.Stunned)]
    public void QualifiedFinisher_AutomaticallyResolves(
        FinisherType finisher)
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        BeginTurn(controller);

        PlayerState attacker =
            controller.ActivePlayer;

        PlayerState defender =
            GetFinisherDefender(controller);

        PrepareEnergy(controller, defender, 3);

        var previous = new EffectInstance(
            10000,
            attacker.PlayerId,
            defender.PlayerId,
            catalog.GetFinisher(FinisherType.Drained),
            controller.TurnNumber,
            controller.RoundNumber);

        Assert.That(
            defender.Effects.TryApplyEffect(previous),
            Is.Not.EqualTo(
                EffectSlotChangeOutcome.Rejected));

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

        int handBefore = defender.HandCount;
        int energyBefore = defender.Energy.AvailableEnergy;
        int discardBefore = defender.DiscardCount;

        Assert.That(
            attack.IsFinisherQualified,
            Is.True);

        Assert.That(
            session.HasClaimedFinisherActivation(2),
            Is.False);

        var finalized = controller.FinalizeAttackAttempt(
            session,
            attack);

        Assert.That(finalized.Success, Is.True);

        Assert.That(
            session.TryGetFinisherEffectResolution(
                2, out var recorded),
            Is.True);

        Assert.That(recorded.Success, Is.True);
        Assert.That(recorded.HasCommittedActivation, Is.True);

        if (finisher == FinisherType.Dazed)
        {
            Assert.That(
                defender.HandCount,
                Is.EqualTo(handBefore - 2));

            Assert.That(
                defender.DiscardCount,
                Is.EqualTo(discardBefore + 2));

            Assert.That(
                defender.Energy.AvailableEnergy,
                Is.EqualTo(energyBefore));

            Assert.That(
                defender.Effects.ActiveFinisher,
                Is.Null);
        }
        else if (finisher == FinisherType.Winded)
        {
            Assert.That(
                defender.Energy.AvailableEnergy,
                Is.EqualTo(energyBefore - 2));

            Assert.That(
                defender.DiscardCount,
                Is.EqualTo(discardBefore + 2));

            Assert.That(
                defender.HandCount,
                Is.EqualTo(handBefore));

            Assert.That(
                defender.Effects.ActiveFinisher,
                Is.Null);
        }
        else
        {
            EffectInstance active =
                defender.Effects.ActiveFinisher;

            Assert.That(active, Is.Not.Null);
            Assert.That(active, Is.Not.SameAs(previous));

            Assert.That(
                active,
                Is.SameAs(
                    recorded.EffectResolution.Value.Instance));

            Assert.That(active.Finisher, Is.EqualTo(finisher));
            Assert.That(active.OwnerId, Is.EqualTo(defender.PlayerId));
            Assert.That(active.SourcePlayerId, Is.EqualTo(attacker.PlayerId));

            Assert.That(
                defender.HandCount,
                Is.EqualTo(handBefore));

            Assert.That(
                defender.Energy.AvailableEnergy,
                Is.EqualTo(energyBefore));
        }

        Assert.That(
            session.SequenceResult.FinalizedAttackCount,
            Is.EqualTo(3));

        Assert.That(controller.IsResolving, Is.False);

        Assert.That(
            controller.CurrentPhase,
            Is.EqualTo(MatchPhase.Cleanup));
    }

    [TestCase(SpecialType.Block)]
    [TestCase(SpecialType.PerfectBlock)]
    public void BlockedFinisher_AutomaticallyResolves(
        SpecialType defense)
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        BeginTurn(controller);

        PlayerState defender =
            GetFinisherDefender(controller);

        var sequence = PrepareFinisherSequence(
            controller,
            controller.ActivePlayer,
            FinisherType.Staggered);

        EnterAttackPhase(controller);

        var execution = BeginFinalFinisherAttempt(
            controller,
            sequence,
            out var session);

        ActivateDefense(
            controller,
            session,
            execution,
            catalog,
            defense);

        var attack = ResolveDamageAttack(
            controller,
            session,
            execution);

        Assert.That(attack.IsBlocked, Is.True);
        Assert.That(attack.IsFinisherQualified, Is.True);

        FinalizeDamageAttack(
            controller,
            session,
            attack);

        Assert.That(
            defender.Effects.ActiveFinisher,
            Is.Not.Null);

        Assert.That(
            defender.Effects.ActiveFinisher.Finisher,
            Is.EqualTo(FinisherType.Staggered));

        Assert.That(
            session.HasClaimedFinisherActivation(2),
            Is.True);
    }

    [Test]
    public void EvadedFinisher_DoesNotActivate()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        BeginTurn(controller);

        PlayerState defender =
            GetFinisherDefender(controller);

        var sequence = PrepareFinisherSequence(
            controller,
            controller.ActivePlayer,
            FinisherType.Staggered);

        EnterAttackPhase(controller);

        var execution = BeginFinalFinisherAttempt(
            controller,
            sequence,
            out var session);

        ActivateDefense(
            controller,
            session,
            execution,
            catalog,
            SpecialType.Evade);

        var attack = ResolveDamageAttack(
            controller,
            session,
            execution);

        Assert.That(attack.IsMiss, Is.True);
        Assert.That(attack.IsFinisherQualified, Is.False);

        FinalizeDamageAttack(
            controller,
            session,
            attack);

        Assert.That(
            defender.Effects.ActiveFinisher,
            Is.Null);

        Assert.That(
            session.HasClaimedFinisherActivation(2),
            Is.False);
    }

    [TestCase(FinisherType.None)]
    [TestCase(FinisherType.Staggered)]
    public void StandaloneAttack_DoesNotActivateFinisher(
        FinisherType finisher)
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        BeginTurn(controller);

        PlayerState defender =
            GetFinisherDefender(controller);

        var original = PrepareFinisherSequence(
            controller,
            controller.ActivePlayer,
            finisher,
            attackCount: 1);

        var sequence = new AttackSequenceSelection(
            new[]
            {
                new AttackSelection(
                    original.Selections[0].CardInstanceId,
                    AttackTier.Tier3)
            });

        EnterAttackPhase(controller);

        var execution = BeginFinalFinisherAttempt(
            controller,
            sequence,
            out var session);

        var attack = ResolveDamageAttack(
            controller,
            session,
            execution);

        Assert.That(attack.IsContact, Is.True);
        Assert.That(attack.IsFinisherQualified, Is.False);

        FinalizeDamageAttack(
            controller,
            session,
            attack);

        Assert.That(
            session.HasClaimedFinisherActivation(0),
            Is.False);

        Assert.That(
            defender.Effects.ActiveFinisher,
            Is.Null);
    }

    [Test]
    public void BurnOutQualifiedFinisher_AutomaticallyResolves()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        BeginTurn(controller);

        PlayerState defender =
            GetFinisherDefender(controller);

        var original = PrepareFinisherSequence(
            controller,
            controller.ActivePlayer,
            FinisherType.Rocked,
            attackCount: 2);

        var sequence = new AttackSequenceSelection(
            new[]
            {
                original.Selections[0],

                new AttackSelection(
                    original.Selections[1].CardInstanceId,
                    AttackTier.Tier3)
            });

        EnterAttackPhase(controller);

        ActivateSpecial(
            controller,
            catalog.GetSpecial(SpecialType.BurnOut));

        var execution = BeginFinalFinisherAttempt(
            controller,
            sequence,
            out var session);

        var attack = ResolveDamageAttack(
            controller,
            session,
            execution);

        Assert.That(
            attack.FinisherQualification.Outcome,
            Is.EqualTo(
                FinisherQualificationOutcome.BurnOutQualified));

        FinalizeDamageAttack(
            controller,
            session,
            attack);

        Assert.That(
            defender.Effects.ActiveFinisher,
            Is.Not.Null);

        Assert.That(
            defender.Effects.ActiveFinisher.Finisher,
            Is.EqualTo(FinisherType.Rocked));

        Assert.That(
            session.HasClaimedFinisherActivation(1),
            Is.True);
    }

    [Test]
    public void DefeatingFinisher_DoesNotActivate()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        BeginTurn(controller);

        PlayerState defender =
            GetFinisherDefender(controller);

        var sequence = PrepareFinisherSequence(
            controller,
            controller.ActivePlayer,
            FinisherType.Staggered,
            finalDamage: 1000);

        EnterAttackPhase(controller);

        var execution = BeginFinalFinisherAttempt(
            controller,
            sequence,
            out var session);

        var attack = ResolveDamageAttack(
            controller,
            session,
            execution);

        Assert.That(attack.IsFinisherQualified, Is.True);
        Assert.That(attack.DefenderDefeated, Is.True);

        var finalized = controller.FinalizeAttackAttempt(
            session,
            attack);

        Assert.That(finalized.Success, Is.True);
        Assert.That(controller.IsTerminal, Is.True);

        Assert.That(
            session.HasClaimedFinisherActivation(2),
            Is.False);

        Assert.That(
            defender.Effects.ActiveFinisher,
            Is.Null);
    }

    [Test]
    public void MissingFinisherDefinition_SupportsRecovery()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        var controller = StartMatch();

        BeginTurn(controller);

        PlayerState defender =
            GetFinisherDefender(controller);

        var sequence = PrepareFinisherSequence(
            controller,
            controller.ActivePlayer,
            FinisherType.Staggered);

        EnterAttackPhase(controller);

        var execution = BeginFinalFinisherAttempt(
            controller,
            sequence,
            out var session);

        var attack = ResolveDamageAttack(
            controller,
            session,
            execution);

        var pending =
            controller.FinalizeAttackAttempt(
                session,
                attack);

        Assert.That(pending.Success, Is.False);

        Assert.That(
            pending.OperationResult.Value.Outcome,
            Is.EqualTo(
                AttackChainFinalizationOutcome.FinalizationPending));

        Assert.That(
            session.HasClaimedFinisherActivation(2),
            Is.False);

        Assert.That(controller.IsResolving, Is.True);

        Assert.That(
            controller.ZoneManager.GetZone(
                attack.CardInstanceId),
            Is.EqualTo(CardZone.Resolving));

        Assert.That(
            defender.Effects.ActiveFinisher,
            Is.Null);

        var recovered =
            controller.FinisherEffects.TryResolveFinisherEffect(
                session,
                attack,
                catalog.GetFinisher(FinisherType.Staggered));

        Assert.That(recovered.Success, Is.True);

        EffectInstance instance =
            defender.Effects.ActiveFinisher;

        var retried =
            controller.FinalizeAttackAttempt(
                session,
                attack);

        Assert.That(retried.Success, Is.True);

        Assert.That(
            defender.Effects.ActiveFinisher,
            Is.SameAs(instance));

        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void FinalizationRetry_DoesNotRepeatWinded()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        BeginTurn(controller);

        PlayerState defender =
            GetFinisherDefender(controller);

        PrepareEnergy(controller, defender, 3);

        var sequence = PrepareFinisherSequence(
            controller,
            controller.ActivePlayer,
            FinisherType.Winded);

        EnterAttackPhase(controller);

        var execution = BeginFinalFinisherAttempt(
            controller,
            sequence,
            out var session);

        var attack = ResolveDamageAttack(
            controller,
            session,
            execution);

        // Resolve Winded before introducing the obstruction.
        var activated =
            controller.FinisherEffects.TryResolveFinisherEffect(
                session,
                attack,
                catalog.GetFinisher(FinisherType.Winded));

        int energyAfterActivation =
            defender.Energy.AvailableEnergy;

        bool firstRecorded =
            session.TryGetFinisherEffectResolution(
                2, out var first);

        CardInstance unrelated =
            defender.GetCardsInZone(CardZone.DrawPile)
                .First(card =>
                    card.CardType == CardType.Attack);

        bool obstructionAdded =
            controller.ZoneManager.TryTransferCard(
                unrelated.InstanceId,
                CardZone.DrawPile,
                CardZone.Resolving);

        var pending =
            controller.FinalizeAttackAttempt(
                session,
                attack);

        int energyAfterPending =
            defender.Energy.AvailableEnergy;

        bool obstructionRemoved =
            controller.ZoneManager.TryTransferCard(
                unrelated.InstanceId,
                CardZone.Resolving,
                CardZone.DiscardPile);

        var retried =
            controller.FinalizeAttackAttempt(
                session,
                attack);

        // Assert after releasing the resolution lock.
        Assert.That(activated.Success, Is.True);
        Assert.That(firstRecorded, Is.True);
        Assert.That(first.Success, Is.True);

        Assert.That(
            energyAfterActivation,
            Is.EqualTo(1));

        Assert.That(obstructionAdded, Is.True);
        Assert.That(pending.Success, Is.False);

        Assert.That(
            pending.OperationResult.Value.Outcome,
            Is.EqualTo(
                AttackChainFinalizationOutcome.FinalizationPending));

        Assert.That(
            energyAfterPending,
            Is.EqualTo(1));

        Assert.That(obstructionRemoved, Is.True);
        Assert.That(retried.Success, Is.True);

        Assert.That(
            defender.Energy.AvailableEnergy,
            Is.EqualTo(1));

        Assert.That(
            session.TryGetFinisherEffectResolution(
                2, out var second),
            Is.True);

        Assert.That(
            second.EffectResolution.Value.Instance,
            Is.SameAs(
                first.EffectResolution.Value.Instance));

        Assert.That(controller.IsResolving, Is.False);
    }

    // -------------------------------------------------
    // Helpers
    // -------------------------------------------------

    private MatchController StartFinisherCatalogMatch(
        EffectCatalogTestFixture catalog)
    {
        MatchSettings baseline = CreateSettings(
            "Abraxas",
            "Bones",
            MatchMode.PlayerVsAI,
            123);

        var settings = new MatchSettings(
            baseline.Mode,
            baseline.InputScheme,
            baseline.Difficulty,
            baseline.Seed,
            baseline.CardDatabase,
            baseline.PlayerOneFighter,
            baseline.PlayerTwoFighter,
            baseline.ReactionClaimDurationSeconds,
            catalog.Catalog);

        var controller =
            MatchController.Create(settings);

        Assert.That(
            controller.InitializeMatch().Success,
            Is.True);

        return controller;
    }

    private static PlayerState GetFinisherDefender(
        MatchController controller)
    {
        return ReferenceEquals(
            controller.ActivePlayer,
            controller.PlayerOne)
                ? controller.PlayerTwo
                : controller.PlayerOne;
    }

    private AttackSequenceSelection PrepareFinisherSequence(
        MatchController controller,
        PlayerState attacker,
        FinisherType finisher,
        int attackCount = 3,
        int finalDamage = 1)
    {
        int[] damages =
            Enumerable.Repeat(1, attackCount).ToArray();

        damages[attackCount - 1] = finalDamage;

        AttackSequenceSelection sequence =
            PrepareDamageSequence(
                controller,
                attacker,
                damages);

        CardInstance finalCard =
            controller.ZoneManager.GetCard(
                sequence.Selections[
                    attackCount - 1].CardInstanceId);

        var serialized =
            new SerializedObject(finalCard.Definition);

        serialized.FindProperty("finisherType")
            .intValue = (int)finisher;

        serialized.FindProperty("eligibleTiers")
            .intValue = (int)(
                AttackTier.Tier1 |
                AttackTier.Tier2 |
                AttackTier.Tier3);

        serialized.ApplyModifiedPropertiesWithoutUndo();

        return sequence;
    }

    private AttackAttemptExecution BeginFinalFinisherAttempt(
        MatchController controller,
        AttackSequenceSelection sequence,
        out AttackChainResolutionSession session)
    {
        session = Declare(controller, sequence);

        int finalIndex = sequence.Count - 1;

        for (int i = 0; i < finalIndex; i++)
        {
            var execution =
                BeginAttempt(controller, session, i);

            FinishAttempt(
                controller,
                session,
                execution);
        }

        return BeginAttempt(
            controller,
            session,
            finalIndex);
    }
}
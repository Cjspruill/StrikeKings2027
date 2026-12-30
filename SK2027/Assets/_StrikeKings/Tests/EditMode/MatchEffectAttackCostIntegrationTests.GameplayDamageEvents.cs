using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    private static GameplayEvent[] ResolutionHistorySince(MatchController controller, int offset)
    {
        return controller.CreateGameplayHistorySnapshot().Events.Skip(offset).ToArray();
    }

    private static GameplayEvent AssertCommittedDamageEvent(
        MatchController controller, GameplayEvent[] entries, AttackResult attack)
    {
        var entry = entries.Single(e => e.EventType == GameplayEventType.DamageApplied);
        var payload = (DamageGameplayEventPayload)entry.Payload;
        Assert.That(entry.SourcePlayerIndex, Is.EqualTo(
            controller.PlayerOne.PlayerId == attack.AttackerId ? 0 : 1));
        Assert.That(entry.TargetPlayerIndex, Is.EqualTo(
            controller.PlayerOne.PlayerId == attack.DefenderId ? 0 : 1));
        Assert.That(entry.TurnNumber, Is.EqualTo(attack.Context.TurnNumber));
        Assert.That(entry.RoundNumber, Is.EqualTo(attack.Context.RoundNumber));
        Assert.That(payload.AttackSequenceId, Is.EqualTo(attack.Context.SequenceId));
        Assert.That(payload.AttackIndex, Is.EqualTo(attack.Context.AttemptIndex));
        Assert.That(payload.CardInstanceId, Is.EqualTo(attack.CardInstanceId));
        Assert.That(payload.CardId, Is.EqualTo(attack.Context.Card.CardId));
        Assert.That(payload.ResolvedDamage, Is.EqualTo(attack.Damage.SubmittedDamage));
        Assert.That(payload.ActualDurabilityLost, Is.EqualTo(attack.DurabilityLost));
        var landed = entries.Single(e => e.EventType == GameplayEventType.AttackLanded);
        Assert.That(landed.SequenceNumber, Is.LessThan(entry.SequenceNumber));
        return entry;
    }

    [TestCase(AttackDefenseReaction.None, 12)]
    [TestCase(AttackDefenseReaction.Block, 7)]
    [TestCase(AttackDefenseReaction.PerfectBlock, 2)]
    [TestCase(AttackDefenseReaction.Evade, 0)]
    [TestCase(AttackDefenseReaction.SideStep, 0)]
    public void DamageHistory_UsesPostDefenseDamageAndCorrelatesResourceDelta(
        AttackDefenseReaction defense, int expectedDamage)
    {
        var controller = StartMatch();
        var attacker = BeginTurn(controller);
        var defender = controller.Match.GetOpponent(attacker.PlayerId);
        var selection = PrepareDamageSequence(controller, attacker, 12);
        EnterAttackPhase(controller);
        var session = Declare(controller, selection);
        var execution = BeginAttempt(controller, session, 0);
        int offset = controller.GameplayEventCount;
        int before = defender.Durability.CurrentDurability;
        var attack = ResolveDamageAttack(controller, session, execution, defense);
        var entries = ResolutionHistorySince(controller, offset);
        FinalizeDamageAttack(controller, session, attack);

        Assert.That(attack.Damage.SubmittedDamage, Is.EqualTo(expectedDamage));
        Assert.That(defender.Durability.CurrentDurability, Is.EqualTo(before - expectedDamage));
        if (expectedDamage == 0)
        {
            Assert.That(entries.Any(e => e.EventType == GameplayEventType.DamageApplied), Is.False);
            Assert.That(entries.Any(e => e.EventType == GameplayEventType.DurabilityLost), Is.False);
            Assert.That(entries.Count(e => e.EventType == GameplayEventType.AttackMissed), Is.EqualTo(1));
        }
        else
        {
            var damage = AssertCommittedDamageEvent(controller, entries, attack);
            var loss = entries.Single(e => e.EventType == GameplayEventType.DurabilityLost);
            var resource = (ResourceGameplayEventPayload)loss.Payload;
            Assert.That(loss.SourcePlayerIndex, Is.EqualTo(damage.TargetPlayerIndex));
            Assert.That(loss.TargetPlayerIndex, Is.Null);
            Assert.That(resource.PreviousValue, Is.EqualTo(before));
            Assert.That(resource.CurrentValue, Is.EqualTo(before - expectedDamage));
            Assert.That(loss.SequenceNumber, Is.LessThan(damage.SequenceNumber));
        }

        Assert.That(ResolutionHistorySince(controller, offset)
            .Count(e => e.EventType == GameplayEventType.DamageApplied),
            Is.EqualTo(expectedDamage > 0 ? 1 : 0));
    }

    [TestCase(SpecialType.FightOrFlight, AttackDefenseReaction.None, 12)]
    [TestCase(SpecialType.AdrenalineRush, AttackDefenseReaction.PerfectBlock, 2)]
    public void DamageHistory_UsesLiveDamageModifierNotPrintedCardValue(
        SpecialType special, AttackDefenseReaction defense, int expectedDamage)
    {
        using var catalog = new EffectCatalogTestFixture();
        var controller = StartMatch();
        var attacker = BeginTurn(controller);
        var sequence = PrepareDamageSequence(controller, attacker, 7);
        EnterAttackPhase(controller);
        ActivateDamageBonus(controller, catalog, special);
        var session = Declare(controller, sequence);
        var execution = BeginAttempt(controller, session, 0);
        int offset = controller.GameplayEventCount;
        var attack = ResolveDamageAttack(controller, session, execution, defense);
        var entries = ResolutionHistorySince(controller, offset);
        FinalizeDamageAttack(controller, session, attack);

        var damage = AssertCommittedDamageEvent(controller, entries, attack);
        Assert.That(((DamageGameplayEventPayload)damage.Payload).ResolvedDamage,
            Is.EqualTo(expectedDamage));
        Assert.That(attack.Context.Definition.Damage, Is.EqualTo(7));
    }

    [TestCase(3)]
    [TestCase(5)]
    [TestCase(12)]
    public void DamageHistory_BiteDownSeparatesSubmittedDamageFromNetDurability(int before)
    {
        using var catalog = new EffectCatalogTestFixture();
        var controller = StartMatch();
        var attacker = BeginTurn(controller);
        var defender = controller.Match.GetOpponent(attacker.PlayerId);
        defender.Durability.ApplyDamage(defender.Durability.CurrentDurability - before);
        var selection = PrepareDamageSequence(controller, attacker, 1000);
        EnterAttackPhase(controller);
        var session = Declare(controller, selection);
        ArmBiteDown(controller, defender, catalog);
        var execution = BeginAttempt(controller, session, 0);
        int offset = controller.GameplayEventCount;
        var attack = ResolveDamageAttack(controller, session, execution);
        var entries = ResolutionHistorySince(controller, offset);
        FinalizeDamageAttack(controller, session, attack);

        Assert.That(attack.DefeatPrevented, Is.True);
        Assert.That(defender.Durability.CurrentDurability, Is.EqualTo(5));
        var damage = AssertCommittedDamageEvent(controller, entries, attack);
        var payload = (DamageGameplayEventPayload)damage.Payload;
        Assert.That(payload.ResolvedDamage, Is.EqualTo(1000));
        Assert.That(payload.ActualDurabilityLost, Is.EqualTo(Math.Max(0, before - 5)));
        var resources = entries.Where(e => e.Payload is ResourceGameplayEventPayload).ToArray();
        Assert.That(resources.Length, Is.EqualTo(before == 5 ? 0 : 1));
        if (before != 5)
        {
            var entry = resources.Single();
            Assert.That(entry.EventType, Is.EqualTo(before < 5 ?
                GameplayEventType.DurabilityGained : GameplayEventType.DurabilityLost));
            var delta = (ResourceGameplayEventPayload)entry.Payload;
            Assert.That(delta.PreviousValue, Is.EqualTo(before));
            Assert.That(delta.CurrentValue, Is.EqualTo(5));
            Assert.That(entry.SequenceNumber, Is.LessThan(damage.SequenceNumber));
        }
        Assert.That(controller.IsActive, Is.True);
    }

    [Test]
    public void DamageHistory_MultiplePreventedDefeatsKeepDistinctAttemptIndices()
    {
        using var catalog = new EffectCatalogTestFixture();
        var controller = StartMatch();
        var attacker = BeginTurn(controller);
        var defender = controller.Match.GetOpponent(attacker.PlayerId);
        int before = defender.Durability.CurrentDurability;
        var sequence = PrepareDamageSequence(controller, attacker, 1000, 1000, 1000);
        EnterAttackPhase(controller);
        var session = Declare(controller, sequence);
        ArmBiteDown(controller, defender, catalog);
        int offset = controller.GameplayEventCount;
        for (int i = 0; i < 3; i++)
        {
            var execution = BeginAttempt(controller, session, i);
            var attack = ResolveDamageAttack(controller, session, execution);
            FinalizeDamageAttack(controller, session, attack);
            Assert.That(attack.DefeatPrevented, Is.True);
        }

        var entries = ResolutionHistorySince(controller, offset);
        var payloads = entries.Where(e => e.EventType == GameplayEventType.DamageApplied)
            .Select(e => (DamageGameplayEventPayload)e.Payload).ToArray();
        Assert.That(payloads.Select(p => p.AttackIndex), Is.EqualTo(new[] { 0, 1, 2 }));
        Assert.That(payloads.Select(p => p.ActualDurabilityLost), Is.EqualTo(new[] { before - 5, 0, 0 }));
        Assert.That(payloads.All(p => p.AttackSequenceId == session.Chain.SequenceId), Is.True);
        Assert.That(entries.Count(e => e.EventType == GameplayEventType.DurabilityLost), Is.EqualTo(1));
        Assert.That(entries.Count(e => e.EventType == GameplayEventType.AttackSequenceCompleted), Is.EqualTo(1));
    }

    [TestCase(AttackDefenseReaction.None, false, true)]
    [TestCase(AttackDefenseReaction.Evade, false, false)]
    [TestCase(AttackDefenseReaction.None, true, false)]
    public void DamageHistory_NeteruDeferredPaymentIsNotInventedAtStart(
        AttackDefenseReaction defense, bool forceAccuracyMiss, bool shouldPay)
    {
        var controller = StartMatch("Neteru", "Neteru");
        var attacker = BeginTurn(controller);
        PrepareEnergy(controller, attacker, 2);
        var sequence = PrepareSequence(controller, attacker, 1, AttackTier.Tier1);
        var card = controller.ZoneManager.GetCard(sequence.Selections[0].CardInstanceId);
        if (forceAccuracyMiss)
        {
            var serialized = new SerializedObject(card.Definition);
            serialized.FindProperty("accuracy").intValue = 5;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        EnterAttackPhase(controller);
        var session = Declare(controller, sequence);
        int offset = controller.GameplayEventCount;
        int energyBefore = attacker.Energy.AvailableEnergy;
        var begun = controller.BeginAttackAttempt(session, 0,
            effectRollModifier: forceAccuracyMiss ? -100 : 0);
        Assert.That(begun.Success, Is.True);
        var execution = begun.OperationResult.Value.Execution;
        var started = ResolutionHistorySince(controller, offset);
        var attempted = (AttackGameplayEventPayload)started.Single(
            e => e.EventType == GameplayEventType.AttackAttempted).Payload;
        Assert.That(attempted.EnergySpent, Is.Zero);
        Assert.That(started.Any(e => e.EventType == GameplayEventType.EnergySpent), Is.False);

        var attack = ResolveDamageAttack(controller, session, execution, defense);
        FinalizeDamageAttack(controller, session, attack);
        var entries = ResolutionHistorySince(controller, offset);
        var contact = (AttackGameplayEventPayload)entries.Single(e =>
            e.EventType == (shouldPay ? GameplayEventType.AttackLanded :
                GameplayEventType.AttackMissed)).Payload;
        Assert.That(contact.EnergySpent, Is.EqualTo(shouldPay ? 1 : 0));
        Assert.That(attacker.Energy.AvailableEnergy, Is.EqualTo(energyBefore - (shouldPay ? 1 : 0)));
        Assert.That(entries.Count(e => e.EventType == GameplayEventType.EnergySpent),
            Is.EqualTo(shouldPay ? 1 : 0));
        Assert.That(entries.Count(e => e.EventType == GameplayEventType.DamageApplied),
            Is.EqualTo(shouldPay ? 1 : 0));
    }

    [Test]
    public void DamageHistory_NonAttackDamageDoesNotFabricateAttackIdentity()
    {
        var controller = StartMatch();
        var owner = controller.ActivePlayer;
        int offset = controller.GameplayEventCount;
        Assert.That(owner.ResourceResolver.TryApplyDamage(3).Success, Is.True);
        var entries = ResolutionHistorySince(controller, offset);
        Assert.That(entries.Count(e => e.EventType == GameplayEventType.DurabilityLost), Is.EqualTo(1));
        Assert.That(entries.Any(e => e.Payload is DamageGameplayEventPayload ||
            e.Payload is AttackGameplayEventPayload ||
            e.Payload is AttackSequenceGameplayEventPayload), Is.False);
    }
}

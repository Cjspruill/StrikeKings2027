using System.Linq;
using NUnit.Framework;
using UnityEditor;
using StrikeKings.Core;

public partial class AttackPhaseCommandTests
{
    private GameplayEvent[] AttackHistory()
    {
        return controller.CreateGameplayHistorySnapshot().Events
            .Where(e => e.Payload is AttackGameplayEventPayload ||
                e.Payload is AttackSequenceGameplayEventPayload ||
                e.Payload is DamageGameplayEventPayload).ToArray();
    }

    private void AssertAttackSequenceEvent(GameplayEvent entry, GameplayEventType type,
        AttackChainResolutionSession session, int resolved, int canceled)
    {
        Assert.That(entry.EventType, Is.EqualTo(type));
        var payload = (AttackSequenceGameplayEventPayload)entry.Payload;
        Assert.That(payload.AttackSequenceId, Is.EqualTo(session.Chain.SequenceId));
        Assert.That(payload.CommittedAttackCount, Is.EqualTo(session.Chain.Sequence.Count));
        Assert.That(payload.ResolvedAttackCount, Is.EqualTo(resolved));
        Assert.That(payload.CanceledAttackCount, Is.EqualTo(canceled));
        Assert.That(entry.TurnNumber, Is.EqualTo(session.Chain.TurnNumber));
        Assert.That(entry.RoundNumber, Is.EqualTo(session.Chain.RoundNumber));
        Assert.That(entry.SourcePlayerIndex, Is.EqualTo(session.Chain.AttackerId == playerOne.PlayerId ? 0 : 1));
        Assert.That(entry.TargetPlayerIndex, Is.EqualTo(session.Chain.DefenderId == playerOne.PlayerId ? 0 : 1));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void AttackHistory_DeclarationUsesParticipantIndicesAndRejectsDuplicate(bool firstPlayer)
    {
        var attacker = firstPlayer ? playerOne : playerTwo;
        var defender = firstPlayer ? playerTwo : playerOne;
        EnterAttack(attacker);
        RegisterCard(attacker, CardZone.Energy);
        var selection = CreateDeclarationSelection(attacker);
        Assert.That(controller.CanDeclareAttackSequence(attacker.PlayerId, defender.PlayerId, selection), Is.True);
        Assert.That(AttackHistory(), Is.Empty);

        var declared = controller.DeclareAttackSequence(attacker.PlayerId, defender.PlayerId, selection);
        Assert.That(declared.Success, Is.True);
        AssertAttackSequenceEvent(AttackHistory().Single(), GameplayEventType.AttackSequenceDeclared,
            declared.Session, 0, 0);
        Assert.That(controller.DeclareAttackSequence(attacker.PlayerId, defender.PlayerId, selection).Success, Is.False);
        Assert.That(AttackHistory().Length, Is.EqualTo(1));
        Assert.That(controller.InterruptAttackSequence(declared.Session, 0).Success, Is.True);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void AttackHistory_ContactAndDamageUseActualEvidence(bool lethal)
    {
        var session = CreateCommittedCommandSequence();
        var attack = ResolveCommandAttempt(session, 0, effectDamageModifier: lethal ? 10000 : 0);
        Assert.That(controller.FinalizeAttackAttempt(session, attack).Success, Is.True);

        var entries = AttackHistory();
        Assert.That(entries.Select(e => e.EventType), Is.EqualTo(new[]
        {
            GameplayEventType.AttackSequenceDeclared, GameplayEventType.AttackAttempted,
            GameplayEventType.AttackLanded, GameplayEventType.DamageApplied,
            GameplayEventType.AttackSequenceCompleted
        }));
        foreach (var entry in entries)
        {
            Assert.That(entry.SourcePlayerIndex, Is.EqualTo(0));
            Assert.That(entry.TargetPlayerIndex, Is.EqualTo(1));
        }
        var payload = (AttackGameplayEventPayload)entries[2].Payload;
        Assert.That(payload.AttackIndex, Is.Zero);
        Assert.That(payload.AttackSequenceId, Is.EqualTo(attack.Context.SequenceId));
        Assert.That(payload.CardInstanceId, Is.EqualTo(attack.CardInstanceId));
        Assert.That(payload.EffectiveAccuracy, Is.EqualTo(attack.Accuracy.Threshold.EffectiveThreshold));
        Assert.That(payload.DiceRoll, Is.EqualTo(attack.Accuracy.RawRoll));
        Assert.That(payload.EnergySpent, Is.EqualTo(attack.EnergySpent));

        var damage = (DamageGameplayEventPayload)entries[3].Payload;
        Assert.That(damage.ResolvedDamage, Is.EqualTo(attack.Damage.SubmittedDamage));
        Assert.That(damage.ActualDurabilityLost, Is.EqualTo(attack.DurabilityLost));
        AssertAttackSequenceEvent(entries[4], GameplayEventType.AttackSequenceCompleted, session, 1, 0);
        var history = controller.CreateGameplayHistorySnapshot().Events;
        var phase = history.Last(e => e.EventType == GameplayEventType.PhaseChanged);
        Assert.That(history.Last().EventType, Is.EqualTo(lethal
            ? GameplayEventType.MatchCompleted : GameplayEventType.PhaseChanged));
        Assert.That(entries[4].SequenceNumber, Is.LessThan(phase.SequenceNumber));
        int count = controller.GameplayEventCount;
        controller.FinalizeAttackAttempt(session, attack);
        Assert.That(controller.GameplayEventCount, Is.EqualTo(count));
    }

    [Test]
    public void AttackHistory_InvalidReactionAndRepeatedContactDoNotPublish()
    {
        var session = CreateCommittedCommandSequence();
        var begun = controller.BeginAttackAttempt(session, 0, effectRollModifier: -100);
        Assert.That(begun.Success, Is.True);
        var execution = begun.OperationResult.Value.Execution;
        Assert.That(AttackHistory().Length, Is.EqualTo(2));

        var bad = controller.ResolveAttackContact(session, execution,
            defenseReaction: AttackDefenseReaction.Block);
        Assert.That(bad.Success, Is.False);
        Assert.That(AttackHistory().Length, Is.EqualTo(2));

        var resolved = controller.ResolveAttackContact(session, execution);
        Assert.That(resolved.Success, Is.True);
        Assert.That(resolved.OperationResult.Value.Attack.IsMiss, Is.True);
        Assert.That(AttackHistory().Last().EventType, Is.EqualTo(GameplayEventType.AttackMissed));
        int count = controller.GameplayEventCount;
        Assert.That(controller.ResolveAttackContact(session, execution).Success, Is.False);
        Assert.That(controller.GameplayEventCount, Is.EqualTo(count));
        Assert.That(controller.FinalizeAttackAttempt(session, resolved.OperationResult.Value.Attack).Success, Is.True);
        Assert.That(AttackHistory().Select(e => e.EventType), Is.EqualTo(new[]
        {
            GameplayEventType.AttackSequenceDeclared, GameplayEventType.AttackAttempted,
            GameplayEventType.AttackMissed, GameplayEventType.AttackSequenceCompleted
        }));
    }

    [Test]
    public void AttackHistory_BlockCountsAsContact()
    {
        var session = CreateCommittedCommandSequence();
        var begun = controller.BeginAttackAttempt(session, 0, effectRollModifier: 100);
        Assert.That(begun.Success, Is.True);
        var resolved = controller.ResolveAttackContact(session, begun.OperationResult.Value.Execution,
            defenseReaction: AttackDefenseReaction.Block);
        Assert.That(resolved.Success, Is.True);
        var attack = resolved.OperationResult.Value.Attack;
        Assert.That(attack.IsBlocked, Is.True);
        Assert.That(controller.FinalizeAttackAttempt(session, attack).Success, Is.True);
        Assert.That(AttackHistory().Count(e => e.EventType == GameplayEventType.AttackLanded), Is.EqualTo(1));
        Assert.That(AttackHistory().Any(e => e.EventType == GameplayEventType.AttackMissed), Is.False);
        Assert.That(AttackHistory().Count(e => e.EventType == GameplayEventType.DamageApplied),
            Is.EqualTo(attack.Damage.WasDamageCommitted ? 1 : 0));
    }

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public void AttackHistory_ExplicitInterruptionCancelsEachUnresolvedCard(int attackCount)
    {
        var session = CreateCommittedCommandSequence(attackCount: attackCount);
        Assert.That(controller.InterruptAttackSequence(session, 0).Success, Is.True);
        var entries = AttackHistory();
        Assert.That(entries.Length, Is.EqualTo(attackCount + 2));
        for (int i = 0; i < attackCount; i++)
        {
            Assert.That(entries[i + 1].EventType, Is.EqualTo(GameplayEventType.AttackCanceled));
            var payload = (AttackGameplayEventPayload)entries[i + 1].Payload;
            Assert.That(payload.AttackIndex, Is.EqualTo(i));
            Assert.That(payload.CardInstanceId, Is.EqualTo(session.Chain.Sequence.Selections[i].CardInstanceId));
            Assert.That(payload.DiceRoll, Is.Null);
            Assert.That(payload.EnergySpent, Is.Zero);
        }
        AssertAttackSequenceEvent(entries.Last(), GameplayEventType.AttackSequenceInterrupted,
            session, 0, attackCount);
    }

    [Test]
    public void AttackHistory_InsufficientEnergyCancelsOnlyRemainingAttack()
    {
        var session = CreateCommittedCommandSequence(attackCount: 2, energyCount: 2);
        Assert.That(playerOne.ResourceResolver.TrySpendEnergy(1).Success, Is.True);
        var first = ResolveCommandAttempt(session, 0);
        Assert.That(controller.FinalizeAttackAttempt(session, first).Success, Is.True);
        Assert.That(controller.BeginAttackAttempt(session, 1).Success, Is.False);
        var entries = AttackHistory();
        Assert.That(entries.Count(e => e.EventType == GameplayEventType.AttackAttempted), Is.EqualTo(1));
        var canceled = entries.Single(e => e.EventType == GameplayEventType.AttackCanceled);
        Assert.That(((AttackGameplayEventPayload)canceled.Payload).AttackIndex, Is.EqualTo(1));
        AssertAttackSequenceEvent(entries.Last(), GameplayEventType.AttackSequenceInterrupted, session, 1, 1);
    }

    [Test]
    public void AttackHistory_TwoAttacksShareSequenceAndIncreasingIndices()
    {
        var session = CreateCommittedCommandSequence(attackCount: 2, energyCount: 2);
        for (int i = 0; i < 2; i++)
        {
            var attack = ResolveCommandAttempt(session, i);
            Assert.That(controller.FinalizeAttackAttempt(session, attack).Success, Is.True);
        }
        var entries = AttackHistory();
        var attempts = entries.Where(e => e.EventType == GameplayEventType.AttackAttempted)
            .Select(e => (AttackGameplayEventPayload)e.Payload).ToArray();
        Assert.That(attempts.Select(a => a.AttackIndex), Is.EqualTo(new[] { 0, 1 }));
        Assert.That(attempts.All(a => a.AttackSequenceId == session.Chain.SequenceId), Is.True);
        Assert.That(entries.Count(e => e.EventType == GameplayEventType.AttackSequenceCompleted), Is.EqualTo(1));
        AssertAttackSequenceEvent(entries.Last(), GameplayEventType.AttackSequenceCompleted, session, 2, 0);
    }

    [Test]
    public void AttackHistory_LethalFirstAttackCancelsRemainingCardBeforeTerminalPhase()
    {
        var session = CreateCommittedCommandSequence(attackCount: 2, energyCount: 2);
        var attack = ResolveCommandAttempt(session, 0, effectDamageModifier: 10000);
        var finalized = controller.FinalizeAttackAttempt(session, attack);
        Assert.That(finalized.IsMatchCompleted, Is.True);
        var entries = AttackHistory();
        Assert.That(entries[entries.Length - 2].EventType, Is.EqualTo(GameplayEventType.AttackCanceled));
        AssertAttackSequenceEvent(entries.Last(), GameplayEventType.AttackSequenceInterrupted, session, 1, 1);
        Assert.That(entries.Last().SequenceNumber,
            Is.LessThan(controller.CreateGameplayHistorySnapshot().Events.Last().SequenceNumber));
    }
    [TestCase(AttackDefenseReaction.Evade, GameplayEventType.AttackMissed)]
    [TestCase(AttackDefenseReaction.PerfectBlock, GameplayEventType.AttackLanded)]
    public void AttackHistory_DefenseUsesResolvedContactClassification(
        AttackDefenseReaction defense, GameplayEventType expected)
    {
        var session = CreateCommittedCommandSequence();
        var begun = controller.BeginAttackAttempt(session, 0, effectRollModifier: 100);
        Assert.That(begun.Success, Is.True);
        var resolved = controller.ResolveAttackContact(session,
            begun.OperationResult.Value.Execution, defenseReaction: defense);
        Assert.That(resolved.Success, Is.True);
        var attack = resolved.OperationResult.Value.Attack;
        Assert.That(controller.FinalizeAttackAttempt(session, attack).Success, Is.True);
        var events = AttackHistory();
        Assert.That(events.Count(e => e.EventType == expected), Is.EqualTo(1));
        Assert.That(events.Any(e => e.EventType == GameplayEventType.DamageApplied), Is.False);
    }

    [Test]
    public void AttackHistory_AccuracyBypassDoesNotInventDice()
    {
        EnterAttack(playerOne);
        RegisterCard(playerOne, CardZone.Energy);
        var selection = CreateDeclarationSelection(playerOne);
        var serialized = new SerializedObject(attackDefinition);
        serialized.FindProperty("accuracy").intValue = 0;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        var declared = controller.DeclareAttackSequence(
            playerOne.PlayerId, playerTwo.PlayerId, selection);
        Assert.That(declared.Success, Is.True);
        var attack = ResolveCommandAttempt(declared.Session, 0);
        Assert.That(controller.FinalizeAttackAttempt(declared.Session, attack).Success, Is.True);
        var events = AttackHistory().Where(e => e.Payload is AttackGameplayEventPayload)
            .Select(e => (AttackGameplayEventPayload)e.Payload).ToArray();
        Assert.That(events.Length, Is.EqualTo(2));
        Assert.That(events.All(e => e.EffectiveAccuracy == 0 && !e.DiceRoll.HasValue), Is.True);
    }
}

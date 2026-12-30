using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    private static GameplayEvent[] EffectHistory(MatchController c)
    {
        return c.CreateGameplayHistorySnapshot().Events
            .Where(e => e.Payload is EffectGameplayEventPayload).ToArray();
    }

    private static int EffectParticipantIndex(MatchController c, PlayerState player)
        => ReferenceEquals(c.PlayerOne, player) ? 0 : 1;

    private static void AssertEffectSource(
        MatchController c, GameplayEvent entry, PlayerState source,
        PlayerState owner, CardInstance card, string effectId)
    {
        var payload = (EffectGameplayEventPayload)entry.Payload;
        Assert.That(entry.SourcePlayerIndex, Is.EqualTo(EffectParticipantIndex(c, source)));
        Assert.That(entry.TargetPlayerIndex, Is.EqualTo(EffectParticipantIndex(c, owner)));
        Assert.That(payload.EffectId, Is.EqualTo(effectId));
        Assert.That(payload.SourceCardId, Is.EqualTo(card.CardId));
        Assert.That(payload.SourceCardInstanceId, Is.EqualTo(card.InstanceId));
    }

    [Test]
    public void EffectHistory_ActualFlowRetainsCardProvenanceThroughThreeTriggersAndExpiration()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var c = StartFinisherCatalogMatch(catalog);
        var owner = BeginTurn(c);
        PrepareEnergy(c, owner, 3);
        var sequence = PrepareSequence(c, owner, 2,
            AttackTier.Tier1, AttackTier.Tier2, AttackTier.Tier3);
        EnterAttackPhase(c);
        var card = PrepareActualSpecialCard(c, owner, SpecialType.Flow);
        ResolveActualOpenSpecial(c, catalog, owner, card, SpecialType.Flow);
        var instance = owner.Effects.ActiveSpecial;
        var applied = EffectHistory(c).Single();
        Assert.That(applied.EventType, Is.EqualTo(GameplayEventType.EffectApplied));

        var session = Declare(c, sequence);
        for (int i = 0; i < 3; i++)
            FinishAttempt(c, session, BeginAttempt(c, session, i));

        var events = EffectHistory(c);
        Assert.That(events.Select(e => e.EventType), Is.EqualTo(new[]
        {
            GameplayEventType.EffectApplied,
            GameplayEventType.EffectTriggered,
            GameplayEventType.EffectTriggered,
            GameplayEventType.EffectTriggered,
            GameplayEventType.EffectExpired
        }));
        foreach (var entry in events)
        {
            AssertEffectSource(c, entry, owner, owner, card, "Special:Flow");
            Assert.That(((EffectGameplayEventPayload)entry.Payload).EffectInstanceId,
                Is.EqualTo(instance.InstanceId));
        }
    }

    [TestCase(SpecialType.DigDeep)]
    [TestCase(SpecialType.SecondWind)]
    public void EffectHistory_ActualImmediateSpecialTriggersWithoutPersistentApplication(SpecialType special)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var c = StartFinisherCatalogMatch(catalog);
        var owner = BeginTurn(c);
        if (special == SpecialType.SecondWind)
            owner.Durability.ApplyDamage(15);

        var card = PrepareActualSpecialCard(c, owner, special);
        ResolveActualOpenSpecial(c, catalog, owner, card, special);

        var entry = EffectHistory(c).Single();
        Assert.That(entry.EventType, Is.EqualTo(GameplayEventType.EffectTriggered));
        AssertEffectSource(c, entry, owner, owner, card, "Special:" + special);
        Assert.That(((EffectGameplayEventPayload)entry.Payload).EffectInstanceId, Is.GreaterThan(0));
        Assert.That(owner.Effects.ActiveSpecial, Is.Null);
        Assert.That(c.AbortMatch().Success, Is.True);
        Assert.That(EffectHistory(c).Length, Is.EqualTo(1));
    }

    [Test]
    public void EffectHistory_RefreshReplacementRemovalHaveDistinctSemantics()
    {
        using var catalog = new EffectCatalogTestFixture();
        var c = StartMatch();
        var owner = BeginTurn(c);
        EnterAttackPhase(c);

        var flow = catalog.GetSpecial(SpecialType.Flow);
        var burnout = catalog.GetSpecial(SpecialType.BurnOut);
        var first = new EffectInstance(10000, owner.PlayerId, owner.PlayerId,
            flow, c.TurnNumber, c.RoundNumber);
        var refreshed = new EffectInstance(10001, owner.PlayerId, owner.PlayerId,
            flow, c.TurnNumber, c.RoundNumber);
        var replacement = new EffectInstance(10002, owner.PlayerId, owner.PlayerId,
            burnout, c.TurnNumber, c.RoundNumber);
        Assert.That(owner.Effects.TryApplyEffect(first), Is.EqualTo(EffectSlotChangeOutcome.Applied));
        Assert.That(owner.Effects.TryApplyEffect(first), Is.EqualTo(EffectSlotChangeOutcome.Rejected));
        Assert.That(owner.Effects.TryApplyEffect(refreshed), Is.EqualTo(EffectSlotChangeOutcome.Refreshed));
        Assert.That(owner.Effects.TryRemoveEffect(first), Is.False);
        Assert.That(owner.Effects.TryApplyEffect(replacement), Is.EqualTo(EffectSlotChangeOutcome.Replaced));
        Assert.That(owner.Effects.TryRemoveEffect(replacement), Is.True);
        Assert.That(owner.Effects.TryRemoveEffect(replacement), Is.False);

        var entries = EffectHistory(c);
        Assert.That(entries.Select(e => e.EventType), Is.EqualTo(new[]
        {
            GameplayEventType.EffectApplied, GameplayEventType.EffectRefreshed,
            GameplayEventType.EffectRemoved, GameplayEventType.EffectApplied, GameplayEventType.EffectRemoved
        }));
        var payloads = entries.Select(e => (EffectGameplayEventPayload)e.Payload).ToArray();
        Assert.That(payloads.Select(p => p.EffectInstanceId),
            Is.EqualTo(new long[] { 10000, 10001, 10001, 10002, 10002 }));
        Assert.That(payloads.All(p => !p.HasSourceCard), Is.True);
    }

    [Test]
    public void EffectHistory_ImmediateReplacementRemovesOldEffectBeforeTrigger()
    {
        using var catalog = new EffectCatalogTestFixture();
        var c = StartMatch();
        var owner = BeginTurn(c);
        EnterAttackPhase(c);

        ActivateSpecial(c, catalog.GetSpecial(SpecialType.Flow));
        var first = owner.Effects.ActiveSpecial;
        owner.Durability.ApplyDamage(10);
        var result = c.Effects.TryResolveResourceEffect(owner.PlayerId, owner.PlayerId,
            catalog.GetSpecial(SpecialType.SecondWind), c.TurnNumber, c.RoundNumber);
        Assert.That(result.Success, Is.True);
        var entries = EffectHistory(c);
        Assert.That(entries.Select(e => e.EventType), Is.EqualTo(new[]
        {
            GameplayEventType.EffectApplied, GameplayEventType.EffectRemoved, GameplayEventType.EffectTriggered
        }));
        Assert.That(((EffectGameplayEventPayload)entries[1].Payload).EffectInstanceId,
            Is.EqualTo(first.InstanceId));
        Assert.That(((EffectGameplayEventPayload)entries[2].Payload).EffectInstanceId,
            Is.EqualTo(result.ActivationId));
        Assert.That(owner.Effects.ActiveSpecial, Is.Null);
    }

    [TestCase(FinisherType.Staggered)]
    [TestCase(FinisherType.Confused)]
    [TestCase(FinisherType.Dazed)]
    [TestCase(FinisherType.Drained)]
    [TestCase(FinisherType.Paralyzed)]
    [TestCase(FinisherType.Rocked)]
    [TestCase(FinisherType.Winded)]
    [TestCase(FinisherType.Stunned)]
    public void EffectHistory_QualifiedFinisherUsesAttackCardAndOpponent(FinisherType finisher)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var c = StartFinisherCatalogMatch(catalog);
        var attacker = BeginTurn(c);
        var defender = GetFinisherDefender(c);
        PrepareEnergy(c, defender, 3);
        var sequence = PrepareFinisherSequence(c, attacker, finisher);
        EnterAttackPhase(c);
        var execution = BeginFinalFinisherAttempt(c, sequence, out var session);
        var attack = ResolveDamageAttack(c, session, execution);
        Assert.That(attack.IsFinisherQualified, Is.True);
        Assert.That(EffectHistory(c), Is.Empty);
        FinalizeDamageAttack(c, session, attack);

        var entry = EffectHistory(c).Single();
        var immediate = finisher == FinisherType.Dazed || finisher == FinisherType.Winded;
        Assert.That(entry.EventType, Is.EqualTo(immediate
            ? GameplayEventType.EffectTriggered : GameplayEventType.EffectApplied));
        AssertEffectSource(c, entry, attacker, defender, attack.Context.Card, "Finisher:" + finisher);
        c.FinalizeAttackAttempt(session, attack);
        Assert.That(EffectHistory(c).Length, Is.EqualTo(1));
    }

    [TestCase(SpecialType.Block)]
    [TestCase(SpecialType.PerfectBlock)]
    [TestCase(SpecialType.Evade)]
    public void EffectHistory_DefenseTriggersConsumesAndExpiresOnce(SpecialType special)
    {
        using var catalog = new EffectCatalogTestFixture();
        var c = StartMatch();
        var attacker = BeginTurn(c);
        var defender = GetFinisherDefender(c);
        var sequence = PrepareDamageSequence(c, attacker, 12);
        EnterAttackPhase(c);
        var session = Declare(c, sequence);
        var execution = BeginAttempt(c, session, 0);
        var instance = ActivateDefense(c, session, execution, catalog, special);
        var attack = ResolveDamageAttack(c, session, execution);
        FinalizeDamageAttack(c, session, attack);

        var events = EffectHistory(c);
        Assert.That(events.Select(e => e.EventType), Is.EqualTo(new[]
        {
            GameplayEventType.EffectApplied, GameplayEventType.EffectTriggered,
            GameplayEventType.EffectConsumed, GameplayEventType.EffectExpired
        }));
        Assert.That(events.All(e => e.SourcePlayerIndex == EffectParticipantIndex(c, defender) &&
            e.TargetPlayerIndex == EffectParticipantIndex(c, defender)), Is.True);
        Assert.That(events.All(e => ((EffectGameplayEventPayload)e.Payload).EffectInstanceId ==
            instance.InstanceId), Is.True);
    }

    [Test]
    public void EffectHistory_BiteDownTriggersForEachPreventedDefeatNotEveryContact()
    {
        using var catalog = new EffectCatalogTestFixture();
        var c = StartMatch();
        var attacker = BeginTurn(c);
        var defender = GetFinisherDefender(c);
        var sequence = PrepareDamageSequence(c, attacker, 1, 1000, 1000);
        EnterAttackPhase(c);
        var session = Declare(c, sequence);
        var instance = ArmBiteDown(c, defender, catalog);
        for (int i = 0; i < 3; i++)
        {
            var execution = BeginAttempt(c, session, i);
            var attack = ResolveDamageAttack(c, session, execution);
            FinalizeDamageAttack(c, session, attack);
            Assert.That(attack.DefeatPrevented, Is.EqualTo(i != 0));
        }
        var entries = EffectHistory(c);
        Assert.That(entries.Count(e => e.EventType == GameplayEventType.EffectTriggered), Is.EqualTo(2));
        Assert.That(entries.Count(e => e.EventType == GameplayEventType.EffectConsumed), Is.Zero);
        Assert.That(entries.Last().EventType, Is.EqualTo(GameplayEventType.EffectExpired));
        Assert.That(entries.All(e => ((EffectGameplayEventPayload)e.Payload).EffectInstanceId ==
            instance.InstanceId), Is.True);
    }

    [Test]
    public void EffectHistory_TerminalExpirationPrecedesTerminalPhaseAndNeverRepeats()
    {
        using var catalog = new EffectCatalogTestFixture();
        var c = StartMatch();
        var owner = BeginTurn(c);
        EnterAttackPhase(c);
        ActivateSpecial(c, catalog.GetSpecial(SpecialType.Flow));
        Assert.That(c.AbortMatch().Success, Is.True);
        var entries = EffectHistory(c);
        Assert.That(entries.Select(e => e.EventType), Is.EqualTo(new[]
        {
            GameplayEventType.EffectApplied, GameplayEventType.EffectExpired
        }));
        var history = c.CreateGameplayHistorySnapshot().Events;
        var phase = history.Last(e => e.EventType == GameplayEventType.PhaseChanged);
        Assert.That(entries.Last().SequenceNumber, Is.LessThan(phase.SequenceNumber));
        Assert.That(history.Last().EventType, Is.EqualTo(GameplayEventType.MatchAborted));
        Assert.That(phase.SequenceNumber, Is.LessThan(history.Last().SequenceNumber));
        c.AbortMatch();
        Assert.That(EffectHistory(c).Length, Is.EqualTo(2));
    }

    [Test]
    public void EffectHistory_StandaloneModifierProjectionIsReadOnly()
    {
        using var catalog = new EffectCatalogTestFixture();
        var c = StartMatch();
        var owner = BeginTurn(c);
        EnterAttackPhase(c);
        ActivateSpecial(c, catalog.GetSpecial(SpecialType.Flow));
        int count = c.GameplayEventCount;
        for (int i = 0; i < 10; i++)
            Assert.That(ModifierResolver.EvaluateAttackModifiers(owner.Effects,
                c.TurnNumber, c.RoundNumber).EnergyCostModifier, Is.EqualTo(-1));
        Assert.That(c.GameplayEventCount, Is.EqualTo(count));
    }
    [Test]
    public void EffectHistory_DeepBreathTriggersOnlyOnBonusPlacement()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var c = StartFinisherCatalogMatch(catalog);
        var owner = BeginTurn(c);
        var energy = owner.GetCardsInZone(CardZone.DrawPile)
            .Where(x => x.CardType == CardType.Energy).Take(3).ToArray();
        Assert.That(energy.Length, Is.EqualTo(3));
        foreach (var card in energy)
            Assert.That(c.ZoneManager.TryTransferCard(card.InstanceId,
                CardZone.DrawPile, CardZone.Hand), Is.True);
        PlayActualOpenSpecial(c, catalog, owner, SpecialType.DeepBreath);
        for (int i = 0; i < 3; i++)
        {
            Assert.That(c.ResolveEnergyPlacement(owner.PlayerId, energy[i].InstanceId).Success, Is.True);
            Assert.That(EffectHistory(c).Count(e => e.EventType == GameplayEventType.EffectTriggered),
                Is.EqualTo(i == 2 ? 1 : 0));
        }
        FinishTurn(c);
        Assert.That(EffectHistory(c).Last().EventType, Is.EqualTo(GameplayEventType.EffectExpired));
    }

    [TestCase(FinisherType.Drained)]
    [TestCase(FinisherType.Paralyzed)]
    [TestCase(FinisherType.Confused)]
    public void EffectHistory_TurnRestrictionTriggersOnceWhenAffectedTurnIsBound(FinisherType finisher)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var c = StartFinisherCatalogMatch(catalog);
        var affected = EarnPersistentFinisherAndAdvance(c, finisher, out var instance);
        var entries = EffectHistory(c);
        Assert.That(entries.Select(e => e.EventType), Is.EqualTo(new[]
        {
            GameplayEventType.EffectApplied, GameplayEventType.EffectTriggered
        }));
        Assert.That(((EffectGameplayEventPayload)entries[1].Payload).EffectInstanceId,
            Is.EqualTo(instance.InstanceId));
        Assert.That(entries[1].TargetPlayerIndex, Is.EqualTo(EffectParticipantIndex(c, affected)));
        int count = c.GameplayEventCount;
        ModifierResolver.EvaluateTurnModifiers(affected.Effects,
            affected.PlayerId, c.TurnNumber, c.RoundNumber);
        Assert.That(c.GameplayEventCount, Is.EqualTo(count));
    }

    [Test]
    public void EffectHistory_AdrenalineRushTriggersRecoveryAndLaterDamageBonus()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var c = StartFinisherCatalogMatch(catalog);
        var owner = BeginTurn(c);
        owner.Durability.ApplyDamage(15);
        var sequence = PrepareDamageSequence(c, owner, 1);
        EnterAttackPhase(c);
        PlayActualOpenSpecial(c, catalog, owner, SpecialType.AdrenalineRush);
        Assert.That(EffectHistory(c).Select(e => e.EventType), Is.EqualTo(new[]
        {
            GameplayEventType.EffectApplied, GameplayEventType.EffectTriggered
        }));
        var session = Declare(c, sequence);
        FinishAttempt(c, session, BeginAttempt(c, session, 0));
        Assert.That(EffectHistory(c).Select(e => e.EventType), Is.EqualTo(new[]
        {
            GameplayEventType.EffectApplied, GameplayEventType.EffectTriggered,
            GameplayEventType.EffectTriggered, GameplayEventType.EffectConsumed,
            GameplayEventType.EffectExpired
        }));
    }

    [Test]
    public void EffectHistory_WindedFinalizationRetryDoesNotPublishAgain()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var c = StartFinisherCatalogMatch(catalog);
        var attacker = BeginTurn(c);
        var defender = GetFinisherDefender(c);
        PrepareEnergy(c, defender, 3);
        var sequence = PrepareFinisherSequence(c, attacker, FinisherType.Winded);
        EnterAttackPhase(c);
        var execution = BeginFinalFinisherAttempt(c, sequence, out var session);
        var attack = ResolveDamageAttack(c, session, execution);
        var activated = c.FinisherEffects.TryResolveFinisherEffect(session, attack,
            catalog.GetFinisher(FinisherType.Winded));
        var before = EffectHistory(c);

        var unrelated = defender.GetCardsInZone(CardZone.DrawPile)
            .First(x => x.CardType == CardType.Attack);
        bool added = c.ZoneManager.TryTransferCard(unrelated.InstanceId,
            CardZone.DrawPile, CardZone.Resolving);
        var pending = c.FinalizeAttackAttempt(session, attack);
        var afterPending = EffectHistory(c);
        bool removed = c.ZoneManager.TryTransferCard(unrelated.InstanceId,
            CardZone.Resolving, CardZone.DiscardPile);
        var retry = c.FinalizeAttackAttempt(session, attack);

        Assert.That(activated.Success, Is.True);
        Assert.That(added, Is.True);
        Assert.That(pending.Success, Is.False);
        Assert.That(removed, Is.True);
        Assert.That(retry.Success, Is.True);
        Assert.That(before.Length, Is.EqualTo(1));
        Assert.That(afterPending.Length, Is.EqualTo(1));
        Assert.That(EffectHistory(c).Single().SequenceNumber, Is.EqualTo(before.Single().SequenceNumber));
        AssertEffectSource(c, before.Single(), attacker, defender, attack.Context.Card, "Finisher:Winded");
    }
    [Test]
    public void EffectHistory_IntimidateActivatesLockOnceWithoutQuerySideEffects()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var c = StartFinisherCatalogMatch(catalog);
        var attacker = BeginTurn(c);
        var defender = GetFinisherDefender(c);
        var sequence = PrepareDamageSequence(c, attacker, 1);
        var card = PrepareActualSpecialCard(c, defender, SpecialType.Intimidate,
            SpecialTrigger.AttackDeclared | SpecialTrigger.BeforeAttackResolution);
        EnterAttackPhase(c);
        var resolved = c.SpecialCards.TryResolveOpenPhaseSpecial(defender.PlayerId,
            card.InstanceId, c.TurnNumber, c.RoundNumber,
            SpecialActivationTiming.OpponentBeforeCommitment,
            catalog.GetSpecial(SpecialType.Intimidate));
        Assert.That(resolved.Success, Is.True);
        var entries = EffectHistory(c);
        Assert.That(entries.Select(e => e.EventType), Is.EqualTo(new[]
        {
            GameplayEventType.EffectApplied, GameplayEventType.EffectTriggered
        }));
        AssertEffectSource(c, entries[1], defender, defender, card, "Special:Intimidate");
        int count = c.GameplayEventCount;
        for (int i = 0; i < 3; i++)
            Assert.That(c.CanDeclareAttackSequence(attacker.PlayerId, defender.PlayerId, sequence), Is.False);
        Assert.That(c.GameplayEventCount, Is.EqualTo(count));
    }
}

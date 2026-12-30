using System.Linq;
using NUnit.Framework;
using UnityEditor;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    private static GameplayEvent[] FighterAbilityHistory(MatchController c)
        => c.CreateGameplayHistorySnapshot().Events
            .Where(e => e.EventType == GameplayEventType.FighterAbilityTriggered).ToArray();

    private static void AssertFighterAbilityEvent(MatchController c, GameplayEvent entry,
        PlayerState owner, FighterAbilityType ability, CardInstance card = null,
        PlayerState target = null)
    {
        Assert.That(entry.EventType, Is.EqualTo(GameplayEventType.FighterAbilityTriggered));
        Assert.That(entry.SourcePlayerIndex,
            Is.EqualTo(EffectParticipantIndex(c, owner)));
        Assert.That(entry.TargetPlayerIndex,
            Is.EqualTo(target == null ? (int?)null : EffectParticipantIndex(c, target)));
        var payload = (FighterAbilityGameplayEventPayload)entry.Payload;
        Assert.That(payload.FighterId, Is.EqualTo(owner.Fighter.FighterId));
        Assert.That(payload.AbilityId, Is.EqualTo(ability.ToString()));
        Assert.That(payload.HasSourceCard, Is.EqualTo(card != null));
        Assert.That(payload.SourceCardId, Is.EqualTo(card?.CardId));
        Assert.That(payload.SourceCardInstanceId,
            Is.EqualTo(card == null ? (long?)null : card.InstanceId));
    }

    [TestCase("Abraxas")]
    [TestCase("Bones")]
    [TestCase("Cyrus")]
    [TestCase("Creature")]
    [TestCase("Greg")]
    [TestCase("Titan")]
    [TestCase("Gigatross")]
    [TestCase("Neteru")]
    public void FighterHistory_StartupAndQueriesDoNotPublish(string fighter)
    {
        var c = StartMatch(fighter, fighter);
        var owner = c.ActivePlayer;
        Assert.That(FighterAbilityHistory(c), Is.Empty);
        owner.AbilityResolver.GetBaseHandLimit();
        owner.AbilityResolver.GetRegularSpecialAllowance();
        owner.AbilityResolver.GetOrdinaryAttackDamageModifier();
        owner.AbilityResolver.GetOrdinaryAttackEnergyCostModifier();
        owner.AbilityResolver.GetOrdinaryAttackAccuracyModifier(true);
        owner.AbilityResolver.PreservesEnergyOnOrdinaryAttackMiss();
        owner.AbilityResolver.CanResolveAdditionalTurnDraw();
        owner.AbilityResolver.CanResolveDiscardedEnergyRetrieval();
        owner.AbilityResolver.CanResolveAttackTierSubstitution();
        Assert.That(FighterAbilityHistory(c), Is.Empty);
    }

    [Test]
    public void FighterHistory_BonesPublishesThirdCommittedDrawOnlyOnce()
    {
        var c = StartMatch("Bones", "Bones");
        var owner = c.ActivePlayer;
        var extra = owner.Cards.Deck.GetOrderedCards()[2];
        Assert.That(c.ResolveBeginDraw(owner.PlayerId).Success, Is.True);
        var entry = FighterAbilityHistory(c).Single();
        AssertFighterAbilityEvent(c, entry, owner, FighterAbilityType.AdditionalTurnDraw, extra);
        Assert.That(entry.TurnNumber, Is.EqualTo(c.TurnNumber));
        Assert.That(entry.RoundNumber, Is.EqualTo(c.RoundNumber));
        Assert.That(c.ResolveBeginDraw(owner.PlayerId).Success, Is.False);
        Assert.That(FighterAbilityHistory(c).Length, Is.EqualTo(1));
        var cardRecord = c.CreateGameplayHistorySnapshot().Events
            .Single(e => e.EventType == GameplayEventType.CardDrawn &&
                ((CardGameplayEventPayload)e.Payload).CardInstanceId == extra.InstanceId);
        Assert.That(entry.SequenceNumber, Is.GreaterThan(cardRecord.SequenceNumber));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void FighterHistory_AbraxasOnlyTriggersWhenCleanupRetainsExtraCards(bool retainExtra)
    {
        var c = StartMatch("Abraxas", "Abraxas");
        var owner = BeginTurn(c);
        if (!retainExtra)
        {
            foreach (var card in owner.GetCardsInZone(CardZone.Hand).Take(2).ToArray())
                Assert.That(c.ZoneManager.TryTransferCard(card.InstanceId,
                    CardZone.Hand, CardZone.DiscardPile), Is.True);
        }
        int turn = c.TurnNumber;
        Assert.That(c.CompleteEnergyPhase(owner.PlayerId).Success, Is.True);
        Assert.That(c.CompleteAttackPhase(owner.PlayerId).Success, Is.True);
        Assert.That(c.ResolveCleanupExchange(owner.PlayerId, null).Success, Is.True);
        int required = c.GetRequiredCleanupDiscardCount(owner.PlayerId).Value;
        var selected = c.GetEligibleMandatoryCleanupCards(owner.PlayerId)
            .Take(required).Select(card => card.InstanceId).ToArray();
        Assert.That(c.ResolveMandatoryCleanup(owner.PlayerId, selected).Success, Is.True);
        Assert.That(owner.HandCount, Is.EqualTo(retainExtra ? 7 : 5));
        Assert.That(FighterAbilityHistory(c).Length, Is.EqualTo(retainExtra ? 1 : 0));
        if (retainExtra)
        {
            var entry = FighterAbilityHistory(c).Single();
            AssertFighterAbilityEvent(c, entry, owner, FighterAbilityType.IncreasedHandLimit);
            Assert.That(entry.TurnNumber, Is.EqualTo(turn));
        }
        Assert.That(c.ResolveMandatoryCleanup(owner.PlayerId, selected).Success, Is.False);
        Assert.That(FighterAbilityHistory(c).Length, Is.EqualTo(retainExtra ? 1 : 0));
    }

    [Test]
    public void FighterHistory_CyrusPublishesCommittedRetrievalWithCard()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var c = StartEnumerationMatch(catalog, "Cyrus", "Cyrus");
        var owner = EnterReactionAuthorityAttackPhase(c);
        var energy = owner.GetCardsInZone(CardZone.DrawPile)
            .Where(card => card.CardType == CardType.Energy).Take(2).ToArray();
        foreach (var card in energy)
            Assert.That(c.ZoneManager.TryTransferCard(card.InstanceId,
                CardZone.DrawPile, CardZone.DiscardPile), Is.True);

        var processor = c.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var selection = processor.GetLegalActions(owner.PlayerId).Commands.Single(command =>
            command.Type == GameCommandType.RetrieveDiscardedEnergy &&
            command.CardInstanceId == energy[0].InstanceId);
        Assert.That(FighterAbilityHistory(c), Is.Empty);
        Assert.That(processor.Submit(owner.PlayerId, selection, 102d).Outcome,
            Is.EqualTo(CommandProcessingOutcome.Completed));
        AssertFighterAbilityEvent(c, FighterAbilityHistory(c).Single(), owner,
            FighterAbilityType.RetrieveDiscardedEnergy, energy[0]);
        Assert.That(owner.CardOperations.CanResolveCyrusRetrieval(energy[1].InstanceId), Is.False);
        Assert.That(FighterAbilityHistory(c).Length, Is.EqualTo(1));
    }

    [Test]
    public void FighterHistory_GregSecondCommitUsesAllowanceEvenIfEffectFails()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var c = CreateGregContinuationMatch(catalog);
        var owner = PrepareGregOwnTurn(c);
        int baselineCount = FighterAbilityHistory(c).Length;
        ClearSchedulingFixtureHandSpecials(c);
        var first = PrepareActualSpecialCard(c, owner, SpecialType.Flow);
        var second = PrepareActualSpecialCard(c, owner, SpecialType.Calculate);
        var m = c.Reactions;
        int id = OpenGregContinuationWindow(m, CreateManagerOwnContext(c));
        var a = m.TrySelectReactionChoice(id, owner.PlayerId, GetGregChoice(m, id, owner, first));
        Assert.That(a.Success && a.WindowContinues, Is.True);
        Assert.That(FighterAbilityHistory(c).Length, Is.EqualTo(baselineCount));
        var b = m.TryCommitSelection(id, owner.PlayerId, GetGregChoice(m, id, owner, second));
        Assert.That(b.WasCommitted, Is.True);
        bool markedFailed = b.Commitment.TryMarkUnexecutedEffectFailed();
        var finalized = m.TryCompleteSelection(id);
        Assert.That(finalized.WasFinalized, Is.True);
        Assert.That(m.TryConsumeClosure(id, out _), Is.True);
        Assert.That(markedFailed, Is.True);
        Assert.That(finalized.Success, Is.False);
        AssertFighterAbilityEvent(c, FighterAbilityHistory(c).Skip(baselineCount).Single(), owner,
            FighterAbilityType.AdditionalSpecialAllowance, second);
        Assert.That(m.TryCompleteSelection(id).Success, Is.False);
        Assert.That(FighterAbilityHistory(c).Length, Is.EqualTo(baselineCount + 1));
    }

    [Test]
    public void FighterHistory_TitanCombinedModifierPublishesOncePerStartedAttempt()
    {
        var c = StartMatch("Titan", "Titan");
        var owner = BeginTurn(c);
        var target = c.Match.GetOpponent(owner.PlayerId);
        PrepareEnergy(c, owner, 3);
        var selection = PrepareSequence(c, owner, 1, AttackTier.Tier1);
        EnterAttackPhase(c);
        var session = Declare(c, selection);
        Assert.That(FighterAbilityHistory(c), Is.Empty);
        var execution = BeginAttempt(c, session, 0);
        var atStart = FighterAbilityHistory(c);
        FinishAttempt(c, session, execution);
        Assert.That(execution.CostAuthorization.Cost.FighterCostModifier, Is.EqualTo(1));
        AssertFighterAbilityEvent(c, atStart.Single(), owner,
            FighterAbilityType.IncreasedDamageAndCost, execution.Context.Card, target);
        Assert.That(FighterAbilityHistory(c).Length, Is.EqualTo(1));
    }

    [Test]
    public void FighterHistory_CreaturePublishesOnlyCommittedSubstitution()
    {
        var c = StartMatch("Creature", "Creature");
        var owner = BeginTurn(c);
        var target = c.Match.GetOpponent(owner.PlayerId);
        var original = PrepareSequence(c, owner, 0, AttackTier.Tier1, AttackTier.Tier2);
        int first = original.Selections[0].CardInstanceId;
        int second = original.Selections[1].CardInstanceId;
        ConfigureEnumerationAttack(c, first, AttackTier.Tier1);
        ConfigureEnumerationAttack(c, second, AttackTier.Tier1);
        var selected = new AttackSequenceSelection(new[]
        {
            new AttackSelection(first, AttackTier.Tier1),
            new AttackSelection(second, AttackTier.Tier2, true)
        });
        EnterAttackPhase(c);
        Assert.That(owner.AbilityResolver.CanResolveAttackTierSubstitution(), Is.True);
        var session = Declare(c, selected);
        var execution1 = BeginAttempt(c, session, 0);
        FinishAttempt(c, session, execution1);
        var before = FighterAbilityHistory(c);
        var execution2 = BeginAttempt(c, session, 1);
        FinishAttempt(c, session, execution2);
        Assert.That(before, Is.Empty);
        Assert.That(execution2.TierSubstitutionAuthorized, Is.True);
        AssertFighterAbilityEvent(c, FighterAbilityHistory(c).Single(), owner,
            FighterAbilityType.AttackTierSubstitution, execution2.Context.Card, target);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void FighterHistory_GigatrossKickPublishesOnlyWithActualAccuracyRoll(bool roll)
    {
        var c = StartMatch("Gigatross", "Gigatross");
        var owner = BeginTurn(c);
        var target = c.Match.GetOpponent(owner.PlayerId);
        var selected = PrepareSequence(c, owner, 0, AttackTier.Tier1);
        var card = c.ZoneManager.GetCard(selected.Selections[0].CardInstanceId);
        var definition = new SerializedObject(card.Definition);
        definition.FindProperty("classification").intValue = (int)AttackClassification.Kick;
        definition.FindProperty("accuracy").intValue = roll ? 3 : 0;
        definition.ApplyModifiedPropertiesWithoutUndo();
        EnterAttackPhase(c);
        var session = Declare(c, selected);
        var execution = BeginAttempt(c, session, 0);
        FinishAttempt(c, session, execution);
        Assert.That(execution.Accuracy.WasRolled, Is.EqualTo(roll));
        Assert.That(FighterAbilityHistory(c).Length, Is.EqualTo(roll ? 1 : 0));
        if (roll)
            AssertFighterAbilityEvent(c, FighterAbilityHistory(c).Single(), owner,
                FighterAbilityType.IncreasedKickAccuracy, card, target);
    }

    [TestCase(0, true, false)]
    [TestCase(1, true, true)]
    [TestCase(1, false, false)]
    public void FighterHistory_NeteruPublishesOnlyActualPositiveCostPreservation(
        int cost, bool evade, bool expected)
    {
        var c = StartMatch("Neteru", "Neteru");
        var owner = BeginTurn(c);
        PrepareEnergy(c, owner, 2);
        var selected = PrepareSequence(c, owner, cost, AttackTier.Tier1);
        EnterAttackPhase(c);
        var session = Declare(c, selected);
        var execution = BeginAttempt(c, session, 0);
        var contact = c.ResolveAttackContact(session, execution,
            defenseReaction: evade ? AttackDefenseReaction.Evade : AttackDefenseReaction.None);
        Assert.That(contact.Success, Is.True);
        var attack = contact.OperationResult.Value.Attack;
        Assert.That(c.FinalizeAttackAttempt(session, attack).Success, Is.True);
        Assert.That(attack.EnergyPreserved, Is.EqualTo(expected));
        Assert.That(FighterAbilityHistory(c).Length, Is.EqualTo(expected ? 1 : 0));
        if (expected)
            AssertFighterAbilityEvent(c, FighterAbilityHistory(c).Single(), owner,
                FighterAbilityType.PreserveEnergyOnMiss, execution.Context.Card);
    }
}

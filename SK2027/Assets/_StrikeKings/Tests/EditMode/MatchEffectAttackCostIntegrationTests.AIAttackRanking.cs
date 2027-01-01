using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;
using UnityEditor;

public partial class MatchEffectAttackCostIntegrationTests
{
    private static void ConfigureRankingAttack(MatchController controller, int cardId,
        AttackTier tier, int accuracy, int damage, int cost = 0)
    {
        ConfigureEnumerationAttack(controller, cardId, tier, cost);
        var definition = new SerializedObject(controller.ZoneManager.GetCard(cardId).Definition);
        definition.FindProperty("accuracy").intValue = accuracy;
        definition.FindProperty("damage").intValue = damage;
        definition.ApplyModifiedPropertiesWithoutUndo();
    }

    [Test]
    public void AIAttackRanking_EasyChoosesHigherExpectedDamageRatherThanOfferOrder()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog, difficulty: AIDifficulty.Easy);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        ClearEnumerationHand(controller, owner);
        var sequence = PrepareSequence(controller, owner, 0, AttackTier.Tier1, AttackTier.Tier2);
        int weak = sequence.Selections[0].CardInstanceId;
        int strong = sequence.Selections[1].CardInstanceId;
        ConfigureRankingAttack(controller, weak, AttackTier.Tier1, 5, 6);
        ConfigureRankingAttack(controller, strong, AttackTier.Tier2, 0, 10);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var snapshot = CaptureParticipantDecision(processor, owner.PlayerId);
        var profile = AIDifficultyProfile.GetDefault(AIDifficulty.Easy);
        var engine = new AIDecisionEngine();
        var offered = snapshot.LegalActions.Commands;
        var selected = engine.Select(snapshot, profile, offered);
        Assert.That(selected.Type, Is.EqualTo(GameCommandType.DeclareAttackSequence));
        Assert.That(selected.AttackSequence.Count, Is.EqualTo(1));
        Assert.That(selected.AttackSequence.Selections[0].CardInstanceId, Is.EqualTo(strong));
        var scored = engine.Evaluate(snapshot, profile, offered);
        var weakScore = scored.Single(x => x.Command.Type == GameCommandType.DeclareAttackSequence &&
            x.Command.AttackSequence.Selections[0].CardInstanceId == weak);
        Assert.That(weakScore.Total, Is.EqualTo(420m));
        Assert.That(scored.Single(x => x.Command == selected).Total, Is.EqualTo(500m));
        Assert.That(engine.Select(snapshot, profile, offered.Reverse().ToArray()), Is.SameAs(selected));
        Assert.That(new AIPlayerController(owner.PlayerId, processor.MatchId, profile)
            .SelectCommand(snapshot), Is.SameAs(selected));
        Assert.That(owner.HandCount, Is.EqualTo(2));
        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);
    }

    [Test]
    public void AIAttackRanking_HardCannotScoreOrSelectOverBudgetSequence()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog, difficulty: AIDifficulty.Hard);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        ClearEnumerationHand(controller, owner);
        var sequence = PrepareSequence(controller, owner, 0, AttackTier.Tier1, AttackTier.Tier2);
        int first = sequence.Selections[0].CardInstanceId;
        int next = sequence.Selections[1].CardInstanceId;
        PrepareEnergy(controller, owner, 1);
        int energy = owner.Energy.AvailableEnergy;
        ConfigureRankingAttack(controller, first, AttackTier.Tier1, 0, 10, energy);
        ConfigureRankingAttack(controller, next, AttackTier.Tier2, 0, 20, energy);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var snapshot = CaptureParticipantDecision(processor, owner.PlayerId);
        var profile = AIDifficultyProfile.GetDefault(AIDifficulty.Hard);
        var attacks = EnumerationAttacks(snapshot.LegalActions);
        Assert.That(attacks.Length, Is.EqualTo(2));
        Assert.That(attacks.All(x => x.AttackSequence.Count == 1), Is.True);
        var single = attacks.First();
        var pair = GameCommand.DeclareAttackSequence(Guid.NewGuid(), owner.PlayerId,
            snapshot.Context, controller.Match.GetOpponent(owner.PlayerId).PlayerId, sequence);
        var engine = new AIDecisionEngine();
        var ranked = engine.Evaluate(snapshot, profile, new[] { pair, single });
        Assert.That(ranked.Count, Is.EqualTo(1));
        Assert.That(ranked[0].Command, Is.SameAs(single));
        Assert.That(ranked[0].Score.Risk, Is.Zero);
        Assert.That(engine.Select(snapshot, profile, new[] { pair, single }), Is.SameAs(single));
        Assert.That(engine.Select(snapshot, profile, new[] { pair }), Is.Null);
        Assert.That(owner.Energy.AvailableEnergy, Is.EqualTo(energy));
        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);
    }

    [Test]
    public void AIAttackRanking_DefaultScoresMatchProjectedFlowCostAndPreserveSnapshot()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog, difficulty: AIDifficulty.Hard);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        ClearEnumerationHand(controller, owner);
        var sequence = PrepareSequence(controller, owner, 0, AttackTier.Tier1);
        ConfigureRankingAttack(controller, sequence.Selections[0].CardInstanceId, AttackTier.Tier1, 0, 10, 1);
        PrepareActualSpecialCard(controller, owner, SpecialType.Flow);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        SubmitProcessorAction(processor, owner.PlayerId, GameCommandType.ClaimReaction, 103d);
        SubmitProcessorAction(processor, owner.PlayerId, GameCommandType.SelectReactionChoice, 104d);
        Assert.That(processor.RefreshDecision(105d), Is.True);
        var snapshot = CaptureParticipantDecision(processor, owner.PlayerId);
        var profile = AIDifficultyProfile.GetDefault(AIDifficulty.Hard);
        var effect = owner.Effects.ActiveSpecial;
        int energy = owner.Energy.AvailableEnergy;
        int[] hand = GetHandIds(owner);
        int[] deck = GetOrderedDeckIds(owner);
        var engine = new AIDecisionEngine();
        var scores = engine.Evaluate(snapshot, profile, snapshot.LegalActions.Commands);
        var attack = scores.Single(x => x.Command.Type == GameCommandType.DeclareAttackSequence);
        Assert.That(attack.Score.BasePreference, Is.EqualTo(500));
        Assert.That(attack.Score.Energy, Is.Zero);
        Assert.That(attack.Score.Risk, Is.Zero);
        Assert.That(engine.Select(snapshot, profile, snapshot.LegalActions.Commands), Is.SameAs(attack.Command));
        Assert.That(engine.Evaluate(snapshot, profile, snapshot.LegalActions.Commands)
            .Select(x => x.Total), Is.EqualTo(scores.Select(x => x.Total)));
        Assert.That(owner.Effects.ActiveSpecial, Is.SameAs(effect));
        Assert.That(owner.Energy.AvailableEnergy, Is.EqualTo(energy));
        Assert.That(GetHandIds(owner), Is.EqualTo(hand));
        Assert.That(GetOrderedDeckIds(owner), Is.EqualTo(deck));
        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);
    }

    [Test]
    public void AIAttackRanking_DefaultSubsetRejectsFabricatedAndOldCommands()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        ClearEnumerationHand(controller, owner);
        var sequence = PrepareSequence(controller, owner, 0, AttackTier.Tier1);
        ConfigureRankingAttack(controller, sequence.Selections[0].CardInstanceId, AttackTier.Tier1, 0, 10);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var old = CaptureParticipantDecision(processor, owner.PlayerId);
        var snapshot = CaptureParticipantDecision(processor, owner.PlayerId);
        var profile = AIDifficultyProfile.GetDefault(AIDifficulty.Easy);
        var original = EnumerationAttacks(snapshot.LegalActions).Single();
        var stale = EnumerationAttacks(old.LegalActions).Single();
        var fake = GameCommand.DeclareAttackSequence(original.CommandId, owner.PlayerId,
            snapshot.Context, controller.Match.GetOpponent(owner.PlayerId).PlayerId, original.AttackSequence);
        var engine = new AIDecisionEngine();
        Assert.That(engine.Select(snapshot, profile, new[] { fake, stale }), Is.Null);
        var result = engine.Evaluate(snapshot, profile, new[] { fake, stale, original, original });
        Assert.That(result.Count, Is.EqualTo(1));
        Assert.That(result[0].Command, Is.SameAs(original));
    }
}

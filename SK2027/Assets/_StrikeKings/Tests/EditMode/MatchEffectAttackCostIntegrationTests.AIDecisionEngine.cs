using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    [TestCase(AIDifficulty.Easy, 1170)]
    [TestCase(AIDifficulty.Medium, 1345)]
    [TestCase(AIDifficulty.Hard, 1500)]
    public void AIDecisionScore_UsesAllFourApprovedWeights(AIDifficulty difficulty, int hundredths)
    {
        var profile = AIDifficultyProfile.GetDefault(difficulty);
        var score = new AIDecisionScore(10, energy: 4, special: -2, reaction: 6, risk: 3);
        Assert.That(score.BasePreference, Is.EqualTo(10));
        Assert.That(score.Energy, Is.EqualTo(4));
        Assert.That(score.Special, Is.EqualTo(-2));
        Assert.That(score.Reaction, Is.EqualTo(6));
        Assert.That(score.Risk, Is.EqualTo(3));
        Assert.That(score.Total(profile), Is.EqualTo(hundredths / 100m));
    }

    [Test]
    public void AIDecisionScore_ZeroWeightsNegativeTotalsAndLargeValues()
    {
        var zero = new AIDifficultyProfile(AIDifficulty.Hard, 3, 3, 0, 0, 0, 0);
        Assert.That(new AIDecisionScore(-9, 400, 600, -500, 100).Total(zero), Is.EqualTo(-9m));
        Assert.Throws<ArgumentOutOfRangeException>(() => new AIDecisionScore(0, risk: -1));
        Assert.Throws<ArgumentNullException>(() => new AIDecisionScore(0).Total(null));

        int max = int.MaxValue;
        var large = new AIDifficultyProfile(AIDifficulty.Hard, 3, 3, max, max, max, max);
        var score = new AIDecisionScore(max, max, max, max, 0);
        Assert.That(score.Total(large), Is.EqualTo(max + 3m * max * max / 100m));
        Assert.That(new AIDecisionScore(0, int.MinValue, 0, 0, max).Total(large),
            Is.EqualTo(((decimal)int.MinValue * max - (decimal)max * max) / 100m));
    }

    [TestCase(AIDifficulty.Easy, 1)]
    [TestCase(AIDifficulty.Medium, 2)]
    [TestCase(AIDifficulty.Hard, 3)]
    public void AIDecisionEngine_DefaultRankingAndProfileCap(AIDifficulty difficulty, int cap)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog, difficulty: difficulty);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        ClearEnumerationHand(controller, owner);
        var preparation = PrepareSequence(controller, owner, 0,
            AttackTier.Tier1, AttackTier.Tier2, AttackTier.Tier3);
        ConfigureEnumerationAttack(controller, preparation.Selections[0].CardInstanceId, AttackTier.Tier1);
        ConfigureEnumerationAttack(controller, preparation.Selections[1].CardInstanceId, AttackTier.Tier2);
        ConfigureEnumerationAttack(controller, preparation.Selections[2].CardInstanceId, AttackTier.Tier3);
        var processor = controller.ParticipantCommands;
        int id = owner.PlayerId;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var decision = CaptureParticipantDecision(processor, id);
        var profile = AIDifficultyProfile.GetDefault(difficulty);
        var engine = new AIDecisionEngine();
        var full = decision.LegalActions.Commands;
        var permitted = full.Where(c => c.Type != GameCommandType.DeclareAttackSequence ||
            c.AttackSequence.Count <= cap).ToArray();
        var scored = engine.Evaluate(decision, profile, full);
        Assert.That(scored.Count, Is.EqualTo(permitted.Length));
        Assert.That(scored.Select(x => x.Command), Is.EqualTo(permitted));
        Assert.That(scored.All(x => x.Score.Special == 0 &&
            x.Score.Reaction == 0 && x.Score.Risk == 0), Is.True);
        var expected = scored.OrderByDescending(x => x.Total).First().Command;
        Assert.That(engine.Select(decision, profile, full), Is.SameAs(expected));
        Assert.That(engine.Select(decision, profile, full).AttackSequence.Count, Is.LessThanOrEqualTo(cap));
        var ai = new AIPlayerController(id, processor.MatchId, profile);
        Assert.That(ai.SelectCommand(decision), Is.SameAs(expected));
        Assert.That(full.Where(x => x.Type == GameCommandType.DeclareAttackSequence)
            .Max(x => x.AttackSequence.Count), Is.EqualTo(3));
        Assert.That(owner.HandCount, Is.EqualTo(3));
        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);
    }

    [Test]
    public void AIDecisionEngine_WeightedContributionsCanChangeChoiceWithoutChangingLegality()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        ClearEnumerationHand(controller, owner);
        var attack = PrepareSequence(controller, owner, 0, AttackTier.Tier1);
        ConfigureEnumerationAttack(controller, attack.Selections[0].CardInstanceId, AttackTier.Tier1);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var decision = CaptureParticipantDecision(processor, owner.PlayerId);
        var offered = decision.LegalActions.Commands;
        var engine = new AIDecisionEngine((d, p, command) =>
        {
            Assert.That(d, Is.SameAs(decision));
            return command.Type == GameCommandType.DeclareAttackSequence
                ? new AIDecisionScore(20, risk: 30)
                : new AIDecisionScore(0);
        });

        var easy = AIDifficultyProfile.GetDefault(AIDifficulty.Easy);
        var hard = AIDifficultyProfile.GetDefault(AIDifficulty.Hard);
        Assert.That(engine.Select(decision, easy, offered).Type, Is.EqualTo(GameCommandType.DeclareAttackSequence));
        Assert.That(engine.Select(decision, hard, offered).Type, Is.EqualTo(GameCommandType.CompleteAttackPhase));
        Assert.That(engine.Evaluate(decision, easy, offered).Single(x =>
            x.Command.Type == GameCommandType.DeclareAttackSequence).Total, Is.EqualTo(14m));
        Assert.That(engine.Evaluate(decision, hard, offered).Single(x =>
            x.Command.Type == GameCommandType.DeclareAttackSequence).Total, Is.EqualTo(-10m));
        var ai = new AIPlayerController(owner.PlayerId, processor.MatchId, hard, engine.Select);
        Assert.That(ai.SelectCommand(decision).Type, Is.EqualTo(GameCommandType.CompleteAttackPhase));
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Attack));
        Assert.That(owner.HandCount, Is.EqualTo(1));
    }

    [Test]
    public void AIDecisionEngine_TiesUseAuthorityOrderAndNeverFabricatedOrExcludedCommands()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        ClearEnumerationHand(controller, owner);
        var attack = PrepareSequence(controller, owner, 0, AttackTier.Tier1);
        ConfigureEnumerationAttack(controller, attack.Selections[0].CardInstanceId, AttackTier.Tier1);
        var processor = controller.ParticipantCommands;
        int id = owner.PlayerId;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var first = CaptureParticipantDecision(processor, id);
        var offered = first.LegalActions.Commands;
        var valid = offered.First();
        var last = offered.Last();
        Assert.That(valid, Is.Not.SameAs(last));
        var fake = GameCommand.CreateTurnAction(last.CommandId, id, first.Context,
            GameCommandType.CompleteAttackPhase);
        var opponent = controller.Match.GetOpponent(id);
        var foreign = GameCommand.CreateTurnAction(Guid.NewGuid(), opponent.PlayerId,
            first.Context, GameCommandType.CompleteAttackPhase);
        var profile = AIDifficultyProfile.GetDefault(AIDifficulty.Easy);
        int calls = 0;
        var engine = new AIDecisionEngine((d, p, command) =>
        {
            calls++;
            return new AIDecisionScore(-10);
        });

        var input = new[] { last, fake, foreign, valid, last, null };
        var scored = engine.Evaluate(first, profile, input);
        Assert.That(scored.Select(x => x.Command), Is.EqualTo(new[] { valid, last }));
        Assert.That(calls, Is.EqualTo(2));
        Assert.Throws<NotSupportedException>(() => ((IList<AIScoredDecision>)scored).Clear());
        Assert.That(engine.Select(first, profile, input), Is.SameAs(valid));
        Assert.That(engine.Select(first, profile, new[] { last }), Is.SameAs(last));
        Assert.That(engine.Select(first, profile, new[] { fake, foreign }), Is.Null);
        Assert.That(engine.Select(first, profile, Array.Empty<GameCommand>()), Is.Null);

        var fresh = CaptureParticipantDecision(processor, id);
        Assert.That(fresh.Context, Is.EqualTo(first.Context));
        Assert.That(engine.Select(fresh, profile, input), Is.Null);
        var freshChosen = engine.Select(fresh, profile, fresh.LegalActions.Commands.Reverse().ToArray());
        Assert.That(freshChosen, Is.SameAs(fresh.LegalActions.Commands.First()));
        Assert.That(freshChosen.CommandId, Is.Not.EqualTo(valid.CommandId));
        Assert.That(freshChosen.Type, Is.EqualTo(valid.Type));
    }

    [Test]
    public void AIDecisionEngine_NullInputsReturnNoDecision()
    {
        var engine = new AIDecisionEngine();
        var profile = AIDifficultyProfile.GetDefault(AIDifficulty.Medium);
        Assert.That(engine.Evaluate(null, profile, Array.Empty<GameCommand>()), Is.Empty);
        Assert.That(engine.Select(null, profile, Array.Empty<GameCommand>()), Is.Null);
    }

    [TestCase(0)]
    [TestCase(2)]
    public void AIDecisionEngine_MaterializesExactlyOneCompactCleanupCandidate(int excess)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        int id = owner.PlayerId;
        var processor = controller.ParticipantCommands;
        var profile = AIDifficultyProfile.GetDefault(AIDifficulty.Medium);
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var attack = CaptureParticipantDecision(processor, id);
        var pass = attack.LegalActions.Commands.Single(c => c.Type == GameCommandType.CompleteAttackPhase);
        Assert.That(processor.Submit(id, pass, 102d).Success, Is.True);
        ClearEnumerationHand(controller, owner);
        int count = owner.HandLimit + excess;
        var cards = owner.GetCardsInZone(CardZone.DrawPile)
            .Where(c => c.CardType != CardType.Special).Take(count).ToArray();
        Assert.That(cards.Length, Is.EqualTo(count));
        foreach (var card in cards)
            Assert.That(controller.ZoneManager.TryTransferCard(card.InstanceId, CardZone.DrawPile, CardZone.Hand), Is.True);
        Assert.That(processor.RefreshDecision(103d), Is.True);
        var exchange = CaptureParticipantDecision(processor, id);
        var engine = new AIDecisionEngine();
        var skip = engine.Select(exchange, profile, exchange.LegalActions.Commands);
        Assert.That(skip.Type, Is.EqualTo(GameCommandType.ResolveCleanupExchange));
        Assert.That(skip.CardInstanceId, Is.Null);
        Assert.That(processor.Submit(id, skip, 103d).Success, Is.True);
        Assert.That(processor.RefreshDecision(104d), Is.True);
        var cleanup = CaptureParticipantDecision(processor, id);
        Assert.That(cleanup.LegalActions.RequiredCleanupDiscardCount, Is.EqualTo(excess));
        var expected = cleanup.LegalActions.EligibleMandatoryCleanupCardIds.Take(excess).ToArray();
        var scored = engine.Evaluate(cleanup, profile, cleanup.LegalActions.Commands);
        var compact = scored.Single(x => x.Command.Type == GameCommandType.ResolveMandatoryCleanup);
        Assert.That(compact.Command.CleanupCardInstanceIds, Is.EqualTo(expected));
        Assert.That(compact.Total, Is.EqualTo(550m));
        Assert.That(owner.HandCount, Is.EqualTo(count));
        var ai = new AIPlayerController(id, processor.MatchId, profile);
        var command = ai.SelectCommand(cleanup);
        Assert.That(command.CleanupCardInstanceIds, Is.EqualTo(expected));
        Assert.That(command.CommandId, Is.Not.EqualTo(compact.Command.CommandId));
        Assert.That(processor.Submit(id, command, 104d).Success, Is.True);
        Assert.That(owner.HandCount, Is.EqualTo(owner.HandLimit));
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.End));
    }

    [Test]
    public void AIDecisionEngine_ClaimScoringCannotReadConcealedCardsOrInventChoice()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        var flow = PrepareActualSpecialCard(controller, owner, SpecialType.Flow);
        int id = owner.PlayerId;
        var processor = controller.ParticipantCommands;
        var profile = AIDifficultyProfile.GetDefault(AIDifficulty.Hard);
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var available = CaptureParticipantDecision(processor, id);
        Assert.That(available.Reaction.State, Is.EqualTo(ReactionWindowState.Available));
        var fake = GameCommand.SelectReactionChoice(Guid.NewGuid(), id, available.Context,
            available.Reaction.WindowId, new ReactionChoice(flow.InstanceId, FightOrFlightChoice.None));
        var engine = new AIDecisionEngine((d, p, c) =>
        {
            Assert.That(d.PrivateCardsVisible, Is.False);
            Assert.That(d.OwnHand, Is.Empty);
            Assert.That(d.FindOwnCard(flow.InstanceId), Is.Null);
            Assert.That(c.SelectedReactionChoice, Is.Null);
            return new AIDecisionScore(c.Type == GameCommandType.ClaimReaction ? 1 : 0);
        });

        var candidates = available.LegalActions.Commands.Concat(new[] { fake }).ToArray();
        var scored = engine.Evaluate(available, profile, candidates);
        Assert.That(scored.Select(x => x.Command), Is.EqualTo(available.LegalActions.Commands));
        var claim = engine.Select(available, profile, candidates);
        Assert.That(claim.Type, Is.EqualTo(GameCommandType.ClaimReaction));
        Assert.That(controller.ZoneManager.GetZone(flow.InstanceId), Is.EqualTo(CardZone.Hand));
        Assert.That(processor.Submit(id, claim, 103d).Success, Is.True);
        var claimed = CaptureParticipantDecision(processor, id);
        Assert.That(claimed.PrivateCardsVisible, Is.True);
        Assert.That(claimed.FindOwnCard(flow.InstanceId), Is.Not.Null);
        var defaultEngine = new AIDecisionEngine();
        var claimScore = defaultEngine.Evaluate(available, profile, available.LegalActions.Commands)
            .Single(x => x.Command.Type == GameCommandType.ClaimReaction);
        Assert.That(claimScore.Score.Special, Is.Zero);
        Assert.That(claimScore.Score.Reaction, Is.EqualTo(10));
        var choice = defaultEngine.Select(claimed, profile, claimed.LegalActions.Commands);
        var choiceScore = defaultEngine.Evaluate(claimed, profile, claimed.LegalActions.Commands)
            .Single(x => x.Command == choice);
        Assert.That(choiceScore.Score.Special, Is.GreaterThan(20));
        Assert.That(choiceScore.Score.Reaction, Is.EqualTo(10));
        Assert.That(choice.Type, Is.EqualTo(GameCommandType.SelectReactionChoice));
        Assert.That(choice.SelectedReactionChoice.Value.CardInstanceId, Is.EqualTo(flow.InstanceId));
        Assert.That(processor.Submit(id, choice, 1000d).Success, Is.True);
    }
}

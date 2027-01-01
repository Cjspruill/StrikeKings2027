using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    [TestCase(AIDifficulty.Easy, 1, 1, 25, 25, 30, 20)]
    [TestCase(AIDifficulty.Medium, 2, 2, 60, 60, 65, 55)]
    [TestCase(AIDifficulty.Hard, 3, 3, 100, 100, 100, 100)]
    public void AIProfile_ApprovedDefaults(AIDifficulty difficulty, int count, int depth,
        int energy, int special, int reaction, int risk)
    {
        var profile = AIDifficultyProfile.GetDefault(difficulty);
        Assert.That(profile.Difficulty, Is.EqualTo(difficulty));
        Assert.That(profile.MaximumCommittedOrdinaryAttacks, Is.EqualTo(count));
        Assert.That(profile.PlanningDepth, Is.EqualTo(depth));
        Assert.That(profile.EnergyManagementWeight, Is.EqualTo(energy));
        Assert.That(profile.SpecialEvaluationWeight, Is.EqualTo(special));
        Assert.That(profile.ReactionEvaluationWeight, Is.EqualTo(reaction));
        Assert.That(profile.RiskEvaluationWeight, Is.EqualTo(risk));
        Assert.That(AIDifficultyProfile.GetDefault(difficulty), Is.SameAs(profile));
    }

    [Test]
    public void AIProfile_ValidatesConfigurationWithoutChangingDefaults()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            AIDifficultyProfile.GetDefault(AIDifficulty.None));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            AIDifficultyProfile.GetDefault((AIDifficulty)99));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new AIDifficultyProfile(AIDifficulty.Easy, 2, 1, 25, 25, 30, 20));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new AIDifficultyProfile(AIDifficulty.Medium, 3, 2, 60, 60, 65, 55));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new AIDifficultyProfile(AIDifficulty.Hard, 4, 3, 100, 100, 100, 100));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new AIDifficultyProfile(AIDifficulty.Hard, 0, 3, 100, 100, 100, 100));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new AIDifficultyProfile(AIDifficulty.Hard, 3, 0, 100, 100, 100, 100));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new AIDifficultyProfile(AIDifficulty.Hard, 3, 3, -1, 100, 100, 100));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new AIDifficultyProfile(AIDifficulty.Hard, 3, 3, 100, -1, 100, 100));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new AIDifficultyProfile(AIDifficulty.Hard, 3, 3, 100, 100, -1, 100));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new AIDifficultyProfile(AIDifficulty.Hard, 3, 3, 100, 100, 100, -1));

        var custom = new AIDifficultyProfile(AIDifficulty.Hard, 2, 4, 120, 0, 90, 10);
        Assert.That(custom.MaximumCommittedOrdinaryAttacks, Is.EqualTo(2));
        Assert.That(custom.PlanningDepth, Is.EqualTo(4));
        Assert.That(custom.EnergyManagementWeight, Is.EqualTo(120));
        Assert.That(custom.SpecialEvaluationWeight, Is.Zero);
        Assert.That(AIDifficultyProfile.GetDefault(AIDifficulty.Hard)
            .MaximumCommittedOrdinaryAttacks, Is.EqualTo(3));
    }

    [Test]
    public void AIController_RequiresParticipantMatchAndProfile()
    {
        var profile = AIDifficultyProfile.GetDefault(AIDifficulty.Easy);
        var match = Guid.NewGuid();
        Assert.Throws<ArgumentOutOfRangeException>(() => new AIPlayerController(-1, match, profile));
        Assert.Throws<ArgumentException>(() => new AIPlayerController(0, Guid.Empty, profile));
        Assert.Throws<ArgumentNullException>(() => new AIPlayerController(0, match, null));
        var ai = new AIPlayerController(0, match, profile);
        IPlayerController common = ai;
        Assert.That(common.PlayerId, Is.Zero);
        Assert.That(ai.MatchId, Is.EqualTo(match));
        Assert.That(ai.Profile, Is.SameAs(profile));
        Assert.That(common.SelectCommand(null), Is.Null);
    }

    [Test]
    public void AIController_OnlySelectsAndHostAloneExecutesWithFreshRetry()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        ClearSchedulingFixtureHandSpecials(controller);
        var owner = controller.ActivePlayer;
        int id = owner.PlayerId;
        var processor = controller.ParticipantCommands;
        var ai = new AIPlayerController(id, processor.MatchId,
            AIDifficultyProfile.GetDefault(AIDifficulty.Easy));

        Assert.That(processor.RefreshDecision(100d), Is.True);
        var first = CaptureParticipantDecision(processor, id);
        int[] hand = GetHandIds(owner);
        int[] deck = GetOrderedDeckIds(owner);
        var command = ai.SelectCommand(first);
        Assert.That(command, Is.SameAs(first.LegalActions.Commands.Single()));
        Assert.That(command.Type, Is.EqualTo(GameCommandType.BeginDraw));
        Assert.That(ai.SelectCommand(first), Is.Null);
        Assert.That(GetHandIds(owner), Is.EqualTo(hand));
        Assert.That(GetOrderedDeckIds(owner), Is.EqualTo(deck));
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.BeginDraw));

        Assert.That(processor.Submit(id, command, double.NaN).Outcome,
            Is.EqualTo(CommandProcessingOutcome.ClockOrSchedulerRejected));
        var refreshed = CaptureParticipantDecision(processor, id);
        Assert.That(refreshed.Context, Is.EqualTo(first.Context));
        var retry = ai.SelectCommand(refreshed);
        Assert.That(retry, Is.SameAs(refreshed.LegalActions.Commands.Single()));
        Assert.That(retry.CommandId, Is.Not.EqualTo(command.CommandId));
        Assert.That(ai.SelectCommand(first), Is.Null);
        Assert.That(processor.Submit(id, retry, 100d).Success, Is.True);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.EnergyPlacement));
        Assert.That(processor.Submit(id, retry, 101d).Outcome,
            Is.EqualTo(CommandProcessingOutcome.DuplicateCommand));
        ClearSchedulingFixtureHandSpecials(controller);
        Assert.That(processor.RefreshDecision(101d), Is.True);
        var next = CaptureParticipantDecision(processor, id);
        Assert.That(next.Context.DecisionVersion, Is.GreaterThan(first.Context.DecisionVersion));
        Assert.That(ai.SelectCommand(next), Is.Not.Null);
        Assert.That(ai.SelectCommand(first), Is.Null);
    }

    [Test]
    public void AIController_ForeignSnapshotsNeverReachPolicy()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        ClearSchedulingFixtureHandSpecials(controller);
        int id = controller.ActivePlayer.PlayerId;
        int other = controller.Match.GetOpponent(id).PlayerId;
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(100d), Is.True);
        var decision = CaptureParticipantDecision(processor, id);
        var profile = AIDifficultyProfile.GetDefault(AIDifficulty.Medium);
        int calls = 0;
        GameCommand Choose(PlayerDecisionSnapshot d, AIDifficultyProfile p,
            IReadOnlyList<GameCommand> offered)
        {
            calls++;
            return offered[0];
        }

        var wrongPlayer = new AIPlayerController(other, processor.MatchId, profile, Choose);
        var wrongMatch = new AIPlayerController(id, Guid.NewGuid(), profile, Choose);
        Assert.That(wrongPlayer.SelectCommand(decision), Is.Null);
        Assert.That(wrongMatch.SelectCommand(decision), Is.Null);
        Assert.That(calls, Is.Zero);
        var right = new AIPlayerController(id, processor.MatchId, profile, Choose);
        Assert.That(right.SelectCommand(decision), Is.Not.Null);
        Assert.That(calls, Is.EqualTo(1));
        Assert.That(right.SelectCommand(decision), Is.Null);
        Assert.That(calls, Is.EqualTo(1));
    }

    [Test]
    public void AIController_RejectsFabricatedActionAndReentrantSelection()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        ClearSchedulingFixtureHandSpecials(controller);
        int id = controller.ActivePlayer.PlayerId;
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(100d), Is.True);
        var decision = CaptureParticipantDecision(processor, id);
        var profile = AIDifficultyProfile.GetDefault(AIDifficulty.Easy);
        var fabricated = new AIPlayerController(id, processor.MatchId, profile,
            (d, p, offered) => GameCommand.CreateTurnAction(Guid.NewGuid(), id, d.Context,
                GameCommandType.BeginDraw));
        Assert.That(fabricated.SelectCommand(decision), Is.Null);
        AIPlayerController nested = null;
        nested = new AIPlayerController(id, processor.MatchId, profile, (d, p, offered) =>
        {
            Assert.That(nested.SelectCommand(d), Is.Null);
            Assert.That(p, Is.SameAs(profile));
            Assert.Throws<NotSupportedException>(() => ((IList<GameCommand>)offered).Clear());
            return offered.Single();
        });
        Assert.That(nested.SelectCommand(decision), Is.SameAs(decision.LegalActions.Commands.Single()));
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.BeginDraw));
    }

    [TestCase(AIDifficulty.Easy, 1)]
    [TestCase(AIDifficulty.Medium, 2)]
    [TestCase(AIDifficulty.Hard, 3)]
    public void AIController_CapsTotalCommittedCardsNotLinks(AIDifficulty difficulty, int cap)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog, difficulty: difficulty);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        ClearEnumerationHand(controller, owner);
        var preparation = PrepareSequence(controller, owner, 0,
            AttackTier.Tier1, AttackTier.Tier2, AttackTier.Tier3);
        int a = preparation.Selections[0].CardInstanceId;
        int b = preparation.Selections[1].CardInstanceId;
        int c = preparation.Selections[2].CardInstanceId;
        ConfigureEnumerationAttack(controller, a, AttackTier.Tier1);
        ConfigureEnumerationAttack(controller, b, AttackTier.Tier1);
        ConfigureEnumerationAttack(controller, c, AttackTier.Tier3);

        var processor = controller.ParticipantCommands;
        int id = owner.PlayerId;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var decision = CaptureParticipantDecision(processor, id);
        // Legal but non-linking: same tier twice, then a skipped tier.
        var nonLinking = EnumerationAttacks(decision.LegalActions).Single(command =>
            command.AttackSequence.Selections.Select(x => x.CardInstanceId)
                .SequenceEqual(new[] { a, b, c }));
        var reverse = GameCommand.DeclareAttackSequence(Guid.NewGuid(), id,
            decision.Context, controller.Match.GetOpponent(id).PlayerId,
            new AttackSequenceSelection(new[]
            {
                new AttackSelection(c, AttackTier.Tier3),
                new AttackSelection(b, AttackTier.Tier1),
                new AttackSelection(a, AttackTier.Tier1)
            }));
        Assert.That(EnumerationAttacks(decision.LegalActions).Max(x => x.AttackSequence.Count),
            Is.EqualTo(3));

        var profile = AIDifficultyProfile.GetDefault(difficulty);
        var ai = new AIPlayerController(id, processor.MatchId, profile, (d, p, offered) =>
        {
            Assert.That(offered.Where(x => x.Type == GameCommandType.DeclareAttackSequence)
                .All(x => x.AttackSequence.Count <= cap), Is.True);
            Assert.That(offered.Any(x => x.Type == GameCommandType.CompleteAttackPhase), Is.True);
            Assert.That(offered.Contains(nonLinking), Is.EqualTo(cap == 3));
            Assert.That(offered.Any(x => x.Type == GameCommandType.DeclareAttackSequence &&
                x.AttackSequence.Selections[0].CardInstanceId == c && x.AttackSequence.Count > 1), Is.False);
            return BaselineAIDecisionPolicy.Select(d, p, offered);
        });
        var chosen = ai.SelectCommand(decision);
        Assert.That(chosen.Type, Is.EqualTo(GameCommandType.DeclareAttackSequence));
        Assert.That(chosen.AttackSequence.Count, Is.EqualTo(cap));
        Assert.That(decision.LegalActions.Commands.Contains(chosen), Is.True);
        Assert.That(owner.HandCount, Is.EqualTo(3));
        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);

        var bypass = new AIPlayerController(id, processor.MatchId, profile,
            (d, p, offered) => nonLinking);
        if (cap == 3)
            Assert.That(bypass.SelectCommand(decision), Is.SameAs(nonLinking));
        else
            Assert.That(bypass.SelectCommand(decision), Is.Null);
        var forged = new AIPlayerController(id, processor.MatchId, profile,
            (d, p, offered) => reverse);
        Assert.That(forged.SelectCommand(decision), Is.Null);
        Assert.That(decision.LegalActions.Commands.Contains(nonLinking), Is.True);
    }

    [Test]
    public void AIController_PlacementUsesOfferedCardsThenCompletesPhase()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        ClearSchedulingFixtureHandSpecials(controller);
        var owner = controller.ActivePlayer;
        int id = owner.PlayerId;
        var processor = controller.ParticipantCommands;
        var ai = new AIPlayerController(id, processor.MatchId,
            AIDifficultyProfile.GetDefault(AIDifficulty.Medium));
        Assert.That(processor.RefreshDecision(100d), Is.True);
        Assert.That(processor.Submit(id, ai.SelectCommand(
            CaptureParticipantDecision(processor, id)), 100d).Success, Is.True);

        ClearSchedulingFixtureHandSpecials(controller);
        ClearEnumerationHand(controller, owner);
        var cards = owner.GetCardsInZone(CardZone.DrawPile)
            .Where(c => c.CardType == CardType.Energy).Take(3)
            .OrderBy(c => c.InstanceId).ToArray();
        Assert.That(cards.Length, Is.EqualTo(3));
        foreach (var card in cards)
            Assert.That(controller.ZoneManager.TryTransferCard(
                card.InstanceId, CardZone.DrawPile, CardZone.Hand), Is.True);

        for (int i = 0; i < 2; i++)
        {
            double time = 101d + i;
            Assert.That(processor.RefreshDecision(time), Is.True);
            var decision = CaptureParticipantDecision(processor, id);
            var placed = ai.SelectCommand(decision);
            Assert.That(placed.Type, Is.EqualTo(GameCommandType.PlaceEnergy));
            Assert.That(placed.CardInstanceId, Is.EqualTo(cards[i].InstanceId));
            Assert.That(owner.Energy.AvailableEnergy, Is.EqualTo(i));
            Assert.That(processor.Submit(id, placed, time).Success, Is.True);
        }

        Assert.That(processor.RefreshDecision(103d), Is.True);
        var full = CaptureParticipantDecision(processor, id);
        var complete = ai.SelectCommand(full);
        Assert.That(complete.Type, Is.EqualTo(GameCommandType.CompleteEnergyPhase));
        Assert.That(processor.Submit(id, complete, 103d).Success, Is.True);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Attack));
        Assert.That(owner.Energy.AvailableEnergy, Is.EqualTo(2));
    }

    [Test]
    public void AIController_NowOrNeverIsNotOrdinaryAttackAndNeedsLegalOffer()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        ClearEnumerationHand(controller, owner);
        var card = owner.GetCardsInZone(CardZone.DrawPile)
            .First(item => item.CardType == CardType.NowOrNever);
        Assert.That(controller.ZoneManager.TryTransferCard(
            card.InstanceId, CardZone.DrawPile, CardZone.Hand), Is.True);

        var processor = controller.ParticipantCommands;
        int id = owner.PlayerId;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var profile = AIDifficultyProfile.GetDefault(AIDifficulty.Easy);
        var ai = new AIPlayerController(id, processor.MatchId, profile);
        var before = CaptureParticipantDecision(processor, id);
        Assert.That(ai.SelectCommand(before).Type, Is.EqualTo(GameCommandType.CompleteAttackPhase));
        PrepareEnergy(controller, owner, 2);
        var after = CaptureParticipantDecision(processor, id);
        var chosen = ai.SelectCommand(after);
        Assert.That(chosen.Type, Is.EqualTo(GameCommandType.PlayNowOrNever));
        Assert.That(chosen.CardInstanceId, Is.EqualTo(card.InstanceId));
        Assert.That(owner.Energy.AvailableEnergy, Is.EqualTo(2));
        Assert.That(controller.ZoneManager.GetZone(card.InstanceId), Is.EqualTo(CardZone.Hand));
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    public void AIController_CleanupSelectsExactDistinctEligibleCards(int excess)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        int id = owner.PlayerId;
        var processor = controller.ParticipantCommands;
        var profile = AIDifficultyProfile.GetDefault(AIDifficulty.Medium);
        var ai = new AIPlayerController(id, processor.MatchId, profile);
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var attack = CaptureParticipantDecision(processor, id);
        var pass = attack.LegalActions.Commands.Single(c =>
            c.Type == GameCommandType.CompleteAttackPhase);
        Assert.That(processor.Submit(id, pass, 102d).Success, Is.True);

        ClearEnumerationHand(controller, owner);
        int count = owner.HandLimit + excess;
        var cards = owner.GetCardsInZone(CardZone.DrawPile)
            .Where(c => c.CardType != CardType.Special).Take(count).ToArray();
        Assert.That(cards.Length, Is.EqualTo(count));
        foreach (var card in cards)
            Assert.That(controller.ZoneManager.TryTransferCard(card.InstanceId,
                CardZone.DrawPile, CardZone.Hand), Is.True);
        Assert.That(processor.RefreshDecision(103d), Is.True);

        var exchange = CaptureParticipantDecision(processor, id);
        var skip = ai.SelectCommand(exchange);
        Assert.That(skip.Type, Is.EqualTo(GameCommandType.ResolveCleanupExchange));
        Assert.That(skip.CardInstanceId, Is.Null);
        Assert.That(processor.Submit(id, skip, 103d).Success, Is.True);
        Assert.That(processor.RefreshDecision(104d), Is.True);
        var cleanup = CaptureParticipantDecision(processor, id);
        Assert.That(cleanup.LegalActions.RequiredCleanupDiscardCount, Is.EqualTo(excess));

        // Use actual hand cards to construct a genuinely oversized list,
        // even when the eligible list is empty for zero required discards.
        var invalidIds = owner.GetCardsInZone(CardZone.Hand).Take(excess + 1)
            .Select(x => x.InstanceId).ToArray();
        Assert.That(invalidIds.Length, Is.EqualTo(excess + 1));
        var invalid = new AIPlayerController(id, processor.MatchId, profile, (d, p, offered) =>
            GameCommand.ResolveMandatoryCleanup(Guid.NewGuid(), id, d.Context, invalidIds));
        Assert.That(invalid.SelectCommand(cleanup), Is.Null);

        var expected = cleanup.LegalActions.EligibleMandatoryCleanupCardIds
            .Take(excess).ToArray();
        // Future scoring policies may choose any valid ordered combination.
        var reverse = expected.Reverse().ToArray();
        GameCommand policyChoice = null;
        var custom = new AIPlayerController(id, processor.MatchId, profile, (d, p, offered) =>
            policyChoice = d.LegalActions.CreateMandatoryCleanupCommand(Guid.NewGuid(), reverse));
        var customCommand = custom.SelectCommand(cleanup);
        Assert.That(customCommand.CleanupCardInstanceIds, Is.EqualTo(reverse));
        Assert.That(customCommand.CommandId, Is.Not.EqualTo(policyChoice.CommandId));

        var mandatory = ai.SelectCommand(cleanup);
        Assert.That(mandatory.Type, Is.EqualTo(GameCommandType.ResolveMandatoryCleanup));
        Assert.That(mandatory.CleanupCardInstanceIds, Is.EqualTo(expected));
        Assert.That(ai.SelectCommand(cleanup), Is.Null);
        Assert.That(owner.HandCount, Is.EqualTo(count));
        Assert.That(processor.Submit(id, mandatory, 104d).Success, Is.True);
        Assert.That(owner.HandCount, Is.EqualTo(owner.HandLimit));
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.End));
        Assert.That(processor.RefreshDecision(105d), Is.True);
        var end = CaptureParticipantDecision(processor, id);
        Assert.That(ai.SelectCommand(end).Type, Is.EqualTo(GameCommandType.CompleteEndPhase));
    }

    [Test]
    public void AIController_ClaimThenSelectUsesSameAuthorityAndNoPrivatePreclaimCards()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        var flow = PrepareActualSpecialCard(controller, owner, SpecialType.Flow);
        int id = owner.PlayerId;
        var processor = controller.ParticipantCommands;
        var ai = new AIPlayerController(id, processor.MatchId,
            AIDifficultyProfile.GetDefault(AIDifficulty.Hard));
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var available = CaptureParticipantDecision(processor, id);
        Assert.That(available.Reaction.State, Is.EqualTo(ReactionWindowState.Available));
        Assert.That(available.PrivateCardsVisible, Is.False);
        Assert.That(available.OwnHand, Is.Empty);
        var claim = ai.SelectCommand(available);
        Assert.That(claim.Type, Is.EqualTo(GameCommandType.ClaimReaction));
        Assert.That(processor.Submit(id, claim, 103d).Success, Is.True);

        var claimed = CaptureParticipantDecision(processor, id);
        Assert.That(claimed.Reaction.State, Is.EqualTo(ReactionWindowState.Claimed));
        Assert.That(claimed.PrivateCardsVisible, Is.True);
        Assert.That(ai.SelectCommand(available), Is.Null);
        // A newly observed context invalidates the older claim snapshot.
        var selection = ai.SelectCommand(claimed);
        Assert.That(selection.Type, Is.EqualTo(GameCommandType.SelectReactionChoice));
        Assert.That(selection.SelectedReactionChoice.Value.CardInstanceId, Is.EqualTo(flow.InstanceId));
        Assert.That(ai.SelectCommand(available), Is.Null);
        Assert.That(controller.ZoneManager.GetZone(flow.InstanceId), Is.EqualTo(CardZone.Hand));
        Assert.That(processor.Submit(id, selection, 1000d).Success, Is.True);
        Assert.That(controller.ZoneManager.GetZone(flow.InstanceId), Is.EqualTo(CardZone.DiscardPile));
    }

    [Test]
    public void AIController_StaleClaimCannotExecuteAfterTrustedExpiration()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        var flow = PrepareActualSpecialCard(controller, owner, SpecialType.Flow);
        int id = owner.PlayerId;
        var processor = controller.ParticipantCommands;
        var ai = new AIPlayerController(id, processor.MatchId,
            AIDifficultyProfile.GetDefault(AIDifficulty.Easy));
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var available = CaptureParticipantDecision(processor, id);
        var claim = ai.SelectCommand(available);
        Assert.That(claim.Type, Is.EqualTo(GameCommandType.ClaimReaction));

        double deadline = 102d + controller.Settings.ReactionClaimDurationSeconds;
        Assert.That(processor.RefreshDecision(deadline), Is.True);
        var resumed = CaptureParticipantDecision(processor, id);
        Assert.That(resumed.Reaction, Is.Null);
        Assert.That(resumed.Context, Is.Not.EqualTo(available.Context));
        Assert.That(ai.SelectCommand(resumed), Is.Not.Null);
        Assert.That(ai.SelectCommand(available), Is.Null);
        Assert.That(processor.Submit(id, claim, deadline).Success, Is.False);
        Assert.That(controller.ZoneManager.GetZone(flow.InstanceId), Is.EqualTo(CardZone.Hand));
    }

    [Test]
    public void AIController_OffTurnReadinessAndDeclineRemainParticipantScoped()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas",
            MatchMode.LocalPlayerVsPlayer, MatchInputScheme.SharedKeyboardMouse);
        var attacker = EnterReactionAuthorityAttackPhase(controller);
        var defender = GetFinisherDefender(controller);
        var intimidate = PrepareActualSpecialCard(controller, defender, SpecialType.Intimidate,
            SpecialTrigger.AttackDeclared | SpecialTrigger.BeforeAttackResolution);
        var sequence = PrepareDamageSequence(controller, attacker, 12);
        var processor = controller.ParticipantCommands;
        var profile = AIDifficultyProfile.GetDefault(AIDifficulty.Easy);
        var acting = new AIPlayerController(attacker.PlayerId, processor.MatchId, profile);
        var reacting = new AIPlayerController(defender.PlayerId, processor.MatchId, profile,
            (d, p, offered) => offered.FirstOrDefault(x => x.Type == GameCommandType.DeclineReaction)
                ?? BaselineAIDecisionPolicy.Select(d, p, offered));
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var attack = CaptureParticipantDecision(processor, attacker.PlayerId);
        Assert.That(reacting.SelectCommand(attack), Is.Null);
        var declaration = GameCommand.DeclareAttackSequence(Guid.NewGuid(), attacker.PlayerId,
            attack.Context, defender.PlayerId, sequence);
        Assert.That(processor.Submit(attacker.PlayerId, declaration, 102d).Outcome,
            Is.EqualTo(CommandProcessingOutcome.PendingReaction));

        var readiness = CaptureParticipantDecision(processor, defender.PlayerId);
        Assert.That(readiness.Reaction.State, Is.EqualTo(ReactionWindowState.AwaitingReadiness));
        Assert.That(readiness.TurnOwnerId, Is.EqualTo(attacker.PlayerId));
        Assert.That(readiness.OwnHand, Is.Empty);
        Assert.That(acting.SelectCommand(readiness), Is.Null);
        var ready = reacting.SelectCommand(readiness);
        Assert.That(ready.Type, Is.EqualTo(GameCommandType.ConfirmReactionReadiness));
        Assert.That(processor.Submit(defender.PlayerId, ready, 500d).Success, Is.True);
        var available = CaptureParticipantDecision(processor, defender.PlayerId);
        var decline = reacting.SelectCommand(available);
        Assert.That(decline.Type, Is.EqualTo(GameCommandType.DeclineReaction));
        Assert.That(processor.Submit(defender.PlayerId, decline, 501d).Success, Is.True);
        Assert.That(controller.ZoneManager.GetZone(intimidate.InstanceId), Is.EqualTo(CardZone.Hand));
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    private MatchController StartEnumerationMatch(
        EffectCatalogTestFixture catalog,
        string first = "Abraxas",
        string second = "Bones",
        AIDifficulty difficulty = AIDifficulty.Easy)
    {
        var baseline = CreateSettings(first, second, MatchMode.PlayerVsAI, 123);
        var settings = new MatchSettings(
            baseline.Mode, baseline.InputScheme, difficulty, baseline.Seed,
            baseline.CardDatabase, baseline.PlayerOneFighter,
            baseline.PlayerTwoFighter, baseline.ReactionClaimDurationSeconds,
            catalog.Catalog);
        var controller = MatchController.CreateReactionAware(settings);
        Assert.That(controller.InitializeMatch().Success, Is.True);
        return controller;
    }

    private static void ClearEnumerationHand(
        MatchController controller, PlayerState player)
    {
        foreach (CardInstance card in player.GetCardsInZone(CardZone.Hand).ToArray())
            Assert.That(controller.ZoneManager.TryTransferCard(card.InstanceId,
                CardZone.Hand, CardZone.DiscardPile), Is.True);
    }

    private static void ConfigureEnumerationAttack(
        MatchController controller, int cardId, AttackTier tiers, int cost = 0)
    {
        var definition = new SerializedObject(controller.ZoneManager.GetCard(cardId).Definition);
        definition.FindProperty("eligibleTiers").intValue = (int)tiers;
        definition.FindProperty("energyCost").intValue = cost;
        definition.ApplyModifiedPropertiesWithoutUndo();
    }

    private static GameCommand[] EnumerationAttacks(LegalActionSet set) =>
        set.Commands.Where(command => command.Type == GameCommandType.DeclareAttackSequence)
            .ToArray();

    private static string EnumerationAttackKey(GameCommand command) =>
        string.Join("|", command.AttackSequence.Selections.Select(selection =>
            $"{selection.CardInstanceId}:{(int)selection.AssignedTier}:{selection.RequestsTierSubstitution}"));

    private static void AssertEnumerationCommandsLegal(
        LegalActionProvider provider, LegalActionSet set)
    {
        Assert.That(set.Commands.All(command =>
            command.PlayerId == set.PlayerId &&
            command.Context == set.Context &&
            provider.IsLegal(command, set.Context)), Is.True);
        Assert.That(set.Commands.Select(command => command.CommandId).Distinct().Count(),
            Is.EqualTo(set.Commands.Count));
    }

    [Test]
    public void LegalEnumeration_BeginDrawOnlyForOwnerWithoutMutation()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var owner = controller.ActivePlayer;
        var opponent = controller.Match.GetOpponent(owner.PlayerId);
        var provider = new LegalActionProvider(controller, LegalActionMatchId);
        var context = LegalContext(controller);
        int[] hand = GetHandIds(owner);
        int[] deck = GetOrderedDeckIds(owner);

        var set = provider.GetLegalActions(owner.PlayerId, context);
        Assert.That(set.HasActions, Is.True);
        Assert.That(set.Commands.Select(command => command.Type),
            Is.EqualTo(new[] { GameCommandType.BeginDraw }));
        Assert.That(set.RequiredCleanupDiscardCount, Is.Null);
        AssertEnumerationCommandsLegal(provider, set);
        Assert.That(provider.GetLegalActions(opponent.PlayerId, context).HasActions, Is.False);
        Assert.That(provider.GetLegalActions(99, context).HasActions, Is.False);
        Assert.That(provider.GetLegalActions(-1, context).HasActions, Is.False);
        Assert.That(GetHandIds(owner), Is.EqualTo(hand));
        Assert.That(GetOrderedDeckIds(owner), Is.EqualTo(deck));
        Assert.That(controller.HasPendingReactionDecision, Is.False);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.BeginDraw));
    }

    [Test]
    public void LegalEnumeration_RejectsStalePhaseForeignMatchAndTerminal()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        int playerId = controller.ActivePlayer.PlayerId;
        var provider = new LegalActionProvider(controller, LegalActionMatchId);
        var old = LegalContext(controller);
        var foreign = new GameCommandContext(Guid.NewGuid(), old.TurnNumber,
            old.RoundNumber, old.Phase, old.DecisionVersion);

        Assert.That(provider.GetLegalActions(playerId, foreign).HasActions, Is.False);
        Assert.That(provider.GetLegalActions(playerId, default(GameCommandContext)).HasActions, Is.False);
        ClearSchedulingFixtureHandSpecials(controller);
        Assert.That(controller.ResolveBeginDrawWithReactions(playerId, 100d).Success, Is.True);
        Assert.That(provider.GetLegalActions(playerId, old).HasActions, Is.False);

        var current = LegalContext(controller, 2);
        Assert.That(provider.GetLegalActions(playerId, current).HasActions, Is.True);
        Assert.That(controller.AbortMatch().Success, Is.True);
        var terminal = provider.GetLegalActions(playerId, current);
        Assert.That(terminal.HasActions, Is.False);
        Assert.That(terminal.Commands, Is.Empty);
        Assert.That(terminal.EligibleMandatoryCleanupCardIds, Is.Empty);
    }

    [Test]
    public void LegalEnumeration_EnergyPlacementUsesLiveQuotaAndOwnedHand()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        PlayerState owner = controller.ActivePlayer;
        int id = owner.PlayerId;
        ClearSchedulingFixtureHandSpecials(controller);
        Assert.That(controller.ResolveBeginDrawWithReactions(id, 100d).Success, Is.True);
        ClearSchedulingFixtureHandSpecials(controller);
        ClearEnumerationHand(controller, owner);

        int[] cards = owner.GetCardsInZone(CardZone.DrawPile)
            .Where(card => card.CardType == CardType.Energy)
            .Take(3).Select(card => card.InstanceId).OrderBy(cardId => cardId).ToArray();
        Assert.That(cards.Length, Is.EqualTo(3));
        foreach (int cardId in cards)
            Assert.That(controller.ZoneManager.TryTransferCard(
                cardId, CardZone.DrawPile, CardZone.Hand), Is.True);

        var provider = new LegalActionProvider(controller, LegalActionMatchId);
        var context = LegalContext(controller);
        var before = provider.GetLegalActions(id, context);
        Assert.That(before.Commands.Where(command => command.Type == GameCommandType.PlaceEnergy)
            .Select(command => command.CardInstanceId.Value), Is.EqualTo(cards));
        Assert.That(before.Commands.Count, Is.EqualTo(4));
        AssertEnumerationCommandsLegal(provider, before);

        Assert.That(controller.ResolveEnergyPlacementWithReactions(id, cards[0], 101d).Success, Is.True);
        Assert.That(controller.ResolveEnergyPlacementWithReactions(id, cards[1], 102d).Success, Is.True);

        var after = provider.GetLegalActions(id, LegalContext(controller, 2));
        Assert.That(after.Commands.Select(command => command.Type),
            Is.EqualTo(new[] { GameCommandType.CompleteEnergyPhase }));
        Assert.That(owner.Energy.AvailableEnergy, Is.EqualTo(2));
        // The earlier snapshot remains unchanged and is not an authority.
        Assert.That(before.Commands.Count, Is.EqualTo(4));
        Assert.That(provider.IsLegal(before.Commands[0], after.Context), Is.False);
    }

    [TestCase(AIDifficulty.Easy)]
    [TestCase(AIDifficulty.Medium)]
    [TestCase(AIDifficulty.Hard)]
    public void LegalEnumeration_AllNondecreasingAttacksAndDualTiersWithoutDifficultyLimits(
        AIDifficulty difficulty)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog, difficulty: difficulty);
        PlayerState owner = EnterReactionAuthorityAttackPhase(controller);
        ClearEnumerationHand(controller, owner);
        var preparation = PrepareSequence(controller, owner, 0,
            AttackTier.Tier1, AttackTier.Tier2, AttackTier.Tier3);
        int a = preparation.Selections[0].CardInstanceId;
        int b = preparation.Selections[1].CardInstanceId;
        int c = preparation.Selections[2].CardInstanceId;

        ConfigureEnumerationAttack(controller, a, AttackTier.Tier1 | AttackTier.Tier2);
        ConfigureEnumerationAttack(controller, b, AttackTier.Tier2);
        ConfigureEnumerationAttack(controller, c, AttackTier.Tier3);

        var provider = new LegalActionProvider(controller, LegalActionMatchId);
        var context = LegalContext(controller);
        var set = provider.GetLegalActions(owner.PlayerId, context);
        var attacks = EnumerationAttacks(set);
        Assert.That(attacks.Count(command => command.AttackSequence.Count == 1), Is.EqualTo(4));
        Assert.That(attacks.Count(command => command.AttackSequence.Count == 2), Is.EqualTo(6));
        Assert.That(attacks.Count(command => command.AttackSequence.Count == 3), Is.EqualTo(3));
        Assert.That(attacks.Select(EnumerationAttackKey).Distinct().Count(), Is.EqualTo(13));
        Assert.That(attacks.All(command => command.AttackSequence.Selections
            .Select(selection => selection.CardInstanceId).Distinct().Count() ==
                command.AttackSequence.Count), Is.True);
        Assert.That(attacks.All(command => command.AttackSequence.Selections
            .All(selection => !selection.RequestsTierSubstitution)), Is.True);

        // Compare exact payloads. Equal-tier orders remain legal.
        string Key(params AttackSelection[] selections) => string.Join("|",
            selections.Select(selection => $"{selection.CardInstanceId}:{(int)selection.AssignedTier}:{selection.RequestsTierSubstitution}"));
        var a1 = new AttackSelection(a, AttackTier.Tier1);
        var a2 = new AttackSelection(a, AttackTier.Tier2);
        var b2 = new AttackSelection(b, AttackTier.Tier2);
        var c3 = new AttackSelection(c, AttackTier.Tier3);
        var expected = new[]
        {
            Key(a1), Key(a2), Key(b2), Key(c3),
            Key(a1, b2), Key(a2, b2), Key(b2, a2),
            Key(a1, c3), Key(a2, c3), Key(b2, c3),
            Key(a1, b2, c3), Key(a2, b2, c3), Key(b2, a2, c3)
        };
        Assert.That(attacks.Select(EnumerationAttackKey), Is.EquivalentTo(expected));

        var reverse = GameCommand.DeclareAttackSequence(Guid.NewGuid(), owner.PlayerId,
            context, controller.Match.GetOpponent(owner.PlayerId).PlayerId,
            new AttackSequenceSelection(new[] { c3, b2, a1 }));
        Assert.That(provider.IsLegal(reverse, context), Is.False);

        var second = provider.GetLegalActions(owner.PlayerId, context);
        Assert.That(EnumerationAttacks(second).Select(EnumerationAttackKey),
            Is.EqualTo(attacks.Select(EnumerationAttackKey)));
        AssertEnumerationCommandsLegal(provider, set);
        Assert.That(owner.HandCount, Is.EqualTo(3));
        Assert.That(owner.Energy.AvailableEnergy, Is.Zero);
        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);
        Assert.That(controller.HasPendingReactionDecision, Is.False);
    }

    [Test]
    public void LegalEnumeration_ForgedDescendingCommandCannotReachCommitment()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        ClearEnumerationHand(controller, owner);
        var preparation = PrepareSequence(controller, owner, 0, AttackTier.Tier1, AttackTier.Tier3);
        int a = preparation.Selections[0].CardInstanceId;
        int b = preparation.Selections[1].CardInstanceId;
        ConfigureEnumerationAttack(controller, a, AttackTier.Tier1);
        ConfigureEnumerationAttack(controller, b, AttackTier.Tier3);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var decision = CaptureParticipantDecision(processor, owner.PlayerId);
        var invalid = GameCommand.DeclareAttackSequence(Guid.NewGuid(), owner.PlayerId,
            decision.Context, controller.Match.GetOpponent(owner.PlayerId).PlayerId,
            new AttackSequenceSelection(new[]
            {
                new AttackSelection(b, AttackTier.Tier3),
                new AttackSelection(a, AttackTier.Tier1)
            }));
        int energy = owner.Energy.AvailableEnergy;
        int hand = owner.HandCount;
        var eventCount = controller.GameplayEventCount;
        var result = processor.Submit(owner.PlayerId, invalid, 102d);
        Assert.That(result.Outcome, Is.EqualTo(CommandProcessingOutcome.IllegalAction));
        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);
        Assert.That(controller.IsResolving, Is.False);
        Assert.That(controller.HasPendingReactionDecision, Is.False);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Attack));
        Assert.That(controller.GameplayEventCount, Is.EqualTo(eventCount));
        Assert.That(owner.HandCount, Is.EqualTo(hand));
        Assert.That(owner.Energy.AvailableEnergy, Is.EqualTo(energy));
        Assert.That(controller.ZoneManager.GetZone(a), Is.EqualTo(CardZone.Hand));
        Assert.That(controller.ZoneManager.GetZone(b), Is.EqualTo(CardZone.Hand));
    }

    [Test]
    public void LegalEnumeration_RejectsCumulativeOverBudgetPayload()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        ClearEnumerationHand(controller, owner);
        PrepareEnergy(controller, owner, 3);

        var preparation = PrepareSequence(controller, owner, 0, AttackTier.Tier1, AttackTier.Tier2);
        int a = preparation.Selections[0].CardInstanceId;
        int b = preparation.Selections[1].CardInstanceId;
        ConfigureEnumerationAttack(controller, a, AttackTier.Tier1, 2);
        ConfigureEnumerationAttack(controller, b, AttackTier.Tier2, 2);

        var provider = new LegalActionProvider(controller, LegalActionMatchId);
        var context = LegalContext(controller);
        var attacks = EnumerationAttacks(provider.GetLegalActions(owner.PlayerId, context));
        Assert.That(attacks.Length, Is.EqualTo(2));
        Assert.That(attacks.All(command => command.AttackSequence.Count == 1), Is.True);
        var forged = GameCommand.DeclareAttackSequence(Guid.NewGuid(), owner.PlayerId,
            context, controller.Match.GetOpponent(owner.PlayerId).PlayerId, preparation);
        Assert.That(provider.IsLegal(forged, context), Is.False);

        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var decision = CaptureParticipantDecision(processor, owner.PlayerId);
        var invalid = GameCommand.DeclareAttackSequence(Guid.NewGuid(), owner.PlayerId,
            decision.Context, controller.Match.GetOpponent(owner.PlayerId).PlayerId, preparation);
        var eventCount = controller.GameplayEventCount;
        Assert.That(processor.Submit(owner.PlayerId, invalid, 102d).Outcome,
            Is.EqualTo(CommandProcessingOutcome.IllegalAction));
        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);
        Assert.That(controller.IsResolving, Is.False);
        Assert.That(controller.GameplayEventCount, Is.EqualTo(eventCount));
        Assert.That(owner.Energy.AvailableEnergy, Is.EqualTo(3));
        Assert.That(controller.ZoneManager.GetZone(a), Is.EqualTo(CardZone.Hand));
        Assert.That(controller.ZoneManager.GetZone(b), Is.EqualTo(CardZone.Hand));

        // Re-evaluate against current authoritative values; exactly affordable
        // becomes legal without changing physical energy or committing cards.
        ConfigureEnumerationAttack(controller, b, AttackTier.Tier2, 1);
        var affordable = EnumerationAttacks(provider.GetLegalActions(owner.PlayerId,
            LegalContext(controller, 2)));
        Assert.That(affordable.Any(command => command.AttackSequence.Count == 2), Is.True);
        Assert.That(owner.Energy.AvailableEnergy, Is.EqualTo(3));
    }

    [Test]
    public void LegalEnumeration_CreatureCanSubstituteOnlyAnEligibleFinalLink()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog, "Creature", "Creature");
        var owner = EnterReactionAuthorityAttackPhase(controller);
        ClearEnumerationHand(controller, owner);

        var preparation = PrepareSequence(controller, owner, 0, AttackTier.Tier1, AttackTier.Tier2);
        int a = preparation.Selections[0].CardInstanceId;
        int b = preparation.Selections[1].CardInstanceId;
        ConfigureEnumerationAttack(controller, a, AttackTier.Tier1);
        ConfigureEnumerationAttack(controller, b, AttackTier.Tier1);

        Assert.That(owner.AbilityResolver.CanResolveAttackTierSubstitution(), Is.True);
        var provider = new LegalActionProvider(controller, LegalActionMatchId);
        var set = provider.GetLegalActions(owner.PlayerId, LegalContext(controller));
        var attacks = EnumerationAttacks(set);

        // Two singles, two printed orders, and two valid Tier1->Tier2
        // substitution orders. Tier3 substitution cannot complete this chain.
        Assert.That(attacks.Length, Is.EqualTo(6));
        var substituted = attacks.Where(command => command.AttackSequence.Selections
            .Any(selection => selection.RequestsTierSubstitution)).ToArray();
        Assert.That(substituted.Length, Is.EqualTo(2));

        foreach (GameCommand command in substituted)
        {
            var selections = command.AttackSequence.Selections;
            Assert.That(selections.Count, Is.EqualTo(2));
            Assert.That(selections[0].RequestsTierSubstitution, Is.False);
            Assert.That(selections[1].RequestsTierSubstitution, Is.True);
            Assert.That(selections[1].AssignedTier, Is.EqualTo(AttackTier.Tier2));
        }

        AssertEnumerationCommandsLegal(provider, set);
        Assert.That(owner.AbilityResolver.CanResolveAttackTierSubstitution(), Is.True);
    }

    [Test]
    public void LegalEnumeration_NowOrNeverAppearsOnlyWithRequiredEnergy()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        ClearEnumerationHand(controller, owner);

        var card = owner.GetCardsInZone(CardZone.DrawPile)
            .First(item => item.CardType == CardType.NowOrNever);
        Assert.That(controller.ZoneManager.TryTransferCard(
            card.InstanceId, CardZone.DrawPile, CardZone.Hand), Is.True);

        var provider = new LegalActionProvider(controller, LegalActionMatchId);
        var before = provider.GetLegalActions(owner.PlayerId, LegalContext(controller));
        Assert.That(before.Commands.Select(command => command.Type),
            Is.EqualTo(new[] { GameCommandType.CompleteAttackPhase }));

        PrepareEnergy(controller, owner, 2);
        var after = provider.GetLegalActions(owner.PlayerId, LegalContext(controller, 2));
        var action = after.Commands.Single(command => command.Type == GameCommandType.PlayNowOrNever);
        Assert.That(action.CardInstanceId, Is.EqualTo(card.InstanceId));
        AssertEnumerationCommandsLegal(provider, after);
        Assert.That(owner.Energy.AvailableEnergy, Is.EqualTo(2));
        Assert.That(controller.ZoneManager.GetZone(card.InstanceId), Is.EqualTo(CardZone.Hand));
    }

    [Test]
    public void LegalEnumeration_CyrusListsOwnDiscardedEnergyWithoutConsumingUse()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog, "Cyrus", "Cyrus");
        var owner = controller.ActivePlayer;
        ClearSchedulingFixtureHandSpecials(controller);
        Assert.That(controller.ResolveBeginDrawWithReactions(owner.PlayerId, 100d).Success, Is.True);
        ClearSchedulingFixtureHandSpecials(controller);

        var discarded = owner.GetCardsInZone(CardZone.DrawPile)
            .Where(card => card.CardType == CardType.Energy).Take(2).ToArray();
        Assert.That(discarded.Length, Is.EqualTo(2));
        foreach (CardInstance card in discarded)
            Assert.That(controller.ZoneManager.TryTransferCard(
                card.InstanceId, CardZone.DrawPile, CardZone.DiscardPile), Is.True);

        var provider = new LegalActionProvider(controller, LegalActionMatchId);
        var context = LegalContext(controller);
        var set = provider.GetLegalActions(owner.PlayerId, context);
        int[] actual = set.Commands.Where(command => command.Type == GameCommandType.RetrieveDiscardedEnergy)
            .Select(command => command.CardInstanceId.Value).ToArray();

        Assert.That(actual, Is.EqualTo(owner.CardOperations.GetEligibleCyrusRetrievalCards()
            .Select(card => card.InstanceId).OrderBy(id => id).ToArray()));
        Assert.That(discarded.All(card => actual.Contains(card.InstanceId)), Is.True);
        AssertEnumerationCommandsLegal(provider, set);
        Assert.That(discarded.All(card => owner.CardOperations.CanResolveCyrusRetrieval(card.InstanceId)), Is.True);
        Assert.That(discarded.All(card => controller.ZoneManager.GetZone(card.InstanceId) == CardZone.DiscardPile), Is.True);
    }

    [Test]
    public void LegalEnumeration_CleanupExchangeThenCompactMandatorySelection()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        Assert.That(controller.CompleteAttackPhaseWithReactions(owner.PlayerId, 102d).Success, Is.True);

        // Exactly two excess cards, and no Special-triggered interruptions.
        ClearEnumerationHand(controller, owner);
        for (int i = 0; i < owner.HandLimit + 2; i++)
        {
            CardInstance energy = owner.GetCardsInZone(CardZone.DrawPile)
                .First(card => card.CardType == CardType.Energy);
            Assert.That(controller.ZoneManager.TryTransferCard(
                energy.InstanceId, CardZone.DrawPile, CardZone.Hand), Is.True);
        }

        var provider = new LegalActionProvider(controller, LegalActionMatchId);
        var exchange = provider.GetLegalActions(owner.PlayerId, LegalContext(controller));
        Assert.That(exchange.RequiredCleanupDiscardCount, Is.Null);
        Assert.That(exchange.Commands.All(command => command.Type == GameCommandType.ResolveCleanupExchange), Is.True);
        Assert.That(exchange.Commands.Count(command => !command.CardInstanceId.HasValue), Is.EqualTo(1));
        Assert.That(exchange.Commands.Where(command => command.CardInstanceId.HasValue)
            .Select(command => command.CardInstanceId.Value), Is.EqualTo(controller
                .GetEligibleCleanupExchangeCards(owner.PlayerId)
                .Select(card => card.InstanceId).OrderBy(id => id).ToArray()));
        AssertEnumerationCommandsLegal(provider, exchange);

        Assert.That(controller.ResolveCleanupExchangeWithReactions(owner.PlayerId, null, 103d).Success, Is.True);
        var cleanup = provider.GetLegalActions(owner.PlayerId, LegalContext(controller, 2));
        Assert.That(cleanup.HasActions, Is.True);
        Assert.That(cleanup.Commands, Is.Empty);
        Assert.That(cleanup.RequiredCleanupDiscardCount, Is.EqualTo(2));
        Assert.That(cleanup.EligibleMandatoryCleanupCardIds, Is.EqualTo(GetHandIds(owner)));
        int[] selection = cleanup.EligibleMandatoryCleanupCardIds.Reverse().Take(2).ToArray();
        var cleanupCommand = cleanup.CreateMandatoryCleanupCommand(Guid.NewGuid(), selection);

        Assert.That(cleanupCommand.CleanupCardInstanceIds, Is.EqualTo(selection));
        Assert.That(provider.IsLegal(cleanupCommand, cleanup.Context), Is.True);
        Assert.That(cleanup.ContainsMandatoryCleanupSelection(new[] { selection[0] }), Is.False);
        Assert.That(cleanup.ContainsMandatoryCleanupSelection(new[] { selection[0], selection[0] }), Is.False);
        Assert.That(cleanup.ContainsMandatoryCleanupSelection(null), Is.False);
        var opponent = controller.Match.GetOpponent(owner.PlayerId);
        int foreign = opponent.GetCardsInZone(CardZone.DrawPile).First().InstanceId;
        Assert.That(cleanup.ContainsMandatoryCleanupSelection(new[] { selection[0], foreign }), Is.False);
        Assert.Throws<ArgumentException>(() => cleanup.CreateMandatoryCleanupCommand(Guid.NewGuid(),
            new[] { selection[0], foreign }));
        Assert.Throws<InvalidOperationException>(() => exchange.CreateMandatoryCleanupCommand(Guid.NewGuid(),
            Array.Empty<int>()));

        Assert.Throws<NotSupportedException>(() =>
            ((IList<int>)cleanup.EligibleMandatoryCleanupCardIds)[0] = foreign);
        Assert.Throws<NotSupportedException>(() =>
            ((IList<GameCommand>)exchange.Commands).Clear());
        Assert.That(owner.RequiredCleanupDiscardCount, Is.EqualTo(2));

        Assert.That(controller.ResolveMandatoryCleanupWithReactions(
            owner.PlayerId, cleanupCommand.CleanupCardInstanceIds, 104d).Success, Is.True);
        var end = provider.GetLegalActions(owner.PlayerId, LegalContext(controller, 3));
        Assert.That(end.Commands.Select(candidate => candidate.Type),
            Is.EqualTo(new[] { GameCommandType.CompleteEndPhase }));
        Assert.That(end.RequiredCleanupDiscardCount, Is.Null);
        Assert.That(provider.IsLegal(cleanupCommand, end.Context), Is.False);
    }

    [Test]
    public void LegalEnumeration_EmptyHandStillRequiresSkipAndEmptyCleanup()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        Assert.That(controller.CompleteAttackPhaseWithReactions(owner.PlayerId, 102d).Success, Is.True);
        ClearEnumerationHand(controller, owner);

        var provider = new LegalActionProvider(controller, LegalActionMatchId);
        var before = provider.GetLegalActions(owner.PlayerId, LegalContext(controller));
        Assert.That(before.Commands.Count, Is.EqualTo(1));
        Assert.That(before.Commands[0].Type, Is.EqualTo(GameCommandType.ResolveCleanupExchange));
        Assert.That(before.Commands[0].CardInstanceId, Is.Null);
        Assert.That(before.RequiredCleanupDiscardCount, Is.Null);

        Assert.That(controller.ResolveCleanupExchangeWithReactions(owner.PlayerId, null, 103d).Success, Is.True);
        var after = provider.GetLegalActions(owner.PlayerId, LegalContext(controller, 2));
        Assert.That(after.HasActions, Is.True);
        Assert.That(after.Commands, Is.Empty);
        Assert.That(after.RequiredCleanupDiscardCount, Is.Zero);
        Assert.That(after.EligibleMandatoryCleanupCardIds, Is.Empty);
        Assert.That(provider.IsLegal(after.CreateMandatoryCleanupCommand(
            Guid.NewGuid(), Array.Empty<int>()), after.Context), Is.True);
    }

    [TestCase(MatchInputScheme.SharedKeyboardMouse)]
    [TestCase(MatchInputScheme.TwoGamepads)]
    [TestCase(MatchInputScheme.MixedKeyboardMouseAndGamepad)]
    public void LegalEnumeration_ReactionOffersAreConcealedAndExclusive(
        MatchInputScheme scheme)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas",
            MatchMode.LocalPlayerVsPlayer, scheme);
        var attacker = EnterReactionAuthorityAttackPhase(controller);
        var defender = GetFinisherDefender(controller);
        var card = PrepareActualSpecialCard(controller, defender, SpecialType.Intimidate,
            SpecialTrigger.AttackDeclared | SpecialTrigger.BeforeAttackResolution);
        var sequence = PrepareDamageSequence(controller, attacker, 12);
        Assert.That(controller.DeclareAttackSequenceWithReactions(
            attacker.PlayerId, defender.PlayerId, sequence, 102d).Outcome,
            Is.EqualTo(MatchCommandOutcome.PendingReaction));

        var provider = new LegalActionProvider(controller, LegalActionMatchId);
        var manager = controller.Reactions;
        int window = manager.CurrentWindowId.Value;
        int id = defender.PlayerId;
        var context = LegalContext(controller);

        Assert.That(provider.GetLegalActions(attacker.PlayerId, context).HasActions, Is.False);
        if (scheme == MatchInputScheme.SharedKeyboardMouse)
        {
            var ready = provider.GetLegalActions(id, context);
            Assert.That(ready.Commands.Select(command => command.Type),
                Is.EqualTo(new[] { GameCommandType.ConfirmReactionReadiness }));
            AssertEnumerationCommandsLegal(provider, ready);
            Assert.That(manager.TryConfirmReadiness(window, id, 103d), Is.True);
            context = LegalContext(controller, 2);
        }

        double? remaining = manager.RemainingClaimSeconds;
        var unclaimed = provider.GetLegalActions(id, context);
        Assert.That(unclaimed.Commands.Select(command => command.Type),
            Is.EqualTo(new[] { GameCommandType.ClaimReaction, GameCommandType.DeclineReaction }));
        Assert.That(unclaimed.Commands.All(command => command.SelectedReactionChoice == null), Is.True);
        AssertEnumerationCommandsLegal(provider, unclaimed);
        Assert.That(manager.RemainingClaimSeconds, Is.EqualTo(remaining));

        Assert.That(manager.TryClaim(window, id, 104d), Is.True);
        context = LegalContext(controller, 3);
        var claimed = provider.GetLegalActions(id, context);
        Assert.That(claimed.Commands.Select(command => command.Type),
            Is.EqualTo(new[] { GameCommandType.DeclineReaction, GameCommandType.SelectReactionChoice }));
        Assert.That(claimed.Commands.Single(command => command.Type == GameCommandType.SelectReactionChoice)
            .SelectedReactionChoice.Value.CardInstanceId, Is.EqualTo(card.InstanceId));
        AssertEnumerationCommandsLegal(provider, claimed);
        Assert.That(manager.CurrentState, Is.EqualTo(ReactionWindowState.Claimed));
        Assert.That(controller.ZoneManager.GetZone(card.InstanceId), Is.EqualTo(CardZone.Hand));

        Assert.That(manager.TryDecline(window, id, 105d), Is.True);
        Assert.That(provider.GetLegalActions(id, context).HasActions, Is.False);
        Assert.That(provider.GetLegalActions(attacker.PlayerId, context).HasActions, Is.False);
        Assert.That(controller.ReactionScheduling.TryAdvanceAndConsume(106d), Is.True);
        var resumed = provider.GetLegalActions(attacker.PlayerId, LegalContext(controller, 4));
        Assert.That(resumed.Commands.Any(command => command.Type == GameCommandType.CompleteAttackPhase), Is.True);
        Assert.That(resumed.Commands.All(command => !command.IsReactionCommand), Is.True);
    }

    [Test]
    public void LegalEnumeration_FlowSelectionRefreshesAttackAffordability()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        ClearEnumerationHand(controller, owner);
        PrepareEnergy(controller, owner, 1);
        var preparation = PrepareSequence(controller, owner, 2, AttackTier.Tier1);
        int attackId = preparation.Selections[0].CardInstanceId;
        ConfigureEnumerationAttack(controller, attackId, AttackTier.Tier1, 2);
        var flow = PrepareActualSpecialCard(controller, owner, SpecialType.Flow);

        var provider = new LegalActionProvider(controller, LegalActionMatchId);
        var before = provider.GetLegalActions(owner.PlayerId, LegalContext(controller));
        Assert.That(EnumerationAttacks(before), Is.Empty);

        // Requesting a pass opens the existing own-turn opportunity even
        // if no ordinary attack is currently affordable.
        Assert.That(controller.CompleteAttackPhaseWithReactions(owner.PlayerId, 102d).Outcome,
            Is.EqualTo(MatchCommandOutcome.PendingReaction));
        int window = AssertScheduledDecision(controller, owner.PlayerId);
        SelectScheduledSpecial(controller, window, owner, flow, 103d);
        Assert.That(controller.ReactionScheduling.TryAdvanceAndConsume(104d), Is.True);

        var after = provider.GetLegalActions(owner.PlayerId, LegalContext(controller, 2));
        var attacks = EnumerationAttacks(after);
        Assert.That(attacks.Length, Is.EqualTo(1));
        Assert.That(attacks[0].AttackSequence.Selections[0].CardInstanceId, Is.EqualTo(attackId));
        AssertEnumerationCommandsLegal(provider, after);
        Assert.That(owner.Energy.AvailableEnergy, Is.EqualTo(1));
        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void LegalEnumeration_FightOrFlightListsOnlyLegalVariants(bool discardedEnergy)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(controller);

        Assert.That(owner.GetCardsInZone(CardZone.DiscardPile)
            .Any(card => card.CardType == CardType.Energy), Is.False);
        if (discardedEnergy)
        {
            var energy = owner.GetCardsInZone(CardZone.DrawPile)
                .First(card => card.CardType == CardType.Energy);
            Assert.That(controller.ZoneManager.TryTransferCard(
                energy.InstanceId, CardZone.DrawPile, CardZone.DiscardPile), Is.True);
        }

        var special = PrepareActualSpecialCard(controller, owner, SpecialType.FightOrFlight);
        Assert.That(controller.PrepareOwnTurnReaction(owner.PlayerId, 102d),
            Is.EqualTo(MatchCommandOutcome.PendingReaction));
        int window = AssertScheduledDecision(controller, owner.PlayerId);
        Assert.That(controller.Reactions.TryClaim(window, owner.PlayerId, 103d), Is.True);

        var provider = new LegalActionProvider(controller, LegalActionMatchId);
        var set = provider.GetLegalActions(owner.PlayerId, LegalContext(controller));
        var choices = set.Commands.Where(command => command.Type == GameCommandType.SelectReactionChoice)
            .Select(command => command.SelectedReactionChoice.Value).ToArray();
        var expected = discardedEnergy
            ? new[] { new ReactionChoice(special.InstanceId, FightOrFlightChoice.Fight),
                      new ReactionChoice(special.InstanceId, FightOrFlightChoice.Flight) }
            : new[] { new ReactionChoice(special.InstanceId, FightOrFlightChoice.Fight) };
        Assert.That(choices, Is.EquivalentTo(expected));
        AssertEnumerationCommandsLegal(provider, set);
        Assert.That(controller.ZoneManager.GetZone(special.InstanceId), Is.EqualTo(CardZone.Hand));
    }

    [Test]
    public void LegalEnumeration_GregContinuationKeepsOnlyRemainingChoices()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog, "Greg", "Greg");
        var owner = EnterReactionAuthorityAttackPhase(controller);
        var flow = PrepareActualSpecialCard(controller, owner, SpecialType.Flow);
        var calculate = PrepareActualSpecialCard(controller, owner, SpecialType.Calculate);

        Assert.That(controller.PrepareOwnTurnReaction(owner.PlayerId, 102d),
            Is.EqualTo(MatchCommandOutcome.PendingReaction));
        int window = AssertScheduledDecision(controller, owner.PlayerId);
        var manager = controller.Reactions;
        Assert.That(manager.TryClaim(window, owner.PlayerId, 103d), Is.True);

        var provider = new LegalActionProvider(controller, LegalActionMatchId);
        var before = provider.GetLegalActions(owner.PlayerId, LegalContext(controller));
        Assert.That(before.Commands.Where(command => command.Type == GameCommandType.SelectReactionChoice)
            .Select(command => command.SelectedReactionChoice.Value.CardInstanceId),
            Is.EquivalentTo(new[] { flow.InstanceId, calculate.InstanceId }));

        var chosen = before.Commands.Single(command =>
            command.Type == GameCommandType.SelectReactionChoice &&
            command.SelectedReactionChoice.Value.CardInstanceId == flow.InstanceId);
        var result = manager.TrySelectReactionChoice(window, owner.PlayerId,
            chosen.SelectedReactionChoice.Value);
        Assert.That(result.Success, Is.True);
        Assert.That(result.WindowContinues, Is.True);

        var after = provider.GetLegalActions(owner.PlayerId, LegalContext(controller, 2));
        Assert.That(manager.CurrentWindowId, Is.EqualTo(window));
        Assert.That(after.Commands.Select(command => command.Type),
            Is.EqualTo(new[] { GameCommandType.DeclineReaction, GameCommandType.SelectReactionChoice }));
        Assert.That(after.Commands.Single(command => command.Type == GameCommandType.SelectReactionChoice)
            .SelectedReactionChoice.Value.CardInstanceId, Is.EqualTo(calculate.InstanceId));
        AssertEnumerationCommandsLegal(provider, after);
        Assert.That(provider.IsLegal(chosen, after.Context), Is.False);
        Assert.That(controller.ZoneManager.GetZone(flow.InstanceId), Is.EqualTo(CardZone.DiscardPile));
        Assert.That(controller.ZoneManager.GetZone(calculate.InstanceId), Is.EqualTo(CardZone.Hand));
    }
}

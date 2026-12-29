using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    private static readonly Guid LegalActionMatchId =
        new Guid("4d832b8d-2774-4e4f-98dd-eb64ba14cecb");

    private static GameCommandContext LegalContext(
        MatchController controller, long version = 1)
    {
        return new GameCommandContext(
            LegalActionMatchId, controller.TurnNumber,
            controller.RoundNumber, controller.CurrentPhase, version);
    }

    private static GameCommand LegalTurn(
        int playerId, GameCommandContext context, GameCommandType type)
    {
        return GameCommand.CreateTurnAction(Guid.NewGuid(), playerId, context, type);
    }

    private static GameCommand LegalCard(
        int playerId, GameCommandContext context, GameCommandType type, int cardId)
    {
        return GameCommand.CreateCardAction(Guid.NewGuid(), playerId, context, type, cardId);
    }

    private static GameCommand LegalReaction(
        int playerId, GameCommandContext context, GameCommandType type, int windowId)
    {
        return GameCommand.CreateReactionAction(
            Guid.NewGuid(), playerId, context, type, windowId);
    }

    [Test]
    public void LegalActions_RequiresMatchScopedReactionAuthority()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var strict = StartReactionAuthorityMatch(catalog);
        using var legacy = CreateOwnershipMatch();

        Assert.Throws<ArgumentNullException>(() =>
            new LegalActionProvider(null, LegalActionMatchId));
        Assert.Throws<ArgumentException>(() =>
            new LegalActionProvider(strict, Guid.Empty));
        Assert.Throws<ArgumentException>(() =>
            new LegalActionProvider(legacy, LegalActionMatchId));
    }

    [Test]
    public void LegalActions_BeginDrawValidOnlyForCurrentParticipant()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartReactionAuthorityMatch(catalog);
        var provider = new LegalActionProvider(controller, LegalActionMatchId);
        PlayerState owner = controller.ActivePlayer;
        PlayerState opponent = controller.Match.GetOpponent(owner.PlayerId);
        var context = LegalContext(controller);

        int hand = owner.HandCount;
        int deck = owner.DeckCount;

        Assert.That(provider.IsLegal(LegalTurn(
            owner.PlayerId, context, GameCommandType.BeginDraw), context), Is.True);
        Assert.That(provider.IsLegal(LegalTurn(
            opponent.PlayerId, context, GameCommandType.BeginDraw), context), Is.False);
        Assert.That(provider.IsLegal(LegalTurn(
            99, context, GameCommandType.BeginDraw), context), Is.False);
        Assert.That(provider.IsLegal(LegalTurn(
            owner.PlayerId, context, GameCommandType.CompleteEnergyPhase), context), Is.False);
        Assert.That(provider.IsLegal(null, context), Is.False);

        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.BeginDraw));
        Assert.That(owner.HandCount, Is.EqualTo(hand));
        Assert.That(owner.DeckCount, Is.EqualTo(deck));
        Assert.That(controller.HasPendingReactionDecision, Is.False);
    }

    [Test]
    public void LegalActions_RejectsForeignOrStaleDecisionContexts()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartReactionAuthorityMatch(catalog);
        var provider = new LegalActionProvider(controller, LegalActionMatchId);
        int id = controller.ActivePlayer.PlayerId;
        var current = LegalContext(controller, 2);
        var old = LegalContext(controller, 1);
        var foreign = new GameCommandContext(
            Guid.NewGuid(), current.TurnNumber, current.RoundNumber,
            current.Phase, current.DecisionVersion);
        var wrongPhase = new GameCommandContext(
            current.MatchId, current.TurnNumber, current.RoundNumber,
            MatchPhase.Attack, current.DecisionVersion);
        var wrongTurn = new GameCommandContext(
            current.MatchId, current.TurnNumber + 1, current.RoundNumber,
            current.Phase, current.DecisionVersion);

        Assert.That(provider.IsLegal(LegalTurn(id, old,
            GameCommandType.BeginDraw), current), Is.False);
        Assert.That(provider.IsLegal(LegalTurn(id, foreign,
            GameCommandType.BeginDraw), foreign), Is.False);
        Assert.That(provider.IsLegal(LegalTurn(id, wrongPhase,
            GameCommandType.BeginDraw), wrongPhase), Is.False);
        Assert.That(provider.IsLegal(LegalTurn(id, wrongTurn,
            GameCommandType.BeginDraw), wrongTurn), Is.False);
        Assert.That(provider.IsLegal(LegalTurn(id, current,
            GameCommandType.BeginDraw), default(GameCommandContext)), Is.False);
    }

    [Test]
    public void LegalActions_EnergyUsesExistingPlacementRestrictions()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartReactionAuthorityMatch(catalog);
        PlayerState owner = controller.ActivePlayer;
        PlayerState opponent = controller.Match.GetOpponent(owner.PlayerId);
        ClearSchedulingFixtureHandSpecials(controller);
        Assert.That(controller.ResolveBeginDrawWithReactions(owner.PlayerId, 100d).Success,
            Is.True);
        ClearSchedulingFixtureHandSpecials(controller);
        var provider = new LegalActionProvider(controller, LegalActionMatchId);
        var context = LegalContext(controller);
        var cards = owner.GetCardsInZone(CardZone.DrawPile)
            .Where(item => item.CardType == CardType.Energy).Take(3).ToArray();
        Assert.That(cards.Length, Is.EqualTo(3));

        foreach (CardInstance card in cards)
            Assert.That(controller.ZoneManager.TryTransferCard(
                card.InstanceId, CardZone.DrawPile, CardZone.Hand), Is.True);

        var foreign = opponent.GetCardsInZone(CardZone.DrawPile)
            .First(item => item.CardType == CardType.Energy);

        Assert.That(provider.IsLegal(LegalCard(owner.PlayerId, context,
            GameCommandType.PlaceEnergy, cards[0].InstanceId), context), Is.True);
        Assert.That(provider.IsLegal(LegalCard(owner.PlayerId, context,
            GameCommandType.PlaceEnergy, foreign.InstanceId), context), Is.False);
        Assert.That(provider.IsLegal(LegalTurn(owner.PlayerId, context,
            GameCommandType.CompleteEnergyPhase), context), Is.True);
        Assert.That(owner.Energy.AvailableEnergy, Is.Zero);

        Assert.That(controller.ResolveEnergyPlacementWithReactions(
            owner.PlayerId, cards[0].InstanceId, 101d).Success, Is.True);
        Assert.That(controller.ResolveEnergyPlacementWithReactions(
            owner.PlayerId, cards[1].InstanceId, 102d).Success, Is.True);

        context = LegalContext(controller, 2);
        Assert.That(provider.IsLegal(LegalCard(owner.PlayerId, context,
            GameCommandType.PlaceEnergy, cards[2].InstanceId), context), Is.False);
        Assert.That(owner.Energy.AvailableEnergy, Is.EqualTo(2));
    }

    [Test]
    public void LegalActions_AttackDelegatesToLiveDeclarationValidator()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartReactionAuthorityMatch(catalog);
        PlayerState attacker = EnterReactionAuthorityAttackPhase(controller);
        PlayerState defender = GetFinisherDefender(controller);
        var sequence = PrepareDamageSequence(controller, attacker, 12);
        var provider = new LegalActionProvider(controller, LegalActionMatchId);
        var context = LegalContext(controller);
        var valid = GameCommand.DeclareAttackSequence(Guid.NewGuid(),
            attacker.PlayerId, context, defender.PlayerId, sequence);

        Assert.That(controller.CanDeclareAttackSequence(
            attacker.PlayerId, defender.PlayerId, sequence), Is.True);
        Assert.That(provider.IsLegal(valid, context), Is.True);
        Assert.That(provider.IsLegal(GameCommand.DeclareAttackSequence(
            Guid.NewGuid(), attacker.PlayerId, context, 99, sequence), context), Is.False);
        Assert.That(provider.IsLegal(LegalTurn(attacker.PlayerId, context,
            GameCommandType.CompleteAttackPhase), context), Is.True);
        Assert.That(controller.HasPendingReactionDecision, Is.False);
        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);
    }

    [Test]
    public void LegalActions_CyrusRetrievalIsOptionalAndNonMutating()
    {
        using var catalog = new EffectCatalogTestFixture();
        var baseline = CreateSettings("Cyrus", "Cyrus", MatchMode.PlayerVsAI, 123);
        var settings = new MatchSettings(
            baseline.Mode, baseline.InputScheme, baseline.Difficulty, baseline.Seed,
            baseline.CardDatabase, baseline.PlayerOneFighter, baseline.PlayerTwoFighter,
            baseline.ReactionClaimDurationSeconds, catalog.Catalog);
        using var controller = MatchController.CreateReactionAware(settings);
        Assert.That(controller.InitializeMatch().Success, Is.True);
        PlayerState owner = controller.ActivePlayer;
        var provider = new LegalActionProvider(controller, LegalActionMatchId);
        ClearSchedulingFixtureHandSpecials(controller);
        Assert.That(controller.ResolveBeginDrawWithReactions(owner.PlayerId, 100d).Success,
            Is.True);
        ClearSchedulingFixtureHandSpecials(controller);

        var energy = owner.GetCardsInZone(CardZone.DrawPile)
            .First(card => card.CardType == CardType.Energy);
        var attack = owner.GetCardsInZone(CardZone.DrawPile)
            .First(card => card.CardType == CardType.Attack);
        Assert.That(controller.ZoneManager.TryTransferCard(
            energy.InstanceId, CardZone.DrawPile, CardZone.DiscardPile), Is.True);
        Assert.That(controller.ZoneManager.TryTransferCard(
            attack.InstanceId, CardZone.DrawPile, CardZone.DiscardPile), Is.True);

        var context = LegalContext(controller);
        var command = LegalCard(owner.PlayerId, context,
            GameCommandType.RetrieveDiscardedEnergy, energy.InstanceId);
        int hand = owner.HandCount;

        Assert.That(provider.IsLegal(command, context), Is.True);
        Assert.That(provider.IsLegal(command, context), Is.True);
        Assert.That(provider.IsLegal(LegalCard(owner.PlayerId, context,
            GameCommandType.RetrieveDiscardedEnergy, attack.InstanceId), context), Is.False);
        Assert.That(owner.HandCount, Is.EqualTo(hand));
        Assert.That(controller.ZoneManager.GetZone(energy.InstanceId), Is.EqualTo(CardZone.DiscardPile));
        Assert.That(owner.CardOperations.CanResolveCyrusRetrieval(energy.InstanceId), Is.True);
    }

    [Test]
    public void LegalActions_CleanupSkipClosesEvenWhenNoCardsCanBeExchanged()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartReactionAuthorityMatch(catalog);
        PlayerState owner = EnterReactionAuthorityAttackPhase(controller);
        Assert.That(controller.CompleteAttackPhaseWithReactions(owner.PlayerId, 102d).Success,
            Is.True);

        foreach (CardInstance card in owner.GetCardsInZone(CardZone.Hand).ToArray())
            Assert.That(controller.ZoneManager.TryTransferCard(
                card.InstanceId, CardZone.Hand, CardZone.DiscardPile), Is.True);

        var provider = new LegalActionProvider(controller, LegalActionMatchId);
        var context = LegalContext(controller);
        var skip = GameCommand.ResolveCleanupExchange(
            Guid.NewGuid(), owner.PlayerId, context, null);

        Assert.That(controller.CanOfferCleanupExchange(owner.PlayerId), Is.False);
        Assert.That(provider.IsLegal(skip, context), Is.True);
        Assert.That(provider.IsLegal(GameCommand.ResolveMandatoryCleanup(
            Guid.NewGuid(), owner.PlayerId, context, Array.Empty<int>()), context), Is.False);

        Assert.That(controller.ResolveCleanupExchangeWithReactions(
            owner.PlayerId, null, 103d).Success, Is.True);

        context = LegalContext(controller, 2);
        Assert.That(provider.IsLegal(GameCommand.ResolveCleanupExchange(
            Guid.NewGuid(), owner.PlayerId, context, null), context), Is.False);
        Assert.That(provider.IsLegal(GameCommand.ResolveMandatoryCleanup(
            Guid.NewGuid(), owner.PlayerId, context, Array.Empty<int>()), context), Is.True);

        Assert.That(controller.ResolveMandatoryCleanupWithReactions(
            owner.PlayerId, Array.Empty<int>(), 104d).Success, Is.True);

        context = LegalContext(controller, 3);
        Assert.That(provider.IsLegal(LegalTurn(owner.PlayerId, context,
            GameCommandType.CompleteEndPhase), context), Is.True);
    }

    [Test]
    public void LegalActions_CleanupChecksSelectedCardsAndRequiredCount()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartReactionAuthorityMatch(catalog);
        PlayerState owner = EnterReactionAuthorityAttackPhase(controller);
        PlayerState opponent = controller.Match.GetOpponent(owner.PlayerId);
        Assert.That(controller.CompleteAttackPhaseWithReactions(owner.PlayerId, 102d).Success,
            Is.True);

        // Ensure at least one required discard regardless of initial draws.
        while (owner.HandCount <= owner.HandLimit)
        {
            CardInstance card = owner.GetCardsInZone(CardZone.DrawPile)
                .First(item => item.CardType == CardType.Energy);
            Assert.That(controller.ZoneManager.TryTransferCard(
                card.InstanceId, CardZone.DrawPile, CardZone.Hand), Is.True);
        }

        var provider = new LegalActionProvider(controller, LegalActionMatchId);
        var context = LegalContext(controller);
        int own = controller.GetEligibleCleanupExchangeCards(owner.PlayerId).First().InstanceId;
        int foreign = opponent.GetCardsInZone(CardZone.Hand).First().InstanceId;
        Assert.That(provider.IsLegal(GameCommand.ResolveCleanupExchange(
            Guid.NewGuid(), owner.PlayerId, context, own), context), Is.True);
        Assert.That(provider.IsLegal(GameCommand.ResolveCleanupExchange(
            Guid.NewGuid(), owner.PlayerId, context, foreign), context), Is.False);

        Assert.That(controller.ResolveCleanupExchangeWithReactions(
            owner.PlayerId, null, 103d).Success, Is.True);
        context = LegalContext(controller, 2);
        int required = controller.GetRequiredCleanupDiscardCount(owner.PlayerId).Value;
        Assert.That(required, Is.GreaterThan(0));
        var selected = controller.GetEligibleMandatoryCleanupCards(owner.PlayerId)
            .Take(required).Select(item => item.InstanceId).ToArray();
        var invalid = selected.ToArray();
        invalid[0] = foreign;

        Assert.That(provider.IsLegal(GameCommand.ResolveMandatoryCleanup(
            Guid.NewGuid(), owner.PlayerId, context, selected), context), Is.True);
        Assert.That(provider.IsLegal(GameCommand.ResolveMandatoryCleanup(
            Guid.NewGuid(), owner.PlayerId, context, invalid), context), Is.False);
        Assert.That(provider.IsLegal(GameCommand.ResolveMandatoryCleanup(
            Guid.NewGuid(), owner.PlayerId, context, Array.Empty<int>()), context), Is.False);
    }

    [TestCase(MatchInputScheme.SharedKeyboardMouse)]
    [TestCase(MatchInputScheme.TwoGamepads)]
    [TestCase(MatchInputScheme.MixedKeyboardMouseAndGamepad)]
    public void LegalActions_ReactionOwnershipAndStatesAreReadOnly(MatchInputScheme scheme)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(
            catalog, "Abraxas", MatchMode.LocalPlayerVsPlayer, scheme);
        PlayerState attacker = EnterReactionAuthorityAttackPhase(controller);
        PlayerState defender = GetFinisherDefender(controller);
        var intimidate = PrepareActualSpecialCard(controller, defender,
            SpecialType.Intimidate, SpecialTrigger.AttackDeclared |
            SpecialTrigger.BeforeAttackResolution);
        var sequence = PrepareDamageSequence(controller, attacker, 12);
        Assert.That(controller.DeclareAttackSequenceWithReactions(
            attacker.PlayerId, defender.PlayerId, sequence, 102d).Outcome,
            Is.EqualTo(MatchCommandOutcome.PendingReaction));

        var provider = new LegalActionProvider(controller, LegalActionMatchId);
        var manager = controller.Reactions;
        int window = manager.CurrentWindowId.Value;
        int id = defender.PlayerId;
        var context = LegalContext(controller);
        bool shared = scheme == MatchInputScheme.SharedKeyboardMouse;

        Assert.That(provider.IsLegal(LegalTurn(attacker.PlayerId, context,
            GameCommandType.CompleteAttackPhase), context), Is.False);
        Assert.That(provider.IsLegal(LegalReaction(attacker.PlayerId, context,
            GameCommandType.ClaimReaction, window), context), Is.False);
        Assert.That(provider.IsLegal(LegalReaction(id, context,
            GameCommandType.ClaimReaction, window + 1), context), Is.False);
        Assert.That(provider.IsLegal(LegalReaction(id, context,
            GameCommandType.ConfirmReactionReadiness, window), context), Is.EqualTo(shared));
        Assert.That(provider.IsLegal(LegalReaction(id, context,
            GameCommandType.ClaimReaction, window), context), Is.EqualTo(!shared));

        if (shared)
        {
            Assert.That(manager.TryConfirmReadiness(window, id, 103d), Is.True);
            context = LegalContext(controller, 2);
        }

        var remaining = manager.RemainingClaimSeconds;
        Assert.That(provider.IsLegal(LegalReaction(id, context,
            GameCommandType.ClaimReaction, window), context), Is.True);
        Assert.That(provider.IsLegal(LegalReaction(id, context,
            GameCommandType.DeclineReaction, window), context), Is.True);
        Assert.That(provider.IsLegal(GameCommand.SelectReactionChoice(
            Guid.NewGuid(), id, context, window, new ReactionChoice(intimidate.InstanceId)),
            context), Is.False);
        Assert.That(manager.RemainingClaimSeconds, Is.EqualTo(remaining));
        Assert.That(manager.CurrentState, Is.EqualTo(ReactionWindowState.Available));

        Assert.That(manager.TryClaim(window, id, 104d), Is.True);
        context = LegalContext(controller, 3);
        var choice = manager.GetClaimedChoices(window, id)
            .Single(item => item.CardInstanceId == intimidate.InstanceId);
        var selection = GameCommand.SelectReactionChoice(
            Guid.NewGuid(), id, context, window, choice);

        Assert.That(provider.IsLegal(selection, context), Is.True);
        Assert.That(provider.IsLegal(GameCommand.SelectReactionChoice(
            Guid.NewGuid(), id, context, window, new ReactionChoice(9999)), context), Is.False);
        Assert.That(provider.IsLegal(LegalReaction(id, context,
            GameCommandType.ClaimReaction, window), context), Is.False);
        Assert.That(manager.CurrentState, Is.EqualTo(ReactionWindowState.Claimed));
        Assert.That(controller.ZoneManager.GetZone(intimidate.InstanceId), Is.EqualTo(CardZone.Hand));

        Assert.That(manager.TryDecline(window, id, 105d), Is.True);
        Assert.That(provider.IsLegal(selection, context), Is.False);
        Assert.That(provider.IsLegal(LegalTurn(attacker.PlayerId, context,
            GameCommandType.CompleteAttackPhase), context), Is.False);
        Assert.That(controller.ReactionScheduling.TryAdvanceAndConsume(106d), Is.True);

        context = LegalContext(controller, 4);
        Assert.That(provider.IsLegal(LegalTurn(attacker.PlayerId, context,
            GameCommandType.CompleteAttackPhase), context), Is.True);
    }

    [Test]
    public void LegalActions_TerminalMatchRejectsPreviouslyLegalRequest()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartReactionAuthorityMatch(catalog);
        var provider = new LegalActionProvider(controller, LegalActionMatchId);
        var context = LegalContext(controller);
        var command = LegalTurn(controller.ActivePlayer.PlayerId, context, GameCommandType.BeginDraw);
        Assert.That(provider.IsLegal(command, context), Is.True);
        Assert.That(controller.AbortMatch().Success, Is.True);
        Assert.That(provider.IsLegal(command, context), Is.False);
    }
}

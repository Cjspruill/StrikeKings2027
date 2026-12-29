using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    private static GameCommand ProcessorAction(
        CommandProcessor processor, int playerId, GameCommandType type)
    {
        return processor.GetLegalActions(playerId).Commands
            .First(command => command.Type == type);
    }

    private static CommandProcessingResult SubmitProcessorAction(
        CommandProcessor processor, int playerId, GameCommandType type, double time)
    {
        var command = ProcessorAction(processor, playerId, type);
        var result = processor.Submit(playerId, command, time);
        Assert.That(result.Success, Is.True, result.Outcome.ToString());
        Assert.That(result.WasDispatched, Is.True);
        Assert.That(result.CommandId, Is.EqualTo(command.CommandId));
        return result;
    }

    [Test]
    public void Processor_OneAuthorityPerReactionAwareMatch()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var first = StartEnumerationMatch(catalog);
        using var second = StartEnumerationMatch(catalog);
        using var legacy = CreateOwnershipMatch();

        var processor = first.ParticipantCommands;
        Assert.That(first.ParticipantCommands, Is.SameAs(processor));
        Assert.That(processor.MatchId, Is.Not.EqualTo(Guid.Empty));
        Assert.That(second.ParticipantCommands.MatchId, Is.Not.EqualTo(processor.MatchId));
        Assert.Throws<InvalidOperationException>(() => new CommandProcessor(first));
        Assert.Throws<InvalidOperationException>(() => new CommandProcessor(legacy));
        Assert.Throws<InvalidOperationException>(() =>
            second.AttachParticipantCommandProcessor(processor));
        Assert.Throws<ArgumentNullException>(() => new CommandProcessor(null));
    }

    [Test]
    public void Processor_UninitializedAndTerminalMatchesExposeNoDecision()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var uninitialized = MatchController.CreateReactionAware(
            CreateSettings("Abraxas", "Bones", MatchMode.PlayerVsAI, 123));
        var processor = uninitialized.ParticipantCommands;
        Assert.That(processor.DecisionOwnerId, Is.Null);
        Assert.That(processor.GetLegalActions(uninitialized.PlayerOne.PlayerId).HasActions, Is.False);
        Assert.That(processor.RefreshDecision(100d), Is.False);
        Assert.That(processor.Submit(uninitialized.PlayerOne.PlayerId, null, 100d).Outcome,
            Is.EqualTo(CommandProcessingOutcome.MatchUnavailable));

        using var controller = StartEnumerationMatch(catalog);
        ClearSchedulingFixtureHandSpecials(controller);
        var live = controller.ParticipantCommands;
        int owner = controller.ActivePlayer.PlayerId;
        Assert.That(live.RefreshDecision(100d), Is.True);
        var command = ProcessorAction(live, owner, GameCommandType.BeginDraw);
        Assert.That(controller.AbortMatch().Success, Is.True);
        Assert.That(live.GetLegalActions(owner).HasActions, Is.False);
        Assert.That(live.DecisionOwnerId, Is.Null);
        Assert.That(live.Submit(owner, command, 101d).Outcome,
            Is.EqualTo(CommandProcessingOutcome.MatchUnavailable));
    }

    [Test]
    public void Processor_RepeatedQueriesReuseContextAndConcealItFromNonOwner()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        ClearSchedulingFixtureHandSpecials(controller);
        int owner = controller.ActivePlayer.PlayerId;
        int opponent = controller.Match.GetOpponent(owner).PlayerId;
        var processor = controller.ParticipantCommands;

        Assert.That(processor.RefreshDecision(100d), Is.True);
        var first = processor.GetLegalActions(owner);
        var second = processor.GetLegalActions(owner);
        Assert.That(first.HasActions, Is.True);
        Assert.That(first.Context, Is.EqualTo(second.Context));
        Assert.That(first.Context.MatchId, Is.EqualTo(processor.MatchId));
        Assert.That(first.Context.DecisionVersion, Is.GreaterThan(0));
        Assert.That(processor.DecisionOwnerId, Is.EqualTo(owner));

        var foreign = processor.GetLegalActions(opponent);
        Assert.That(foreign.HasActions, Is.False);
        Assert.That(foreign.Context.IsValid, Is.False);
        Assert.That(processor.GetLegalActions(owner).Context, Is.EqualTo(first.Context));
    }

    [Test]
    public void Processor_NullWrongParticipantForeignContextAndWrongPhaseRejectedBeforeClock()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        ClearSchedulingFixtureHandSpecials(controller);
        var owner = controller.ActivePlayer;
        int id = owner.PlayerId;
        int opponent = controller.Match.GetOpponent(id).PlayerId;
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(100d), Is.True);
        var legal = ProcessorAction(processor, id, GameCommandType.BeginDraw);
        int hand = owner.HandCount;
        int deck = owner.DeckCount;

        var fabricated = GameCommand.CreateTurnAction(Guid.NewGuid(), opponent,
            legal.Context, GameCommandType.BeginDraw);
        var foreignContext = new GameCommandContext(Guid.NewGuid(), legal.Context.TurnNumber,
            legal.Context.RoundNumber, legal.Context.Phase, legal.Context.DecisionVersion);
        var foreign = GameCommand.CreateTurnAction(Guid.NewGuid(), id, foreignContext, GameCommandType.BeginDraw);
        var illegal = GameCommand.CreateTurnAction(Guid.NewGuid(), id, legal.Context, GameCommandType.CompleteEndPhase);
        var futureContext = new GameCommandContext(processor.MatchId, legal.Context.TurnNumber,
            legal.Context.RoundNumber, legal.Context.Phase, legal.Context.DecisionVersion + 1);
        var forgedVersion = GameCommand.CreateTurnAction(Guid.NewGuid(), id, futureContext, GameCommandType.BeginDraw);

        Assert.That(processor.Submit(id, null, 9000d).Outcome, Is.EqualTo(CommandProcessingOutcome.InvalidCommand));
        Assert.That(processor.Submit(opponent, legal, 9001d).Outcome, Is.EqualTo(CommandProcessingOutcome.InvalidParticipant));
        Assert.That(processor.Submit(opponent, fabricated, 9002d).Outcome, Is.EqualTo(CommandProcessingOutcome.NotDecisionOwner));
        Assert.That(processor.Submit(id, foreign, 9003d).Outcome, Is.EqualTo(CommandProcessingOutcome.StaleContext));
        Assert.That(processor.Submit(id, illegal, 9004d).Outcome, Is.EqualTo(CommandProcessingOutcome.IllegalAction));
        Assert.That(processor.Submit(id, forgedVersion, 9005d).Outcome, Is.EqualTo(CommandProcessingOutcome.StaleContext));
        Assert.That(owner.HandCount, Is.EqualTo(hand));
        Assert.That(owner.DeckCount, Is.EqualTo(deck));
        Assert.That(processor.GetLegalActions(id).Context, Is.EqualTo(legal.Context));
        Assert.That(processor.Submit(id, legal, 101d).Success, Is.True);
    }

    [TestCase(double.NaN)]
    [TestCase(double.PositiveInfinity)]
    [TestCase(-1d)]
    [TestCase(99d)]
    public void Processor_InvalidOrBackwardClockDoesNotConsumeCommand(double invalidTime)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        ClearSchedulingFixtureHandSpecials(controller);
        int id = controller.ActivePlayer.PlayerId;
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(100d), Is.True);
        var command = ProcessorAction(processor, id, GameCommandType.BeginDraw);

        var rejected = processor.Submit(id, command, invalidTime);
        Assert.That(rejected.Outcome, Is.EqualTo(CommandProcessingOutcome.ClockOrSchedulerRejected));
        Assert.That(rejected.WasDispatched, Is.False);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.BeginDraw));
        Assert.That(processor.GetLegalActions(id).Context, Is.EqualTo(command.Context));

        Assert.That(processor.Submit(id, command, 101d).Success, Is.True);
    }

    [Test]
    public void Processor_SamePhaseDispatchInvalidatesSnapshotsAndRejectsReplay()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        ClearSchedulingFixtureHandSpecials(controller);
        var owner = controller.ActivePlayer;
        int id = owner.PlayerId;
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(100d), Is.True);
        SubmitProcessorAction(processor, id, GameCommandType.BeginDraw, 100d);
        ClearSchedulingFixtureHandSpecials(controller);
        ClearEnumerationHand(controller, owner);

        var energy = owner.GetCardsInZone(CardZone.DrawPile)
            .Where(card => card.CardType == CardType.Energy).Take(2).ToArray();
        Assert.That(energy.Length, Is.EqualTo(2));
        foreach (var card in energy)
            Assert.That(controller.ZoneManager.TryTransferCard(card.InstanceId,
                CardZone.DrawPile, CardZone.Hand), Is.True);

        Assert.That(processor.RefreshDecision(101d), Is.True);
        var initial = processor.GetLegalActions(id);
        var first = initial.Commands.Single(command => command.Type == GameCommandType.PlaceEnergy &&
            command.CardInstanceId == energy[0].InstanceId);
        var otherOld = initial.Commands.Single(command => command.Type == GameCommandType.PlaceEnergy &&
            command.CardInstanceId == energy[1].InstanceId);

        var placed = processor.Submit(id, first, 101d);
        Assert.That(placed.Outcome, Is.EqualTo(CommandProcessingOutcome.Completed));
        Assert.That(placed.WasDispatched, Is.True);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.EnergyPlacement));
        Assert.That(owner.Energy.AvailableEnergy, Is.EqualTo(1));

        Assert.That(processor.Submit(id, first, 9999d).Outcome, Is.EqualTo(CommandProcessingOutcome.DuplicateCommand));
        Assert.That(processor.Submit(id, otherOld, 9999d).Outcome, Is.EqualTo(CommandProcessingOutcome.StaleContext));

        var current = processor.GetLegalActions(id);
        Assert.That(current.Context.DecisionVersion, Is.GreaterThan(initial.Context.DecisionVersion));
        var second = current.Commands.Single(command => command.Type == GameCommandType.PlaceEnergy);
        var replayWithNewPayload = GameCommand.CreateCardAction(first.CommandId, id,
            current.Context, GameCommandType.PlaceEnergy, energy[1].InstanceId);

        Assert.That(processor.Submit(id, replayWithNewPayload, 9999d).Outcome,
            Is.EqualTo(CommandProcessingOutcome.DuplicateCommand));
        Assert.That(controller.ZoneManager.GetZone(energy[1].InstanceId), Is.EqualTo(CardZone.Hand));
        Assert.That(processor.Submit(id, second, 102d).Success, Is.True);
        Assert.That(owner.Energy.AvailableEnergy, Is.EqualTo(2));
    }

    [Test]
    public void Processor_AuthorityTransitionInvalidatesEvenUnchangedPhase()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        ClearSchedulingFixtureHandSpecials(controller);
        int id = controller.ActivePlayer.PlayerId;
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(100d), Is.True);
        var old = ProcessorAction(processor, id, GameCommandType.BeginDraw);

        processor.InvalidateDecisionForAuthorityTransition();
        var fresh = ProcessorAction(processor, id, GameCommandType.BeginDraw);
        Assert.That(fresh.Context.DecisionVersion, Is.GreaterThan(old.Context.DecisionVersion));
        Assert.That(fresh.Context.Phase, Is.EqualTo(old.Context.Phase));
        Assert.That(processor.Submit(id, old, 9999d).Outcome,
            Is.EqualTo(CommandProcessingOutcome.StaleContext));
        Assert.That(processor.Submit(id, fresh, 101d).Success, Is.True);
    }

    [Test]
    public void Processor_DispatchesCompleteTurnIncludingMandatoryCleanup()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        ClearSchedulingFixtureHandSpecials(controller);
        var owner = controller.ActivePlayer;
        int id = owner.PlayerId;
        int turn = controller.TurnNumber;
        var processor = controller.ParticipantCommands;

        Assert.That(processor.RefreshDecision(100d), Is.True);
        SubmitProcessorAction(processor, id, GameCommandType.BeginDraw, 100d);
        ClearSchedulingFixtureHandSpecials(controller);
        Assert.That(processor.RefreshDecision(101d), Is.True);
        SubmitProcessorAction(processor, id, GameCommandType.CompleteEnergyPhase, 101d);

        Assert.That(processor.RefreshDecision(102d), Is.True);
        SubmitProcessorAction(processor, id, GameCommandType.CompleteAttackPhase, 102d);

        Assert.That(processor.RefreshDecision(103d), Is.True);
        var exchange = processor.GetLegalActions(id).Commands.Single(command =>
            command.Type == GameCommandType.ResolveCleanupExchange && command.CardInstanceId == null);
        Assert.That(processor.Submit(id, exchange, 103d).Success, Is.True);

        Assert.That(processor.RefreshDecision(104d), Is.True);
        var cleanup = processor.GetLegalActions(id);
        Assert.That(cleanup.RequiredCleanupDiscardCount.HasValue, Is.True);
        int[] discards = cleanup.EligibleMandatoryCleanupCardIds
            .Take(cleanup.RequiredCleanupDiscardCount.Value).ToArray();
        var mandatory = cleanup.CreateMandatoryCleanupCommand(Guid.NewGuid(), discards);
        Assert.That(processor.Submit(id, mandatory, 104d).Success, Is.True);
        Assert.That(owner.HandCount, Is.LessThanOrEqualTo(owner.HandLimit));
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.End));

        Assert.That(processor.RefreshDecision(105d), Is.True);
        SubmitProcessorAction(processor, id, GameCommandType.CompleteEndPhase, 105d);
        Assert.That(controller.TurnNumber, Is.EqualTo(turn + 1));
        Assert.That(controller.ActivePlayer.PlayerId, Is.Not.EqualTo(id));
        Assert.That(processor.GetLegalActions(id).HasActions, Is.False);
        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void Processor_ActualCleanupExchangeConsumesSelectedCard()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        Assert.That(controller.CompleteAttackPhaseWithReactions(owner.PlayerId, 102d).Success, Is.True);
        ClearEnumerationHand(controller, owner);
        var card = owner.GetCardsInZone(CardZone.DrawPile).First(item => item.CardType == CardType.Energy);
        Assert.That(controller.ZoneManager.TryTransferCard(card.InstanceId, CardZone.DrawPile, CardZone.Hand), Is.True);
        int count = owner.HandCount;
        int deck = owner.DeckCount;

        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(103d), Is.True);
        var exchange = processor.GetLegalActions(owner.PlayerId).Commands.Single(command =>
            command.Type == GameCommandType.ResolveCleanupExchange && command.CardInstanceId == card.InstanceId);

        Assert.That(processor.Submit(owner.PlayerId, exchange, 103d).Success, Is.True);
        Assert.That(controller.ZoneManager.GetZone(card.InstanceId), Is.EqualTo(CardZone.DiscardPile));
        Assert.That(owner.HandCount, Is.EqualTo(count));
        Assert.That(owner.DeckCount, Is.EqualTo(deck - 1));
        Assert.That(controller.PhaseManager.IsCurrentTurnCleanupExchangeCompleted, Is.True);
    }

    [Test]
    public void Processor_CyrusRetrievalConsumesAbilityAndReleasesResolution()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog, "Cyrus", "Cyrus");
        var owner = EnterReactionAuthorityAttackPhase(controller);
        var energy = owner.GetCardsInZone(CardZone.DrawPile).Where(card => card.CardType == CardType.Energy)
            .Take(2).ToArray();
        Assert.That(energy.Length, Is.EqualTo(2));
        foreach (var card in energy)
            Assert.That(controller.ZoneManager.TryTransferCard(
                card.InstanceId, CardZone.DrawPile, CardZone.DiscardPile), Is.True);

        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var retrieval = processor.GetLegalActions(owner.PlayerId).Commands.Single(command =>
            command.Type == GameCommandType.RetrieveDiscardedEnergy && command.CardInstanceId == energy[0].InstanceId);

        var resolved = processor.Submit(owner.PlayerId, retrieval, 102d);
        Assert.That(resolved.Outcome, Is.EqualTo(CommandProcessingOutcome.Completed));
        Assert.That(resolved.GameplayOutcome, Is.EqualTo(MatchCommandOutcome.Completed));
        Assert.That(resolved.CardOperationOutcome, Is.EqualTo(PlayerCardOperationOutcome.Completed));
        Assert.That(controller.ZoneManager.GetZone(energy[0].InstanceId), Is.EqualTo(CardZone.Hand));
        Assert.That(controller.ZoneManager.GetZone(energy[1].InstanceId), Is.EqualTo(CardZone.DiscardPile));
        Assert.That(owner.CardOperations.CanResolveCyrusRetrieval(energy[1].InstanceId), Is.False);
        Assert.That(processor.GetLegalActions(owner.PlayerId).Commands.Any(command =>
            command.Type == GameCommandType.RetrieveDiscardedEnergy), Is.False);
        Assert.That(controller.IsResolving, Is.False);
        Assert.That(controller.IsExecutingCommand, Is.False);
    }

    [Test]
    public void Processor_NowOrNeverDispatchesOnceAndBurnsEnergy()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        var card = owner.GetCardsInZone(CardZone.Hand).Concat(owner.GetCardsInZone(CardZone.DrawPile))
            .First(item => item.CardType == CardType.NowOrNever);

        if (controller.ZoneManager.GetZone(card.InstanceId) == CardZone.DrawPile)
            Assert.That(controller.ZoneManager.TryTransferCard(
                card.InstanceId, CardZone.DrawPile, CardZone.Hand), Is.True);
        PrepareEnergy(controller, owner, 2);

        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var command = processor.GetLegalActions(owner.PlayerId).Commands.Single(candidate =>
            candidate.Type == GameCommandType.PlayNowOrNever && candidate.CardInstanceId == card.InstanceId);
        var result = processor.Submit(owner.PlayerId, command, 102d);

        Assert.That(result.Success, Is.True);
        Assert.That(result.WasCommitted, Is.True);
        Assert.That(result.WasFinalized, Is.True);
        Assert.That(owner.Energy.AvailableEnergy, Is.Zero);
        Assert.That(controller.ZoneManager.GetZone(card.InstanceId), Is.EqualTo(CardZone.DiscardPile));
        Assert.That(processor.Submit(owner.PlayerId, command, 103d).Outcome,
            Is.EqualTo(controller.IsActive ? CommandProcessingOutcome.DuplicateCommand :
                CommandProcessingOutcome.MatchUnavailable));
    }

    [TestCase(MatchInputScheme.SharedKeyboardMouse)]
    [TestCase(MatchInputScheme.TwoGamepads)]
    [TestCase(MatchInputScheme.MixedKeyboardMouseAndGamepad)]
    public void Processor_InterruptedDeclarationRequiresFreshIdentityAfterReaction(MatchInputScheme scheme)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas", MatchMode.LocalPlayerVsPlayer, scheme);
        var attacker = EnterReactionAuthorityAttackPhase(controller);
        var defender = GetFinisherDefender(controller);
        PrepareActualSpecialCard(controller, defender, SpecialType.Intimidate,
            SpecialTrigger.AttackDeclared | SpecialTrigger.BeforeAttackResolution);
        var attack = PrepareDamageSequence(controller, attacker, 12);
        int cardId = attack.Selections[0].CardInstanceId;

        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var initial = processor.GetLegalActions(attacker.PlayerId);
        var declaration = GameCommand.DeclareAttackSequence(Guid.NewGuid(), attacker.PlayerId,
            initial.Context, defender.PlayerId, attack);

        var waiting = processor.Submit(attacker.PlayerId, declaration, 102d);
        Assert.That(waiting.Outcome, Is.EqualTo(CommandProcessingOutcome.PendingReaction));
        Assert.That(waiting.WasDispatched, Is.True);
        Assert.That(waiting.WasCommitted, Is.False);
        Assert.That(processor.DecisionOwnerId, Is.EqualTo(defender.PlayerId));
        Assert.That(processor.GetLegalActions(attacker.PlayerId).HasActions, Is.False);
        Assert.That(controller.ZoneManager.GetZone(cardId), Is.EqualTo(CardZone.Hand));

        if (scheme == MatchInputScheme.SharedKeyboardMouse)
            SubmitProcessorAction(processor, defender.PlayerId, GameCommandType.ConfirmReactionReadiness, 103d);

        var claim = ProcessorAction(processor, defender.PlayerId, GameCommandType.ClaimReaction);
        var wrongWindow = GameCommand.CreateReactionAction(Guid.NewGuid(), defender.PlayerId,
            claim.Context, GameCommandType.ClaimReaction, claim.ReactionWindowId.Value + 1);
        Assert.That(processor.Submit(defender.PlayerId, wrongWindow, 9999d).Outcome,
            Is.EqualTo(CommandProcessingOutcome.IllegalAction));
        Assert.That(processor.Submit(defender.PlayerId, claim, 104d).Success, Is.True);
        SubmitProcessorAction(processor, defender.PlayerId, GameCommandType.DeclineReaction, 105d);
        Assert.That(processor.DecisionOwnerId, Is.Null);
        Assert.That(processor.RefreshDecision(106d), Is.True);
        Assert.That(processor.DecisionOwnerId, Is.EqualTo(attacker.PlayerId));

        Assert.That(processor.Submit(attacker.PlayerId, declaration, 9999d).Outcome,
            Is.EqualTo(CommandProcessingOutcome.DuplicateCommand));
        var fresh = processor.GetLegalActions(attacker.PlayerId);
        var retry = GameCommand.DeclareAttackSequence(Guid.NewGuid(), attacker.PlayerId,
            fresh.Context, defender.PlayerId, attack);
        var committed = processor.Submit(attacker.PlayerId, retry, 106d);
        Assert.That(committed.Success, Is.True);
        Assert.That(committed.WasCommitted, Is.True);
        Assert.That(controller.IsResolving, Is.True);
        Assert.That(processor.DecisionOwnerId, Is.Null);
        Assert.That(processor.GetLegalActions(attacker.PlayerId).HasActions, Is.False);

        // Trusted legacy fixture completes the automatic operation; the
        // next substep centralizes this engine-only progression.
        var session = controller.Attacks.ActiveSession;
        var begun = controller.BeginAttackAttemptWithReactions(session, 0, 107d);
        Assert.That(begun.Success, Is.True);
        var contact = controller.ResolveAttackContactWithReactions(
            session, begun.OperationResult.Value.Execution, 108d);
        Assert.That(contact.Success, Is.True);
        Assert.That(controller.FinalizeAttackAttemptWithReactions(
            session, contact.OperationResult.Value.Attack, 109d).Success, Is.True);
    }

    [Test]
    public void Processor_ClaimAtDeadlineExpiresBeforeSubmission()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        var card = PrepareActualSpecialCard(controller, owner, SpecialType.Flow);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var claim = ProcessorAction(processor, owner.PlayerId, GameCommandType.ClaimReaction);
        int window = claim.ReactionWindowId.Value;

        var result = processor.Submit(owner.PlayerId, claim,
            102d + controller.Settings.ReactionClaimDurationSeconds);
        Assert.That(result.Outcome, Is.EqualTo(CommandProcessingOutcome.StaleContext));
        Assert.That(result.WasDispatched, Is.False);
        Assert.That(controller.HasPendingReactionDecision, Is.False);
        Assert.That(controller.ReactionScheduling.LastConsumedClosure.WindowId, Is.EqualTo(window));
        Assert.That(controller.ReactionScheduling.LastConsumedClosure.Reason, Is.EqualTo(ReactionWindowCloseReason.Expired));
        Assert.That(controller.ZoneManager.GetZone(card.InstanceId), Is.EqualTo(CardZone.Hand));
        Assert.That(processor.GetLegalActions(owner.PlayerId).Commands.All(command => !command.IsReactionCommand), Is.True);
    }

    [Test]
    public void Processor_ClaimedSelectionIsUntimedAndReentrantInputsCannotAdvanceClock()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        var card = PrepareActualSpecialCard(controller, owner, SpecialType.Flow);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        SubmitProcessorAction(processor, owner.PlayerId, GameCommandType.ClaimReaction, 103d);
        var selection = ProcessorAction(processor, owner.PlayerId, GameCommandType.SelectReactionChoice);

        CommandProcessingOutcome? nested = null;
        bool? refresh = null;
        bool? nestedDiscovery = null;
        Action<CardInstance, CardZone, CardZone> callback = (item, from, to) =>
        {
            if (item.InstanceId != card.InstanceId || to != CardZone.Resolving)
                return;

            nested = processor.Submit(owner.PlayerId, selection, 9000d).Outcome;
            refresh = processor.RefreshDecision(9001d);
            nestedDiscovery = processor.GetLegalActions(owner.PlayerId).HasActions;
        };

        controller.ZoneManager.OnCardZoneChanged += callback;
        CommandProcessingResult selected;
        try
        {
            selected = processor.Submit(owner.PlayerId, selection, 1000d);
        }
        finally
        {
            controller.ZoneManager.OnCardZoneChanged -= callback;
        }

        Assert.That(selected.Success, Is.True);
        Assert.That(selected.WasCommitted, Is.True);
        Assert.That(selected.WasFinalized, Is.True);
        Assert.That(selected.ReactionOutcome, Is.EqualTo(ReactionSelectionOutcome.Resolved));
        Assert.That(nested, Is.EqualTo(CommandProcessingOutcome.CommandInProgress));
        Assert.That(refresh, Is.False);
        Assert.That(nestedDiscovery, Is.False);
        Assert.That(controller.ZoneManager.GetZone(card.InstanceId), Is.EqualTo(CardZone.DiscardPile));
        Assert.That(processor.RefreshDecision(1001d), Is.True);
        Assert.That(processor.GetLegalActions(owner.PlayerId).Commands.All(command => !command.IsReactionCommand), Is.True);
    }

    [Test]
    public void Processor_DispatchesLiveAttackDefenseWithoutGivingTurnControl()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var attacker = EnterReactionAuthorityAttackPhase(controller);
        var defender = GetFinisherDefender(controller);
        var block = PrepareActualSpecialCard(controller, defender, SpecialType.Block,
            SpecialTrigger.BeforeDamage | SpecialTrigger.BeforeDefeat);
        var attack = PrepareDamageSequence(controller, attacker, 12);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var context = processor.GetLegalActions(attacker.PlayerId).Context;
        var declaration = GameCommand.DeclareAttackSequence(Guid.NewGuid(), attacker.PlayerId,
            context, defender.PlayerId, attack);
        Assert.That(processor.Submit(attacker.PlayerId, declaration, 102d).Success, Is.True);

        var session = controller.Attacks.ActiveSession;
        var begun = controller.BeginAttackAttemptWithReactions(session, 0, 103d);
        Assert.That(begun.Success, Is.True);
        var execution = begun.OperationResult.Value.Execution;
        var wait = controller.ResolveAttackContactWithReactions(session, execution, 104d);
        Assert.That(wait.Outcome, Is.EqualTo(MatchCommandOutcome.PendingReaction));

        Assert.That(processor.DecisionOwnerId, Is.EqualTo(defender.PlayerId));
        Assert.That(processor.GetLegalActions(attacker.PlayerId).HasActions, Is.False);
        SubmitProcessorAction(processor, defender.PlayerId, GameCommandType.ClaimReaction, 105d);
        var choice = ProcessorAction(processor, defender.PlayerId, GameCommandType.SelectReactionChoice);
        Assert.That(choice.SelectedReactionChoice.Value.CardInstanceId, Is.EqualTo(block.InstanceId));

        var selected = processor.Submit(defender.PlayerId, choice, 105d);
        Assert.That(selected.Success, Is.True);
        Assert.That(selected.WasFinalized, Is.True);
        Assert.That(controller.IsResolving, Is.True);
        Assert.That(processor.RefreshDecision(106d), Is.True);
        Assert.That(processor.DecisionOwnerId, Is.Null);

        var contact = controller.ResolveAttackContactWithReactions(session, execution, 106d);
        Assert.That(contact.Success, Is.True);
        Assert.That(contact.OperationResult.Value.Attack.DurabilityLost, Is.EqualTo(7));
        Assert.That(controller.FinalizeAttackAttemptWithReactions(session,
            contact.OperationResult.Value.Attack, 107d).Success, Is.True);
        Assert.That(controller.IsResolving, Is.False);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Cleanup));
    }

    [Test]
    public void Processor_RefreshOffersOwnSpecialBeforeExposingTurnActions()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        ClearEnumerationHand(controller, owner);
        PrepareEnergy(controller, owner, 1);
        var attack = PrepareSequence(controller, owner, 2, AttackTier.Tier1);
        ConfigureEnumerationAttack(controller, attack.Selections[0].CardInstanceId, AttackTier.Tier1, 2);
        var flow = PrepareActualSpecialCard(controller, owner, SpecialType.Flow);

        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var before = processor.GetLegalActions(owner.PlayerId);
        Assert.That(before.Commands.All(command => command.IsReactionCommand), Is.True);
        SubmitProcessorAction(processor, owner.PlayerId, GameCommandType.ClaimReaction, 103d);
        var choice = ProcessorAction(processor, owner.PlayerId, GameCommandType.SelectReactionChoice);
        Assert.That(choice.SelectedReactionChoice.Value.CardInstanceId, Is.EqualTo(flow.InstanceId));
        Assert.That(processor.Submit(owner.PlayerId, choice, 103d).Success, Is.True);
        Assert.That(processor.RefreshDecision(104d), Is.True);

        var after = processor.GetLegalActions(owner.PlayerId);
        Assert.That(after.Commands.Any(command => command.Type == GameCommandType.DeclareAttackSequence), Is.True);
        Assert.That(after.Context.DecisionVersion, Is.GreaterThan(before.Context.DecisionVersion));
        Assert.That(owner.Energy.AvailableEnergy, Is.EqualTo(1));
        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);
    }
}

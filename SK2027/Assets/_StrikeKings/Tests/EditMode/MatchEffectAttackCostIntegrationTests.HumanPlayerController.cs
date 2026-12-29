using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    private static PlayerDecisionSnapshot PresentHumanDecision(
        HumanPlayerController human, CommandProcessor processor)
    {
        var decision = CaptureParticipantDecision(processor, human.PlayerId);
        Assert.That(human.SelectCommand(decision), Is.Null);
        Assert.That(human.CurrentDecision, Is.SameAs(decision));
        return decision;
    }

    private static GameCommand TakeHumanAction(
        HumanPlayerController human, CommandProcessor processor,
        PlayerDecisionSnapshot decision, GameCommandType type)
    {
        var choice = decision.LegalActions.Commands.Single(c => c.Type == type);
        Assert.That(human.TryQueueAction(choice), Is.True);
        var returned = human.SelectCommand(CaptureParticipantDecision(processor, human.PlayerId));
        Assert.That(returned, Is.Not.Null);
        Assert.That(returned.Type, Is.EqualTo(type));
        Assert.That(returned.Context, Is.EqualTo(decision.Context));
        Assert.That(human.CurrentDecision, Is.Null);
        Assert.That(human.HasPendingSelection, Is.False);
        return returned;
    }

    [Test]
    public void HumanController_RequiresAssignedParticipantAndMatch()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new HumanPlayerController(-1, Guid.NewGuid()));
        Assert.Throws<ArgumentException>(() => new HumanPlayerController(0, Guid.Empty));
        Guid matchId = Guid.NewGuid();
        var human = new HumanPlayerController(0, matchId);
        IPlayerController common = human;
        Assert.That(common.PlayerId, Is.EqualTo(0));
        Assert.That(human.MatchId, Is.EqualTo(matchId));
        Assert.That(human.CurrentDecision, Is.Null);
        Assert.That(human.HasPendingSelection, Is.False);
        Assert.That(human.SelectCommand(null), Is.Null);
        Assert.That(human.TryQueueAction(null), Is.False);
    }

    [Test]
    public void HumanController_WaitsEvenForSingleActionAndOnlyHostCanExecute()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        ClearSchedulingFixtureHandSpecials(controller);
        var owner = controller.ActivePlayer;
        var processor = controller.ParticipantCommands;
        var human = new HumanPlayerController(owner.PlayerId, processor.MatchId);
        Assert.That(processor.RefreshDecision(100d), Is.True);
        var decision = PresentHumanDecision(human, processor);
        var command = decision.LegalActions.Commands.Single();
        Assert.That(command.Type, Is.EqualTo(GameCommandType.BeginDraw));
        int hand = owner.HandCount;
        int deck = owner.DeckCount;

        Assert.That(human.SelectCommand(decision), Is.Null);
        Assert.That(human.TryQueueAction(command), Is.True);
        Assert.That(human.HasPendingSelection, Is.True);
        Assert.That(human.SelectCommand(decision), Is.SameAs(command));
        Assert.That(human.CurrentDecision, Is.Null);
        Assert.That(human.HasPendingSelection, Is.False);
        Assert.That(owner.HandCount, Is.EqualTo(hand));
        Assert.That(owner.DeckCount, Is.EqualTo(deck));
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.BeginDraw));

        // Polling the exact old snapshot does not emit a second command,
        // and the same offered command identity cannot be queued again.
        Assert.That(human.SelectCommand(decision), Is.Null);
        Assert.That(human.TryQueueAction(command), Is.False);
        Assert.That(processor.Submit(owner.PlayerId, command, 100d).Success, Is.True);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.EnergyPlacement));
        Assert.That(processor.Submit(owner.PlayerId, command, 101d).Outcome,
            Is.EqualTo(CommandProcessingOutcome.DuplicateCommand));
    }

    [Test]
    public void HumanController_RepeatedEqualContextRefreshMatchesFullIntentNotGuid()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        ClearSchedulingFixtureHandSpecials(controller);
        var owner = controller.ActivePlayer;
        var processor = controller.ParticipantCommands;
        var human = new HumanPlayerController(owner.PlayerId, processor.MatchId);
        Assert.That(processor.RefreshDecision(100d), Is.True);
        var first = PresentHumanDecision(human, processor);
        var oldCandidate = first.LegalActions.Commands.Single();
        var updated = PresentHumanDecision(human, processor);
        var updatedCandidate = updated.LegalActions.Commands.Single();
        Assert.That(updated.Context, Is.EqualTo(first.Context));
        Assert.That(updatedCandidate.CommandId, Is.Not.EqualTo(oldCandidate.CommandId));

        // UI cached the prior frame's candidate; queue the corresponding
        // current offered candidate, not the caller's old GUID.
        Assert.That(human.TryQueueAction(oldCandidate), Is.True);
        var latest = CaptureParticipantDecision(processor, owner.PlayerId);
        Assert.That(human.SelectCommand(latest), Is.SameAs(updatedCandidate));
        Assert.That(processor.Submit(owner.PlayerId, updatedCandidate, 100d).Success, Is.True);
    }

    [Test]
    public void HumanController_ExplicitRetryRequiresFreshOfferWithoutReplayingEmittedId()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        ClearSchedulingFixtureHandSpecials(controller);
        var processor = controller.ParticipantCommands;
        int id = controller.ActivePlayer.PlayerId;
        var human = new HumanPlayerController(id, processor.MatchId);
        Assert.That(processor.RefreshDecision(100d), Is.True);
        var original = PresentHumanDecision(human, processor);
        var option = original.LegalActions.Commands.Single();
        Assert.That(human.TryQueueAction(option), Is.True);
        var emitted = human.SelectCommand(original);
        Assert.That(emitted, Is.Not.Null);

        // A rejected pre-dispatch timestamp leaves the authority context
        // intact. A fresh offer plus explicit input is required to retry.
        Assert.That(processor.Submit(id, emitted, double.NaN).Outcome,
            Is.EqualTo(CommandProcessingOutcome.ClockOrSchedulerRejected));
        var fresh = PresentHumanDecision(human, processor);
        Assert.That(fresh.Context, Is.EqualTo(original.Context));
        Assert.That(human.TryQueueAction(option), Is.True);
        var retry = human.SelectCommand(fresh);
        Assert.That(retry.CommandId, Is.Not.EqualTo(emitted.CommandId));
        Assert.That(processor.Submit(id, retry, 100d).Success, Is.True);
    }

    [Test]
    public void HumanController_RejectsInvalidActionAndDoesNotSilentlyReplacePendingChoice()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        ClearSchedulingFixtureHandSpecials(controller);
        var processor = controller.ParticipantCommands;
        int id = controller.ActivePlayer.PlayerId;
        var human = new HumanPlayerController(id, processor.MatchId);
        Assert.That(processor.RefreshDecision(100d), Is.True);
        var decision = PresentHumanDecision(human, processor);
        var option = decision.LegalActions.Commands.Single();
        var illegal = GameCommand.CreateTurnAction(Guid.NewGuid(), id,
            decision.Context, GameCommandType.CompleteAttackPhase);

        Assert.That(human.TryQueueAction(illegal), Is.False);
        Assert.That(human.TryQueueMandatoryCleanup(decision.Context, Array.Empty<int>()), Is.False);
        Assert.That(human.HasPendingSelection, Is.False);
        Assert.That(human.TryQueueAction(option), Is.True);
        Assert.That(human.TryQueueAction(option), Is.False);
        Assert.That(human.TryQueueAction(illegal), Is.False);
        Assert.That(human.HasPendingSelection, Is.True);
        Assert.That(human.TryCancelPendingSelection(default(GameCommandContext)), Is.False);
        Assert.That(human.TryCancelPendingSelection(decision.Context), Is.True);
        Assert.That(human.TryCancelPendingSelection(decision.Context), Is.False);
        Assert.That(human.SelectCommand(decision), Is.Null);
        Assert.That(human.TryQueueAction(option), Is.True);
        Assert.That(human.SelectCommand(decision), Is.SameAs(option));
    }

    [Test]
    public void HumanController_ClearDecisionDropsPendingInputAndPrivateView()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        ClearSchedulingFixtureHandSpecials(controller);
        var processor = controller.ParticipantCommands;
        int id = controller.ActivePlayer.PlayerId;
        var human = new HumanPlayerController(id, processor.MatchId);
        Assert.That(processor.RefreshDecision(100d), Is.True);
        var decision = PresentHumanDecision(human, processor);
        Assert.That(human.TryQueueAction(decision.LegalActions.Commands.Single()), Is.True);
        human.ClearDecision();
        human.ClearDecision();
        Assert.That(human.CurrentDecision, Is.Null);
        Assert.That(human.HasPendingSelection, Is.False);
        Assert.That(human.TryQueueAction(decision.LegalActions.Commands.Single()), Is.False);
        // The host may re-present the still-authorized view after a
        // temporary concealment, but no canceled input reappears.
        Assert.That(human.SelectCommand(decision), Is.Null);
        Assert.That(human.CurrentDecision, Is.SameAs(decision));
        Assert.That(human.HasPendingSelection, Is.False);
    }

    [Test]
    public void HumanController_ForeignParticipantAndMatchCannotQueueOrRevealView()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var first = StartEnumerationMatch(catalog);
        using var second = StartEnumerationMatch(catalog);
        ClearSchedulingFixtureHandSpecials(first);
        ClearSchedulingFixtureHandSpecials(second);
        var processor = first.ParticipantCommands;
        var otherProcessor = second.ParticipantCommands;
        int id = first.ActivePlayer.PlayerId;
        int otherId = first.Match.GetOpponent(id).PlayerId;
        var human = new HumanPlayerController(id, processor.MatchId);
        var otherHuman = new HumanPlayerController(otherId, processor.MatchId);
        Assert.That(processor.RefreshDecision(100d), Is.True);
        Assert.That(otherProcessor.RefreshDecision(100d), Is.True);
        var decision = PresentHumanDecision(human, processor);
        var option = decision.LegalActions.Commands.Single();
        var foreign = CaptureParticipantDecision(otherProcessor, second.ActivePlayer.PlayerId);

        Assert.That(otherHuman.SelectCommand(decision), Is.Null);
        Assert.That(otherHuman.CurrentDecision, Is.Null);
        Assert.That(otherHuman.TryQueueAction(option), Is.False);
        Assert.That(human.TryQueueAction(foreign.LegalActions.Commands.Single()), Is.False);
        var impersonated = GameCommand.CreateTurnAction(Guid.NewGuid(), otherId,
            decision.Context, GameCommandType.BeginDraw);
        Assert.That(human.TryQueueAction(impersonated), Is.False);
        Assert.That(human.TryQueueAction(option), Is.True);
        Assert.That(human.SelectCommand(foreign), Is.Null);
        Assert.That(human.CurrentDecision, Is.Null);
        Assert.That(human.HasPendingSelection, Is.False);
        Assert.That(human.SelectCommand(decision), Is.Null);
        Assert.That(human.HasPendingSelection, Is.False);
    }

    [Test]
    public void HumanController_NewerDecisionDiscardsQueueAndRejectsHistoricalSnapshot()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        ClearSchedulingFixtureHandSpecials(controller);
        var processor = controller.ParticipantCommands;
        int id = controller.ActivePlayer.PlayerId;
        var human = new HumanPlayerController(id, processor.MatchId);
        Assert.That(processor.RefreshDecision(100d), Is.True);
        var first = PresentHumanDecision(human, processor);
        var firstCommand = first.LegalActions.Commands.Single();
        Assert.That(human.TryQueueAction(firstCommand), Is.True);

        // Simulate a host-authorized transition before polling the pending
        // UI choice. The older decision's request must be discarded.
        Assert.That(processor.Submit(id, firstCommand, 100d).Success, Is.True);
        ClearSchedulingFixtureHandSpecials(controller);
        Assert.That(processor.RefreshDecision(101d), Is.True);
        var next = PresentHumanDecision(human, processor);
        Assert.That(next.Context.DecisionVersion, Is.GreaterThan(first.Context.DecisionVersion));
        Assert.That(human.HasPendingSelection, Is.False);
        Assert.That(human.TryQueueAction(firstCommand), Is.False);
        Assert.That(human.SelectCommand(first), Is.Null);
        Assert.That(human.CurrentDecision, Is.Null);
        Assert.That(human.SelectCommand(next), Is.Null);
        Assert.That(human.CurrentDecision, Is.SameAs(next));
    }

    [Test]
    public void HumanController_PendingCardMustStillBeOfferedOnEqualContextRefresh()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        ClearSchedulingFixtureHandSpecials(controller);
        var owner = controller.ActivePlayer;
        int id = owner.PlayerId;
        var opponent = controller.Match.GetOpponent(id);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(100d), Is.True);
        SubmitProcessorAction(processor, id, GameCommandType.BeginDraw, 100d);
        ClearSchedulingFixtureHandSpecials(controller);
        ClearEnumerationHand(controller, owner);
        var card = owner.GetCardsInZone(CardZone.DrawPile).First(c => c.CardType == CardType.Energy);
        Assert.That(controller.ZoneManager.TryTransferCard(card.InstanceId, CardZone.DrawPile, CardZone.Hand), Is.True);
        var foreign = opponent.GetCardsInZone(CardZone.DrawPile).First(c => c.CardType == CardType.Energy);

        var human = new HumanPlayerController(id, processor.MatchId);
        Assert.That(processor.RefreshDecision(101d), Is.True);
        var decision = PresentHumanDecision(human, processor);
        var place = decision.LegalActions.Commands.Single(c =>
            c.Type == GameCommandType.PlaceEnergy && c.CardInstanceId == card.InstanceId);
        var wrong = GameCommand.CreateCardAction(Guid.NewGuid(), id, decision.Context,
            GameCommandType.PlaceEnergy, foreign.InstanceId);
        Assert.That(human.TryQueueAction(wrong), Is.False);
        Assert.That(human.TryQueueAction(place), Is.True);

        // A fixture-level state change removes the candidate without a P07
        // dispatch, so the version is still the same. Revalidate payload
        // against the new legal actions rather than trusting the version alone.
        Assert.That(controller.ZoneManager.TryTransferCard(card.InstanceId, CardZone.Hand, CardZone.DiscardPile), Is.True);
        var refreshed = CaptureParticipantDecision(processor, id);
        Assert.That(refreshed.Context, Is.EqualTo(decision.Context));
        Assert.That(human.SelectCommand(refreshed), Is.Null);
        Assert.That(human.HasPendingSelection, Is.False);
        Assert.That(human.TryQueueAction(place), Is.False);
        var complete = TakeHumanAction(human, processor, refreshed, GameCommandType.CompleteEnergyPhase);
        Assert.That(processor.Submit(id, complete, 101d).Success, Is.True);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Attack));
    }

    [Test]
    public void HumanController_AttackPreservesOrderedCardsTiersAndSubstitutionIntent()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var attacker = EnterReactionAuthorityAttackPhase(controller);
        var defender = GetFinisherDefender(controller);
        ClearEnumerationHand(controller, attacker);
        var sequence = PrepareDamageSequence(controller, attacker, 4, 5);
        int firstId = sequence.Selections[0].CardInstanceId;
        int secondId = sequence.Selections[1].CardInstanceId;
        ConfigureEnumerationAttack(controller, firstId, AttackTier.Tier1);
        ConfigureEnumerationAttack(controller, secondId, AttackTier.Tier2);
        var processor = controller.ParticipantCommands;
        var human = new HumanPlayerController(attacker.PlayerId, processor.MatchId);
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var decision = PresentHumanDecision(human, processor);

        GameCommand Request(AttackSelection first, AttackSelection second) =>
            GameCommand.DeclareAttackSequence(Guid.NewGuid(), attacker.PlayerId,
                decision.Context, defender.PlayerId, new AttackSequenceSelection(new[] { first, second }));

        var wrongTier = Request(new AttackSelection(firstId, AttackTier.Tier3),
            new AttackSelection(secondId, AttackTier.Tier2));
        var wrongSubstitution = Request(new AttackSelection(firstId, AttackTier.Tier1, true),
            new AttackSelection(secondId, AttackTier.Tier2));
        Assert.That(human.TryQueueAction(wrongTier), Is.False);
        Assert.That(human.TryQueueAction(wrongSubstitution), Is.False);

        var requested = Request(new AttackSelection(firstId, AttackTier.Tier1),
            new AttackSelection(secondId, AttackTier.Tier2));
        var offered = decision.LegalActions.Commands.Single(c =>
            c.Type == GameCommandType.DeclareAttackSequence && c.AttackSequence.Count == 2 &&
            c.AttackSequence.Selections[0].CardInstanceId == firstId &&
            c.AttackSequence.Selections[1].CardInstanceId == secondId &&
            c.AttackSequence.Selections[0].AssignedTier == AttackTier.Tier1 &&
            c.AttackSequence.Selections[1].AssignedTier == AttackTier.Tier2 &&
            !c.AttackSequence.Selections[0].RequestsTierSubstitution &&
            !c.AttackSequence.Selections[1].RequestsTierSubstitution);
        Assert.That(human.TryQueueAction(requested), Is.True);
        var selected = human.SelectCommand(CaptureParticipantDecision(processor, attacker.PlayerId));
        Assert.That(selected, Is.SameAs(offered));
        Assert.That(selected.CommandId, Is.Not.EqualTo(requested.CommandId));
        Assert.That(selected.AttackSequence.Selections.Select(c => c.CardInstanceId),
            Is.EqualTo(new[] { firstId, secondId }));
        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);
        Assert.That(processor.Submit(attacker.PlayerId, selected, 102d).Success, Is.True);
        Assert.That(controller.IsResolving, Is.True);

        AssertAutomaticTick(processor, 103d, AutomaticResolutionOperation.BeginAttackAttempt);
        AssertAutomaticTick(processor, 104d, AutomaticResolutionOperation.ResolveAttackContact);
        AssertAutomaticTick(processor, 105d, AutomaticResolutionOperation.FinalizeAttackAttempt);
        AssertAutomaticTick(processor, 106d, AutomaticResolutionOperation.BeginAttackAttempt);
        AssertAutomaticTick(processor, 107d, AutomaticResolutionOperation.ResolveAttackContact);
        AssertAutomaticTick(processor, 108d, AutomaticResolutionOperation.FinalizeAttackAttempt);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Cleanup));
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    public void HumanController_MandatoryCleanupRequiresExplicitExactOrderedCopy(int excess)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        int id = owner.PlayerId;
        var processor = controller.ParticipantCommands;
        var human = new HumanPlayerController(id, processor.MatchId);
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var attack = PresentHumanDecision(human, processor);
        var pass = TakeHumanAction(human, processor, attack, GameCommandType.CompleteAttackPhase);
        Assert.That(processor.Submit(id, pass, 102d).Success, Is.True);
        ClearEnumerationHand(controller, owner);

        int count = owner.HandLimit + excess;
        var cards = owner.GetCardsInZone(CardZone.DrawPile)
            .Where(c => c.CardType != CardType.Special).Take(count).ToArray();
        Assert.That(cards.Length, Is.EqualTo(count));
        foreach (var card in cards)
            Assert.That(controller.ZoneManager.TryTransferCard(card.InstanceId, CardZone.DrawPile, CardZone.Hand), Is.True);
        Assert.That(processor.RefreshDecision(103d), Is.True);

        var exchange = PresentHumanDecision(human, processor);
        var skip = exchange.LegalActions.Commands.Single(c =>
            c.Type == GameCommandType.ResolveCleanupExchange && c.CardInstanceId == null);
        Assert.That(human.TryQueueAction(skip), Is.True);
        var skipped = human.SelectCommand(CaptureParticipantDecision(processor, id));
        Assert.That(processor.Submit(id, skipped, 103d).Success, Is.True);
        Assert.That(processor.RefreshDecision(104d), Is.True);

        var cleanup = PresentHumanDecision(human, processor);
        Assert.That(cleanup.LegalActions.RequiredCleanupDiscardCount, Is.EqualTo(excess));
        Assert.That(human.SelectCommand(cleanup), Is.Null);
        Assert.That(human.TryQueueMandatoryCleanup(cleanup.Context, null), Is.False);
        Assert.That(human.TryQueueMandatoryCleanup(exchange.Context, Array.Empty<int>()), Is.False);
        var eligible = cleanup.LegalActions.EligibleMandatoryCleanupCardIds;
        var selected = eligible.Take(excess).Reverse().ToList();
        int[] expected = selected.ToArray();
        // No cards may be eligible when the required discard count is zero.
        // Build an oversized selection from the actual hand, not the eligible
        // set, so the invalid-count assertion also tests a genuinely invalid
        // selection for the zero-discard case.
        var invalidCount = owner.GetCardsInZone(CardZone.Hand)
            .Take(excess + 1).Select(card => card.InstanceId).ToArray();
        Assert.That(invalidCount.Length, Is.EqualTo(excess + 1));
        Assert.That(human.TryQueueMandatoryCleanup(cleanup.Context, invalidCount), Is.False);
        if (excess > 0)
        {
            int foreignId = controller.Match.GetOpponent(id).GetCardsInZone(CardZone.DrawPile)[0].InstanceId;
            var wrong = selected.ToArray();
            wrong[0] = foreignId;
            Assert.That(human.TryQueueMandatoryCleanup(cleanup.Context, wrong), Is.False);
        }
        if (excess > 1)
            Assert.That(human.TryQueueMandatoryCleanup(cleanup.Context,
                new[] { selected[0], selected[0] }), Is.False);

        // A compound action cannot bypass its dedicated selection contract.
        var external = GameCommand.ResolveMandatoryCleanup(Guid.NewGuid(), id, cleanup.Context, selected);
        Assert.That(human.TryQueueAction(external), Is.False);
        Assert.That(human.TryQueueMandatoryCleanup(cleanup.Context, selected), Is.True);
        selected.Clear();
        Assert.That(human.TryQueueMandatoryCleanup(cleanup.Context, expected), Is.False);
        var mandatory = human.SelectCommand(CaptureParticipantDecision(processor, id));
        Assert.That(mandatory.Type, Is.EqualTo(GameCommandType.ResolveMandatoryCleanup));
        Assert.That(mandatory.CleanupCardInstanceIds, Is.EqualTo(expected));
        Assert.That(mandatory.Context, Is.EqualTo(cleanup.Context));
        Assert.That(owner.HandCount, Is.EqualTo(count));
        Assert.That(processor.Submit(id, mandatory, 104d).Success, Is.True);
        Assert.That(owner.HandCount, Is.LessThanOrEqualTo(owner.HandLimit));
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.End));
    }

    [Test]
    public void HumanController_ClaimAndSelectionAreSeparateExplicitDecisions()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        var flow = PrepareActualSpecialCard(controller, owner, SpecialType.Flow);
        int id = owner.PlayerId;
        var processor = controller.ParticipantCommands;
        var human = new HumanPlayerController(id, processor.MatchId);
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var available = PresentHumanDecision(human, processor);
        Assert.That(available.Reaction.State, Is.EqualTo(ReactionWindowState.Available));
        Assert.That(available.PrivateCardsVisible, Is.False);

        var premature = GameCommand.SelectReactionChoice(Guid.NewGuid(), id, available.Context,
            available.Reaction.WindowId, new ReactionChoice(flow.InstanceId, FightOrFlightChoice.None));
        var wrongWindow = GameCommand.CreateReactionAction(Guid.NewGuid(), id, available.Context,
            GameCommandType.ClaimReaction, available.Reaction.WindowId + 1);
        Assert.That(human.TryQueueAction(premature), Is.False);
        Assert.That(human.TryQueueAction(wrongWindow), Is.False);
        var claim = TakeHumanAction(human, processor, available, GameCommandType.ClaimReaction);
        Assert.That(processor.Submit(id, claim, 103d).Success, Is.True);
        var claimed = PresentHumanDecision(human, processor);
        Assert.That(claimed.PrivateCardsVisible, Is.True);
        Assert.That(claimed.Reaction.State, Is.EqualTo(ReactionWindowState.Claimed));
        Assert.That(claimed.Context, Is.Not.EqualTo(available.Context));
        Assert.That(human.TryQueueAction(claim), Is.False);
        Assert.That(human.SelectCommand(claimed), Is.Null);

        var selected = TakeHumanAction(human, processor, claimed, GameCommandType.SelectReactionChoice);
        Assert.That(selected.SelectedReactionChoice.Value.CardInstanceId, Is.EqualTo(flow.InstanceId));
        Assert.That(processor.Submit(id, selected, 1000d).Success, Is.True);
        Assert.That(controller.ZoneManager.GetZone(flow.InstanceId), Is.EqualTo(CardZone.DiscardPile));
        Assert.That(processor.RefreshDecision(1001d), Is.True);
        var resumed = PresentHumanDecision(human, processor);
        Assert.That(resumed.Reaction, Is.Null);
        Assert.That(human.TryQueueAction(selected), Is.False);
    }

    [Test]
    public void HumanController_ExpiredClaimIsDroppedWhenHostRefreshesDecision()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        var flow = PrepareActualSpecialCard(controller, owner, SpecialType.Flow);
        var processor = controller.ParticipantCommands;
        int id = owner.PlayerId;
        var human = new HumanPlayerController(id, processor.MatchId);
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var available = PresentHumanDecision(human, processor);
        var claim = available.LegalActions.Commands.Single(c => c.Type == GameCommandType.ClaimReaction);
        Assert.That(human.TryQueueAction(claim), Is.True);
        Assert.That(processor.RefreshDecision(102d + controller.Settings.ReactionClaimDurationSeconds), Is.True);
        var resumed = PresentHumanDecision(human, processor);
        Assert.That(resumed.Reaction, Is.Null);
        Assert.That(human.HasPendingSelection, Is.False);
        Assert.That(human.TryQueueAction(claim), Is.False);
        Assert.That(controller.ZoneManager.GetZone(flow.InstanceId), Is.EqualTo(CardZone.Hand));
        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);
    }

    [Test]
    public void HumanController_TwoLocalParticipantsKeepReadinessAndPrivateViewsIsolated()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas",
            MatchMode.LocalPlayerVsPlayer, MatchInputScheme.SharedKeyboardMouse);
        var attacker = EnterReactionAuthorityAttackPhase(controller);
        var defender = GetFinisherDefender(controller);
        var intimidate = PrepareActualSpecialCard(controller, defender, SpecialType.Intimidate,
            SpecialTrigger.AttackDeclared | SpecialTrigger.BeforeAttackResolution);
        var sequence = PrepareDamageSequence(controller, attacker, 12);
        int cardId = sequence.Selections[0].CardInstanceId;
        var processor = controller.ParticipantCommands;
        var humanAttacker = new HumanPlayerController(attacker.PlayerId, processor.MatchId);
        var humanDefender = new HumanPlayerController(defender.PlayerId, processor.MatchId);
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var attacking = PresentHumanDecision(humanAttacker, processor);
        var declaration = GameCommand.DeclareAttackSequence(Guid.NewGuid(), attacker.PlayerId,
            attacking.Context, defender.PlayerId, sequence);

        Assert.That(humanDefender.SelectCommand(attacking), Is.Null);
        Assert.That(humanDefender.CurrentDecision, Is.Null);
        Assert.That(humanAttacker.TryQueueAction(declaration), Is.True);
        var selected = humanAttacker.SelectCommand(CaptureParticipantDecision(processor, attacker.PlayerId));
        Assert.That(processor.Submit(attacker.PlayerId, selected, 102d).Outcome,
            Is.EqualTo(CommandProcessingOutcome.PendingReaction));
        humanAttacker.ClearDecision();
        Assert.That(humanAttacker.CurrentDecision, Is.Null);
        var readiness = PresentHumanDecision(humanDefender, processor);
        Assert.That(readiness.Reaction.State, Is.EqualTo(ReactionWindowState.AwaitingReadiness));
        Assert.That(readiness.OwnHand, Is.Empty);
        Assert.That(humanAttacker.SelectCommand(readiness), Is.Null);
        Assert.That(humanAttacker.CurrentDecision, Is.Null);
        var ready = TakeHumanAction(humanDefender, processor, readiness,
            GameCommandType.ConfirmReactionReadiness);
        Assert.That(processor.Submit(defender.PlayerId, ready, 500d).Success, Is.True);

        var available = PresentHumanDecision(humanDefender, processor);
        Assert.That(available.Reaction.State, Is.EqualTo(ReactionWindowState.Available));
        Assert.That(humanDefender.TryQueueAction(ready), Is.False);
        var claim = TakeHumanAction(humanDefender, processor, available, GameCommandType.ClaimReaction);
        Assert.That(processor.Submit(defender.PlayerId, claim, 501d).Success, Is.True);
        var claimed = PresentHumanDecision(humanDefender, processor);
        Assert.That(claimed.FindOwnCard(intimidate.InstanceId), Is.Not.Null);
        Assert.That(claimed.FindOwnCard(cardId), Is.Null);
        Assert.That(humanAttacker.SelectCommand(claimed), Is.Null);

        var decline = TakeHumanAction(humanDefender, processor, claimed, GameCommandType.DeclineReaction);
        Assert.That(processor.Submit(defender.PlayerId, decline, 502d).Success, Is.True);
        humanDefender.ClearDecision();
        Assert.That(processor.RefreshDecision(503d), Is.True);
        var restored = PresentHumanDecision(humanAttacker, processor);
        Assert.That(restored.FindOwnCard(cardId), Is.Not.Null);
        Assert.That(humanAttacker.TryQueueAction(selected), Is.False);
        Assert.That(humanDefender.CurrentDecision, Is.Null);
        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);
    }

    [Test]
    public void HumanController_TerminalHostClearsBufferedDecisionWithoutExecution()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        ClearSchedulingFixtureHandSpecials(controller);
        var processor = controller.ParticipantCommands;
        int id = controller.ActivePlayer.PlayerId;
        var human = new HumanPlayerController(id, processor.MatchId);
        Assert.That(processor.RefreshDecision(100d), Is.True);
        var decision = PresentHumanDecision(human, processor);
        var option = decision.LegalActions.Commands.Single();
        Assert.That(human.TryQueueAction(option), Is.True);
        Assert.That(controller.AbortMatch().Success, Is.True);
        Assert.That(processor.TryGetDecisionSnapshot(id, out var unavailable), Is.False);
        Assert.That(human.SelectCommand(unavailable), Is.Null);
        Assert.That(human.CurrentDecision, Is.Null);
        Assert.That(human.HasPendingSelection, Is.False);
        Assert.That(human.TryQueueAction(option), Is.False);
    }
}

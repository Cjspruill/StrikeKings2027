using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;
using UnityEditor;

public partial class MatchEffectAttackCostIntegrationTests
{
    private static PlayerDecisionSnapshot CaptureParticipantDecision(
        CommandProcessor processor, int playerId)
    {
        Assert.That(processor.TryGetDecisionSnapshot(playerId, out var decision), Is.True);
        Assert.That(decision, Is.Not.Null);
        Assert.That(decision.PlayerId, Is.EqualTo(playerId));
        Assert.That(decision.Context.IsValid, Is.True);
        return decision;
    }

    private static void AssertNoParticipantDecision(CommandProcessor processor, int playerId)
    {
        Assert.That(processor.TryGetDecisionSnapshot(playerId, out var decision), Is.False);
        Assert.That(decision, Is.Null);
    }

    private sealed class SnapshotTestController : IPlayerController
    {
        public int PlayerId { get; }
        public PlayerDecisionSnapshot LastDecision { get; private set; }
        private readonly bool wait;

        public SnapshotTestController(int playerId, bool wait = false)
        {
            PlayerId = playerId;
            this.wait = wait;
        }

        public GameCommand SelectCommand(PlayerDecisionSnapshot decision)
        {
            LastDecision = decision;
            return wait || decision.PlayerId != PlayerId
                ? null : decision.LegalActions.Commands.FirstOrDefault();
        }
    }

    [Test]
    public void ParticipantSnapshot_UninitializedAndAbortedExposeNothing()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var uninitialized = MatchController.CreateReactionAware(
            CreateSettings("Abraxas", "Bones", MatchMode.PlayerVsAI, 123));
        var uninitializedProcessor = uninitialized.ParticipantCommands;
        AssertNoParticipantDecision(uninitializedProcessor, uninitialized.PlayerOne.PlayerId);
        AssertNoParticipantDecision(uninitializedProcessor, uninitialized.PlayerTwo.PlayerId);

        using var controller = StartEnumerationMatch(catalog);
        ClearSchedulingFixtureHandSpecials(controller);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(100d), Is.True);
        var owner = controller.ActivePlayer;
        CaptureParticipantDecision(processor, owner.PlayerId);
        Assert.That(controller.AbortMatch().Success, Is.True);
        AssertNoParticipantDecision(processor, owner.PlayerId);
        AssertNoParticipantDecision(processor, controller.Match.GetOpponent(owner.PlayerId).PlayerId);
    }

    [Test]
    public void ParticipantSnapshot_OwnerOnlyIncludesPublicOpponentAndOwnPrivateCards()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        ClearSchedulingFixtureHandSpecials(controller);
        var owner = controller.ActivePlayer;
        var opponent = controller.Match.GetOpponent(owner.PlayerId);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(100d), Is.True);

        var view = CaptureParticipantDecision(processor, owner.PlayerId);
        Assert.That(view.TurnOwnerId, Is.EqualTo(owner.PlayerId));
        Assert.That(view.Reaction, Is.Null);
        Assert.That(view.PrivateCardsVisible, Is.True);
        Assert.That(view.Self.HandCount, Is.EqualTo(owner.HandCount));
        Assert.That(view.Self.DeckCount, Is.EqualTo(owner.DeckCount));
        Assert.That(view.Self.FighterId, Is.EqualTo(owner.Fighter.FighterId));
        Assert.That(view.Self.Durability, Is.EqualTo(owner.Durability.CurrentDurability));
        Assert.That(view.Self.AvailableEnergy, Is.EqualTo(owner.Energy.AvailableEnergy));
        Assert.That(view.Opponent.PlayerId, Is.EqualTo(opponent.PlayerId));
        Assert.That(view.Opponent.HandCount, Is.EqualTo(opponent.HandCount));
        Assert.That(view.Opponent.DeckCount, Is.EqualTo(opponent.DeckCount));
        Assert.That(view.Opponent.Durability, Is.EqualTo(opponent.Durability.CurrentDurability));
        Assert.That(view.OwnHand.Select(c => c.InstanceId),
            Is.EqualTo(owner.GetCardsInZone(CardZone.Hand).Select(c => c.InstanceId).OrderBy(id => id)));
        Assert.That(view.OwnDiscard.Select(c => c.InstanceId),
            Is.EqualTo(owner.GetCardsInZone(CardZone.DiscardPile).Select(c => c.InstanceId).OrderBy(id => id)));

        foreach (var zone in new[] { CardZone.Hand, CardZone.DrawPile, CardZone.DiscardPile })
            foreach (var card in opponent.GetCardsInZone(zone))
                Assert.That(view.FindOwnCard(card.InstanceId), Is.Null);

        foreach (var card in owner.GetCardsInZone(CardZone.DrawPile))
            Assert.That(view.FindOwnCard(card.InstanceId), Is.Null);

        Assert.That(view.OwnHand.All(c => c.OwnerId == owner.PlayerId && c.Zone == CardZone.Hand), Is.True);
        AssertNoParticipantDecision(processor, opponent.PlayerId);
        AssertNoParticipantDecision(processor, -1);
        AssertNoParticipantDecision(processor, int.MaxValue);
    }

    [Test]
    public void ParticipantSnapshot_RepeatedReadsAreNonMutatingAndReuseDecisionVersion()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        ClearSchedulingFixtureHandSpecials(controller);
        var owner = controller.ActivePlayer;
        var opponent = controller.Match.GetOpponent(owner.PlayerId);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(100d), Is.True);
        int[] ownHand = GetHandIds(owner);
        int[] ownDeck = GetOrderedDeckIds(owner);
        int[] opponentHand = GetHandIds(opponent);
        int[] opponentDeck = GetOrderedDeckIds(opponent);
        int durability = opponent.Durability.CurrentDurability;
        int energy = owner.Energy.AvailableEnergy;

        var first = CaptureParticipantDecision(processor, owner.PlayerId);
        var second = CaptureParticipantDecision(processor, owner.PlayerId);
        Assert.That(second.Context, Is.EqualTo(first.Context));
        Assert.That(second.LegalActions.Commands.Select(c => c.Type),
            Is.EqualTo(first.LegalActions.Commands.Select(c => c.Type)));
        Assert.That(GetHandIds(owner), Is.EqualTo(ownHand));
        Assert.That(GetOrderedDeckIds(owner), Is.EqualTo(ownDeck));
        Assert.That(GetHandIds(opponent), Is.EqualTo(opponentHand));
        Assert.That(GetOrderedDeckIds(opponent), Is.EqualTo(opponentDeck));
        Assert.That(opponent.Durability.CurrentDurability, Is.EqualTo(durability));
        Assert.That(owner.Energy.AvailableEnergy, Is.EqualTo(energy));
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.BeginDraw));
        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void ParticipantSnapshot_CopiedPrintedValuesAndCollectionsAreDetached()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        var sequence = PrepareDamageSequence(controller, owner, 12);
        int id = sequence.Selections[0].CardInstanceId;
        var actual = controller.ZoneManager.GetCard(id);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var view = CaptureParticipantDecision(processor, owner.PlayerId);
        var copied = view.FindOwnCard(id);

        Assert.That(copied, Is.Not.Null);
        Assert.That(copied.CardId, Is.EqualTo(actual.CardId));
        Assert.That(copied.DisplayName, Is.EqualTo(actual.Definition.DisplayName));
        Assert.That(copied.CardType, Is.EqualTo(CardType.Attack));
        Assert.That(copied.PrintedDamage, Is.EqualTo(12));
        Assert.That(copied.PrintedAccuracy, Is.EqualTo(((AttackCardData)actual.Definition).Accuracy));
        Assert.That(copied.PrintedEnergyCost, Is.EqualTo(((AttackCardData)actual.Definition).EnergyCost));
        Assert.That(copied.EligibleTiers, Is.EqualTo(((AttackCardData)actual.Definition).EligibleTiers));
        Assert.That(copied.Special, Is.Null);
        Assert.Throws<NotSupportedException>(() => ((IList<PlayerDecisionCard>)view.OwnHand).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<GameCommand>)view.LegalActions.Commands).Clear());

        // Controlled fixture change after capture, not a controller action.
        // Restore shared card definition data before leaving the fixture.
        var serialized = new SerializedObject(actual.Definition);
        int oldDamage = serialized.FindProperty("damage").intValue;
        try
        {
            serialized.FindProperty("damage").intValue = 22;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            Assert.That(controller.ZoneManager.TryTransferCard(id, CardZone.Hand, CardZone.DiscardPile), Is.True);

            var later = CaptureParticipantDecision(processor, owner.PlayerId);
            Assert.That(later.FindOwnCard(id).PrintedDamage, Is.EqualTo(22));
            Assert.That(later.FindOwnCard(id).Zone, Is.EqualTo(CardZone.DiscardPile));
            Assert.That(copied.PrintedDamage, Is.EqualTo(12));
            Assert.That(copied.Zone, Is.EqualTo(CardZone.Hand));
            Assert.That(view.OwnHand.Any(c => c.InstanceId == id), Is.True);
            Assert.That(later.OwnHand.Any(c => c.InstanceId == id), Is.False);
        }
        finally
        {
            serialized.FindProperty("damage").intValue = oldDamage;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ParticipantController_SelectsOrWaitsWithoutMutatingGameplay(bool wait)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        ClearSchedulingFixtureHandSpecials(controller);
        var owner = controller.ActivePlayer;
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(100d), Is.True);
        var snapshot = CaptureParticipantDecision(processor, owner.PlayerId);
        var implementation = new SnapshotTestController(owner.PlayerId, wait);
        IPlayerController participant = implementation;

        int hand = owner.HandCount;
        int deck = owner.DeckCount;
        var command = participant.SelectCommand(snapshot);
        Assert.That(implementation.LastDecision, Is.SameAs(snapshot));
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.BeginDraw));
        Assert.That(owner.HandCount, Is.EqualTo(hand));
        Assert.That(owner.DeckCount, Is.EqualTo(deck));
        if (wait)
        {
            Assert.That(command, Is.Null);
            return;
        }

        Assert.That(command, Is.Not.Null);
        Assert.That(command.Context, Is.EqualTo(snapshot.Context));
        // Only the independently assigned trusted participant ID and
        // P07 submission authorize the returned command.
        Assert.That(processor.Submit(owner.PlayerId, command, 100d).Success, Is.True);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.EnergyPlacement));
    }

    [Test]
    public void ParticipantSnapshot_RetainedOrForeignViewNeverGrantsCommandAuthority()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        using var other = StartEnumerationMatch(catalog);
        ClearSchedulingFixtureHandSpecials(controller);
        ClearSchedulingFixtureHandSpecials(other);
        var owner = controller.ActivePlayer;
        var opponent = controller.Match.GetOpponent(owner.PlayerId);
        var processor = controller.ParticipantCommands;
        var foreign = other.ParticipantCommands;
        Assert.That(processor.RefreshDecision(100d), Is.True);
        Assert.That(foreign.RefreshDecision(100d), Is.True);
        var first = CaptureParticipantDecision(processor, owner.PlayerId);
        var local = CaptureParticipantDecision(foreign, other.ActivePlayer.PlayerId);
        var command = first.LegalActions.Commands.Single(c => c.Type == GameCommandType.BeginDraw);

        Assert.That(first.Context.MatchId, Is.Not.EqualTo(local.Context.MatchId));
        Assert.That(processor.Submit(opponent.PlayerId, command, 100d).Outcome,
            Is.EqualTo(CommandProcessingOutcome.InvalidParticipant));

        // A stolen request is rejected by match context even when its
        // participant id happens to match a participant in the other match.
        var foreignRequest = GameCommand.CreateTurnAction(Guid.NewGuid(),
            other.ActivePlayer.PlayerId, first.Context, GameCommandType.BeginDraw);
        Assert.That(foreign.Submit(other.ActivePlayer.PlayerId, foreignRequest, 100d).Outcome,
            Is.EqualTo(CommandProcessingOutcome.StaleContext));

        Assert.That(processor.Submit(owner.PlayerId, command, 100d).Success, Is.True);
        Assert.That(processor.Submit(owner.PlayerId, command, 101d).Outcome,
            Is.EqualTo(CommandProcessingOutcome.DuplicateCommand));
        var stale = GameCommand.CreateTurnAction(Guid.NewGuid(), owner.PlayerId,
            first.Context, GameCommandType.BeginDraw);
        Assert.That(processor.Submit(owner.PlayerId, stale, 101d).Outcome,
            Is.EqualTo(CommandProcessingOutcome.StaleContext));
    }

    [Test]
    public void ParticipantSnapshot_OwnReactionOnlyRevealsChoicesAfterClaim()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        var flow = PrepareActualSpecialCard(controller, owner, SpecialType.Flow);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);

        var available = CaptureParticipantDecision(processor, owner.PlayerId);
        Assert.That(available.Reaction.Timing, Is.EqualTo(SpecialActivationTiming.OwnTurnOpenPhase));
        Assert.That(available.Reaction.State, Is.EqualTo(ReactionWindowState.Available));
        Assert.That(available.Reaction.RemainingClaimSeconds, Is.GreaterThan(0d));
        Assert.That(available.PrivateCardsVisible, Is.False);
        Assert.That(available.OwnHand, Is.Empty);
        Assert.That(available.OwnDiscard, Is.Empty);
        Assert.That(available.FindOwnCard(flow.InstanceId), Is.Null);
        Assert.That(available.LegalActions.Commands.Any(c => c.Type == GameCommandType.SelectReactionChoice), Is.False);
        Assert.That(available.Reaction.Attack, Is.Null);

        SubmitProcessorAction(processor, owner.PlayerId, GameCommandType.ClaimReaction, 103d);
        var claimed = CaptureParticipantDecision(processor, owner.PlayerId);
        Assert.That(claimed.Context, Is.Not.EqualTo(available.Context));
        Assert.That(claimed.Reaction.WindowId, Is.EqualTo(available.Reaction.WindowId));
        Assert.That(claimed.Reaction.State, Is.EqualTo(ReactionWindowState.Claimed));
        Assert.That(claimed.Reaction.RemainingClaimSeconds, Is.Null);
        Assert.That(claimed.PrivateCardsVisible, Is.True);
        Assert.That(claimed.FindOwnCard(flow.InstanceId).Special, Is.EqualTo(SpecialType.Flow));
        Assert.That(claimed.LegalActions.Commands.Any(c => c.SelectedReactionChoice.HasValue &&
            c.SelectedReactionChoice.Value.CardInstanceId == flow.InstanceId), Is.True);
        Assert.That(available.OwnHand, Is.Empty);

        // Claimed selection remains untimed and the snapshot query itself
        // does not advance the claim timer.
        Assert.That(processor.RefreshDecision(1000d), Is.True);
        var later = CaptureParticipantDecision(processor, owner.PlayerId);
        Assert.That(later.Context, Is.EqualTo(claimed.Context));
        Assert.That(later.Reaction.RemainingClaimSeconds, Is.Null);
        SubmitProcessorAction(processor, owner.PlayerId, GameCommandType.SelectReactionChoice, 1000d);
        Assert.That(processor.RefreshDecision(1001d), Is.True);
        var resumed = CaptureParticipantDecision(processor, owner.PlayerId);
        Assert.That(resumed.Reaction, Is.Null);
        Assert.That(resumed.FindOwnCard(flow.InstanceId).Zone, Is.EqualTo(CardZone.DiscardPile));
        Assert.That(resumed.Self.ActiveSpecial.Special, Is.EqualTo(SpecialType.Flow));
        Assert.That(claimed.FindOwnCard(flow.InstanceId).Zone, Is.EqualTo(CardZone.Hand));
    }

    [Test]
    public void ParticipantSnapshot_SharedReadinessConcealsBothHandsAndUncommittedAttack()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas",
            MatchMode.LocalPlayerVsPlayer, MatchInputScheme.SharedKeyboardMouse);
        var attacker = EnterReactionAuthorityAttackPhase(controller);
        var defender = GetFinisherDefender(controller);
        var intimidate = PrepareActualSpecialCard(controller, defender, SpecialType.Intimidate,
            SpecialTrigger.AttackDeclared | SpecialTrigger.BeforeAttackResolution);
        var attack = PrepareDamageSequence(controller, attacker, 12);
        int attackId = attack.Selections[0].CardInstanceId;
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);

        var original = CaptureParticipantDecision(processor, attacker.PlayerId);
        var command = GameCommand.DeclareAttackSequence(Guid.NewGuid(), attacker.PlayerId,
            original.Context, defender.PlayerId, attack);
        Assert.That(processor.Submit(attacker.PlayerId, command, 102d).Outcome,
            Is.EqualTo(CommandProcessingOutcome.PendingReaction));

        AssertNoParticipantDecision(processor, attacker.PlayerId);
        var readiness = CaptureParticipantDecision(processor, defender.PlayerId);
        Assert.That(readiness.TurnOwnerId, Is.EqualTo(attacker.PlayerId));
        Assert.That(readiness.Reaction.Timing, Is.EqualTo(SpecialActivationTiming.OpponentBeforeCommitment));
        Assert.That(readiness.Reaction.State, Is.EqualTo(ReactionWindowState.AwaitingReadiness));
        Assert.That(readiness.Reaction.RemainingClaimSeconds, Is.Null);
        Assert.That(readiness.Reaction.Attack, Is.Null);
        Assert.That(readiness.Reaction.SequenceId, Is.Null);
        Assert.That(readiness.PrivateCardsVisible, Is.False);
        Assert.That(readiness.OwnHand, Is.Empty);
        Assert.That(readiness.FindOwnCard(intimidate.InstanceId), Is.Null);
        Assert.That(readiness.FindOwnCard(attackId), Is.Null);
        Assert.That(readiness.LegalActions.Commands.All(c =>
            c.Type == GameCommandType.ConfirmReactionReadiness), Is.True);

        SubmitProcessorAction(processor, defender.PlayerId, GameCommandType.ConfirmReactionReadiness, 500d);
        var available = CaptureParticipantDecision(processor, defender.PlayerId);
        Assert.That(available.Reaction.State, Is.EqualTo(ReactionWindowState.Available));
        Assert.That(available.Reaction.RemainingClaimSeconds, Is.GreaterThan(0d));
        Assert.That(available.PrivateCardsVisible, Is.False);
        SubmitProcessorAction(processor, defender.PlayerId, GameCommandType.ClaimReaction, 501d);
        var claimed = CaptureParticipantDecision(processor, defender.PlayerId);
        Assert.That(claimed.PrivateCardsVisible, Is.True);
        Assert.That(claimed.FindOwnCard(intimidate.InstanceId), Is.Not.Null);
        Assert.That(claimed.FindOwnCard(attackId), Is.Null);
        Assert.That(claimed.Reaction.Attack, Is.Null);

        SubmitProcessorAction(processor, defender.PlayerId, GameCommandType.DeclineReaction, 502d);
        AssertNoParticipantDecision(processor, defender.PlayerId);
        Assert.That(processor.RefreshDecision(503d), Is.True);
        AssertNoParticipantDecision(processor, defender.PlayerId);
        var restored = CaptureParticipantDecision(processor, attacker.PlayerId);
        Assert.That(restored.Reaction, Is.Null);
        Assert.That(restored.PrivateCardsVisible, Is.True);
        Assert.That(restored.FindOwnCard(attackId).Zone, Is.EqualTo(CardZone.Hand));
        Assert.That(restored.Context, Is.Not.EqualTo(original.Context));
    }

    [Test]
    public void ParticipantSnapshot_AvailableTimerUpdatesOnlyThroughTrustedClock()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        PrepareActualSpecialCard(controller, owner, SpecialType.Flow);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var first = CaptureParticipantDecision(processor, owner.PlayerId);
        var repeated = CaptureParticipantDecision(processor, owner.PlayerId);
        Assert.That(repeated.Reaction.RemainingClaimSeconds, Is.EqualTo(first.Reaction.RemainingClaimSeconds));
        double duration = controller.Settings.ReactionClaimDurationSeconds;
        Assert.That(processor.RefreshDecision(102d + duration / 2d), Is.True);
        var half = CaptureParticipantDecision(processor, owner.PlayerId);
        Assert.That(half.Context, Is.EqualTo(first.Context));
        Assert.That(half.Reaction.RemainingClaimSeconds, Is.LessThan(first.Reaction.RemainingClaimSeconds));
        Assert.That(first.Reaction.RemainingClaimSeconds, Is.EqualTo(duration));
        Assert.That(processor.RefreshDecision(102d + duration), Is.True);
        var resumed = CaptureParticipantDecision(processor, owner.PlayerId);
        Assert.That(resumed.Reaction, Is.Null);
        Assert.That(resumed.PrivateCardsVisible, Is.True);
        Assert.That(resumed.Context, Is.Not.EqualTo(first.Context));
    }

    [Test]
    public void ParticipantSnapshot_BeforeOwnAttemptHasNoFutureRollOrDamage()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var attacker = EnterReactionAuthorityAttackPhase(controller);
        var calculate = PrepareActualSpecialCard(controller, attacker, SpecialType.Calculate,
            SpecialTrigger.OwnTurn | SpecialTrigger.BeforeAttackResolution);
        var sequence = PrepareDamageSequence(controller, attacker, 12);
        var processor = controller.ParticipantCommands;

        // Let the unused phase-entry opportunity close first.
        Assert.That(processor.RefreshDecision(102d), Is.True);
        SubmitProcessorAction(processor, attacker.PlayerId, GameCommandType.ClaimReaction, 103d);
        SubmitProcessorAction(processor, attacker.PlayerId, GameCommandType.DeclineReaction, 104d);
        var session = CommitAutomaticTestAttack(controller, sequence, 105d);
        AssertAutomaticTick(processor, 106d, AutomaticResolutionOperation.BeginAttackAttempt,
            AutomaticResolutionOutcome.AwaitingReaction);

        var before = CaptureParticipantDecision(processor, attacker.PlayerId);
        Assert.That(before.Reaction.Timing, Is.EqualTo(SpecialActivationTiming.BeforeOwnAttackAttempt));
        Assert.That(before.Reaction.Attack.Card.InstanceId, Is.EqualTo(sequence.Selections[0].CardInstanceId));
        Assert.That(before.Reaction.Attack.AttackerId, Is.EqualTo(attacker.PlayerId));
        Assert.That(before.Reaction.Attack.RawAccuracyRoll, Is.Null);
        Assert.That(before.Reaction.Attack.AccuracySucceeded, Is.Null);
        Assert.That(before.Reaction.Attack.DurabilityLost, Is.Null);
        Assert.That(before.Reaction.Attack.ContactType, Is.Null);
        Assert.That(session.CurrentExecution, Is.Null);
        Assert.That(before.FindOwnCard(calculate.InstanceId), Is.Null);
        SubmitProcessorAction(processor, attacker.PlayerId, GameCommandType.ClaimReaction, 107d);
        var claimed = CaptureParticipantDecision(processor, attacker.PlayerId);
        Assert.That(claimed.FindOwnCard(calculate.InstanceId), Is.Not.Null);
        Assert.That(claimed.Reaction.Attack.RawAccuracyRoll, Is.Null);
        SubmitProcessorAction(processor, attacker.PlayerId, GameCommandType.DeclineReaction, 108d);
        AssertAutomaticTick(processor, 109d, AutomaticResolutionOperation.BeginAttackAttempt);
        AssertAutomaticTick(processor, 110d, AutomaticResolutionOperation.ResolveAttackContact);
        AssertAutomaticTick(processor, 111d, AutomaticResolutionOperation.FinalizeAttackAttempt);
    }

    [Test]
    public void ParticipantSnapshot_IncomingWindowObservesOnlyCurrentCommittedAttack()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var attacker = EnterReactionAuthorityAttackPhase(controller);
        var defender = GetFinisherDefender(controller);
        var block = PrepareActualSpecialCard(controller, defender, SpecialType.Block,
            SpecialTrigger.BeforeDamage | SpecialTrigger.BeforeDefeat);
        var sequence = PrepareDamageSequence(controller, attacker, 12, 1);
        var session = CommitAutomaticTestAttack(controller, sequence);
        var processor = controller.ParticipantCommands;
        AssertAutomaticTick(processor, 103d, AutomaticResolutionOperation.BeginAttackAttempt);
        AssertAutomaticTick(processor, 104d, AutomaticResolutionOperation.ResolveAttackContact,
            AutomaticResolutionOutcome.AwaitingReaction);

        AssertNoParticipantDecision(processor, attacker.PlayerId);
        var available = CaptureParticipantDecision(processor, defender.PlayerId);
        Assert.That(available.TurnOwnerId, Is.EqualTo(attacker.PlayerId));
        Assert.That(available.Reaction.Timing, Is.EqualTo(SpecialActivationTiming.IncomingAttackBeforeDamage));
        Assert.That(available.Reaction.AttemptIndex, Is.EqualTo(0));
        Assert.That(available.Reaction.Attack.Card.InstanceId, Is.EqualTo(sequence.Selections[0].CardInstanceId));
        Assert.That(available.Reaction.Attack.Card.PrintedDamage, Is.EqualTo(12));
        Assert.That(available.Reaction.Attack.AccuracySucceeded, Is.True);
        Assert.That(available.Reaction.Attack.RawAccuracyRoll, Is.EqualTo(session.CurrentExecution.Accuracy.RawRoll));
        Assert.That(available.Reaction.Attack.DurabilityLost, Is.Null);
        Assert.That(available.FindOwnCard(block.InstanceId), Is.Null);
        Assert.That(available.FindOwnCard(sequence.Selections[1].CardInstanceId), Is.Null);

        SubmitProcessorAction(processor, defender.PlayerId, GameCommandType.ClaimReaction, 105d);
        var claimed = CaptureParticipantDecision(processor, defender.PlayerId);
        Assert.That(claimed.FindOwnCard(block.InstanceId).Special, Is.EqualTo(SpecialType.Block));
        Assert.That(claimed.FindOwnCard(sequence.Selections[0].CardInstanceId), Is.Null);
        Assert.That(claimed.FindOwnCard(sequence.Selections[1].CardInstanceId), Is.Null);
        Assert.That(claimed.Reaction.Attack.Card.InstanceId, Is.EqualTo(sequence.Selections[0].CardInstanceId));

        SubmitProcessorAction(processor, defender.PlayerId, GameCommandType.SelectReactionChoice, 105d);
        AssertAutomaticTick(processor, 106d, AutomaticResolutionOperation.ResolveAttackContact);
        AssertAutomaticTick(processor, 107d, AutomaticResolutionOperation.FinalizeAttackAttempt);
        AssertNoParticipantDecision(processor, attacker.PlayerId);
        AssertNoParticipantDecision(processor, defender.PlayerId);
        AssertAutomaticTick(processor, 108d, AutomaticResolutionOperation.BeginAttackAttempt);
        AssertAutomaticTick(processor, 109d, AutomaticResolutionOperation.ResolveAttackContact);
        AssertAutomaticTick(processor, 110d, AutomaticResolutionOperation.FinalizeAttackAttempt);
        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void ParticipantSnapshot_AfterDamageCopiesActualContactNotFutureOutcome()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var attacker = EnterReactionAuthorityAttackPhase(controller);
        var defender = GetFinisherDefender(controller);
        var adrenaline = PrepareActualSpecialCard(controller, defender, SpecialType.AdrenalineRush,
            SpecialTrigger.AfterDamage | SpecialTrigger.AfterAttackResolution);
        var sequence = PrepareDamageSequence(controller, attacker, 12);
        var processor = controller.ParticipantCommands;
        int durabilityBefore = defender.Durability.CurrentDurability;

        // Adrenaline Rush is also legal before commitment, regardless of
        // the printed trigger flags. Close that opportunity without spending
        // the Special, then declare again with a fresh authority context.
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var firstDecision = CaptureParticipantDecision(processor, attacker.PlayerId);
        var firstDeclaration = GameCommand.DeclareAttackSequence(Guid.NewGuid(),
            attacker.PlayerId, firstDecision.Context, defender.PlayerId, sequence);
        var deferred = processor.Submit(attacker.PlayerId, firstDeclaration, 102d);
        Assert.That(deferred.Outcome, Is.EqualTo(CommandProcessingOutcome.PendingReaction));
        Assert.That(deferred.WasCommitted, Is.False);
        var preCommitment = CaptureParticipantDecision(processor, defender.PlayerId);
        Assert.That(preCommitment.Reaction.Timing, Is.EqualTo(
            SpecialActivationTiming.OpponentBeforeCommitment));
        SubmitProcessorAction(processor, defender.PlayerId, GameCommandType.ClaimReaction, 103d);
        SubmitProcessorAction(processor, defender.PlayerId, GameCommandType.DeclineReaction, 104d);
        Assert.That(controller.ZoneManager.GetZone(adrenaline.InstanceId), Is.EqualTo(CardZone.Hand));

        var session = CommitAutomaticTestAttack(controller, sequence, 105d);
        AssertAutomaticTick(processor, 106d, AutomaticResolutionOperation.BeginAttackAttempt);

        // The live incoming-attack window also offers Adrenaline Rush.
        // Decline it and resume the same execution before inspecting damage.
        AssertAutomaticTick(processor, 107d, AutomaticResolutionOperation.ResolveAttackContact,
            AutomaticResolutionOutcome.AwaitingReaction);
        var beforeDamage = CaptureParticipantDecision(processor, defender.PlayerId);
        Assert.That(beforeDamage.Reaction.Timing, Is.EqualTo(
            SpecialActivationTiming.IncomingAttackBeforeDamage));
        Assert.That(beforeDamage.Reaction.Attack.DurabilityLost, Is.Null);
        Assert.That(defender.Durability.CurrentDurability, Is.EqualTo(durabilityBefore));
        SubmitProcessorAction(processor, defender.PlayerId, GameCommandType.ClaimReaction, 108d);
        SubmitProcessorAction(processor, defender.PlayerId, GameCommandType.DeclineReaction, 109d);
        Assert.That(controller.ZoneManager.GetZone(adrenaline.InstanceId), Is.EqualTo(CardZone.Hand));

        AssertAutomaticTick(processor, 110d, AutomaticResolutionOperation.ResolveAttackContact);
        AssertAutomaticTick(processor, 111d, AutomaticResolutionOperation.FinalizeAttackAttempt,
            AutomaticResolutionOutcome.AwaitingReaction);

        var observed = CaptureParticipantDecision(processor, defender.PlayerId);
        Assert.That(observed.Reaction.Timing, Is.EqualTo(SpecialActivationTiming.AfterIncomingAttackDamage));
        Assert.That(observed.Reaction.Attack.DurabilityLost, Is.EqualTo(session.CurrentAttackResult.DurabilityLost));
        Assert.That(observed.Reaction.Attack.ContactType, Is.EqualTo(session.CurrentAttackResult.ContactType));
        Assert.That(observed.Self.Durability, Is.EqualTo(defender.Durability.CurrentDurability));
        Assert.That(observed.FindOwnCard(adrenaline.InstanceId), Is.Null);
        SubmitProcessorAction(processor, defender.PlayerId, GameCommandType.ClaimReaction, 112d);
        var claimed = CaptureParticipantDecision(processor, defender.PlayerId);
        Assert.That(claimed.FindOwnCard(adrenaline.InstanceId), Is.Not.Null);
        SubmitProcessorAction(processor, defender.PlayerId, GameCommandType.DeclineReaction, 113d);
        AssertAutomaticTick(processor, 114d, AutomaticResolutionOperation.FinalizeAttackAttempt);
        Assert.That(controller.IsResolving, Is.False);
        Assert.That(observed.Reaction.Attack.DurabilityLost, Is.EqualTo(12));
        Assert.That(beforeDamage.Reaction.Attack.DurabilityLost, Is.Null);
    }

    [TestCase(0)]
    [TestCase(1)]
    public void ParticipantSnapshot_MandatoryCleanupUsesExactOwnHandSelection(int excess)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        var processor = controller.ParticipantCommands;
        int id = owner.PlayerId;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        SubmitProcessorAction(processor, id, GameCommandType.CompleteAttackPhase, 102d);
        ClearEnumerationHand(controller, owner);

        int count = owner.HandLimit + excess;
        var cards = owner.GetCardsInZone(CardZone.DrawPile)
            .Where(c => c.CardType != CardType.Special)
            .Take(count).ToArray();
        Assert.That(cards.Length, Is.EqualTo(count));
        foreach (var card in cards)
            Assert.That(controller.ZoneManager.TryTransferCard(card.InstanceId,
                CardZone.DrawPile, CardZone.Hand), Is.True);

        Assert.That(processor.RefreshDecision(103d), Is.True);
        var exchange = CaptureParticipantDecision(processor, id);
        var skip = exchange.LegalActions.Commands.Single(c =>
            c.Type == GameCommandType.ResolveCleanupExchange && c.CardInstanceId == null);
        Assert.That(processor.Submit(id, skip, 103d).Success, Is.True);
        Assert.That(processor.RefreshDecision(104d), Is.True);
        var cleanup = CaptureParticipantDecision(processor, id);
        Assert.That(cleanup.PrivateCardsVisible, Is.True);
        Assert.That(cleanup.LegalActions.RequiredCleanupDiscardCount, Is.EqualTo(excess));
        Assert.That(cleanup.LegalActions.EligibleMandatoryCleanupCardIds.All(cardId =>
            cleanup.FindOwnCard(cardId)?.Zone == CardZone.Hand), Is.True);
        int[] selected = cleanup.LegalActions.EligibleMandatoryCleanupCardIds.Take(excess).ToArray();
        var mandatory = cleanup.LegalActions.CreateMandatoryCleanupCommand(Guid.NewGuid(), selected);
        Assert.That(mandatory.Context, Is.EqualTo(cleanup.Context));
        Assert.That(processor.Submit(id, mandatory, 104d).Success, Is.True);
        Assert.That(owner.HandCount, Is.LessThanOrEqualTo(owner.HandLimit));
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.End));
    }

    [Test]
    public void ParticipantSnapshot_ReentrantCardPublicationCannotExposeDecision()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        ClearSchedulingFixtureHandSpecials(controller);
        var owner = controller.ActivePlayer;
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(100d), Is.True);
        var view = CaptureParticipantDecision(processor, owner.PlayerId);
        var command = view.LegalActions.Commands.Single(c => c.Type == GameCommandType.BeginDraw);
        bool called = false;
        bool leaked = false;
        Action<CardInstance, CardZone, CardZone> callback = (card, from, to) =>
        {
            if (card.OwnerId != owner.PlayerId || to != CardZone.Hand)
                return;
            called = true;
            leaked |= processor.TryGetDecisionSnapshot(owner.PlayerId, out var snapshot) ||
                snapshot != null;
        };
        controller.ZoneManager.OnCardZoneChanged += callback;
        try
        {
            Assert.That(processor.Submit(owner.PlayerId, command, 100d).Success, Is.True);
        }
        finally
        {
            controller.ZoneManager.OnCardZoneChanged -= callback;
        }
        Assert.That(called, Is.True);
        Assert.That(leaked, Is.False);
    }
}

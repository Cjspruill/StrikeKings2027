using System;
using System.Collections.Generic;
using NUnit.Framework;
using StrikeKings.Core;

public sealed class GameCommandTests
{
    private static readonly Guid MatchId =
        new Guid("d9162e50-67c6-42ab-b2e5-b40002aa3994");

    private static readonly Guid CommandId =
        new Guid("30184a21-6d12-41df-8faa-a5e4e6fe1cce");

    private static GameCommandContext Context(
        MatchPhase phase = MatchPhase.Attack)
    {
        return new GameCommandContext(MatchId, 3, 2, phase, 7);
    }

    [Test]
    public void Context_PreservesIdentityAndFreshness()
    {
        var context = Context();
        Assert.That(context.MatchId, Is.EqualTo(MatchId));
        Assert.That(context.TurnNumber, Is.EqualTo(3));
        Assert.That(context.RoundNumber, Is.EqualTo(2));
        Assert.That(context.Phase, Is.EqualTo(MatchPhase.Attack));
        Assert.That(context.DecisionVersion, Is.EqualTo(7L));
        Assert.That(context.IsValid, Is.True);
    }

    [TestCase(MatchPhase.BeginDraw)]
    [TestCase(MatchPhase.EnergyPlacement)]
    [TestCase(MatchPhase.Attack)]
    [TestCase(MatchPhase.Cleanup)]
    [TestCase(MatchPhase.End)]
    public void Context_AcceptsEachPlayablePhase(MatchPhase phase)
    {
        Assert.That(Context(phase).IsValid, Is.True);
    }

    [TestCase(0, 1, 1L)]
    [TestCase(-1, 1, 1L)]
    [TestCase(2, 0, 1L)]
    [TestCase(2, 3, 1L)]
    [TestCase(2, 1, 0L)]
    [TestCase(2, 1, -1L)]
    public void Context_RejectsInvalidNumbers(
        int turn, int round, long decisionVersion)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new GameCommandContext(MatchId, turn, round,
                MatchPhase.Attack, decisionVersion));
    }

    [TestCase(MatchPhase.None)]
    [TestCase((MatchPhase)999)]
    public void Context_RejectsInvalidPhase(MatchPhase phase)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Context(phase));
    }

    [Test]
    public void Context_RejectsEmptyMatchIdentity()
    {
        Assert.Throws<ArgumentException>(() =>
            new GameCommandContext(Guid.Empty, 1, 1, MatchPhase.Attack, 1));
    }

    [Test]
    public void Context_EqualityIncludesAllFreshnessFields()
    {
        var original = Context();
        var same = Context();
        Assert.That(original == same, Is.True);
        Assert.That(original.GetHashCode(), Is.EqualTo(same.GetHashCode()));

        Assert.That(original != new GameCommandContext(
            CommandId, 3, 2, MatchPhase.Attack, 7), Is.True);
        Assert.That(original != new GameCommandContext(
            MatchId, 4, 2, MatchPhase.Attack, 7), Is.True);
        Assert.That(original != new GameCommandContext(
            MatchId, 3, 1, MatchPhase.Attack, 7), Is.True);
        Assert.That(original != Context(MatchPhase.Cleanup), Is.True);
        Assert.That(original != new GameCommandContext(
            MatchId, 3, 2, MatchPhase.Attack, 8), Is.True);
    }

    [Test]
    public void Command_InvalidDefaultContextIsRejected()
    {
        Assert.That(default(GameCommandContext).IsValid, Is.False);
        Assert.Throws<ArgumentException>(() => GameCommand.CreateTurnAction(
            CommandId, 0, default(GameCommandContext), GameCommandType.BeginDraw));
    }

    [Test]
    public void Command_RejectsEmptyIdentity()
    {
        Assert.Throws<ArgumentException>(() => GameCommand.CreateTurnAction(
            Guid.Empty, 0, Context(), GameCommandType.CompleteAttackPhase));
    }

    [Test]
    public void Command_RejectsNegativePlayerIdentity()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => GameCommand.CreateTurnAction(
            CommandId, -1, Context(), GameCommandType.CompleteAttackPhase));
    }

    [TestCase(GameCommandType.BeginDraw)]
    [TestCase(GameCommandType.CompleteEnergyPhase)]
    [TestCase(GameCommandType.CompleteAttackPhase)]
    [TestCase(GameCommandType.CompleteEndPhase)]
    public void TurnAction_PreservesIntentWithoutPayload(GameCommandType type)
    {
        var context = Context();
        var command = GameCommand.CreateTurnAction(CommandId, 0, context, type);

        Assert.That(command.CommandId, Is.EqualTo(CommandId));
        Assert.That(command.PlayerId, Is.EqualTo(0));
        Assert.That(command.Context, Is.EqualTo(context));
        Assert.That(command.Type, Is.EqualTo(type));
        Assert.That(command.IsReactionCommand, Is.False);
        Assert.That(command.CardInstanceId, Is.Null);
        Assert.That(command.DefenderId, Is.Null);
        Assert.That(command.AttackSequence, Is.Null);
        Assert.That(command.CleanupCardInstanceIds, Is.Null);
        Assert.That(command.ReactionWindowId, Is.Null);
        Assert.That(command.SelectedReactionChoice, Is.Null);
    }

    [TestCase(GameCommandType.None)]
    [TestCase(GameCommandType.PlaceEnergy)]
    [TestCase(GameCommandType.ClaimReaction)]
    [TestCase(GameCommandType.ResolveMandatoryCleanup)]
    [TestCase((GameCommandType)999)]
    public void TurnAction_RejectsWrongActionFactory(GameCommandType type)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            GameCommand.CreateTurnAction(CommandId, 0, Context(), type));
    }

    [TestCase(GameCommandType.PlaceEnergy)]
    [TestCase(GameCommandType.RetrieveDiscardedEnergy)]
    [TestCase(GameCommandType.PlayNowOrNever)]
    public void CardAction_PreservesCardInstanceIdentity(GameCommandType type)
    {
        var command = GameCommand.CreateCardAction(
            CommandId, 1, Context(), type, 42);
        Assert.That(command.Type, Is.EqualTo(type));
        Assert.That(command.PlayerId, Is.EqualTo(1));
        Assert.That(command.CardInstanceId, Is.EqualTo(42));
        Assert.That(command.IsReactionCommand, Is.False);
        Assert.That(command.AttackSequence, Is.Null);
        Assert.That(command.ReactionWindowId, Is.Null);
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void CardAction_RejectsInvalidCardIdentity(int cardId)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => GameCommand.CreateCardAction(
            CommandId, 0, Context(), GameCommandType.PlaceEnergy, cardId));
    }

    [TestCase(GameCommandType.None)]
    [TestCase(GameCommandType.BeginDraw)]
    [TestCase(GameCommandType.ResolveCleanupExchange)]
    [TestCase(GameCommandType.SelectReactionChoice)]
    public void CardAction_RejectsWrongActionFactory(GameCommandType type)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => GameCommand.CreateCardAction(
            CommandId, 0, Context(), type, 42));
    }

    [Test]
    public void DeclareAttackSequence_PreservesOrderTierAndSubstitution()
    {
        var source = new List<AttackSelection>
        {
            new AttackSelection(10, AttackTier.Tier1),
            new AttackSelection(20, AttackTier.Tier2, true),
            new AttackSelection(30, AttackTier.Tier3)
        };
        var sequence = new AttackSequenceSelection(source);
        var command = GameCommand.DeclareAttackSequence(
            CommandId, 0, Context(), 1, sequence);

        source.Clear();

        Assert.That(command.Type, Is.EqualTo(GameCommandType.DeclareAttackSequence));
        Assert.That(command.DefenderId, Is.EqualTo(1));
        Assert.That(command.AttackSequence.Count, Is.EqualTo(3));
        Assert.That(command.AttackSequence.Selections[0].CardInstanceId, Is.EqualTo(10));
        Assert.That(command.AttackSequence.Selections[1].CardInstanceId, Is.EqualTo(20));
        Assert.That(command.AttackSequence.Selections[1].AssignedTier, Is.EqualTo(AttackTier.Tier2));
        Assert.That(command.AttackSequence.Selections[1].RequestsTierSubstitution, Is.True);
        Assert.That(command.AttackSequence.Selections[2].CardInstanceId, Is.EqualTo(30));

        var readOnly = (IList<AttackSelection>)command.AttackSequence.Selections;
        Assert.Throws<NotSupportedException>(() =>
            readOnly[0] = new AttackSelection(99, AttackTier.Tier1));
    }

    [TestCase(-1)]
    [TestCase(0)]
    public void DeclareAttackSequence_RejectsInvalidDefender(int defenderId)
    {
        var sequence = new AttackSequenceSelection(
            new[] { new AttackSelection(10, AttackTier.Tier1) });
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            GameCommand.DeclareAttackSequence(
                CommandId, 0, Context(), defenderId, sequence));
    }

    [Test]
    public void DeclareAttackSequence_RejectsNullSequence()
    {
        Assert.Throws<ArgumentNullException>(() =>
            GameCommand.DeclareAttackSequence(CommandId, 0, Context(), 1, null));
    }

    [Test]
    public void CleanupExchange_PreservesSelectedCardOrExplicitSkip()
    {
        var selected = GameCommand.ResolveCleanupExchange(
            CommandId, 0, Context(MatchPhase.Cleanup), 12);
        var skipped = GameCommand.ResolveCleanupExchange(
            CommandId, 0, Context(MatchPhase.Cleanup), null);

        Assert.That(selected.Type, Is.EqualTo(GameCommandType.ResolveCleanupExchange));
        Assert.That(selected.CardInstanceId, Is.EqualTo(12));
        Assert.That(skipped.Type, Is.EqualTo(selected.Type));
        Assert.That(skipped.CardInstanceId, Is.Null);
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void CleanupExchange_RejectsInvalidCard(int cardId)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => GameCommand.ResolveCleanupExchange(
            CommandId, 0, Context(MatchPhase.Cleanup), cardId));
    }

    [Test]
    public void MandatoryCleanup_DefensivelyCopiesAndPreservesSelectionOrder()
    {
        var selected = new List<int> { 52, 10, 35 };
        var command = GameCommand.ResolveMandatoryCleanup(
            CommandId, 0, Context(MatchPhase.Cleanup), selected);

        selected[0] = 999;
        selected.Clear();

        Assert.That(command.Type, Is.EqualTo(GameCommandType.ResolveMandatoryCleanup));
        Assert.That(command.CleanupCardInstanceIds, Is.EqualTo(new[] { 52, 10, 35 }));

        var readOnly = (IList<int>)command.CleanupCardInstanceIds;
        Assert.Throws<NotSupportedException>(() => readOnly[0] = 999);
        Assert.Throws<NotSupportedException>(() => readOnly.Add(100));
    }

    [Test]
    public void MandatoryCleanup_EmptySelectionIsAnExplicitPayload()
    {
        var command = GameCommand.ResolveMandatoryCleanup(
            CommandId, 0, Context(MatchPhase.Cleanup), Array.Empty<int>());
        Assert.That(command.CleanupCardInstanceIds, Is.Not.Null);
        Assert.That(command.CleanupCardInstanceIds, Is.Empty);
    }

    [Test]
    public void MandatoryCleanup_NullSelectionIsRejected()
    {
        Assert.Throws<ArgumentNullException>(() => GameCommand.ResolveMandatoryCleanup(
            CommandId, 0, Context(MatchPhase.Cleanup), null));
    }

    [Test]
    public void MandatoryCleanup_DuplicateSelectionIsRejected()
    {
        Assert.Throws<ArgumentException>(() => GameCommand.ResolveMandatoryCleanup(
            CommandId, 0, Context(MatchPhase.Cleanup), new[] { 12, 12 }));
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void MandatoryCleanup_InvalidCardIsRejected(int cardId)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => GameCommand.ResolveMandatoryCleanup(
            CommandId, 0, Context(MatchPhase.Cleanup), new[] { 1, cardId }));
    }

    [TestCase(GameCommandType.ConfirmReactionReadiness)]
    [TestCase(GameCommandType.ClaimReaction)]
    [TestCase(GameCommandType.DeclineReaction)]
    public void ReactionAction_PreservesWindowIdentity(GameCommandType type)
    {
        var command = GameCommand.CreateReactionAction(
            CommandId, 1, Context(), type, 23);
        Assert.That(command.Type, Is.EqualTo(type));
        Assert.That(command.IsReactionCommand, Is.True);
        Assert.That(command.ReactionWindowId, Is.EqualTo(23));
        Assert.That(command.SelectedReactionChoice, Is.Null);
        Assert.That(command.CardInstanceId, Is.Null);
    }

    [TestCase(GameCommandType.None)]
    [TestCase(GameCommandType.PlaceEnergy)]
    [TestCase(GameCommandType.SelectReactionChoice)]
    public void ReactionAction_RejectsWrongActionFactory(GameCommandType type)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => GameCommand.CreateReactionAction(
            CommandId, 0, Context(), type, 1));
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void ReactionAction_RejectsInvalidWindowId(int windowId)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => GameCommand.CreateReactionAction(
            CommandId, 0, Context(), GameCommandType.ClaimReaction, windowId));
    }

    [TestCase(FightOrFlightChoice.None)]
    [TestCase(FightOrFlightChoice.Fight)]
    [TestCase(FightOrFlightChoice.Flight)]
    public void SelectReactionChoice_PreservesCardAndBranch(FightOrFlightChoice option)
    {
        var choice = new ReactionChoice(88, option);
        var command = GameCommand.SelectReactionChoice(
            CommandId, 1, Context(), 23, choice);
        Assert.That(command.Type, Is.EqualTo(GameCommandType.SelectReactionChoice));
        Assert.That(command.IsReactionCommand, Is.True);
        Assert.That(command.ReactionWindowId, Is.EqualTo(23));
        Assert.That(command.SelectedReactionChoice.HasValue, Is.True);
        Assert.That(command.SelectedReactionChoice.Value.CardInstanceId, Is.EqualTo(88));
        Assert.That(command.SelectedReactionChoice.Value.Choice, Is.EqualTo(option));
        Assert.That(command.CardInstanceId, Is.Null);
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void SelectReactionChoice_RejectsInvalidWindowId(int windowId)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => GameCommand.SelectReactionChoice(
            CommandId, 0, Context(), windowId, new ReactionChoice(8)));
    }

    [Test]
    public void SelectReactionChoice_RejectsInvalidDefaultChoice()
    {
        Assert.Throws<ArgumentException>(() => GameCommand.SelectReactionChoice(
            CommandId, 0, Context(), 1, default(ReactionChoice)));
    }

    [Test]
    public void Commands_PreserveCallerSuppliedIdentityWithoutCreatingAuthority()
    {
        // Duplicate identities are intentionally not rejected by the value
        // object: only the future match-scoped processor can reject replay.
        var first = GameCommand.CreateTurnAction(
            CommandId, 0, Context(), GameCommandType.CompleteAttackPhase);
        var duplicate = GameCommand.CreateTurnAction(
            CommandId, 0, Context(), GameCommandType.CompleteAttackPhase);
        Assert.That(first, Is.Not.SameAs(duplicate));
        Assert.That(first.CommandId, Is.EqualTo(duplicate.CommandId));
        Assert.That(first.Context, Is.EqualTo(duplicate.Context));
    }

    [Test]
    public void Command_StructuralValidityDoesNotEvaluateLiveGameplayRules()
    {
        // A request may be stale/illegal. Factory methods do not pretend to
        // know ownership, current phase, affordability, or available cards.
        var command = GameCommand.CreateCardAction(
            CommandId, 27, Context(MatchPhase.Cleanup),
            GameCommandType.PlaceEnergy, 9999);
        Assert.That(command.PlayerId, Is.EqualTo(27));
        Assert.That(command.Context.Phase, Is.EqualTo(MatchPhase.Cleanup));
        Assert.That(command.Type, Is.EqualTo(GameCommandType.PlaceEnergy));
    }
}

using System;
using NUnit.Framework;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    private static readonly ReactionChoice OwnershipChoice =
        new ReactionChoice(10000);

    private MatchController CreateOwnershipMatch(
        MatchMode mode = MatchMode.LocalPlayerVsPlayer,
        MatchInputScheme inputScheme =
            MatchInputScheme.SharedKeyboardMouse,
        bool initialize = true)
    {
        var settings = new MatchSettings(
            mode,
            inputScheme,
            mode == MatchMode.PlayerVsAI
                ? AIDifficulty.Easy
                : AIDifficulty.None,
            123,
            Database,
            LoadFighter("Abraxas"),
            LoadFighter("Bones"));

        var controller =
            MatchController.Create(settings);

        if (initialize)
        {
            Assert.IsTrue(
                controller.InitializeMatch().Success);
        }

        return controller;
    }

    private static ReactionOpportunityContext
        CreateOwnershipContext(
            MatchController controller,
            bool opponentReaction = false)
    {
        if (!opponentReaction)
        {
            return new ReactionOpportunityContext(
                controller.Match,
                controller.ActivePlayer.PlayerId,
                SpecialActivationTiming
                    .OwnTurnOpenPhase);
        }

        BeginTurn(controller);

        EnterAttackPhase(controller);

        PlayerState opponent =
            controller.Match.GetOpponent(
                controller.ActivePlayer.PlayerId);

        return new ReactionOpportunityContext(
            controller.Match,
            opponent.PlayerId,
            SpecialActivationTiming
                .OpponentBeforeCommitment);
    }

    private static ReactionWindow CreateOwnershipWindow(
        ReactionOpportunityContext context,
        int windowId = 1)
    {
        return new ReactionWindow(
            windowId,
            context.AuthorizedPlayerId,
            context.TurnNumber,
            context.RoundNumber,
            context.Timing,
            new[] { OwnershipChoice },
            claimDurationSeconds:
                context.Match.Settings
                    .ReactionClaimDurationSeconds,
            sequenceId: context.SequenceId,
            attemptIndex: context.AttemptIndex);
    }

    [Test]
    public void DecisionOwnership_NullMatch_IsRejected()
    {
        Assert.Throws<ArgumentNullException>(
            () => new DecisionOwnershipManager(null));
    }

    [Test]
    public void DecisionOwnership_InactiveMatch_HasNoOwner()
    {
        using var controller =
            CreateOwnershipMatch(
                initialize: false);

        var ownership =
            new DecisionOwnershipManager(
                controller.Match);

        Assert.IsNull(ownership.TurnOwnerId);
        Assert.IsNull(ownership.DecisionOwnerId);

        Assert.IsFalse(
            ownership.CanProcessTurnDecision(
                controller.PlayerOne.PlayerId));

        Assert.IsFalse(
            ownership.CanProcessTurnDecision(
                controller.PlayerTwo.PlayerId));
    }

    [Test]
    public void DecisionOwnership_NormalTurn_BelongsToActivePlayer()
    {
        using var controller =
            CreateOwnershipMatch();

        var ownership =
            new DecisionOwnershipManager(
                controller.Match);

        int activeId =
            controller.ActivePlayer.PlayerId;

        int opponentId =
            controller.Match.GetOpponent(
                activeId).PlayerId;

        Assert.AreEqual(
            activeId,
            ownership.TurnOwnerId);

        Assert.AreEqual(
            activeId,
            ownership.DecisionOwnerId);

        Assert.IsTrue(
            ownership.CanProcessTurnDecision(
                activeId));

        Assert.IsFalse(
            ownership.CanProcessTurnDecision(
                opponentId));
    }

    [TestCase(
        MatchMode.PlayerVsAI,
        MatchInputScheme.KeyboardMouse,
        false)]
    [TestCase(
        MatchMode.PlayerVsAI,
        MatchInputScheme.Gamepad,
        false)]
    [TestCase(
        MatchMode.LocalPlayerVsPlayer,
        MatchInputScheme.SharedKeyboardMouse,
        true)]
    [TestCase(
        MatchMode.LocalPlayerVsPlayer,
        MatchInputScheme.TwoGamepads,
        false)]
    [TestCase(
        MatchMode.LocalPlayerVsPlayer,
        MatchInputScheme.MixedKeyboardMouseAndGamepad,
        false)]
    public void DecisionOwnership_ReadinessPolicy_MatchesInputScheme(
        MatchMode mode,
        MatchInputScheme inputScheme,
        bool requiresReadiness)
    {
        using var controller =
            CreateOwnershipMatch(mode, inputScheme);

        var ownership =
            new DecisionOwnershipManager(
                controller.Match);

        var context =
            CreateOwnershipContext(controller);

        var window =
            CreateOwnershipWindow(context);

        Assert.AreEqual(
            requiresReadiness,
            ownership.RequiresExplicitReadiness);

        Assert.IsTrue(
            ownership.TryAcquireReaction(
                context,
                window,
                100d));

        Assert.AreEqual(
            requiresReadiness
                ? ReactionWindowState.AwaitingReadiness
                : ReactionWindowState.Available,
            window.State);

        Assert.AreEqual(
            requiresReadiness,
            ownership.IsAwaitingReadiness);

        Assert.AreEqual(
            3d,
            window.RemainingClaimSeconds);
    }

    [Test]
    public void DecisionOwnership_OpponentReaction_DoesNotChangeTurn()
    {
        using var controller =
            CreateOwnershipMatch();

        var context =
            CreateOwnershipContext(
                controller,
                opponentReaction: true);

        var window =
            CreateOwnershipWindow(context);

        var ownership =
            new DecisionOwnershipManager(
                controller.Match);

        int turnOwner =
            controller.ActivePlayer.PlayerId;

        int turnNumber =
            controller.TurnNumber;

        int roundNumber =
            controller.RoundNumber;

        Assert.IsTrue(
            ownership.TryAcquireReaction(
                context,
                window,
                100d));

        Assert.AreEqual(
            turnOwner,
            ownership.TurnOwnerId);

        Assert.AreEqual(
            context.AuthorizedPlayerId,
            ownership.DecisionOwnerId);

        Assert.AreNotEqual(
            ownership.TurnOwnerId,
            ownership.DecisionOwnerId);

        Assert.AreEqual(
            turnNumber,
            controller.TurnNumber);

        Assert.AreEqual(
            roundNumber,
            controller.RoundNumber);

        Assert.AreEqual(
            MatchPhase.Attack,
            controller.CurrentPhase);
    }

    [Test]
    public void DecisionOwnership_ReservedReaction_BlocksAllTurnDecisions()
    {
        using var controller =
            CreateOwnershipMatch();

        var context =
            CreateOwnershipContext(
                controller,
                opponentReaction: true);

        var ownership =
            new DecisionOwnershipManager(
                controller.Match);

        var window =
            CreateOwnershipWindow(context);

        Assert.IsTrue(
            ownership.TryAcquireReaction(
                context,
                window,
                100d));

        Assert.IsFalse(
            ownership.CanProcessTurnDecision(
                controller.PlayerOne.PlayerId));

        Assert.IsFalse(
            ownership.CanProcessTurnDecision(
                controller.PlayerTwo.PlayerId));
    }

    [Test]
    public void DecisionOwnership_SharedInput_WaitsForAuthorizedReadiness()
    {
        using var controller =
            CreateOwnershipMatch();

        var context =
            CreateOwnershipContext(
                controller,
                opponentReaction: true);

        var window =
            CreateOwnershipWindow(context);

        var ownership =
            new DecisionOwnershipManager(
                controller.Match);

        ownership.TryAcquireReaction(
            context, window, 100d);

        int ownerId =
            context.AuthorizedPlayerId;

        int wrongPlayerId =
            controller.ActivePlayer.PlayerId;

        Assert.IsFalse(
            ownership.CanClaimReaction(
                window.WindowId,
                ownerId));

        Assert.IsFalse(
            ownership.TryConfirmReadiness(
                window.WindowId,
                wrongPlayerId,
                150d));

        Assert.IsFalse(
            ownership.TryConfirmReadiness(
                window.WindowId + 1,
                ownerId,
                200d));

        Assert.IsTrue(
            ownership.IsAwaitingReadiness);

        Assert.AreEqual(
            3d,
            window.RemainingClaimSeconds);

        Assert.IsTrue(
            ownership.TryConfirmReadiness(
                window.WindowId,
                ownerId,
                500d));

        Assert.IsFalse(
            ownership.IsAwaitingReadiness);

        Assert.IsTrue(
            ownership.CanClaimReaction(
                window.WindowId,
                ownerId));

        Assert.IsTrue(
            window.TryAdvanceTo(
                window.WindowId,
                502d));

        Assert.AreEqual(
            1d,
            window.RemainingClaimSeconds);
    }

    [Test]
    public void DecisionOwnership_DuplicateReadiness_CannotRestartTimer()
    {
        using var controller =
            CreateOwnershipMatch();

        var context =
            CreateOwnershipContext(controller);

        var window =
            CreateOwnershipWindow(context);

        var ownership =
            new DecisionOwnershipManager(
                controller.Match);

        ownership.TryAcquireReaction(
            context, window, 100d);

        Assert.IsTrue(
            ownership.TryConfirmReadiness(
                window.WindowId,
                context.AuthorizedPlayerId,
                101d));

        window.TryAdvanceTo(
            window.WindowId,
            102d);

        Assert.IsFalse(
            ownership.TryConfirmReadiness(
                window.WindowId,
                context.AuthorizedPlayerId,
                103d));

        Assert.AreEqual(
            2d,
            window.RemainingClaimSeconds);
    }

    [Test]
    public void DecisionOwnership_IndependentInput_StartsImmediately()
    {
        using var controller =
            CreateOwnershipMatch(
                inputScheme:
                    MatchInputScheme.TwoGamepads);

        var context =
            CreateOwnershipContext(
                controller,
                opponentReaction: true);

        var window =
            CreateOwnershipWindow(context);

        var ownership =
            new DecisionOwnershipManager(
                controller.Match);

        Assert.IsTrue(
            ownership.TryAcquireReaction(
                context, window, 100d));

        Assert.IsTrue(
            ownership.CanClaimReaction(
                window.WindowId,
                context.AuthorizedPlayerId));

        Assert.IsFalse(
            ownership.TryConfirmReadiness(
                window.WindowId,
                context.AuthorizedPlayerId,
                101d));

        Assert.IsTrue(
            window.TryAdvanceTo(
                window.WindowId,
                102d));

        Assert.AreEqual(
            1d,
            window.RemainingClaimSeconds);
    }

    [TestCase(-1d)]
    [TestCase(double.NaN)]
    [TestCase(double.PositiveInfinity)]
    [TestCase(double.NegativeInfinity)]
    public void DecisionOwnership_InvalidTimestamp_CannotReserveWindow(
        double timestamp)
    {
        using var controller =
            CreateOwnershipMatch(
                inputScheme:
                    MatchInputScheme.TwoGamepads);

        var context =
            CreateOwnershipContext(controller);

        var window =
            CreateOwnershipWindow(context);

        var ownership =
            new DecisionOwnershipManager(
                controller.Match);

        Assert.IsFalse(
            ownership.TryAcquireReaction(
                context,
                window,
                timestamp));

        Assert.IsFalse(
            ownership.HasReservedReaction);

        Assert.AreEqual(
            ReactionWindowState.AwaitingReadiness,
            window.State);
    }

    [Test]
    public void DecisionOwnership_NestedReaction_IsRejected()
    {
        using var controller =
            CreateOwnershipMatch();

        var context =
            CreateOwnershipContext(controller);

        var first =
            CreateOwnershipWindow(context, 1);

        var second =
            CreateOwnershipWindow(context, 2);

        var ownership =
            new DecisionOwnershipManager(
                controller.Match);

        Assert.IsTrue(
            ownership.TryAcquireReaction(
                context, first, 100d));

        Assert.IsFalse(
            ownership.TryAcquireReaction(
                context, second, 101d));

        Assert.AreEqual(
            first.WindowId,
            ownership.ReservedReactionWindowId);

        Assert.AreEqual(
            ReactionWindowState.AwaitingReadiness,
            second.State);
    }

    [Test]
    public void DecisionOwnership_MismatchedWindowContext_IsRejected()
    {
        using var controller =
            CreateOwnershipMatch();

        var context =
            CreateOwnershipContext(controller);

        int opponentId =
            controller.Match.GetOpponent(
                context.AuthorizedPlayerId)
                    .PlayerId;

        var window = new ReactionWindow(
            1,
            opponentId,
            context.TurnNumber,
            context.RoundNumber,
            context.Timing,
            new[] { OwnershipChoice });

        var ownership =
            new DecisionOwnershipManager(
                controller.Match);

        Assert.IsFalse(
            ownership.TryAcquireReaction(
                context,
                window,
                100d));

        Assert.IsFalse(
            ownership.HasReservedReaction);
    }

    [Test]
    public void DecisionOwnership_StaleContext_CannotBeReserved()
    {
        using var controller =
            CreateOwnershipMatch();

        var context =
            CreateOwnershipContext(controller);

        var window =
            CreateOwnershipWindow(context);

        var ownership =
            new DecisionOwnershipManager(
                controller.Match);

        Assert.IsTrue(
            controller.Match.TryAdvancePhase(
                MatchPhase.EnergyPlacement));

        Assert.IsFalse(
            ownership.TryAcquireReaction(
                context,
                window,
                100d));

        Assert.IsFalse(
            ownership.HasReservedReaction);
    }

    [Test]
    public void DecisionOwnership_ClaimAndSelection_RequireCorrectState()
    {
        using var controller =
            CreateOwnershipMatch(
                inputScheme:
                    MatchInputScheme.TwoGamepads);

        var context =
            CreateOwnershipContext(
                controller,
                opponentReaction: true);

        var window =
            CreateOwnershipWindow(context);

        var ownership =
            new DecisionOwnershipManager(
                controller.Match);

        ownership.TryAcquireReaction(
            context, window, 100d);

        int playerId =
            context.AuthorizedPlayerId;

        int wrongPlayerId =
            controller.ActivePlayer.PlayerId;

        Assert.IsTrue(
            ownership.CanClaimReaction(
                window.WindowId,
                playerId));

        Assert.IsFalse(
            ownership.CanClaimReaction(
                window.WindowId,
                wrongPlayerId));

        Assert.IsFalse(
            ownership.CanClaimReaction(
                window.WindowId + 1,
                playerId));

        Assert.IsFalse(
            ownership.CanSelectReactionChoice(
                window.WindowId,
                playerId));

        Assert.IsTrue(
            window.TryClaim(
                window.WindowId,
                playerId,
                101d));

        Assert.IsFalse(
            ownership.CanClaimReaction(
                window.WindowId,
                playerId));

        Assert.IsTrue(
            ownership.CanSelectReactionChoice(
                window.WindowId,
                playerId));

        Assert.IsFalse(
            ownership.CanSelectReactionChoice(
                window.WindowId,
                wrongPlayerId));
    }

    [Test]
    public void DecisionOwnership_ResolvingReaction_PreservesOwner()
    {
        using var controller =
            CreateOwnershipMatch(
                inputScheme:
                    MatchInputScheme.TwoGamepads);

        var context =
            CreateOwnershipContext(
                controller,
                opponentReaction: true);

        var window =
            CreateOwnershipWindow(context);

        var ownership =
            new DecisionOwnershipManager(
                controller.Match);

        ownership.TryAcquireReaction(
            context, window, 100d);

        int playerId =
            context.AuthorizedPlayerId;

        window.TryClaim(
            window.WindowId,
            playerId,
            101d);

        Assert.IsTrue(
            window.TryBeginResolution(
                window.WindowId,
                playerId,
                OwnershipChoice));

        Assert.AreEqual(
            playerId,
            ownership.DecisionOwnerId);

        Assert.IsFalse(
            ownership.CanSelectReactionChoice(
                window.WindowId,
                playerId));

        Assert.IsFalse(
            ownership.CanDeclineReaction(
                window.WindowId,
                playerId));

        Assert.IsFalse(
            ownership.TryReleaseReaction(window));
    }

    [Test]
    public void DecisionOwnership_ClosedWindow_RemainsReservedUntilRelease()
    {
        using var controller =
            CreateOwnershipMatch(
                inputScheme:
                    MatchInputScheme.TwoGamepads);

        var context =
            CreateOwnershipContext(
                controller,
                opponentReaction: true);

        var window =
            CreateOwnershipWindow(context);

        var ownership =
            new DecisionOwnershipManager(
                controller.Match);

        int turnOwner =
            controller.ActivePlayer.PlayerId;

        ownership.TryAcquireReaction(
            context, window, 100d);

        Assert.IsFalse(
            ownership.TryReleaseReaction(window));

        Assert.IsTrue(
            window.TryDecline(
                window.WindowId,
                context.AuthorizedPlayerId,
                101d));

        Assert.IsTrue(
            ownership.HasReservedReaction);

        Assert.IsNull(
            ownership.DecisionOwnerId);

        Assert.IsFalse(
            ownership.CanProcessTurnDecision(
                turnOwner));

        Assert.IsTrue(
            ownership.TryReleaseReaction(window));

        Assert.IsFalse(
            ownership.HasReservedReaction);

        Assert.AreEqual(
            turnOwner,
            ownership.DecisionOwnerId);

        Assert.IsTrue(
            ownership.CanProcessTurnDecision(
                turnOwner));

        Assert.IsFalse(
            ownership.TryReleaseReaction(window));
    }

    [Test]
    public void DecisionOwnership_ReleaseRequiresExactWindowReference()
    {
        using var controller =
            CreateOwnershipMatch();

        var context =
            CreateOwnershipContext(controller);

        var original =
            CreateOwnershipWindow(context);

        var different =
            CreateOwnershipWindow(context);

        var ownership =
            new DecisionOwnershipManager(
                controller.Match);

        ownership.TryAcquireReaction(
            context,
            original,
            100d);

        original.TryCancel(original.WindowId);
        different.TryCancel(different.WindowId);

        Assert.IsFalse(
            ownership.TryReleaseReaction(different));

        Assert.IsTrue(
            ownership.HasReservedReaction);

        Assert.IsTrue(
            ownership.TryReleaseReaction(original));
    }

    [Test]
    public void DecisionOwnership_ExpiredWindow_BlocksUntilReleased()
    {
        using var controller =
            CreateOwnershipMatch(
                inputScheme:
                    MatchInputScheme.TwoGamepads);

        var context =
            CreateOwnershipContext(controller);

        var window =
            CreateOwnershipWindow(context);

        var ownership =
            new DecisionOwnershipManager(
                controller.Match);

        ownership.TryAcquireReaction(
            context, window, 100d);

        Assert.IsTrue(
            window.TryAdvanceTo(
                window.WindowId,
                103d));

        Assert.AreEqual(
            ReactionWindowCloseReason.Expired,
            window.CloseReason);

        Assert.IsNull(
            ownership.DecisionOwnerId);

        Assert.IsFalse(
            ownership.CanProcessTurnDecision(
                controller.ActivePlayer.PlayerId));

        Assert.IsTrue(
            ownership.TryReleaseReaction(window));

        Assert.AreEqual(
            controller.ActivePlayer.PlayerId,
            ownership.DecisionOwnerId);
    }

    [Test]
    public void DecisionOwnership_StaleReservation_FailsClosed()
    {
        using var controller =
            CreateOwnershipMatch();

        var context =
            CreateOwnershipContext(controller);

        var window =
            CreateOwnershipWindow(context);

        var ownership =
            new DecisionOwnershipManager(
                controller.Match);

        ownership.TryAcquireReaction(
            context, window, 100d);

        // Simulate unexpected external progression.
        Assert.IsTrue(
            controller.Match.TryAdvancePhase(
                MatchPhase.EnergyPlacement));

        Assert.IsNull(
            ownership.DecisionOwnerId);

        Assert.IsFalse(
            ownership.TryConfirmReadiness(
                window.WindowId,
                context.AuthorizedPlayerId,
                101d));

        Assert.IsFalse(
            ownership.CanProcessTurnDecision(
                controller.ActivePlayer.PlayerId));

        Assert.IsTrue(
            window.TryCancel(window.WindowId));

        Assert.IsTrue(
            ownership.TryReleaseReaction(window));

        Assert.AreEqual(
            controller.ActivePlayer.PlayerId,
            ownership.DecisionOwnerId);
    }

    [Test]
    public void DecisionOwnership_TerminalMatch_HasNoOwner()
    {
        using var controller =
            CreateOwnershipMatch();

        var context =
            CreateOwnershipContext(controller);

        var window =
            CreateOwnershipWindow(context);

        var ownership =
            new DecisionOwnershipManager(
                controller.Match);

        ownership.TryAcquireReaction(
            context, window, 100d);

        Assert.IsTrue(
            controller.AbortMatch().Success);

        Assert.IsNull(
            ownership.TurnOwnerId);

        Assert.IsNull(
            ownership.DecisionOwnerId);

        Assert.IsFalse(
            ownership.IsReactionOwner(
                window.WindowId,
                context.AuthorizedPlayerId));

        Assert.IsTrue(
            window.TryCancel(window.WindowId));

        Assert.IsTrue(
            ownership.TryReleaseReaction(window));

        Assert.IsNull(
            ownership.DecisionOwnerId);
    }

    [Test]
    public void DecisionOwnership_LiveReactionRelease_PreservesAttackLock()
    {
        using var controller =
            CreateOwnershipMatch(
                inputScheme:
                    MatchInputScheme.TwoGamepads);

        PlayerState attacker =
            BeginTurn(controller);

        PlayerState defender =
            controller.Match.GetOpponent(
                attacker.PlayerId);

        var sequence =
            PrepareSequence(
                controller,
                attacker,
                0,
                AttackTier.Tier1);

        EnterAttackPhase(controller);

        var session =
            Declare(controller, sequence);

        var execution =
            BeginAttempt(
                controller,
                session,
                0);

        var context =
            new ReactionOpportunityContext(
                controller.Match,
                defender.PlayerId,
                SpecialActivationTiming
                    .IncomingAttackBeforeDamage,
                session,
                0,
                execution);

        var window =
            CreateOwnershipWindow(context);

        var ownership =
            new DecisionOwnershipManager(
                controller.Match);

        bool acquired =
            ownership.TryAcquireReaction(
                context,
                window,
                100d);

        bool defenderOwnsDecision =
            ownership.DecisionOwnerId ==
                defender.PlayerId;

        bool declined =
            window.TryDecline(
                window.WindowId,
                defender.PlayerId,
                101d);

        bool released =
            ownership.TryReleaseReaction(window);

        bool attackStillResolving =
            controller.IsResolving;

        bool ordinaryTurnBlocked =
            !ownership.CanProcessTurnDecision(
                attacker.PlayerId);

        int? restoredDecisionOwner =
            ownership.DecisionOwnerId;

        FinishAttempt(
            controller,
            session,
            execution);

        Assert.IsTrue(acquired);
        Assert.IsTrue(defenderOwnsDecision);

        Assert.IsTrue(declined);
        Assert.IsTrue(released);

        Assert.IsTrue(attackStillResolving);
        Assert.IsTrue(ordinaryTurnBlocked);

        Assert.AreEqual(
            attacker.PlayerId,
            restoredDecisionOwner);

        Assert.IsFalse(controller.IsResolving);
    }
}
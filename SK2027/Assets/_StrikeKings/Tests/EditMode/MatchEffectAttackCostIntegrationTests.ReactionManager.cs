using System;
using NUnit.Framework;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    private MatchController StartReactionManagerMatch(
        EffectCatalogTestFixture catalog,
        MatchMode mode = MatchMode.PlayerVsAI,
        MatchInputScheme inputScheme =
            MatchInputScheme.KeyboardMouse)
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
            LoadFighter("Bones"),
            effectDefinitionCatalog: catalog.Catalog);

        var controller =
            MatchController.Create(settings);

        Assert.IsTrue(
            controller.InitializeMatch().Success);

        return controller;
    }

    private static ReactionOpportunityContext
        CreateManagerOwnContext(
            MatchController controller)
    {
        return new ReactionOpportunityContext(
            controller.Match,
            controller.ActivePlayer.PlayerId,
            SpecialActivationTiming.OwnTurnOpenPhase);
    }

    [Test]
    public void ReactionManager_NullController_IsRejected()
    {
        Assert.Throws<ArgumentNullException>(
            () => new ReactionManager(null));
    }

    [Test]
    public void ReactionManager_InitialState_HasNoPendingReaction()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartReactionManagerMatch(catalog);

        var manager =
            new ReactionManager(controller);

        Assert.IsFalse(manager.HasPendingReaction);
        Assert.IsFalse(manager.HasPendingClosure);

        Assert.IsNull(manager.CurrentWindowId);
        Assert.IsNull(manager.CurrentState);

        Assert.AreEqual(
            controller.ActivePlayer.PlayerId,
            manager.DecisionOwnerId);
    }

    [Test]
    public void ReactionManager_NoEligibleSpecials_DoesNotOpenWindow()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartReactionManagerMatch(catalog);

        PrepareActualSpecialCard(
            controller,
            controller.ActivePlayer,
            SpecialType.Block);

        var manager =
            new ReactionManager(controller);

        var outcome =
            manager.OpenReaction(
                CreateManagerOwnContext(controller),
                100d);

        Assert.AreEqual(
            ReactionOpenOutcome.NoEligibleChoices,
            outcome);

        Assert.IsFalse(manager.HasPendingReaction);

        Assert.IsTrue(
            manager.CanProcessTurnDecision(
                controller.ActivePlayer.PlayerId));
    }

    [Test]
    public void ReactionManager_ValidOpportunity_OpensWindow()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartReactionManagerMatch(catalog);

        PrepareActualSpecialCard(
            controller,
            controller.ActivePlayer,
            SpecialType.Calculate);

        var manager =
            new ReactionManager(controller);

        var outcome =
            manager.OpenReaction(
                CreateManagerOwnContext(controller),
                100d);

        Assert.AreEqual(
            ReactionOpenOutcome.Opened,
            outcome);

        Assert.IsTrue(manager.HasPendingReaction);

        Assert.AreEqual(
            1,
            manager.CurrentWindowId);

        Assert.AreEqual(
            ReactionWindowState.Available,
            manager.CurrentState);

        Assert.AreEqual(
            3d,
            manager.RemainingClaimSeconds);

        Assert.IsFalse(
            manager.CanProcessTurnDecision(
                controller.ActivePlayer.PlayerId));
    }

    [TestCase(-1d)]
    [TestCase(double.NaN)]
    [TestCase(double.PositiveInfinity)]
    [TestCase(double.NegativeInfinity)]
    public void ReactionManager_InvalidTimestamp_PreventsOpening(
        double timestamp)
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartReactionManagerMatch(catalog);

        PrepareActualSpecialCard(
            controller,
            controller.ActivePlayer,
            SpecialType.Calculate);

        var manager =
            new ReactionManager(controller);

        Assert.AreEqual(
            ReactionOpenOutcome.InvalidContext,
            manager.OpenReaction(
                CreateManagerOwnContext(controller),
                timestamp));

        Assert.IsFalse(manager.HasPendingReaction);
    }

    [Test]
    public void ReactionManager_StaleContext_PreventsOpening()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartReactionManagerMatch(catalog);

        PrepareActualSpecialCard(
            controller,
            controller.ActivePlayer,
            SpecialType.Calculate);

        var context =
            CreateManagerOwnContext(controller);

        var manager =
            new ReactionManager(controller);

        BeginTurn(controller);

        Assert.AreEqual(
            ReactionOpenOutcome.InvalidContext,
            manager.OpenReaction(
                context,
                100d));

        Assert.IsFalse(manager.HasPendingReaction);
    }

    [Test]
    public void ReactionManager_PendingWindow_PreventsAnotherOpening()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartReactionManagerMatch(catalog);

        PrepareActualSpecialCard(
            controller,
            controller.ActivePlayer,
            SpecialType.Calculate);

        var context =
            CreateManagerOwnContext(controller);

        var manager =
            new ReactionManager(controller);

        Assert.AreEqual(
            ReactionOpenOutcome.Opened,
            manager.OpenReaction(context, 100d));

        Assert.AreEqual(
            ReactionOpenOutcome.WindowPending,
            manager.OpenReaction(context, 101d));

        Assert.AreEqual(
            1,
            manager.CurrentWindowId);
    }

    [Test]
    public void ReactionManager_SharedInput_WaitsForReadiness()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartReactionManagerMatch(
                catalog,
                MatchMode.LocalPlayerVsPlayer,
                MatchInputScheme.SharedKeyboardMouse);

        PlayerState attacker =
            BeginTurn(controller);

        PlayerState defender =
            controller.Match.GetOpponent(
                attacker.PlayerId);

        PrepareActualSpecialCard(
            controller,
            defender,
            SpecialType.Intimidate);

        EnterAttackPhase(controller);

        var context =
            new ReactionOpportunityContext(
                controller.Match,
                defender.PlayerId,
                SpecialActivationTiming
                    .OpponentBeforeCommitment);

        var manager =
            new ReactionManager(controller);

        Assert.AreEqual(
            ReactionOpenOutcome.Opened,
            manager.OpenReaction(context, 100d));

        int windowId =
            manager.CurrentWindowId.Value;

        Assert.AreEqual(
            attacker.PlayerId,
            manager.TurnOwnerId);

        Assert.AreEqual(
            defender.PlayerId,
            manager.DecisionOwnerId);

        Assert.IsTrue(
            manager.IsAwaitingReadiness);

        Assert.IsFalse(
            manager.TryAdvanceTo(
                windowId,
                1000d));

        Assert.IsFalse(
            manager.TryClaim(
                windowId,
                defender.PlayerId,
                1000d));

        Assert.IsFalse(
            manager.TryConfirmReadiness(
                windowId,
                attacker.PlayerId,
                1000d));

        Assert.AreEqual(
            3d,
            manager.RemainingClaimSeconds);

        Assert.IsTrue(
            manager.TryConfirmReadiness(
                windowId,
                defender.PlayerId,
                1000d));

        Assert.IsTrue(
            manager.TryAdvanceTo(
                windowId,
                1002d));

        Assert.AreEqual(
            1d,
            manager.RemainingClaimSeconds);

        Assert.IsTrue(
            manager.TryClaim(
                windowId,
                defender.PlayerId,
                1002.5d));
    }

    [Test]
    public void ReactionManager_ChoicesArePrivateUntilAuthorizedClaim()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartReactionManagerMatch(catalog);

        PlayerState player =
            controller.ActivePlayer;

        CardInstance card =
            PrepareActualSpecialCard(
                controller,
                player,
                SpecialType.Calculate);

        int opponentId =
            controller.Match.GetOpponent(
                player.PlayerId).PlayerId;

        var manager =
            new ReactionManager(controller);

        manager.OpenReaction(
            CreateManagerOwnContext(controller),
            100d);

        int windowId =
            manager.CurrentWindowId.Value;

        Assert.IsEmpty(
            manager.GetClaimedChoices(
                windowId,
                player.PlayerId));

        Assert.IsTrue(
            manager.TryClaim(
                windowId,
                player.PlayerId,
                101d));

        CollectionAssert.Contains(
            manager.GetClaimedChoices(
                windowId,
                player.PlayerId),
            new ReactionChoice(card.InstanceId));

        Assert.IsEmpty(
            manager.GetClaimedChoices(
                windowId,
                opponentId));

        Assert.IsEmpty(
            manager.GetClaimedChoices(
                windowId + 1,
                player.PlayerId));
    }

    [Test]
    public void ReactionManager_ClaimStopsCountdownPermanently()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartReactionManagerMatch(catalog);

        PrepareActualSpecialCard(
            controller,
            controller.ActivePlayer,
            SpecialType.Calculate);

        var manager =
            new ReactionManager(controller);

        manager.OpenReaction(
            CreateManagerOwnContext(controller),
            100d);

        int windowId =
            manager.CurrentWindowId.Value;

        int playerId =
            controller.ActivePlayer.PlayerId;

        Assert.IsTrue(
            manager.TryClaim(
                windowId,
                playerId,
                101d));

        Assert.IsFalse(
            manager.TryAdvanceTo(
                windowId,
                500d));

        Assert.IsFalse(
            manager.TryClaim(
                windowId,
                playerId,
                501d));

        Assert.AreEqual(
            ReactionWindowState.Claimed,
            manager.CurrentState);

        Assert.AreEqual(
            2d,
            manager.RemainingClaimSeconds);
    }

    [Test]
    public void ReactionManager_UnauthorizedCommands_DoNotMutateWindow()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartReactionManagerMatch(catalog);

        PrepareActualSpecialCard(
            controller,
            controller.ActivePlayer,
            SpecialType.Calculate);

        var manager =
            new ReactionManager(controller);

        manager.OpenReaction(
            CreateManagerOwnContext(controller),
            100d);

        int windowId =
            manager.CurrentWindowId.Value;

        int playerId =
            controller.ActivePlayer.PlayerId;

        int opponentId =
            controller.Match.GetOpponent(
                playerId).PlayerId;

        Assert.IsFalse(
            manager.TryClaim(
                windowId,
                opponentId,
                101d));

        Assert.IsFalse(
            manager.TryDecline(
                windowId,
                opponentId,
                101d));

        Assert.IsFalse(
            manager.TryClaim(
                windowId + 1,
                playerId,
                101d));

        Assert.IsFalse(
            manager.TryAdvanceTo(
                windowId + 1,
                103d));

        Assert.IsFalse(
            manager.TryCancel(windowId + 1));

        Assert.AreEqual(
            ReactionWindowState.Available,
            manager.CurrentState);

        Assert.AreEqual(
            3d,
            manager.RemainingClaimSeconds);
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    public void ReactionManager_Deadline_ProducesExpiredClosure(
        int operation)
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartReactionManagerMatch(catalog);

        PrepareActualSpecialCard(
            controller,
            controller.ActivePlayer,
            SpecialType.Calculate);

        var manager =
            new ReactionManager(controller);

        manager.OpenReaction(
            CreateManagerOwnContext(controller),
            100d);

        int windowId =
            manager.CurrentWindowId.Value;

        int playerId =
            controller.ActivePlayer.PlayerId;

        switch (operation)
        {
            case 0:

                Assert.IsTrue(
                    manager.TryAdvanceTo(
                        windowId,
                        103d));

                break;

            case 1:

                Assert.IsFalse(
                    manager.TryClaim(
                        windowId,
                        playerId,
                        103d));

                break;

            case 2:

                Assert.IsFalse(
                    manager.TryDecline(
                        windowId,
                        playerId,
                        103d));

                break;
        }

        Assert.IsTrue(manager.HasPendingClosure);

        Assert.AreEqual(
            ReactionWindowCloseReason.Expired,
            manager.CurrentCloseReason);

        Assert.IsFalse(
            manager.CanProcessTurnDecision(
                playerId));

        Assert.IsTrue(
            manager.TryConsumeClosure(
                windowId,
                out ReactionClosure closure));

        Assert.AreEqual(
            ReactionWindowCloseReason.Expired,
            closure.Reason);

        Assert.IsTrue(
            manager.CanProcessTurnDecision(
                playerId));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ReactionManager_Decline_DoesNotConsumeGameplayResources(
        bool claimed)
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartReactionManagerMatch(catalog);

        PlayerState player =
            controller.ActivePlayer;

        PrepareActualSpecialCard(
            controller,
            player,
            SpecialType.Calculate);

        int[] originalHand =
            GetHandIds(player);

        int originalEnergy =
            player.Energy.AvailableEnergy;

        var manager =
            new ReactionManager(controller);

        manager.OpenReaction(
            CreateManagerOwnContext(controller),
            100d);

        int windowId =
            manager.CurrentWindowId.Value;

        if (claimed)
        {
            Assert.IsTrue(
                manager.TryClaim(
                    windowId,
                    player.PlayerId,
                    101d));
        }

        Assert.IsTrue(
            manager.TryDecline(
                windowId,
                player.PlayerId,
                claimed ? 500d : 101d));

        Assert.IsTrue(
            manager.TryConsumeClosure(
                windowId,
                out ReactionClosure closure));

        Assert.AreEqual(
            ReactionWindowCloseReason.Declined,
            closure.Reason);

        CollectionAssert.AreEqual(
            originalHand,
            GetHandIds(player));

        Assert.AreEqual(
            originalEnergy,
            player.Energy.AvailableEnergy);

        Assert.IsNull(
            player.Effects.ActiveSpecial);

        Assert.IsTrue(
            controller.SpecialCards.Allowances
                .TryGetAllowance(
                    player.PlayerId,
                    out _,
                    out int used));

        Assert.AreEqual(0, used);
    }

    [Test]
    public void ReactionManager_ClosureConsumedExactlyOnce()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartReactionManagerMatch(catalog);

        PrepareActualSpecialCard(
            controller,
            controller.ActivePlayer,
            SpecialType.Calculate);

        var context =
            CreateManagerOwnContext(controller);

        var manager =
            new ReactionManager(controller);

        manager.OpenReaction(context, 100d);

        int windowId =
            manager.CurrentWindowId.Value;

        Assert.IsFalse(
            manager.TryConsumeClosure(
                windowId,
                out _));

        Assert.IsTrue(
            manager.TryCancel(windowId));

        Assert.IsTrue(
            manager.HasPendingReaction);

        Assert.AreEqual(
            ReactionOpenOutcome.WindowPending,
            manager.OpenReaction(
                context,
                101d));

        Assert.IsFalse(
            manager.TryConsumeClosure(
                windowId + 1,
                out _));

        Assert.IsTrue(
            manager.TryConsumeClosure(
                windowId,
                out ReactionClosure closure));

        Assert.AreEqual(
            windowId,
            closure.WindowId);

        Assert.AreSame(
            context,
            closure.Context);

        Assert.AreEqual(
            ReactionWindowCloseReason.Cancelled,
            closure.Reason);

        Assert.IsFalse(
            manager.TryConsumeClosure(
                windowId,
                out _));

        Assert.IsFalse(manager.HasPendingReaction);
        Assert.IsFalse(manager.HasPendingClosure);
    }

    [Test]
    public void ReactionManager_WindowIdentities_AreNeverReused()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartReactionManagerMatch(catalog);

        PrepareActualSpecialCard(
            controller,
            controller.ActivePlayer,
            SpecialType.Calculate);

        var manager =
            new ReactionManager(controller);

        manager.OpenReaction(
            CreateManagerOwnContext(controller),
            100d);

        int firstId =
            manager.CurrentWindowId.Value;

        manager.TryCancel(firstId);

        manager.TryConsumeClosure(
            firstId,
            out _);

        BeginTurn(controller);

        Assert.AreEqual(
            ReactionOpenOutcome.Opened,
            manager.OpenReaction(
                CreateManagerOwnContext(controller),
                200d));

        int secondId =
            manager.CurrentWindowId.Value;

        Assert.AreEqual(
            firstId + 1,
            secondId);

        Assert.IsFalse(
            manager.TryCancel(firstId));

        Assert.IsFalse(
            manager.TryConsumeClosure(
                firstId,
                out _));

        Assert.AreEqual(
            ReactionWindowState.Available,
            manager.CurrentState);
    }

    [Test]
    public void ReactionManager_StaleReservation_IsCancelled()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartReactionManagerMatch(catalog);

        PrepareActualSpecialCard(
            controller,
            controller.ActivePlayer,
            SpecialType.Calculate);

        var manager =
            new ReactionManager(controller);

        manager.OpenReaction(
            CreateManagerOwnContext(controller),
            100d);

        int windowId =
            manager.CurrentWindowId.Value;

        // Simulates unexpected external progression.
        Assert.IsTrue(
            controller.Match.TryAdvancePhase(
                MatchPhase.EnergyPlacement));

        Assert.IsTrue(
            manager.TryAdvanceTo(
                windowId,
                101d));

        Assert.AreEqual(
            ReactionWindowCloseReason.Cancelled,
            manager.CurrentCloseReason);

        Assert.IsTrue(
            manager.TryConsumeClosure(
                windowId,
                out _));
    }

    [Test]
    public void ReactionManager_InvalidatedOffers_PreventClaim()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartReactionManagerMatch(catalog);

        PlayerState player =
            controller.ActivePlayer;

        CardInstance card =
            PrepareActualSpecialCard(
                controller,
                player,
                SpecialType.Calculate);

        var manager =
            new ReactionManager(controller);

        manager.OpenReaction(
            CreateManagerOwnContext(controller),
            100d);

        int windowId =
            manager.CurrentWindowId.Value;

        Assert.IsTrue(
            controller.ZoneManager.TryTransferCard(
                card.InstanceId,
                CardZone.Hand,
                CardZone.DiscardPile));

        Assert.IsFalse(
            manager.TryClaim(
                windowId,
                player.PlayerId,
                101d));

        Assert.AreEqual(
            ReactionWindowCloseReason.Cancelled,
            manager.CurrentCloseReason);
    }

    [Test]
    public void ReactionManager_ClaimedChoices_AreRevalidated()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartReactionManagerMatch(catalog);

        PlayerState player =
            controller.ActivePlayer;

        CardInstance card =
            PrepareActualSpecialCard(
                controller,
                player,
                SpecialType.Calculate);

        var manager =
            new ReactionManager(controller);

        manager.OpenReaction(
            CreateManagerOwnContext(controller),
            100d);

        int windowId =
            manager.CurrentWindowId.Value;

        Assert.IsTrue(
            manager.TryClaim(
                windowId,
                player.PlayerId,
                101d));

        Assert.IsTrue(
            controller.ZoneManager.TryTransferCard(
                card.InstanceId,
                CardZone.Hand,
                CardZone.DiscardPile));

        CollectionAssert.DoesNotContain(
            manager.GetClaimedChoices(
                windowId,
                player.PlayerId),
            new ReactionChoice(card.InstanceId));

        Assert.IsTrue(
            manager.TryDecline(
                windowId,
                player.PlayerId,
                500d));
    }

    [Test]
    public void ReactionManager_LiveDefenseWindow_PreservesParentAttack()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartReactionManagerMatch(catalog);

        PlayerState attacker =
            BeginTurn(controller);

        PlayerState defender =
            controller.Match.GetOpponent(
                attacker.PlayerId);

        CardInstance block =
            PrepareActualSpecialCard(
                controller,
                defender,
                SpecialType.Block);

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

        var manager =
            new ReactionManager(controller);

        ReactionOpenOutcome opened =
            manager.OpenReaction(
                context,
                100d);

        bool claimed = false;
        bool offeredBlock = false;
        bool declined = false;
        bool consumed = false;

        ReactionClosure closure = null;

        if (manager.CurrentWindowId.HasValue)
        {
            int windowId =
                manager.CurrentWindowId.Value;

            claimed =
                manager.TryClaim(
                    windowId,
                    defender.PlayerId,
                    101d);

            foreach (ReactionChoice choice in
                     manager.GetClaimedChoices(
                         windowId,
                         defender.PlayerId))
            {
                if (choice.CardInstanceId ==
                    block.InstanceId)
                {
                    offeredBlock = true;
                }
            }

            declined =
                manager.TryDecline(
                    windowId,
                    defender.PlayerId,
                    500d);

            consumed =
                manager.TryConsumeClosure(
                    windowId,
                    out closure);
        }

        bool parentStillResolving =
            controller.IsResolving;

        bool ordinaryTurnBlocked =
            !manager.CanProcessTurnDecision(
                attacker.PlayerId);

        FinishAttempt(
            controller,
            session,
            execution);

        Assert.AreEqual(
            ReactionOpenOutcome.Opened,
            opened);

        Assert.IsTrue(claimed);
        Assert.IsTrue(offeredBlock);
        Assert.IsTrue(declined);
        Assert.IsTrue(consumed);

        Assert.IsTrue(parentStillResolving);
        Assert.IsTrue(ordinaryTurnBlocked);

        Assert.IsNotNull(closure);

        Assert.AreEqual(
            session.Chain.SequenceId,
            closure.SequenceId);

        Assert.AreEqual(
            0,
            closure.AttemptIndex);

        Assert.AreSame(
            session,
            closure.Context.Session);

        Assert.AreEqual(
            CardZone.Hand,
            controller.ZoneManager.GetZone(
                block.InstanceId));
    }
}
using NUnit.Framework;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    [TestCase(MatchInputScheme.SharedKeyboardMouse)]
    [TestCase(MatchInputScheme.TwoGamepads)]
    [TestCase(MatchInputScheme.MixedKeyboardMouseAndGamepad)]
    public void Phase10Ownership_ClosedReservationThenNextTurn(
        MatchInputScheme input)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(
            catalog, "Abraxas", MatchMode.LocalPlayerVsPlayer, input);

        PlayerState attacker =
            EnterReactionAuthorityAttackPhase(controller);
        PlayerState defender = GetFinisherDefender(controller);
        var manager = controller.Reactions;

        Assert.That(manager.TurnOwnerId, Is.EqualTo(attacker.PlayerId));
        Assert.That(manager.DecisionOwnerId, Is.EqualTo(attacker.PlayerId));
        Assert.That(manager.CanProcessTurnDecision(attacker.PlayerId), Is.True);
        Assert.That(manager.CanProcessTurnDecision(defender.PlayerId), Is.False);

        var intimidate = PrepareActualSpecialCard(
            controller, defender, SpecialType.Intimidate,
            SpecialTrigger.AttackDeclared | SpecialTrigger.BeforeAttackResolution);
        var sequence = PrepareDamageSequence(controller, attacker, 12);

        Assert.That(controller.DeclareAttackSequenceWithReactions(
            attacker.PlayerId, defender.PlayerId, sequence, 102d).Outcome,
            Is.EqualTo(MatchCommandOutcome.PendingReaction));

        int windowId = manager.CurrentWindowId.Value;
        Assert.That(manager.TurnOwnerId, Is.EqualTo(attacker.PlayerId));
        Assert.That(manager.DecisionOwnerId, Is.EqualTo(defender.PlayerId));
        Assert.That(manager.CanProcessTurnDecision(attacker.PlayerId), Is.False);
        Assert.That(manager.CanProcessTurnDecision(defender.PlayerId), Is.False);

        if (input == MatchInputScheme.SharedKeyboardMouse)
        {
            Assert.That(manager.IsAwaitingReadiness, Is.True);
            Assert.That(manager.TryConfirmReadiness(
                windowId, attacker.PlayerId, 103d), Is.False);
            Assert.That(manager.TryConfirmReadiness(
                windowId, defender.PlayerId, 103d), Is.True);
        }

        Assert.That(manager.TryClaim(
            windowId, defender.PlayerId, 104d), Is.True);
        Assert.That(manager.TryDecline(
            windowId, defender.PlayerId, 105d), Is.True);

        // Closed does not mean consumed. Do not restore turn authority yet.
        Assert.That(manager.HasPendingClosure, Is.True);
        Assert.That(manager.TurnOwnerId, Is.EqualTo(attacker.PlayerId));
        Assert.That(manager.DecisionOwnerId, Is.Null);
        Assert.That(manager.CanProcessTurnDecision(attacker.PlayerId), Is.False);
        Assert.That(manager.CanProcessTurnDecision(defender.PlayerId), Is.False);
        Assert.That(controller.ZoneManager.GetZone(intimidate.InstanceId),
            Is.EqualTo(CardZone.Hand));

        Assert.That(controller.ReactionScheduling.TryAdvanceAndConsume(106d),
            Is.True);
        AssertLifecycleDrained(controller, windowId,
            ReactionWindowCloseReason.Declined, 0);
        Assert.That(manager.DecisionOwnerId, Is.EqualTo(attacker.PlayerId));
        Assert.That(manager.CanProcessTurnDecision(attacker.PlayerId), Is.True);

        // Pass instead of declaring the attack, then transfer normal turn ownership.
        Assert.That(controller.CompleteAttackPhaseWithReactions(
            attacker.PlayerId, 107d).Success, Is.True);

        double now = 108d;
        AcceptanceFinishCleanupAndEnd(controller, attacker, ref now);

        Assert.That(controller.Reactions, Is.SameAs(manager));
        Assert.That(manager.TurnOwnerId, Is.EqualTo(defender.PlayerId));
        Assert.That(manager.DecisionOwnerId, Is.EqualTo(defender.PlayerId));
        Assert.That(manager.CanProcessTurnDecision(attacker.PlayerId), Is.False);
        Assert.That(manager.CanProcessTurnDecision(defender.PlayerId), Is.True);
        Assert.That(manager.CanProcessTurnDecision(-1), Is.False);
        Assert.That(manager.TryClaim(windowId, defender.PlayerId, now), Is.False);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Phase10Ownership_TerminalMatchRejectsAllDecisions(bool claim)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartReactionAuthorityMatch(catalog);
        PlayerState owner = EnterReactionAuthorityAttackPhase(controller);
        PlayerState opponent = controller.Match.GetOpponent(owner.PlayerId);

        PrepareActualSpecialCard(controller, owner, SpecialType.Flow);
        int windowId = OpenLifecycleOwnReaction(controller, owner);
        var manager = controller.Reactions;

        if (claim)
            Assert.That(manager.TryClaim(windowId, owner.PlayerId, 103d), Is.True);

        Assert.That(controller.AbortMatch().Success, Is.True);
        AssertLifecycleDrained(controller, windowId,
            ReactionWindowCloseReason.Cancelled, 0);

        Assert.That(manager.TurnOwnerId, Is.Null);
        Assert.That(manager.DecisionOwnerId, Is.Null);
        Assert.That(manager.CanProcessTurnDecision(owner.PlayerId), Is.False);
        Assert.That(manager.CanProcessTurnDecision(opponent.PlayerId), Is.False);
        Assert.That(manager.TryClaim(windowId, owner.PlayerId, 104d), Is.False);
        Assert.That(manager.GetClaimedChoices(windowId, owner.PlayerId), Is.Empty);
    }
}


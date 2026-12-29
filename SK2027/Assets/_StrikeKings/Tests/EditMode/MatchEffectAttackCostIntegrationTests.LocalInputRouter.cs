using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    private static (LocalInputDevice One, LocalInputDevice Two) RouterDevices(
        MatchInputScheme scheme, bool reverseMixed = false)
    {
        var keyboard = LocalInputDevice.KeyboardMouse;
        var first = LocalInputDevice.Gamepad(11);
        var second = LocalInputDevice.Gamepad(22);
        if (scheme == MatchInputScheme.SharedKeyboardMouse) return (keyboard, keyboard);
        if (scheme == MatchInputScheme.TwoGamepads) return (first, second);
        return reverseMixed ? (first, keyboard) : (keyboard, first);
    }

    private static LocalInputDevice RouterDeviceFor(MatchController controller, int playerId,
        (LocalInputDevice One, LocalInputDevice Two) devices) =>
        playerId == controller.PlayerOne.PlayerId ? devices.One : devices.Two;

    private static PlayerDecisionSnapshot RouterCapture(LocalInputRouter router, LocalInputDevice source)
    {
        Assert.That(router.TryCaptureDecision(source, out var view), Is.True);
        Assert.That(view, Is.Not.Null);
        return view;
    }

    private static CommandProcessingResult RouterSubmit(LocalInputRouter router, LocalInputDevice source,
        PlayerDecisionSnapshot view, GameCommandType type, double now)
    {
        var command = view.LegalActions.Commands.Single(c => c.Type == type);
        Assert.That(router.TrySubmitAction(source, view, command, now, out var result), Is.True);
        Assert.That(result, Is.Not.Null);
        return result;
    }

    [TestCase(MatchInputScheme.SharedKeyboardMouse, false)]
    [TestCase(MatchInputScheme.TwoGamepads, false)]
    [TestCase(MatchInputScheme.MixedKeyboardMouseAndGamepad, false)]
    [TestCase(MatchInputScheme.MixedKeyboardMouseAndGamepad, true)]
    public void LocalRouter_OnlyAssignedDecisionOwnerCanCaptureAndSubmit(
        MatchInputScheme scheme, bool reverseMixed)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas", MatchMode.LocalPlayerVsPlayer, scheme);
        ClearSchedulingFixtureHandSpecials(controller);
        var devices = RouterDevices(scheme, reverseMixed);
        var router = new LocalInputRouter(controller, devices.One, devices.Two);
        var processor = controller.ParticipantCommands;
        Assert.That(router.MatchId, Is.EqualTo(processor.MatchId));
        Assert.That(processor.RefreshDecision(100d), Is.True);
        var owner = controller.ActivePlayer;
        var opponent = controller.Match.GetOpponent(owner.PlayerId);
        var source = RouterDeviceFor(controller, owner.PlayerId, devices);
        var wrong = scheme == MatchInputScheme.SharedKeyboardMouse
            ? LocalInputDevice.Gamepad(99) : RouterDeviceFor(controller, opponent.PlayerId, devices);
        Assert.That(router.TryResolveParticipant(source, out int id), Is.True);
        Assert.That(id, Is.EqualTo(owner.PlayerId));
        Assert.That(router.TryResolveParticipant(wrong, out _), Is.False);
        var view = RouterCapture(router, source);
        Assert.That(view.PlayerId, Is.EqualTo(owner.PlayerId));
        Assert.That(view.PrivateCardsVisible, Is.True);
        Assert.That(router.TryCaptureDecision(wrong, out var denied), Is.False);
        Assert.That(denied, Is.Null);
        foreach (var card in opponent.GetCardsInZone(CardZone.Hand))
            Assert.That(view.FindOwnCard(card.InstanceId), Is.Null);
        var begin = view.LegalActions.Commands.Single(c => c.Type == GameCommandType.BeginDraw);
        Assert.That(router.TrySubmitAction(wrong, view, begin, 100d, out var rejected), Is.False);
        Assert.That(rejected, Is.Null);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.BeginDraw));
        Assert.That(router.TrySubmitAction(source, view, begin, 100d, out var result), Is.True);
        Assert.That(result.Success, Is.True);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.EnergyPlacement));
        Assert.That(router.TrySubmitAction(source, view, begin, 100d, out _), Is.False);
    }

    [Test]
    public void LocalRouter_RejectsForgedReplacedAndClearedViews()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas",
            MatchMode.LocalPlayerVsPlayer, MatchInputScheme.SharedKeyboardMouse);
        ClearSchedulingFixtureHandSpecials(controller);
        var source = LocalInputDevice.KeyboardMouse;
        var router = new LocalInputRouter(controller, source, source);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(100d), Is.True);
        var first = RouterCapture(router, source);
        var second = RouterCapture(router, source);
        Assert.That(first.Context, Is.EqualTo(second.Context));
        var old = first.LegalActions.Commands.Single();
        var current = second.LegalActions.Commands.Single();
        var fake = GameCommand.CreateTurnAction(current.CommandId, current.PlayerId,
            current.Context, current.Type);
        Assert.That(router.TrySubmitAction(source, first, old, 100d, out _), Is.False);
        Assert.That(router.TrySubmitAction(source, second, fake, 100d, out _), Is.False);
        router.ClearDecision();
        Assert.That(router.TrySubmitAction(source, second, current, 100d, out _), Is.False);
        var fresh = RouterCapture(router, source);
        // Same-context external authority invalidation still rejects stale view.
        processor.InvalidateDecisionForAuthorityTransition();
        Assert.That(router.TrySubmitAction(source, fresh, fresh.LegalActions.Commands.Single(),
            100d, out _), Is.False);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.BeginDraw));
        Assert.That(RouterSubmit(router, source, RouterCapture(router, source),
            GameCommandType.BeginDraw, 100d).Success, Is.True);
    }

    [TestCase(MatchInputScheme.SharedKeyboardMouse)]
    [TestCase(MatchInputScheme.TwoGamepads)]
    [TestCase(MatchInputScheme.MixedKeyboardMouseAndGamepad)]
    public void LocalRouter_OffTurnReactionTransfersAuthorityAndConcealsBeforeClaim(MatchInputScheme scheme)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas", MatchMode.LocalPlayerVsPlayer, scheme);
        var attacker = EnterReactionAuthorityAttackPhase(controller);
        var defender = GetFinisherDefender(controller);
        var intimidate = PrepareActualSpecialCard(controller, defender, SpecialType.Intimidate,
            SpecialTrigger.AttackDeclared | SpecialTrigger.BeforeAttackResolution);
        var sequence = PrepareDamageSequence(controller, attacker, 12);
        int attackId = sequence.Selections[0].CardInstanceId;
        var devices = RouterDevices(scheme);
        var attackDevice = RouterDeviceFor(controller, attacker.PlayerId, devices);
        var defendDevice = RouterDeviceFor(controller, defender.PlayerId, devices);
        var router = new LocalInputRouter(controller, devices.One, devices.Two);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var attack = RouterCapture(router, attackDevice);
        var declaration = attack.LegalActions.Commands.First(c => c.Type == GameCommandType.DeclareAttackSequence &&
            c.AttackSequence.Count == 1 && c.AttackSequence.Selections[0].CardInstanceId == attackId);
        Assert.That(router.TrySubmitAction(attackDevice, attack, declaration, 102d, out var submitted), Is.True);
        Assert.That(submitted.Outcome, Is.EqualTo(CommandProcessingOutcome.PendingReaction));

        // Before commitment, no attack resolution is started. Close this
        // reaction through the existing decision pipeline before disposal.
        Assert.That(router.TrySubmitAction(attackDevice, attack, declaration, 102d, out _), Is.False);
        if (attackDevice != defendDevice)
            Assert.That(router.TryCaptureDecision(attackDevice, out _), Is.False);
        var reaction = RouterCapture(router, defendDevice);
        Assert.That(reaction.PlayerId, Is.EqualTo(defender.PlayerId));
        Assert.That(reaction.TurnOwnerId, Is.EqualTo(attacker.PlayerId));
        Assert.That(reaction.PrivateCardsVisible, Is.False);
        Assert.That(reaction.OwnHand, Is.Empty);
        Assert.That(reaction.FindOwnCard(intimidate.InstanceId), Is.Null);
        Assert.That(reaction.FindOwnCard(attackId), Is.Null);

        double now = 103d;
        if (scheme == MatchInputScheme.SharedKeyboardMouse)
        {
            Assert.That(reaction.Reaction.State, Is.EqualTo(ReactionWindowState.AwaitingReadiness));
            Assert.That(reaction.Reaction.RemainingClaimSeconds, Is.Null);
            Assert.That(reaction.LegalActions.Commands.Single().Type, Is.EqualTo(GameCommandType.ConfirmReactionReadiness));
            Assert.That(RouterSubmit(router, defendDevice, reaction,
                GameCommandType.ConfirmReactionReadiness, now++).Success, Is.True);
            reaction = RouterCapture(router, defendDevice);
        }

        Assert.That(reaction.Reaction.State, Is.EqualTo(ReactionWindowState.Available));
        Assert.That(reaction.PrivateCardsVisible, Is.False);
        Assert.That(RouterSubmit(router, defendDevice, reaction, GameCommandType.ClaimReaction, now++).Success, Is.True);
        var claimed = RouterCapture(router, defendDevice);
        Assert.That(claimed.PrivateCardsVisible, Is.True);
        Assert.That(claimed.FindOwnCard(intimidate.InstanceId), Is.Not.Null);
        Assert.That(claimed.FindOwnCard(attackId), Is.Null);
        Assert.That(RouterSubmit(router, defendDevice, claimed, GameCommandType.DeclineReaction, now++).Success, Is.True);
        Assert.That(processor.RefreshDecision(now), Is.True);
        var restored = RouterCapture(router, attackDevice);
        Assert.That(restored.PlayerId, Is.EqualTo(attacker.PlayerId));
        Assert.That(restored.Reaction, Is.Null);
        Assert.That(restored.PrivateCardsVisible, Is.True);
        Assert.That(restored.Context, Is.Not.EqualTo(attack.Context));
        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void LocalRouter_RejectsInvalidConfigurationAndPvE()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var pve = StartEnumerationMatch(catalog);
        var keyboard = LocalInputDevice.KeyboardMouse;
        Assert.Throws<ArgumentException>(() => new LocalInputRouter(pve, keyboard, keyboard));
        using var local = StartLifecycleCustomMatch(catalog, "Abraxas",
            MatchMode.LocalPlayerVsPlayer, MatchInputScheme.TwoGamepads);
        Assert.Throws<ArgumentException>(() => new LocalInputRouter(local, keyboard, keyboard));
        Assert.Throws<ArgumentNullException>(() => new LocalInputRouter(null, keyboard, keyboard));
    }

    [Test]
    public void LocalRouter_ForeignMatchSnapshotCannotBeSubmitted()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var first = StartLifecycleCustomMatch(catalog, "Abraxas",
            MatchMode.LocalPlayerVsPlayer, MatchInputScheme.SharedKeyboardMouse);
        using var second = StartLifecycleCustomMatch(catalog, "Abraxas",
            MatchMode.LocalPlayerVsPlayer, MatchInputScheme.SharedKeyboardMouse);
        ClearSchedulingFixtureHandSpecials(first);
        ClearSchedulingFixtureHandSpecials(second);
        var source = LocalInputDevice.KeyboardMouse;
        var a = new LocalInputRouter(first, source, source);
        var b = new LocalInputRouter(second, source, source);
        Assert.That(first.ParticipantCommands.RefreshDecision(100d), Is.True);
        Assert.That(second.ParticipantCommands.RefreshDecision(100d), Is.True);
        var view = RouterCapture(a, source);
        var own = RouterCapture(b, source);
        Assert.That(a.MatchId, Is.Not.EqualTo(b.MatchId));
        Assert.That(b.TrySubmitAction(source, view, view.LegalActions.Commands.Single(), 100d, out _), Is.False);
        Assert.That(RouterSubmit(b, source, own, GameCommandType.BeginDraw, 100d).Success, Is.True);
        Assert.That(first.CurrentPhase, Is.EqualTo(MatchPhase.BeginDraw));
    }

    [TestCase(0)]
    [TestCase(2)]
    public void LocalRouter_CompactCleanupRequiresExactExplicitOrderedSelection(int excess)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas",
            MatchMode.LocalPlayerVsPlayer, MatchInputScheme.SharedKeyboardMouse);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        ClearSchedulingFixtureHandSpecials(controller);
        var source = LocalInputDevice.KeyboardMouse;
        var router = new LocalInputRouter(controller, source, source);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        Assert.That(RouterSubmit(router, source, RouterCapture(router, source),
            GameCommandType.CompleteAttackPhase, 102d).Success, Is.True);
        ClearEnumerationHand(controller, owner);
        int count = owner.HandLimit + excess;
        var cards = owner.GetCardsInZone(CardZone.DrawPile).Where(c => c.CardType != CardType.Special).Take(count).ToArray();
        Assert.That(cards.Length, Is.EqualTo(count));
        foreach (var card in cards)
            Assert.That(controller.ZoneManager.TryTransferCard(card.InstanceId, CardZone.DrawPile, CardZone.Hand), Is.True);
        Assert.That(processor.RefreshDecision(103d), Is.True);
        var exchange = RouterCapture(router, source);
        var skip = exchange.LegalActions.Commands.Single(c => c.Type == GameCommandType.ResolveCleanupExchange &&
            c.CardInstanceId == null);
        Assert.That(router.TrySubmitAction(source, exchange, skip, 103d, out var skipped), Is.True);
        Assert.That(skipped.Success, Is.True);
        Assert.That(processor.RefreshDecision(104d), Is.True);
        var cleanup = RouterCapture(router, source);
        Assert.That(cleanup.LegalActions.RequiredCleanupDiscardCount, Is.EqualTo(excess));
        var invalid = owner.GetCardsInZone(CardZone.Hand).Take(excess + 1).Select(c => c.InstanceId).ToArray();
        Assert.That(router.TrySubmitMandatoryCleanup(source, cleanup, invalid, 104d, out _), Is.False);
        Assert.That(owner.HandCount, Is.EqualTo(count));
        var exact = cleanup.LegalActions.EligibleMandatoryCleanupCardIds.Take(excess).Reverse().ToArray();
        Assert.That(router.TrySubmitMandatoryCleanup(source, cleanup, exact, 104d, out var result), Is.True);
        Assert.That(result.Success, Is.True);
        Assert.That(owner.HandCount, Is.EqualTo(owner.HandLimit));
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.End));
    }

    [Test]
    public void LocalRouter_ExpiredClaimCannotBeReplayedAfterHostRefresh()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas",
            MatchMode.LocalPlayerVsPlayer, MatchInputScheme.SharedKeyboardMouse);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        var flow = PrepareActualSpecialCard(controller, owner, SpecialType.Flow);
        var source = LocalInputDevice.KeyboardMouse;
        var router = new LocalInputRouter(controller, source, source);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var readiness = RouterCapture(router, source);
        Assert.That(RouterSubmit(router, source, readiness,
            GameCommandType.ConfirmReactionReadiness, 103d).Success, Is.True);
        var available = RouterCapture(router, source);
        var claim = available.LegalActions.Commands.Single(c => c.Type == GameCommandType.ClaimReaction);
        var deadline = 103d + controller.Settings.ReactionClaimDurationSeconds;
        Assert.That(processor.RefreshDecision(deadline), Is.True);
        Assert.That(router.TrySubmitAction(source, available, claim, deadline, out var result), Is.False);
        Assert.That(result, Is.Null);
        var resumed = RouterCapture(router, source);
        Assert.That(resumed.Reaction, Is.Null);
        Assert.That(resumed.PlayerId, Is.EqualTo(owner.PlayerId));
        Assert.That(controller.ZoneManager.GetZone(flow.InstanceId), Is.EqualTo(CardZone.Hand));
        Assert.That(controller.IsResolving, Is.False);
    }
}

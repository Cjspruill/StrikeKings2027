using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    [TestCase(AIDifficulty.Easy)]
    [TestCase(AIDifficulty.Medium)]
    [TestCase(AIDifficulty.Hard)]
    public void MatchDecisionHost_DefaultAIUsesApprovedProfileAndSubmitsOneCommand(AIDifficulty difficulty)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog, difficulty: difficulty);
        ClearSchedulingFixtureHandSpecials(controller);
        var ai = controller.ActivePlayer;
        var human = controller.Match.GetOpponent(ai.PlayerId);
        var router = new LocalInputRouter(controller, human.PlayerId, LocalInputDevice.KeyboardMouse);
        var host = new MatchDecisionHost(controller, router);
        int before = ai.HandCount;
        int deckBefore = ai.DeckCount;
        // R01 / FC04: Bones draws three, all other fighters draw two.
        // The seeded opener may be either fighter; difficulty does not
        // change the authorized turn draw.
        int expectedDraw = ai.Fighter.FighterType == FighterType.Bones ? 3 : 2;
        var result = host.Tick(100d);
        Assert.That(host.MatchId, Is.EqualTo(controller.ParticipantCommands.MatchId));
        Assert.That(host.HumanPlayerId, Is.EqualTo(human.PlayerId));
        Assert.That(host.IsDevelopmentBatch, Is.False);
        Assert.That(result.Outcome, Is.EqualTo(MatchDecisionHostOutcome.AICommandSubmitted));
        Assert.That(result.DecisionOwnerId, Is.EqualTo(ai.PlayerId));
        Assert.That(result.CommandResult.CommandType, Is.EqualTo(GameCommandType.BeginDraw));
        Assert.That(result.CommandResult.Success, Is.True);
        Assert.That(ai.HandCount, Is.EqualTo(before + expectedDraw));
        Assert.That(ai.DeckCount, Is.EqualTo(deckBefore - expectedDraw));
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.EnergyPlacement));
        Assert.That(router.TryCaptureDecision(LocalInputDevice.KeyboardMouse, out _), Is.False);
    }

    [TestCase(MatchInputScheme.SharedKeyboardMouse)]
    [TestCase(MatchInputScheme.TwoGamepads)]
    [TestCase(MatchInputScheme.MixedKeyboardMouseAndGamepad)]
    public void MatchDecisionHost_LocalPvPWaitsWithoutAutoSelecting(MatchInputScheme scheme)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas", MatchMode.LocalPlayerVsPlayer, scheme);
        ClearSchedulingFixtureHandSpecials(controller);
        var owner = controller.ActivePlayer;
        var devices = RouterDevices(scheme);
        var source = RouterDeviceFor(controller, owner.PlayerId, devices);
        var router = new LocalInputRouter(controller, devices.One, devices.Two);
        var host = new MatchDecisionHost(controller, router);
        Assert.That(host.HumanPlayerId, Is.Null);
        int hand = owner.HandCount;
        var first = host.Tick(100d);
        Assert.That(first.Outcome, Is.EqualTo(MatchDecisionHostOutcome.AwaitingHuman));
        Assert.That(first.DecisionOwnerId, Is.EqualTo(owner.PlayerId));
        Assert.That(first.CommandResult, Is.Null);
        var snapshot = RouterCapture(router, source);
        Assert.That(host.Tick(101d).Outcome, Is.EqualTo(MatchDecisionHostOutcome.AwaitingHuman));
        Assert.That(owner.HandCount, Is.EqualTo(hand));
        // Idle host tick preserves the displayed snapshot and authority.
        Assert.That(RouterSubmit(router, source, snapshot, GameCommandType.BeginDraw, 101d).Success, Is.True);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.EnergyPlacement));
    }

    [Test]
    public void MatchDecisionHost_DisconnectedHumanRemainsDecisionOwner()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        ClearSchedulingFixtureHandSpecials(controller);
        var human = controller.ActivePlayer;
        var source = LocalInputDevice.KeyboardMouse;
        var router = new LocalInputRouter(controller, human.PlayerId, source);
        var host = new MatchDecisionHost(controller, router);
        Assert.That(router.TrySetDeviceConnected(source, false), Is.True);
        var waiting = host.Tick(100d);
        Assert.That(waiting.Outcome, Is.EqualTo(MatchDecisionHostOutcome.AwaitingHuman));
        Assert.That(waiting.DecisionOwnerId, Is.EqualTo(human.PlayerId));
        Assert.That(router.TryCaptureDecision(source, out _), Is.False);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.BeginDraw));
        Assert.That(router.TrySetDeviceConnected(source, true), Is.True);
        var view = RouterCapture(router, source);
        Assert.That(RouterSubmit(router, source, view, GameCommandType.BeginDraw, 101d).Success, Is.True);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void MatchDecisionHost_AutomaticAttackStepsNeverAlsoSubmitAI(bool aiAttacks)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var attacker = EnterReactionAuthorityAttackPhase(controller);
        var defender = GetFinisherDefender(controller);
        int humanId = aiAttacks ? defender.PlayerId : attacker.PlayerId;
        var router = new LocalInputRouter(controller, humanId, LocalInputDevice.KeyboardMouse);
        var host = new MatchDecisionHost(controller, router);
        var session = CommitAutomaticTestAttack(controller, PrepareDamageSequence(controller, attacker, 12));
        int durability = defender.Durability.CurrentDurability;
        var begin = host.Tick(103d);
        Assert.That(begin.Outcome, Is.EqualTo(MatchDecisionHostOutcome.AutomaticStep));
        Assert.That(begin.Automatic.Operation, Is.EqualTo(AutomaticResolutionOperation.BeginAttackAttempt));
        Assert.That(begin.CommandResult, Is.Null);
        Assert.That(session.State, Is.EqualTo(AttackChainResolutionState.AwaitingContact));
        Assert.That(defender.Durability.CurrentDurability, Is.EqualTo(durability));

        var contact = host.Tick(104d);
        Assert.That(contact.Outcome, Is.EqualTo(MatchDecisionHostOutcome.AutomaticStep));
        Assert.That(contact.Automatic.Operation, Is.EqualTo(AutomaticResolutionOperation.ResolveAttackContact));
        Assert.That(contact.CommandResult, Is.Null);
        Assert.That(defender.Durability.CurrentDurability, Is.EqualTo(durability - 12));

        var finalized = host.Tick(105d);
        Assert.That(finalized.Outcome, Is.EqualTo(MatchDecisionHostOutcome.AutomaticStep));
        Assert.That(finalized.Automatic.Operation, Is.EqualTo(AutomaticResolutionOperation.FinalizeAttackAttempt));
        Assert.That(finalized.CommandResult, Is.Null);
        Assert.That(controller.IsResolving, Is.False);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Cleanup));
    }

    [Test]
    public void MatchDecisionHost_HumanOffTurnReactionWaitsAcrossReconnect()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var attacker = EnterReactionAuthorityAttackPhase(controller);
        var human = GetFinisherDefender(controller);
        PrepareActualSpecialCard(controller, human, SpecialType.Intimidate,
            SpecialTrigger.AttackDeclared | SpecialTrigger.BeforeAttackResolution);
        var sequence = PrepareDamageSequence(controller, attacker, 12);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        int attackId = sequence.Selections[0].CardInstanceId;
        Assert.That(processor.TryGetDecisionSnapshot(attacker.PlayerId, out var aiView), Is.True);
        var declaration = aiView.LegalActions.Commands.First(c => c.Type == GameCommandType.DeclareAttackSequence &&
            c.AttackSequence.Count == 1 && c.AttackSequence.Selections[0].CardInstanceId == attackId);
        Assert.That(processor.Submit(attacker.PlayerId, declaration, 102d).Outcome, Is.EqualTo(CommandProcessingOutcome.PendingReaction));
        var source = LocalInputDevice.KeyboardMouse;
        var router = new LocalInputRouter(controller, human.PlayerId, source);
        var host = new MatchDecisionHost(controller, router);
        var waiting = host.Tick(103d);
        Assert.That(waiting.Outcome, Is.EqualTo(MatchDecisionHostOutcome.AwaitingHuman));
        Assert.That(waiting.DecisionOwnerId, Is.EqualTo(human.PlayerId));
        var offered = RouterCapture(router, source);
        Assert.That(offered.PrivateCardsVisible, Is.False);
        Assert.That(offered.Reaction.State, Is.EqualTo(ReactionWindowState.Available));
        Assert.That(router.TrySetDeviceConnected(source, false), Is.True);
        // Verify the off-turn owner survives the explicit reconnect.
        // Expiry during disconnection is covered separately.
        Assert.That(router.TrySetDeviceConnected(source, true), Is.True);
        var fresh = RouterCapture(router, source);
        Assert.That(RouterSubmit(router, source, fresh, GameCommandType.DeclineReaction, 104d).Success, Is.True);
        Assert.That(processor.RefreshDecision(104d), Is.True);
        Assert.That(processor.DecisionOwnerId, Is.EqualTo(attacker.PlayerId));
        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void MatchDecisionHost_AIHandlesItsOffTurnReactionNotHumanTurn()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var human = EnterReactionAuthorityAttackPhase(controller);
        var ai = GetFinisherDefender(controller);
        PrepareActualSpecialCard(controller, ai, SpecialType.Intimidate,
            SpecialTrigger.AttackDeclared | SpecialTrigger.BeforeAttackResolution);
        var sequence = PrepareDamageSequence(controller, human, 12);
        var source = LocalInputDevice.KeyboardMouse;
        var router = new LocalInputRouter(controller, human.PlayerId, source);
        var host = new MatchDecisionHost(controller, router);
        Assert.That(host.Tick(102d).Outcome, Is.EqualTo(MatchDecisionHostOutcome.AwaitingHuman));
        var view = RouterCapture(router, source);
        int attackId = sequence.Selections[0].CardInstanceId;
        var declaration = view.LegalActions.Commands.First(c => c.Type == GameCommandType.DeclareAttackSequence &&
            c.AttackSequence.Count == 1 && c.AttackSequence.Selections[0].CardInstanceId == attackId);
        Assert.That(router.TrySubmitAction(source, view, declaration, 102d, out var declared), Is.True);
        Assert.That(declared.Outcome, Is.EqualTo(CommandProcessingOutcome.PendingReaction));
        var step = host.Tick(103d);
        Assert.That(step.Outcome, Is.EqualTo(MatchDecisionHostOutcome.AICommandSubmitted));
        Assert.That(step.DecisionOwnerId, Is.EqualTo(ai.PlayerId));
        Assert.That(step.CommandResult.Success, Is.True);
        Assert.That(step.CommandResult.CommandType == GameCommandType.ClaimReaction ||
            step.CommandResult.CommandType == GameCommandType.DeclineReaction, Is.True);

        var processor = controller.ParticipantCommands;
        if (step.CommandResult.CommandType == GameCommandType.ClaimReaction)
        {
            // Explicitly close claimed test window so fixture has no pending
            // engine operation. This is still P07 and the same AI identity.
            Assert.That(processor.TryGetDecisionSnapshot(ai.PlayerId, out var claimed), Is.True);
            var decline = claimed.LegalActions.Commands.Single(c => c.Type == GameCommandType.DeclineReaction);
            Assert.That(processor.Submit(ai.PlayerId, decline, 104d).Success, Is.True);
        }
        var resumed = host.Tick(105d);
        Assert.That(resumed.Outcome, Is.EqualTo(MatchDecisionHostOutcome.AwaitingHuman));
        Assert.That(resumed.DecisionOwnerId, Is.EqualTo(human.PlayerId));
        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void MatchDecisionHost_DisconnectedHumanClaimClockStillExpires()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var human = EnterReactionAuthorityAttackPhase(controller);
        var flow = PrepareActualSpecialCard(controller, human, SpecialType.Flow);
        var source = LocalInputDevice.KeyboardMouse;
        var router = new LocalInputRouter(controller, human.PlayerId, source);
        var host = new MatchDecisionHost(controller, router);
        Assert.That(host.Tick(102d).Outcome, Is.EqualTo(MatchDecisionHostOutcome.AwaitingHuman));
        var old = RouterCapture(router, source);
        Assert.That(old.Reaction.State, Is.EqualTo(ReactionWindowState.Available));
        Assert.That(router.TrySetDeviceConnected(source, false), Is.True);
        double deadline = 102d + controller.Settings.ReactionClaimDurationSeconds;
        var expired = host.Tick(deadline);
        Assert.That(expired.Outcome, Is.EqualTo(MatchDecisionHostOutcome.AwaitingHuman));
        Assert.That(expired.DecisionOwnerId, Is.EqualTo(human.PlayerId));
        Assert.That(router.TrySetDeviceConnected(source, true), Is.True);
        Assert.That(RouterCapture(router, source).Reaction, Is.Null);
        Assert.That(controller.ZoneManager.GetZone(flow.InstanceId), Is.EqualTo(CardZone.Hand));
    }

    [TestCase(double.NaN)]
    [TestCase(-1d)]
    public void MatchDecisionHost_RejectedClockDoesNotSubmit(double time)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var ai = controller.ActivePlayer;
        var human = controller.Match.GetOpponent(ai.PlayerId);
        var host = new MatchDecisionHost(controller,
            new LocalInputRouter(controller, human.PlayerId, LocalInputDevice.KeyboardMouse));
        var result = host.Tick(time);
        Assert.That(result.Outcome, Is.EqualTo(MatchDecisionHostOutcome.AutomaticStep));
        Assert.That(result.Automatic.Outcome, Is.EqualTo(AutomaticResolutionOutcome.ClockRejected));
        Assert.That(result.CommandResult, Is.Null);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.BeginDraw));
    }

    [Test]
    public void MatchDecisionHost_DevelopmentBatchUsesTwoAIWithoutHumanInput()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog, difficulty: AIDifficulty.Medium);
        ClearSchedulingFixtureHandSpecials(controller);
        var host = MatchDecisionHost.CreateDevelopmentBatch(controller);
        Assert.That(host.IsDevelopmentBatch, Is.True);
        Assert.That(host.HumanPlayerId, Is.Null);
        var first = host.Tick(100d);
        Assert.That(first.Outcome, Is.EqualTo(MatchDecisionHostOutcome.AICommandSubmitted));
        Assert.That(first.CommandResult.CommandType, Is.EqualTo(GameCommandType.BeginDraw));
        Assert.That(first.CommandResult.Success, Is.True);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.EnergyPlacement));
        // Keep this composition test isolated from tactical outcomes:
        // remove the opening participant's drawn hand through the existing
        // fixture, so they cannot commit an attack or play a Special.
        controller.ParticipantCommands.InvalidateDecisionForAuthorityTransition();
        ClearEnumerationHand(controller, controller.ActivePlayer);
        int openingId = first.DecisionOwnerId.Value;
        bool reachedOpponent = false;
        for (int i = 0; i < 32; i++)
        {
            var tick = host.Tick(101d + i);
            Assert.That(tick.Outcome, Is.Not.EqualTo(MatchDecisionHostOutcome.AwaitingHuman));
            Assert.That(tick.Outcome, Is.Not.EqualTo(MatchDecisionHostOutcome.AICommandUnavailable));
            if (tick.Outcome == MatchDecisionHostOutcome.AICommandSubmitted &&
                tick.DecisionOwnerId.HasValue && tick.DecisionOwnerId.Value != openingId)
            {
                reachedOpponent = true;
                Assert.That(tick.CommandResult.Success, Is.True);
                Assert.That(tick.CommandResult.CommandType, Is.EqualTo(GameCommandType.BeginDraw));
                break;
            }
        }
        Assert.That(reachedOpponent, Is.True, "Both development AI seats must receive normal decisions.");
        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void MatchDecisionHost_RejectsForeignRouterAndInvalidDevelopmentMode()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var first = StartEnumerationMatch(catalog);
        using var second = StartEnumerationMatch(catalog);
        var other = new LocalInputRouter(second, second.PlayerOne.PlayerId, LocalInputDevice.KeyboardMouse);
        Assert.Throws<ArgumentException>(() => new MatchDecisionHost(first, other));
        Assert.Throws<ArgumentNullException>(() => new MatchDecisionHost(first, null));
        using var local = StartLifecycleCustomMatch(catalog, "Abraxas",
            MatchMode.LocalPlayerVsPlayer, MatchInputScheme.SharedKeyboardMouse);
        Assert.Throws<ArgumentException>(() => MatchDecisionHost.CreateDevelopmentBatch(local));
    }

    [Test]
    public void MatchDecisionHost_AbortedMatchDoesNotDispatch()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var host = MatchDecisionHost.CreateDevelopmentBatch(controller);
        Assert.That(controller.AbortMatch().Success, Is.True);
        var result = host.Tick(100d);
        Assert.That(result.Outcome, Is.EqualTo(MatchDecisionHostOutcome.AutomaticStep));
        Assert.That(result.Automatic.Outcome, Is.EqualTo(AutomaticResolutionOutcome.MatchUnavailable));
        Assert.That(result.CommandResult, Is.Null);
    }

    [TestCase(AIDifficulty.Easy, 1)]
    [TestCase(AIDifficulty.Medium, 2)]
    [TestCase(AIDifficulty.Hard, 3)]
    public void MatchDecisionHost_ProfileLimitsAISequenceAndCompletesAutomaticResolution(
        AIDifficulty difficulty, int cap)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog, difficulty: difficulty);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        ClearEnumerationHand(controller, owner);
        var sequence = PrepareSequence(controller, owner, 0,
            AttackTier.Tier1, AttackTier.Tier2, AttackTier.Tier3);
        ConfigureRankingAttack(controller, sequence.Selections[0].CardInstanceId, AttackTier.Tier1, 0, 6);
        ConfigureRankingAttack(controller, sequence.Selections[1].CardInstanceId, AttackTier.Tier2, 0, 6);
        ConfigureRankingAttack(controller, sequence.Selections[2].CardInstanceId, AttackTier.Tier3, 0, 6);
        var human = controller.Match.GetOpponent(owner.PlayerId);
        var router = new LocalInputRouter(controller, human.PlayerId, LocalInputDevice.KeyboardMouse);
        var host = new MatchDecisionHost(controller, router);
        var declaration = host.Tick(102d);
        Assert.That(declaration.Outcome, Is.EqualTo(MatchDecisionHostOutcome.AICommandSubmitted));
        Assert.That(declaration.CommandResult.CommandType, Is.EqualTo(GameCommandType.DeclareAttackSequence));
        Assert.That(declaration.CommandResult.Success, Is.True);
        var session = controller.Attacks.ActiveSession;
        Assert.That(session, Is.Not.Null);

        // Finish each committed attempt via the same driver, not direct
        // engine calls. The profile test must not leave a live resolution.
        for (int i = 0; i < 12 && controller.IsResolving; i++)
        {
            var tick = host.Tick(103d + i);
            Assert.That(tick.Outcome, Is.EqualTo(MatchDecisionHostOutcome.AutomaticStep));
            Assert.That(tick.CommandResult, Is.Null);
        }
        Assert.That(controller.IsResolving, Is.False);
        Assert.That(session.SequenceResult.FinalizedAttackCount, Is.EqualTo(cap));
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Cleanup));
    }
}

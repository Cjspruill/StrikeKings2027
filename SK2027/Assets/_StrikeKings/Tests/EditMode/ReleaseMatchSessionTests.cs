using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;
using UnityEditor;

public sealed class ReleaseMatchSessionTests
{
    private const string ContentPath = "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset";
    private const string First = "fighter_abraxas";
    private const string Second = "fighter_bones";

    private static ReleaseMatchContent Content()
    {
        var content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(ContentPath);
        Assert.That(content, Is.Not.Null);
        return content;
    }

    private static LocalInputDevice HumanDevice(MatchInputScheme scheme)
        => scheme == MatchInputScheme.KeyboardMouse ? LocalInputDevice.KeyboardMouse : LocalInputDevice.Gamepad(27);

    // Choose a natural seeded opening with no Special in the acting hand.
    // This isolates the first command without moving, deleting or changing real cards.
    private static ReleaseMatchSession QuietOpening(Func<int, ReleaseMatchSession> create, int? openingSeat)
    {
        for (int seed = 0; seed < 128; seed++)
        {
            var session = create(seed);
            var controller = session.Controller;
            int seat = ReferenceEquals(controller.ActivePlayer, controller.PlayerOne) ? 0 : 1;
            if ((!openingSeat.HasValue || openingSeat.Value == seat) &&
                !controller.ActivePlayer.GetCardsInZone(CardZone.Hand).Any(card => card.CardType == CardType.Special))
                return session;
            session.Dispose();
        }
        throw new InvalidOperationException("No quiet seeded opening within 128 attempts.");
    }

    private static void AssertHumanDraw(ReleaseMatchSession session, LocalInputDevice device)
    {
        var owner = session.Controller.ActivePlayer;
        var expected = owner.Fighter.FighterType == FighterType.Bones ? 3 : 2;
        var handCount = owner.HandCount;
        var deckCount = owner.DeckCount;
        Assert.That(session.Router.TryCaptureDecision(device, out var view), Is.True);
        Assert.That(view.PlayerId, Is.EqualTo(owner.PlayerId));
        Assert.That(view.PrivateCardsVisible, Is.True);
        Assert.That(view.OwnHand.Select(card => card.InstanceId),
            Is.EquivalentTo(owner.GetCardsInZone(CardZone.Hand).Select(card => card.InstanceId)));
        var command = view.LegalActions.Commands.Single(c => c.Type == GameCommandType.BeginDraw);
        Assert.That(session.Router.TrySubmitAction(device, view, command, 100d, out var result), Is.True);
        Assert.That(result.Success, Is.True);
        Assert.That(owner.HandCount, Is.EqualTo(handCount + expected));
        Assert.That(owner.DeckCount, Is.EqualTo(deckCount - expected));
        Assert.That(session.Controller.CurrentPhase, Is.EqualTo(MatchPhase.EnergyPlacement));
        Assert.That(session.Router.TrySubmitAction(device, view, command, 100d, out _), Is.False);
    }

    [TestCase(MatchInputScheme.KeyboardMouse, AIDifficulty.Easy, 0)]
    [TestCase(MatchInputScheme.KeyboardMouse, AIDifficulty.Easy, 1)]
    [TestCase(MatchInputScheme.KeyboardMouse, AIDifficulty.Medium, 0)]
    [TestCase(MatchInputScheme.KeyboardMouse, AIDifficulty.Medium, 1)]
    [TestCase(MatchInputScheme.KeyboardMouse, AIDifficulty.Hard, 0)]
    [TestCase(MatchInputScheme.KeyboardMouse, AIDifficulty.Hard, 1)]
    [TestCase(MatchInputScheme.Gamepad, AIDifficulty.Easy, 0)]
    [TestCase(MatchInputScheme.Gamepad, AIDifficulty.Easy, 1)]
    [TestCase(MatchInputScheme.Gamepad, AIDifficulty.Medium, 0)]
    [TestCase(MatchInputScheme.Gamepad, AIDifficulty.Medium, 1)]
    [TestCase(MatchInputScheme.Gamepad, AIDifficulty.Hard, 0)]
    [TestCase(MatchInputScheme.Gamepad, AIDifficulty.Hard, 1)]
    public void PvE_ActualReleaseAIExecutesOneOpeningCommand(
        MatchInputScheme scheme, AIDifficulty difficulty, int humanSeat)
    {
        var content = Content();
        var device = HumanDevice(scheme);
        using var session = QuietOpening(seed => ReleaseMatchSession.StartPlayerVsAI(
            content, scheme, difficulty, seed, First, Second, humanSeat, device), 1 - humanSeat);
        var controller = session.Controller;
        var ai = controller.ActivePlayer;
        int humanId = humanSeat == 0 ? controller.PlayerOne.PlayerId : controller.PlayerTwo.PlayerId;
        Assert.That(session.Host.IsDevelopmentBatch, Is.False);
        Assert.That(session.Host.MatchId, Is.EqualTo(controller.MatchId));
        Assert.That(session.Router.MatchId, Is.EqualTo(controller.MatchId));
        Assert.That(session.Host.HumanPlayerId, Is.EqualTo(humanId));
        Assert.That(session.Router.HumanPlayerId, Is.EqualTo(humanId));
        Assert.That(session.Router.IsDeviceConnected(device), Is.True);
        var before = ai.HandCount;
        int expected = ai.Fighter.FighterType == FighterType.Bones ? 3 : 2;
        var step = session.Tick(100d);
        Assert.That(step.Outcome, Is.EqualTo(MatchDecisionHostOutcome.AICommandSubmitted));
        Assert.That(step.DecisionOwnerId, Is.EqualTo(ai.PlayerId));
        Assert.That(step.CommandResult.CommandType, Is.EqualTo(GameCommandType.BeginDraw));
        Assert.That(step.CommandResult.Success, Is.True);
        Assert.That(ai.HandCount, Is.EqualTo(before + expected));
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.EnergyPlacement));
        Assert.That(session.Router.TryCaptureDecision(device, out _), Is.False);
    }

    [TestCase(MatchInputScheme.KeyboardMouse, 0)]
    [TestCase(MatchInputScheme.Gamepad, 1)]
    public void PvE_HumanOpeningWaitsForAuthorizedInput(MatchInputScheme scheme, int humanSeat)
    {
        var content = Content();
        var device = HumanDevice(scheme);
        using var session = QuietOpening(seed => ReleaseMatchSession.StartPlayerVsAI(
            content, scheme, AIDifficulty.Medium, seed, First, Second, humanSeat, device), humanSeat);
        var owner = session.Controller.ActivePlayer;
        int before = owner.HandCount;
        var waiting = session.Tick(100d);
        Assert.That(waiting.Outcome, Is.EqualTo(MatchDecisionHostOutcome.AwaitingHuman));
        Assert.That(waiting.DecisionOwnerId, Is.EqualTo(owner.PlayerId));
        Assert.That(waiting.CommandResult, Is.Null);
        Assert.That(owner.HandCount, Is.EqualTo(before));
        Assert.That(session.Router.TryCaptureDecision(LocalInputDevice.Gamepad(99), out _), Is.False);
        AssertHumanDraw(session, device);
    }

    [TestCase(MatchInputScheme.SharedKeyboardMouse, false)]
    [TestCase(MatchInputScheme.TwoGamepads, false)]
    [TestCase(MatchInputScheme.MixedKeyboardMouseAndGamepad, false)]
    [TestCase(MatchInputScheme.MixedKeyboardMouseAndGamepad, true)]
    public void Local_ActualReleaseWaitsForCorrectHumanSource(MatchInputScheme scheme, bool reverse)
    {
        var content = Content();
        var first = scheme == MatchInputScheme.TwoGamepads || reverse
            ? LocalInputDevice.Gamepad(12) : LocalInputDevice.KeyboardMouse;
        var second = scheme == MatchInputScheme.SharedKeyboardMouse || reverse
            ? LocalInputDevice.KeyboardMouse : LocalInputDevice.Gamepad(34);
        using var session = QuietOpening(seed => ReleaseMatchSession.StartLocal(
            content, scheme, seed, First, Second, first, second), null);
        var controller = session.Controller;
        bool oneActive = ReferenceEquals(controller.ActivePlayer, controller.PlayerOne);
        var source = oneActive ? first : second;
        var otherSource = oneActive ? second : first;
        Assert.That(session.Host.IsDevelopmentBatch, Is.False);
        Assert.That(session.Host.HumanPlayerId, Is.Null);
        Assert.That(session.Router.PlayerOneDevice, Is.EqualTo(first));
        Assert.That(session.Router.PlayerTwoDevice, Is.EqualTo(second));
        var waiting = session.Tick(100d);
        Assert.That(waiting.Outcome, Is.EqualTo(MatchDecisionHostOutcome.AwaitingHuman));
        Assert.That(waiting.CommandResult, Is.Null);
        Assert.That(waiting.DecisionOwnerId, Is.EqualTo(controller.ActivePlayer.PlayerId));
        if (source != otherSource)
            Assert.That(session.Router.TryCaptureDecision(otherSource, out _), Is.False);
        AssertHumanDraw(session, source);
    }

    [TestCase(-1)]
    [TestCase(2)]
    public void StartPvE_RejectsInvalidHumanSeat(int seat)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ReleaseMatchSession.StartPlayerVsAI(
            Content(), MatchInputScheme.KeyboardMouse, AIDifficulty.Easy, 123, First, Second,
            seat, LocalInputDevice.KeyboardMouse));
    }

    [Test]
    public void Start_RejectsIncompatibleLogicalPairings()
    {
        var content = Content();
        Assert.Throws<ArgumentException>(() => ReleaseMatchSession.StartPlayerVsAI(
            content, MatchInputScheme.Gamepad, AIDifficulty.Easy, 123, First, Second,
            0, LocalInputDevice.KeyboardMouse));
        Assert.Throws<ArgumentException>(() => ReleaseMatchSession.StartLocal(
            content, MatchInputScheme.TwoGamepads, 123, First, Second,
            LocalInputDevice.Gamepad(12), LocalInputDevice.Gamepad(12)));
        Assert.Throws<ArgumentException>(() => ReleaseMatchSession.StartLocal(
            content, MatchInputScheme.SharedKeyboardMouse, 123, First, Second,
            LocalInputDevice.KeyboardMouse, LocalInputDevice.Gamepad(12)));
    }

    [Test]
    public void Sessions_IsolateLifecycleAndRejectTickAfterDisposal()
    {
        var content = Content();
        var device = LocalInputDevice.KeyboardMouse;
        using var first = ReleaseMatchSession.StartPlayerVsAI(content, MatchInputScheme.KeyboardMouse,
            AIDifficulty.Easy, 123, First, Second, 0, device);
        using var second = ReleaseMatchSession.StartPlayerVsAI(content, MatchInputScheme.KeyboardMouse,
            AIDifficulty.Easy, 123, First, Second, 0, device);
        Assert.That(first.Controller.MatchId, Is.Not.EqualTo(second.Controller.MatchId));
        Assert.That(first.Router, Is.Not.SameAs(second.Router));
        Assert.That(first.Host, Is.Not.SameAs(second.Host));
        int before = second.Controller.GameplayEventCount;
        first.Dispose();
        Assert.That(first.IsDisposed, Is.True);
        Assert.DoesNotThrow(() => first.Dispose());
        Assert.Throws<ObjectDisposedException>(() => first.Tick(100d));
        Assert.That(second.IsDisposed, Is.False);
        Assert.That(second.Controller.Status, Is.EqualTo(MatchStatus.Active));
        Assert.That(second.Controller.GameplayEventCount, Is.EqualTo(before));
    }

    [Test]
    public void Start_PropagatesApprovedSettingsAndRejectsInvalidFighter()
    {
        var content = Content();
        using var session = ReleaseMatchSession.StartLocal(content, MatchInputScheme.SharedKeyboardMouse,
            123, First, Second, LocalInputDevice.KeyboardMouse, LocalInputDevice.KeyboardMouse, 4.5f);
        Assert.That(session.Controller.Settings.ReactionClaimDurationSeconds, Is.EqualTo(4.5f));
        Assert.That(session.Controller.Settings.CardDatabase, Is.SameAs(content.CardDatabase));
        Assert.That(session.Controller.Settings.EffectDefinitionCatalog, Is.SameAs(content.EffectCatalog));
        Assert.Throws<ArgumentException>(() => ReleaseMatchSession.StartLocal(content,
            MatchInputScheme.SharedKeyboardMouse, 123, "unknown", Second,
            LocalInputDevice.KeyboardMouse, LocalInputDevice.KeyboardMouse));
    }
}

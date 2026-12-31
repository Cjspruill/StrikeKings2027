using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;
using UnityEditor;

public sealed class ReleaseSessionAcceptanceTests
{
    private const string Path = "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset";

    private static ReleaseMatchContent Content()
    {
        var content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(Path);
        Assert.That(content, Is.Not.Null);
        return content;
    }

    private static AnalyticsSettings Enabled()
        => new AnalyticsSettings(collectionEnabled: true, localPersistenceEnabled: true);

    private static ReleaseMatchSession Start(ReleaseMatchContent content, MatchInputScheme scheme,
        LocalInputDevice first, LocalInputDevice second, Action<MatchController> hook = null)
        => ReleaseMatchSession.StartLocal(content, scheme, 123, "fighter_abraxas",
            "fighter_bones", first, second, beforeInitialize: hook);

    private static int[] ZoneIds(PlayerState player, CardZone zone)
        => player.GetCardsInZone(zone).Select(card => card.InstanceId).ToArray();

    private static CardZone[] Zones()
        => Enum.GetValues(typeof(CardZone)).Cast<CardZone>().Where(z => z != CardZone.None).ToArray();

    private static void AssertConservation(MatchController controller)
    {
        Assert.That(controller.ZoneManager.RegisteredCardCount, Is.EqualTo(250));
        var all = new List<int>();
        foreach (var player in new[] { controller.PlayerOne, controller.PlayerTwo })
        {
            var ids = Zones().SelectMany(zone => ZoneIds(player, zone)).ToArray();
            Assert.That(ids.Length, Is.EqualTo(125));
            Assert.That(ids.Distinct().Count(), Is.EqualTo(125));
            all.AddRange(ids);
        }
        Assert.That(all.Distinct().Count(), Is.EqualTo(250));
    }

    // A deliberately passive legal strategy. Exercise real participant commands,
    // not synthetic phase changes or fabricated game state.
    private static GameCommand SelectCommand(PlayerDecisionSnapshot view)
    {
        var commands = view.LegalActions.Commands;
        if (view.Reaction != null)
            return commands.FirstOrDefault(c => c.Type == GameCommandType.ConfirmReactionReadiness)
                ?? commands.FirstOrDefault(c => c.Type == GameCommandType.DeclineReaction);

        return commands.FirstOrDefault(c => c.Type == GameCommandType.BeginDraw)
            ?? commands.FirstOrDefault(c => c.Type == GameCommandType.PlaceEnergy)
            ?? commands.FirstOrDefault(c => c.Type == GameCommandType.CompleteEnergyPhase)
            ?? commands.FirstOrDefault(c => c.Type == GameCommandType.CompleteAttackPhase)
            ?? commands.FirstOrDefault(c => c.Type == GameCommandType.ResolveCleanupExchange
                && !c.CardInstanceId.HasValue)
            ?? commands.FirstOrDefault(c => c.Type == GameCommandType.CompleteEndPhase);
    }

    private static void AssertAccepted(CommandProcessingResult result)
    {
        Assert.That(result, Is.Not.Null);
        Assert.That(result.WasDispatched, Is.True);
        Assert.That(result.Outcome, Is.EqualTo(CommandProcessingOutcome.Completed)
            .Or.EqualTo(CommandProcessingOutcome.PendingReaction)
            .Or.EqualTo(CommandProcessingOutcome.ResolutionPending),
            "Unexpected outcome for " + result.CommandType);
    }

    private static void DriveRound(ReleaseMatchSession session,
        Func<double, MatchDecisionHostResult> tick, LocalInputDevice first, LocalInputDevice second)
    {
        var controller = session.Controller;
        var drawOwners = new HashSet<int>();
        int opening = controller.OpeningPlayer.PlayerId;
        Assert.That(controller.TurnNumber, Is.EqualTo(1));
        Assert.That(controller.RoundNumber, Is.EqualTo(1));
        for (int i = 0; i < 256 && controller.TurnNumber < 3; i++)
        {
            double now = 100d + i * 0.1d;
            var step = tick(now);
            if (step.Outcome == MatchDecisionHostOutcome.AutomaticStep)
            {
                AssertConservation(controller);
                continue;
            }
            Assert.That(step.Outcome, Is.EqualTo(MatchDecisionHostOutcome.AwaitingHuman),
                "Host stalled on turn " + controller.TurnNumber + ", phase " + controller.CurrentPhase);
            Assert.That(step.DecisionOwnerId.HasValue, Is.True);
            int ownerId = step.DecisionOwnerId.Value;
            Assert.That(ownerId, Is.EqualTo(controller.PlayerOne.PlayerId).Or.EqualTo(controller.PlayerTwo.PlayerId));
            var device = ownerId == controller.PlayerOne.PlayerId ? first : second;
            var other = ownerId == controller.PlayerOne.PlayerId ? second : first;
            Assert.That(session.Router.TryCaptureDecision(LocalInputDevice.Gamepad(99), out _), Is.False);
            if (device != other)
                Assert.That(session.Router.TryCaptureDecision(other, out _), Is.False);
            Assert.That(session.Router.TryCaptureDecision(device, out var view), Is.True);
            Assert.That(view.PlayerId, Is.EqualTo(ownerId));

            // Compact mandatory cleanup may require zero cards.
            if (view.Reaction == null && view.LegalActions.RequiredCleanupDiscardCount.HasValue)
            {
                int count = view.LegalActions.RequiredCleanupDiscardCount.Value;
                var selected = view.LegalActions.EligibleMandatoryCleanupCardIds.Take(count).ToArray();
                Assert.That(selected.Length, Is.EqualTo(count));
                Assert.That(session.Router.TrySubmitMandatoryCleanup(device, view, selected,
                    now, out var cleanup), Is.True);
                AssertAccepted(cleanup);
            }
            else
            {
                var command = SelectCommand(view);
                Assert.That(command, Is.Not.Null, "No passive legal choice in " + controller.CurrentPhase);
                if (command.Type == GameCommandType.BeginDraw) drawOwners.Add(ownerId);
                Assert.That(session.Router.TrySubmitAction(device, view, command, now, out var result), Is.True);
                AssertAccepted(result);
                Assert.That(session.Router.TrySubmitAction(device, view, command, now, out _), Is.False);
            }
            AssertConservation(controller);
        }

        Assert.That(controller.Status, Is.EqualTo(MatchStatus.Active));
        Assert.That(controller.TurnNumber, Is.EqualTo(3), "Full round did not finish within the step budget.");
        Assert.That(controller.RoundNumber, Is.EqualTo(2));
        Assert.That(controller.ActivePlayer.PlayerId, Is.EqualTo(opening));
        Assert.That(drawOwners, Is.EquivalentTo(new[] { controller.PlayerOne.PlayerId, controller.PlayerTwo.PlayerId }));
        Assert.That(controller.PlayerOne.HandCount, Is.LessThanOrEqualTo(controller.PlayerOne.HandLimit));
        Assert.That(controller.PlayerTwo.HandCount, Is.LessThanOrEqualTo(controller.PlayerTwo.HandLimit));
    }

    [TestCase(MatchInputScheme.SharedKeyboardMouse, false)]
    [TestCase(MatchInputScheme.TwoGamepads, false)]
    [TestCase(MatchInputScheme.MixedKeyboardMouseAndGamepad, false)]
    [TestCase(MatchInputScheme.MixedKeyboardMouseAndGamepad, true)]
    public void ReleaseRound_AnalyticsDoesNotChangeLegalProgressionOrCardState(MatchInputScheme scheme, bool reverse)
    {
        var content = Content();
        var first = scheme == MatchInputScheme.TwoGamepads || reverse
            ? LocalInputDevice.Gamepad(12) : LocalInputDevice.KeyboardMouse;
        var second = scheme == MatchInputScheme.SharedKeyboardMouse || reverse
            ? LocalInputDevice.KeyboardMouse : LocalInputDevice.Gamepad(34);
        using var observed = AnalyticsReleaseMatchSession.Start(
            hook => Start(content, scheme, first, second, hook), Enabled(), "2027-test", "1.1", "1.1.0");
        using var plain = Start(content, scheme, first, second);
        DriveRound(observed.Session, observed.Tick, first, second);
        DriveRound(plain, plain.Tick, first, second);

        var a = observed.Session.Controller;
        var b = plain.Controller;
        Assert.That(a.MatchId, Is.Not.EqualTo(b.MatchId));
        Assert.That(a.CurrentPhase, Is.EqualTo(b.CurrentPhase));
        Assert.That(a.ActivePlayer.PlayerId, Is.EqualTo(b.ActivePlayer.PlayerId));
        Assert.That(a.GameplayEventCount, Is.EqualTo(b.GameplayEventCount));
        Assert.That(observed.AcceptedEventCount, Is.EqualTo(a.GameplayEventCount));
        Assert.That(observed.CaptureIssue, Is.Null);
        foreach (var pair in new[] { (a.PlayerOne, b.PlayerOne), (a.PlayerTwo, b.PlayerTwo) })
        {
            foreach (var zone in Zones())
                Assert.That(ZoneIds(pair.Item1, zone), Is.EqualTo(ZoneIds(pair.Item2, zone)), zone.ToString());
            Assert.That(pair.Item1.Cards.Deck.GetOrderedCards().Select(c => c.InstanceId),
                Is.EqualTo(pair.Item2.Cards.Deck.GetOrderedCards().Select(c => c.InstanceId)));
        }

        int plainEvents = b.GameplayEventCount;
        observed.Dispose();
        Assert.That(observed.Capture, Is.Not.Null);
        Assert.That(observed.Capture.IsPartial, Is.False);
        Assert.That(observed.Capture.EventTally.GetCount(GameplayEventType.MatchAborted), Is.EqualTo(1));
        Assert.That(observed.Capture.LastSequenceNumber, Is.EqualTo(observed.Capture.LastFullyProcessedSequence));
        Assert.That(observed.IsCaptureAttached, Is.False);
        Assert.That(b.Status, Is.EqualTo(MatchStatus.Active));
        Assert.That(b.GameplayEventCount, Is.EqualTo(plainEvents));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void RetainedStartupHook_CannotAttachToOrInterfereWithAnotherSession(bool initialAttachment)
    {
        var content = Content();
        var keyboard = LocalInputDevice.KeyboardMouse;
        var scheme = MatchInputScheme.SharedKeyboardMouse;
        Action<MatchController> retained = null;
        using var observed = AnalyticsReleaseMatchSession.Start(hook =>
        {
            retained = hook;
            return Start(content, scheme, keyboard, keyboard, initialAttachment ? hook : null);
        }, Enabled(), "2027-test", "1.1", "1.1.0");
        Assert.That(retained, Is.Not.Null);
        Assert.That(observed.IsCaptureAttached, Is.EqualTo(initialAttachment));
        var metadata = observed.StartInfo;
        var issue = observed.CaptureIssue;
        long events = observed.AcceptedEventCount;

        using var other = Start(content, scheme, keyboard, keyboard, retained);
        Assert.That(other.Controller.MatchId, Is.Not.EqualTo(observed.Session.Controller.MatchId));
        Assert.That(observed.StartInfo, Is.SameAs(metadata));
        Assert.That(observed.CaptureIssue, Is.EqualTo(issue));
        Assert.That(observed.AcceptedEventCount, Is.EqualTo(events));
        Assert.That(observed.IsCaptureAttached, Is.EqualTo(initialAttachment));

        other.Dispose();
        Assert.That(observed.Session.Controller.Status, Is.EqualTo(MatchStatus.Active));
        Assert.That(observed.Capture, Is.Null);
        observed.Dispose();
        if (initialAttachment)
            Assert.That(observed.Capture.MatchId, Is.EqualTo(observed.Session.Controller.MatchId));
        else
            Assert.That(observed.Capture, Is.Null);
    }
}

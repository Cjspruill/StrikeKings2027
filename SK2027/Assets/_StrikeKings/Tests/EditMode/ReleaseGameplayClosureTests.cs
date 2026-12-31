using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;
using UnityEditor;

public sealed class ReleaseGameplayClosureTests
{
    private const string ContentPath = "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset";
    private const string First = "fighter_abraxas";
    private const string Second = "fighter_bones";
    private const int Seed = 123;

    private static ReleaseMatchContent Content()
    {
        var asset = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(ContentPath);
        Assert.That(asset, Is.Not.Null);
        return asset;
    }

    private static AnalyticsSettings Policy()
        => new AnalyticsSettings(collectionEnabled: true, localPersistenceEnabled: true);

    private sealed class Evidence
    {
        internal int HumanCommands;
        internal int AiCommands;
        internal int HumanAttacks;
        internal int Ticks;
        internal int WinnerIndex;
        internal VictoryReason Reason;
        internal long Events;
        internal int Turns;
    }

    private static GameCommand Select(PlayerDecisionSnapshot view)
    {
        var actions = view.LegalActions.Commands;
        if (view.Reaction != null)
        {
            return actions.FirstOrDefault(c => c.Type == GameCommandType.ConfirmReactionReadiness)
                ?? actions.FirstOrDefault(c => c.Type == GameCommandType.SelectReactionChoice)
                ?? actions.FirstOrDefault(c => c.Type == GameCommandType.ClaimReaction)
                ?? actions.FirstOrDefault(c => c.Type == GameCommandType.DeclineReaction);
        }

        // A deterministic test participant, not a replacement for the real AI.
        // All choices come from the authorized participant's legal snapshot.
        return actions.FirstOrDefault(c => c.Type == GameCommandType.BeginDraw)
            ?? actions.FirstOrDefault(c => c.Type == GameCommandType.PlaceEnergy)
            ?? actions.FirstOrDefault(c => c.Type == GameCommandType.RetrieveDiscardedEnergy)
            ?? actions.FirstOrDefault(c => c.Type == GameCommandType.CompleteEnergyPhase)
            ?? actions.FirstOrDefault(c => c.Type == GameCommandType.DeclareAttackSequence)
            ?? actions.FirstOrDefault(c => c.Type == GameCommandType.PlayNowOrNever)
            ?? actions.FirstOrDefault(c => c.Type == GameCommandType.CompleteAttackPhase)
            ?? actions.FirstOrDefault(c => c.Type == GameCommandType.ResolveCleanupExchange && !c.CardInstanceId.HasValue)
            ?? actions.FirstOrDefault(c => c.Type == GameCommandType.CompleteEndPhase);
    }

    private static void AssertSubmitted(CommandProcessingResult result)
    {
        Assert.That(result, Is.Not.Null);
        Assert.That(result.WasDispatched, Is.True);
        Assert.That(result.Outcome, Is.EqualTo(CommandProcessingOutcome.Completed)
            .Or.EqualTo(CommandProcessingOutcome.MatchCompleted)
            .Or.EqualTo(CommandProcessingOutcome.PendingReaction)
            .Or.EqualTo(CommandProcessingOutcome.ResolutionPending), result.CommandType.ToString());
    }

    private static void AssertConservation(MatchController controller)
    {
        Assert.That(controller.ZoneManager.RegisteredCardCount, Is.EqualTo(250));
        var zones = Enum.GetValues(typeof(CardZone)).Cast<CardZone>().Where(z => z != CardZone.None);
        var first = zones.SelectMany(z => controller.PlayerOne.GetCardsInZone(z)).Select(c => c.InstanceId).ToArray();
        var second = zones.SelectMany(z => controller.PlayerTwo.GetCardsInZone(z)).Select(c => c.InstanceId).ToArray();
        Assert.That(first.Length, Is.EqualTo(125));
        Assert.That(second.Length, Is.EqualTo(125));
        Assert.That(first.Concat(second).Distinct().Count(), Is.EqualTo(250));
    }

    private static Evidence Drive(AnalyticsReleaseMatchSession observed, int? humanSeat,
        LocalInputDevice firstDevice, LocalInputDevice secondDevice)
    {
        var session = observed.Session;
        var controller = session.Controller;
        var evidence = new Evidence();
        int stalled = 0;
        int lastTurn = controller.TurnNumber;
        string lastStep = "";
        AssertConservation(controller);
        for (int i = 0; i < AnalyticsBatchMatchRunner.DefaultMaximumTicks && controller.Status == MatchStatus.Active; i++)
        {
            long before = controller.GameplayEventCount;
            double now = i * AnalyticsBatchMatchRunner.SyntheticTickSeconds;
            var step = observed.Tick(now);
            evidence.Ticks++;
            lastStep = $"{step.Outcome}/{step.Automatic.Outcome}/{step.CommandResult?.Outcome}";
            bool progress = false;
            if (step.Outcome == MatchDecisionHostOutcome.AwaitingHuman)
            {
                Assert.That(step.DecisionOwnerId.HasValue, Is.True);
                int owner = step.DecisionOwnerId.Value;
                Assert.That(owner, Is.EqualTo(controller.PlayerOne.PlayerId).Or.EqualTo(controller.PlayerTwo.PlayerId));
                var device = owner == controller.PlayerOne.PlayerId ? firstDevice : secondDevice;
                var other = owner == controller.PlayerOne.PlayerId ? secondDevice : firstDevice;
                if (humanSeat.HasValue)
                    Assert.That(owner, Is.EqualTo(humanSeat.Value == 0
                        ? controller.PlayerOne.PlayerId : controller.PlayerTwo.PlayerId));
                Assert.That(session.Router.TryCaptureDecision(LocalInputDevice.Gamepad(99), out _), Is.False);
                if (!humanSeat.HasValue && device != other)
                    Assert.That(session.Router.TryCaptureDecision(other, out _), Is.False);
                Assert.That(session.Router.TryCaptureDecision(device, out var view), Is.True);
                Assert.That(view.PlayerId, Is.EqualTo(owner));

                if (view.Reaction == null && view.LegalActions.RequiredCleanupDiscardCount.HasValue)
                {
                    int count = view.LegalActions.RequiredCleanupDiscardCount.Value;
                    var selected = view.LegalActions.EligibleMandatoryCleanupCardIds.Take(count).ToArray();
                    Assert.That(selected.Length, Is.EqualTo(count));
                    Assert.That(session.Router.TrySubmitMandatoryCleanup(device, view, selected, now, out var result), Is.True);
                    AssertSubmitted(result);
                }
                else
                {
                    var command = Select(view);
                    Assert.That(command, Is.Not.Null, $"No test participant choice; turn={controller.TurnNumber}, phase={controller.CurrentPhase}");
                    Assert.That(session.Router.TrySubmitAction(device, view, command, now, out var result), Is.True);
                    AssertSubmitted(result);
                    if (command.Type == GameCommandType.DeclareAttackSequence || command.Type == GameCommandType.PlayNowOrNever)
                        evidence.HumanAttacks++;
                    Assert.That(session.Router.TrySubmitAction(device, view, command, now, out _), Is.False);
                }
                evidence.HumanCommands++;
                progress = true;
            }
            else if (step.Outcome == MatchDecisionHostOutcome.AICommandSubmitted)
            {
                Assert.That(humanSeat.HasValue, Is.True, "AI must not acquire local PvP participant authority.");
                Assert.That(step.DecisionOwnerId, Is.EqualTo(humanSeat.Value == 0
                    ? controller.PlayerTwo.PlayerId : controller.PlayerOne.PlayerId));
                // The submitted AI action may have handed a new reaction or
                // turn opportunity to the human, so don't assume the router
                // must still reject the human after the command returns.
                evidence.AiCommands++;
                progress = step.CommandResult != null && (step.CommandResult.Success ||
                    step.CommandResult.WasCommitted || step.CommandResult.WasFinalized);
            }
            else if (step.Outcome == MatchDecisionHostOutcome.AutomaticStep)
            {
                if (controller.Status == MatchStatus.Active)
                    Assert.That(step.Automatic.Outcome, Is.Not.EqualTo(AutomaticResolutionOutcome.ClockRejected)
                        .And.Not.EqualTo(AutomaticResolutionOutcome.IntegrityRecoveryRequired)
                        .And.Not.EqualTo(AutomaticResolutionOutcome.MatchUnavailable));
                progress = step.Automatic.MadeProgress;
            }

            progress |= controller.GameplayEventCount != before;
            stalled = progress ? 0 : stalled + 1;
            Assert.That(stalled, Is.LessThan(AnalyticsBatchMatchRunner.DefaultStallTicks),
                $"Release match stalled; turn={controller.TurnNumber}, phase={controller.CurrentPhase}, step={lastStep}");
            if (controller.Status == MatchStatus.Active && controller.TurnNumber != lastTurn)
            {
                AssertConservation(controller);
                lastTurn = controller.TurnNumber;
            }
        }

        Assert.That(controller.Status, Is.EqualTo(MatchStatus.Completed),
            $"Release match did not finish; ticks={evidence.Ticks}, turn={controller.TurnNumber}, step={lastStep}");
        Assert.That(evidence.HumanCommands, Is.GreaterThan(0));
        Assert.That(evidence.HumanAttacks, Is.GreaterThan(0));
        if (humanSeat.HasValue) Assert.That(evidence.AiCommands, Is.GreaterThan(0));
        else Assert.That(evidence.AiCommands, Is.Zero);
        Assert.That(controller.Winner, Is.Not.Null);
        AssertConservation(controller);
        evidence.WinnerIndex = ReferenceEquals(controller.Winner, controller.PlayerOne) ? 0 : 1;
        evidence.Reason = controller.VictoryReason;
        evidence.Events = controller.GameplayEventCount;
        evidence.Turns = controller.TurnNumber;
        return evidence;
    }

    private static void AssertCompletedCapture(AnalyticsReleaseMatchSession observed, Evidence evidence)
    {
        var matchId = observed.Session.Controller.MatchId;
        observed.Dispose();
        Assert.That(observed.Session.IsDisposed, Is.True);
        Assert.That(observed.IsCaptureAttached, Is.False);
        Assert.That(observed.CaptureIssue, Is.Null);
        var capture = observed.Capture;
        Assert.That(capture, Is.Not.Null);
        Assert.That(capture.MatchId, Is.EqualTo(matchId));
        Assert.That(capture.Reason, Is.EqualTo(AnalyticsCaptureCloseReason.Completed));
        Assert.That(capture.HasProcessingFault, Is.False);
        Assert.That(capture.IsPartial, Is.False);
        Assert.That(capture.HasTerminalEvent, Is.True);
        Assert.That(capture.LastFullyProcessedSequence, Is.EqualTo(capture.LastSequenceNumber));
        Assert.That(capture.LastSequenceNumber, Is.EqualTo(evidence.Events));
        Assert.That(capture.EventTally.GetCount(GameplayEventType.MatchCompleted), Is.EqualTo(1));
        Assert.That(capture.EventTally.GetCount(GameplayEventType.MatchAborted), Is.Zero);
        Assert.That(capture.FinalizedMatch.WinnerPlayerIndex, Is.EqualTo(evidence.WinnerIndex));
        Assert.That(capture.FinalizedMatch.VictoryReason, Is.EqualTo(evidence.Reason.ToString()));
        Assert.That(capture.FinalizedMatch.CompletedRecord, Is.Not.Null);
        Assert.That(capture.Metadata.IsAutomatedPlaytest, Is.False);
        observed.Dispose();
        Assert.That(observed.Capture, Is.SameAs(capture));
    }

    [TestCase(MatchInputScheme.SharedKeyboardMouse, false)]
    [TestCase(MatchInputScheme.TwoGamepads, false)]
    [TestCase(MatchInputScheme.MixedKeyboardMouseAndGamepad, false)]
    [TestCase(MatchInputScheme.MixedKeyboardMouseAndGamepad, true)]
    public void LocalRelease_CompleteMatchThroughHumanCommandRouting(MatchInputScheme scheme, bool reverse)
    {
        var content = Content();
        var first = scheme == MatchInputScheme.TwoGamepads || reverse
            ? LocalInputDevice.Gamepad(12) : LocalInputDevice.KeyboardMouse;
        var second = scheme == MatchInputScheme.SharedKeyboardMouse || reverse
            ? LocalInputDevice.KeyboardMouse : LocalInputDevice.Gamepad(34);
        using var observed = AnalyticsReleaseMatchSession.Start(hook => ReleaseMatchSession.StartLocal(
            content, scheme, Seed, First, Second, first, second, beforeInitialize: hook),
            Policy(), "2027-test", "1.1", "1.1.0");
        var evidence = Drive(observed, null, first, second);
        AssertCompletedCapture(observed, evidence);
        Assert.That(observed.Capture.Metadata.PlayerOne.ControllerType, Is.EqualTo("Human"));
        Assert.That(observed.Capture.Metadata.PlayerTwo.ControllerType, Is.EqualTo("Human"));
    }

    private static AnalyticsReleaseMatchSession PvE(AnalyticsSettings policy, MatchInputScheme scheme,
        int humanSeat, AIDifficulty difficulty, LocalInputDevice device)
    {
        var content = Content();
        return AnalyticsReleaseMatchSession.Start(hook => ReleaseMatchSession.StartPlayerVsAI(
            content, scheme, difficulty, Seed, First, Second, humanSeat, device, beforeInitialize: hook),
            policy, "2027-test", "1.1", "1.1.0");
    }

    [TestCase(MatchInputScheme.KeyboardMouse, 0, AIDifficulty.Easy)]
    [TestCase(MatchInputScheme.KeyboardMouse, 1, AIDifficulty.Medium)]
    [TestCase(MatchInputScheme.Gamepad, 0, AIDifficulty.Hard)]
    [TestCase(MatchInputScheme.Gamepad, 1, AIDifficulty.Hard)]
    public void PvERelease_CompleteMatchThroughActualHumanAndAiAuthority(
        MatchInputScheme scheme, int seat, AIDifficulty difficulty)
    {
        var device = scheme == MatchInputScheme.Gamepad ? LocalInputDevice.Gamepad(12) : LocalInputDevice.KeyboardMouse;
        using var observed = PvE(Policy(), scheme, seat, difficulty, device);
        var evidence = Drive(observed, seat, device, device);
        AssertCompletedCapture(observed, evidence);
        var metadata = observed.Capture.Metadata;
        var human = seat == 0 ? metadata.PlayerOne : metadata.PlayerTwo;
        var ai = seat == 0 ? metadata.PlayerTwo : metadata.PlayerOne;
        Assert.That(human.ControllerType, Is.EqualTo("Human"));
        Assert.That(ai.ControllerType, Is.EqualTo("AI"));
        Assert.That(ai.AIDifficulty, Is.EqualTo(difficulty.ToString()));

        string root = Path.Combine(Path.GetTempPath(), "SK-Release-Victory-" + Guid.NewGuid().ToString("N"));
        try
        {
            var storage = new AnalyticsLocalStorage(root, Policy());
            Assert.That(Directory.Exists(root), Is.False);
            Assert.That(observed.SaveCapture(storage), Is.EqualTo(AnalyticsSaveResult.Saved));
            Assert.That(observed.SaveCapture(storage), Is.EqualTo(AnalyticsSaveResult.AlreadyStored));
            Assert.That(storage.Load(observed.Capture.MatchId, out var stored), Is.EqualTo(AnalyticsLoadResult.Loaded));
            Assert.That(stored.Kind, Is.EqualTo(AnalyticsStoredCaptureKind.Completed));
            Assert.That(stored.Capture.FinalizedMatch.WinnerPlayerIndex, Is.EqualTo(evidence.WinnerIndex));
            Assert.That(stored.Capture.Metadata.IsAutomatedPlaytest, Is.False);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Test]
    public void CompletePvE_AnalyticsOptOutDoesNotChangeSeededGameplayOutcome()
    {
        var device = LocalInputDevice.KeyboardMouse;
        using var observed = PvE(Policy(), MatchInputScheme.KeyboardMouse, 0, AIDifficulty.Easy, device);
        using var unobserved = PvE(new AnalyticsSettings(), MatchInputScheme.KeyboardMouse, 0, AIDifficulty.Easy, device);
        var a = Drive(observed, 0, device, device);
        var b = Drive(unobserved, 0, device, device);
        Assert.That(a.WinnerIndex, Is.EqualTo(b.WinnerIndex));
        Assert.That(a.Reason, Is.EqualTo(b.Reason));
        Assert.That(a.Events, Is.EqualTo(b.Events));
        Assert.That(a.Turns, Is.EqualTo(b.Turns));
        Assert.That(a.Ticks, Is.EqualTo(b.Ticks));
        Assert.That(a.HumanCommands, Is.EqualTo(b.HumanCommands));
        Assert.That(a.AiCommands, Is.EqualTo(b.AiCommands));
        AssertCompletedCapture(observed, a);
        unobserved.Dispose();
        Assert.That(unobserved.Capture, Is.Null);
        Assert.That(unobserved.AcceptedEventCount, Is.Zero);
        Assert.That(unobserved.SaveCapture(null), Is.EqualTo(AnalyticsSaveResult.Disabled));
    }
}

using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

public sealed class ReleaseSceneFlowTests
{
    private sealed class Scope : IDisposable
    {
        private readonly InputTestFixture fixture = new InputTestFixture();
        private GameObject go;
        internal ReleaseMatchSceneHost Host { get; }
        internal Keyboard Keyboard { get; }
        internal Mouse Mouse { get; }
        internal ReleaseMatchContent Content { get; }

        internal Scope()
        {
            fixture.Setup();
            try
            {
                Keyboard = InputSystem.AddDevice<Keyboard>();
                Mouse = InputSystem.AddDevice<Mouse>();
                Content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(
                    "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset");
                Assert.That(Content, Is.Not.Null);
                go = new GameObject("Release scene flow");
                Host = go.AddComponent<ReleaseMatchSceneHost>();
                Host.SetPointerUiEnabled(true);
            }
            catch { Dispose(); throw; }
        }

        internal void Start(int? human, bool analytics = true)
        {
            var options = new ReleaseSceneLaunchOptions(
                human.HasValue ? MatchMode.PlayerVsAI : MatchMode.LocalPlayerVsPlayer,
                human.HasValue ? MatchInputScheme.KeyboardMouse : MatchInputScheme.SharedKeyboardMouse,
                human.HasValue ? AIDifficulty.Easy : AIDifficulty.None,
                123, "fighter_abraxas", "fighter_bones", human.GetValueOrDefault());
            Assert.That(Host.TryStartMatch(Content, options, analytics), Is.True, Host.LastError);
            Assert.That(Host.TryBindPhysicalInput(Keyboard, Mouse, null, null), Is.True, Host.LastError);
        }

        public void Dispose()
        {
            if (go != null)
            {
                Host.TryStopMatch();
                UnityEngine.Object.DestroyImmediate(go);
                go = null;
            }
            fixture.TearDown();
        }
    }

    private static ReleaseSceneActionView Choose(ReleaseSceneDecisionView view)
    {
        var actions = view.Actions;
        if (view.ReactionState.HasValue)
            return actions.FirstOrDefault(c => c.Type == GameCommandType.ConfirmReactionReadiness)
                ?? actions.FirstOrDefault(c => c.Type == GameCommandType.SelectReactionChoice)
                ?? actions.FirstOrDefault(c => c.Type == GameCommandType.ClaimReaction)
                ?? actions.FirstOrDefault(c => c.Type == GameCommandType.DeclineReaction);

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

    private static ReleaseSceneMatchResult Drive(Scope scope, int? human)
    {
        var host = scope.Host;
        var controller = host.OwnedSession.Session.Controller;
        int humanAttacks = 0, stalled = 0;
        for (int i = 0; i < AnalyticsBatchMatchRunner.DefaultMaximumTicks * 2 && host.Status == MatchStatus.Active; i++)
        {
            long events = controller.GameplayEventCount;
            long dispatches = host.FrameInputDispatchCount;
            Assert.That(host.AdvanceFrame(i * AnalyticsBatchMatchRunner.SyntheticTickSeconds), Is.True, host.LastError);
            if (host.FrameInputDispatchCount != dispatches)
            {
                Assert.That(host.FrameInputDispatchCount, Is.EqualTo(dispatches + 1));
                Assert.That(host.LastInputOutcome, Is.EqualTo("Completed").Or.EqualTo("MatchCompleted")
                    .Or.EqualTo("PendingReaction").Or.EqualTo("ResolutionPending"));
            }
            var view = host.CurrentDecision;
            if (view != null)
            {
                if (human.HasValue)
                    Assert.That(view.PlayerId, Is.EqualTo(human == 0
                        ? host.PlayerOnePublic.PlayerId : host.PlayerTwoPublic.PlayerId));

                if (!view.ReactionState.HasValue && view.RequiredCleanupDiscardCount.HasValue)
                {
                    var ids = view.EligibleCleanupCardIds.Take(view.RequiredCleanupDiscardCount.Value).ToArray();
                    Assert.That(host.TrySelectMandatoryCleanup(view, ids), Is.True);
                    Assert.That(host.TryQueuePointerConfirmation(view, scope.Mouse), Is.True);
                }
                else
                {
                    var action = Choose(view);
                    Assert.That(action, Is.Not.Null, $"No scene choice: turn {host.TurnNumber}, phase {host.Phase}");
                    if (action.Type == GameCommandType.ConfirmReactionReadiness ||
                        action.Type == GameCommandType.ClaimReaction || action.Type == GameCommandType.DeclineReaction)
                        Assert.That(host.TryQueuePointerReaction(view, scope.Mouse, action.Type), Is.True);
                    else
                    {
                        Assert.That(view.PrivateCardsVisible, Is.True);
                        Assert.That(host.TrySelectAction(view, action.Index), Is.True);
                        Assert.That(host.TryQueuePointerConfirmation(view, scope.Mouse), Is.True);
                        if (action.Type == GameCommandType.DeclareAttackSequence || action.Type == GameCommandType.PlayNowOrNever)
                            humanAttacks++;
                    }
                }
            }
            stalled = events != controller.GameplayEventCount || dispatches != host.FrameInputDispatchCount ? 0 : stalled + 1;
            Assert.That(stalled, Is.LessThan(AnalyticsBatchMatchRunner.DefaultStallTicks),
                $"Scene stalled: turn {host.TurnNumber}, phase {host.Phase}");
        }

        Assert.That(host.Status, Is.EqualTo(MatchStatus.Completed));
        Assert.That(humanAttacks, Is.GreaterThan(0));
        Assert.That(host.CurrentDecision, Is.Null);
        Assert.That(host.IsAwaitingHuman, Is.False);
        Assert.That(host.LastResult, Is.Not.Null);
        var result = host.LastResult;
        Assert.That(result.MatchId, Is.EqualTo(controller.MatchId));
        Assert.That(result.Status, Is.EqualTo(MatchStatus.Completed));
        Assert.That(result.WinnerPlayerId, Is.EqualTo(controller.Winner.PlayerId));
        Assert.That(result.VictoryReason, Is.EqualTo(controller.VictoryReason));
        Assert.That(result.TurnNumber, Is.EqualTo(controller.TurnNumber));
        Assert.That(result.RoundNumber, Is.EqualTo(controller.RoundNumber));
        Assert.That(result.PlayerOne.Durability, Is.EqualTo(host.PlayerOnePublic.Durability));
        Assert.That(result.PlayerTwo.Durability, Is.EqualTo(host.PlayerTwoPublic.Durability));
        Assert.That(host.CanReplay, Is.True);
        return result;
    }

    [TestCase(-1)]
    [TestCase(0)]
    [TestCase(1)]
    public void FullSceneMatch_UsesPhysicalBridgeAndRetainsCompletedResult(int human)
    {
        using var s = new Scope();
        s.Start(human < 0 ? (int?)null : human);
        var oldOwned = s.Host.OwnedSession;
        var result = Drive(s, human < 0 ? (int?)null : human);
        // Cover the ordinary result-screen path (direct rematch from a
        // retained completed session) as well as stop-then-rematch.
        if (human == 1)
        {
            Assert.That(s.Host.TryReplayLastMatch(result), Is.True, s.Host.LastError);
        }
        else
        {
            Assert.That(s.Host.TryStopMatch(), Is.True, s.Host.LastError);
            Assert.That(s.Host.LastResult, Is.SameAs(result));
            Assert.That(s.Host.LastTerminalStatus, Is.EqualTo(MatchStatus.Completed));
            Assert.That(s.Host.TryStopMatch(), Is.True);
            Assert.That(s.Host.LastResult, Is.SameAs(result));
            Assert.That(s.Host.TryReplayLastMatch(result), Is.True, s.Host.LastError);
        }
        Assert.That(oldOwned.Session.IsDisposed, Is.True);
        var capture = oldOwned.Capture;
        Assert.That(capture, Is.Not.Null);
        Assert.That(capture.MatchId, Is.EqualTo(result.MatchId));
        Assert.That(capture.EventTally.GetCount(GameplayEventType.MatchCompleted), Is.EqualTo(1));
        Assert.That(capture.EventTally.GetCount(GameplayEventType.MatchAborted), Is.Zero);
        Assert.That(capture.IsPartial, Is.False);
        Assert.That(s.Host.MatchId, Is.Not.EqualTo(result.MatchId));
        Assert.That(s.Host.LastResult, Is.Null);
        Assert.That(s.Host.FrameInputDispatchCount, Is.Zero);
        Assert.That(s.Host.AdvanceFrame(0d), Is.True);
    }

    [Test]
    public void Abort_ResultIsAuthoritativeAndReplayCreatesIndependentMatch()
    {
        using var s = new Scope();
        s.Start(null);
        var old = s.Host.OwnedSession;
        var firstId = s.Host.MatchId;
        Assert.That(s.Host.TryStopMatch(), Is.True);
        var result = s.Host.LastResult;
        Assert.That(result, Is.Not.Null);
        Assert.That(result.MatchId, Is.EqualTo(firstId));
        Assert.That(result.Status, Is.EqualTo(MatchStatus.Aborted));
        Assert.That(result.WinnerPlayerId, Is.Null);
        Assert.That(result.VictoryReason, Is.Null);
        Assert.That(old.Session.IsDisposed, Is.True);
        Assert.That(s.Host.LastCapture.EventTally.GetCount(GameplayEventType.MatchAborted), Is.EqualTo(1));
        Assert.That(s.Host.TryReplayLastMatch(result), Is.True, s.Host.LastError);
        Assert.That(s.Host.Status, Is.EqualTo(MatchStatus.Active));
        Assert.That(s.Host.MatchId, Is.Not.EqualTo(firstId));
        Assert.That(s.Host.LastResult, Is.Null);
        Assert.That(s.Host.LastCapture, Is.Null);
        Assert.That(s.Host.FrameTickCount, Is.Zero);
        Assert.That(s.Host.TryReplayLastMatch(result), Is.False);
    }

    [Test]
    public void StaleResultCannotReplayNewerTerminalMatch()
    {
        using var s = new Scope();
        s.Start(null, false);
        Assert.That(s.Host.TryStopMatch(), Is.True);
        var old = s.Host.LastResult;
        Assert.That(s.Host.TryReplayLastMatch(old), Is.True);
        Assert.That(s.Host.TryStopMatch(), Is.True);
        var fresh = s.Host.LastResult;
        Assert.That(fresh, Is.Not.SameAs(old));
        Assert.That(s.Host.TryReplayLastMatch(old), Is.False);
        Assert.That(s.Host.LastResult, Is.SameAs(fresh));
        Assert.That(s.Host.HasSession, Is.False);
        Assert.That(s.Host.TryReplayLastMatch(fresh), Is.True);
        Assert.That(s.Host.LastResult, Is.Null);
    }

    [Test]
    public void ReplayWhileUnfocusedOrActiveIsRejected()
    {
        using var s = new Scope();
        s.Start(null, false);
        var id = s.Host.MatchId;
        Assert.That(s.Host.TryReplayLastMatch(null), Is.False);
        Assert.That(s.Host.MatchId, Is.EqualTo(id));
        Assert.That(s.Host.TryStopMatch(), Is.True);
        var result = s.Host.LastResult;
        s.Host.SetInputFocus(false);
        Assert.That(s.Host.CanReplay, Is.False);
        Assert.That(s.Host.TryReplayLastMatch(result), Is.False);
        s.Host.SetInputFocus(true);
        Assert.That(s.Host.TryReplayLastMatch(result), Is.True);
        Assert.That(s.Host.HasSession, Is.True);
    }

    [Test]
    public void NewExplicitLaunchClearsPriorTerminalResultOnlyOnSuccess()
    {
        using var s = new Scope();
        s.Start(null, false);
        Assert.That(s.Host.TryStopMatch(), Is.True);
        var result = s.Host.LastResult;
        Assert.That(s.Host.TryStartMatch(null, new ReleaseSceneLaunchOptions()), Is.False);
        Assert.That(s.Host.LastResult, Is.SameAs(result));
        Assert.That(s.Host.TryStartMatch(s.Content, new ReleaseSceneLaunchOptions()), Is.True);
        Assert.That(s.Host.LastResult, Is.Null);
        Assert.That(s.Host.TryReplayLastMatch(result), Is.False);
    }
}

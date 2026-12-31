using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

public sealed class ReleasePointerInteractionTests
{
    private sealed class Scope : IDisposable
    {
        private readonly InputTestFixture fixture = new InputTestFixture();
        private GameObject go;
        internal ReleaseMatchSceneHost Host { get; }
        internal Mouse Mouse { get; }
        internal Mouse Other { get; }
        internal Keyboard Keyboard { get; }
        private double now = 100d;

        internal Scope(bool quiet = true)
        {
            fixture.Setup();
            try
            {
                Mouse = InputSystem.AddDevice<Mouse>();
                Other = InputSystem.AddDevice<Mouse>();
                Keyboard = InputSystem.AddDevice<Keyboard>();
                go = new GameObject("Release pointer tests");
                Host = go.AddComponent<ReleaseMatchSceneHost>();
                Host.SetPointerUiEnabled(true);
                var content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(
                    "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset");
                Assert.That(content, Is.Not.Null);
                for (int seed = 0; seed < 128; seed++)
                {
                    var options = new ReleaseSceneLaunchOptions(MatchMode.LocalPlayerVsPlayer,
                        MatchInputScheme.SharedKeyboardMouse, AIDifficulty.None, seed, "fighter_abraxas", "fighter_bones");
                    Assert.That(Host.TryStartMatch(content, options), Is.True);
                    Assert.That(Host.TryBindPhysicalInput(Keyboard, Mouse, null, null), Is.True);
                    if (quiet)
                    {
                        var player = Host.OwnedSession.Session.Controller.ActivePlayer;
                        if (!player.GetCardsInZone(CardZone.Hand).Any(c => c.CardType == CardType.Special)) return;
                    }
                    else if (!Await().PrivateCardsVisible) return;
                    Assert.That(Host.TryStopMatch(), Is.True);
                }
                Assert.Fail("No suitable natural release opening found.");
            }
            catch { Dispose(); throw; }
        }

        internal void Frame()
        {
            Assert.That(Host.AdvanceFrame(now), Is.True, Host.LastError);
            now += 0.03125d;
        }

        internal ReleaseSceneDecisionView Await()
        {
            for (int i = 0; i < 32 && Host.CurrentDecision == null; i++) Frame();
            Assert.That(Host.CurrentDecision, Is.Not.Null);
            return Host.CurrentDecision;
        }

        internal void RawMouseClick()
        {
            InputSystem.QueueStateEvent(Mouse, new MouseState { buttons = 1 });
            InputSystem.Update();
            InputSystem.QueueStateEvent(Mouse, new MouseState());
            InputSystem.Update();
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

    [Test]
    public void PointerUi_RawMouseClickDoesNotConfirmButExplicitQueuedConfirmationDoes()
    {
        using var scope = new Scope();
        var host = scope.Host;
        var view = scope.Await();
        var draw = view.Actions.Single(a => a.Type == GameCommandType.BeginDraw);
        Assert.That(host.TrySelectAction(view, draw.Index), Is.True);
        scope.RawMouseClick();
        scope.Frame();
        Assert.That(host.FrameInputDispatchCount, Is.Zero);
        Assert.That(host.Phase, Is.EqualTo(MatchPhase.BeginDraw));
        Assert.That(host.CurrentDecision, Is.SameAs(view));
        Assert.That(host.TryQueuePointerConfirmation(view, scope.Mouse), Is.True);
        Assert.That(host.TryQueuePointerConfirmation(view, scope.Mouse), Is.False);
        Assert.That(host.Phase, Is.EqualTo(MatchPhase.BeginDraw));
        long ticks = host.FrameTickCount;
        scope.Frame();
        Assert.That(host.FrameTickCount, Is.EqualTo(ticks));
        Assert.That(host.FrameInputDispatchCount, Is.EqualTo(1));
        Assert.That(host.Phase, Is.EqualTo(MatchPhase.EnergyPlacement));
        Assert.That(host.TryQueuePointerConfirmation(view, scope.Mouse), Is.False);
    }

    [Test]
    public void UnenrolledMouse_CannotActOnTheCurrentDecision()
    {
        using var scope = new Scope();
        var host = scope.Host;
        var view = scope.Await();
        Assert.That(host.TrySelectAction(view, view.Actions.Single(a => a.Type == GameCommandType.BeginDraw).Index), Is.True);
        Assert.That(host.CanUsePointer(view, scope.Other), Is.False);
        Assert.That(host.TryQueuePointerConfirmation(view, scope.Other), Is.False);
        scope.Frame();
        Assert.That(host.FrameInputDispatchCount, Is.Zero);
        Assert.That(host.CurrentDecision, Is.SameAs(view));
        Assert.That(host.Phase, Is.EqualTo(MatchPhase.BeginDraw));
    }

    [Test]
    public void ClearSelection_DiscardsPendingPointerAndPreviousSelectedAction()
    {
        using var scope = new Scope();
        var host = scope.Host;
        var view = scope.Await();
        Assert.That(host.TrySelectAction(view, view.Actions.Single(a => a.Type == GameCommandType.BeginDraw).Index), Is.True);
        Assert.That(host.TryQueuePointerConfirmation(view, scope.Mouse), Is.True);
        Assert.That(host.TryClearSelection(view), Is.True);
        scope.Frame();
        Assert.That(host.FrameInputDispatchCount, Is.Zero);
        Assert.That(host.TryQueuePointerConfirmation(view, scope.Mouse), Is.True);
        scope.Frame();
        Assert.That(host.LastInputOutcome, Is.EqualTo("NotForwarded"));
        Assert.That(host.Phase, Is.EqualTo(MatchPhase.BeginDraw));
    }

    [Test]
    public void PointerReaction_UsesOnlyOfferedDedicatedControlWithoutRevealingCards()
    {
        using var scope = new Scope(quiet: false);
        var host = scope.Host;
        var view = scope.Await();
        Assert.That(view.PrivateCardsVisible, Is.False);
        Assert.That(view.OwnHand, Is.Empty);
        Assert.That(host.RequiresPassControl, Is.True);
        Assert.That(host.TryQueuePointerReaction(view, scope.Mouse, GameCommandType.BeginDraw), Is.False);
        var type = view.ReactionState == ReactionWindowState.AwaitingReadiness
            ? GameCommandType.ConfirmReactionReadiness : GameCommandType.ClaimReaction;
        Assert.That(host.TryQueuePointerReaction(view, scope.Other, type), Is.False);
        Assert.That(host.TryQueuePointerReaction(view, scope.Mouse, type), Is.True);
        scope.Frame();
        Assert.That(host.FrameInputDispatchCount, Is.EqualTo(1));
        Assert.That(host.LastInputOutcome, Is.Not.EqualTo("NotForwarded"));
        Assert.That(host.CurrentDecision, Is.Null);
    }
}

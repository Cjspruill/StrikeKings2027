using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using StrikeKings.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

public sealed class PresentationEventRoutingTests
{
    private static GameplayEvent Entry(Guid match, long sequence, GameplayEventType type,
        GameplayEventPayload payload = null, int? source = 0, int? target = null)
        => new GameplayEvent(match, sequence, type, 1, 1, source, target, payload);

    private static MatchHistorySnapshot History(Guid match, params GameplayEvent[] entries)
        => new MatchHistorySnapshot(match, entries);

    [Test]
    public void FirstRead_BaselinesWithoutHistoricalReplay()
    {
        var match = Guid.NewGuid();
        var batch = new ReleaseSceneEventCursor().Read(History(match,
            Entry(match, 1, GameplayEventType.TurnStarted)));
        Assert.That(batch.MatchId, Is.EqualTo(match));
        Assert.That(batch.RequiresBoardResync, Is.True);
        Assert.That(batch.Signals, Is.Empty);
    }

    [Test]
    public void SubsequentRead_ReturnsOnlyNewSignalsInOrder()
    {
        var match = Guid.NewGuid();
        var cursor = new ReleaseSceneEventCursor();
        var first = Entry(match, 1, GameplayEventType.TurnStarted);
        var second = Entry(match, 2, GameplayEventType.CardDrawn,
            new CardGameplayEventPayload("concealed", 42));
        var third = Entry(match, 3, GameplayEventType.EnergyGained,
            new ResourceGameplayEventPayload(0, 1));
        cursor.Read(History(match, first));
        var batch = cursor.Read(History(match, first, second, third));
        Assert.That(batch.RequiresBoardResync, Is.False);
        Assert.That(batch.Signals.Select(s => s.SequenceNumber), Is.EqualTo(new long[] { 2, 3 }));
        Assert.That(batch.Signals[0].Kind, Is.EqualTo(ReleaseSceneEventKind.CardLifecycle));
        Assert.That(batch.Signals[1].Kind, Is.EqualTo(ReleaseSceneEventKind.Resource));
        Assert.That(cursor.Read(History(match, first, second, third)).Signals, Is.Empty);
    }

    [Test]
    public void Overflow_RequiresResyncInsteadOfPartialReplay()
    {
        var match = Guid.NewGuid();
        var cursor = new ReleaseSceneEventCursor(1);
        var a = Entry(match, 1, GameplayEventType.TurnStarted);
        var b = Entry(match, 2, GameplayEventType.TurnCompleted);
        var c = Entry(match, 3, GameplayEventType.RoundCompleted);
        cursor.Read(History(match, a));
        var batch = cursor.Read(History(match, a, b, c));
        Assert.That(batch.RequiresBoardResync, Is.True);
        Assert.That(batch.Signals, Is.Empty);
        Assert.That(cursor.Read(History(match, a, b, c)).RequiresBoardResync, Is.False);
    }

    [Test]
    public void RematchAndReset_DropPriorHistory()
    {
        var cursor = new ReleaseSceneEventCursor();
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        cursor.Read(History(a, Entry(a, 1, GameplayEventType.TurnStarted)));
        var history = History(b, Entry(b, 1, GameplayEventType.RoundStarted));
        Assert.That(cursor.Read(history).RequiresBoardResync, Is.True);
        cursor.Reset();
        Assert.That(cursor.Read(history).RequiresBoardResync, Is.True);
    }

    [Test]
    public void RegressedHistory_RequiresResync()
    {
        var match = Guid.NewGuid();
        var cursor = new ReleaseSceneEventCursor();
        var a = Entry(match, 1, GameplayEventType.TurnStarted);
        var b = Entry(match, 2, GameplayEventType.TurnCompleted);
        cursor.Read(History(match, a, b));
        Assert.That(cursor.Read(History(match, a)).RequiresBoardResync, Is.True);
    }

    [Test]
    public void BatchList_IsReadOnly()
    {
        var match = Guid.NewGuid();
        var cursor = new ReleaseSceneEventCursor();
        cursor.Read(History(match));
        var batch = cursor.Read(History(match, Entry(match, 1, GameplayEventType.TurnStarted)));
        var list = (IList<ReleaseSceneEventSignal>)batch.Signals;
        Assert.That(list.IsReadOnly, Is.True);
        Assert.Throws<NotSupportedException>(() => list.Clear());
    }

    [TestCase(GameplayEventType.CardDrawn)]
    [TestCase(GameplayEventType.CardPlayed)]
    [TestCase(GameplayEventType.CardDiscarded)]
    [TestCase(GameplayEventType.CardRetrieved)]
    [TestCase(GameplayEventType.CardResolved)]
    public void CardLifecycle_ExposesNoCardIdentity(GameplayEventType type)
    {
        var signal = ReleaseSceneEventSignal.Map(Entry(Guid.NewGuid(), 1, type,
            new CardGameplayEventPayload("private_definition", 999)));
        Assert.That(signal.Kind, Is.EqualTo(ReleaseSceneEventKind.CardLifecycle));
        Assert.That(signal.PublicEventType, Is.EqualTo(type));
        Assert.That(signal.SourceSeatIndex, Is.EqualTo(0));
        var properties = typeof(ReleaseSceneEventSignal).GetProperties();
        Assert.That(properties.Any(p => p.Name.Contains("CardId") ||
            p.Name.Contains("InstanceId") || p.Name.Contains("Payload")), Is.False);
        Assert.That(properties.Any(p => p.PropertyType == typeof(string)), Is.False);
    }

    [TestCase(GameplayEventType.EnergyGained, 0, 1)]
    [TestCase(GameplayEventType.EnergySpent, 3, 1)]
    [TestCase(GameplayEventType.DurabilityLost, 50, 42)]
    [TestCase(GameplayEventType.DurabilityGained, 42, 45)]
    public void ResourceSignal_PreservesAuthoritativeValues(GameplayEventType type, int before, int after)
    {
        var signal = ReleaseSceneEventSignal.Map(Entry(Guid.NewGuid(), 1, type,
            new ResourceGameplayEventPayload(before, after), 1));
        Assert.That(signal.Kind, Is.EqualTo(ReleaseSceneEventKind.Resource));
        Assert.That(signal.PreviousValue, Is.EqualTo(before));
        Assert.That(signal.CurrentValue, Is.EqualTo(after));
        Assert.That(signal.SourceSeatIndex, Is.EqualTo(1));
    }

    [TestCase(GameplayEventType.AttackAttempted, false)]
    [TestCase(GameplayEventType.AttackCanceled, false)]
    [TestCase(GameplayEventType.AttackLanded, true)]
    [TestCase(GameplayEventType.AttackMissed, true)]
    public void AttackDice_ExposedOnlyOnContactOutcome(GameplayEventType type, bool expose)
    {
        var signal = ReleaseSceneEventSignal.Map(Entry(Guid.NewGuid(), 1, type,
            new AttackGameplayEventPayload(1, 0, "attack", 99, 3, 4, 1), 0, 1));
        Assert.That(signal.FirstDie, Is.EqualTo(expose ? (int?)4 : null));
        Assert.That(signal.SecondDie, Is.Null);
    }

    [Test]
    public void ForcedMiss_NoFabricatedDice()
    {
        var signal = ReleaseSceneEventSignal.Map(Entry(Guid.NewGuid(), 1, GameplayEventType.AttackMissed,
            new AttackGameplayEventPayload(1, 0, "attack", 99, 0, null, 1)));
        Assert.That(signal.FirstDie, Is.Null);
    }

    [Test]
    public void DamageSignal_UsesActualDurabilityLoss()
    {
        var signal = ReleaseSceneEventSignal.Map(Entry(Guid.NewGuid(), 1, GameplayEventType.DamageApplied,
            new DamageGameplayEventPayload(1, 0, "attack", 99, 12, 3), 0, 1));
        Assert.That(signal.ActualDurabilityLost, Is.EqualTo(3));
        Assert.That(signal.TargetSeatIndex, Is.EqualTo(1));
    }

    [TestCase(GameplayEventType.NowOrNeverSucceeded, 4, 4)]
    [TestCase(GameplayEventType.NowOrNeverFailed, 4, 5)]
    public void NowOrNever_UsesBothAuthoritativeDice(GameplayEventType type, int first, int second)
    {
        var signal = ReleaseSceneEventSignal.Map(Entry(Guid.NewGuid(), 1, type,
            new NowOrNeverGameplayEventPayload(1, 3, first, second), 0, 1));
        Assert.That(signal.FirstDie, Is.EqualTo(first));
        Assert.That(signal.SecondDie, Is.EqualTo(second));
    }

    [Test]
    public void NowOrNeverAttempted_DoesNotRevealPrematureDice()
    {
        var signal = ReleaseSceneEventSignal.Map(Entry(Guid.NewGuid(), 1,
            GameplayEventType.NowOrNeverAttempted,
            new NowOrNeverGameplayEventPayload(1, 0)));
        Assert.That(signal.FirstDie, Is.Null);
        Assert.That(signal.SecondDie, Is.Null);
    }

    [Test]
    public void MissingHost_ClearsCursorBaseline()
    {
        var match = Guid.NewGuid();
        var cursor = new ReleaseSceneEventCursor();
        var history = History(match, Entry(match, 1, GameplayEventType.TurnStarted));
        cursor.Read(history);
        Assert.That(cursor.Poll(null), Is.Null);
        Assert.That(cursor.Read(history).RequiresBoardResync, Is.True);
    }

    [Test]
    public void ReactionSignal_DoesNotRevealWindowTypeOrParticipant()
    {
        var signal = ReleaseSceneEventSignal.Map(Entry(Guid.NewGuid(), 1, GameplayEventType.ReactionWindowOffered,
            new ReactionWindowGameplayEventPayload(1, "private eligibility"), 1, 0));
        Assert.That(signal.Kind, Is.EqualTo(ReleaseSceneEventKind.ReactionRefresh));
        Assert.That(signal.PublicEventType, Is.Null);
        Assert.That(signal.SourceSeatIndex, Is.Null);
        Assert.That(signal.TargetSeatIndex, Is.Null);
    }

    [Test]
    public void InvalidBatchLimit_IsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ReleaseSceneEventCursor(0));
    }

    [Test]
    public void PollRealHost_ObservesCommittedDrawWithoutAdvancingGame()
    {
        // A release session requires the reaction-aware participant command
        // authority. Drive the real host via its enrolled physical adapter.
        var inputFixture = new InputTestFixture();
        inputFixture.Setup();
        GameObject root = null;
        ReleaseMatchSceneHost host = null;
        try
        {
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            root = new GameObject("Event routing test");
            host = root.AddComponent<ReleaseMatchSceneHost>();
            host.SetPointerUiEnabled(true);

            var content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(
                "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset");
            Assert.That(content, Is.Not.Null);

            // Match the existing Phase 12 bridge fixture: select a naturally
            // quiet local opening, so the first authorized decision is draw.
            for (int seed = 0; seed < 128; seed++)
            {
                var options = new ReleaseSceneLaunchOptions(MatchMode.LocalPlayerVsPlayer,
                    MatchInputScheme.SharedKeyboardMouse, AIDifficulty.None, seed,
                    "fighter_abraxas", "fighter_bones");
                Assert.That(host.TryStartMatch(content, options), Is.True, host.LastError);
                var candidate = host.OwnedSession.Session.Controller;
                if (!candidate.ActivePlayer.GetCardsInZone(CardZone.Hand)
                    .Any(card => card.CardType == CardType.Special))
                    break;
                Assert.That(host.TryStopMatch(), Is.True, host.LastError);
            }
            Assert.That(host.HasSession, Is.True, "No naturally quiet opening found.");
            Assert.That(host.TryBindPhysicalInput(keyboard, mouse, null, null), Is.True, host.LastError);

            double now = 100d;
            for (int i = 0; i < 32 && host.CurrentDecision == null; i++)
            {
                Assert.That(host.AdvanceFrame(now), Is.True, host.LastError);
                now += 0.03125d;
            }

            var view = host.CurrentDecision;
            Assert.That(view, Is.Not.Null, "No authorized scene decision.");
            Assert.That(view.PrivateCardsVisible, Is.True);
            var draw = view.Actions.SingleOrDefault(a => a.Type == GameCommandType.BeginDraw);
            Assert.That(draw, Is.Not.Null, "Expected an authorized BeginDraw action.");

            var cursor = new ReleaseSceneEventCursor();
            Assert.That(cursor.Poll(host).RequiresBoardResync, Is.True);
            var controller = host.OwnedSession.Session.Controller;
            var dispatches = host.FrameInputDispatchCount;

            // Staging and queuing must not execute the draw. Only the host
            // dispatches the edge with its trusted clock and command permit.
            Assert.That(host.TrySelectAction(view, draw.Index), Is.True, "Draw staging failed.");
            Assert.That(host.TryQueuePointerConfirmation(view, mouse), Is.True, "Draw confirmation failed.");
            Assert.That(host.Phase, Is.EqualTo(MatchPhase.BeginDraw));
            Assert.That(host.AdvanceFrame(now), Is.True, host.LastError);
            Assert.That(host.FrameInputDispatchCount, Is.EqualTo(dispatches + 1));
            Assert.That(host.LastInputOutcome, Is.EqualTo("Completed"));
            Assert.That(host.Phase, Is.EqualTo(MatchPhase.EnergyPlacement));

            var count = controller.GameplayEventCount;
            var ticks = host.FrameTickCount;
            var phase = host.Phase;
            var batch = cursor.Poll(host);
            Assert.That(batch, Is.Not.Null);
            Assert.That(batch.RequiresBoardResync, Is.False);
            Assert.That(batch.Signals.Any(s => s.PublicEventType == GameplayEventType.CardDrawn), Is.True,
                "Committed draw must appear in presentation routing.");
            Assert.That(controller.GameplayEventCount, Is.EqualTo(count));
            Assert.That(host.FrameTickCount, Is.EqualTo(ticks));
            Assert.That(host.FrameInputDispatchCount, Is.EqualTo(dispatches + 1));
            Assert.That(host.Phase, Is.EqualTo(phase));
            Assert.That(cursor.Poll(host).Signals, Is.Empty);
            Assert.That(host.TryStopMatch(), Is.True, host.LastError);
            Assert.That(cursor.Poll(host), Is.Null);
        }
        finally
        {
            try
            {
                if (host != null) host.TryStopMatch();
                if (root != null) UnityEngine.Object.DestroyImmediate(root);
            }
            finally { inputFixture.TearDown(); }
        }
    }

    private static PresentationBoardSnapshot Board(ReleaseMatchSceneHost host)
        => PresentationBoardSnapshot.FromPublicState(ReleaseSceneBoardSnapshot.Capture(host));

    [Test]
    public void EnergyDelta_TracksRealIdentityEnteringAndLeaving()
    {
        var root = new GameObject("Energy delta test");
        var host = root.AddComponent<ReleaseMatchSceneHost>();
        var definition = ScriptableObject.CreateInstance<EnergyCardData>();
        try
        {
            var content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(
                "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset");
            Assert.That(host.TryStartMatch(content, new ReleaseSceneLaunchOptions()), Is.True, host.LastError);
            var controller = host.OwnedSession.Session.Controller;
            var before = Board(host);
            var card = new CardInstance(int.MaxValue, controller.PlayerOne.PlayerId, definition);
            controller.ZoneManager.RegisterCard(card, CardZone.Energy);
            var placed = Board(host);
            var added = PresentationEnergyDelta.Compare(before, placed);
            Assert.That(added.RequiresBoardResync, Is.False);
            Assert.That(added.Entered.Single().Identity.InstanceId, Is.EqualTo(card.InstanceId));
            Assert.That(added.Left, Is.Empty);
            Assert.That(controller.ZoneManager.TryTransferCard(card.InstanceId, CardZone.Energy, CardZone.DiscardPile), Is.True);
            var spent = Board(host);
            var removed = PresentationEnergyDelta.Compare(placed, spent);
            Assert.That(removed.Left.Single().Identity, Is.EqualTo(added.Entered.Single().Identity));
            Assert.That(removed.Entered, Is.Empty);
            Assert.That(PresentationEnergyDelta.Compare(spent, spent).Left, Is.Empty);
            Assert.That(PresentationEnergyDelta.Compare(null, spent).RequiresBoardResync, Is.True);
            var old = spent;
            Assert.That(host.TryStopMatch(), Is.True, host.LastError);
            Assert.That(host.TryStartMatch(content, new ReleaseSceneLaunchOptions()), Is.True, host.LastError);
            var rematch = PresentationEnergyDelta.Compare(old, Board(host));
            Assert.That(rematch.RequiresBoardResync, Is.True);
            Assert.That(rematch.Entered, Is.Empty);
            Assert.That(rematch.Left, Is.Empty);
        }
        finally
        {
            host.TryStopMatch();
            UnityEngine.Object.DestroyImmediate(root);
            UnityEngine.Object.DestroyImmediate(definition);
        }
    }
}

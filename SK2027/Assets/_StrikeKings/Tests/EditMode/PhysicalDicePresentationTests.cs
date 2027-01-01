#if UNITY_EDITOR
using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using StrikeKings.Presentation;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed class PhysicalDicePresentationTests
{
    private sealed class Scope : IDisposable
    {
        public readonly GameObject Anchor = new GameObject("Dice anchor");
        public readonly Guid Match = Guid.NewGuid();
        public readonly PhysicalDicePresentation View = new PhysicalDicePresentation();

        public ReleaseSceneEventSignal Attack(int? value, long sequence = 1,
            GameplayEventType type = GameplayEventType.AttackLanded, Guid? match = null)
            => ReleaseSceneEventSignal.Map(new GameplayEvent(match ?? Match, sequence,
                type, 1, 1, 0, 1,
                new AttackGameplayEventPayload(1, 0, "attack", 99, 3, value, 1)));

        public ReleaseSceneEventSignal Double(GameplayEventType type, int first, int second,
            long sequence = 1) => ReleaseSceneEventSignal.Map(new GameplayEvent(Match, sequence,
                type, 1, 1, 0, 1, new NowOrNeverGameplayEventPayload(1, 3, first, second)));

        public void AssertFace(int index, int expected)
        {
            Assert.That(View.TryGetDie(index, out var die, out int value), Is.True);
            Assert.That(value, Is.EqualTo(expected));
            Assert.That(Vector3.Dot(die.localRotation * PhysicalDicePresentation.FaceNormal(expected),
                Vector3.up), Is.GreaterThan(0.999f));
            Assert.That(die.gameObject.activeInHierarchy, Is.True);
        }

        public void Dispose()
        {
            View.Clear();
            Object.DestroyImmediate(Anchor);
        }
    }

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    [TestCase(5)]
    [TestCase(6)]
    public void SingleCommittedDieShowsCorrectTopThroughoutSettle(int face)
    {
        using var s = new Scope();
        var roll = s.Attack(face);
        Assert.That(s.View.Apply(s.Anchor.transform, roll, 0), Is.True);
        Assert.That(s.View.VisibleCount, Is.EqualTo(1));
        s.AssertFace(0, face);
        Assert.That(s.View.TryGetDie(0, out var die, out _), Is.True);
        float high = die.localPosition.y;
        Assert.That(s.View.Apply(s.Anchor.transform, roll, 0.12), Is.True);
        s.AssertFace(0, face);
        Assert.That(die.localPosition.y, Is.LessThan(high));
        Assert.That(s.View.Apply(s.Anchor.transform, roll, 1), Is.True);
        s.AssertFace(0, face);
        Assert.That(die.localPosition.y, Is.EqualTo(PhysicalDicePresentation.DieSize * 0.5f + 0.012f)
            .Within(0.0001f));
        Assert.That(die.localPosition.x, Is.Zero);
        Assert.That(s.View.TryGetDie(1, out _, out _), Is.False);
    }

    [TestCase(GameplayEventType.NowOrNeverSucceeded, 4, 4)]
    [TestCase(GameplayEventType.NowOrNeverFailed, 2, 5)]
    public void TwoCommittedDiceShowExactSeparateFaces(GameplayEventType type, int first, int second)
    {
        using var s = new Scope();
        Assert.That(s.View.Apply(s.Anchor.transform, s.Double(type, first, second), 0), Is.True);
        Assert.That(s.View.VisibleCount, Is.EqualTo(2));
        s.AssertFace(0, first);
        s.AssertFace(1, second);
        s.View.TryGetDie(0, out var a, out _);
        s.View.TryGetDie(1, out var b, out _);
        Assert.That(b.localPosition.x - a.localPosition.x, Is.GreaterThan(PhysicalDicePresentation.DieSize));
    }

    [TestCase(GameplayEventType.AttackAttempted)]
    [TestCase(GameplayEventType.AttackCanceled)]
    public void PendingOrCanceledAttackHidesPreviousDice(GameplayEventType type)
    {
        using var s = new Scope();
        Assert.That(s.View.Apply(s.Anchor.transform, s.Attack(4), 0), Is.True);
        s.View.TryGetDie(0, out var die, out _);
        Assert.That(s.View.Apply(s.Anchor.transform, s.Attack(5, 2, type), 1), Is.False);
        Assert.That(s.View.VisibleCount, Is.Zero);
        Assert.That(die.gameObject.activeInHierarchy, Is.False);
    }

    [Test]
    public void ForcedMissWithoutRollDoesNotShowDice()
    {
        using var s = new Scope();
        s.View.Apply(s.Anchor.transform, s.Attack(4), 0);
        Assert.That(s.View.Apply(s.Anchor.transform, s.Attack(null, 2, GameplayEventType.AttackMissed), 1), Is.False);
        Assert.That(s.View.VisibleCount, Is.Zero);
        Assert.That(s.View.AppliedSequence, Is.Null);
    }

    [Test]
    public void RepeatedOutcomeDoesNotRestartOrRecreate()
    {
        using var s = new Scope();
        var roll = s.Attack(5);
        s.View.Apply(s.Anchor.transform, roll, 0);
        s.View.TryGetDie(0, out var die, out _);
        s.View.Apply(s.Anchor.transform, roll, 5);
        var position = die.localPosition;
        var rotation = die.localRotation;
        s.View.Apply(s.Anchor.transform, roll, 6);
        s.View.TryGetDie(0, out var repeated, out _);
        Assert.That(repeated, Is.SameAs(die));
        Assert.That(die.localPosition, Is.EqualTo(position));
        Assert.That(die.localRotation, Is.EqualTo(rotation));
        Assert.That(s.View.AppliedSequence, Is.EqualTo(1));
    }

    [Test]
    public void NewSequenceWithSameFaceRestartsSettleWithoutDuplication()
    {
        using var s = new Scope();
        var first = s.Attack(3);
        s.View.Apply(s.Anchor.transform, first, 0);
        s.View.Apply(s.Anchor.transform, first, 1);
        s.View.TryGetDie(0, out var die, out _);
        float settled = die.localPosition.y;
        s.View.Apply(s.Anchor.transform, s.Attack(3, 2), 2);
        s.View.TryGetDie(0, out var next, out _);
        Assert.That(next, Is.SameAs(die));
        Assert.That(next.localPosition.y, Is.GreaterThan(settled));
        Assert.That(s.View.AppliedSequence, Is.EqualTo(2));
    }

    [Test]
    public void DoubleToSingleHidesSecondModelAndCentersFirst()
    {
        using var s = new Scope();
        s.View.Apply(s.Anchor.transform, s.Double(GameplayEventType.NowOrNeverSucceeded, 6, 6), 0);
        s.View.TryGetDie(1, out var second, out _);
        s.View.Apply(s.Anchor.transform, s.Attack(2, 2), 1);
        s.View.TryGetDie(0, out var first, out _);
        Assert.That(s.View.VisibleCount, Is.EqualTo(1));
        Assert.That(first.localPosition.x, Is.Zero);
        Assert.That(second.gameObject.activeInHierarchy, Is.False);
    }

    [Test]
    public void AllFacesContainCorrectPipCountAndNoInputOrPhysics()
    {
        using var s = new Scope();
        var randomBefore = UnityEngine.Random.state;
        s.View.Apply(s.Anchor.transform, s.Attack(2), 0);
        s.View.TryGetDie(0, out var die, out _);
        for (int face = 1; face <= 6; face++)
        {
            var group = die.Find("Face " + face);
            Assert.That(group, Is.Not.Null);
            Assert.That(group.childCount, Is.EqualTo(face));
            Assert.That(PhysicalDicePresentation.FaceNormal(face) +
                PhysicalDicePresentation.FaceNormal(7 - face), Is.EqualTo(Vector3.zero));
        }
        Assert.That(die.GetComponentsInChildren<Collider>(true).Any(c => c.enabled), Is.False);
        Assert.That(die.GetComponentsInChildren<Rigidbody>(true), Is.Empty);
        Assert.That(UnityEngine.Random.state, Is.EqualTo(randomBefore));
    }

    [Test]
    public void RotatedAnchorStillUsesTableLocalUp()
    {
        using var s = new Scope();
        s.Anchor.transform.rotation = Quaternion.Euler(15f, 180f, 8f);
        s.View.Apply(s.Anchor.transform, s.Attack(6), 0);
        s.View.TryGetDie(0, out var die, out _);
        Assert.That(Vector3.Dot(die.TransformDirection(PhysicalDicePresentation.FaceNormal(6)),
            s.Anchor.transform.up), Is.GreaterThan(0.999f));
    }

    [Test]
    public void ClearRemovesOwnedModelsAndPreservesUnrelatedObjects()
    {
        using var s = new Scope();
        var unrelated = new GameObject("Other visual");
        unrelated.transform.SetParent(s.Anchor.transform, false);
        s.View.Apply(s.Anchor.transform, s.Attack(4), 0);
        s.View.Clear();
        Assert.That(s.View.VisibleCount, Is.Zero);
        Assert.That(s.View.AppliedSequence, Is.Null);
        Assert.That(s.Anchor.transform.childCount, Is.EqualTo(1));
        Assert.That(s.Anchor.transform.GetChild(0), Is.SameAs(unrelated.transform));
        s.View.Clear();
        Assert.That(s.View.Apply(s.Anchor.transform, s.Attack(2, 1, match: Guid.NewGuid()), 1), Is.True);
        s.AssertFace(0, 2);
    }

    [Test]
    public void InvalidAnchorOrClockHidesCurrentOutcome()
    {
        using var s = new Scope();
        var roll = s.Attack(4);
        s.View.Apply(s.Anchor.transform, roll, 0);
        Assert.That(s.View.Apply(null, roll, 1), Is.False);
        Assert.That(s.View.VisibleCount, Is.Zero);
        s.View.Apply(s.Anchor.transform, roll, 2);
        Assert.That(s.View.Apply(s.Anchor.transform, roll, double.NaN), Is.False);
        Assert.That(s.View.VisibleCount, Is.Zero);
    }

    [Test]
    public void CursorTimelineToDiceNeverReplaysOnGenerationChange()
    {
        using var s = new Scope();
        var cursor = new ReleaseSceneEventCursor();
        var lifetime = new PresentationLifetime();
        var timeline = new PhysicalResolutionTimeline();
        var token = lifetime.Begin(s.Match);
        var initial = new MatchHistorySnapshot(s.Match, Array.Empty<GameplayEvent>());
        timeline.Apply(token, cursor.Read(initial));
        var entry = new GameplayEvent(s.Match, 1, GameplayEventType.AttackLanded, 1, 1, 0, 1,
            new AttackGameplayEventPayload(1, 0, "attack", 99, 3, 4, 1));
        var history = new MatchHistorySnapshot(s.Match, new[] { entry });
        timeline.Apply(token, cursor.Read(history));
        Assert.That(s.View.Apply(s.Anchor.transform, timeline.LastRoll, 0), Is.True);
        s.AssertFace(0, 4);
        timeline.Apply(lifetime.Begin(s.Match), cursor.Read(history));
        Assert.That(s.View.Apply(s.Anchor.transform, timeline.LastRoll, 1), Is.False);
        Assert.That(s.View.VisibleCount, Is.Zero);
    }
}
#endif

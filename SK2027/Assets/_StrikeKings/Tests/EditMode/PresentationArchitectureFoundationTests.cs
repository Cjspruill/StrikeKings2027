using System;
using System.Collections.Generic;
using NUnit.Framework;
using StrikeKings.Presentation;

public sealed class PresentationArchitectureFoundationTests
{
    [Test]
    public void Zones_MatchApprovedContractNumbers()
    {
        var expected = new[]
        {
            PresentationZone.None, PresentationZone.PlayerHand, PresentationZone.OpponentHand,
            PresentationZone.PlayerFighter, PresentationZone.OpponentFighter,
            PresentationZone.DeckAndDiscard, PresentationZone.CentralBoard, PresentationZone.Dice,
            PresentationZone.ActiveEffects, PresentationZone.Reaction, PresentationZone.MatchInformation,
            PresentationZone.MatchHistory, PresentationZone.ActionControls, PresentationZone.Energy
        };
        Assert.That(Enum.GetValues(typeof(PresentationZone)), Is.EqualTo(expected));
        for (int i = 0; i < expected.Length; i++)
            Assert.That((int)expected[i], Is.EqualTo(i));
    }

    [Test]
    public void InteractionState_DefaultIsUnavailableAndApprovedStatesExist()
    {
        Assert.That(default(PresentationInteractionState), Is.EqualTo(PresentationInteractionState.Unavailable));
        CollectionAssert.AreEquivalent(
            new[] { PresentationInteractionState.Default, PresentationInteractionState.Selectable,
                PresentationInteractionState.Selected, PresentationInteractionState.Unavailable,
                PresentationInteractionState.Resolving, PresentationInteractionState.Reaction },
            Enum.GetValues(typeof(PresentationInteractionState)));
    }

    [TestCase(1)]
    [TestCase(int.MaxValue)]
    public void CardIdentity_PreservesValidValues(int instanceId)
    {
        var match = Guid.NewGuid();
        var card = new PresentationCardIdentity(match, instanceId);
        Assert.That(card.IsValid, Is.True);
        Assert.That(card.MatchId, Is.EqualTo(match));
        Assert.That(card.InstanceId, Is.EqualTo(instanceId));
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void CardIdentity_RejectsNonPositiveInstanceId(int instanceId)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new PresentationCardIdentity(Guid.NewGuid(), instanceId));
    }

    [Test]
    public void CardIdentity_RejectsEmptyMatchId()
    {
        Assert.Throws<ArgumentException>(() => new PresentationCardIdentity(Guid.Empty, 1));
    }

    [Test]
    public void CardIdentity_DefaultIsInvalid()
    {
        Assert.That(default(PresentationCardIdentity).IsValid, Is.False);
    }

    [Test]
    public void CardIdentity_EqualKeysResolveSameDictionaryEntry()
    {
        var match = Guid.NewGuid();
        var key = new PresentationCardIdentity(match, 7);
        var copy = new PresentationCardIdentity(match, 7);
        var registry = new Dictionary<PresentationCardIdentity, string> { [key] = "card" };

        Assert.That(key == copy, Is.True);
        Assert.That(key != copy, Is.False);
        Assert.That(key.Equals((object)copy), Is.True);
        Assert.That(key.GetHashCode(), Is.EqualTo(copy.GetHashCode()));
        Assert.That(registry[copy], Is.EqualTo("card"));
        Assert.That(key.Equals(null), Is.False);
        Assert.That(key.Equals("card"), Is.False);
    }

    [Test]
    public void CardIdentity_DifferentMatchesAndInstancesStayDistinct()
    {
        var one = Guid.NewGuid();
        var two = Guid.NewGuid();
        var first = new PresentationCardIdentity(one, 1);
        var second = new PresentationCardIdentity(one, 2);
        var rematch = new PresentationCardIdentity(two, 1);
        Assert.That(first != second, Is.True);
        Assert.That(first != rematch, Is.True);
        Assert.That(new HashSet<PresentationCardIdentity> { first, second, rematch }.Count, Is.EqualTo(3));
    }

    [Test]
    public void Lifetime_InitiallyInactiveAndRejectsNull()
    {
        var lifetime = new PresentationLifetime();
        Assert.That(lifetime.IsActive, Is.False);
        Assert.That(lifetime.Current, Is.Null);
        Assert.That(lifetime.IsCurrent(null), Is.False);
        Assert.That(lifetime.End(null), Is.False);
    }

    [Test]
    public void Lifetime_PreMatchBindingDoesNotInventMatchId()
    {
        var lifetime = new PresentationLifetime();
        var token = lifetime.Begin();
        Assert.That(token.MatchId, Is.Null);
        Assert.That(lifetime.IsActive, Is.True);
        Assert.That(lifetime.IsCurrent(token), Is.True);
    }

    [Test]
    public void Lifetime_MatchBindingPreservesIdentity()
    {
        var lifetime = new PresentationLifetime();
        var match = Guid.NewGuid();
        var token = lifetime.Begin(match);
        Assert.That(token.MatchId, Is.EqualTo(match));
        Assert.That(lifetime.Current, Is.SameAs(token));
    }

    [Test]
    public void Lifetime_RejectsEmptyMatchWithoutInvalidatingCurrent()
    {
        var lifetime = new PresentationLifetime();
        var current = lifetime.Begin();
        Assert.Throws<ArgumentException>(() => lifetime.Begin(Guid.Empty));
        Assert.That(lifetime.IsCurrent(current), Is.True);
    }

    [Test]
    public void Lifetime_RebindingSameMatchRevokesStaleToken()
    {
        var lifetime = new PresentationLifetime();
        var match = Guid.NewGuid();
        var old = lifetime.Begin(match);
        var current = lifetime.Begin(match);
        Assert.That(current, Is.Not.SameAs(old));
        Assert.That(lifetime.IsCurrent(old), Is.False);
        Assert.That(lifetime.End(old), Is.False);
        Assert.That(lifetime.IsCurrent(current), Is.True);
    }

    [Test]
    public void Lifetime_ForeignTokenCannotEndBinding()
    {
        var one = new PresentationLifetime();
        var two = new PresentationLifetime();
        var match = Guid.NewGuid();
        var current = one.Begin(match);
        var foreign = two.Begin(match);

        Assert.That(one.End(foreign), Is.False);
        Assert.That(one.IsCurrent(current), Is.True);
        Assert.That(two.IsCurrent(foreign), Is.True);
    }

    [Test]
    public void Lifetime_EndIsTokenScopedAndIdempotent()
    {
        var lifetime = new PresentationLifetime();
        var token = lifetime.Begin();
        Assert.That(lifetime.End(token), Is.True);
        Assert.That(lifetime.IsActive, Is.False);
        Assert.That(lifetime.End(token), Is.False);
        Assert.That(lifetime.IsCurrent(token), Is.False);
    }

    [Test]
    public void Lifetime_InvalidateAndRestartNeverRevivesOldToken()
    {
        var lifetime = new PresentationLifetime();
        var token = lifetime.Begin(Guid.NewGuid());
        lifetime.Invalidate();
        lifetime.Invalidate();
        Assert.That(lifetime.IsActive, Is.False);
        var next = lifetime.Begin();
        Assert.That(lifetime.IsCurrent(token), Is.False);
        Assert.That(lifetime.End(token), Is.False);
        Assert.That(lifetime.IsCurrent(next), Is.True);
    }

    [Test]
    public void Lifetime_PreMatchToMatchToRematchCreatesSeparateGenerations()
    {
        var lifetime = new PresentationLifetime();
        var binder = lifetime.Begin();
        var match = lifetime.Begin(Guid.NewGuid());
        var rematch = lifetime.Begin(Guid.NewGuid());

        Assert.That(lifetime.IsCurrent(binder), Is.False);
        Assert.That(lifetime.IsCurrent(match), Is.False);
        Assert.That(lifetime.IsCurrent(rematch), Is.True);
        Assert.That(rematch.MatchId, Is.Not.EqualTo(match.MatchId));
    }
}

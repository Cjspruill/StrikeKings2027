using System;
using NUnit.Framework;
using UnityEngine;
using StrikeKings.Core;

public sealed class AttackContextTests
{
    private AttackCardData attackDefinition;
    private EnergyCardData energyDefinition;

    private CardInstance firstCard;
    private CardInstance secondCard;

    private AttackSequenceSelection sequence;

    [SetUp]
    public void SetUp()
    {
        attackDefinition =
            ScriptableObject.CreateInstance<AttackCardData>();

        energyDefinition =
            ScriptableObject.CreateInstance<EnergyCardData>();

        firstCard = new CardInstance(
            10,
            4,
            attackDefinition);

        secondCard = new CardInstance(
            20,
            4,
            attackDefinition);

        sequence = new AttackSequenceSelection(
            new[]
            {
                new AttackSelection(
                    10,
                    AttackTier.Tier1),

                new AttackSelection(
                    20,
                    AttackTier.Tier3,
                    requestsTierSubstitution: true)
            });
    }

    [TearDown]
    public void TearDown()
    {
        UnityEngine.Object.DestroyImmediate(
            attackDefinition);

        UnityEngine.Object.DestroyImmediate(
            energyDefinition);
    }

    private AttackContext CreateContext(
        int attackerId = 4,
        int defenderId = 9,
        int turnNumber = 3,
        int roundNumber = 2,
        int sequenceId = 1,
        int attemptIndex = 0,
        CardInstance card = null,
        int? chainId = 1,
        bool isLinkedAttempt = false)
    {
        return new AttackContext(
            attackerId,
            defenderId,
            turnNumber,
            roundNumber,
            sequenceId,
            sequence,
            attemptIndex,
            card ?? firstCard,
            chainId,
            isLinkedAttempt);
    }

    [Test]
    public void Context_PreservesAttemptIdentity()
    {
        var context = CreateContext();

        Assert.AreEqual(4, context.AttackerId);
        Assert.AreEqual(9, context.DefenderId);

        Assert.AreEqual(3, context.TurnNumber);
        Assert.AreEqual(2, context.RoundNumber);

        Assert.AreEqual(1, context.SequenceId);
        Assert.AreEqual(1, context.ChainId);

        Assert.AreEqual(0, context.AttemptIndex);
        Assert.AreEqual(1, context.AttemptNumber);

        Assert.AreSame(sequence, context.Sequence);
        Assert.AreSame(firstCard, context.Card);

        Assert.AreSame(
            attackDefinition,
            context.Definition);

        Assert.AreEqual(
            AttackTier.Tier1,
            context.AssignedTier);

        Assert.IsTrue(context.IsFirstAttempt);
        Assert.IsFalse(context.IsLastAttempt);
        Assert.IsFalse(context.IsLinkedAttempt);
        Assert.IsTrue(context.HasChain);
    }

    [Test]
    public void Context_PreservesLinkedAttempt()
    {
        var context = CreateContext(
            attemptIndex: 1,
            card: secondCard,
            isLinkedAttempt: true);

        Assert.AreEqual(2, context.AttemptNumber);
        Assert.IsTrue(context.IsLinkedAttempt);
        Assert.IsTrue(context.IsLastAttempt);

        Assert.AreEqual(
            AttackTier.Tier3,
            context.AssignedTier);

        Assert.IsTrue(
            context.RequestsTierSubstitution);
    }

    [Test]
    public void Context_AllowsIndependentAttempt()
    {
        var context = CreateContext(
            attemptIndex: 1,
            card: secondCard,
            chainId: null);

        Assert.AreEqual(1, context.SequenceId);

        Assert.IsNull(context.ChainId);
        Assert.IsFalse(context.HasChain);
        Assert.IsFalse(context.IsLinkedAttempt);
    }

    [Test]
    public void Context_RejectsInvalidAttacker()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => CreateContext(attackerId: -1));
    }

    [TestCase(-1)]
    [TestCase(4)]
    public void Context_RejectsInvalidDefender(
        int defenderId)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => CreateContext(
                defenderId: defenderId));
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void Context_RejectsInvalidTurn(int turn)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => CreateContext(turnNumber: turn));
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void Context_RejectsInvalidRound(int round)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => CreateContext(roundNumber: round));
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void Context_RejectsInvalidSequenceId(int id)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => CreateContext(sequenceId: id));
    }

    [TestCase(-1)]
    [TestCase(2)]
    [TestCase(int.MaxValue)]
    public void Context_RejectsInvalidAttemptIndex(
        int index)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => CreateContext(attemptIndex: index));
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void Context_RejectsInvalidChainId(int id)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => CreateContext(chainId: id));
    }

    [Test]
    public void Context_FirstAttemptCannotBeLinked()
    {
        Assert.Throws<ArgumentException>(
            () => CreateContext(
                isLinkedAttempt: true));
    }

    [Test]
    public void Context_LinkedAttemptRequiresChain()
    {
        Assert.Throws<ArgumentException>(
            () => CreateContext(
                attemptIndex: 1,
                card: secondCard,
                chainId: null,
                isLinkedAttempt: true));
    }

    [Test]
    public void Context_RejectsNullSequence()
    {
        Assert.Throws<ArgumentNullException>(
            () => new AttackContext(
                4, 9, 3, 2, 1,
                null, 0, firstCard));
    }

    [Test]
    public void Context_RejectsNullCard()
    {
        Assert.Throws<ArgumentNullException>(
            () => new AttackContext(
                4, 9, 3, 2, 1,
                sequence, 0, null));
    }

    [Test]
    public void Context_RejectsMismatchedCardInstance()
    {
        Assert.Throws<ArgumentException>(
            () => CreateContext(card: secondCard));
    }

    [Test]
    public void Context_RejectsForeignCard()
    {
        var foreignCard = new CardInstance(
            10,
            9,
            attackDefinition);

        Assert.Throws<ArgumentException>(
            () => CreateContext(card: foreignCard));
    }

    [Test]
    public void Context_RejectsNonAttackCard()
    {
        var energyCard = new CardInstance(
            10,
            4,
            energyDefinition);

        Assert.Throws<ArgumentException>(
            () => CreateContext(card: energyCard));
    }

    [Test]
    public void Context_SupportsStandaloneAttack()
    {
        var standalone =
            new AttackSequenceSelection(
                new[]
                {
                    new AttackSelection(
                        10,
                        AttackTier.Tier1)
                });

        var context = new AttackContext(
            4, 9, 3, 2, 1,
            standalone, 0, firstCard);

        Assert.IsTrue(context.IsFirstAttempt);
        Assert.IsTrue(context.IsLastAttempt);
        Assert.IsFalse(context.IsLinkedAttempt);
    }
}
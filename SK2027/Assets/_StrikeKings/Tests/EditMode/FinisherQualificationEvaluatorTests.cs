using System;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public sealed class FinisherQualificationEvaluatorTests
{
    private AttackCardData finisherDefinition;
    private AttackCardData ordinaryDefinition;

    [SetUp]
    public void SetUp()
    {
        finisherDefinition =
            ScriptableObject.CreateInstance<AttackCardData>();

        ordinaryDefinition =
            ScriptableObject.CreateInstance<AttackCardData>();

        ConfigureDefinition(
            finisherDefinition,
            AttackTier.Tier3,
            FinisherType.Staggered);

        ConfigureDefinition(
            ordinaryDefinition,
            AttackTier.Tier1 |
            AttackTier.Tier2 |
            AttackTier.Tier3,
            FinisherType.None);
    }

    [TearDown]
    public void TearDown()
    {
        UnityEngine.Object.DestroyImmediate(
            finisherDefinition);

        UnityEngine.Object.DestroyImmediate(
            ordinaryDefinition);
    }

    private static void ConfigureDefinition(
        AttackCardData definition,
        AttackTier tiers,
        FinisherType finisher)
    {
        var serialized =
            new SerializedObject(definition);

        serialized.FindProperty("eligibleTiers")
            .intValue = (int)tiers;

        serialized.FindProperty("finisherType")
            .intValue = (int)finisher;

        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private (
        AttackChain Chain,
        AttackContext Context,
        AttackLinkEvaluation Link)
        BuildAttempt(
            AttackTier[] tiers,
            int attemptIndex,
            bool burnOutActive = false,
            bool stunnedActive = false,
            bool requestSubstitution = false,
            bool hasFinisher = true,
            AttackContactType firstContact =
                AttackContactType.Contact)
    {
        var selections =
            new AttackSelection[tiers.Length];

        for (int i = 0; i < tiers.Length; i++)
        {
            selections[i] = new AttackSelection(
                i + 1,
                tiers[i],
                i == attemptIndex && requestSubstitution);
        }

        var sequence =
            new AttackSequenceSelection(selections);

        var chain = new AttackChain(
            1, 2, 4, 9, 3, 2, sequence);

        for (int i = 0; i < attemptIndex; i++)
        {
            var previousLink =
                AttackLinkEvaluator.Evaluate(
                    chain,
                    burnOutActive);

            if (previousLink.ShouldCloseChain)
            {
                chain.TryEndChain();
            }

            Assert.IsTrue(
                chain.TryRecordAttempt(
                    i + 1,
                    i == 0
                        ? firstContact
                        : AttackContactType.Contact,
                    previousLink.IsLinked));
        }

        var link = AttackLinkEvaluator.Evaluate(
            chain,
            burnOutActive,
            stunnedActive);

        if (link.ShouldCloseChain)
        {
            chain.TryEndChain();
        }

        var card = new CardInstance(
            attemptIndex + 1,
            4,
            hasFinisher
                ? finisherDefinition
                : ordinaryDefinition);

        var context = new AttackContext(
            4, 9, 3, 2, 1,
            sequence,
            attemptIndex,
            card,
            chain.ActiveChainId,
            link.IsLinked);

        return (chain, context, link);
    }

    private static AttackTier[] StandardTiers()
    {
        return new[]
        {
            AttackTier.Tier1,
            AttackTier.Tier2,
            AttackTier.Tier3
        };
    }

    [TestCase(AttackContactType.Contact)]
    [TestCase(AttackContactType.Blocked)]
    public void CompleteStandardChain_Qualifies(
        AttackContactType contactType)
    {
        var attempt = BuildAttempt(
            StandardTiers(), 2);

        var result =
            FinisherQualificationEvaluator.Evaluate(
                attempt.Chain,
                attempt.Context,
                attempt.Link,
                contactType);

        Assert.IsTrue(result.IsQualified);

        Assert.AreEqual(
            FinisherQualificationOutcome.StandardQualified,
            result.Outcome);

        Assert.AreEqual(
            FinisherType.Staggered,
            result.Finisher);
    }

    [TestCase(AttackContactType.Contact)]
    [TestCase(AttackContactType.Blocked)]
    public void TwoCardStandardChain_DoesNotQualify(
        AttackContactType contactType)
    {
        var attempt = BuildAttempt(
            new[]
            {
                AttackTier.Tier2,
                AttackTier.Tier3
            },
            1);

        var result =
            FinisherQualificationEvaluator.Evaluate(
                attempt.Chain,
                attempt.Context,
                attempt.Link,
                contactType);

        Assert.IsFalse(result.IsQualified);

        Assert.AreEqual(
            FinisherQualificationOutcome.IncompleteStandardChain,
            result.Outcome);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void StandaloneFinisher_DoesNotQualify(
        bool burnOutActive)
    {
        var attempt = BuildAttempt(
            new[] { AttackTier.Tier3 },
            0,
            burnOutActive);

        var result =
            FinisherQualificationEvaluator.Evaluate(
                attempt.Chain,
                attempt.Context,
                attempt.Link,
                AttackContactType.Contact);

        Assert.IsFalse(result.IsQualified);

        Assert.AreEqual(
            FinisherQualificationOutcome.NoLink,
            result.Outcome);
    }

    [TestCase(AttackContactType.Miss)]
    [TestCase(AttackContactType.ForcedMiss)]
    public void MissedFinisher_DoesNotQualify(
        AttackContactType contactType)
    {
        var attempt = BuildAttempt(
            StandardTiers(), 2);

        var result =
            FinisherQualificationEvaluator.Evaluate(
                attempt.Chain,
                attempt.Context,
                attempt.Link,
                contactType);

        Assert.IsFalse(result.IsQualified);

        Assert.AreEqual(
            FinisherQualificationOutcome.NoContact,
            result.Outcome);
    }

    [TestCase(AttackContactType.Miss)]
    [TestCase(AttackContactType.ForcedMiss)]
    public void EarlierMiss_PreventsQualification(
        AttackContactType firstContact)
    {
        var attempt = BuildAttempt(
            StandardTiers(),
            2,
            burnOutActive: true,
            firstContact: firstContact);

        var result =
            FinisherQualificationEvaluator.Evaluate(
                attempt.Chain,
                attempt.Context,
                attempt.Link,
                AttackContactType.Contact);

        Assert.IsFalse(result.IsQualified);
        Assert.IsTrue(attempt.Chain.HasBrokenChain);
    }

    [TestCase(AttackTier.Tier1)]
    [TestCase(AttackTier.Tier2)]
    [TestCase(AttackTier.Tier3)]
    public void BurnOut_QualifiesAfterAnyContactedTier(
        AttackTier previousTier)
    {
        var attempt = BuildAttempt(
            new[]
            {
                previousTier,
                AttackTier.Tier3
            },
            1,
            burnOutActive: true);

        var result =
            FinisherQualificationEvaluator.Evaluate(
                attempt.Chain,
                attempt.Context,
                attempt.Link,
                AttackContactType.Contact);

        Assert.IsTrue(result.IsQualified);

        Assert.AreEqual(
            FinisherQualificationOutcome.BurnOutQualified,
            result.Outcome);
    }

    [Test]
    public void BurnOut_QualifiesBeforeFinalSequenceAttack()
    {
        var attempt = BuildAttempt(
            new[]
            {
                AttackTier.Tier1,
                AttackTier.Tier3,
                AttackTier.Tier1
            },
            1,
            burnOutActive: true);

        var result =
            FinisherQualificationEvaluator.Evaluate(
                attempt.Chain,
                attempt.Context,
                attempt.Link,
                AttackContactType.Contact);

        Assert.IsFalse(attempt.Context.IsLastAttempt);
        Assert.IsTrue(result.IsQualified);
    }

    [Test]
    public void OrdinaryAttack_HasNoFinisher()
    {
        var attempt = BuildAttempt(
            StandardTiers(),
            2,
            hasFinisher: false);

        var result =
            FinisherQualificationEvaluator.Evaluate(
                attempt.Chain,
                attempt.Context,
                attempt.Link,
                AttackContactType.Contact);

        Assert.AreEqual(
            FinisherQualificationOutcome.NoFinisher,
            result.Outcome);

        Assert.IsFalse(result.IsQualified);
    }

    [Test]
    public void Creature_AuthorizedSubstitutedFinisher_Qualifies()
    {
        var attempt = BuildAttempt(
            new[]
            {
                AttackTier.Tier1,
                AttackTier.Tier2
            },
            1,
            requestSubstitution: true);

        var result =
            FinisherQualificationEvaluator.Evaluate(
                attempt.Chain,
                attempt.Context,
                attempt.Link,
                AttackContactType.Contact,
                tierSubstitutionAuthorized: true);

        Assert.IsTrue(result.IsQualified);

        Assert.AreEqual(
            FinisherQualificationOutcome.CreatureQualified,
            result.Outcome);
    }

    [TestCase(true, false)]
    [TestCase(false, true)]
    [TestCase(false, false)]
    public void UnauthorizedSubstitution_DoesNotQualify(
        bool requested,
        bool authorized)
    {
        var attempt = BuildAttempt(
            new[]
            {
                AttackTier.Tier1,
                AttackTier.Tier2
            },
            1,
            requestSubstitution: requested);

        var result =
            FinisherQualificationEvaluator.Evaluate(
                attempt.Chain,
                attempt.Context,
                attempt.Link,
                AttackContactType.Contact,
                authorized);

        Assert.IsFalse(result.IsQualified);

        Assert.AreEqual(
            FinisherQualificationOutcome.UnauthorizedTier,
            result.Outcome);
    }

    [Test]
    public void Creature_NonFinalSubstitution_DoesNotQualify()
    {
        var attempt = BuildAttempt(
            StandardTiers(),
            1,
            requestSubstitution: true);

        var result =
            FinisherQualificationEvaluator.Evaluate(
                attempt.Chain,
                attempt.Context,
                attempt.Link,
                AttackContactType.Contact,
                tierSubstitutionAuthorized: true);

        Assert.IsFalse(result.IsQualified);
    }

    [Test]
    public void Creature_CannotQualifyStandaloneFinisher()
    {
        var attempt = BuildAttempt(
            new[] { AttackTier.Tier2 },
            0,
            requestSubstitution: true);

        var result =
            FinisherQualificationEvaluator.Evaluate(
                attempt.Chain,
                attempt.Context,
                attempt.Link,
                AttackContactType.Contact,
                tierSubstitutionAuthorized: true);

        Assert.IsFalse(result.IsQualified);
    }

    [Test]
    public void Stunned_PreventsFinisherQualification()
    {
        var attempt = BuildAttempt(
            StandardTiers(),
            2,
            burnOutActive: true,
            stunnedActive: true);

        var result =
            FinisherQualificationEvaluator.Evaluate(
                attempt.Chain,
                attempt.Context,
                attempt.Link,
                AttackContactType.Contact);

        Assert.IsFalse(result.IsQualified);
    }

    [Test]
    public void CompletedAttempt_RejectsStaleContext()
    {
        var attempt = BuildAttempt(
            StandardTiers(), 2);

        attempt.Chain.TryRecordAttempt(
            3,
            AttackContactType.Contact,
            true);

        var result =
            FinisherQualificationEvaluator.Evaluate(
                attempt.Chain,
                attempt.Context,
                attempt.Link,
                AttackContactType.Contact);

        Assert.AreEqual(
            FinisherQualificationOutcome.InvalidContext,
            result.Outcome);
    }

    [Test]
    public void ForeignChain_RejectsContext()
    {
        var first = BuildAttempt(
            StandardTiers(), 2);

        var second = BuildAttempt(
            StandardTiers(), 2);

        var result =
            FinisherQualificationEvaluator.Evaluate(
                second.Chain,
                first.Context,
                first.Link,
                AttackContactType.Contact);

        Assert.AreEqual(
            FinisherQualificationOutcome.InvalidContext,
            result.Outcome);
    }

    [TestCase(AttackContactType.None)]
    [TestCase((AttackContactType)99)]
    public void InvalidContact_IsRejected(
        AttackContactType contactType)
    {
        var attempt = BuildAttempt(
            StandardTiers(), 2);

        var result =
            FinisherQualificationEvaluator.Evaluate(
                attempt.Chain,
                attempt.Context,
                attempt.Link,
                contactType);

        Assert.AreEqual(
            FinisherQualificationOutcome.InvalidContact,
            result.Outcome);
    }

    [Test]
    public void Qualification_DoesNotMutateChain()
    {
        var attempt = BuildAttempt(
            StandardTiers(), 2);

        FinisherQualificationEvaluator.Evaluate(
            attempt.Chain,
            attempt.Context,
            attempt.Link,
            AttackContactType.Contact);

        Assert.AreEqual(
            2,
            attempt.Chain.ResolvedAttemptCount);

        Assert.AreEqual(
            2,
            attempt.Chain.ChainContactCount);

        Assert.IsTrue(attempt.Chain.IsActive);
        Assert.IsTrue(attempt.Chain.HasActiveChain);
    }

    [Test]
    public void NullArguments_AreRejected()
    {
        var attempt = BuildAttempt(
            StandardTiers(), 2);

        Assert.Throws<ArgumentNullException>(() =>
            FinisherQualificationEvaluator.Evaluate(
                null,
                attempt.Context,
                attempt.Link,
                AttackContactType.Contact));

        Assert.Throws<ArgumentNullException>(() =>
            FinisherQualificationEvaluator.Evaluate(
                attempt.Chain,
                null,
                attempt.Link,
                AttackContactType.Contact));
    }
}
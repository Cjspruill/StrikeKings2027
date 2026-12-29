using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;
using UnityEditor;
using UnityEngine;

public sealed class EffectResolverDazedTests
    : MatchFoundationIntegrationFixture
{
    private readonly List<EffectData> definitions =
        new List<EffectData>();

    [TearDown]
    public void DestroyEffectDefinitions()
    {
        foreach (EffectData definition in definitions)
        {
            UnityEngine.Object.DestroyImmediate(
                definition);
        }

        definitions.Clear();
    }

    private EffectData CreateFinisher(
        FinisherType finisher)
    {
        var definition =
            ScriptableObject.CreateInstance<EffectData>();

        var serialized =
            new SerializedObject(definition);

        serialized.FindProperty("finisherType")
            .intValue = (int)finisher;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        definitions.Add(definition);

        Assert.IsTrue(definition.IsValidDefinition);

        return definition;
    }

    private void WithAttackContext(
        Action<MatchController, PlayerState, PlayerState> action)
    {
        MatchController controller = StartMatch();

        MatchState match = controller.Match;

        PlayerState attacker = match.ActivePlayer;

        PlayerState defender =
            match.GetOpponent(attacker.PlayerId);

        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.EnergyPlacement));

        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.Attack));

        Assert.IsTrue(
            match.TryBeginResolution());

        try
        {
            match.RecordAttackCommitment(
                attacker.PlayerId);

            action(controller, attacker, defender);
        }
        finally
        {
            match.TryEndResolution();
        }
    }

    private static void SetHandSize(
        PlayerState player,
        int count)
    {
        CardTransferRequest[] requests =
            player.GetCardsInZone(CardZone.Hand)
                .Skip(count)
                .Select(card =>
                    new CardTransferRequest(
                        card.InstanceId,
                        CardZone.Hand,
                        CardZone.DiscardPile))
                .ToArray();

        if (requests.Length > 0)
        {
            Assert.IsTrue(
                player.ZoneManager.TryTransferCards(
                    requests));
        }

        Assert.AreEqual(count, player.HandCount);
    }

    private EffectResolutionResult ResolveDazed(
        EffectResolver resolver,
        PlayerState attacker,
        PlayerState defender)
    {
        return resolver.TryResolveDazedEffect(
            attacker.PlayerId,
            defender.PlayerId,
            CreateFinisher(FinisherType.Dazed),
            resolver.Match.TurnNumber,
            resolver.Match.RoundNumber);
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(5)]
    public void Dazed_DiscardsUpToTwoCards(
        int handSize)
    {
        WithAttackContext(
            (controller, attacker, defender) =>
            {
                SetHandSize(defender, handSize);

                int[] previousHand =
                    GetHandIds(defender);

                int[] attackerHand =
                    GetHandIds(attacker);

                int previousDiscard =
                    defender.DiscardCount;

                EffectResolver resolver =
                    EffectResolver.CreateForMatch(
                        controller);

                EffectResolutionResult result =
                    ResolveDazed(
                        resolver,
                        attacker,
                        defender);

                int expectedCount =
                    Math.Min(2, handSize);

                Assert.IsTrue(result.Success);

                Assert.IsTrue(
                    result.HasCommittedActivation);

                Assert.IsNull(result.Instance);

                Assert.IsNull(
                    defender.Effects.ActiveFinisher);

                Assert.AreEqual(
                    expectedCount,
                    result.CardTransferResult.AffectedCount);

                Assert.AreEqual(
                    handSize - expectedCount,
                    defender.HandCount);

                Assert.AreEqual(
                    previousDiscard + expectedCount,
                    defender.DiscardCount);

                int[] discardedIds =
                    result.CardTransferResult.AffectedCards
                        .Select(card => card.InstanceId)
                        .ToArray();

                CollectionAssert.AllItemsAreUnique(
                    discardedIds);

                CollectionAssert.IsSubsetOf(
                    discardedIds,
                    previousHand);

                CollectionAssert.AreEqual(
                    attackerHand,
                    GetHandIds(attacker));

                foreach (int id in discardedIds)
                {
                    Assert.AreEqual(
                        CardZone.DiscardPile,
                        controller.ZoneManager.GetZone(id));
                }

                AssertCardRegistryIntegrity(controller);
            });
    }

    [TestCase(CardType.Attack)]
    [TestCase(CardType.Energy)]
    [TestCase(CardType.Special)]
    [TestCase(CardType.NowOrNever)]
    public void Dazed_AcceptsEveryCardType(
        CardType cardType)
    {
        WithAttackContext(
            (controller, attacker, defender) =>
            {
                CardInstance selected =
                    defender.GetCardsInZone(CardZone.Hand)
                        .Concat(
                            defender.GetCardsInZone(
                                CardZone.DrawPile))
                        .First(card =>
                            card.CardType == cardType);

                CardZone selectedZone =
                    controller.ZoneManager.GetZone(
                        selected.InstanceId);

                var requests =
                    defender.GetCardsInZone(CardZone.Hand)
                        .Where(card =>
                            card.InstanceId !=
                            selected.InstanceId)
                        .Select(card =>
                            new CardTransferRequest(
                                card.InstanceId,
                                CardZone.Hand,
                                CardZone.DiscardPile))
                        .ToList();

                if (selectedZone != CardZone.Hand)
                {
                    requests.Add(
                        new CardTransferRequest(
                            selected.InstanceId,
                            selectedZone,
                            CardZone.Hand));
                }

                Assert.IsTrue(
                    controller.ZoneManager
                        .TryTransferCards(requests));

                Assert.AreEqual(
                    1,
                    defender.HandCount);

                EffectResolver resolver =
                    EffectResolver.CreateForMatch(
                        controller);

                EffectResolutionResult result =
                    ResolveDazed(
                        resolver,
                        attacker,
                        defender);

                Assert.IsTrue(result.Success);

                Assert.AreEqual(
                    1,
                    result.CardTransferResult.AffectedCount);

                Assert.AreSame(
                    selected,
                    result.CardTransferResult.AffectedCards[0]);

                Assert.AreEqual(
                    CardZone.DiscardPile,
                    controller.ZoneManager.GetZone(
                        selected.InstanceId));
            });
    }

    [Test]
    public void Dazed_UsesExistingGameplayRandomStream()
    {
        WithAttackContext(
            (controller, attacker, defender) =>
            {
                var expectedRandom =
                    new RandomService(
                        controller.Settings.Seed);

                // Simulate gameplay randomness already consumed.
                Assert.AreEqual(
                    expectedRandom.NextGameplay(0, 1000),
                    controller.Randomness.NextGameplay(0, 1000));

                var candidates =
                    GetHandIds(defender).ToList();

                var expectedIds =
                    new List<int>();

                for (int i = 0; i < 2; i++)
                {
                    int index =
                        expectedRandom.NextGameplay(
                            0,
                            candidates.Count);

                    expectedIds.Add(candidates[index]);

                    candidates.RemoveAt(index);
                }

                EffectResolver resolver =
                    EffectResolver.CreateForMatch(
                        controller);

                EffectResolutionResult result =
                    ResolveDazed(
                        resolver,
                        attacker,
                        defender);

                Assert.IsTrue(result.Success);

                CollectionAssert.AreEqual(
                    expectedIds,
                    result.CardTransferResult.AffectedCards
                        .Select(card => card.InstanceId)
                        .ToArray());

                Assert.AreEqual(
                    expectedRandom.NextGameplay(0, 1000),
                    controller.Randomness.NextGameplay(0, 1000));
            });
    }

    [Test]
    public void Dazed_EmptyHand_ReplacesPreviousFinisher()
    {
        WithAttackContext(
            (controller, attacker, defender) =>
            {
                SetHandSize(defender, 0);

                EffectResolver resolver =
                    EffectResolver.CreateForMatch(
                        controller);

                EffectResolutionResult previous =
                    resolver.TryResolvePersistentEffect(
                        attacker.PlayerId,
                        defender.PlayerId,
                        CreateFinisher(FinisherType.Confused),
                        controller.TurnNumber,
                        controller.RoundNumber);

                Assert.IsTrue(previous.Success);

                EffectResolutionResult result =
                    ResolveDazed(
                        resolver,
                        attacker,
                        defender);

                Assert.IsTrue(result.Success);

                Assert.AreEqual(
                    EffectSlotChangeOutcome.Replaced,
                    result.SlotOutcome);

                Assert.IsTrue(
                    previous.Instance.IsExpired);

                Assert.IsNull(
                    defender.Effects.ActiveFinisher);

                Assert.AreEqual(
                    0,
                    result.CardTransferResult.AffectedCount);

                var expectedRandom =
                    new RandomService(
                        controller.Settings.Seed);

                Assert.AreEqual(
                    expectedRandom.NextGameplay(0, 1000),
                    controller.Randomness.NextGameplay(0, 1000));
            });
    }

    [Test]
    public void Dazed_StaleContext_IsRejected()
    {
        WithAttackContext(
            (controller, attacker, defender) =>
            {
                int[] previousHand =
                    GetHandIds(defender);

                EffectResolver resolver =
                    EffectResolver.CreateForMatch(
                        controller);

                EffectResolutionResult result =
                    resolver.TryResolveDazedEffect(
                        attacker.PlayerId,
                        defender.PlayerId,
                        CreateFinisher(FinisherType.Dazed),
                        controller.TurnNumber + 1,
                        controller.RoundNumber);

                Assert.AreEqual(
                    EffectResolutionOutcome.StaleContext,
                    result.Outcome);

                Assert.IsFalse(
                    result.HasCommittedActivation);

                CollectionAssert.AreEqual(
                    previousHand,
                    GetHandIds(defender));
            });
    }

    [Test]
    public void Dazed_MissingRandomService_IsRejected()
    {
        WithAttackContext(
            (controller, attacker, defender) =>
            {
                int[] previousHand =
                    GetHandIds(defender);

                var resolver =
                    new EffectResolver(
                        controller.Match,
                        controller.Attacks);

                EffectResolutionResult result =
                    ResolveDazed(
                        resolver,
                        attacker,
                        defender);

                Assert.AreEqual(
                    EffectResolutionOutcome
                        .InvalidActivationContext,
                    result.Outcome);

                Assert.IsFalse(
                    result.HasCommittedActivation);

                CollectionAssert.AreEqual(
                    previousHand,
                    GetHandIds(defender));
            });
    }

    [Test]
    public void Dazed_RejectedCommit_PreservesCardsAndRandomness()
    {
        WithAttackContext(
            (controller, attacker, defender) =>
            {
                int[] previousHand =
                    GetHandIds(defender);

                var expectedRandom =
                    new RandomService(
                        controller.Settings.Seed);

                EffectCardTransferResult result =
                    defender.CardOperations
                        .TryResolveDazedDiscard(
                            controller.Randomness,
                            () => false);

                Assert.IsFalse(result.Success);

                Assert.AreEqual(
                    PlayerCardOperationOutcome
                        .TransactionRejected,
                    result.Outcome);

                CollectionAssert.AreEqual(
                    previousHand,
                    GetHandIds(defender));

                Assert.AreEqual(
                    expectedRandom.NextGameplay(0, 1000),
                    controller.Randomness.NextGameplay(0, 1000));
            });
    }
}
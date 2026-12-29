using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using StrikeKings.Core;

public class EffectResolverRetrievalTests :
    MatchFoundationIntegrationFixture
{
    private readonly List<EffectData> definitions =
        new List<EffectData>();

    [TearDown]
    public void DestroyEffectDefinitions()
    {
        foreach (EffectData definition in definitions)
        {
            if (definition != null)
                UnityEngine.Object.DestroyImmediate(
                    definition);
        }

        definitions.Clear();
    }

    private EffectData CreateSpecialDefinition(
        SpecialType special,
        FightOrFlightChoice choice =
            FightOrFlightChoice.None)
    {
        EffectData definition =
            ScriptableObject.CreateInstance<EffectData>();

        definitions.Add(definition);

        SetField(definition, "specialType", special);
        SetField(definition, "fightOrFlightChoice", choice);

        return definition;
    }

    private static void SetField(
        EffectData definition,
        string name,
        object value)
    {
        FieldInfo field = typeof(EffectData).GetField(
            name,
            BindingFlags.Instance |
            BindingFlags.NonPublic);

        Assert.IsNotNull(field);

        field.SetValue(definition, value);
    }

    private MatchState StartAttackPhase()
    {
        MatchState match = StartMatch().Match;

        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.EnergyPlacement));

        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.Attack));

        return match;
    }

    private CardInstance RegisterDiscard(
        PlayerState player,
        int instanceId,
        CardType type = CardType.Energy)
    {
        CardData definition =
            CreateDefinition(
                type,
                $"test_flight_{instanceId}");

        var card = new CardInstance(
            instanceId,
            player.PlayerId,
            definition);

        player.ZoneManager.RegisterCard(
            card,
            CardZone.DiscardPile);

        return card;
    }

    private EffectResolutionResult ResolveFlight(
        EffectResolver resolver)
    {
        int id = resolver.Match.ActivePlayer.PlayerId;

        return resolver.TryResolveFlightEffect(
            id,
            id,
            CreateSpecialDefinition(
                SpecialType.FightOrFlight,
                FightOrFlightChoice.Flight),
            resolver.Match.TurnNumber,
            resolver.Match.RoundNumber);
    }

    [TestCase(1, 1)]
    [TestCase(2, 2)]
    [TestCase(4, 2)]
    public void Flight_RetrievesUpToTwoEnergyCards(
        int available,
        int expected)
    {
        MatchState match = StartMatch().Match;

        var resolver = new EffectResolver(match);

        PlayerState player = match.ActivePlayer;

        for (int i = 0; i < available; i++)
        {
            RegisterDiscard(player, 10001 + i);
        }

        int handBefore = player.HandCount;

        int energyBefore =
            player.Energy.AvailableEnergy;

        EffectResolutionResult result =
            ResolveFlight(resolver);

        Assert.IsTrue(result.Success);

        Assert.IsTrue(
            result.HasCommittedActivation);

        Assert.IsNull(result.Instance);

        Assert.AreEqual(
            expected,
            result.CardTransferResult.AffectedCount);

        Assert.AreEqual(
            handBefore + expected,
            player.HandCount);

        Assert.AreEqual(
            available - expected,
            player.DiscardCount);

        Assert.AreEqual(
            energyBefore,
            player.Energy.AvailableEnergy);

        Assert.IsNull(player.Effects.ActiveSpecial);

        for (int i = 0; i < expected; i++)
        {
            Assert.AreEqual(
                10001 + i,
                result.CardTransferResult
                    .AffectedCards[i].InstanceId);

            Assert.AreEqual(
                CardZone.Hand,
                match.ZoneManager.GetZone(
                    10001 + i));
        }
    }

    [Test]
    public void Flight_WithoutEligibleEnergy_PreservesExistingEffect()
    {
        MatchState match = StartAttackPhase();

        var resolver = new EffectResolver(match);

        PlayerState player = match.ActivePlayer;

        int id = player.PlayerId;

        EffectResolutionResult previous =
            resolver.TryResolvePersistentEffect(
                id,
                id,
                CreateSpecialDefinition(SpecialType.Flow),
                match.TurnNumber,
                match.RoundNumber);

        Assert.IsTrue(previous.Success);

        RegisterDiscard(
            player,
            10001,
            CardType.Attack);

        EffectResolutionResult result =
            ResolveFlight(resolver);

        Assert.AreEqual(
            EffectResolutionOutcome.CardOperationRejected,
            result.Outcome);

        Assert.AreEqual(
            PlayerCardOperationOutcome.CardsUnavailable,
            result.CardTransferResult.Outcome);

        Assert.IsFalse(result.HasCommittedActivation);

        Assert.AreSame(
            previous.Instance,
            player.Effects.ActiveSpecial);

        Assert.IsTrue(previous.Instance.IsActive);
    }

    [Test]
    public void Flight_IgnoresForeignAndNonEnergyCards()
    {
        MatchState match = StartMatch().Match;

        var resolver = new EffectResolver(match);

        PlayerState player = match.ActivePlayer;

        PlayerState opponent =
            match.GetOpponent(player.PlayerId);

        CardInstance ownedEnergy =
            RegisterDiscard(player, 10001);

        CardInstance ownedAttack =
            RegisterDiscard(
                player, 10002, CardType.Attack);

        CardInstance foreignEnergy =
            RegisterDiscard(opponent, 10003);

        EffectResolutionResult result =
            ResolveFlight(resolver);

        Assert.IsTrue(result.Success);

        Assert.AreEqual(
            1, result.CardTransferResult.AffectedCount);

        Assert.AreSame(
            ownedEnergy,
            result.CardTransferResult.AffectedCards[0]);

        Assert.AreEqual(
            CardZone.DiscardPile,
            match.ZoneManager.GetZone(
                ownedAttack.InstanceId));

        Assert.AreEqual(
            CardZone.DiscardPile,
            match.ZoneManager.GetZone(
                foreignEnergy.InstanceId));
    }

    [Test]
    public void Flight_ReplacesPriorEffectBeforeNotification()
    {
        MatchState match = StartAttackPhase();

        var resolver = new EffectResolver(match);

        PlayerState player = match.ActivePlayer;

        int id = player.PlayerId;

        EffectResolutionResult previous =
            resolver.TryResolvePersistentEffect(
                id,
                id,
                CreateSpecialDefinition(SpecialType.Flow),
                match.TurnNumber,
                match.RoundNumber);

        Assert.IsTrue(previous.Success);

        RegisterDiscard(player, 10001);
        RegisterDiscard(player, 10002);

        bool observedReplacement = false;

        match.ZoneManager.OnTransactionCommitted += _ =>
        {
            observedReplacement =
                previous.Instance.IsExpired &&
                player.Effects.ActiveSpecial == null;
        };

        EffectResolutionResult result =
            ResolveFlight(resolver);

        Assert.IsTrue(result.Success);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Replaced,
            result.SlotOutcome);

        Assert.IsTrue(observedReplacement);
    }

    [Test]
    public void Flight_DoesNotConsumeCyrusAbility()
    {
        MatchState match = StartMatch(
            fighterOne: "Cyrus",
            fighterTwo: "Cyrus").Match;

        var resolver = new EffectResolver(match);

        PlayerState player = match.ActivePlayer;

        RegisterDiscard(player, 10001);
        RegisterDiscard(player, 10002);

        int abilityUsesBefore =
            player.Fighter.TurnAbilityUses;

        EffectResolutionResult result =
            ResolveFlight(resolver);

        Assert.IsTrue(result.Success);

        Assert.AreEqual(
            2, result.CardTransferResult.AffectedCount);

        Assert.AreEqual(
            abilityUsesBefore,
            player.Fighter.TurnAbilityUses);
    }

    [Test]
    public void FightChoice_IsRejectedByFlightResolver()
    {
        MatchState match = StartMatch().Match;

        var resolver = new EffectResolver(match);

        int id = match.ActivePlayer.PlayerId;

        EffectResolutionResult result =
            resolver.TryResolveFlightEffect(
                id,
                id,
                CreateSpecialDefinition(
                    SpecialType.FightOrFlight,
                    FightOrFlightChoice.Fight),
                match.TurnNumber,
                match.RoundNumber);

        Assert.AreEqual(
            EffectResolutionOutcome
                .RequiresSpecializedResolution,
            result.Outcome);
    }

    [Test]
    public void StaleContext_IsRejected()
    {
        MatchState match = StartMatch().Match;

        var resolver = new EffectResolver(match);

        int id = match.ActivePlayer.PlayerId;

        EffectResolutionResult result =
            resolver.TryResolveFlightEffect(
                id,
                id,
                CreateSpecialDefinition(
                    SpecialType.FightOrFlight,
                    FightOrFlightChoice.Flight),
                match.TurnNumber + 1,
                match.RoundNumber);

        Assert.AreEqual(
            EffectResolutionOutcome.StaleContext,
            result.Outcome);
    }

    [Test]
    public void RejectedCommitment_DoesNotRetrieveCards()
    {
        PlayerState player =
            StartMatch().Match.ActivePlayer;

        CardInstance card =
            RegisterDiscard(player, 10001);

        int handBefore = player.HandCount;

        EffectCardTransferResult result =
            player.CardOperations
                .TryResolveFlightRetrieval(
                    () => false);

        Assert.IsFalse(result.Success);

        Assert.AreEqual(0, result.AffectedCount);

        Assert.AreEqual(
            handBefore, player.HandCount);

        Assert.AreEqual(
            CardZone.DiscardPile,
            player.ZoneManager.GetZone(
                card.InstanceId));
    }

    [Test]
    public void ReentrantFlight_IsRejected()
    {
        MatchState match = StartMatch().Match;

        var resolver = new EffectResolver(match);

        PlayerState player = match.ActivePlayer;

        RegisterDiscard(player, 10001);
        RegisterDiscard(player, 10002);
        RegisterDiscard(player, 10003);

        EffectResolutionResult nested = default;

        match.ZoneManager.OnTransactionCommitted += _ =>
        {
            nested = ResolveFlight(resolver);
        };

        EffectResolutionResult result =
            ResolveFlight(resolver);

        Assert.IsTrue(result.Success);

        Assert.AreEqual(
            EffectResolutionOutcome.ResolutionInProgress,
            nested.Outcome);

        Assert.AreEqual(1, player.DiscardCount);

        Assert.IsFalse(
            resolver.IsResolvingCardEffect);
    }

    [Test]
    public void ResourceNotification_RejectsFlightBeforeCommitment()
    {
        MatchState match = StartMatch().Match;

        var resolver = new EffectResolver(match);

        PlayerState player = match.ActivePlayer;

        RegisterDiscard(player, 10001);

        EffectResolutionResult nested = default;

        player.ResourceResolver
            .OnResourceTransactionCommitted += _ =>
            {
                nested = ResolveFlight(resolver);
            };

        player.ResourceResolver.TryRestoreDurability(1);

        Assert.AreEqual(
            EffectResolutionOutcome.CardOperationRejected,
            nested.Outcome);

        Assert.IsFalse(nested.HasCommittedActivation);

        Assert.AreEqual(1, player.DiscardCount);
    }
}
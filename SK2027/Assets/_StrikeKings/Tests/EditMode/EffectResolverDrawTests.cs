using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using StrikeKings.Core;

public class EffectResolverDrawTests :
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
                Object.DestroyImmediate(definition);
        }

        definitions.Clear();
    }

    private EffectData CreateSpecialDefinition(
        SpecialType special)
    {
        EffectData definition =
            ScriptableObject.CreateInstance<EffectData>();

        definitions.Add(definition);

        FieldInfo field = typeof(EffectData).GetField(
            "specialType",
            BindingFlags.Instance |
            BindingFlags.NonPublic);

        Assert.IsNotNull(field);

        field.SetValue(definition, special);

        return definition;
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

    private EffectResolutionResult ResolveDigDeep(
        EffectResolver resolver)
    {
        int playerId =
            resolver.Match.ActivePlayer.PlayerId;

        return resolver.TryResolveDrawEffect(
            playerId,
            playerId,
            CreateSpecialDefinition(SpecialType.DigDeep),
            resolver.Match.TurnNumber,
            resolver.Match.RoundNumber);
    }

    private void MoveDeckCards(
        PlayerState player,
        CardZone destination,
        int leaveInDeck = 0)
    {
        int[] ids = GetOrderedDeckIds(player);

        var requests =
            new List<CardTransferRequest>();

        for (int i = leaveInDeck; i < ids.Length; i++)
        {
            requests.Add(
                new CardTransferRequest(
                    ids[i],
                    CardZone.DrawPile,
                    destination));
        }

        if (requests.Count > 0)
        {
            Assert.IsTrue(
                player.ZoneManager.TryTransferCards(
                    requests));
        }
    }

    [Test]
    public void DigDeep_DrawsThreeWithoutHandLimit()
    {
        MatchState match = StartMatch().Match;

        var resolver = new EffectResolver(match);

        PlayerState player = match.ActivePlayer;

        int handBefore = player.HandCount;

        int deckBefore = player.DeckCount;

        EffectResolutionResult result =
            ResolveDigDeep(resolver);

        Assert.IsTrue(result.Success);

        Assert.IsTrue(result.HasCommittedActivation);

        Assert.AreEqual(
            3, result.DrawResult.DrawnCount);

        Assert.AreEqual(
            handBefore + 3,
            player.HandCount);

        Assert.AreEqual(
            deckBefore - 3,
            player.DeckCount);

        Assert.IsTrue(
            player.HandCount > player.HandLimit);

        Assert.IsNull(player.Effects.ActiveSpecial);
    }

    [Test]
    public void DigDeep_ReplacesExistingSpecial()
    {
        MatchState match = StartAttackPhase();

        var resolver = new EffectResolver(match);

        PlayerState player = match.ActivePlayer;

        int id = player.PlayerId;

        EffectResolutionResult previous =
            resolver.TryResolvePersistentEffect(
                id,
                id,
                CreateSpecialDefinition(
                    SpecialType.Flow),
                match.TurnNumber,
                match.RoundNumber);

        Assert.IsTrue(previous.Success);

        EffectResolutionResult result =
            ResolveDigDeep(resolver);

        Assert.IsTrue(result.Success);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Replaced,
            result.SlotOutcome);

        Assert.IsTrue(previous.Instance.IsExpired);

        Assert.IsNull(player.Effects.ActiveSpecial);
    }

    [Test]
    public void EmptyDeck_UsesNormalRefreshRules()
    {
        MatchState match = StartMatch().Match;

        var resolver = new EffectResolver(match);

        PlayerState player = match.ActivePlayer;

        MoveDeckCards(
            player, CardZone.DiscardPile);

        EffectResolutionResult result =
            ResolveDigDeep(resolver);

        Assert.IsTrue(result.Success);

        Assert.AreEqual(
            3, result.DrawResult.DrawnCount);

        Assert.AreEqual(
            1, result.DrawResult.RefreshCount);

        Assert.AreEqual(
            5, result.DrawResult.DurabilityLost);
    }

    [Test]
    public void ImpossibleDraw_StopsAfterPartialOutcome()
    {
        MatchState match = StartMatch().Match;

        var resolver = new EffectResolver(match);

        PlayerState player = match.ActivePlayer;

        MoveDeckCards(
            player,
            CardZone.Hand,
            leaveInDeck: 1);

        EffectResolutionResult result =
            ResolveDigDeep(resolver);

        Assert.IsTrue(result.Success);

        Assert.IsTrue(result.HasCommittedActivation);

        Assert.AreEqual(
            1, result.DrawResult.DrawnCount);

        Assert.AreEqual(
            2, result.DrawResult.RemainingCount);

        Assert.AreEqual(
            5, result.DrawResult.DurabilityLost);

        Assert.IsFalse(
            result.RequiresDeckExhaustionVictory);
    }

    [Test]
    public void LethalRefresh_ReportsDeckExhaustionVictory()
    {
        MatchState match = StartMatch().Match;

        var resolver = new EffectResolver(match);

        PlayerState player = match.ActivePlayer;

        MoveDeckCards(
            player, CardZone.Hand);

        player.ResourceResolver.TryApplyDamage(
            player.Durability.CurrentDurability - 5);

        EffectResolutionResult result =
            ResolveDigDeep(resolver);

        Assert.IsTrue(result.Success);

        Assert.IsTrue(result.HasCommittedActivation);

        Assert.IsTrue(
            result.RequiresDeckExhaustionVictory);

        Assert.IsTrue(player.IsDefeated);

        Assert.AreEqual(
            0, result.DrawResult.DrawnCount);

        Assert.AreEqual(
            5, result.DrawResult.DurabilityLost);
    }

    [Test]
    public void OpponentTurn_DigDeepIsRejected()
    {
        MatchState match = StartMatch().Match;

        var resolver = new EffectResolver(match);

        PlayerState opponent =
            match.GetOpponent(
                match.ActivePlayer.PlayerId);

        EffectResolutionResult result =
            resolver.TryResolveDrawEffect(
                opponent.PlayerId,
                opponent.PlayerId,
                CreateSpecialDefinition(
                    SpecialType.DigDeep),
                match.TurnNumber,
                match.RoundNumber);

        Assert.AreEqual(
            EffectResolutionOutcome
                .InvalidActivationContext,
            result.Outcome);

        Assert.IsFalse(result.HasCommittedActivation);
    }

    [Test]
    public void UnsupportedEffect_IsRejected()
    {
        MatchState match = StartMatch().Match;

        var resolver = new EffectResolver(match);

        int id = match.ActivePlayer.PlayerId;

        EffectResolutionResult result =
            resolver.TryResolveDrawEffect(
                id,
                id,
                CreateSpecialDefinition(SpecialType.Flow),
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
            resolver.TryResolveDrawEffect(
                id,
                id,
                CreateSpecialDefinition(
                    SpecialType.DigDeep),
                match.TurnNumber + 1,
                match.RoundNumber);

        Assert.AreEqual(
            EffectResolutionOutcome.StaleContext,
            result.Outcome);
    }

    [Test]
    public void RejectedCommitment_DoesNotDrawCards()
    {
        PlayerState player =
            StartMatch().Match.ActivePlayer;

        int handBefore = player.HandCount;

        int deckBefore = player.DeckCount;

        DrawSequenceResult result =
            player.CardOperations.TryResolveEffectDraw(
                3,
                () => false);

        Assert.IsTrue(result.TransactionRejected);

        Assert.AreEqual(0, result.DrawnCount);

        Assert.AreEqual(
            handBefore, player.HandCount);

        Assert.AreEqual(
            deckBefore, player.DeckCount);
    }

    [Test]
    public void ResourceNotification_RejectsDigDeep()
    {
        MatchState match = StartAttackPhase();

        var resolver = new EffectResolver(match);

        PlayerState player = match.ActivePlayer;

        int id = player.PlayerId;

        EffectResolutionResult existing =
            resolver.TryResolvePersistentEffect(
                id,
                id,
                CreateSpecialDefinition(
                    SpecialType.Flow),
                match.TurnNumber,
                match.RoundNumber);

        Assert.IsTrue(existing.Success);

        EffectResolutionResult nested = default;

        player.ResourceResolver
            .OnResourceTransactionCommitted += _ =>
            {
                nested = ResolveDigDeep(resolver);
            };

        player.ResourceResolver.TryRestoreDurability(1);

        Assert.AreEqual(
            EffectResolutionOutcome.CardOperationRejected,
            nested.Outcome);

        Assert.IsFalse(
            nested.HasCommittedActivation);

        Assert.AreSame(
            existing.Instance,
            player.Effects.ActiveSpecial);
    }

    [Test]
    public void CardNotification_RejectsReentrantEffectResolution()
    {
        MatchState match = StartMatch().Match;

        var resolver = new EffectResolver(match);

        PlayerState player = match.ActivePlayer;

        EffectResolutionResult nested = default;

        player.ZoneManager.OnTransactionCommitted += _ =>
        {
            nested = resolver.TryResolveResourceEffect(
                player.PlayerId,
                player.PlayerId,
                CreateSpecialDefinition(
                    SpecialType.SecondWind),
                match.TurnNumber,
                match.RoundNumber);
        };

        EffectResolutionResult result =
            ResolveDigDeep(resolver);

        Assert.IsTrue(result.Success);

        Assert.AreEqual(
            EffectResolutionOutcome.ResolutionInProgress,
            nested.Outcome);

        Assert.IsFalse(
            resolver.IsResolvingCardEffect);
    }
}
using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using StrikeKings.Core;

public class EffectResolverResourceTests :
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

    private EffectData CreateEffectDefinition(
        SpecialType special = SpecialType.None,
        FinisherType finisher = FinisherType.None)
    {
        EffectData definition =
            ScriptableObject.CreateInstance<EffectData>();

        definitions.Add(definition);

        SetField(definition, "specialType", special);
        SetField(definition, "finisherType", finisher);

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

    private EffectResolutionResult ResolveSpecial(
        EffectResolver resolver,
        SpecialType special)
    {
        int playerId =
            resolver.Match.ActivePlayer.PlayerId;

        return resolver.TryResolveResourceEffect(
            playerId,
            playerId,
            CreateEffectDefinition(special: special),
            resolver.Match.TurnNumber,
            resolver.Match.RoundNumber);
    }

    [TestCase(0, 0)]
    [TestCase(3, 3)]
    [TestCase(8, 5)]
    public void SecondWind_RestoresUpToFiveDurability(
        int missingDurability,
        int expectedRecovery)
    {
        MatchState match = StartMatch().Match;

        var resolver = new EffectResolver(match);

        PlayerState player = match.ActivePlayer;

        player.ResourceResolver.TryApplyDamage(
            missingDurability);

        int before =
            player.Durability.CurrentDurability;

        EffectResolutionResult result =
            ResolveSpecial(
                resolver,
                SpecialType.SecondWind);

        Assert.IsTrue(result.Success);
        Assert.IsNull(result.Instance);

        Assert.IsTrue(result.ActivationId.HasValue);

        Assert.IsTrue(
            result.ResourceTransaction.HasValue);

        Assert.AreEqual(
            expectedRecovery,
            result.ResourceTransaction.Value
                .DurabilityRecovered);

        Assert.AreEqual(
            before + expectedRecovery,
            player.Durability.CurrentDurability);

        Assert.IsNull(player.Effects.ActiveSpecial);
    }

    [Test]
    public void SecondWind_ReplacesEffectBeforeNotification()
    {
        MatchState match = StartAttackPhase();

        var resolver = new EffectResolver(match);

        PlayerState player = match.ActivePlayer;

        int id = player.PlayerId;

        EffectResolutionResult previous =
            resolver.TryResolvePersistentEffect(
                id,
                id,
                CreateEffectDefinition(
                    special: SpecialType.Flow),
                match.TurnNumber,
                match.RoundNumber);

        Assert.IsTrue(previous.Success);

        player.ResourceResolver.TryApplyDamage(10);

        bool observedRecovery = false;
        bool observedEmptySlot = false;

        player.ResourceResolver
            .OnResourceTransactionCommitted += transaction =>
            {
                if (transaction.Type !=
                    ResourceTransactionType.Recovery)
                {
                    return;
                }

                observedRecovery = true;

                observedEmptySlot =
                    player.Effects.ActiveSpecial == null &&
                    previous.Instance.IsExpired;
            };

        EffectResolutionResult result =
            ResolveSpecial(
                resolver, SpecialType.SecondWind);

        Assert.IsTrue(result.Success);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Replaced,
            result.SlotOutcome);

        Assert.IsTrue(observedRecovery);
        Assert.IsTrue(observedEmptySlot);
    }

    [TestCase(0, 0)]
    [TestCase(5, 5)]
    [TestCase(15, 10)]
    public void AdrenalineRush_RestoresAndInstallsDamageBonus(
        int missingDurability,
        int expectedRecovery)
    {
        MatchState match = StartAttackPhase();

        var resolver = new EffectResolver(match);

        PlayerState player = match.ActivePlayer;

        player.ResourceResolver.TryApplyDamage(
            missingDurability);

        EffectResolutionResult result =
            ResolveSpecial(
                resolver,
                SpecialType.AdrenalineRush);

        Assert.IsTrue(result.Success);

        Assert.AreEqual(
            expectedRecovery,
            result.ResourceTransaction.Value
                .DurabilityRecovered);

        Assert.AreSame(
            result.Instance,
            player.Effects.ActiveSpecial);

        Assert.AreEqual(
            result.ActivationId,
            result.Instance.InstanceId);

        Assert.AreEqual(
            match.TurnNumber,
            result.Instance.BoundTurnNumber);

        AttackEffectModifiers modifiers =
            ModifierResolver.EvaluateAttackModifiers(
                player.Effects,
                match.TurnNumber,
                match.RoundNumber);

        Assert.AreEqual(5, modifiers.FlatDamageModifier);
    }

    [Test]
    public void AdrenalineRush_RefreshesConsumedDamageBonus()
    {
        MatchState match = StartAttackPhase();

        var resolver = new EffectResolver(match);

        PlayerState player = match.ActivePlayer;

        EffectResolutionResult first =
            ResolveSpecial(
                resolver,
                SpecialType.AdrenalineRush);

        Assert.IsTrue(first.Success);

        Assert.IsTrue(
            player.Effects.TryConsumeSingleUse(
                first.Instance));

        EffectResolutionResult second =
            ResolveSpecial(
                resolver,
                SpecialType.AdrenalineRush);

        Assert.IsTrue(second.Success);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Refreshed,
            second.SlotOutcome);

        Assert.IsTrue(first.Instance.IsExpired);

        Assert.IsTrue(
            second.Instance.HasRemainingSingleUse);
    }

    [TestCase(0, 0)]
    [TestCase(1, 1)]
    [TestCase(2, 2)]
    [TestCase(4, 2)]
    public void Winded_DiscardsUpToTwoPlacedEnergyCards(
        int startingEnergy,
        int expectedDiscard)
    {
        MatchState match = StartAttackPhase();

        var resolver = new EffectResolver(match);

        PlayerState attacker = match.ActivePlayer;

        PlayerState defender =
            match.GetOpponent(attacker.PlayerId);

        CardData energyDefinition =
            CreateDefinition(
                CardType.Energy,
                "test_winded_energy");

        for (int i = 0; i < startingEnergy; i++)
        {
            match.ZoneManager.RegisterCard(
                new CardInstance(
                    10001 + i,
                    defender.PlayerId,
                    energyDefinition),
                CardZone.Energy);
        }

        // Hand Energy must remain unaffected.
        var handEnergy = new CardInstance(
            20001,
            defender.PlayerId,
            energyDefinition);

        match.ZoneManager.RegisterCard(
            handEnergy,
            CardZone.Hand);

        int discardBefore = defender.DiscardCount;

        Assert.IsTrue(match.TryBeginResolution());

        try
        {
            match.RecordAttackCommitment(
                attacker.PlayerId);

            EffectResolutionResult result =
                resolver.TryResolveResourceEffect(
                    attacker.PlayerId,
                    defender.PlayerId,
                    CreateEffectDefinition(
                        finisher: FinisherType.Winded),
                    match.TurnNumber,
                    match.RoundNumber);

            Assert.IsTrue(result.Success);
            Assert.IsNull(result.Instance);

            Assert.AreEqual(
                ResourceTransactionType.EffectEnergyDiscard,
                result.ResourceTransaction.Value.Type);

            Assert.AreEqual(
                expectedDiscard,
                result.ResourceTransaction.Value.EnergySpent);

            Assert.AreEqual(
                startingEnergy - expectedDiscard,
                defender.Energy.AvailableEnergy);

            Assert.AreEqual(
                discardBefore + expectedDiscard,
                defender.DiscardCount);

            Assert.AreEqual(
                CardZone.Hand,
                match.ZoneManager.GetZone(
                    handEnergy.InstanceId));

            Assert.IsNull(
                defender.Effects.ActiveFinisher);
        }
        finally
        {
            match.TryEndResolution();
        }
    }

    [Test]
    public void Winded_ReplacesExistingFinisher()
    {
        MatchState match = StartAttackPhase();

        var resolver = new EffectResolver(match);

        PlayerState attacker = match.ActivePlayer;

        PlayerState defender =
            match.GetOpponent(attacker.PlayerId);

        Assert.IsTrue(match.TryBeginResolution());

        try
        {
            match.RecordAttackCommitment(
                attacker.PlayerId);

            EffectResolutionResult previous =
                resolver.TryResolvePersistentEffect(
                    attacker.PlayerId,
                    defender.PlayerId,
                    CreateEffectDefinition(
                        finisher: FinisherType.Rocked),
                    match.TurnNumber,
                    match.RoundNumber);

            Assert.IsTrue(previous.Success);

            EffectResolutionResult result =
                resolver.TryResolveResourceEffect(
                    attacker.PlayerId,
                    defender.PlayerId,
                    CreateEffectDefinition(
                        finisher: FinisherType.Winded),
                    match.TurnNumber,
                    match.RoundNumber);

            Assert.IsTrue(result.Success);

            Assert.AreEqual(
                EffectSlotChangeOutcome.Replaced,
                result.SlotOutcome);

            Assert.IsTrue(previous.Instance.IsExpired);

            Assert.IsNull(
                defender.Effects.ActiveFinisher);
        }
        finally
        {
            match.TryEndResolution();
        }
    }

    [Test]
    public void Recovery_CannotReviveDefeatedParticipant()
    {
        MatchState match = StartMatch().Match;

        var resolver = new EffectResolver(match);

        PlayerState player = match.ActivePlayer;

        player.ResourceResolver.TryApplyDamage(
            player.Durability.CurrentDurability);

        EffectResolutionResult result =
            ResolveSpecial(
                resolver,
                SpecialType.SecondWind);

        Assert.IsFalse(result.Success);
        Assert.IsTrue(player.IsDefeated);

        Assert.AreEqual(
            0, player.Durability.CurrentDurability);
    }

    [Test]
    public void RejectedResourceTransaction_PreservesExistingEffect()
    {
        MatchState match = StartAttackPhase();

        var resolver = new EffectResolver(match);

        PlayerState player = match.ActivePlayer;

        int id = player.PlayerId;

        EffectResolutionResult previous =
            resolver.TryResolvePersistentEffect(
                id,
                id,
                CreateEffectDefinition(
                    special: SpecialType.Flow),
                match.TurnNumber,
                match.RoundNumber);

        Assert.IsTrue(previous.Success);

        EffectResolutionResult nested = default;

        player.ResourceResolver
            .OnResourceTransactionCommitted += transaction =>
            {
                nested = ResolveSpecial(
                    resolver,
                    SpecialType.SecondWind);
            };

        player.ResourceResolver.TryRestoreDurability(1);

        Assert.AreEqual(
            EffectResolutionOutcome
                .ResourceTransactionRejected,
            nested.Outcome);

        Assert.AreSame(
            previous.Instance,
            player.Effects.ActiveSpecial);

        Assert.IsTrue(previous.Instance.IsActive);
    }

    [Test]
    public void ReentrantEffectResolution_IsRejected()
    {
        MatchState match = StartMatch().Match;

        var resolver = new EffectResolver(match);

        PlayerState player = match.ActivePlayer;

        EffectResolutionResult nested = default;

        player.ResourceResolver
            .OnResourceTransactionCommitted += transaction =>
            {
                nested = ResolveSpecial(
                    resolver,
                    SpecialType.SecondWind);
            };

        EffectResolutionResult result =
            ResolveSpecial(
                resolver,
                SpecialType.SecondWind);

        Assert.IsTrue(result.Success);

        Assert.AreEqual(
            EffectResolutionOutcome.ResolutionInProgress,
            nested.Outcome);

        Assert.IsFalse(
            resolver.IsResolvingResourceEffect);
    }

    [Test]
    public void UnsupportedResourceEffect_IsRejected()
    {
        MatchState match = StartMatch().Match;

        var resolver = new EffectResolver(match);

        EffectResolutionResult result =
            ResolveSpecial(resolver, SpecialType.Flow);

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
            resolver.TryResolveResourceEffect(
                id,
                id,
                CreateEffectDefinition(
                    special: SpecialType.SecondWind),
                match.TurnNumber + 1,
                match.RoundNumber);

        Assert.AreEqual(
            EffectResolutionOutcome.StaleContext,
            result.Outcome);
    }
}
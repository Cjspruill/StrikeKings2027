using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using StrikeKings.Core;

public class PlayerStateEffectIntegrationTests
{
    private FighterData fighterDefinition;

    private CardZoneManager zoneManager;

    private readonly List<PlayerState> players =
        new List<PlayerState>();

    private readonly List<EffectData> definitions =
        new List<EffectData>();

    [SetUp]
    public void SetUp()
    {
        fighterDefinition =
            ScriptableObject.CreateInstance<FighterData>();

        zoneManager = new CardZoneManager();
    }

    [TearDown]
    public void TearDown()
    {
        foreach (PlayerState player in players)
        {
            player.Dispose();
        }

        players.Clear();

        foreach (EffectData definition in definitions)
        {
            if (definition != null)
                UnityEngine.Object.DestroyImmediate(definition);
        }

        definitions.Clear();

        if (fighterDefinition != null)
        {
            UnityEngine.Object.DestroyImmediate(
                fighterDefinition);
        }
    }

    private PlayerState CreatePlayer(int playerId)
    {
        var player = new PlayerState(
            playerId,
            fighterDefinition,
            zoneManager,
            new System.Random(playerId + 100));

        players.Add(player);

        return player;
    }

    private EffectData CreateDefinition(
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

    private EffectInstance CreateSpecial(
        int id,
        int ownerId,
        SpecialType special = SpecialType.Flow)
    {
        return new EffectInstance(
            id,
            ownerId,
            ownerId,
            CreateDefinition(special: special),
            1,
            1);
    }

    private EffectInstance CreateFinisher(
        int id,
        int ownerId,
        FinisherType finisher = FinisherType.Rocked)
    {
        int sourceId = ownerId == 0 ? 1 : 0;

        return new EffectInstance(
            id,
            sourceId,
            ownerId,
            CreateDefinition(finisher: finisher),
            1,
            1);
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(3)]
    public void Constructor_InitializesOwnedEffectController(
        int playerId)
    {
        PlayerState player = CreatePlayer(playerId);

        Assert.IsNotNull(player.Effects);

        Assert.AreEqual(
            playerId, player.Effects.OwnerId);

        Assert.IsFalse(player.Effects.IsDisposed);
    }

    [Test]
    public void InitialEffectSlots_AreEmpty()
    {
        PlayerState player = CreatePlayer(0);

        Assert.IsNull(player.Effects.ActiveSpecial);
        Assert.IsNull(player.Effects.ActiveFinisher);

        Assert.AreEqual(
            0, player.Effects.ActiveEffectCount);
    }

    [Test]
    public void Players_HaveIndependentEffectControllers()
    {
        PlayerState first = CreatePlayer(0);
        PlayerState second = CreatePlayer(1);

        Assert.AreNotSame(first.Effects, second.Effects);

        Assert.AreSame(
            first.ZoneManager, second.ZoneManager);
    }

    [Test]
    public void EffectApplication_RemainsParticipantIsolated()
    {
        PlayerState first = CreatePlayer(0);
        PlayerState second = CreatePlayer(1);

        EffectInstance effect = CreateSpecial(1, 0);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Applied,
            first.Effects.TryApplyEffect(effect));

        Assert.AreSame(
            effect, first.Effects.ActiveSpecial);

        Assert.IsNull(second.Effects.ActiveSpecial);

        Assert.AreEqual(
            0, second.Effects.ActiveEffectCount);
    }

    [Test]
    public void OtherParticipant_CannotAcceptForeignEffect()
    {
        PlayerState first = CreatePlayer(0);
        PlayerState second = CreatePlayer(1);

        EffectInstance effect = CreateSpecial(1, 0);

        first.Effects.TryApplyEffect(effect);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Rejected,
            second.Effects.TryApplyEffect(effect));

        Assert.AreSame(
            effect, first.Effects.ActiveSpecial);

        Assert.IsNull(second.Effects.ActiveSpecial);
    }

    [Test]
    public void Effects_DoNotMutateResourcesOnApplication()
    {
        PlayerState player = CreatePlayer(0);

        int durabilityBefore =
            player.Durability.CurrentDurability;

        int energyBefore =
            player.Energy.AvailableEnergy;

        EffectInstance effect = CreateSpecial(1, 0);

        player.Effects.TryApplyEffect(effect);

        Assert.AreEqual(
            durabilityBefore,
            player.Durability.CurrentDurability);

        Assert.AreEqual(
            energyBefore,
            player.Energy.AvailableEnergy);
    }

    [Test]
    public void Dispose_ExpiresBothEffectGroups()
    {
        PlayerState player = CreatePlayer(0);

        EffectInstance special =
            CreateSpecial(1, 0);

        EffectInstance finisher =
            CreateFinisher(2, 0);

        player.Effects.TryApplyEffect(special);
        player.Effects.TryApplyEffect(finisher);

        player.Dispose();

        Assert.IsTrue(player.IsDisposed);
        Assert.IsTrue(player.Effects.IsDisposed);

        Assert.IsTrue(special.IsExpired);
        Assert.IsTrue(finisher.IsExpired);

        Assert.AreEqual(
            0, player.Effects.ActiveEffectCount);
    }

    [Test]
    public void Dispose_PreservesOtherParticipantEffects()
    {
        PlayerState first = CreatePlayer(0);
        PlayerState second = CreatePlayer(1);

        EffectInstance firstEffect =
            CreateSpecial(1, 0);

        EffectInstance secondEffect =
            CreateSpecial(2, 1);

        first.Effects.TryApplyEffect(firstEffect);
        second.Effects.TryApplyEffect(secondEffect);

        first.Dispose();

        Assert.IsTrue(firstEffect.IsExpired);
        Assert.IsTrue(secondEffect.IsActive);

        Assert.IsFalse(second.Effects.IsDisposed);

        Assert.AreSame(
            secondEffect, second.Effects.ActiveSpecial);
    }

    [Test]
    public void DisposedController_RejectsPersistentApplication()
    {
        PlayerState player = CreatePlayer(0);

        player.Dispose();

        EffectInstance effect =
            CreateSpecial(1, 0);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Rejected,
            player.Effects.TryApplyEffect(effect));

        Assert.AreEqual(
            0, player.Effects.ActiveEffectCount);
    }

    [Test]
    public void DisposedController_RejectsImmediateApplication()
    {
        PlayerState player = CreatePlayer(0);

        player.Dispose();

        EffectData immediate =
            CreateDefinition(
                special: SpecialType.SecondWind);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Rejected,
            player.Effects.TryCommitImmediateEffect(
                1, 0, immediate));
    }

    [Test]
    public void DisposedController_RejectsLifecycleOperations()
    {
        PlayerState player = CreatePlayer(0);

        EffectInstance effect =
            CreateSpecial(
                1, 0, SpecialType.Calculate);

        player.Effects.TryApplyEffect(effect);

        player.Dispose();

        Assert.IsFalse(
            player.Effects.TryBindLifetimeTurn(
                effect, 0, 1));

        Assert.IsFalse(
            player.Effects.TryConsumeSingleUse(
                effect));

        Assert.IsFalse(
            player.Effects.TryRemoveEffect(
                effect));
    }

    [Test]
    public void DisposedController_ReportsNoFurtherExpiration()
    {
        PlayerState player = CreatePlayer(0);

        EffectInstance effect =
            CreateSpecial(1, 0);

        player.Effects.TryApplyEffect(effect);

        player.Dispose();

        var context = new EffectExpirationContext(
            EffectExpirationBoundary.MatchEnd,
            1,
            1);

        EffectExpirationResult result =
            player.Effects.ExpireAtBoundary(context);

        Assert.AreEqual(0, result.ExpiredCount);
        Assert.IsFalse(result.HasExpiredEffects);
    }

    [Test]
    public void RepeatedDisposal_IsSafe()
    {
        PlayerState player = CreatePlayer(0);

        player.Dispose();

        Assert.DoesNotThrow(
            () => player.Dispose());

        Assert.IsTrue(player.Effects.IsDisposed);
    }
}
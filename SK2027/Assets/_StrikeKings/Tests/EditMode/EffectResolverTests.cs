using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using StrikeKings.Core;

public class EffectResolverTests :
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
        FinisherType finisher = FinisherType.None,
        FightOrFlightChoice choice =
            FightOrFlightChoice.None)
    {
        EffectData definition =
            ScriptableObject.CreateInstance<EffectData>();

        definitions.Add(definition);

        SetField(definition, "specialType", special);
        SetField(definition, "finisherType", finisher);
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

    private EffectResolutionResult Resolve(
        EffectResolver resolver,
        EffectData definition,
        int? sourceId = null,
        int? ownerId = null)
    {
        int activeId =
            resolver.Match.ActivePlayerId ?? 0;

        return resolver.TryResolvePersistentEffect(
            sourceId ?? activeId,
            ownerId ?? activeId,
            definition,
            resolver.Match.TurnNumber,
            resolver.Match.RoundNumber);
    }

    [Test]
    public void NullMatch_IsRejected()
    {
        Assert.Throws<ArgumentNullException>(
            () => new EffectResolver(null));
    }

    [Test]
    public void InactiveMatch_IsRejected()
    {
        MatchState match = CreateMatch().Match;

        var resolver = new EffectResolver(match);

        EffectData definition =
            CreateEffectDefinition(
                special: SpecialType.Flow);

        Assert.AreEqual(
            EffectResolutionOutcome.InvalidMatch,
            Resolve(resolver, definition).Outcome);
    }

    [TestCase(1, 0)]
    [TestCase(0, 1)]
    public void StaleContext_IsRejected(
        int turnOffset,
        int roundOffset)
    {
        MatchState match = StartAttackPhase();

        var resolver = new EffectResolver(match);

        int playerId = match.ActivePlayer.PlayerId;

        EffectResolutionResult result =
            resolver.TryResolvePersistentEffect(
                playerId,
                playerId,
                CreateEffectDefinition(
                    special: SpecialType.Flow),
                match.TurnNumber + turnOffset,
                match.RoundNumber + roundOffset);

        Assert.AreEqual(
            EffectResolutionOutcome.StaleContext,
            result.Outcome);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void UnknownParticipant_IsRejected(
        bool invalidSource)
    {
        MatchState match = StartAttackPhase();

        var resolver = new EffectResolver(match);

        int activeId = match.ActivePlayer.PlayerId;

        EffectResolutionResult result = Resolve(
            resolver,
            CreateEffectDefinition(
                special: SpecialType.Flow),
            sourceId: invalidSource ? -1 : activeId,
            ownerId: invalidSource ? activeId : -1);

        Assert.AreEqual(
            EffectResolutionOutcome.InvalidParticipants,
            result.Outcome);
    }

    [Test]
    public void NullDefinition_IsRejected()
    {
        var resolver =
            new EffectResolver(StartAttackPhase());

        Assert.AreEqual(
            EffectResolutionOutcome.InvalidDefinition,
            Resolve(resolver, null).Outcome);
    }

    [Test]
    public void InvalidDefinition_IsRejected()
    {
        var resolver =
            new EffectResolver(StartAttackPhase());

        Assert.AreEqual(
            EffectResolutionOutcome.InvalidDefinition,
            Resolve(
                resolver,
                CreateEffectDefinition(
                    special: SpecialType.Taunt)).Outcome);
    }

    [Test]
    public void SpecialWithDifferentOwner_IsRejected()
    {
        MatchState match = StartAttackPhase();

        var resolver = new EffectResolver(match);

        int activeId = match.ActivePlayer.PlayerId;

        int opponentId =
            match.GetOpponent(activeId).PlayerId;

        Assert.AreEqual(
            EffectResolutionOutcome.InvalidParticipants,
            Resolve(
                resolver,
                CreateEffectDefinition(
                    special: SpecialType.Flow),
                activeId,
                opponentId).Outcome);
    }

    [Test]
    public void Flow_OutsideAttackPhase_IsRejected()
    {
        var resolver =
            new EffectResolver(StartMatch().Match);

        Assert.AreEqual(
            EffectResolutionOutcome.InvalidActivationContext,
            Resolve(
                resolver,
                CreateEffectDefinition(
                    special: SpecialType.Flow)).Outcome);
    }

    [Test]
    public void DeepBreath_AfterEnergyPhase_IsRejected()
    {
        var resolver =
            new EffectResolver(StartAttackPhase());

        Assert.AreEqual(
            EffectResolutionOutcome.InvalidActivationContext,
            Resolve(
                resolver,
                CreateEffectDefinition(
                    special: SpecialType.DeepBreath)).Outcome);
    }

    [Test]
    public void Flow_InstallsPersistentInstance()
    {
        MatchState match = StartAttackPhase();

        var resolver = new EffectResolver(match);

        EffectResolutionResult result = Resolve(
            resolver,
            CreateEffectDefinition(
                special: SpecialType.Flow));

        Assert.IsTrue(result.Success);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Applied,
            result.SlotOutcome);

        Assert.AreSame(
            result.Instance,
            match.ActivePlayer.Effects.ActiveSpecial);

        Assert.AreEqual(
            match.TurnNumber,
            result.Instance.ActivationTurnNumber);
    }

    [Test]
    public void SameEffect_RefreshesWithNewIdentity()
    {
        MatchState match = StartAttackPhase();

        var resolver = new EffectResolver(match);

        EffectData definition =
            CreateEffectDefinition(
                special: SpecialType.Flow);

        EffectResolutionResult first =
            Resolve(resolver, definition);

        EffectResolutionResult second =
            Resolve(resolver, definition);

        Assert.IsTrue(first.Success);
        Assert.IsTrue(second.Success);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Refreshed,
            second.SlotOutcome);

        Assert.IsTrue(first.Instance.IsExpired);

        Assert.AreNotEqual(
            first.Instance.InstanceId,
            second.Instance.InstanceId);
    }

    [Test]
    public void Calculate_DuringOwnAttackPhase_BindsCurrentTurn()
    {
        MatchState match = StartAttackPhase();

        var resolver = new EffectResolver(match);

        EffectResolutionResult result = Resolve(
            resolver,
            CreateEffectDefinition(
                special: SpecialType.Calculate));

        Assert.IsTrue(result.Success);

        Assert.AreEqual(
            match.TurnNumber,
            result.Instance.BoundTurnNumber);
    }

    [Test]
    public void Calculate_BeforeAttackPhase_RemainsUnbound()
    {
        MatchState match = StartMatch().Match;

        var resolver = new EffectResolver(match);

        EffectResolutionResult result = Resolve(
            resolver,
            CreateEffectDefinition(
                special: SpecialType.Calculate));

        Assert.IsTrue(result.Success);

        Assert.IsNull(result.Instance.BoundTurnNumber);
    }

    [Test]
    public void Finisher_WithoutCommittedAttack_IsRejected()
    {
        MatchState match = StartAttackPhase();

        var resolver = new EffectResolver(match);

        int sourceId = match.ActivePlayer.PlayerId;

        int ownerId =
            match.GetOpponent(sourceId).PlayerId;

        EffectResolutionResult result = Resolve(
            resolver,
            CreateEffectDefinition(
                finisher: FinisherType.Rocked),
            sourceId,
            ownerId);

        Assert.AreEqual(
            EffectResolutionOutcome.InvalidActivationContext,
            result.Outcome);
    }

    [Test]
    public void PersistentFinisher_InstallsOnOpponent()
    {
        MatchState match = StartAttackPhase();

        var resolver = new EffectResolver(match);

        PlayerState source = match.ActivePlayer;

        PlayerState owner =
            match.GetOpponent(source.PlayerId);

        EffectResolutionResult special = Resolve(
            resolver,
            CreateEffectDefinition(
                special: SpecialType.Flow));

        Assert.IsTrue(special.Success);

        Assert.IsTrue(match.TryBeginResolution());

        try
        {
            match.RecordAttackCommitment(source.PlayerId);

            EffectResolutionResult finisher = Resolve(
                resolver,
                CreateEffectDefinition(
                    finisher: FinisherType.Rocked),
                source.PlayerId,
                owner.PlayerId);

            Assert.IsTrue(finisher.Success);

            Assert.AreSame(
                finisher.Instance,
                owner.Effects.ActiveFinisher);

            Assert.IsNull(
                finisher.Instance.BoundTurnNumber);

            Assert.IsNull(
                source.Effects.ActiveFinisher);

            Assert.AreNotEqual(
                special.Instance.InstanceId,
                finisher.Instance.InstanceId);
        }
        finally
        {
            match.TryEndResolution();
        }
    }

    [TestCase(SpecialType.Evade)]
    [TestCase(SpecialType.Block)]
    [TestCase(SpecialType.PerfectBlock)]
    [TestCase(SpecialType.SideStep)]
    [TestCase(SpecialType.AdrenalineRush)]
    [TestCase(SpecialType.SecondWind)]
    [TestCase(SpecialType.DigDeep)]
    public void SpecializedSpecial_IsRejectedByGenericPath(
        SpecialType special)
    {
        MatchState match = StartAttackPhase();

        var resolver = new EffectResolver(match);

        EffectResolutionResult result = Resolve(
            resolver,
            CreateEffectDefinition(special: special));

        Assert.AreEqual(
            EffectResolutionOutcome
                .RequiresSpecializedResolution,
            result.Outcome);

        Assert.AreEqual(
            0,
            match.ActivePlayer.Effects.ActiveEffectCount);
    }

    [Test]
    public void Flight_RequiresSpecializedResolution()
    {
        var resolver =
            new EffectResolver(StartAttackPhase());

        EffectResolutionResult result = Resolve(
            resolver,
            CreateEffectDefinition(
                special: SpecialType.FightOrFlight,
                choice: FightOrFlightChoice.Flight));

        Assert.AreEqual(
            EffectResolutionOutcome
                .RequiresSpecializedResolution,
            result.Outcome);
    }
}
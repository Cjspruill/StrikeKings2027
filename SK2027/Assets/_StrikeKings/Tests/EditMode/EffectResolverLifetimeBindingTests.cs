using System.Collections.Generic;
using NUnit.Framework;
using StrikeKings.Core;
using UnityEditor;
using UnityEngine;

public sealed class EffectResolverLifetimeBindingTests
    : MatchFoundationIntegrationFixture
{
    private readonly List<EffectData> definitions =
        new List<EffectData>();

    private int nextActivationId = 1;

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

    private EffectData CreateEffect(
        SpecialType special,
        FinisherType finisher)
    {
        var definition =
            ScriptableObject.CreateInstance<EffectData>();

        var serialized =
            new SerializedObject(definition);

        serialized.FindProperty("specialType")
            .intValue = (int)special;

        serialized.FindProperty("finisherType")
            .intValue = (int)finisher;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        definitions.Add(definition);

        Assert.IsTrue(definition.IsValidDefinition);

        return definition;
    }

    private EffectInstance InstallEffect(
        MatchController controller,
        PlayerState source,
        PlayerState owner,
        SpecialType special = SpecialType.None,
        FinisherType finisher = FinisherType.None)
    {
        EffectData definition =
            CreateEffect(special, finisher);

        var instance = new EffectInstance(
            nextActivationId++,
            source.PlayerId,
            owner.PlayerId,
            definition,
            controller.TurnNumber,
            controller.RoundNumber);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Applied,
            owner.Effects.TryApplyEffect(instance));

        return instance;
    }

    private static void AdvanceToAttack(
        MatchState match)
    {
        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.EnergyPlacement));

        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.Attack));
    }

    private static void AdvanceToNextTurn(
        MatchState match)
    {
        PlayerState next =
            match.GetOpponent(
                match.ActivePlayer.PlayerId);

        AdvanceToAttack(match);

        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.Cleanup));

        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.End));

        int nextRound =
            ReferenceEquals(next, match.OpeningPlayer)
                ? match.RoundNumber + 1
                : match.RoundNumber;

        Assert.IsTrue(
            match.TryBeginNextTurn(
                next.PlayerId,
                match.TurnNumber + 1,
                nextRound));
    }

    private static bool BindTurn(
        EffectResolver resolver)
    {
        return resolver.TryBindTurnStartEffects(
            resolver.Match.ActivePlayer.PlayerId,
            resolver.Match.TurnNumber,
            resolver.Match.RoundNumber);
    }

    private static bool BindAttackPhase(
        EffectResolver resolver)
    {
        return resolver.TryBindAttackPhaseEffects(
            resolver.Match.ActivePlayer.PlayerId,
            resolver.Match.TurnNumber,
            resolver.Match.RoundNumber);
    }

    [TestCase(FinisherType.Confused)]
    [TestCase(FinisherType.Drained)]
    [TestCase(FinisherType.Paralyzed)]
    public void TurnStart_BindsAffectedFinisher(
        FinisherType finisher)
    {
        MatchController controller = StartMatch();

        MatchState match = controller.Match;

        PlayerState source = match.ActivePlayer;

        PlayerState owner =
            match.GetOpponent(source.PlayerId);

        EffectInstance instance =
            InstallEffect(
                controller,
                source,
                owner,
                finisher: finisher);

        EffectResolver resolver =
            EffectResolver.CreateForMatch(controller);

        Assert.IsNull(instance.BoundTurnNumber);

        Assert.IsTrue(BindTurn(resolver));

        Assert.IsNull(instance.BoundTurnNumber);

        AdvanceToNextTurn(match);

        Assert.IsTrue(BindTurn(resolver));

        Assert.AreEqual(
            match.TurnNumber,
            instance.BoundTurnNumber);

        // Repeated notification must not change the binding.
        Assert.IsTrue(BindTurn(resolver));

        Assert.AreEqual(
            match.TurnNumber,
            instance.BoundTurnNumber);

        Assert.AreSame(
            instance,
            owner.Effects.ActiveFinisher);
    }

    [TestCase(FinisherType.Staggered)]
    [TestCase(FinisherType.Rocked)]
    [TestCase(FinisherType.Stunned)]
    public void AttackPhase_BindsAffectedFinisher(
        FinisherType finisher)
    {
        MatchController controller = StartMatch();

        MatchState match = controller.Match;

        PlayerState source = match.ActivePlayer;

        PlayerState owner =
            match.GetOpponent(source.PlayerId);

        EffectInstance instance =
            InstallEffect(
                controller,
                source,
                owner,
                finisher: finisher);

        EffectResolver resolver =
            EffectResolver.CreateForMatch(controller);

        AdvanceToNextTurn(match);

        Assert.IsTrue(BindTurn(resolver));

        // Attack-phase effects must not bind at BeginDraw.
        Assert.IsNull(instance.BoundTurnNumber);

        AdvanceToAttack(match);

        Assert.IsTrue(BindAttackPhase(resolver));

        Assert.AreEqual(
            match.TurnNumber,
            instance.BoundTurnNumber);

        Assert.IsTrue(
            instance.IsActive);
    }

    [Test]
    public void AttackPhase_BindsCurrentTurnEligibleSpecial()
    {
        MatchController controller = StartMatch();

        PlayerState owner =
            controller.ActivePlayer;

        EffectInstance instance =
            InstallEffect(
                controller,
                owner,
                owner,
                special: SpecialType.Calculate);

        EffectResolver resolver =
            EffectResolver.CreateForMatch(controller);

        Assert.IsNull(instance.BoundTurnNumber);

        AdvanceToAttack(controller.Match);

        Assert.IsTrue(BindAttackPhase(resolver));

        Assert.AreEqual(
            controller.TurnNumber,
            instance.BoundTurnNumber);

        Assert.AreEqual(
            instance.ActivationTurnNumber,
            instance.BoundTurnNumber);

        Assert.IsTrue(BindAttackPhase(resolver));

        Assert.AreSame(
            instance,
            owner.Effects.ActiveSpecial);
    }

    [Test]
    public void AttackPhase_BindsBothEffectGroups()
    {
        MatchController controller = StartMatch();

        MatchState match = controller.Match;

        PlayerState source = match.ActivePlayer;

        PlayerState owner =
            match.GetOpponent(source.PlayerId);

        EffectInstance special =
            InstallEffect(
                controller,
                owner,
                owner,
                special: SpecialType.Calculate);

        EffectInstance finisher =
            InstallEffect(
                controller,
                source,
                owner,
                finisher: FinisherType.Stunned);

        EffectResolver resolver =
            EffectResolver.CreateForMatch(controller);

        AdvanceToNextTurn(match);

        AdvanceToAttack(match);

        Assert.IsTrue(BindAttackPhase(resolver));

        Assert.AreEqual(
            match.TurnNumber,
            special.BoundTurnNumber);

        Assert.AreEqual(
            match.TurnNumber,
            finisher.BoundTurnNumber);

        Assert.AreSame(
            special,
            owner.Effects.ActiveSpecial);

        Assert.AreSame(
            finisher,
            owner.Effects.ActiveFinisher);
    }

    [TestCase(1, 0, 0)]
    [TestCase(0, 1, 0)]
    [TestCase(0, 0, 1)]
    public void AttackPhase_InvalidContext_IsRejected(
        int playerOffset,
        int turnOffset,
        int roundOffset)
    {
        MatchController controller = StartMatch();

        PlayerState owner =
            controller.ActivePlayer;

        EffectInstance instance =
            InstallEffect(
                controller,
                owner,
                owner,
                special: SpecialType.Calculate);

        EffectResolver resolver =
            EffectResolver.CreateForMatch(controller);

        AdvanceToAttack(controller.Match);

        Assert.IsFalse(
            resolver.TryBindAttackPhaseEffects(
                owner.PlayerId + playerOffset,
                controller.TurnNumber + turnOffset,
                controller.RoundNumber + roundOffset));

        Assert.IsNull(instance.BoundTurnNumber);

        Assert.IsTrue(instance.IsActive);
    }

    [Test]
    public void Binding_WrongPhase_IsRejected()
    {
        MatchController controller = StartMatch();

        PlayerState owner =
            controller.ActivePlayer;

        EffectInstance instance =
            InstallEffect(
                controller,
                owner,
                owner,
                special: SpecialType.Calculate);

        EffectResolver resolver =
            EffectResolver.CreateForMatch(controller);

        Assert.IsFalse(BindAttackPhase(resolver));

        Assert.IsNull(instance.BoundTurnNumber);

        AdvanceToAttack(controller.Match);

        Assert.IsFalse(BindTurn(resolver));

        Assert.IsNull(instance.BoundTurnNumber);
    }

    [Test]
    public void AttackPhase_CommittedAttack_BlocksBinding()
    {
        MatchController controller = StartMatch();

        MatchState match = controller.Match;

        PlayerState owner = match.ActivePlayer;

        EffectInstance instance =
            InstallEffect(
                controller,
                owner,
                owner,
                special: SpecialType.Calculate);

        EffectResolver resolver =
            EffectResolver.CreateForMatch(controller);

        AdvanceToAttack(match);

        Assert.IsTrue(match.TryBeginResolution());

        try
        {
            match.RecordAttackCommitment(
                owner.PlayerId);

            Assert.IsFalse(BindAttackPhase(resolver));

            Assert.IsNull(instance.BoundTurnNumber);
        }
        finally
        {
            match.TryEndResolution();
        }

        Assert.IsFalse(BindAttackPhase(resolver));

        Assert.IsNull(instance.BoundTurnNumber);

        Assert.IsTrue(instance.IsActive);
    }
}
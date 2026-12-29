using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public sealed class MatchEffectLifetimeIntegrationTests :
    MatchFoundationIntegrationFixture
{
    private static EffectData CreateLifetimeDefinition(
        SpecialType special = SpecialType.None,
        FinisherType finisher = FinisherType.None,
        FightOrFlightChoice choice =
            FightOrFlightChoice.None)
    {
        var definition =
            ScriptableObject.CreateInstance<EffectData>();

        var serialized =
            new SerializedObject(definition);

        serialized.FindProperty("specialType")
            .intValue = (int)special;

        serialized.FindProperty("finisherType")
            .intValue = (int)finisher;

        serialized.FindProperty("fightOrFlightChoice")
            .intValue = (int)choice;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        return definition;
    }

    private static EffectInstance SeedLifetimeEffect(
        MatchController controller,
        PlayerState source,
        PlayerState owner,
        EffectData definition)
    {
        // Test-only setup of an existing active effect.

        var instance = new EffectInstance(
            10000,
            source.PlayerId,
            owner.PlayerId,
            definition,
            controller.TurnNumber,
            controller.RoundNumber);

        Assert.That(
            owner.Effects.TryApplyEffect(instance),
            Is.EqualTo(
                EffectSlotChangeOutcome.Applied));

        return instance;
    }

    private static void ResolveDraw(
        MatchController controller)
    {
        var result =
            controller.ResolveBeginDraw(
                controller.ActivePlayer.PlayerId);

        Assert.That(
            result.Success,
            Is.True,
            result.Outcome.ToString());

        Assert.That(
            controller.CurrentPhase,
            Is.EqualTo(MatchPhase.EnergyPlacement));
    }

    private static void EnterAttack(
        MatchController controller)
    {
        var result =
            controller.CompleteEnergyPhase(
                controller.ActivePlayer.PlayerId);

        Assert.That(
            result.Success,
            Is.True,
            result.Outcome.ToString());

        Assert.That(
            controller.CurrentPhase,
            Is.EqualTo(MatchPhase.Attack));
    }

    private static void CompleteAttack(
        MatchController controller)
    {
        var result =
            controller.CompleteAttackPhase(
                controller.ActivePlayer.PlayerId);

        Assert.That(
            result.Success,
            Is.True,
            result.Outcome.ToString());

        Assert.That(
            controller.CurrentPhase,
            Is.EqualTo(MatchPhase.Cleanup));
    }

    private static void CompleteCleanup(
        MatchController controller)
    {
        int playerId =
            controller.ActivePlayer.PlayerId;

        var exchange =
            controller.ResolveCleanupExchange(
                playerId,
                null);

        Assert.That(
            exchange.Success,
            Is.True,
            exchange.Outcome.ToString());

        int? required =
            controller.GetRequiredCleanupDiscardCount(
                playerId);

        Assert.That(
            required.HasValue,
            Is.True);

        int[] selected =
            controller.GetEligibleMandatoryCleanupCards(
                playerId)
                .Take(required.Value)
                .Select(card => card.InstanceId)
                .ToArray();

        var cleanup =
            controller.ResolveMandatoryCleanup(
                playerId,
                selected);

        Assert.That(
            cleanup.Success,
            Is.True,
            cleanup.Outcome.ToString());

        Assert.That(
            controller.CurrentPhase,
            Is.EqualTo(MatchPhase.End));
    }

    private static void AdvanceTurn(
        MatchController controller)
    {
        var result =
            controller.CompleteEndPhase(
                controller.ActivePlayer.PlayerId);

        Assert.That(
            result.Success,
            Is.True,
            result.Outcome.ToString());

        Assert.That(
            controller.CurrentPhase,
            Is.EqualTo(MatchPhase.BeginDraw));
    }

    private static void CompleteTurnWithoutAttack(
        MatchController controller)
    {
        ResolveDraw(controller);

        EnterAttack(controller);

        CompleteAttack(controller);

        CompleteCleanup(controller);

        AdvanceTurn(controller);
    }

    [TestCase(
        SpecialType.Calculate,
        FightOrFlightChoice.None)]
    [TestCase(
        SpecialType.FightOrFlight,
        FightOrFlightChoice.Fight)]
    public void NextEligibleAttackSpecial_BindsAndExpires(
        SpecialType special,
        FightOrFlightChoice choice)
    {
        var controller = StartMatch();

        var owner = controller.ActivePlayer;

        var definition =
            CreateLifetimeDefinition(
                special: special,
                choice: choice);

        try
        {
            var instance = SeedLifetimeEffect(
                controller,
                owner,
                owner,
                definition);

            Assert.That(
                instance.BoundTurnNumber.HasValue,
                Is.False);

            ResolveDraw(controller);

            Assert.That(
                instance.BoundTurnNumber.HasValue,
                Is.False);

            EnterAttack(controller);

            Assert.That(
                instance.BoundTurnNumber,
                Is.EqualTo(controller.TurnNumber));

            Assert.That(
                owner.Effects.ActiveSpecial,
                Is.SameAs(instance));

            CompleteAttack(controller);

            Assert.That(instance.IsExpired, Is.True);

            Assert.That(
                owner.Effects.ActiveSpecial,
                Is.Null);
        }
        finally
        {
            Object.DestroyImmediate(definition);
        }
    }

    [TestCase(SpecialType.Flow)]
    [TestCase(SpecialType.BurnOut)]
    public void CurrentAttackPhaseSpecial_ExpiresAtCleanup(
        SpecialType special)
    {
        var controller = StartMatch();

        var owner = controller.ActivePlayer;

        var definition =
            CreateLifetimeDefinition(
                special: special);

        try
        {
            ResolveDraw(controller);

            EnterAttack(controller);

            var instance = SeedLifetimeEffect(
                controller,
                owner,
                owner,
                definition);

            Assert.That(
                owner.Effects.ActiveSpecial,
                Is.SameAs(instance));

            CompleteAttack(controller);

            Assert.That(instance.IsExpired, Is.True);

            Assert.That(
                owner.Effects.ActiveSpecial,
                Is.Null);
        }
        finally
        {
            Object.DestroyImmediate(definition);
        }
    }

    [TestCase(FinisherType.Confused)]
    [TestCase(FinisherType.Drained)]
    [TestCase(FinisherType.Paralyzed)]
    public void NextAffectedTurnFinisher_BindsAndExpiresOnOwnerTurn(
        FinisherType finisher)
    {
        var controller = StartMatch();

        var source = controller.ActivePlayer;

        var owner = controller.Match.GetOpponent(
            source.PlayerId);

        var definition =
            CreateLifetimeDefinition(
                finisher: finisher);

        try
        {
            var instance = SeedLifetimeEffect(
                controller,
                source,
                owner,
                definition);

            Assert.That(
                instance.BoundTurnNumber.HasValue,
                Is.False);

            CompleteTurnWithoutAttack(controller);

            Assert.That(
                controller.ActivePlayer,
                Is.SameAs(owner));

            Assert.That(
                owner.Effects.ActiveFinisher,
                Is.SameAs(instance));

            Assert.That(
                instance.BoundTurnNumber.HasValue,
                Is.False);

            ResolveDraw(controller);

            Assert.That(
                instance.BoundTurnNumber,
                Is.EqualTo(controller.TurnNumber));

            EnterAttack(controller);

            CompleteAttack(controller);

            Assert.That(
                owner.Effects.ActiveFinisher,
                Is.SameAs(instance));

            CompleteCleanup(controller);

            Assert.That(instance.IsExpired, Is.False);

            AdvanceTurn(controller);

            Assert.That(instance.IsExpired, Is.True);

            Assert.That(
                owner.Effects.ActiveFinisher,
                Is.Null);
        }
        finally
        {
            Object.DestroyImmediate(definition);
        }
    }

    [TestCase(FinisherType.Staggered)]
    [TestCase(FinisherType.Rocked)]
    [TestCase(FinisherType.Stunned)]
    public void NextAffectedAttackFinisher_BindsAndExpiresOnOwnerAttackPhase(
        FinisherType finisher)
    {
        var controller = StartMatch();

        var source = controller.ActivePlayer;

        var owner = controller.Match.GetOpponent(
            source.PlayerId);

        var definition =
            CreateLifetimeDefinition(
                finisher: finisher);

        try
        {
            var instance = SeedLifetimeEffect(
                controller,
                source,
                owner,
                definition);

            CompleteTurnWithoutAttack(controller);

            Assert.That(
                controller.ActivePlayer,
                Is.SameAs(owner));

            ResolveDraw(controller);

            Assert.That(
                instance.BoundTurnNumber.HasValue,
                Is.False);

            EnterAttack(controller);

            Assert.That(
                instance.BoundTurnNumber,
                Is.EqualTo(controller.TurnNumber));

            Assert.That(
                owner.Effects.ActiveFinisher,
                Is.SameAs(instance));

            CompleteAttack(controller);

            Assert.That(instance.IsExpired, Is.True);

            Assert.That(
                owner.Effects.ActiveFinisher,
                Is.Null);
        }
        finally
        {
            Object.DestroyImmediate(definition);
        }
    }

    [Test]
    public void DeepBreath_ExpiresAtTurnEndNotAttackPhaseEnd()
    {
        var controller = StartMatch();

        var owner = controller.ActivePlayer;

        var definition =
            CreateLifetimeDefinition(
                special: SpecialType.DeepBreath);

        try
        {
            var instance = SeedLifetimeEffect(
                controller,
                owner,
                owner,
                definition);

            ResolveDraw(controller);

            EnterAttack(controller);

            CompleteAttack(controller);

            Assert.That(instance.IsExpired, Is.False);

            Assert.That(
                owner.Effects.ActiveSpecial,
                Is.SameAs(instance));

            CompleteCleanup(controller);

            Assert.That(instance.IsExpired, Is.False);

            AdvanceTurn(controller);

            Assert.That(instance.IsExpired, Is.True);

            Assert.That(
                owner.Effects.ActiveSpecial,
                Is.Null);
        }
        finally
        {
            Object.DestroyImmediate(definition);
        }
    }

    [TestCase(SpecialType.Intimidate)]
    [TestCase(SpecialType.BiteDown)]
    public void RoundScopedSpecial_SurvivesFirstTurnAndExpiresAtRoundEnd(
        SpecialType special)
    {
        var controller = StartMatch();

        var owner = controller.ActivePlayer;

        var definition =
            CreateLifetimeDefinition(
                special: special);

        try
        {
            var instance = SeedLifetimeEffect(
                controller,
                owner,
                owner,
                definition);

            int activationRound =
                controller.RoundNumber;

            CompleteTurnWithoutAttack(controller);

            Assert.That(
                controller.RoundNumber,
                Is.EqualTo(activationRound));

            Assert.That(instance.IsExpired, Is.False);

            Assert.That(
                owner.Effects.ActiveSpecial,
                Is.SameAs(instance));

            CompleteTurnWithoutAttack(controller);

            Assert.That(
                controller.RoundNumber,
                Is.EqualTo(activationRound + 1));

            Assert.That(instance.IsExpired, Is.True);

            Assert.That(
                owner.Effects.ActiveSpecial,
                Is.Null);
        }
        finally
        {
            Object.DestroyImmediate(definition);
        }
    }

    [Test]
    public void RejectedPhaseTransition_DoesNotBindEffect()
    {
        var controller = StartMatch();

        var owner = controller.ActivePlayer;

        var opponent = controller.Match.GetOpponent(
            owner.PlayerId);

        var definition =
            CreateLifetimeDefinition(
                special: SpecialType.Calculate);

        try
        {
            var instance = SeedLifetimeEffect(
                controller,
                owner,
                owner,
                definition);

            ResolveDraw(controller);

            var rejected =
                controller.CompleteEnergyPhase(
                    opponent.PlayerId);

            Assert.That(rejected.Success, Is.False);

            Assert.That(
                controller.CurrentPhase,
                Is.EqualTo(MatchPhase.EnergyPlacement));

            Assert.That(
                instance.BoundTurnNumber.HasValue,
                Is.False);

            Assert.That(instance.IsExpired, Is.False);

            EnterAttack(controller);

            Assert.That(
                instance.BoundTurnNumber,
                Is.EqualTo(controller.TurnNumber));
        }
        finally
        {
            Object.DestroyImmediate(definition);
        }
    }
}
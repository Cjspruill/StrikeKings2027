using System.Collections.Generic;
using NUnit.Framework;
using StrikeKings.Core;
using UnityEditor;
using UnityEngine;

public sealed class SpecialCardResolverOpenTimingTests
    : MatchFoundationIntegrationFixture
{
    private readonly List<EffectData> effectDefinitions =
        new List<EffectData>();

    private int nextCardId = 10000;

    [TearDown]
    public void DestroyTimingEffectDefinitions()
    {
        foreach (EffectData definition in effectDefinitions)
        {
            UnityEngine.Object.DestroyImmediate(
                definition);
        }

        effectDefinitions.Clear();
    }

    private CardInstance RegisterSpecial(
        MatchController controller,
        PlayerState owner,
        SpecialType special)
    {
        var definition =
            (SpecialCardData)CreateDefinition(
                CardType.Special,
                "special_timing_test");

        var serialized =
            new SerializedObject(definition);

        serialized.FindProperty("specialType")
            .intValue = (int)special;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        var card = new CardInstance(
            nextCardId++,
            owner.PlayerId,
            definition);

        controller.ZoneManager.RegisterCard(
            card,
            CardZone.Hand);

        return card;
    }

    private static void AdvanceToPhase(
        MatchState match,
        MatchPhase target)
    {
        while (match.CurrentPhase != target)
        {
            MatchPhase next =
                match.CurrentPhase switch
                {
                    MatchPhase.BeginDraw =>
                        MatchPhase.EnergyPlacement,

                    MatchPhase.EnergyPlacement =>
                        MatchPhase.Attack,

                    MatchPhase.Attack =>
                        MatchPhase.Cleanup,

                    MatchPhase.Cleanup =>
                        MatchPhase.End,

                    _ => MatchPhase.None
                };

            Assert.AreNotEqual(
                MatchPhase.None,
                next);

            Assert.IsTrue(
                match.TryAdvancePhase(next));
        }
    }

    private static SpecialActivationValidationResult Validate(
        SpecialCardResolver resolver,
        CardInstance card,
        SpecialActivationTiming timing)
    {
        var definition =
            (SpecialCardData)card.Definition;

        FightOrFlightChoice choice =
            definition.SpecialType ==
                SpecialType.FightOrFlight
                    ? FightOrFlightChoice.Fight
                    : FightOrFlightChoice.None;

        return resolver.ValidateOpenPhaseActivation(
            card.OwnerId,
            card.InstanceId,
            resolver.Match.TurnNumber,
            resolver.Match.RoundNumber,
            timing,
            choice);
    }

    [TestCase(SpecialType.DeepBreath, MatchPhase.BeginDraw, true)]
    [TestCase(SpecialType.DeepBreath, MatchPhase.EnergyPlacement, true)]
    [TestCase(SpecialType.DeepBreath, MatchPhase.Attack, false)]
    [TestCase(SpecialType.DeepBreath, MatchPhase.Cleanup, false)]
    [TestCase(SpecialType.Flow, MatchPhase.Attack, true)]
    [TestCase(SpecialType.Flow, MatchPhase.EnergyPlacement, false)]
    [TestCase(SpecialType.BurnOut, MatchPhase.Attack, true)]
    [TestCase(SpecialType.BurnOut, MatchPhase.BeginDraw, false)]
    [TestCase(SpecialType.DigDeep, MatchPhase.Cleanup, true)]
    [TestCase(SpecialType.FightOrFlight, MatchPhase.EnergyPlacement, true)]
    [TestCase(SpecialType.Calculate, MatchPhase.Cleanup, true)]
    [TestCase(SpecialType.BiteDown, MatchPhase.BeginDraw, true)]
    [TestCase(SpecialType.Intimidate, MatchPhase.Attack, true)]
    [TestCase(SpecialType.AdrenalineRush, MatchPhase.BeginDraw, true)]
    [TestCase(SpecialType.SecondWind, MatchPhase.Cleanup, true)]
    [TestCase(SpecialType.SecondWind, MatchPhase.End, false)]
    [TestCase(SpecialType.Evade, MatchPhase.Attack, false)]
    [TestCase(SpecialType.Block, MatchPhase.Attack, false)]
    [TestCase(SpecialType.PerfectBlock, MatchPhase.Attack, false)]
    [TestCase(SpecialType.SideStep, MatchPhase.Attack, false)]
    public void OwnTurn_ValidatesSpecialTiming(
        SpecialType special,
        MatchPhase phase,
        bool expectedEligibility)
    {
        MatchController controller = StartMatch();

        PlayerState owner = controller.ActivePlayer;

        CardInstance card =
            RegisterSpecial(
                controller,
                owner,
                special);

        AdvanceToPhase(controller.Match, phase);

        var resolver = new SpecialCardResolver(
            EffectResolver.CreateForMatch(controller));

        var result = Validate(
            resolver,
            card,
            SpecialActivationTiming.OwnTurnOpenPhase);

        Assert.AreEqual(
            expectedEligibility,
            result.IsEligibleForPrerequisiteValidation);

        Assert.AreEqual(
            CardZone.Hand,
            controller.ZoneManager.GetZone(
                card.InstanceId));

        Assert.IsTrue(
            resolver.Allowances.TryGetAllowance(
                owner.PlayerId,
                out _,
                out int committedUses));

        Assert.AreEqual(0, committedUses);
    }

    [TestCase(SpecialType.BiteDown, true)]
    [TestCase(SpecialType.Intimidate, true)]
    [TestCase(SpecialType.AdrenalineRush, true)]
    [TestCase(SpecialType.SecondWind, true)]
    [TestCase(SpecialType.Evade, false)]
    [TestCase(SpecialType.Flow, false)]
    [TestCase(SpecialType.DigDeep, false)]
    [TestCase(SpecialType.FightOrFlight, false)]
    public void OpponentPreCommitment_ValidatesSpecialTiming(
        SpecialType special,
        bool expectedEligibility)
    {
        MatchController controller = StartMatch();

        PlayerState owner =
            controller.Match.GetOpponent(
                controller.ActivePlayer.PlayerId);

        CardInstance card =
            RegisterSpecial(
                controller,
                owner,
                special);

        AdvanceToPhase(
            controller.Match,
            MatchPhase.Attack);

        var resolver = new SpecialCardResolver(
            EffectResolver.CreateForMatch(controller));

        var result = Validate(
            resolver,
            card,
            SpecialActivationTiming
                .OpponentBeforeCommitment);

        Assert.AreEqual(
            expectedEligibility,
            result.IsEligibleForPrerequisiteValidation);

        Assert.AreEqual(
            CardZone.Hand,
            controller.ZoneManager.GetZone(
                card.InstanceId));
    }

    [TestCase(SpecialActivationTiming.OwnTurnOpenPhase)]
    [TestCase(SpecialActivationTiming.OpponentBeforeCommitment)]
    public void Timing_WrongPlayer_IsRejected(
        SpecialActivationTiming timing)
    {
        MatchController controller = StartMatch();

        MatchState match = controller.Match;

        PlayerState owner =
            timing ==
                SpecialActivationTiming.OwnTurnOpenPhase
                    ? match.GetOpponent(
                        match.ActivePlayer.PlayerId)
                    : match.ActivePlayer;

        CardInstance card =
            RegisterSpecial(
                controller,
                owner,
                SpecialType.Intimidate);

        AdvanceToPhase(match, MatchPhase.Attack);

        var resolver = new SpecialCardResolver(
            EffectResolver.CreateForMatch(controller));

        var result = Validate(
            resolver,
            card,
            timing);

        Assert.AreEqual(
            SpecialActivationValidationOutcome
                .InvalidActivationContext,
            result.Outcome);
    }

    [TestCase(SpecialActivationTiming.OwnTurnOpenPhase)]
    [TestCase(SpecialActivationTiming.OpponentBeforeCommitment)]
    public void Timing_CommittedAttack_IsRejected(
        SpecialActivationTiming timing)
    {
        MatchController controller = StartMatch();

        MatchState match = controller.Match;

        PlayerState owner =
            timing ==
                SpecialActivationTiming.OwnTurnOpenPhase
                    ? match.ActivePlayer
                    : match.GetOpponent(
                        match.ActivePlayer.PlayerId);

        CardInstance card =
            RegisterSpecial(
                controller,
                owner,
                SpecialType.Intimidate);

        AdvanceToPhase(match, MatchPhase.Attack);

        Assert.IsTrue(match.TryBeginResolution());

        try
        {
            match.RecordAttackCommitment(
                match.ActivePlayer.PlayerId);
        }
        finally
        {
            match.TryEndResolution();
        }

        var resolver = new SpecialCardResolver(
            EffectResolver.CreateForMatch(controller));

        var result = Validate(
            resolver,
            card,
            timing);

        Assert.AreEqual(
            SpecialActivationValidationOutcome
                .InvalidActivationContext,
            result.Outcome);
    }

    [Test]
    public void Timing_ResolutionInProgress_IsRejected()
    {
        MatchController controller = StartMatch();

        MatchState match = controller.Match;

        CardInstance card =
            RegisterSpecial(
                controller,
                match.ActivePlayer,
                SpecialType.DigDeep);

        var resolver = new SpecialCardResolver(
            EffectResolver.CreateForMatch(controller));

        Assert.IsTrue(match.TryBeginResolution());

        try
        {
            var result = Validate(
                resolver,
                card,
                SpecialActivationTiming.OwnTurnOpenPhase);

            Assert.AreEqual(
                SpecialActivationValidationOutcome
                    .InvalidActivationContext,
                result.Outcome);
        }
        finally
        {
            match.TryEndResolution();
        }
    }

    [Test]
    public void Confused_BlocksRegularSpecialsDuringAffectedTurn()
    {
        MatchController controller = StartMatch();

        MatchState match = controller.Match;

        PlayerState source = match.ActivePlayer;

        PlayerState affected =
            match.GetOpponent(source.PlayerId);

        var definition =
            ScriptableObject.CreateInstance<EffectData>();

        effectDefinitions.Add(definition);

        var serialized =
            new SerializedObject(definition);

        serialized.FindProperty("finisherType")
            .intValue = (int)FinisherType.Confused;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        var confused = new EffectInstance(
            1,
            source.PlayerId,
            affected.PlayerId,
            definition,
            match.TurnNumber,
            match.RoundNumber);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Applied,
            affected.Effects.TryApplyEffect(confused));

        EffectResolver effects =
            EffectResolver.CreateForMatch(controller);

        var resolver =
            new SpecialCardResolver(effects);

        CardInstance card =
            RegisterSpecial(
                controller,
                affected,
                SpecialType.Intimidate);

        AdvanceToPhase(match, MatchPhase.Attack);

        // Confused is not yet active during the affected
        // player's upcoming turn.
        var beforeAffectedTurn = Validate(
            resolver,
            card,
            SpecialActivationTiming
                .OpponentBeforeCommitment);

        Assert.IsTrue(
            beforeAffectedTurn
                .IsEligibleForPrerequisiteValidation);

        AdvanceToPhase(match, MatchPhase.End);

        Assert.IsTrue(
            match.TryBeginNextTurn(
                affected.PlayerId,
                match.TurnNumber + 1,
                match.RoundNumber));

        Assert.IsTrue(
            effects.TryBindTurnStartEffects(
                affected.PlayerId,
                match.TurnNumber,
                match.RoundNumber));

        var duringAffectedTurn = Validate(
            resolver,
            card,
            SpecialActivationTiming.OwnTurnOpenPhase);

        Assert.AreEqual(
            SpecialActivationValidationOutcome
                .SpecialsPrevented,
            duringAffectedTurn.Outcome);

        Assert.AreEqual(
            CardZone.Hand,
            controller.ZoneManager.GetZone(
                card.InstanceId));

        Assert.IsTrue(
            resolver.Allowances.TryGetAllowance(
                affected.PlayerId,
                out _,
                out int uses));

        Assert.AreEqual(0, uses);
    }

    [Test]
    public void OpponentPreCommitment_OutsideAttackPhase_IsRejected()
    {
        MatchController controller = StartMatch();

        PlayerState owner =
            controller.Match.GetOpponent(
                controller.ActivePlayer.PlayerId);

        CardInstance card =
            RegisterSpecial(
                controller,
                owner,
                SpecialType.Intimidate);

        var resolver = new SpecialCardResolver(
            EffectResolver.CreateForMatch(controller));

        var result = Validate(
            resolver,
            card,
            SpecialActivationTiming
                .OpponentBeforeCommitment);

        Assert.AreEqual(
            SpecialActivationValidationOutcome
                .InvalidActivationContext,
            result.Outcome);
    }
}
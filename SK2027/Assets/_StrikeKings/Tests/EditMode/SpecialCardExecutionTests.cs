using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public sealed partial class SpecialCardExecutionTests :
    MatchFoundationIntegrationFixture
{
    private CardInstance RegisterExecutionSpecial(
        MatchController controller,
        SpecialType special)
    {
        var definition =
            (SpecialCardData)CreateDefinition(
                CardType.Special,
                $"execution_{special}");

        var serialized =
            new SerializedObject(definition);

        serialized.FindProperty("specialType")
            .intValue = (int)special;

        serialized.FindProperty("triggers")
            .intValue = (int)SpecialTrigger.OwnTurn;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        var card = new CardInstance(
            1000,
            controller.ActivePlayer.PlayerId,
            definition);

        controller.ZoneManager.RegisterCard(
            card,
            CardZone.Hand);

        return card;
    }

    private static EffectData CreateExecutionDefinition(
        SpecialType special,
        FightOrFlightChoice choice =
            FightOrFlightChoice.None)
    {
        var definition =
            ScriptableObject.CreateInstance<EffectData>();

        var serialized =
            new SerializedObject(definition);

        serialized.FindProperty("specialType")
            .intValue = (int)special;

        serialized.FindProperty("fightOrFlightChoice")
            .intValue = (int)choice;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        return definition;
    }

    private static SpecialCardResolver CreateExecutionResolver(
        MatchController controller)
    {
        return new SpecialCardResolver(
            new EffectResolver(
                controller.Match,
                controller.Attacks));
    }

    private static SpecialCardCommitment CommitExecutionSpecial(
        MatchController controller,
        SpecialCardResolver resolver,
        CardInstance card,
        FightOrFlightChoice choice =
            FightOrFlightChoice.None)
    {
        var result = resolver.TryCommitOpenPhaseSpecial(
            card.OwnerId,
            card.InstanceId,
            controller.TurnNumber,
            controller.RoundNumber,
            SpecialActivationTiming.OwnTurnOpenPhase,
            choice);

        Assert.That(
            result.Success,
            Is.True,
            result.Outcome.ToString());

        return result.Commitment;
    }

    private static void ReleaseExecutionTest(
        MatchController controller,
        CardInstance card)
    {
        if (!controller.IsResolving)
            return;

        if (controller.ZoneManager.TryGetZone(
                card.InstanceId,
                out CardZone zone) &&
            zone == CardZone.Resolving)
        {
            controller.ZoneManager.TryTransferCard(
                card.InstanceId,
                CardZone.Resolving,
                CardZone.DiscardPile);
        }

        controller.Match.TryEndResolution();
    }

    private static void AdvanceToAttack(
        MatchController controller)
    {
        Assert.That(
            controller.Match.TryAdvancePhase(
                MatchPhase.EnergyPlacement),
            Is.True);

        Assert.That(
            controller.Match.TryAdvancePhase(
                MatchPhase.Attack),
            Is.True);
    }

    [TestCase(SpecialType.Flow)]
    [TestCase(SpecialType.Calculate)]
    [TestCase(SpecialType.BurnOut)]
    public void PersistentSpecial_ExecutesAndAwaitsFinalization(
        SpecialType special)
    {
        var controller = StartMatch();

        AdvanceToAttack(controller);

        var resolver =
            CreateExecutionResolver(controller);

        CardInstance card =
            RegisterExecutionSpecial(
                controller,
                special);

        EffectData definition =
            CreateExecutionDefinition(special);

        try
        {
            var commitment = CommitExecutionSpecial(
                controller,
                resolver,
                card);

            var result =
                resolver.TryExecuteCommittedSpecial(
                    commitment,
                    definition);

            Assert.That(
                result.Outcome,
                Is.EqualTo(
                    SpecialCardExecutionOutcome.Resolved));

            Assert.That(
                result.EffectResolution.HasValue,
                Is.True);

            Assert.That(
                result.EffectResolution.Value.Instance,
                Is.SameAs(
                    controller.ActivePlayer
                        .Effects.ActiveSpecial));

            Assert.That(
                commitment.State,
                Is.EqualTo(
                    SpecialCardCommitmentState
                        .AwaitingFinalization));

            Assert.That(
                controller.ZoneManager.GetZone(
                    card.InstanceId),
                Is.EqualTo(CardZone.Resolving));

            Assert.That(
                controller.IsResolving,
                Is.True);

            Assert.That(
                resolver.IsExecutingSpecial,
                Is.False);
        }
        finally
        {
            ReleaseExecutionTest(controller, card);
            Object.DestroyImmediate(definition);
        }
    }

    [TestCase(SpecialType.AdrenalineRush)]
    [TestCase(SpecialType.SecondWind)]
    public void ResourceSpecial_RestoresDurability(
        SpecialType special)
    {
        var controller = StartMatch();

        var owner = controller.ActivePlayer;

        owner.Durability.ApplyDamage(12);

        var resolver =
            CreateExecutionResolver(controller);

        var card = RegisterExecutionSpecial(
            controller,
            special);

        var definition =
            CreateExecutionDefinition(special);

        try
        {
            var commitment = CommitExecutionSpecial(
                controller,
                resolver,
                card);

            int durabilityBefore =
                owner.Durability.CurrentDurability;

            var result =
                resolver.TryExecuteCommittedSpecial(
                    commitment,
                    definition);

            Assert.That(
                result.Success,
                Is.True);

            Assert.That(
                owner.Durability.CurrentDurability,
                Is.GreaterThan(durabilityBefore));

            Assert.That(
                commitment.State,
                Is.EqualTo(
                    SpecialCardCommitmentState
                        .AwaitingFinalization));

            Assert.That(
                controller.ZoneManager.GetZone(
                    card.InstanceId),
                Is.EqualTo(CardZone.Resolving));
        }
        finally
        {
            ReleaseExecutionTest(controller, card);
            Object.DestroyImmediate(definition);
        }
    }

    [Test]
    public void DigDeep_ExecutesDrawEffect()
    {
        var controller = StartMatch();

        var owner = controller.ActivePlayer;

        var resolver =
            CreateExecutionResolver(controller);

        var card = RegisterExecutionSpecial(
            controller,
            SpecialType.DigDeep);

        var definition =
            CreateExecutionDefinition(
                SpecialType.DigDeep);

        try
        {
            var commitment = CommitExecutionSpecial(
                controller,
                resolver,
                card);

            int handBefore = owner.HandCount;

            var result =
                resolver.TryExecuteCommittedSpecial(
                    commitment,
                    definition);

            Assert.That(result.Success, Is.True);

            Assert.That(
                owner.HandCount,
                Is.EqualTo(handBefore + 3));

            Assert.That(
                commitment.State,
                Is.EqualTo(
                    SpecialCardCommitmentState
                        .AwaitingFinalization));

            Assert.That(
                owner.Effects.ActiveSpecial,
                Is.Null);
        }
        finally
        {
            ReleaseExecutionTest(controller, card);
            Object.DestroyImmediate(definition);
        }
    }

    [TestCase(1)]
    [TestCase(3)]
    public void Flight_ExecutesEnergyRetrieval(
        int availableEnergyCards)
    {
        var controller = StartMatch();

        var owner = controller.ActivePlayer;

        var resolver =
            CreateExecutionResolver(controller);

        var energyDefinition = CreateDefinition(
            CardType.Energy,
            "flight_execution_energy");

        for (int i = 0;
            i < availableEnergyCards;
            i++)
        {
            controller.ZoneManager.RegisterCard(
                new CardInstance(
                    1100 + i,
                    owner.PlayerId,
                    energyDefinition),
                CardZone.DiscardPile);
        }

        var card = RegisterExecutionSpecial(
            controller,
            SpecialType.FightOrFlight);

        var definition =
            CreateExecutionDefinition(
                SpecialType.FightOrFlight,
                FightOrFlightChoice.Flight);

        try
        {
            var commitment = CommitExecutionSpecial(
                controller,
                resolver,
                card,
                FightOrFlightChoice.Flight);

            int handBefore = owner.HandCount;

            var result =
                resolver.TryExecuteCommittedSpecial(
                    commitment,
                    definition);

            Assert.That(result.Success, Is.True);

            Assert.That(
                owner.HandCount,
                Is.EqualTo(
                    handBefore +
                    System.Math.Min(
                        availableEnergyCards,
                        2)));

            Assert.That(
                owner.Effects.ActiveSpecial,
                Is.Null);
        }
        finally
        {
            ReleaseExecutionTest(controller, card);
            Object.DestroyImmediate(definition);
        }
    }

    [TestCase(true)]
    [TestCase(false)]
    public void InvalidDefinition_DoesNotClaimExecution(
        bool useNull)
    {
        var controller = StartMatch();

        AdvanceToAttack(controller);

        var resolver =
            CreateExecutionResolver(controller);

        var card = RegisterExecutionSpecial(
            controller,
            SpecialType.Calculate);

        var correct = CreateExecutionDefinition(
            SpecialType.Calculate);

        var incorrect = CreateExecutionDefinition(
            SpecialType.Flow);

        try
        {
            var commitment = CommitExecutionSpecial(
                controller,
                resolver,
                card);

            var rejected =
                resolver.TryExecuteCommittedSpecial(
                    commitment,
                    useNull ? null : incorrect);

            Assert.That(
                rejected.Outcome,
                Is.EqualTo(
                    SpecialCardExecutionOutcome
                        .InvalidDefinition));

            Assert.That(
                commitment.State,
                Is.EqualTo(
                    SpecialCardCommitmentState.Committed));

            Assert.That(
                commitment.EffectResolution.HasValue,
                Is.False);

            Assert.That(
                resolver.TryExecuteCommittedSpecial(
                    commitment,
                    correct).Success,
                Is.True);
        }
        finally
        {
            ReleaseExecutionTest(controller, card);
            Object.DestroyImmediate(correct);
            Object.DestroyImmediate(incorrect);
        }
    }

    [Test]
    public void DuplicateExecution_IsRejected()
    {
        var controller = StartMatch();

        AdvanceToAttack(controller);

        var resolver =
            CreateExecutionResolver(controller);

        var card = RegisterExecutionSpecial(
            controller,
            SpecialType.Calculate);

        var definition =
            CreateExecutionDefinition(
                SpecialType.Calculate);

        try
        {
            var commitment = CommitExecutionSpecial(
                controller,
                resolver,
                card);

            var first =
                resolver.TryExecuteCommittedSpecial(
                    commitment,
                    definition);

            Assert.That(first.Success, Is.True);

            var instance =
                controller.ActivePlayer
                    .Effects.ActiveSpecial;

            var duplicate =
                resolver.TryExecuteCommittedSpecial(
                    commitment,
                    definition);

            Assert.That(
                duplicate.Outcome,
                Is.EqualTo(
                    SpecialCardExecutionOutcome
                        .InvalidState));

            Assert.That(
                controller.ActivePlayer
                    .Effects.ActiveSpecial,
                Is.SameAs(instance));
        }
        finally
        {
            ReleaseExecutionTest(controller, card);
            Object.DestroyImmediate(definition);
        }
    }

    [Test]
    public void ForeignResolver_CannotExecuteCommitment()
    {
        var controller = StartMatch();

        AdvanceToAttack(controller);

        var original =
            CreateExecutionResolver(controller);

        var foreign =
            CreateExecutionResolver(controller);

        var card = RegisterExecutionSpecial(
            controller,
            SpecialType.Calculate);

        var definition =
            CreateExecutionDefinition(
                SpecialType.Calculate);

        try
        {
            var commitment = CommitExecutionSpecial(
                controller,
                original,
                card);

            var rejected =
                foreign.TryExecuteCommittedSpecial(
                    commitment,
                    definition);

            Assert.That(
                rejected.Outcome,
                Is.EqualTo(
                    SpecialCardExecutionOutcome
                        .InvalidCommitment));

            Assert.That(
                commitment.State,
                Is.EqualTo(
                    SpecialCardCommitmentState.Committed));

            Assert.That(
                original.TryExecuteCommittedSpecial(
                    commitment,
                    definition).Success,
                Is.True);
        }
        finally
        {
            ReleaseExecutionTest(controller, card);
            Object.DestroyImmediate(definition);
        }
    }

    [Test]
    public void ReentrantExecutionDuringCommitment_IsRejected()
    {
        var controller = StartMatch();

        AdvanceToAttack(controller);

        var resolver =
            CreateExecutionResolver(controller);

        var card = RegisterExecutionSpecial(
            controller,
            SpecialType.Calculate);

        var definition =
            CreateExecutionDefinition(
                SpecialType.Calculate);

        SpecialCardExecutionOutcome observed =
            SpecialCardExecutionOutcome.None;

        void Observe(
            CardInstance changed,
            CardZone previous,
            CardZone current)
        {
            if (changed.InstanceId != card.InstanceId ||
                current != CardZone.Resolving)
            {
                return;
            }

            observed =
                resolver.TryExecuteCommittedSpecial(
                    resolver.ActiveCommitment,
                    definition).Outcome;
        }

        controller.ZoneManager.OnCardZoneChanged += Observe;

        try
        {
            var commitment = CommitExecutionSpecial(
                controller,
                resolver,
                card);

            Assert.That(
                observed,
                Is.EqualTo(
                    SpecialCardExecutionOutcome
                        .ExecutionInProgress));

            Assert.That(
                commitment.State,
                Is.EqualTo(
                    SpecialCardCommitmentState.Committed));

            Assert.That(
                resolver.TryExecuteCommittedSpecial(
                    commitment,
                    definition).Success,
                Is.True);
        }
        finally
        {
            controller.ZoneManager.OnCardZoneChanged -=
                Observe;

            ReleaseExecutionTest(controller, card);
            Object.DestroyImmediate(definition);
        }
    }
}
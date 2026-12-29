using NUnit.Framework;
using StrikeKings.Core;
using UnityEditor;

public sealed class SpecialCardCommitmentTests
    : MatchFoundationIntegrationFixture
{
    private int nextCardId = 10000;

    private CardInstance RegisterSpecial(
        MatchController controller,
        PlayerState owner,
        SpecialType special)
    {
        var definition =
            (SpecialCardData)CreateDefinition(
                CardType.Special,
                "special_commitment_test");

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

    private static SpecialCardResolver CreateResolver(
        MatchController controller)
    {
        return new SpecialCardResolver(
            EffectResolver.CreateForMatch(controller));
    }

    private static SpecialCardCommitmentResult Commit(
        SpecialCardResolver resolver,
        CardInstance card,
        FightOrFlightChoice choice =
            FightOrFlightChoice.None)
    {
        return resolver.TryCommitOpenPhaseSpecial(
            card.OwnerId,
            card.InstanceId,
            resolver.Match.TurnNumber,
            resolver.Match.RoundNumber,
            SpecialActivationTiming.OwnTurnOpenPhase,
            choice);
    }

    private static void ReleaseTestResolution(
        MatchController controller,
        SpecialCardResolver resolver)
    {
        SpecialCardCommitment commitment =
            resolver.ActiveCommitment;

        if (commitment != null &&
            controller.ZoneManager.GetZone(
                commitment.CardInstanceId) ==
                    CardZone.Resolving)
        {
            controller.ZoneManager.TryTransferCard(
                commitment.CardInstanceId,
                CardZone.Resolving,
                CardZone.DiscardPile);
        }

        if (controller.Match.IsResolving)
        {
            controller.Match.TryEndResolution();
        }
    }

    [Test]
    public void OpenCommitment_MovesCardAndSpendsAllowance()
    {
        MatchController controller = StartMatch();

        PlayerState owner = controller.ActivePlayer;

        CardInstance card =
            RegisterSpecial(
                controller,
                owner,
                SpecialType.Calculate);

        SpecialCardResolver resolver =
            CreateResolver(controller);

        try
        {
            int handBefore = owner.HandCount;

            SpecialCardCommitmentResult result =
                Commit(resolver, card);

            Assert.IsTrue(result.Success);

            Assert.AreSame(
                result.Commitment,
                resolver.ActiveCommitment);

            Assert.IsTrue(
                resolver.HasActiveCommitment);

            Assert.IsTrue(
                result.Commitment.OwnsMatchResolution);

            Assert.IsTrue(controller.Match.IsResolving);

            Assert.IsFalse(
                controller.Match.HasCommittedAttackThisTurn);

            Assert.AreEqual(
                SpecialCardCommitmentState.Committed,
                result.Commitment.State);

            Assert.AreEqual(
                CardZone.Resolving,
                controller.ZoneManager.GetZone(
                    card.InstanceId));

            Assert.AreEqual(
                handBefore - 1,
                owner.HandCount);

            Assert.IsTrue(
                resolver.Allowances.TryGetAllowance(
                    owner.PlayerId,
                    out _,
                    out int uses));

            Assert.AreEqual(1, uses);

            var duplicate = Commit(resolver, card);

            Assert.AreEqual(
                SpecialCardCommitmentOutcome
                    .CommitmentInProgress,
                duplicate.Outcome);

            Assert.IsTrue(
                resolver.OwnsCurrentCommitment(
                    result.Commitment));
        }
        finally
        {
            ReleaseTestResolution(
                controller,
                resolver);
        }
    }

    [Test]
    public void Commitment_ObserversSeeCommittedAccounting()
    {
        MatchController controller =
            StartMatch(
                fighterOne: "Greg",
                fighterTwo: "Greg");

        PlayerState owner = controller.ActivePlayer;

        CardInstance first =
            RegisterSpecial(
                controller,
                owner,
                SpecialType.Calculate);

        CardInstance second =
            RegisterSpecial(
                controller,
                owner,
                SpecialType.FightOrFlight);

        SpecialCardResolver resolver =
            CreateResolver(controller);

        bool observedCommitment = false;

        int observedUses = -1;

        SpecialCardCommitmentResult nested = default;

        controller.ZoneManager.OnCardZoneChanged +=
            (card, previous, current) =>
            {
                if (card.InstanceId != first.InstanceId ||
                    current != CardZone.Resolving)
                {
                    return;
                }

                observedCommitment =
                    resolver.ActiveCommitment != null &&
                    resolver.ActiveCommitment.CardInstanceId ==
                        first.InstanceId;

                resolver.Allowances.TryGetAllowance(
                    owner.PlayerId,
                    out _,
                    out observedUses);

                nested = Commit(
                    resolver,
                    second,
                    FightOrFlightChoice.Fight);
            };

        try
        {
            var result = Commit(resolver, first);

            Assert.IsTrue(result.Success);

            Assert.IsTrue(observedCommitment);

            Assert.AreEqual(1, observedUses);

            Assert.AreEqual(
                SpecialCardCommitmentOutcome
                    .CommitmentInProgress,
                nested.Outcome);

            Assert.AreEqual(
                CardZone.Hand,
                controller.ZoneManager.GetZone(
                    second.InstanceId));

            Assert.IsTrue(
                resolver.Allowances.TryGetAllowance(
                    owner.PlayerId,
                    out int allowance,
                    out int committedUses));

            Assert.AreEqual(2, allowance);
            Assert.AreEqual(1, committedUses);
        }
        finally
        {
            ReleaseTestResolution(
                controller,
                resolver);
        }
    }

    [TestCase(
        SpecialType.Block,
        FightOrFlightChoice.None)]
    [TestCase(
        SpecialType.FightOrFlight,
        FightOrFlightChoice.Flight)]
    [TestCase(
        SpecialType.SecondWind,
        FightOrFlightChoice.None)]
    public void Commitment_InvalidActivation_PreservesCardAndAllowance(
        SpecialType special,
        FightOrFlightChoice choice)
    {
        MatchController controller = StartMatch();

        PlayerState owner = controller.ActivePlayer;

        CardInstance card =
            RegisterSpecial(
                controller,
                owner,
                special);

        SpecialCardResolver resolver =
            CreateResolver(controller);

        var result = Commit(
            resolver,
            card,
            choice);

        Assert.AreEqual(
            SpecialCardCommitmentOutcome
                .ValidationRejected,
            result.Outcome);

        Assert.IsNull(resolver.ActiveCommitment);

        Assert.IsFalse(controller.Match.IsResolving);

        Assert.AreEqual(
            CardZone.Hand,
            controller.ZoneManager.GetZone(
                card.InstanceId));

        Assert.IsTrue(
            resolver.Allowances.TryGetAllowance(
                owner.PlayerId,
                out _,
                out int uses));

        Assert.AreEqual(0, uses);
    }

    [TestCase(1, 0)]
    [TestCase(0, 1)]
    public void Commitment_StaleContext_IsRejected(
        int turnOffset,
        int roundOffset)
    {
        MatchController controller = StartMatch();

        PlayerState owner = controller.ActivePlayer;

        CardInstance card =
            RegisterSpecial(
                controller,
                owner,
                SpecialType.Calculate);

        SpecialCardResolver resolver =
            CreateResolver(controller);

        var result =
            resolver.TryCommitOpenPhaseSpecial(
                owner.PlayerId,
                card.InstanceId,
                controller.TurnNumber + turnOffset,
                controller.RoundNumber + roundOffset,
                SpecialActivationTiming.OwnTurnOpenPhase);

        Assert.AreEqual(
            SpecialCardCommitmentOutcome
                .ValidationRejected,
            result.Outcome);

        Assert.AreEqual(
            SpecialActivationValidationOutcome.StaleContext,
            result.Validation.Outcome);

        Assert.AreEqual(
            CardZone.Hand,
            controller.ZoneManager.GetZone(
                card.InstanceId));

        Assert.IsFalse(controller.Match.IsResolving);
    }

    [Test]
    public void OpenCommitment_OtherUnresolvedCard_IsRejected()
    {
        MatchController controller = StartMatch();

        PlayerState owner = controller.ActivePlayer;

        CardInstance special =
            RegisterSpecial(
                controller,
                owner,
                SpecialType.Calculate);

        CardData definition =
            CreateDefinition(
                CardType.Attack,
                "other_unresolved_card");

        var unresolved = new CardInstance(
            nextCardId++,
            owner.PlayerId,
            definition);

        controller.ZoneManager.RegisterCard(
            unresolved,
            CardZone.Resolving);

        SpecialCardResolver resolver =
            CreateResolver(controller);

        var result = Commit(resolver, special);

        Assert.AreEqual(
            SpecialCardCommitmentOutcome
                .OtherResolutionPending,
            result.Outcome);

        Assert.AreEqual(
            CardZone.Hand,
            controller.ZoneManager.GetZone(
                special.InstanceId));

        Assert.IsFalse(controller.Match.IsResolving);
    }
}
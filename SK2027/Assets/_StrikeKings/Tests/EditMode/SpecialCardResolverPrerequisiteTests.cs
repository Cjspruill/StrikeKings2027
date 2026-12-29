using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;
using UnityEditor;
using UnityEngine;

public sealed class SpecialCardResolverPrerequisiteTests
    : MatchFoundationIntegrationFixture
{
    private readonly List<EffectData> effectDefinitions =
        new List<EffectData>();

    private int nextCardId = 10000;

    [TearDown]
    public void DestroyPrerequisiteEffectDefinitions()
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
                "special_prerequisite_test");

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

    private CardInstance RegisterEnergy(
        MatchController controller,
        PlayerState owner,
        CardZone zone = CardZone.Hand)
    {
        CardData definition =
            CreateDefinition(
                CardType.Energy,
                "prerequisite_test_energy");

        var card = new CardInstance(
            nextCardId++,
            owner.PlayerId,
            definition);

        controller.ZoneManager.RegisterCard(
            card,
            zone);

        return card;
    }

    private EffectData CreateEffect(
        SpecialType special = SpecialType.None,
        FinisherType finisher = FinisherType.None)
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

        effectDefinitions.Add(definition);

        Assert.IsTrue(definition.IsValidDefinition);

        return definition;
    }

    private static SpecialCardResolver CreateResolver(
        MatchController controller)
    {
        return new SpecialCardResolver(
            EffectResolver.CreateForMatch(controller));
    }

    private static SpecialActivationValidationResult Validate(
        SpecialCardResolver resolver,
        CardInstance card,
        FightOrFlightChoice choice =
            FightOrFlightChoice.None)
    {
        return resolver
            .ValidateOpenPhaseActivationForCommitment(
                card.OwnerId,
                card.InstanceId,
                resolver.Match.TurnNumber,
                resolver.Match.RoundNumber,
                SpecialActivationTiming.OwnTurnOpenPhase,
                choice);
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

    [Test]
    public void DeepBreath_NoEnergyInHand_IsRejected()
    {
        MatchController controller = StartMatch();

        PlayerState owner = controller.ActivePlayer;

        RecordEnergyRemoval(owner);

        CardInstance special =
            RegisterSpecial(
                controller,
                owner,
                SpecialType.DeepBreath);

        var result = Validate(
            CreateResolver(controller),
            special);

        Assert.AreEqual(
            SpecialActivationValidationOutcome
                .EnergyCardRequired,
            result.Outcome);
    }

    private static void RecordEnergyRemoval(
        PlayerState owner)
    {
        CardTransferRequest[] requests =
            owner.GetCardsInZone(CardZone.Hand)
                .Where(card =>
                    card.CardType == CardType.Energy)
                .Select(card =>
                    new CardTransferRequest(
                        card.InstanceId,
                        CardZone.Hand,
                        CardZone.DiscardPile))
                .ToArray();

        if (requests.Length > 0)
        {
            Assert.IsTrue(
                owner.ZoneManager.TryTransferCards(
                    requests));
        }
    }

    [Test]
    public void DeepBreath_UsedNormalAllowance_IsEligible()
    {
        MatchController controller = StartMatch();

        PlayerState owner = controller.ActivePlayer;

        for (int i = 0; i < 2; i++)
        {
            CardInstance energy =
                RegisterEnergy(controller, owner);

            Assert.IsTrue(
                owner.Energy.TryPlaceEnergy(
                    energy.InstanceId));
        }

        RegisterEnergy(controller, owner);

        Assert.AreEqual(
            0,
            owner.Energy.RemainingPlacementAllowance);

        CardInstance special =
            RegisterSpecial(
                controller,
                owner,
                SpecialType.DeepBreath);

        var result = Validate(
            CreateResolver(controller),
            special);

        Assert.IsTrue(
            result.IsEligibleForCommitment);

        Assert.AreEqual(
            2,
            owner.Energy.EnergyPlacedThisTurn);

        Assert.AreEqual(
            2,
            owner.Energy.PlacementAllowance);
    }

    [Test]
    public void DeepBreath_FullEnergyCapacity_IsRejected()
    {
        MatchController controller = StartMatch();

        PlayerState owner = controller.ActivePlayer;

        for (int i = 0; i < EnergySystem.MaxEnergy; i++)
        {
            RegisterEnergy(
                controller,
                owner,
                CardZone.Energy);
        }

        RegisterEnergy(controller, owner);

        CardInstance special =
            RegisterSpecial(
                controller,
                owner,
                SpecialType.DeepBreath);

        var result = Validate(
            CreateResolver(controller),
            special);

        Assert.AreEqual(
            SpecialActivationValidationOutcome
                .EnergyCapacityFull,
            result.Outcome);
    }

    [TestCase(FinisherType.Drained, true)]
    [TestCase(FinisherType.Paralyzed, false)]
    public void DeepBreath_RespectsFinisherRestrictions(
        FinisherType finisher,
        bool expectedEligibility)
    {
        MatchController controller = StartMatch();

        MatchState match = controller.Match;

        PlayerState source = match.ActivePlayer;

        PlayerState owner =
            match.GetOpponent(source.PlayerId);

        var effect = new EffectInstance(
            1,
            source.PlayerId,
            owner.PlayerId,
            CreateEffect(finisher: finisher),
            match.TurnNumber,
            match.RoundNumber);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Applied,
            owner.Effects.TryApplyEffect(effect));

        AdvanceToNextTurn(match);

        EffectResolver effects =
            EffectResolver.CreateForMatch(controller);

        Assert.IsTrue(
            effects.TryBindTurnStartEffects(
                owner.PlayerId,
                match.TurnNumber,
                match.RoundNumber));

        RegisterEnergy(controller, owner);

        CardInstance special =
            RegisterSpecial(
                controller,
                owner,
                SpecialType.DeepBreath);

        var resolver = new SpecialCardResolver(effects);

        var result = Validate(resolver, special);

        Assert.AreEqual(
            expectedEligibility,
            result.IsEligibleForCommitment);

        if (!expectedEligibility)
        {
            Assert.AreEqual(
                SpecialActivationValidationOutcome
                    .EnergyPlacementPrevented,
                result.Outcome);
        }
    }

    [Test]
    public void DeepBreath_RefreshDoesNotStackPlacementAllowance()
    {
        MatchController controller = StartMatch();

        PlayerState owner = controller.ActivePlayer;

        EffectResolver effects =
            EffectResolver.CreateForMatch(controller);

        Assert.IsTrue(
            effects.TryResolvePersistentEffect(
                owner.PlayerId,
                owner.PlayerId,
                CreateEffect(SpecialType.DeepBreath),
                controller.TurnNumber,
                controller.RoundNumber).Success);

        owner.Energy.SetPlacementAllowance(3);

        for (int i = 0; i < 3; i++)
        {
            CardInstance energy =
                RegisterEnergy(controller, owner);

            Assert.IsTrue(
                owner.Energy.TryPlaceEnergy(
                    energy.InstanceId));
        }

        RegisterEnergy(controller, owner);

        CardInstance special =
            RegisterSpecial(
                controller,
                owner,
                SpecialType.DeepBreath);

        var resolver = new SpecialCardResolver(effects);

        var result = Validate(resolver, special);

        Assert.AreEqual(
            SpecialActivationValidationOutcome
                .EnergyPlacementAllowanceExhausted,
            result.Outcome);
    }

    [Test]
    public void Flight_NoDiscardedEnergy_IsRejected()
    {
        MatchController controller = StartMatch();

        PlayerState owner = controller.ActivePlayer;

        CardInstance special =
            RegisterSpecial(
                controller,
                owner,
                SpecialType.FightOrFlight);

        var result = Validate(
            CreateResolver(controller),
            special,
            FightOrFlightChoice.Flight);

        Assert.AreEqual(
            SpecialActivationValidationOutcome
                .NoDiscardedEnergy,
            result.Outcome);
    }

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public void Flight_AvailableDiscardedEnergy_IsEligible(
        int energyCount)
    {
        MatchController controller = StartMatch();

        PlayerState owner = controller.ActivePlayer;

        for (int i = 0; i < energyCount; i++)
        {
            RegisterEnergy(
                controller,
                owner,
                CardZone.DiscardPile);
        }

        CardInstance special =
            RegisterSpecial(
                controller,
                owner,
                SpecialType.FightOrFlight);

        var resolver = CreateResolver(controller);

        int previousHand = owner.HandCount;

        var result = Validate(
            resolver,
            special,
            FightOrFlightChoice.Flight);

        Assert.IsTrue(
            result.IsEligibleForCommitment);

        Assert.AreEqual(
            energyCount,
            owner.Cards.Discard.GetCardCount(
                CardType.Energy));

        Assert.AreEqual(
            previousHand,
            owner.HandCount);

        Assert.IsTrue(
            resolver.Allowances.TryGetAllowance(
                owner.PlayerId,
                out _,
                out int uses));

        Assert.AreEqual(0, uses);
    }

    [Test]
    public void Flight_OpponentDiscardedEnergy_DoesNotQualify()
    {
        MatchController controller = StartMatch();

        PlayerState owner = controller.ActivePlayer;

        PlayerState opponent =
            controller.Match.GetOpponent(
                owner.PlayerId);

        RegisterEnergy(
            controller,
            opponent,
            CardZone.DiscardPile);

        CardInstance special =
            RegisterSpecial(
                controller,
                owner,
                SpecialType.FightOrFlight);

        var result = Validate(
            CreateResolver(controller),
            special,
            FightOrFlightChoice.Flight);

        Assert.AreEqual(
            SpecialActivationValidationOutcome
                .NoDiscardedEnergy,
            result.Outcome);
    }

    [TestCase(SpecialType.SecondWind, false)]
    [TestCase(SpecialType.AdrenalineRush, true)]
    public void Recovery_AtMaximumDurability_ValidatesCorrectly(
        SpecialType specialType,
        bool expectedEligibility)
    {
        MatchController controller = StartMatch();

        PlayerState owner = controller.ActivePlayer;

        Assert.IsTrue(owner.Durability.IsAtMaximum);

        CardInstance special =
            RegisterSpecial(
                controller,
                owner,
                specialType);

        var result = Validate(
            CreateResolver(controller),
            special);

        Assert.AreEqual(
            expectedEligibility,
            result.IsEligibleForCommitment);

        if (!expectedEligibility)
        {
            Assert.AreEqual(
                SpecialActivationValidationOutcome
                    .DurabilityAtMaximum,
                result.Outcome);
        }
    }

    [Test]
    public void SecondWind_MissingDurability_IsEligible()
    {
        MatchController controller = StartMatch();

        PlayerState owner = controller.ActivePlayer;

        Assert.IsTrue(
            owner.ResourceResolver
                .TryApplyDamage(1).Success);

        CardInstance special =
            RegisterSpecial(
                controller,
                owner,
                SpecialType.SecondWind);

        var result = Validate(
            CreateResolver(controller),
            special);

        Assert.IsTrue(
            result.IsEligibleForCommitment);
    }

    [TestCase(0)]
    [TestCase(1)]
    public void DigDeep_InsufficientDrawPile_AllowsNormalResolution(
        int remainingCards)
    {
        MatchController controller = StartMatch();

        PlayerState owner = controller.ActivePlayer;

        CardTransferRequest[] requests =
            owner.GetCardsInZone(CardZone.DrawPile)
                .Skip(remainingCards)
                .Select(card =>
                    new CardTransferRequest(
                        card.InstanceId,
                        CardZone.DrawPile,
                        CardZone.Hand))
                .ToArray();

        Assert.IsTrue(
            owner.ZoneManager.TryTransferCards(requests));

        CardInstance special =
            RegisterSpecial(
                controller,
                owner,
                SpecialType.DigDeep);

        Assert.AreEqual(
            remainingCards,
            owner.DeckCount);

        var result = Validate(
            CreateResolver(controller),
            special);

        Assert.IsTrue(
            result.IsEligibleForCommitment);

        Assert.AreEqual(
            remainingCards,
            owner.DeckCount);
    }

    [Test]
    public void BurnOut_Stunned_DoesNotRemoveFinisher()
    {
        MatchController controller = StartMatch();

        MatchState match = controller.Match;

        PlayerState source = match.ActivePlayer;

        PlayerState owner =
            match.GetOpponent(source.PlayerId);

        var stunned = new EffectInstance(
            1,
            source.PlayerId,
            owner.PlayerId,
            CreateEffect(finisher: FinisherType.Stunned),
            match.TurnNumber,
            match.RoundNumber);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Applied,
            owner.Effects.TryApplyEffect(stunned));

        AdvanceToNextTurn(match);

        AdvanceToAttack(match);

        EffectResolver effects =
            EffectResolver.CreateForMatch(controller);

        Assert.IsTrue(
            effects.TryBindAttackPhaseEffects(
                owner.PlayerId,
                match.TurnNumber,
                match.RoundNumber));

        CardInstance special =
            RegisterSpecial(
                controller,
                owner,
                SpecialType.BurnOut);

        var result = Validate(
            new SpecialCardResolver(effects),
            special);

        Assert.IsTrue(
            result.IsEligibleForCommitment);

        Assert.AreSame(
            stunned,
            owner.Effects.ActiveFinisher);

        Assert.IsTrue(stunned.IsActive);
    }

    [Test]
    public void Prerequisites_FailedTiming_RemainsRejected()
    {
        MatchController controller = StartMatch();

        PlayerState owner = controller.ActivePlayer;

        CardInstance special =
            RegisterSpecial(
                controller,
                owner,
                SpecialType.Evade);

        var result = Validate(
            CreateResolver(controller),
            special);

        Assert.AreEqual(
            SpecialActivationValidationOutcome
                .InvalidActivationTiming,
            result.Outcome);
    }

    [Test]
    public void Prerequisites_ResourceOperationInProgress_IsRejected()
    {
        MatchController controller = StartMatch();

        PlayerState owner = controller.ActivePlayer;

        CardInstance special =
            RegisterSpecial(
                controller,
                owner,
                SpecialType.SecondWind);

        var resolver = CreateResolver(controller);

        SpecialActivationValidationResult nested =
            default;

        owner.ResourceResolver
            .OnResourceTransactionCommitted += _ =>
            {
                nested = Validate(resolver, special);
            };

        Assert.IsTrue(
            owner.ResourceResolver
                .TryApplyDamage(1).Success);

        Assert.AreEqual(
            SpecialActivationValidationOutcome
                .OperationInProgress,
            nested.Outcome);
    }
}
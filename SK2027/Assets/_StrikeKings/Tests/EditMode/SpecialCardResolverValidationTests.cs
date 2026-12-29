using NUnit.Framework;
using StrikeKings.Core;
using UnityEditor;

public sealed class SpecialCardResolverValidationTests
    : MatchFoundationIntegrationFixture
{
    private int nextCardId = 10000;

    private CardInstance RegisterSpecial(
        MatchController controller,
        PlayerState owner,
        SpecialType special,
        CardZone zone = CardZone.Hand,
        int energyCost = 0)
    {
        var definition =
            (SpecialCardData)CreateDefinition(
                CardType.Special,
                "special_validation_test");

        var serialized =
            new SerializedObject(definition);

        serialized.FindProperty("specialType")
            .intValue = (int)special;

        serialized.FindProperty("energyCost")
            .intValue = energyCost;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        var card = new CardInstance(
            nextCardId++,
            owner.PlayerId,
            definition);

        controller.ZoneManager.RegisterCard(
            card,
            zone);

        return card;
    }

    private static SpecialCardResolver CreateResolver(
        MatchController controller)
    {
        return new SpecialCardResolver(
            EffectResolver.CreateForMatch(controller));
    }

    private static SpecialActivationValidationResult Validate(
        SpecialCardResolver resolver,
        int playerId,
        int cardId,
        FightOrFlightChoice choice =
            FightOrFlightChoice.None)
    {
        return resolver.ValidateCommonActivation(
            playerId,
            cardId,
            resolver.Match.TurnNumber,
            resolver.Match.RoundNumber,
            choice);
    }

    [TestCase(SpecialType.BiteDown)]
    [TestCase(SpecialType.Evade)]
    [TestCase(SpecialType.Block)]
    [TestCase(SpecialType.DigDeep)]
    [TestCase(SpecialType.DeepBreath)]
    [TestCase(SpecialType.PerfectBlock)]
    [TestCase(SpecialType.Intimidate)]
    [TestCase(SpecialType.SideStep)]
    [TestCase(SpecialType.Flow)]
    [TestCase(SpecialType.Calculate)]
    [TestCase(SpecialType.AdrenalineRush)]
    [TestCase(SpecialType.BurnOut)]
    [TestCase(SpecialType.SecondWind)]
    public void CommonValidation_SupportedSpecial_IsEligible(
        SpecialType special)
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

        var result = Validate(
            resolver,
            owner.PlayerId,
            card.InstanceId);

        Assert.IsTrue(
            result.IsEligibleForTimingValidation);

        Assert.AreSame(card, result.Card);

        Assert.AreEqual(
            1,
            result.RemainingAllowance);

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

    [TestCase(FightOrFlightChoice.Fight)]
    [TestCase(FightOrFlightChoice.Flight)]
    public void CommonValidation_FightOrFlight_RequiresValidChoice(
        FightOrFlightChoice choice)
    {
        MatchController controller = StartMatch();

        PlayerState owner = controller.ActivePlayer;

        CardInstance card =
            RegisterSpecial(
                controller,
                owner,
                SpecialType.FightOrFlight);

        SpecialCardResolver resolver =
            CreateResolver(controller);

        var result = Validate(
            resolver,
            owner.PlayerId,
            card.InstanceId,
            choice);

        Assert.IsTrue(
            result.IsEligibleForTimingValidation);

        Assert.AreEqual(choice, result.Choice);
    }

    [TestCase(
        SpecialType.FightOrFlight,
        FightOrFlightChoice.None)]
    [TestCase(
        SpecialType.Flow,
        FightOrFlightChoice.Fight)]
    [TestCase(
        SpecialType.Flow,
        FightOrFlightChoice.Flight)]
    public void CommonValidation_InvalidChoice_IsRejected(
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

        var result = Validate(
            CreateResolver(controller),
            owner.PlayerId,
            card.InstanceId,
            choice);

        Assert.AreEqual(
            SpecialActivationValidationOutcome.InvalidChoice,
            result.Outcome);
    }

    [TestCase(SpecialType.None)]
    [TestCase(SpecialType.Taunt)]
    [TestCase((SpecialType)999)]
    public void CommonValidation_UnsupportedSpecial_IsRejected(
        SpecialType special)
    {
        MatchController controller = StartMatch();

        PlayerState owner = controller.ActivePlayer;

        CardInstance card =
            RegisterSpecial(
                controller,
                owner,
                special);

        var result = Validate(
            CreateResolver(controller),
            owner.PlayerId,
            card.InstanceId);

        Assert.AreEqual(
            SpecialActivationValidationOutcome
                .UnsupportedSpecial,
            result.Outcome);
    }

    [TestCase(CardZone.DrawPile)]
    [TestCase(CardZone.DiscardPile)]
    public void CommonValidation_CardOutsideHand_IsRejected(
        CardZone zone)
    {
        MatchController controller = StartMatch();

        PlayerState owner = controller.ActivePlayer;

        CardInstance card =
            RegisterSpecial(
                controller,
                owner,
                SpecialType.Calculate,
                zone);

        var result = Validate(
            CreateResolver(controller),
            owner.PlayerId,
            card.InstanceId);

        Assert.AreEqual(
            SpecialActivationValidationOutcome
                .CardNotInHand,
            result.Outcome);
    }

    [Test]
    public void CommonValidation_WrongOwner_IsRejected()
    {
        MatchController controller = StartMatch();

        CardInstance card =
            RegisterSpecial(
                controller,
                controller.PlayerOne,
                SpecialType.Calculate);

        var result = Validate(
            CreateResolver(controller),
            controller.PlayerTwo.PlayerId,
            card.InstanceId);

        Assert.AreEqual(
            SpecialActivationValidationOutcome
                .WrongCardOwner,
            result.Outcome);
    }

    [Test]
    public void CommonValidation_UnknownCard_IsRejected()
    {
        MatchController controller = StartMatch();

        var result = Validate(
            CreateResolver(controller),
            controller.ActivePlayer.PlayerId,
            int.MaxValue);

        Assert.AreEqual(
            SpecialActivationValidationOutcome.UnknownCard,
            result.Outcome);
    }

    [Test]
    public void CommonValidation_NowOrNever_IsRejected()
    {
        MatchController controller = StartMatch();

        PlayerState owner = controller.ActivePlayer;

        CardData definition =
            CreateDefinition(
                CardType.NowOrNever,
                "now_or_never_validation_test");

        var card = new CardInstance(
            nextCardId++,
            owner.PlayerId,
            definition);

        controller.ZoneManager.RegisterCard(
            card,
            CardZone.Hand);

        var result = Validate(
            CreateResolver(controller),
            owner.PlayerId,
            card.InstanceId);

        Assert.AreEqual(
            SpecialActivationValidationOutcome
                .InvalidCardType,
            result.Outcome);
    }

    [Test]
    public void CommonValidation_UnsupportedCost_IsRejected()
    {
        MatchController controller = StartMatch();

        PlayerState owner = controller.ActivePlayer;

        CardInstance card =
            RegisterSpecial(
                controller,
                owner,
                SpecialType.Calculate,
                energyCost: 1);

        var result = Validate(
            CreateResolver(controller),
            owner.PlayerId,
            card.InstanceId);

        Assert.AreEqual(
            SpecialActivationValidationOutcome
                .UnsupportedEnergyCost,
            result.Outcome);
    }

    [Test]
    public void CommonValidation_ExhaustedAllowance_IsRejected()
    {
        MatchController controller = StartMatch();

        PlayerState owner = controller.ActivePlayer;

        SpecialCardResolver resolver =
            CreateResolver(controller);

        Assert.IsTrue(
            resolver.Allowances.TryRecordCommittedUse(
                owner.PlayerId,
                controller.TurnNumber,
                controller.RoundNumber));

        CardInstance card =
            RegisterSpecial(
                controller,
                owner,
                SpecialType.Calculate);

        var result = Validate(
            resolver,
            owner.PlayerId,
            card.InstanceId);

        Assert.AreEqual(
            SpecialActivationValidationOutcome
                .AllowanceExhausted,
            result.Outcome);

        Assert.AreEqual(
            CardZone.Hand,
            controller.ZoneManager.GetZone(
                card.InstanceId));
    }
}
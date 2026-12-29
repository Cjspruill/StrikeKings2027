using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

public class MatchEffectResourceIntegrationTests
    : MatchFoundationIntegrationFixture
{
    private static PlayerState BeginTurn(
        MatchController controller)
    {
        PlayerState player = controller.ActivePlayer;

        Assert.IsTrue(
            controller.ResolveBeginDraw(
                player.PlayerId).Success);

        return player;
    }

    private static void FinishTurn(
        MatchController controller)
    {
        int playerId =
            controller.ActivePlayer.PlayerId;

        Assert.IsTrue(
            controller.CompleteEnergyPhase(
                playerId).Success);

        Assert.IsTrue(
            controller.CompleteAttackPhase(
                playerId).Success);

        Assert.IsTrue(
            controller.ResolveCleanupExchange(
                playerId,
                null).Success);

        int required =
            controller.GetRequiredCleanupDiscardCount(
                playerId).Value;

        int[] selection =
            controller.GetEligibleMandatoryCleanupCards(
                    playerId)
                .Take(required)
                .Select(card => card.InstanceId)
                .ToArray();

        Assert.AreEqual(required, selection.Length);

        Assert.IsTrue(
            controller.ResolveMandatoryCleanup(
                playerId,
                selection).Success);

        Assert.IsTrue(
            controller.CompleteEndPhase(
                playerId).Success);
    }

    private static void SeedFinisher(
        MatchController controller,
        PlayerState source,
        PlayerState target,
        EffectData definition)
    {
        var instance = new EffectInstance(
            10000,
            source.PlayerId,
            target.PlayerId,
            definition,
            controller.TurnNumber,
            controller.RoundNumber);

        Assert.That(
            target.Effects.TryApplyEffect(instance),
            Is.Not.EqualTo(
                EffectSlotChangeOutcome.Rejected));
    }

    private static void ActivateSpecial(
        MatchController controller,
        PlayerState player,
        EffectData definition)
    {
        var result =
            controller.Effects.TryResolvePersistentEffect(
                player.PlayerId,
                player.PlayerId,
                definition,
                controller.TurnNumber,
                controller.RoundNumber);

        Assert.That(
            result.Outcome,
            Is.EqualTo(
                EffectResolutionOutcome.Resolved));
    }

    private static CardInstance[] PrepareEnergyCards(
        MatchController controller,
        PlayerState player,
        int required)
    {
        int currentCount =
            player.GetCardsInZone(CardZone.Hand)
                .Count(card =>
                    card.CardType == CardType.Energy);

        int additional =
            System.Math.Max(
                0,
                required - currentCount);

        var available =
            player.GetCardsInZone(CardZone.DrawPile)
                .Where(card =>
                    card.CardType == CardType.Energy)
                .Take(additional)
                .ToArray();

        Assert.AreEqual(additional, available.Length);

        foreach (CardInstance card in available)
        {
            Assert.IsTrue(
                controller.ZoneManager.TryTransferCard(
                    card.InstanceId,
                    CardZone.DrawPile,
                    CardZone.Hand));
        }

        return player.GetCardsInZone(CardZone.Hand)
            .Where(card =>
                card.CardType == CardType.Energy)
            .Take(required)
            .ToArray();
    }

    private static void PrepareStoredEnergy(
        MatchController controller,
        PlayerState player,
        int quantity)
    {
        var cards =
            player.GetCardsInZone(CardZone.DrawPile)
                .Where(card =>
                    card.CardType == CardType.Energy)
                .Take(quantity)
                .ToArray();

        Assert.AreEqual(quantity, cards.Length);

        foreach (CardInstance card in cards)
        {
            Assert.IsTrue(
                controller.ZoneManager.TryTransferCard(
                    card.InstanceId,
                    CardZone.DrawPile,
                    CardZone.Energy));
        }
    }

    private static PlayerState PrepareAffectedTurn(
        MatchController controller,
        EffectData definition)
    {
        PlayerState source = BeginTurn(controller);

        PlayerState target =
            controller.Match.GetOpponent(
                source.PlayerId);

        SeedFinisher(
            controller,
            source,
            target,
            definition);

        FinishTurn(controller);

        Assert.AreSame(
            target,
            BeginTurn(controller));

        return target;
    }

    [TestCase(FinisherType.None, false, 2)]
    [TestCase(FinisherType.None, true, 3)]
    [TestCase(FinisherType.Drained, false, 1)]
    [TestCase(FinisherType.Drained, true, 2)]
    [TestCase(FinisherType.Paralyzed, false, 0)]
    [TestCase(FinisherType.Paralyzed, true, 0)]
    public void PlacementAllowance_UsesLiveEffects(
        FinisherType finisher,
        bool deepBreath,
        int expected)
    {
        using var catalog =
            new EffectCatalogTestFixture();

        MatchController controller = StartMatch();

        PlayerState player =
            finisher == FinisherType.None
                ? BeginTurn(controller)
                : PrepareAffectedTurn(
                    controller,
                    catalog.GetFinisher(finisher));

        if (deepBreath)
        {
            ActivateSpecial(
                controller,
                player,
                catalog.GetSpecial(
                    SpecialType.DeepBreath));
        }

        CardInstance[] cards =
            PrepareEnergyCards(
                controller,
                player,
                4);

        Assert.AreEqual(
            expected,
            player.Energy.PlacementAllowance);

        for (int i = 0; i < cards.Length; i++)
        {
            bool allowed = i < expected;

            int instanceId = cards[i].InstanceId;

            Assert.AreEqual(
                allowed,
                controller.CanPlaceEnergy(
                    player.PlayerId,
                    instanceId));

            Assert.AreEqual(
                allowed,
                controller.GetEligibleEnergyCards(
                        player.PlayerId)
                    .Any(card =>
                        card.InstanceId == instanceId));

            Assert.AreEqual(
                allowed,
                controller.ResolveEnergyPlacement(
                    player.PlayerId,
                    instanceId).Success);

            Assert.AreEqual(
                allowed
                    ? CardZone.Energy
                    : CardZone.Hand,
                controller.ZoneManager.GetZone(
                    instanceId));
        }

        Assert.AreEqual(
            expected,
            player.Energy.EnergyPlacedThisTurn);

        Assert.AreEqual(
            expected,
            player.Energy.AvailableEnergy);

        Assert.AreEqual(
            0,
            player.Energy.RemainingPlacementAllowance);
    }

    [Test]
    public void DeepBreath_AfterTwoPlacements_EnablesThird()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        MatchController controller = StartMatch();

        PlayerState player = BeginTurn(controller);

        var cards = PrepareEnergyCards(
            controller,
            player,
            3);

        Assert.IsTrue(
            controller.ResolveEnergyPlacement(
                player.PlayerId,
                cards[0].InstanceId).Success);

        Assert.IsTrue(
            controller.ResolveEnergyPlacement(
                player.PlayerId,
                cards[1].InstanceId).Success);

        Assert.IsFalse(
            controller.CanPlaceEnergy(
                player.PlayerId,
                cards[2].InstanceId));

        ActivateSpecial(
            controller,
            player,
            catalog.GetSpecial(
                SpecialType.DeepBreath));

        Assert.AreEqual(
            1,
            player.Energy.RemainingPlacementAllowance);

        Assert.IsTrue(
            controller.ResolveEnergyPlacement(
                player.PlayerId,
                cards[2].InstanceId).Success);

        Assert.AreEqual(
            3,
            player.Energy.AvailableEnergy);
    }

    [Test]
    public void ReplacingDeepBreath_PreservesPlacedEnergy()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        MatchController controller = StartMatch();

        PlayerState player = BeginTurn(controller);

        var cards = PrepareEnergyCards(
            controller,
            player,
            4);

        ActivateSpecial(
            controller,
            player,
            catalog.GetSpecial(
                SpecialType.DeepBreath));

        for (int i = 0; i < 3; i++)
        {
            Assert.IsTrue(
                controller.ResolveEnergyPlacement(
                    player.PlayerId,
                    cards[i].InstanceId).Success);
        }

        ActivateSpecial(
            controller,
            player,
            catalog.GetSpecial(
                SpecialType.Intimidate));

        Assert.AreEqual(
            2,
            player.Energy.PlacementAllowance);

        Assert.AreEqual(
            3,
            player.Energy.EnergyPlacedThisTurn);

        Assert.AreEqual(
            3,
            player.Energy.AvailableEnergy);

        Assert.AreEqual(
            0,
            player.Energy.RemainingPlacementAllowance);

        Assert.IsFalse(
            controller.CanPlaceEnergy(
                player.PlayerId,
                cards[3].InstanceId));
    }

    [Test]
    public void DeepBreath_CannotExceedEnergyCapacity()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        MatchController controller = StartMatch();

        PlayerState player = BeginTurn(controller);

        PrepareStoredEnergy(
            controller,
            player,
            5);

        var cards = PrepareEnergyCards(
            controller,
            player,
            2);

        ActivateSpecial(
            controller,
            player,
            catalog.GetSpecial(
                SpecialType.DeepBreath));

        Assert.IsTrue(
            controller.ResolveEnergyPlacement(
                player.PlayerId,
                cards[0].InstanceId).Success);

        Assert.IsFalse(
            controller.ResolveEnergyPlacement(
                player.PlayerId,
                cards[1].InstanceId).Success);

        Assert.AreEqual(
            6,
            player.Energy.AvailableEnergy);

        Assert.IsTrue(player.Energy.IsFull);

        Assert.AreEqual(
            2,
            player.Energy.RemainingPlacementAllowance);
    }

    [Test]
    public void Paralyzed_DoesNotPreventEnergySpending()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        MatchController controller = StartMatch();

        PlayerState source = BeginTurn(controller);

        PlayerState target =
            controller.Match.GetOpponent(
                source.PlayerId);

        PrepareStoredEnergy(
            controller,
            target,
            2);

        SeedFinisher(
            controller,
            source,
            target,
            catalog.GetFinisher(
                FinisherType.Paralyzed));

        FinishTurn(controller);
        BeginTurn(controller);

        Assert.AreEqual(
            0,
            target.Energy.PlacementAllowance);

        Assert.AreEqual(
            2,
            target.Energy.AvailableEnergy);

        Assert.IsTrue(
            target.Energy.CanAfford(2));

        Assert.IsTrue(
            target.ResourceResolver
                .TrySpendEnergy(1).Success);

        Assert.AreEqual(
            1,
            target.Energy.AvailableEnergy);
    }

    [Test]
    public void ExpiredFinisher_RestoresNormalAllowance()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        MatchController controller = StartMatch();

        PlayerState affected =
            PrepareAffectedTurn(
                controller,
                catalog.GetFinisher(
                    FinisherType.Paralyzed));

        Assert.AreEqual(
            0,
            affected.Energy.PlacementAllowance);

        FinishTurn(controller);

        BeginTurn(controller);
        FinishTurn(controller);

        Assert.AreSame(
            affected,
            BeginTurn(controller));

        Assert.AreEqual(
            2,
            affected.Energy.PlacementAllowance);

        Assert.AreEqual(
            0,
            affected.Energy.EnergyPlacedThisTurn);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void HandCleanup_PreservesFighterAndCapacityModifiers(
        bool useSecondTurn)
    {
        using var catalog =
            new EffectCatalogTestFixture();

        MatchController controller = StartMatch();

        PlayerState player = BeginTurn(controller);

        if (useSecondTurn)
        {
            FinishTurn(controller);
            player = BeginTurn(controller);
        }

        int expectedBase =
            ReferenceEquals(
                player,
                controller.PlayerOne)
                ? 7
                : 5;

        Assert.AreEqual(
            expectedBase,
            player.HandLimit);

        ActivateSpecial(
            controller,
            player,
            catalog.GetSpecial(
                SpecialType.DeepBreath));

        Assert.AreEqual(
            expectedBase,
            player.HandLimit);

        player.Cards.Hand.CapacityModifiers
            .SetModifier(
                "IntegrationTest",
                -2);

        int effectiveLimit = expectedBase - 2;

        Assert.AreEqual(
            effectiveLimit,
            player.HandLimit);

        int additional =
            System.Math.Max(
                0,
                effectiveLimit + 2 -
                    player.HandCount);

        var extraCards =
            player.GetCardsInZone(CardZone.DrawPile)
                .Take(additional)
                .ToArray();

        foreach (CardInstance card in extraCards)
        {
            Assert.IsTrue(
                controller.ZoneManager.TryTransferCard(
                    card.InstanceId,
                    CardZone.DrawPile,
                    CardZone.Hand));
        }

        int playerId = player.PlayerId;

        Assert.IsTrue(
            controller.CompleteEnergyPhase(
                playerId).Success);

        Assert.IsTrue(
            controller.CompleteAttackPhase(
                playerId).Success);

        Assert.IsTrue(
            controller.ResolveCleanupExchange(
                playerId,
                null).Success);

        int expectedDiscards =
            player.HandCount - effectiveLimit;

        Assert.AreEqual(
            expectedDiscards,
            controller.GetRequiredCleanupDiscardCount(
                playerId).Value);

        var selection =
            controller.GetEligibleMandatoryCleanupCards(
                    playerId)
                .Take(expectedDiscards)
                .Select(card => card.InstanceId)
                .ToArray();

        Assert.IsTrue(
            controller.ResolveMandatoryCleanup(
                playerId,
                selection).Success);

        Assert.AreEqual(
            effectiveLimit,
            player.HandCount);

        player.Cards.Hand.CapacityModifiers
            .RemoveModifier("IntegrationTest");

        Assert.AreEqual(
            expectedBase,
            player.HandLimit);
    }
}
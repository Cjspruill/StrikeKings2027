using System.Linq;
using NUnit.Framework;
using UnityEditor;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
    : MatchFoundationIntegrationFixture
{
    private static PlayerState BeginTurn(
        MatchController controller)
    {
        PlayerState player =
            controller.ActivePlayer;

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

        int[] selected =
            controller.GetEligibleMandatoryCleanupCards(
                    playerId)
                .Take(required)
                .Select(card => card.InstanceId)
                .ToArray();

        Assert.IsTrue(
            controller.ResolveMandatoryCleanup(
                playerId,
                selected).Success);

        Assert.IsTrue(
            controller.CompleteEndPhase(
                playerId).Success);
    }

    private static void EnterAttackPhase(
        MatchController controller)
    {
        Assert.IsTrue(
            controller.CompleteEnergyPhase(
                controller.ActivePlayer.PlayerId)
                .Success);
    }

    private static void ActivateSpecial(
        MatchController controller,
        EffectData definition)
    {
        int playerId =
            controller.ActivePlayer.PlayerId;

        var result =
            controller.Effects.TryResolvePersistentEffect(
                playerId,
                playerId,
                definition,
                controller.TurnNumber,
                controller.RoundNumber);

        Assert.AreEqual(
            EffectResolutionOutcome.Resolved,
            result.Outcome);
    }

    private static void PrepareEnergy(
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

    private static AttackSequenceSelection PrepareSequence(
        MatchController controller,
        PlayerState player,
        int energyCost,
        params AttackTier[] tiers)
    {
        var cards =
    player.GetCardsInZone(CardZone.DrawPile)
        .Where(card =>
            card.CardType == CardType.Attack)
        .GroupBy(card => card.CardId)
        .Select(group => group.First())
        .Take(tiers.Length)
        .ToArray();

        Assert.AreEqual(tiers.Length, cards.Length);

        var selections =
            new AttackSelection[tiers.Length];

        for (int i = 0; i < cards.Length; i++)
        {
            CardInstance card = cards[i];

            var definition =
                (AttackCardData)card.Definition;

            var serialized =
                new SerializedObject(definition);

            serialized.FindProperty("energyCost")
                .intValue = energyCost;

            serialized.FindProperty("accuracy")
                .intValue = 0;

            serialized.FindProperty("damage")
                .intValue = 1;

            serialized.FindProperty("eligibleTiers")
                .intValue = (int)(
                    AttackTier.Tier1 |
                    AttackTier.Tier2 |
                    AttackTier.Tier3);

            serialized.FindProperty("finisherType")
                .intValue = (int)FinisherType.None;

            serialized.ApplyModifiedPropertiesWithoutUndo();

            Assert.IsTrue(
                controller.ZoneManager.TryTransferCard(
                    card.InstanceId,
                    CardZone.DrawPile,
                    CardZone.Hand));

            selections[i] = new AttackSelection(
                card.InstanceId,
                tiers[i]);
        }

        return new AttackSequenceSelection(selections);
    }

    private static AttackChainResolutionSession Declare(
        MatchController controller,
        AttackSequenceSelection sequence)
    {
        PlayerState attacker =
            controller.ActivePlayer;

        PlayerState defender =
            controller.Match.GetOpponent(
                attacker.PlayerId);

        var declaration =
            controller.DeclareAttackSequence(
                attacker.PlayerId,
                defender.PlayerId,
                sequence);

        Assert.IsTrue(declaration.Success);
        Assert.IsNotNull(declaration.Session);

        return declaration.Session;
    }

    private static AttackAttemptExecution BeginAttempt(
        MatchController controller,
        AttackChainResolutionSession session,
        int attemptIndex)
    {
        var result =
            controller.BeginAttackAttempt(
                session,
                attemptIndex);

        Assert.IsTrue(result.Success);

        Assert.IsTrue(
            result.OperationResult.HasValue);

        Assert.IsNotNull(
            result.OperationResult.Value.Execution);

        return result.OperationResult.Value.Execution;
    }

    private static void FinishAttempt(
        MatchController controller,
        AttackChainResolutionSession session,
        AttackAttemptExecution execution)
    {
        var contact =
            controller.ResolveAttackContact(
                session,
                execution);

        Assert.IsTrue(contact.Success);

        AttackResult attack =
            contact.OperationResult.Value.Attack;

        Assert.IsNotNull(attack);

        Assert.IsTrue(
            controller.FinalizeAttackAttempt(
                session,
                attack).Success);
    }

    private static void SeedStunned(
        MatchController controller,
        PlayerState source,
        PlayerState target,
        EffectData definition)
    {
        var effect = new EffectInstance(
            10000,
            source.PlayerId,
            target.PlayerId,
            definition,
            controller.TurnNumber,
            controller.RoundNumber);

        Assert.That(
            target.Effects.TryApplyEffect(effect),
            Is.Not.EqualTo(
                EffectSlotChangeOutcome.Rejected));
    }

    [Test]
    public void Flow_EnablesDeclarationAndReducesPayment()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        MatchController controller = StartMatch();

        PlayerState attacker =
            BeginTurn(controller);

        PlayerState defender =
            controller.Match.GetOpponent(
                attacker.PlayerId);

        PrepareEnergy(
            controller,
            attacker,
            1);

        var sequence = PrepareSequence(
            controller,
            attacker,
            2,
            AttackTier.Tier1);

        EnterAttackPhase(controller);

        Assert.IsFalse(
            controller.CanDeclareAttackSequence(
                attacker.PlayerId,
                defender.PlayerId,
                sequence));

        ActivateSpecial(
            controller,
            catalog.GetSpecial(
                SpecialType.Flow));

        Assert.IsTrue(
            controller.CanDeclareAttackSequence(
                attacker.PlayerId,
                defender.PlayerId,
                sequence));

        var declaration =
            controller.DeclareAttackSequence(
                attacker.PlayerId,
                defender.PlayerId,
                sequence);

        Assert.IsTrue(declaration.Success);

        var session = declaration.Session;

        var execution =
            BeginAttempt(
                controller,
                session,
                0);

        var declarationCost =
            declaration.Validation.Value
                .InitialCost.Value;

        var authorizedCost =
            execution.CostAuthorization.Cost;

        int remainingEnergy =
            attacker.Energy.AvailableEnergy;

        FinishAttempt(
            controller,
            session,
            execution);

        Assert.AreEqual(
            1,
            declarationCost.EffectiveCost);

        Assert.AreEqual(
            -1,
            authorizedCost.EffectCostModifier);

        Assert.AreEqual(
            1,
            authorizedCost.EffectiveCost);

        Assert.AreEqual(0, remainingEnergy);
    }

    [Test]
    public void Flow_ReplacedBeforeAttempt_RevalidatesCost()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        MatchController controller = StartMatch();

        PlayerState attacker =
            BeginTurn(controller);

        PrepareEnergy(
            controller,
            attacker,
            1);

        var sequence = PrepareSequence(
            controller,
            attacker,
            2,
            AttackTier.Tier1);

        EnterAttackPhase(controller);

        ActivateSpecial(
            controller,
            catalog.GetSpecial(
                SpecialType.Flow));

        var session = Declare(
            controller,
            sequence);

        ActivateSpecial(
            controller,
            catalog.GetSpecial(
                SpecialType.BurnOut));

        var result =
            controller.BeginAttackAttempt(
                session,
                0);

        Assert.IsTrue(
            result.OperationResult.HasValue);

        Assert.IsTrue(
            result.OperationResult.Value
                .SequenceInterrupted);

        Assert.AreEqual(
            1,
            attacker.Energy.AvailableEnergy);

        Assert.AreEqual(
            CardZone.DiscardPile,
            controller.ZoneManager.GetZone(
                sequence.Selections[0].CardInstanceId));

        Assert.IsFalse(controller.Match.IsResolving);
    }

    [Test]
    public void Flow_CannotReduceAttackCostBelowZero()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        MatchController controller = StartMatch();

        PlayerState attacker =
            BeginTurn(controller);

        var sequence = PrepareSequence(
            controller,
            attacker,
            0,
            AttackTier.Tier1);

        EnterAttackPhase(controller);

        ActivateSpecial(
            controller,
            catalog.GetSpecial(
                SpecialType.Flow));

        var session = Declare(
            controller,
            sequence);

        var execution = BeginAttempt(
            controller,
            session,
            0);

        long effectiveCost =
            execution.CostAuthorization
                .Cost.EffectiveCost;

        FinishAttempt(
            controller,
            session,
            execution);

        Assert.AreEqual(0, effectiveCost);

        Assert.AreEqual(
            0,
            attacker.Energy.AvailableEnergy);
    }

    [Test]
    public void Flow_CombinesWithTitanCostModifier()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        MatchController controller =
            StartMatch("Titan", "Bones");

        PlayerState attacker =
            BeginTurn(controller);

        if (!ReferenceEquals(
            attacker,
            controller.PlayerOne))
        {
            FinishTurn(controller);
            attacker = BeginTurn(controller);
        }

        Assert.AreSame(
            controller.PlayerOne,
            attacker);

        PrepareEnergy(
            controller,
            attacker,
            2);

        var sequence = PrepareSequence(
            controller,
            attacker,
            2,
            AttackTier.Tier1);

        EnterAttackPhase(controller);

        ActivateSpecial(
            controller,
            catalog.GetSpecial(
                SpecialType.Flow));

        var session = Declare(
            controller,
            sequence);

        var execution = BeginAttempt(
            controller,
            session,
            0);

        var cost =
            execution.CostAuthorization.Cost;

        FinishAttempt(
            controller,
            session,
            execution);

        Assert.AreEqual(
            1,
            cost.FighterCostModifier);

        Assert.AreEqual(
            -1,
            cost.EffectCostModifier);

        Assert.AreEqual(
            2,
            cost.EffectiveCost);

        Assert.AreEqual(
            0,
            attacker.Energy.AvailableEnergy);
    }

    [TestCase(
        false,
        false,
        AttackLinkOutcome.TierMismatch)]
    [TestCase(
        true,
        false,
        AttackLinkOutcome.BurnOutLink)]
    [TestCase(
        false,
        true,
        AttackLinkOutcome.Stunned)]
    [TestCase(
        true,
        true,
        AttackLinkOutcome.Stunned)]
    public void ChainLinking_UsesLiveEffects(
        bool burnOut,
        bool stunned,
        AttackLinkOutcome expected)
    {
        using var catalog =
            new EffectCatalogTestFixture();

        MatchController controller = StartMatch();

        PlayerState attacker =
            BeginTurn(controller);

        if (stunned)
        {
            PlayerState affected =
                controller.Match.GetOpponent(
                    attacker.PlayerId);

            SeedStunned(
                controller,
                attacker,
                affected,
                catalog.GetFinisher(
                    FinisherType.Stunned));

            FinishTurn(controller);

            attacker = BeginTurn(controller);

            Assert.AreSame(
                affected,
                attacker);
        }

        var sequence = PrepareSequence(
            controller,
            attacker,
            0,
            AttackTier.Tier1,
            stunned
                ? AttackTier.Tier2
                : AttackTier.Tier1);

        EnterAttackPhase(controller);

        if (burnOut)
        {
            ActivateSpecial(
                controller,
                catalog.GetSpecial(
                    SpecialType.BurnOut));
        }

        var session = Declare(
            controller,
            sequence);

        var first = BeginAttempt(
            controller,
            session,
            0);

        FinishAttempt(
            controller,
            session,
            first);

        var second = BeginAttempt(
            controller,
            session,
            1);

        AttackLinkOutcome outcome =
            second.Link.Outcome;

        bool linked =
            second.Link.IsLinked;

        FinishAttempt(
            controller,
            session,
            second);

        Assert.AreEqual(expected, outcome);

        Assert.AreEqual(
            expected == AttackLinkOutcome.BurnOutLink,
            linked);
    }
}
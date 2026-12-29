using System.Linq;
using NUnit.Framework;
using UnityEditor;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    [Test]
    public void ActualFlow_ReducesEveryAttackCost()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        BeginTurn(controller);

        PlayerState attacker =
            controller.ActivePlayer;

        PrepareEnergy(controller, attacker, 3);

        var sequence = PrepareSequence(
            controller,
            attacker,
            2,
            AttackTier.Tier1,
            AttackTier.Tier2,
            AttackTier.Tier3);

        EnterAttackPhase(controller);

        PlayActualOpenSpecial(
            controller,
            catalog,
            attacker,
            SpecialType.Flow);

        EffectInstance flow =
            attacker.Effects.ActiveSpecial;

        var session = Declare(
            controller,
            sequence);

        for (int i = 0; i < 3; i++)
        {
            var execution = BeginAttempt(
                controller, session, i);

            FinishAttempt(
                controller, session, execution);
        }

        Assert.That(
            session.SequenceResult.FinalizedEnergySpent,
            Is.EqualTo(3));

        Assert.That(
            attacker.Energy.AvailableEnergy,
            Is.Zero);

        Assert.That(flow.IsExpired, Is.True);

        Assert.That(
            attacker.Effects.ActiveSpecial,
            Is.Null);
    }

    [Test]
    public void ActualCalculate_ConsumesOnlyOnEligibleRoll()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        BeginTurn(controller);

        PlayerState attacker =
            controller.ActivePlayer;

        var sequence = PrepareAccuracySequence(
            controller,
            attacker,
            0, 3, 3);

        EnterAttackPhase(controller);

        PlayActualOpenSpecial(
            controller,
            catalog,
            attacker,
            SpecialType.Calculate);

        EffectInstance calculate =
            attacker.Effects.ActiveSpecial;

        var session = Declare(
            controller,
            sequence);

        var first = BeginAttempt(
            controller, session, 0);

        FinishAttempt(
            controller, session, first);

        bool consumedAfterBypass =
            calculate.HasConsumedSingleUse;

        var second = BeginAttempt(
            controller, session, 1);

        FinishAttempt(
            controller, session, second);

        bool consumedAfterRoll =
            calculate.HasConsumedSingleUse;

        var third = BeginAttempt(
            controller, session, 2);

        FinishAttempt(
            controller, session, third);

        Assert.That(first.Accuracy.WasBypassed, Is.True);

        Assert.That(consumedAfterBypass, Is.False);

        Assert.That(second.Accuracy.WasRolled, Is.True);

        Assert.That(
            second.Accuracy.AppliedRollModifier,
            Is.GreaterThanOrEqualTo(1));

        Assert.That(consumedAfterRoll, Is.True);

        Assert.That(
            third.Accuracy.AppliedRollModifier,
            Is.Zero);

        Assert.That(calculate.IsExpired, Is.True);
    }

    [Test]
    public void ActualBurnOut_EnablesNonstandardFinisher()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        BeginTurn(controller);

        PlayerState attacker =
            controller.ActivePlayer;

        PlayerState defender =
            GetFinisherDefender(controller);

        var original = PrepareFinisherSequence(
            controller,
            attacker,
            FinisherType.Rocked,
            attackCount: 2);

        var sequence = new AttackSequenceSelection(
            new[]
            {
                original.Selections[0],

                new AttackSelection(
                    original.Selections[1].CardInstanceId,
                    AttackTier.Tier3)
            });

        EnterAttackPhase(controller);

        PlayActualOpenSpecial(
            controller,
            catalog,
            attacker,
            SpecialType.BurnOut);

        EffectInstance burnOut =
            attacker.Effects.ActiveSpecial;

        var execution = BeginFinalFinisherAttempt(
            controller,
            sequence,
            out var session);

        var attack = ResolveDamageAttack(
            controller,
            session,
            execution);

        FinalizeDamageAttack(
            controller,
            session,
            attack);

        Assert.That(
            attack.FinisherQualification.Outcome,
            Is.EqualTo(
                FinisherQualificationOutcome
                    .BurnOutQualified));

        Assert.That(
            defender.Effects.ActiveFinisher.Finisher,
            Is.EqualTo(FinisherType.Rocked));

        Assert.That(burnOut.IsExpired, Is.True);
    }

    [Test]
    public void ActualDeepBreath_AllowsThirdEnergyPlacement()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        BeginTurn(controller);

        PlayerState player =
            controller.ActivePlayer;

        CardInstance[] energy = player
            .GetCardsInZone(CardZone.DrawPile)
            .Where(card =>
                card.CardType == CardType.Energy)
            .Take(3)
            .ToArray();

        Assert.That(energy.Length, Is.EqualTo(3));

        foreach (CardInstance card in energy)
        {
            Assert.That(
                controller.ZoneManager.TryTransferCard(
                    card.InstanceId,
                    CardZone.DrawPile,
                    CardZone.Hand),
                Is.True);
        }

        PlayActualOpenSpecial(
            controller,
            catalog,
            player,
            SpecialType.DeepBreath);

        foreach (CardInstance card in energy)
        {
            Assert.That(
                controller.ResolveEnergyPlacement(
                    player.PlayerId,
                    card.InstanceId).Success,
                Is.True);
        }

        Assert.That(
            player.Energy.AvailableEnergy,
            Is.EqualTo(3));

        Assert.That(
            player.Energy.RemainingPlacementAllowance,
            Is.Zero);

        FinishTurn(controller);

        Assert.That(
            player.Effects.ActiveSpecial,
            Is.Null);
    }

    [Test]
    public void ActualDigDeep_DrawsThreeAndDiscardsSpecial()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        BeginTurn(controller);

        PlayerState player =
            controller.ActivePlayer;

        CardInstance card = PrepareActualSpecialCard(
            controller,
            player,
            SpecialType.DigDeep);

        int handBefore = player.HandCount;
        int deckBefore = player.DeckCount;
        int discardBefore = player.DiscardCount;

        ResolveActualOpenSpecial(
            controller,
            catalog,
            player,
            card,
            SpecialType.DigDeep);

        Assert.That(
            player.HandCount,
            Is.EqualTo(handBefore + 2));

        Assert.That(
            player.DeckCount,
            Is.EqualTo(deckBefore - 3));

        Assert.That(
            player.DiscardCount,
            Is.EqualTo(discardBefore + 1));

        Assert.That(
            player.Effects.ActiveSpecial,
            Is.Null);
    }

    [Test]
    public void ActualFlight_RetrievesDiscardedEnergy()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        BeginTurn(controller);

        PlayerState player =
            controller.ActivePlayer;

        var energy = player
            .GetCardsInZone(CardZone.DrawPile)
            .Where(card =>
                card.CardType == CardType.Energy)
            .Take(2)
            .ToArray();

        Assert.That(energy.Length, Is.EqualTo(2));

        foreach (CardInstance card in energy)
        {
            Assert.That(
                controller.ZoneManager.TryTransferCard(
                    card.InstanceId,
                    CardZone.DrawPile,
                    CardZone.DiscardPile),
                Is.True);
        }

        EnterAttackPhase(controller);

        PlayActualOpenSpecial(
            controller,
            catalog,
            player,
            SpecialType.FightOrFlight,
            FightOrFlightChoice.Flight);

        foreach (CardInstance card in energy)
        {
            Assert.That(
                controller.ZoneManager.GetZone(
                    card.InstanceId),
                Is.EqualTo(CardZone.Hand));
        }

        Assert.That(
            player.Energy.AvailableEnergy,
            Is.Zero);

        Assert.That(
            player.Effects.ActiveSpecial,
            Is.Null);
    }

    [TestCase(
        SpecialType.FightOrFlight,
        FightOrFlightChoice.Fight,
        0,
        5)]
    [TestCase(
        SpecialType.AdrenalineRush,
        FightOrFlightChoice.None,
        10,
        5)]
    [TestCase(
        SpecialType.SecondWind,
        FightOrFlightChoice.None,
        5,
        0)]
    public void ActualResourceSpecial_ProducesApprovedEffects(
        SpecialType special,
        FightOrFlightChoice choice,
        int expectedHealing,
        int expectedDamageBonus)
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        BeginTurn(controller);

        PlayerState attacker =
            controller.ActivePlayer;

        attacker.Durability.ApplyDamage(15);

        int durabilityBefore =
            attacker.Durability.CurrentDurability;

        var sequence = PrepareDamageSequence(
            controller,
            attacker,
            1, 1);

        EnterAttackPhase(controller);

        PlayActualOpenSpecial(
            controller,
            catalog,
            attacker,
            special,
            choice);

        Assert.That(
            attacker.Durability.CurrentDurability,
            Is.EqualTo(
                durabilityBefore + expectedHealing));

        var session = Declare(
            controller,
            sequence);

        var first = BeginAttempt(
            controller, session, 0);

        var firstAttack = ResolveDamageAttack(
            controller,
            session,
            first);

        FinalizeDamageAttack(
            controller,
            session,
            firstAttack);

        var second = BeginAttempt(
            controller, session, 1);

        var secondAttack = ResolveDamageAttack(
            controller,
            session,
            second);

        FinalizeDamageAttack(
            controller,
            session,
            secondAttack);

        Assert.That(
            firstAttack.DurabilityLost,
            Is.EqualTo(1 + expectedDamageBonus));

        Assert.That(
            secondAttack.DurabilityLost,
            Is.EqualTo(1));

        Assert.That(controller.IsResolving, Is.False);
    }

    [TestCase(SpecialType.Evade, 0, false)]
    [TestCase(SpecialType.Block, 7, true)]
    [TestCase(SpecialType.PerfectBlock, 2, true)]
    [TestCase(SpecialType.SideStep, 0, false)]
    public void ActualDefenseSpecial_PreservesParentResolution(
        SpecialType special,
        int expectedDamage,
        bool expectedContact)
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        BeginTurn(controller);

        PlayerState defender =
            GetFinisherDefender(controller);

        var sequence = PrepareDamageSequence(
            controller,
            controller.ActivePlayer,
            12, 1);

        EnterAttackPhase(controller);

        var session = Declare(
            controller,
            sequence);

        var first = BeginAttempt(
            controller, session, 0);

        PlayActualLiveSpecial(
            controller,
            catalog,
            defender,
            special,
            session,
            first,
            0);

        Assert.That(controller.IsResolving, Is.True);

        Assert.That(
            session.State,
            Is.EqualTo(
                AttackChainResolutionState
                    .AwaitingContact));

        var attack = ResolveDamageAttack(
            controller,
            session,
            first);

        FinalizeDamageAttack(
            controller,
            session,
            attack);

        var second = BeginAttempt(
            controller, session, 1);

        bool secondLinked =
            second.Link.IsLinked;

        FinishAttempt(
            controller, session, second);

        Assert.That(
            attack.DurabilityLost,
            Is.EqualTo(expectedDamage));

        Assert.That(
            attack.IsContact,
            Is.EqualTo(expectedContact));

        Assert.That(
            secondLinked,
            Is.EqualTo(expectedContact));

        if (special == SpecialType.SideStep)
        {
            Assert.That(
                defender.Effects.ActiveSpecial,
                Is.Not.Null);

            Assert.That(
                defender.Effects.ActiveSpecial.Special,
                Is.EqualTo(SpecialType.SideStep));
        }
        else
        {
            Assert.That(
                defender.Effects.ActiveSpecial,
                Is.Null);
        }

        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void ActualBiteDown_ProtectsMultipleChainContacts()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        BeginTurn(controller);

        PlayerState defender =
            GetFinisherDefender(controller);

        var sequence = PrepareDamageSequence(
            controller,
            controller.ActivePlayer,
            1, 1000, 1000);

        EnterAttackPhase(controller);

        var session = Declare(
            controller,
            sequence);

        var first = BeginAttempt(
            controller, session, 0);

        FinishAttempt(
            controller, session, first);

        var second = BeginAttempt(
            controller, session, 1);

        PlayActualLiveSpecial(
            controller,
            catalog,
            defender,
            SpecialType.BiteDown,
            session,
            second,
            1);

        var secondAttack = ResolveDamageAttack(
            controller,
            session,
            second);

        FinalizeDamageAttack(
            controller,
            session,
            secondAttack);

        int durabilityAfterFirstPrevention =
            defender.Durability.CurrentDurability;

        var third = BeginAttempt(
            controller, session, 2);

        var thirdAttack = ResolveDamageAttack(
            controller,
            session,
            third);

        FinalizeDamageAttack(
            controller,
            session,
            thirdAttack);

        Assert.That(
            secondAttack.DefeatPrevented,
            Is.True);

        Assert.That(
            thirdAttack.DefeatPrevented,
            Is.True);

        Assert.That(
            durabilityAfterFirstPrevention,
            Is.EqualTo(5));

        Assert.That(
            defender.Durability.CurrentDurability,
            Is.EqualTo(5));

        Assert.That(
            defender.Effects.ActiveSpecial,
            Is.Null);

        Assert.That(controller.IsActive, Is.True);
        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void ActualIntimidate_BlocksAttackCommitment()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        BeginTurn(controller);

        PlayerState attacker =
            controller.ActivePlayer;

        PlayerState defender =
            GetFinisherDefender(controller);

        var sequence = PrepareDamageSequence(
            controller,
            attacker,
            1);

        CardInstance card = PrepareActualSpecialCard(
            controller,
            defender,
            SpecialType.Intimidate,
            SpecialTrigger.AttackDeclared |
            SpecialTrigger.BeforeAttackResolution);

        EnterAttackPhase(controller);

        var resolved =
            controller.SpecialCards.TryResolveOpenPhaseSpecial(
                defender.PlayerId,
                card.InstanceId,
                controller.TurnNumber,
                controller.RoundNumber,
                SpecialActivationTiming
                    .OpponentBeforeCommitment,
                catalog.GetSpecial(
                    SpecialType.Intimidate));

        Assert.That(resolved.Success, Is.True);
        Assert.That(resolved.WasFinalized, Is.True);

        Assert.That(
            controller.CanDeclareAttackSequence(
                attacker.PlayerId,
                defender.PlayerId,
                sequence),
            Is.False);

        Assert.That(
            controller.ZoneManager.GetZone(
                card.InstanceId),
            Is.EqualTo(CardZone.DiscardPile));

        Assert.That(controller.IsResolving, Is.False);
    }

    [TestCase("Abraxas", 1)]
    [TestCase("Greg", 2)]
    public void ActualSpecialAllowance_ResetsAtNextRound(
        string fighter,
        int expectedAllowance)
    {
        using var catalog =
            new EffectCatalogTestFixture();

        MatchSettings baseline = CreateSettings(
            fighter,
            "Bones",
            MatchMode.PlayerVsAI,
            123);

        var settings = new MatchSettings(
            baseline.Mode,
            baseline.InputScheme,
            baseline.Difficulty,
            baseline.Seed,
            baseline.CardDatabase,
            baseline.PlayerOneFighter,
            baseline.PlayerTwoFighter,
            baseline.ReactionClaimDurationSeconds,
            catalog.Catalog);

        using var controller =
            MatchController.Create(settings);

        Assert.That(
            controller.InitializeMatch().Success,
            Is.True);

        PlayerState player =
            controller.PlayerOne;

        if (!ReferenceEquals(
            controller.ActivePlayer, player))
        {
            BeginTurn(controller);

            FinishTurn(controller);
        }

        BeginTurn(controller);

        int round = controller.RoundNumber;

        EnterAttackPhase(controller);

        SpecialType[] specials =
        {
            SpecialType.Flow,
            SpecialType.Calculate,
            SpecialType.BurnOut
        };

        for (int i = 0; i < specials.Length; i++)
        {
            CardInstance card =
                PrepareActualSpecialCard(
                    controller,
                    player,
                    specials[i]);

            var result =
                controller.SpecialCards
                    .TryResolveOpenPhaseSpecial(
                        player.PlayerId,
                        card.InstanceId,
                        controller.TurnNumber,
                        controller.RoundNumber,
                        SpecialActivationTiming
                            .OwnTurnOpenPhase,
                        catalog.GetSpecial(specials[i]));

            bool expectedSuccess =
                i < expectedAllowance;

            Assert.That(
                result.Success,
                Is.EqualTo(expectedSuccess));

            Assert.That(
                result.WasCommitted,
                Is.EqualTo(expectedSuccess));

            Assert.That(
                controller.ZoneManager.GetZone(
                    card.InstanceId),
                Is.EqualTo(
                    expectedSuccess
                        ? CardZone.DiscardPile
                        : CardZone.Hand));

            Assert.That(
                controller.IsResolving,
                Is.False);
        }

        Assert.That(
            controller.CompleteAttackPhase(
                player.PlayerId).Success,
            Is.True);

        FinishCleanupAndAdvance(controller);

        BeginTurn(controller);

        FinishTurn(controller);

        BeginTurn(controller);

        Assert.That(
            controller.ActivePlayer,
            Is.SameAs(player));

        Assert.That(
            controller.RoundNumber,
            Is.EqualTo(round + 1));

        EnterAttackPhase(controller);

        PlayActualOpenSpecial(
            controller,
            catalog,
            player,
            SpecialType.Flow);

        Assert.That(
            player.Effects.ActiveSpecial.Special,
            Is.EqualTo(SpecialType.Flow));
    }

    // -------------------------------------------------
    // Actual Special card lifecycle helpers
    // -------------------------------------------------

    private static CardInstance PrepareActualSpecialCard(
        MatchController controller,
        PlayerState owner,
        SpecialType special,
        SpecialTrigger triggers = SpecialTrigger.OwnTurn)
    {
        CardInstance card = owner
            .GetCardsInZone(CardZone.DrawPile)
            .First(candidate =>
                candidate.CardType == CardType.Special);

        var serialized =
            new SerializedObject(card.Definition);

        serialized.FindProperty("specialType")
            .intValue = (int)special;

        serialized.FindProperty("triggers")
            .intValue = (int)triggers;

        serialized.FindProperty("energyCost")
            .intValue = 0;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        Assert.That(
            controller.ZoneManager.TryTransferCard(
                card.InstanceId,
                CardZone.DrawPile,
                CardZone.Hand),
            Is.True);

        return card;
    }

    private static void PlayActualOpenSpecial(
        MatchController controller,
        EffectCatalogTestFixture catalog,
        PlayerState owner,
        SpecialType special,
        FightOrFlightChoice choice =
            FightOrFlightChoice.None)
    {
        CardInstance card = PrepareActualSpecialCard(
            controller,
            owner,
            special);

        ResolveActualOpenSpecial(
            controller,
            catalog,
            owner,
            card,
            special,
            choice);
    }

    private static void ResolveActualOpenSpecial(
        MatchController controller,
        EffectCatalogTestFixture catalog,
        PlayerState owner,
        CardInstance card,
        SpecialType special,
        FightOrFlightChoice choice =
            FightOrFlightChoice.None)
    {
        var result =
            controller.SpecialCards
                .TryResolveOpenPhaseSpecial(
                    owner.PlayerId,
                    card.InstanceId,
                    controller.TurnNumber,
                    controller.RoundNumber,
                    SpecialActivationTiming
                        .OwnTurnOpenPhase,
                    catalog.GetSpecial(special, choice),
                    choice);

        Assert.That(result.Success, Is.True);
        Assert.That(result.WasCommitted, Is.True);
        Assert.That(result.WasFinalized, Is.True);

        Assert.That(
            result.HasCommittedActivation,
            Is.True);

        Assert.That(
            controller.ZoneManager.GetZone(
                card.InstanceId),
            Is.EqualTo(CardZone.DiscardPile));

        Assert.That(controller.IsResolving, Is.False);
    }

    private static void PlayActualLiveSpecial(
        MatchController controller,
        EffectCatalogTestFixture catalog,
        PlayerState owner,
        SpecialType special,
        AttackChainResolutionSession session,
        AttackAttemptExecution execution,
        int attemptIndex)
    {
        CardInstance card = PrepareActualSpecialCard(
            controller,
            owner,
            special,
            SpecialTrigger.BeforeDamage |
            SpecialTrigger.BeforeDefeat);

        var result =
            controller.SpecialCards
                .TryResolveLiveAttackSpecial(
                    owner.PlayerId,
                    card.InstanceId,
                    controller.TurnNumber,
                    controller.RoundNumber,
                    SpecialActivationTiming
                        .IncomingAttackBeforeDamage,
                    session,
                    attemptIndex,
                    catalog.GetSpecial(special),
                    execution: execution);

        Assert.That(result.Success, Is.True);
        Assert.That(result.WasCommitted, Is.True);
        Assert.That(result.WasFinalized, Is.True);

        Assert.That(
            result.HasCommittedActivation,
            Is.True);

        Assert.That(
            controller.ZoneManager.GetZone(
                card.InstanceId),
            Is.EqualTo(CardZone.DiscardPile));

        // The Special completed, not the parent attack.
        Assert.That(controller.IsResolving, Is.True);
    }
}
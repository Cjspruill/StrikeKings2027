using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    private static ReactionOpportunityContext
        CreateOwnTurnReactionContext(
            MatchController controller)
    {
        return new ReactionOpportunityContext(
            controller.Match,
            controller.ActivePlayer.PlayerId,
            SpecialActivationTiming.OwnTurnOpenPhase);
    }

    private static ReactionWindow CreateClaimedReactionWindow(
        ReactionOpportunityContext context,
        params ReactionChoice[] choices)
    {
        var window = new ReactionWindow(
            1,
            context.AuthorizedPlayerId,
            context.TurnNumber,
            context.RoundNumber,
            context.Timing,
            choices,
            sequenceId: context.SequenceId,
            attemptIndex: context.AttemptIndex);

        Assert.IsTrue(
            window.TryConfirmReadiness(
                1,
                context.AuthorizedPlayerId,
                100d));

        Assert.IsTrue(
            window.TryClaim(
                1,
                context.AuthorizedPlayerId,
                101d));

        return window;
    }

    [Test]
    public void ReactionValidation_MissingCatalog_RejectsChoices()
    {
        MatchController controller = StartMatch();

        PlayerState player =
            controller.ActivePlayer;

        CardInstance card =
            PrepareActualSpecialCard(
                controller,
                player,
                SpecialType.Calculate);

        var validator =
            new ReactionValidator(controller);

        var context =
            CreateOwnTurnReactionContext(controller);

        Assert.IsEmpty(
            validator.GetEligibleChoices(context));

        Assert.IsFalse(
            validator.TryValidateChoice(
                context,
                new ReactionChoice(card.InstanceId),
                out _));
    }

    [Test]
    public void ReactionValidation_EligibleCard_ReturnsDefinition()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        CardInstance card =
            PrepareActualSpecialCard(
                controller,
                controller.ActivePlayer,
                SpecialType.Calculate);

        var validator =
            new ReactionValidator(controller);

        var context =
            CreateOwnTurnReactionContext(controller);

        Assert.IsTrue(
            validator.TryValidateChoice(
                context,
                new ReactionChoice(card.InstanceId),
                out EffectData definition));

        Assert.AreSame(
            catalog.GetSpecial(SpecialType.Calculate),
            definition);
    }

    [Test]
    public void ReactionValidation_FiltersIneligibleTiming()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        PlayerState player =
            controller.ActivePlayer;

        CardInstance calculate =
            PrepareActualSpecialCard(
                controller,
                player,
                SpecialType.Calculate);

        CardInstance block =
            PrepareActualSpecialCard(
                controller,
                player,
                SpecialType.Block);

        var validator =
            new ReactionValidator(controller);

        var choices =
            validator.GetEligibleChoices(
                CreateOwnTurnReactionContext(
                    controller));

        CollectionAssert.Contains(
            choices,
            new ReactionChoice(calculate.InstanceId));

        CollectionAssert.DoesNotContain(
            choices,
            new ReactionChoice(block.InstanceId));
    }

    [Test]
    public void ReactionValidation_EnumerationDoesNotMutateGameplay()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        PlayerState player =
            controller.ActivePlayer;

        PrepareActualSpecialCard(
            controller,
            player,
            SpecialType.Calculate);

        int[] originalHand = GetHandIds(player);

        int originalEnergy =
            player.Energy.AvailableEnergy;

        var validator =
            new ReactionValidator(controller);

        var context =
            CreateOwnTurnReactionContext(controller);

        var first =
            validator.GetEligibleChoices(context);

        var second =
            validator.GetEligibleChoices(context);

        CollectionAssert.IsNotEmpty(first);
        CollectionAssert.AreEqual(first, second);

        CollectionAssert.AreEqual(
            originalHand,
            GetHandIds(player));

        Assert.AreEqual(
            originalEnergy,
            player.Energy.AvailableEnergy);

        Assert.IsNull(player.Effects.ActiveSpecial);

        Assert.IsFalse(controller.IsResolving);

        Assert.IsTrue(
            controller.SpecialCards.Allowances
                .TryGetAllowance(
                    player.PlayerId,
                    out _,
                    out int used));

        Assert.AreEqual(0, used);
    }

    [Test]
    public void ReactionValidation_FightWithoutDiscard_OffersFightOnly()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        CardInstance card =
            PrepareActualSpecialCard(
                controller,
                controller.ActivePlayer,
                SpecialType.FightOrFlight);

        var validator =
            new ReactionValidator(controller);

        var choices =
            validator.GetEligibleChoices(
                CreateOwnTurnReactionContext(
                    controller));

        CollectionAssert.Contains(
            choices,
            new ReactionChoice(
                card.InstanceId,
                FightOrFlightChoice.Fight));

        CollectionAssert.DoesNotContain(
            choices,
            new ReactionChoice(
                card.InstanceId,
                FightOrFlightChoice.Flight));
    }

    [Test]
    public void ReactionValidation_DiscardedEnergy_OffersBothChoices()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        PlayerState player =
            controller.ActivePlayer;

        CardInstance card =
            PrepareActualSpecialCard(
                controller,
                player,
                SpecialType.FightOrFlight);

        CardInstance energy = player
            .GetCardsInZone(CardZone.DrawPile)
            .First(candidate =>
                candidate.CardType == CardType.Energy);

        Assert.IsTrue(
            controller.ZoneManager.TryTransferCard(
                energy.InstanceId,
                CardZone.DrawPile,
                CardZone.DiscardPile));

        var validator =
            new ReactionValidator(controller);

        var choices =
            validator.GetEligibleChoices(
                CreateOwnTurnReactionContext(
                    controller));

        CollectionAssert.Contains(
            choices,
            new ReactionChoice(
                card.InstanceId,
                FightOrFlightChoice.Fight));

        CollectionAssert.Contains(
            choices,
            new ReactionChoice(
                card.InstanceId,
                FightOrFlightChoice.Flight));
    }

    [Test]
    public void ReactionValidation_ForeignCard_IsRejected()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        PlayerState opponent =
            controller.Match.GetOpponent(
                controller.ActivePlayer.PlayerId);

        CardInstance card =
            PrepareActualSpecialCard(
                controller,
                opponent,
                SpecialType.Calculate);

        var validator =
            new ReactionValidator(controller);

        Assert.IsFalse(
            validator.TryValidateChoice(
                CreateOwnTurnReactionContext(
                    controller),
                new ReactionChoice(card.InstanceId),
                out _));
    }

    [Test]
    public void ReactionValidation_NonSpecialCard_IsRejected()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        PlayerState player =
            controller.ActivePlayer;

        CardInstance energy = player
            .GetCardsInZone(CardZone.DrawPile)
            .First(candidate =>
                candidate.CardType == CardType.Energy);

        Assert.IsTrue(
            controller.ZoneManager.TryTransferCard(
                energy.InstanceId,
                CardZone.DrawPile,
                CardZone.Hand));

        var validator =
            new ReactionValidator(controller);

        Assert.IsFalse(
            validator.TryValidateChoice(
                CreateOwnTurnReactionContext(
                    controller),
                new ReactionChoice(energy.InstanceId),
                out _));
    }

    [Test]
    public void ReactionValidation_ExhaustedAllowance_RejectsChoices()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        PlayerState player =
            controller.ActivePlayer;

        CardInstance first =
            PrepareActualSpecialCard(
                controller,
                player,
                SpecialType.Calculate);

        ResolveActualOpenSpecial(
            controller,
            catalog,
            player,
            first,
            SpecialType.Calculate);

        PrepareActualSpecialCard(
            controller,
            player,
            SpecialType.DigDeep);

        var validator =
            new ReactionValidator(controller);

        Assert.IsEmpty(
            validator.GetEligibleChoices(
                CreateOwnTurnReactionContext(
                    controller)));
    }

    [Test]
    public void ReactionValidation_PreviousPhaseContext_IsRejected()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        CardInstance card =
            PrepareActualSpecialCard(
                controller,
                controller.ActivePlayer,
                SpecialType.Calculate);

        var validator =
            new ReactionValidator(controller);

        var previousContext =
            CreateOwnTurnReactionContext(controller);

        BeginTurn(controller);

        Assert.IsEmpty(
            validator.GetEligibleChoices(
                previousContext));

        Assert.IsTrue(
            validator.TryValidateChoice(
                CreateOwnTurnReactionContext(
                    controller),
                new ReactionChoice(card.InstanceId),
                out _));
    }

    [Test]
    public void ReactionValidation_OpponentPreCommitment_OffersIntimidate()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        BeginTurn(controller);

        PlayerState opponent =
            controller.Match.GetOpponent(
                controller.ActivePlayer.PlayerId);

        CardInstance card =
            PrepareActualSpecialCard(
                controller,
                opponent,
                SpecialType.Intimidate);

        EnterAttackPhase(controller);

        var context =
            new ReactionOpportunityContext(
                controller.Match,
                opponent.PlayerId,
                SpecialActivationTiming
                    .OpponentBeforeCommitment);

        var validator =
            new ReactionValidator(controller);

        CollectionAssert.Contains(
            validator.GetEligibleChoices(context),
            new ReactionChoice(card.InstanceId));
    }

    [Test]
    public void ReactionSelection_ValidClaimedChoice_IsAccepted()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        CardInstance card =
            PrepareActualSpecialCard(
                controller,
                controller.ActivePlayer,
                SpecialType.Calculate);

        var choice =
            new ReactionChoice(card.InstanceId);

        var context =
            CreateOwnTurnReactionContext(controller);

        var window =
            CreateClaimedReactionWindow(
                context,
                choice);

        var validator =
            new ReactionValidator(controller);

        Assert.IsTrue(
            validator.TryValidateSelection(
                context,
                window,
                window.WindowId,
                context.AuthorizedPlayerId,
                choice,
                out EffectData definition));

        Assert.AreSame(
            catalog.GetSpecial(SpecialType.Calculate),
            definition);

        Assert.AreEqual(
            ReactionWindowState.Claimed,
            window.State);

        Assert.AreEqual(
            CardZone.Hand,
            controller.ZoneManager.GetZone(
                card.InstanceId));
    }

    [Test]
    public void ReactionSelection_UnclaimedWindow_IsRejected()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        CardInstance card =
            PrepareActualSpecialCard(
                controller,
                controller.ActivePlayer,
                SpecialType.Calculate);

        var choice =
            new ReactionChoice(card.InstanceId);

        var context =
            CreateOwnTurnReactionContext(controller);

        var window =
            new ReactionWindow(
                1,
                context.AuthorizedPlayerId,
                context.TurnNumber,
                context.RoundNumber,
                context.Timing,
                new[] { choice });

        var validator =
            new ReactionValidator(controller);

        Assert.IsFalse(
            validator.TryValidateSelection(
                context,
                window,
                window.WindowId,
                context.AuthorizedPlayerId,
                choice,
                out _));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ReactionSelection_InvalidAuthorization_IsRejected(
        bool wrongPlayer)
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        CardInstance card =
            PrepareActualSpecialCard(
                controller,
                controller.ActivePlayer,
                SpecialType.Calculate);

        var choice =
            new ReactionChoice(card.InstanceId);

        var context =
            CreateOwnTurnReactionContext(controller);

        var window =
            CreateClaimedReactionWindow(
                context,
                choice);

        var validator =
            new ReactionValidator(controller);

        int opponentId =
            controller.Match.GetOpponent(
                context.AuthorizedPlayerId)
                .PlayerId;

        Assert.IsFalse(
            validator.TryValidateSelection(
                context,
                window,
                wrongPlayer
                    ? window.WindowId
                    : window.WindowId + 1,
                wrongPlayer
                    ? opponentId
                    : context.AuthorizedPlayerId,
                choice,
                out _));
    }

    [Test]
    public void ReactionSelection_ChoiceNotOriginallyOffered_IsRejected()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        PlayerState player =
            controller.ActivePlayer;

        CardInstance calculate =
            PrepareActualSpecialCard(
                controller,
                player,
                SpecialType.Calculate);

        CardInstance digDeep =
            PrepareActualSpecialCard(
                controller,
                player,
                SpecialType.DigDeep);

        var context =
            CreateOwnTurnReactionContext(controller);

        var omittedChoice =
            new ReactionChoice(digDeep.InstanceId);

        var window =
            CreateClaimedReactionWindow(
                context,
                new ReactionChoice(
                    calculate.InstanceId));

        var validator =
            new ReactionValidator(controller);

        Assert.IsTrue(
            validator.TryValidateChoice(
                context,
                omittedChoice,
                out _));

        Assert.IsFalse(
            validator.TryValidateSelection(
                context,
                window,
                window.WindowId,
                player.PlayerId,
                omittedChoice,
                out _));
    }

    [Test]
    public void ReactionSelection_CardRemovedAfterClaim_IsRejected()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        CardInstance card =
            PrepareActualSpecialCard(
                controller,
                controller.ActivePlayer,
                SpecialType.Calculate);

        var choice =
            new ReactionChoice(card.InstanceId);

        var context =
            CreateOwnTurnReactionContext(controller);

        var window =
            CreateClaimedReactionWindow(
                context,
                choice);

        Assert.IsTrue(
            controller.ZoneManager.TryTransferCard(
                card.InstanceId,
                CardZone.Hand,
                CardZone.DiscardPile));

        var validator =
            new ReactionValidator(controller);

        Assert.IsFalse(
            validator.TryValidateSelection(
                context,
                window,
                window.WindowId,
                context.AuthorizedPlayerId,
                choice,
                out _));
    }

    [Test]
    public void ReactionValidation_LiveAttempt_UsesCurrentAttackEvidence()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        PlayerState attacker =
            BeginTurn(controller);

        PlayerState defender =
            controller.Match.GetOpponent(
                attacker.PlayerId);

        CardInstance calculate =
            PrepareActualSpecialCard(
                controller,
                attacker,
                SpecialType.Calculate);

        CardInstance block =
            PrepareActualSpecialCard(
                controller,
                defender,
                SpecialType.Block);

        AttackSequenceSelection sequence =
            PrepareSequence(
                controller,
                attacker,
                0,
                AttackTier.Tier1);

        EnterAttackPhase(controller);

        var session =
            Declare(controller, sequence);

        var validator =
            new ReactionValidator(controller);

        var beforeAttempt =
            new ReactionOpportunityContext(
                controller.Match,
                attacker.PlayerId,
                SpecialActivationTiming
                    .BeforeOwnAttackAttempt,
                session,
                0);

        bool calculateEligible =
            validator.TryValidateChoice(
                beforeAttempt,
                new ReactionChoice(
                    calculate.InstanceId),
                out _);

        var execution =
            BeginAttempt(
                controller,
                session,
                0);

        bool staleAttemptAccepted =
            validator.TryValidateChoice(
                beforeAttempt,
                new ReactionChoice(
                    calculate.InstanceId),
                out _);

        var beforeDamage =
            new ReactionOpportunityContext(
                controller.Match,
                defender.PlayerId,
                SpecialActivationTiming
                    .IncomingAttackBeforeDamage,
                session,
                0,
                execution);

        bool blockEligible =
            validator.TryValidateChoice(
                beforeDamage,
                new ReactionChoice(block.InstanceId),
                out _);

        FinishAttempt(
            controller,
            session,
            execution);

        bool staleDamageAccepted =
            validator.TryValidateChoice(
                beforeDamage,
                new ReactionChoice(block.InstanceId),
                out _);

        Assert.IsTrue(calculateEligible);
        Assert.IsFalse(staleAttemptAccepted);

        Assert.IsTrue(blockEligible);
        Assert.IsFalse(staleDamageAccepted);
    }

    [Test]
    public void ReactionValidation_AfterDamage_OffersLegalRecovery()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartFinisherCatalogMatch(catalog);

        PlayerState attacker =
            BeginTurn(controller);

        PlayerState defender =
            controller.Match.GetOpponent(
                attacker.PlayerId);

        CardInstance secondWind =
            PrepareActualSpecialCard(
                controller,
                defender,
                SpecialType.SecondWind);

        CardInstance block =
            PrepareActualSpecialCard(
                controller,
                defender,
                SpecialType.Block);

        var sequence =
            PrepareSequence(
                controller,
                attacker,
                0,
                AttackTier.Tier1);

        EnterAttackPhase(controller);

        var session =
            Declare(controller, sequence);

        var execution =
            BeginAttempt(
                controller,
                session,
                0);

        var contact =
            controller.ResolveAttackContact(
                session,
                execution);

        Assert.IsTrue(contact.Success);

        AttackResult attack =
            contact.OperationResult.Value.Attack;

        var context =
            new ReactionOpportunityContext(
                controller.Match,
                defender.PlayerId,
                SpecialActivationTiming
                    .AfterIncomingAttackDamage,
                session,
                0,
                execution,
                attack);

        var validator =
            new ReactionValidator(controller);

        var choices =
            validator.GetEligibleChoices(context);

        Assert.IsTrue(
            controller.FinalizeAttackAttempt(
                session,
                attack).Success);

        CollectionAssert.Contains(
            choices,
            new ReactionChoice(
                secondWind.InstanceId));

        CollectionAssert.DoesNotContain(
            choices,
            new ReactionChoice(block.InstanceId));
    }
}
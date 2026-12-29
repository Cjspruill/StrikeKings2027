using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    [Test]
    public void OrdinaryDeclaration_IntimidateProtectsTarget()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        var controller = StartMatch();

        BeginTurn(controller);

        PlayerState attacker =
            controller.ActivePlayer;

        PlayerState defender =
            GetFinisherDefender(controller);

        ApplyTestIntimidate(
            controller,
            catalog,
            defender);

        var sequence = PrepareDamageSequence(
            controller,
            attacker,
            1);

        EnterAttackPhase(controller);

        Assert.That(
            controller.CanDeclareAttackSequence(
                attacker.PlayerId,
                defender.PlayerId,
                sequence),
            Is.False);

        var result =
            controller.DeclareAttackSequence(
                attacker.PlayerId,
                defender.PlayerId,
                sequence);

        Assert.That(result.Success, Is.False);

        Assert.That(
            result.Validation.Value.Outcome,
            Is.EqualTo(
                AttackValidationOutcome
                    .TargetProtectedByIntimidate));

        Assert.That(
            controller.Match.HasCommittedAttackThisTurn,
            Is.False);

        Assert.That(controller.IsResolving, Is.False);

        Assert.That(
            controller.ZoneManager.GetZone(
                sequence.Selections[0].CardInstanceId),
            Is.EqualTo(CardZone.Hand));
    }

    [Test]
    public void OrdinaryDeclaration_OwnIntimidateDoesNotBlockAttack()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        var controller = StartMatch();

        BeginTurn(controller);

        PlayerState attacker =
            controller.ActivePlayer;

        PlayerState defender =
            GetFinisherDefender(controller);

        ApplyTestIntimidate(
            controller,
            catalog,
            attacker);

        var sequence = PrepareDamageSequence(
            controller,
            attacker,
            1);

        EnterAttackPhase(controller);

        Assert.That(
            controller.CanDeclareAttackSequence(
                attacker.PlayerId,
                defender.PlayerId,
                sequence),
            Is.True);
    }

    [Test]
    public void NowOrNeverDeclaration_IntimidateProtectsTarget()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        var controller = StartMatch();

        BeginTurn(controller);

        PlayerState attacker =
            controller.ActivePlayer;

        PlayerState defender =
            GetFinisherDefender(controller);

        PrepareEnergy(
            controller,
            attacker,
            3);

        CardInstance card =
            PrepareTargetingNowOrNever(
                controller,
                attacker);

        ApplyTestIntimidate(
            controller,
            catalog,
            defender);

        EnterAttackPhase(controller);

        Assert.That(
            controller.CanDeclareNowOrNever(
                attacker.PlayerId,
                card.InstanceId),
            Is.False);

        var result = controller.PlayNowOrNever(
            attacker.PlayerId,
            card.InstanceId);

        Assert.That(result.Success, Is.False);
        Assert.That(result.WasCommitted, Is.False);
        Assert.That(result.WasExecuted, Is.False);

        Assert.That(
            result.CommitmentResult.Value
                .Validation.Outcome,
            Is.EqualTo(
                NowOrNeverValidationOutcome
                    .TargetProtectedByIntimidate));

        Assert.That(
            attacker.Energy.AvailableEnergy,
            Is.EqualTo(3));

        Assert.That(
            controller.ZoneManager.GetZone(
                card.InstanceId),
            Is.EqualTo(CardZone.Hand));

        Assert.That(
            controller.Match.HasCommittedAttackThisTurn,
            Is.False);

        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void CommittedOrdinaryAttack_IntimidateDoesNotInterrupt()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        var controller = StartMatch();

        BeginTurn(controller);

        PlayerState defender =
            GetFinisherDefender(controller);

        var sequence = PrepareDamageSequence(
            controller,
            controller.ActivePlayer,
            1);

        EnterAttackPhase(controller);

        var session = Declare(
            controller,
            sequence);

        // Inject the effect after commitment to verify
        // targeting is not checked retroactively.
        EffectInstance intimidate =
            ApplyTestIntimidate(
                controller,
                catalog,
                defender);

        var execution = BeginAttempt(
            controller,
            session,
            0);

        FinishAttempt(
            controller,
            session,
            execution);

        Assert.That(
            session.SequenceResult,
            Is.Not.Null);

        Assert.That(
            session.SequenceResult
                .LastFinalizedAttack.IsContact,
            Is.True);

        Assert.That(intimidate.IsExpired, Is.False);

        Assert.That(controller.IsResolving, Is.False);

        Assert.That(
            controller.CurrentPhase,
            Is.EqualTo(MatchPhase.Cleanup));
    }

    [Test]
    public void CommittedNowOrNever_IntimidateDoesNotInterrupt()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        var controller = StartMatch();

        BeginTurn(controller);

        PlayerState attacker =
            controller.ActivePlayer;

        PlayerState defender =
            GetFinisherDefender(controller);

        PrepareEnergy(
            controller,
            attacker,
            3);

        CardInstance card =
            PrepareTargetingNowOrNever(
                controller,
                attacker);

        EnterAttackPhase(controller);

        var committed =
            controller.NowOrNeverCommitments.TryCommit(
                attacker.PlayerId,
                card.InstanceId);

        Assert.That(committed.Success, Is.True);

        // Intentionally simulate a protection effect
        // appearing after the attack was committed.
        ApplyTestIntimidate(
            controller,
            catalog,
            defender);

        var result =
            controller.RetryCommittedNowOrNeverResolution(
                attacker.PlayerId,
                committed.Commitment);

        Assert.That(result.Success, Is.True);
        Assert.That(result.WasFinalized, Is.True);
        Assert.That(controller.IsResolving, Is.False);

        Assert.That(
            attacker.Energy.AvailableEnergy,
            Is.Zero);

        Assert.That(
            controller.ZoneManager.GetZone(
                card.InstanceId),
            Is.EqualTo(CardZone.DiscardPile));
    }

    [Test]
    public void Intimidate_RoundEndRestoresTargeting()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        var controller = StartMatch();

        BeginTurn(controller);

        PlayerState attacker =
            controller.ActivePlayer;

        PlayerState defender =
            GetFinisherDefender(controller);

        int startingRound =
            controller.RoundNumber;

        EffectInstance intimidate =
            ApplyTestIntimidate(
                controller,
                catalog,
                defender);

        var firstSequence = PrepareDamageSequence(
            controller,
            attacker,
            1);

        EnterAttackPhase(controller);

        Assert.That(
            controller.CanDeclareAttackSequence(
                attacker.PlayerId,
                defender.PlayerId,
                firstSequence),
            Is.False);

        Assert.That(
            controller.CompleteAttackPhase(
                attacker.PlayerId).Success,
            Is.True);

        FinishCleanupAndAdvance(controller);

        Assert.That(
            controller.RoundNumber,
            Is.EqualTo(startingRound));

        Assert.That(intimidate.IsExpired, Is.False);

        BeginTurn(controller);

        FinishTurn(controller);

        Assert.That(
            controller.RoundNumber,
            Is.EqualTo(startingRound + 1));

        Assert.That(intimidate.IsExpired, Is.True);

        Assert.That(
            defender.Effects.ActiveSpecial,
            Is.Null);

        BeginTurn(controller);

        Assert.That(
            controller.ActivePlayer,
            Is.SameAs(attacker));

        var nextSequence = PrepareDamageSequence(
            controller,
            attacker,
            1);

        EnterAttackPhase(controller);

        Assert.That(
            controller.CanDeclareAttackSequence(
                attacker.PlayerId,
                defender.PlayerId,
                nextSequence),
            Is.True);
    }

    [TestCase(VictoryReason.DurabilityDepleted)]
    [TestCase(VictoryReason.DeckExhaustion)]
    [TestCase(VictoryReason.NowOrNever)]
    public void MatchCompletion_ExpiresAllEffects(
        VictoryReason reason)
    {
        using var catalog =
            new EffectCatalogTestFixture();

        var controller = StartMatch();

        BeginTurn(controller);

        EnterAttackPhase(controller);

        PlayerState winner =
            controller.ActivePlayer;

        PlayerState opponent =
            GetFinisherDefender(controller);

        EffectInstance[] effects =
            PrepareTerminalEffects(
                controller,
                catalog);

        if (reason != VictoryReason.NowOrNever)
        {
            var damage =
    opponent.ResourceResolver.TryApplyDamage(
        opponent.Durability.CurrentDurability);

            Assert.That(damage.Success, Is.True);
            Assert.That(damage.IsDefeated, Is.True);

            Assert.That(
                opponent.IsDefeated,
                Is.True);
        }

        Assert.That(
            controller.Match.TryCompleteMatch(
                winner.PlayerId,
                reason),
            Is.True);

        Assert.That(
            controller.Status,
            Is.EqualTo(MatchStatus.Completed));

        Assert.That(
            controller.VictoryReason,
            Is.EqualTo(reason));

        AssertTerminalEffectsExpired(
            controller,
            effects);
    }

    [Test]
    public void AbortedMatch_ExpiresAllEffects()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        var controller = StartMatch();

        BeginTurn(controller);

        EffectInstance[] effects =
            PrepareTerminalEffects(
                controller,
                catalog);

        var result = controller.AbortMatch();

        Assert.That(result.Success, Is.True);

        Assert.That(
            controller.Status,
            Is.EqualTo(MatchStatus.Aborted));

        AssertTerminalEffectsExpired(
            controller,
            effects);
    }

    [Test]
    public void RejectedAbort_PreservesActiveEffects()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        var controller = StartMatch();

        BeginTurn(controller);

        PlayerState attacker =
            controller.ActivePlayer;

        var sequence = PrepareDamageSequence(
            controller,
            attacker,
            1);

        EnterAttackPhase(controller);

        var session = Declare(
            controller,
            sequence);

        EffectInstance intimidate =
            ApplyTestIntimidate(
                controller,
                catalog,
                attacker);

        var result = controller.AbortMatch();

        bool expiredAfterRejection =
            intimidate.IsExpired;

        bool retainedAfterRejection =
            ReferenceEquals(
                attacker.Effects.ActiveSpecial,
                intimidate);

        var execution = BeginAttempt(
            controller,
            session,
            0);

        FinishAttempt(
            controller,
            session,
            execution);

        Assert.That(result.Success, Is.False);

        Assert.That(
            result.Outcome,
            Is.EqualTo(
                MatchCommandOutcome.ResolutionInProgress));

        Assert.That(expiredAfterRejection, Is.False);

        Assert.That(retainedAfterRejection, Is.True);

        Assert.That(controller.IsActive, Is.True);
        Assert.That(controller.IsResolving, Is.False);
    }

    // -------------------------------------------------
    // Helpers
    // -------------------------------------------------

    private static EffectInstance ApplyTestIntimidate(
        MatchController controller,
        EffectCatalogTestFixture catalog,
        PlayerState owner)
    {
        var instance = new EffectInstance(
            20001,
            owner.PlayerId,
            owner.PlayerId,
            catalog.GetSpecial(SpecialType.Intimidate),
            controller.TurnNumber,
            controller.RoundNumber);

        Assert.That(
            owner.Effects.TryApplyEffect(instance),
            Is.Not.EqualTo(
                EffectSlotChangeOutcome.Rejected));

        return instance;
    }

    private static CardInstance PrepareTargetingNowOrNever(
        MatchController controller,
        PlayerState player)
    {
        CardInstance card =
            player.GetCardsInZone(CardZone.Hand)
                .FirstOrDefault(candidate =>
                    candidate.CardType ==
                        CardType.NowOrNever);

        if (card != null)
            return card;

        card = player
            .GetCardsInZone(CardZone.DrawPile)
            .First(candidate =>
                candidate.CardType ==
                    CardType.NowOrNever);

        Assert.That(
            controller.ZoneManager.TryTransferCard(
                card.InstanceId,
                CardZone.DrawPile,
                CardZone.Hand),
            Is.True);

        return card;
    }

    private static EffectInstance[] PrepareTerminalEffects(
        MatchController controller,
        EffectCatalogTestFixture catalog)
    {
        var effects = new EffectInstance[4];

        PlayerState[] players =
        {
            controller.PlayerOne,
            controller.PlayerTwo
        };

        for (int i = 0; i < players.Length; i++)
        {
            PlayerState owner = players[i];

            PlayerState opponent =
                players[1 - i];

            var special = new EffectInstance(
                21000 + i * 2,
                owner.PlayerId,
                owner.PlayerId,
                catalog.GetSpecial(
                    SpecialType.Intimidate),
                controller.TurnNumber,
                controller.RoundNumber);

            var finisher = new EffectInstance(
                21001 + i * 2,
                opponent.PlayerId,
                owner.PlayerId,
                catalog.GetFinisher(
                    FinisherType.Staggered),
                controller.TurnNumber,
                controller.RoundNumber);

            Assert.That(
                owner.Effects.TryApplyEffect(special),
                Is.Not.EqualTo(
                    EffectSlotChangeOutcome.Rejected));

            Assert.That(
                owner.Effects.TryApplyEffect(finisher),
                Is.Not.EqualTo(
                    EffectSlotChangeOutcome.Rejected));

            effects[i * 2] = special;
            effects[i * 2 + 1] = finisher;
        }

        return effects;
    }

    private static void AssertTerminalEffectsExpired(
        MatchController controller,
        EffectInstance[] effects)
    {
        foreach (EffectInstance effect in effects)
        {
            Assert.That(
                effect.IsExpired,
                Is.True);
        }

        Assert.That(
            controller.PlayerOne.Effects.ActiveSpecial,
            Is.Null);

        Assert.That(
            controller.PlayerOne.Effects.ActiveFinisher,
            Is.Null);

        Assert.That(
            controller.PlayerTwo.Effects.ActiveSpecial,
            Is.Null);

        Assert.That(
            controller.PlayerTwo.Effects.ActiveFinisher,
            Is.Null);

        Assert.That(
            controller.IsTerminal,
            Is.True);

        Assert.That(
            controller.IsResolving,
            Is.False);
    }
}
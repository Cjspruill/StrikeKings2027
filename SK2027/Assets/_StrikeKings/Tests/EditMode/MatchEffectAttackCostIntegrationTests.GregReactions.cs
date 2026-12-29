using System.Linq;
using NUnit.Framework;
using UnityEditor;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    private MatchController CreateGregContinuationMatch(
        EffectCatalogTestFixture catalog,
        string fighter = "Greg")
    {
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

        var controller = MatchController.Create(settings);

        Assert.That(
            controller.InitializeMatch().Success,
            Is.True);

        return controller;
    }

    private static PlayerState PrepareGregOwnTurn(
        MatchController controller)
    {
        if (controller.ActivePlayer != controller.PlayerOne)
        {
            BeginTurn(controller);
            FinishTurn(controller);
        }

        PlayerState player = BeginTurn(controller);

        Assert.That(player, Is.SameAs(controller.PlayerOne));

        EnterAttackPhase(controller);

        return player;
    }

    private static int OpenGregContinuationWindow(
        ReactionManager manager,
        ReactionOpportunityContext context)
    {
        manager.OpenReaction(context, 100d);

        Assert.That(
            manager.CurrentState,
            Is.EqualTo(ReactionWindowState.Available));

        int id = (int)manager.CurrentWindowId;

        Assert.That(
            manager.TryClaim(
                id,
                context.AuthorizedPlayerId,
                101d),
            Is.True);

        return id;
    }

    private static ReactionChoice GetGregChoice(
        ReactionManager manager,
        int windowId,
        PlayerState owner,
        CardInstance card,
        FightOrFlightChoice choice =
            FightOrFlightChoice.None)
    {
        return manager.GetClaimedChoices(
                windowId,
                owner.PlayerId)
            .Single(offer =>
                offer.CardInstanceId == card.InstanceId &&
                offer.Choice == choice);
    }

    private static void AssertGregAllowance(
        MatchController controller,
        PlayerState owner,
        int expectedAllowance,
        int expectedUses)
    {
        Assert.That(
            controller.SpecialCards.Allowances
                .TryGetAllowance(
                    owner.PlayerId,
                    out int allowance,
                    out int uses),
            Is.True);

        Assert.That(
            allowance,
            Is.EqualTo(expectedAllowance));

        Assert.That(
            uses,
            Is.EqualTo(expectedUses));
    }

    [Test]
    public void GregReaction_TwoSpecials_OneClaim()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = CreateGregContinuationMatch(catalog);
        PlayerState owner = PrepareGregOwnTurn(controller);

        var first = PrepareActualSpecialCard(
            controller, owner, SpecialType.Flow);
        var second = PrepareActualSpecialCard(
            controller, owner, SpecialType.Calculate);
        var third = PrepareActualSpecialCard(
            controller, owner, SpecialType.BurnOut);

        var manager = new ReactionManager(controller);
        int id = OpenGregContinuationWindow(
            manager, CreateManagerOwnContext(controller));

        var firstChoice = GetGregChoice(
            manager, id, owner, first);
        var secondChoice = GetGregChoice(
            manager, id, owner, second);
        var thirdChoice = GetGregChoice(
            manager, id, owner, third);

        var remaining = manager.RemainingClaimSeconds;

        var firstResult = manager.TrySelectReactionChoice(
            id, owner.PlayerId, firstChoice);

        Assert.That(firstResult.Success, Is.True);
        Assert.That(firstResult.WasFinalized, Is.True);
        Assert.That(firstResult.WindowContinues, Is.True);
        Assert.That(manager.CurrentWindowId, Is.EqualTo(id));
        Assert.That(
            manager.CurrentState,
            Is.EqualTo(ReactionWindowState.Claimed));
        Assert.That(manager.HasPendingSpecialCommitment, Is.False);
        Assert.That(manager.HasPendingClosure, Is.False);
        Assert.That(manager.DecisionOwnerId, Is.EqualTo(owner.PlayerId));
        Assert.That(manager.RemainingClaimSeconds, Is.EqualTo(remaining));

        Assert.That(manager.TryClaim(id, owner.PlayerId, 1000d), Is.False);
        manager.TryAdvanceTo(id, 1000d);
        Assert.That(
            manager.CurrentState,
            Is.EqualTo(ReactionWindowState.Claimed));
        Assert.That(manager.RemainingClaimSeconds, Is.EqualTo(remaining));

        Assert.That(
            manager.GetClaimedChoices(id, owner.PlayerId)
                .Any(choice => choice.CardInstanceId == first.InstanceId),
            Is.False);

        Assert.That(
            manager.TrySelectReactionChoice(
                id, owner.PlayerId, firstChoice).WasCommitted,
            Is.False);

        int opponentId =
            controller.Match.GetOpponent(owner.PlayerId).PlayerId;

        Assert.That(
            manager.TrySelectReactionChoice(
                id, opponentId, secondChoice).WasCommitted,
            Is.False);

        AssertGregAllowance(controller, owner, 2, 1);
        Assert.That(
            controller.ZoneManager.GetZone(first.InstanceId),
            Is.EqualTo(CardZone.DiscardPile));

        var secondResult = manager.TrySelectReactionChoice(
            id, owner.PlayerId, secondChoice);

        Assert.That(secondResult.Success, Is.True);
        Assert.That(secondResult.WasFinalized, Is.True);
        Assert.That(secondResult.WindowContinues, Is.False);
        Assert.That(manager.HasPendingClosure, Is.True);

        Assert.That(
            manager.TrySelectReactionChoice(
                id, owner.PlayerId, thirdChoice).WasCommitted,
            Is.False);

        AssertGregAllowance(controller, owner, 2, 2);

        Assert.That(
            controller.ZoneManager.GetZone(second.InstanceId),
            Is.EqualTo(CardZone.DiscardPile));
        Assert.That(
            controller.ZoneManager.GetZone(third.InstanceId),
            Is.EqualTo(CardZone.Hand));

        Assert.That(
            owner.Effects.ActiveSpecial.Special,
            Is.EqualTo(SpecialType.Calculate));

        Assert.That(manager.TryConsumeClosure(id, out var closure), Is.True);
        Assert.That(closure.CommittedSpecialCount, Is.EqualTo(2));
        Assert.That(
            closure.SpecialFinalizations[0],
            Is.SameAs(firstResult.Finalization));
        Assert.That(
            closure.SpecialFinalizations[1],
            Is.SameAs(secondResult.Finalization));

        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void GregReaction_SecondSelectionMayBeDeclined()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = CreateGregContinuationMatch(catalog);
        PlayerState owner = PrepareGregOwnTurn(controller);

        var first = PrepareActualSpecialCard(
            controller, owner, SpecialType.Flow);
        var second = PrepareActualSpecialCard(
            controller, owner, SpecialType.Calculate);

        var manager = new ReactionManager(controller);
        int id = OpenGregContinuationWindow(
            manager, CreateManagerOwnContext(controller));

        var result = manager.TrySelectReactionChoice(
            id, owner.PlayerId,
            GetGregChoice(manager, id, owner, first));

        Assert.That(result.WindowContinues, Is.True);
        Assert.That(
            manager.TryDecline(id, owner.PlayerId, 1000d),
            Is.True);

        Assert.That(
            manager.CurrentCloseReason,
            Is.EqualTo(ReactionWindowCloseReason.Declined));
        Assert.That(manager.TryConsumeClosure(id, out var closure), Is.True);
        Assert.That(closure.CommittedSpecialCount, Is.EqualTo(1));
        Assert.That(
            closure.SpecialFinalizations[0],
            Is.SameAs(result.Finalization));
        Assert.That(
            controller.ZoneManager.GetZone(second.InstanceId),
            Is.EqualTo(CardZone.Hand));

        AssertGregAllowance(controller, owner, 2, 1);
    }

    [Test]
    public void GregReaction_NoSecondLegalChoice_Closes()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = CreateGregContinuationMatch(catalog);
        PlayerState owner = PrepareGregOwnTurn(controller);

        var card = PrepareActualSpecialCard(
            controller, owner, SpecialType.Flow);

        // Block cannot be activated in this own-turn window.
        PrepareActualSpecialCard(
            controller, owner, SpecialType.Block,
            SpecialTrigger.BeforeDamage);

        var manager = new ReactionManager(controller);
        int id = OpenGregContinuationWindow(
            manager, CreateManagerOwnContext(controller));

        var result = manager.TrySelectReactionChoice(
            id, owner.PlayerId,
            GetGregChoice(manager, id, owner, card));

        Assert.That(result.Success, Is.True);
        Assert.That(result.WindowContinues, Is.False);
        Assert.That(manager.HasPendingClosure, Is.True);
        AssertGregAllowance(controller, owner, 2, 1);

        Assert.That(manager.TryConsumeClosure(id, out var closure), Is.True);
        Assert.That(closure.CommittedSpecialCount, Is.EqualTo(1));
    }

    [TestCase("Greg", true, 2)]
    [TestCase("Abraxas", false, 1)]
    public void SpecialReaction_ExhaustedAllowance_Closes(
        string fighter,
        bool spendEarlierUse,
        int expectedAllowance)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller =
            CreateGregContinuationMatch(catalog, fighter);
        PlayerState owner = PrepareGregOwnTurn(controller);

        if (spendEarlierUse)
        {
            PlayActualOpenSpecial(
                controller, catalog, owner, SpecialType.BurnOut);
        }

        var first = PrepareActualSpecialCard(
            controller, owner, SpecialType.Flow);
        var second = PrepareActualSpecialCard(
            controller, owner, SpecialType.Calculate);

        var manager = new ReactionManager(controller);
        int id = OpenGregContinuationWindow(
            manager, CreateManagerOwnContext(controller));

        var result = manager.TrySelectReactionChoice(
            id, owner.PlayerId,
            GetGregChoice(manager, id, owner, first));

        Assert.That(result.Success, Is.True);
        Assert.That(result.WindowContinues, Is.False);
        Assert.That(manager.HasPendingClosure, Is.True);

        AssertGregAllowance(
            controller, owner, expectedAllowance, expectedAllowance);

        Assert.That(
            controller.ZoneManager.GetZone(second.InstanceId),
            Is.EqualTo(CardZone.Hand));
        Assert.That(manager.TryConsumeClosure(id, out var closure), Is.True);
        Assert.That(closure.CommittedSpecialCount, Is.EqualTo(1));
    }

    [Test]
    public void GregReaction_FailedCommittedEffect_ConsumesUseAndContinues()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = CreateGregContinuationMatch(catalog);
        PlayerState owner = PrepareGregOwnTurn(controller);

        var first = PrepareActualSpecialCard(
            controller, owner, SpecialType.Flow);
        var second = PrepareActualSpecialCard(
            controller, owner, SpecialType.Calculate);

        var manager = new ReactionManager(controller);
        int id = OpenGregContinuationWindow(
            manager, CreateManagerOwnContext(controller));

        var committed = manager.TryCommitSelection(
            id, owner.PlayerId,
            GetGregChoice(manager, id, owner, first));

        Assert.That(committed.WasCommitted, Is.True);
        Assert.That(committed.Commitment.TryMarkUnexecutedEffectFailed(), Is.True);

        var firstResult = manager.TryCompleteSelection(id);

        Assert.That(firstResult.Success, Is.False);
        Assert.That(firstResult.WasFinalized, Is.True);
        Assert.That(firstResult.WindowContinues, Is.True);

        AssertGregAllowance(controller, owner, 2, 1);

        Assert.That(
            controller.ZoneManager.GetZone(first.InstanceId),
            Is.EqualTo(CardZone.DiscardPile));

        var secondResult = manager.TrySelectReactionChoice(
            id, owner.PlayerId,
            GetGregChoice(manager, id, owner, second));

        Assert.That(secondResult.Success, Is.True);
        Assert.That(secondResult.WindowContinues, Is.False);
        AssertGregAllowance(controller, owner, 2, 2);

        Assert.That(manager.TryConsumeClosure(id, out var closure), Is.True);
        Assert.That(closure.CommittedSpecialCount, Is.EqualTo(2));
        Assert.That(
            closure.SpecialFinalizations[0].WasEffectResolved,
            Is.False);
        Assert.That(
            closure.SpecialFinalizations[1].WasEffectResolved,
            Is.True);
    }

    [Test]
    public void GregReaction_DigDeep_RefreshesChoicesFromCurrentHand()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = CreateGregContinuationMatch(catalog);
        PlayerState owner = PrepareGregOwnTurn(controller);

        var first = PrepareActualSpecialCard(
            controller, owner, SpecialType.DigDeep);

        var pile = owner.GetCardsInZone(CardZone.DrawPile).ToArray();

        var drawnSpecial = pile.First(
            card => card.CardType == CardType.Special);

        var serialized = new SerializedObject(drawnSpecial.Definition);

        serialized.FindProperty("specialType").intValue =
            (int)SpecialType.Calculate;
        serialized.FindProperty("triggers").intValue =
            (int)SpecialTrigger.OwnTurn;
        serialized.FindProperty("energyCost").intValue = 0;
        serialized.ApplyModifiedPropertiesWithoutUndo();

        // Exactly three cards will remain available to draw,
        // so this test does not depend on deck ordering.
        int[] keep = pile
            .Where(card => card.CardType != CardType.Special)
            .Take(2)
            .Select(card => card.InstanceId)
            .Concat(new[] { drawnSpecial.InstanceId })
            .ToArray();

        Assert.That(keep.Length, Is.EqualTo(3));

        foreach (var card in pile)
        {
            if (!keep.Contains(card.InstanceId))
            {
                Assert.That(
                    controller.ZoneManager.TryTransferCard(
                        card.InstanceId,
                        CardZone.DrawPile,
                        CardZone.DiscardPile),
                    Is.True);
            }
        }

        var manager = new ReactionManager(controller);
        int id = OpenGregContinuationWindow(
            manager, CreateManagerOwnContext(controller));

        Assert.That(
            manager.GetClaimedChoices(id, owner.PlayerId)
                .Any(choice => choice.CardInstanceId ==
                    drawnSpecial.InstanceId),
            Is.False);

        var result = manager.TrySelectReactionChoice(
            id, owner.PlayerId,
            GetGregChoice(manager, id, owner, first));

        Assert.That(result.Success, Is.True);
        Assert.That(result.WindowContinues, Is.True);
        Assert.That(
            controller.ZoneManager.GetZone(drawnSpecial.InstanceId),
            Is.EqualTo(CardZone.Hand));

        var second = manager.TrySelectReactionChoice(
            id, owner.PlayerId,
            GetGregChoice(manager, id, owner, drawnSpecial));

        Assert.That(second.Success, Is.True);
        Assert.That(second.WindowContinues, Is.False);
        Assert.That(manager.TryConsumeClosure(id, out var closure), Is.True);
        Assert.That(closure.CommittedSpecialCount, Is.EqualTo(2));
        AssertGregAllowance(controller, owner, 2, 2);
    }

    [TestCase(SpecialType.Block, SpecialType.PerfectBlock, 2)]
    [TestCase(SpecialType.PerfectBlock, SpecialType.Block, 7)]
    public void GregReaction_TwoDefenses_LatestApplies(
        SpecialType firstSpecial,
        SpecialType secondSpecial,
        int expectedDamage)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = CreateGregContinuationMatch(catalog);

        // Greg must be the defender, not the current attacker.
        if (controller.ActivePlayer == controller.PlayerOne)
        {
            BeginTurn(controller);
            FinishTurn(controller);
        }

        PlayerState attacker = BeginTurn(controller);

        PlayerState greg = controller.Match.GetOpponent(attacker.PlayerId);

        Assert.That(greg, Is.SameAs(controller.PlayerOne));

        var first = PrepareActualSpecialCard(
            controller, greg, firstSpecial,
            SpecialTrigger.BeforeDamage | SpecialTrigger.BeforeDefeat);
        var second = PrepareActualSpecialCard(
            controller, greg, secondSpecial,
            SpecialTrigger.BeforeDamage | SpecialTrigger.BeforeDefeat);

        var sequence = PrepareDamageSequence(
            controller, attacker, 12);

        EnterAttackPhase(controller);

        var session = Declare(controller, sequence);
        var execution = BeginAttempt(controller, session, 0);

        var context = new ReactionOpportunityContext(
            controller.Match,
            greg.PlayerId,
            SpecialActivationTiming.IncomingAttackBeforeDamage,
            session, 0, execution);

        var manager = new ReactionManager(controller);
        int id = OpenGregContinuationWindow(manager, context);

        var firstResult = manager.TrySelectReactionChoice(
            id, greg.PlayerId,
            GetGregChoice(manager, id, greg, first));

        Assert.That(firstResult.Success, Is.True);
        Assert.That(firstResult.WindowContinues, Is.True);
        Assert.That(controller.IsResolving, Is.True);

        var secondResult = manager.TrySelectReactionChoice(
            id, greg.PlayerId,
            GetGregChoice(manager, id, greg, second));

        Assert.That(secondResult.Success, Is.True);
        Assert.That(secondResult.WindowContinues, Is.False);
        Assert.That(controller.IsResolving, Is.True);

        Assert.That(manager.TryConsumeClosure(id, out var closure), Is.True);

        var attack = ResolveDamageAttack(controller, session, execution);
        FinalizeDamageAttack(controller, session, attack);

        Assert.That(closure.CommittedSpecialCount, Is.EqualTo(2));
        Assert.That(
            closure.SpecialFinalizations.All(
                item => item.PreservedAttackResolution),
            Is.True);

        Assert.That(attack.IsContact, Is.True);
        Assert.That(attack.DurabilityLost, Is.EqualTo(expectedDamage));
        Assert.That(controller.IsResolving, Is.False);

        AssertGregAllowance(controller, greg, 2, 2);
    }
}

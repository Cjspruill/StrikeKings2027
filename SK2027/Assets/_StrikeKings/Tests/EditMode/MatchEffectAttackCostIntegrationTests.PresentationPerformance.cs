using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    [Test]
    public void PresentationCurrent_RepeatedAttackChecksNeverEnumerateAgain()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas",
            MatchMode.LocalPlayerVsPlayer, MatchInputScheme.SharedKeyboardMouse);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        ClearSchedulingFixtureHandSpecials(controller);
        ClearEnumerationHand(controller, owner);
        var preparation = PrepareSequence(controller, owner, 0, AttackTier.Tier1, AttackTier.Tier2, AttackTier.Tier3);
        ConfigureEnumerationAttack(controller, preparation.Selections[0].CardInstanceId,
            AttackTier.Tier1 | AttackTier.Tier2);
        ConfigureEnumerationAttack(controller, preparation.Selections[1].CardInstanceId, AttackTier.Tier2);
        ConfigureEnumerationAttack(controller, preparation.Selections[2].CardInstanceId, AttackTier.Tier3);

        var source = LocalInputDevice.KeyboardMouse;
        var router = new LocalInputRouter(controller, source, source);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var view = RouterCapture(router, source);
        Assert.That(view.LegalActions.Commands.Count(c => c.Type == GameCommandType.DeclareAttackSequence),
            Is.GreaterThan(3));
        long queries = processor.LegalActionEnumerationCount;
        var eventCount = controller.GameplayEventCount;
        for (int i = 0; i < 256; i++)
            Assert.That(router.IsCurrentDecision(source, view), Is.True);
        Assert.That(processor.LegalActionEnumerationCount, Is.EqualTo(queries));
        Assert.That(controller.GameplayEventCount, Is.EqualTo(eventCount));
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Attack));
    }

    [Test]
    public void PresentationCurrent_RejectsInvalidationWithoutRenewingDecision()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas",
            MatchMode.LocalPlayerVsPlayer, MatchInputScheme.SharedKeyboardMouse);
        ClearSchedulingFixtureHandSpecials(controller);
        var source = LocalInputDevice.KeyboardMouse;
        var router = new LocalInputRouter(controller, source, source);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(100d), Is.True);
        var view = RouterCapture(router, source);
        long queries = processor.LegalActionEnumerationCount;
        Assert.That(router.IsCurrentDecision(LocalInputDevice.Gamepad(99), view), Is.False);
        Assert.That(router.IsCurrentDecision(source, view), Is.True);
        processor.InvalidateDecisionForAuthorityTransition();
        Assert.That(router.IsCurrentDecision(source, view), Is.False);
        Assert.That(processor.LegalActionEnumerationCount, Is.EqualTo(queries));
        var renewed = RouterCapture(router, source);
        Assert.That(renewed.Context, Is.Not.EqualTo(view.Context));
        Assert.That(router.IsCurrentDecision(source, view), Is.False);
        Assert.That(router.IsCurrentDecision(source, renewed), Is.True);
    }

    [Test]
    public void PresentationCurrent_SubmissionStillPerformsLiveEnumeration()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas",
            MatchMode.LocalPlayerVsPlayer, MatchInputScheme.SharedKeyboardMouse);
        ClearSchedulingFixtureHandSpecials(controller);
        var source = LocalInputDevice.KeyboardMouse;
        var router = new LocalInputRouter(controller, source, source);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(100d), Is.True);
        var view = RouterCapture(router, source);
        long queries = processor.LegalActionEnumerationCount;
        Assert.That(router.IsCurrentDecision(source, view), Is.True);
        Assert.That(processor.LegalActionEnumerationCount, Is.EqualTo(queries));
        var begin = view.LegalActions.Commands.Single(c => c.Type == GameCommandType.BeginDraw);
        Assert.That(router.TrySubmitAction(source, view, begin, 100d, out var result), Is.True);
        Assert.That(result.Success, Is.True);
        Assert.That(processor.LegalActionEnumerationCount, Is.GreaterThan(queries));
        Assert.That(router.IsCurrentDecision(source, view), Is.False);
    }

    [Test]
    public void PresentationCurrent_OldAttackCannotCommitAfterCardLeavesHand()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas",
            MatchMode.LocalPlayerVsPlayer, MatchInputScheme.SharedKeyboardMouse);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        ClearSchedulingFixtureHandSpecials(controller);
        var sequence = PrepareDamageSequence(controller, owner, 12);
        var source = LocalInputDevice.KeyboardMouse;
        var router = new LocalInputRouter(controller, source, source);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var view = RouterCapture(router, source);
        int cardId = sequence.Selections[0].CardInstanceId;
        var attack = view.LegalActions.Commands.First(c => c.Type == GameCommandType.DeclareAttackSequence &&
            c.AttackSequence.Count == 1 && c.AttackSequence.Selections[0].CardInstanceId == cardId);

        // A test-only direct mutation exercises the live submission guard
        // even if the display stamp happens to remain unchanged.
        Assert.That(controller.ZoneManager.TryTransferCard(cardId, CardZone.Hand, CardZone.DiscardPile), Is.True);
        bool forwarded = router.TrySubmitAction(source, view, attack, 102d, out var result);
        Assert.That(!forwarded || (result != null && !result.Success), Is.True);
        Assert.That(controller.ZoneManager.GetZone(cardId), Is.EqualTo(CardZone.DiscardPile));
        Assert.That(controller.IsResolving, Is.False);
    }
}

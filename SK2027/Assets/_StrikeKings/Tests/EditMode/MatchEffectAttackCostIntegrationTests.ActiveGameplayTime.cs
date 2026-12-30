using System.Collections.Generic;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    [TestCase(false)]
    [TestCase(true)]
    public void ActiveTime_GregRealDecisionTransitionsAreGuardedAndDoNotCreateSecondClaim(bool declineSecond)
    {
        using var catalog = new EffectCatalogTestFixture();
        var original = CreateSettings("Greg", "Bones", MatchMode.LocalPlayerVsPlayer, 123);
        var settings = new MatchSettings(original.Mode, original.InputScheme, original.Difficulty,
            original.Seed, original.CardDatabase, original.PlayerOneFighter, original.PlayerTwoFighter,
            3f, catalog.Catalog);
        using var c = MatchController.Create(settings);
        using var recorder = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));
        var pauses = new List<bool>();
        var guards = new List<bool>();
        Assert.That(c.RegisterDecisionPauseObserver(paused =>
        {
            pauses.Add(paused);
            guards.Add(GameplayObserverMutationGuard.IsActive);
        }), Is.True);
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(recorder.TryEnableActiveGameplayTiming(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        var owner = PrepareGregOwnTurn(c);
        ClearSchedulingFixtureHandSpecials(c);
        var first = PrepareActualSpecialCard(c, owner, SpecialType.Flow);
        var second = PrepareActualSpecialCard(c, owner, SpecialType.Calculate);
        var m = c.Reactions;
        Assert.That(m.OpenReaction(CreateManagerOwnContext(c), 100d), Is.EqualTo(ReactionOpenOutcome.Opened));
        int id = (int)m.CurrentWindowId;
        Assert.That(m.TryConfirmReadiness(id, owner.PlayerId, 100d), Is.True);
        Assert.That(pauses, Is.Empty);
        Assert.That(m.TryClaim(id, owner.PlayerId, 101d), Is.True);
        Assert.That(m.TrySelectReactionChoice(id, owner.PlayerId, GetGregChoice(m, id, owner, first)).WindowContinues, Is.True);
        if (declineSecond) Assert.That(m.TryDecline(id, owner.PlayerId, 102d), Is.True);
        else Assert.That(m.TrySelectReactionChoice(id, owner.PlayerId, GetGregChoice(m, id, owner, second)).Success, Is.True);
        Assert.That(m.TryConsumeClosure(id, out _), Is.True);
        Assert.That(pauses, Is.EqualTo(new[] { true, false, true, false }));
        Assert.That(guards, Is.EqualTo(new[] { true, true, true, true }));
        var loser = c.Match.GetOpponent(owner.PlayerId);
        var damage = loser.ResourceResolver.TryApplyDamage(loser.Durability.CurrentDurability);
        Assert.That(c.ResolveResourceVictory(loser, damage).IsMatchCompleted, Is.True);
        Assert.That(recorder.CaptureClosure.ActiveGameplayDuration.HasValue, Is.True);
        Assert.That(recorder.CaptureClosure.EventTally.GetCount(GameplayEventType.ReactionWindowClaimed), Is.EqualTo(1));
    }
}

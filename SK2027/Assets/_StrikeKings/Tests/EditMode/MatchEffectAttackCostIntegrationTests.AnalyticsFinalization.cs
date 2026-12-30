using System.Linq;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    [TestCase(false)]
    [TestCase(true)]
    public void Finalization_ReactionCancellationPrecedesImmutableAbortSnapshot(bool claimed)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var r = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));
        using var c = StartReactionAnalyticsMatch(catalog, r);
        var owner = EnterReactionAuthorityAttackPhase(c);
        PrepareActualSpecialCard(c, owner, SpecialType.Flow);
        int id = OpenLifecycleOwnReaction(c, owner);
        if (claimed)
            Assert.That(c.Reactions.TryClaim(id, owner.PlayerId, 103d), Is.True);
        Assert.That(c.AbortMatch().Success, Is.True);
        var f = r.FinalizedMatch;
        Assert.That(f, Is.Not.Null);
        Assert.That(f.IsAborted, Is.True);
        var observation = f.ReactionObservations.Single(x => x.PlayerIndex == EffectParticipantIndex(c, owner));
        Assert.That(observation.ObservedWindowsOffered, Is.EqualTo(1));
        Assert.That(observation.PendingUnclassifiedWindows, Is.Zero);
        Assert.That(observation.Statistics.WindowsClaimed, Is.EqualTo(claimed ? 1 : 0));
        Assert.That(observation.Statistics.WindowsCanceled, Is.EqualTo(claimed ? 0 : 1));
        Assert.That(observation.CanceledAfterClaim, Is.EqualTo(claimed ? 1 : 0));
        Assert.That(f.TerminalSequenceNumber, Is.EqualTo(c.GameplayEventCount));
        Assert.That(f.CompletedRecord, Is.Null);
    }

    [Test]
    public void Finalization_ResolvedSpecialAndExpiredEffectSurviveTerminalConsolidation()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var r = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));
        using var c = StartReactionAnalyticsMatch(catalog, r, strict: false, firstFighter: "Greg");
        var owner = PrepareGregOwnTurn(c);
        ClearSchedulingFixtureHandSpecials(c);
        var card = PrepareActualSpecialCard(c, owner, SpecialType.Flow);
        var m = c.Reactions;
        int id = OpenGregContinuationWindow(m, CreateManagerOwnContext(c));
        var selected = m.TrySelectReactionChoice(id, owner.PlayerId, GetGregChoice(m, id, owner, card));
        Assert.That(selected.Success, Is.True);
        // Greg can continue selecting; decline only if the window remained open.
        if (selected.WindowContinues)
            Assert.That(m.TryDecline(id, owner.PlayerId, 102d), Is.True);
        Assert.That(m.TryConsumeClosure(id, out _), Is.True);
        int seat = EffectParticipantIndex(c, owner);
        Assert.That(c.AbortMatch().Success, Is.True);
        var f = r.FinalizedMatch;
        Assert.That(f.IsAborted, Is.True);
        var reaction = f.ReactionStatistics.Records.Single(x => x.PlayerIndex == seat);
        Assert.That(reaction.WindowsClaimed, Is.EqualTo(1));
        Assert.That(reaction.ReactionsSubmitted, Is.EqualTo(1));
        Assert.That(reaction.ReactionsResolved, Is.EqualTo(1));
        var cardStats = f.CardStatistics.Records.Single(x => x.PlayerIndex == seat && x.CardId == card.CardId);
        Assert.That(cardStats.TimesPlayed, Is.EqualTo(1));
        Assert.That(cardStats.TimesResolved, Is.EqualTo(1));
        var effect = f.EffectStatistics.Records.Single(x => x.PlayerIndex == seat && x.EffectId == "Special:Flow");
        Assert.That(effect.TimesApplied, Is.EqualTo(1));
        Assert.That(effect.TimesExpired, Is.EqualTo(1));
        Assert.That(f.EffectAttributions.Any(x => x.SourcePlayerIndex == seat && x.SourceCardId == card.CardId), Is.True);
        Assert.That(f.CompletedRecord, Is.Null);
    }
}

using System.Linq;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    [TestCase(false)]
    [TestCase(true)]
    public void Cleanup_PendingOrClaimedWindowRemainsObservedWithoutSynthesizedClosure(bool claimed)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var r = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));
        using var c = StartReactionAnalyticsMatch(catalog, r);
        var owner = EnterReactionAuthorityAttackPhase(c);
        PrepareActualSpecialCard(c, owner, SpecialType.Flow);
        int id = OpenLifecycleOwnReaction(c, owner);
        if (claimed) Assert.That(c.Reactions.TryClaim(id, owner.PlayerId, 103d), Is.True);
        int seat = EffectParticipantIndex(c, owner);
        Assert.That(r.TryDetach(), Is.True);
        var f = r.CaptureClosure;
        Assert.That(f.IsPartial, Is.True);
        Assert.That(f.Reason, Is.EqualTo(AnalyticsCaptureCloseReason.Detached));
        Assert.That(c.AbortMatch().Success, Is.True);
        Assert.That(r.CaptureClosure, Is.SameAs(f));
        var observed = f.ReactionObservations.Single(x => x.PlayerIndex == seat);
        Assert.That(observed.ObservedWindowsOffered, Is.EqualTo(1));
        Assert.That(observed.PendingUnclassifiedWindows, Is.EqualTo(claimed ? 0 : 1));
        Assert.That(observed.Statistics.WindowsClaimed, Is.EqualTo(claimed ? 1 : 0));
        Assert.That(observed.Statistics.WindowsCanceled, Is.Zero);
        Assert.That(observed.CanceledAfterClaim, Is.Zero);
        Assert.That(r.FinalizedMatch, Is.Null);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Cleanup_AbortWithPendingReactionSealsAfterRealCancellation(bool claimed)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var r = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));
        using var c = StartReactionAnalyticsMatch(catalog, r);
        var owner = EnterReactionAuthorityAttackPhase(c);
        PrepareActualSpecialCard(c, owner, SpecialType.Flow);
        int id = OpenLifecycleOwnReaction(c, owner);
        if (claimed) Assert.That(c.Reactions.TryClaim(id, owner.PlayerId, 103d), Is.True);
        Assert.That(c.AbortMatch().Success, Is.True);
        var f = r.CaptureClosure;
        Assert.That(f.Reason, Is.EqualTo(AnalyticsCaptureCloseReason.Aborted));
        Assert.That(f.IsPartial, Is.False);
        var observed = f.ReactionObservations.Single(x => x.PlayerIndex == EffectParticipantIndex(c, owner));
        Assert.That(observed.PendingUnclassifiedWindows, Is.Zero);
        Assert.That(observed.Statistics.WindowsCanceled, Is.EqualTo(claimed ? 0 : 1));
        Assert.That(observed.CanceledAfterClaim, Is.EqualTo(claimed ? 1 : 0));
        Assert.That(f.FinalizedMatch, Is.SameAs(r.FinalizedMatch));
        Assert.That(r.TryCleanupCapture(), Is.True);
        Assert.That(r.CaptureClosure, Is.SameAs(f));
    }
}

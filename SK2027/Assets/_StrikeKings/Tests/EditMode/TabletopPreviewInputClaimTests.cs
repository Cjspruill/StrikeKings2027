#if UNITY_EDITOR
using System;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using StrikeKings.Presentation;
using UnityEditor;
using UnityEngine;

public sealed class TabletopPreviewInputClaimTests
{
    private sealed class Scope : IDisposable
    {
        private readonly GameObject root;
        public ReleaseMatchSceneHost Host { get; }
        public PresentationLifecycleDriver Driver { get; }

        public Scope()
        {
            root = new GameObject("Preview claim fixture");
            Host = root.AddComponent<ReleaseMatchSceneHost>();
            Driver = root.AddComponent<PresentationLifecycleDriver>();
        }

        public void Dispose()
        {
            Driver.ReleaseInput();
            Host.TryStopMatch();
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void UnfocusedRequestWaitsForFocusThenClaimsWithoutTickingMatch()
    {
        using var s = new Scope();
        var content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(
            "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset");
        Assert.That(content, Is.Not.Null);
        Assert.That(s.Host.TryStartMatch(content, new ReleaseSceneLaunchOptions()), Is.True, s.Host.LastError);
        var id = s.Host.MatchId;
        var ticks = s.Host.FrameTickCount;
        s.Host.SetInputFocus(false);
        s.Driver.SetPresentationFocus(false);
        Assert.That(s.Driver.TryClaimInput(), Is.False);
        Assert.That(s.Driver.RequestTabletopPreviewInput(), Is.True);
        Assert.That(s.Driver.PreviewInputClaimPending, Is.True);
        Assert.That(s.Driver.RefreshNow(), Is.Null);
        Assert.That(s.Driver.OwnsInput, Is.False);
        s.Host.SetInputFocus(true);
        s.Driver.SetPresentationFocus(true);
        Assert.That(s.Driver.RefreshNow(), Is.Not.Null);
        Assert.That(s.Driver.OwnsInput, Is.True);
        Assert.That(s.Driver.PreviewInputClaimPending, Is.False);
        Assert.That(s.Host.MatchId, Is.EqualTo(id));
        Assert.That(s.Host.FrameTickCount, Is.EqualTo(ticks));
    }

    [Test]
    public void PendingRequestCanBeReleasedBeforeFocusReturns()
    {
        using var s = new Scope();
        s.Driver.SetPresentationFocus(false);
        Assert.That(s.Driver.RequestTabletopPreviewInput(), Is.True);
        s.Driver.ReleaseInput();
        Assert.That(s.Driver.PreviewInputClaimPending, Is.False);
        s.Driver.SetPresentationFocus(true);
        s.Driver.RefreshNow();
        Assert.That(s.Driver.OwnsInput, Is.False);
    }

    [Test]
    public void PendingRequestRetiresIfLegacyPresenterActivates()
    {
        using var s = new Scope();
        s.Driver.SetPresentationFocus(false);
        Assert.That(s.Driver.RequestTabletopPreviewInput(), Is.True);
        s.Host.gameObject.AddComponent<ReleaseMatchView>();
        s.Driver.SetPresentationFocus(true);
        s.Driver.RefreshNow();
        Assert.That(s.Driver.OwnsInput, Is.False);
        Assert.That(s.Driver.PreviewInputClaimPending, Is.False);
        Assert.That(s.Driver.RequestTabletopPreviewInput(), Is.False);
    }

    [Test]
    public void DisabledHostCannotQueueOrCompleteRequest()
    {
        using var s = new Scope();
        s.Driver.SetPresentationFocus(false);
        Assert.That(s.Driver.RequestTabletopPreviewInput(), Is.True);
        s.Host.enabled = false;
        s.Driver.SetPresentationFocus(true);
        s.Driver.RefreshNow();
        Assert.That(s.Driver.PreviewInputClaimPending, Is.False);
        Assert.That(s.Driver.RequestTabletopPreviewInput(), Is.False);
        Assert.That(s.Driver.OwnsInput, Is.False);
    }

    [Test]
    public void FocusedRequestClaimsImmediatelyButDoesNotLaunchMatch()
    {
        using var s = new Scope();
        Assert.That(s.Driver.RequestTabletopPreviewInput(), Is.True);
        Assert.That(s.Driver.OwnsInput, Is.True);
        Assert.That(s.Driver.PreviewInputClaimPending, Is.False);
        Assert.That(s.Host.HasSession, Is.False);
    }
}
#endif

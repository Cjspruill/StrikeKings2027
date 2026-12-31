using System;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using UnityEditor;
using UnityEngine;

public sealed class ReleaseMatchSceneHostTests
{
    private const string ContentPath = "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset";
    private const string PrefabPath = "Assets/_StrikeKings/Prefabs/ReleaseMatchSceneHost.prefab";
    private const string First = "fighter_abraxas";
    private const string Second = "fighter_bones";

    private sealed class HostScope : IDisposable
    {
        private readonly GameObject gameObject = new GameObject("Release host test");
        internal ReleaseMatchSceneHost Host { get; }
        internal HostScope() { Host = gameObject.AddComponent<ReleaseMatchSceneHost>(); }
        public void Dispose()
        {
            if (gameObject == null) return;
            Host.TryStopMatch();
            UnityEngine.Object.DestroyImmediate(gameObject);
        }
    }

    private static ReleaseMatchContent Content()
    {
        var asset = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(ContentPath);
        Assert.That(asset, Is.Not.Null);
        return asset;
    }

    [TestCase(MatchInputScheme.KeyboardMouse, 0)]
    [TestCase(MatchInputScheme.KeyboardMouse, 1)]
    [TestCase(MatchInputScheme.Gamepad, 0)]
    [TestCase(MatchInputScheme.Gamepad, 1)]
    public void SceneLaunch_ComposesRealPvESession(MatchInputScheme scheme, int seat)
    {
        using var scope = new HostScope();
        var host = scope.Host;
        Assert.That(host.TryStartMatch(Content(), new ReleaseSceneLaunchOptions(MatchMode.PlayerVsAI,
            scheme, AIDifficulty.Hard, 123, First, Second, seat, 17), captureAnalytics: true), Is.True, host.LastError);
        var owned = host.OwnedSession;
        Assert.That(host.Status, Is.EqualTo(MatchStatus.Active));
        Assert.That(host.MatchId, Is.EqualTo(owned.Session.Controller.MatchId));
        Assert.That(host.Phase, Is.EqualTo(MatchPhase.BeginDraw));
        Assert.That(host.TurnNumber, Is.EqualTo(1));
        Assert.That(host.RoundNumber, Is.EqualTo(1));
        Assert.That(owned.Session.Host.IsDevelopmentBatch, Is.False);
        Assert.That(owned.Session.Router.HumanPlayerId, Is.EqualTo(seat == 0
            ? owned.Session.Controller.PlayerOne.PlayerId : owned.Session.Controller.PlayerTwo.PlayerId));
        Assert.That(owned.Session.Router.IsDeviceConnected(scheme == MatchInputScheme.Gamepad
            ? LocalInputDevice.Gamepad(17) : LocalInputDevice.KeyboardMouse), Is.True);
        Assert.That(owned.Metadata.IsAutomatedPlaytest, Is.False);
    }

    [TestCase(MatchInputScheme.SharedKeyboardMouse, false)]
    [TestCase(MatchInputScheme.TwoGamepads, false)]
    [TestCase(MatchInputScheme.MixedKeyboardMouseAndGamepad, false)]
    [TestCase(MatchInputScheme.MixedKeyboardMouseAndGamepad, true)]
    public void SceneLaunch_ComposesRealLocalLogicalPairing(MatchInputScheme scheme, bool reverse)
    {
        using var scope = new HostScope();
        var options = new ReleaseSceneLaunchOptions(MatchMode.LocalPlayerVsPlayer, scheme,
            AIDifficulty.None, 123, First, Second, firstGamepadPairingId: 17,
            secondGamepadPairingId: 28, keyboardOnSecondSeat: reverse);
        var host = scope.Host;
        Assert.That(host.TryStartMatch(Content(), options), Is.True, host.LastError);
        var router = host.OwnedSession.Session.Router;
        Assert.That(router.HumanPlayerId, Is.Null);
        var expectedFirst = scheme == MatchInputScheme.TwoGamepads || reverse
            ? LocalInputDevice.Gamepad(17) : LocalInputDevice.KeyboardMouse;
        var expectedSecond = scheme == MatchInputScheme.SharedKeyboardMouse || reverse
            ? LocalInputDevice.KeyboardMouse : LocalInputDevice.Gamepad(28);
        Assert.That(router.PlayerOneDevice, Is.EqualTo(expectedFirst));
        Assert.That(router.PlayerTwoDevice, Is.EqualTo(expectedSecond));
        Assert.That(host.OwnedSession.IsCaptureAttached, Is.False);
    }

    [TestCase(MatchMode.None, MatchInputScheme.KeyboardMouse, AIDifficulty.Easy, 0)]
    [TestCase(MatchMode.PlayerVsAI, MatchInputScheme.SharedKeyboardMouse, AIDifficulty.Easy, 0)]
    [TestCase(MatchMode.PlayerVsAI, MatchInputScheme.KeyboardMouse, AIDifficulty.None, 0)]
    [TestCase(MatchMode.PlayerVsAI, MatchInputScheme.KeyboardMouse, AIDifficulty.Easy, 2)]
    [TestCase(MatchMode.LocalPlayerVsPlayer, MatchInputScheme.SharedKeyboardMouse, AIDifficulty.Medium, 0)]
    public void InvalidLaunch_LeavesNoOwnedSession(MatchMode mode, MatchInputScheme scheme,
        AIDifficulty difficulty, int seat)
    {
        using var scope = new HostScope();
        var host = scope.Host;
        Assert.That(host.TryStartMatch(Content(), new ReleaseSceneLaunchOptions(mode, scheme, difficulty,
            123, First, Second, humanSeat: seat)), Is.False);
        Assert.That(host.HasSession, Is.False);
        Assert.That(host.Status, Is.EqualTo(MatchStatus.NotStarted));
        Assert.That(host.LastError, Is.Not.Empty);
    }

    [Test]
    public void MissingContentOrOptions_RejectsAndValidLaunchCanFollow()
    {
        using var scope = new HostScope();
        var host = scope.Host;
        Assert.That(host.TryStartMatch(null, new ReleaseSceneLaunchOptions()), Is.False);
        Assert.That(host.TryStartMatch(Content(), null), Is.False);
        Assert.That(host.HasSession, Is.False);
        Assert.That(host.TryStartMatch(Content(), new ReleaseSceneLaunchOptions()), Is.True, host.LastError);
    }

    [Test]
    public void DuplicateStart_CannotReplaceOwnedSession()
    {
        using var scope = new HostScope();
        var host = scope.Host;
        Assert.That(host.TryStartMatch(Content(), new ReleaseSceneLaunchOptions()), Is.True, host.LastError);
        var id = host.MatchId;
        var owned = host.OwnedSession;
        Assert.That(host.TryStartMatch(Content(), new ReleaseSceneLaunchOptions()), Is.False);
        Assert.That(host.MatchId, Is.EqualTo(id));
        Assert.That(host.OwnedSession, Is.SameAs(owned));
        Assert.That(owned.Session.IsDisposed, Is.False);
    }

    [Test]
    public void FrameTick_UsesMonotonicClockAndDoesNotManufactureHumanCommands()
    {
        using var scope = new HostScope();
        var host = scope.Host;
        var options = new ReleaseSceneLaunchOptions(MatchMode.LocalPlayerVsPlayer,
            MatchInputScheme.SharedKeyboardMouse, AIDifficulty.None, 123, First, Second);
        Assert.That(host.TryStartMatch(Content(), options), Is.True, host.LastError);
        // Readiness may first require an automatic preparation step; no
        // participant command is supplied by the scene host.
        for (int i = 0; i < 16 && !host.IsAwaitingHuman; i++)
            Assert.That(host.AdvanceFrame(i), Is.True, host.LastError);
        Assert.That(host.IsAwaitingHuman, Is.True);
        Assert.That(host.TurnNumber, Is.EqualTo(1));
        var ticks = host.FrameTickCount;
        int events = host.OwnedSession.Session.Controller.GameplayEventCount;
        Assert.That(host.AdvanceFrame(ticks - 1d), Is.True);
        Assert.That(host.FrameTickCount, Is.EqualTo(ticks + 1));
        Assert.That(host.OwnedSession.Session.Controller.GameplayEventCount, Is.EqualTo(events));
        Assert.That(host.AdvanceFrame(ticks - 2d), Is.False);
        Assert.That(host.AdvanceFrame(double.NaN), Is.False);
        Assert.That(host.FrameTickCount, Is.EqualTo(ticks + 1));
        Assert.That(host.HasSession, Is.True);
    }

    [Test]
    public void DisabledHost_ExplicitStopClosesOwnedSessionAndRetainsAuthoritativeAbort()
    {
        using var scope = new HostScope();
        var host = scope.Host;
        Assert.That(host.TryStartMatch(Content(), new ReleaseSceneLaunchOptions(), true), Is.True, host.LastError);
        var owned = host.OwnedSession;
        // In Edit Mode the ordinary MonoBehaviour callback may not run.
        // Explicit stop works even when disabled, and is idempotent if
        // Unity already delivered OnDisable. The Play Mode test verifies
        // actual lifecycle delivery without calling the stop method.
        host.enabled = false;
        Assert.That(host.TryStopMatch(), Is.True, host.LastError);
        Assert.That(owned.Session.IsDisposed, Is.True);
        Assert.That(host.HasSession, Is.False);
        Assert.That(host.LastTerminalStatus, Is.EqualTo(MatchStatus.Aborted));
        Assert.That(host.LastCapture, Is.Not.Null);
        Assert.That(host.LastCapture.EventTally.GetCount(GameplayEventType.MatchAborted), Is.EqualTo(1));
        Assert.That(host.LastCapture.IsPartial, Is.False);
        Assert.That(host.TryStartMatch(Content(), new ReleaseSceneLaunchOptions()), Is.False);
        Assert.That(host.TryStopMatch(), Is.True);
    }

    [Test]
    public void StopThenRestart_CreatesIndependentMatchAndResetsClock()
    {
        using var scope = new HostScope();
        var host = scope.Host;
        Assert.That(host.TryStartMatch(Content(), new ReleaseSceneLaunchOptions()), Is.True, host.LastError);
        var old = host.OwnedSession;
        var id = host.MatchId;
        Assert.That(host.AdvanceFrame(100d), Is.True);
        Assert.That(host.TryStopMatch(), Is.True, host.LastError);
        Assert.That(host.TryStopMatch(), Is.True);
        Assert.That(old.Session.IsDisposed, Is.True);
        Assert.That(host.Status, Is.EqualTo(MatchStatus.NotStarted));
        Assert.That(host.TryStartMatch(Content(), new ReleaseSceneLaunchOptions()), Is.True, host.LastError);
        Assert.That(host.MatchId, Is.Not.EqualTo(id));
        Assert.That(host.FrameTickCount, Is.Zero);
        Assert.That(host.AdvanceFrame(0d), Is.True);
    }

    [Test]
    public void Prefab_ReferencesActualReleaseContentAndOptInAnalytics()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        Assert.That(prefab, Is.Not.Null);
        var host = prefab.GetComponent<ReleaseMatchSceneHost>();
        Assert.That(host, Is.Not.Null);
        var serialized = new SerializedObject(host);
        Assert.That(serialized.FindProperty("releaseContent").objectReferenceValue, Is.SameAs(Content()));
        Assert.That(serialized.FindProperty("startOnStart").boolValue, Is.True);
        Assert.That(serialized.FindProperty("collectAnalytics").boolValue, Is.False);
        Assert.That(serialized.FindProperty("launch").FindPropertyRelative("mode").intValue, Is.EqualTo((int)MatchMode.PlayerVsAI));
    }
}

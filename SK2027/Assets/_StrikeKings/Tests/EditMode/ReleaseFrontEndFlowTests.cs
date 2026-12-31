using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using UnityEditor;
using UnityEngine;

public sealed class ReleaseFrontEndFlowTests
{
    private sealed class Scope : IDisposable
    {
        private readonly GameObject go = new GameObject("Release front-end test");
        internal ReleaseMatchContent Content { get; }
        internal ReleaseMatchSceneHost Host { get; }
        internal ReleaseFrontEndFlow Flow { get; }

        internal Scope()
        {
            try
            {
                Content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(
                    "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset");
                Assert.That(Content, Is.Not.Null);
                Host = go.AddComponent<ReleaseMatchSceneHost>();
                Flow = new ReleaseFrontEndFlow(Content, Host);
            }
            catch { Dispose(); throw; }
        }

        internal ReleaseFrontEndState Open()
        {
            Assert.That(Flow.TryOpenSetup(Flow.Current), Is.True, Flow.LastError);
            return Flow.Current;
        }

        internal ReleaseFrontEndState Launch()
        {
            Assert.That(Flow.TryLaunch(Open()), Is.True, Flow.LastError);
            return Flow.Current;
        }

        public void Dispose()
        {
            if (go == null) return;
            Host?.TryStopMatch();
            UnityEngine.Object.DestroyImmediate(go);
        }
    }

    [Test]
    public void Home_DoesNotCreateMatchAndRosterIsCopiedFromApprovedAssets()
    {
        using var s = new Scope();
        Assert.That(s.Flow.Current.Screen, Is.EqualTo(ReleaseFrontEndScreen.Home));
        Assert.That(s.Host.HasSession, Is.False);
        Assert.That(s.Flow.Current.MatchId, Is.Null);
        Assert.That(s.Flow.Fighters.Count, Is.EqualTo(8));
        Assert.That(s.Flow.Fighters.Select(f => f.FighterId), Is.EqualTo(s.Content.Fighters.Select(f => f.FighterId)));
        for (int i = 0; i < s.Flow.Fighters.Count; i++)
        {
            var entry = s.Flow.Fighters[i];
            var fighter = s.Content.Fighters[i];
            Assert.That(entry.DisplayName, Is.EqualTo(fighter.DisplayName));
            Assert.That(entry.StartingDurability, Is.EqualTo(fighter.StartingDurability));
            Assert.That(entry.AbilityDescription, Is.EqualTo(fighter.AbilityDescription));
        }
        Assert.That(s.Flow.Current.Setup.CaptureAnalytics, Is.False);
        Assert.That(s.Flow.Current.Setup.Mode, Is.EqualTo(MatchMode.PlayerVsAI));
    }

    [TestCase(MatchInputScheme.KeyboardMouse, AIDifficulty.Easy, 0)]
    [TestCase(MatchInputScheme.KeyboardMouse, AIDifficulty.Medium, 1)]
    [TestCase(MatchInputScheme.KeyboardMouse, AIDifficulty.Hard, 0)]
    [TestCase(MatchInputScheme.Gamepad, AIDifficulty.Easy, 1)]
    [TestCase(MatchInputScheme.Gamepad, AIDifficulty.Medium, 0)]
    [TestCase(MatchInputScheme.Gamepad, AIDifficulty.Hard, 1)]
    public void PvESetup_LaunchesActualConfiguredSession(MatchInputScheme scheme, AIDifficulty difficulty, int human)
    {
        using var s = new Scope();
        var setup = s.Open();
        var choices = setup.Setup.With(inputScheme: scheme, difficulty: difficulty, humanSeat: human,
            seed: -42, playerOneFighterId: "fighter_titan", playerTwoFighterId: "fighter_cyrus",
            captureAnalytics: true);
        Assert.That(s.Flow.TryConfigure(setup, choices), Is.True, s.Flow.LastError);
        Assert.That(s.Host.HasSession, Is.False);
        Assert.That(s.Flow.TryLaunch(s.Flow.Current), Is.True, s.Flow.LastError);
        var match = s.Flow.Current;
        Assert.That(match.Screen, Is.EqualTo(ReleaseFrontEndScreen.Match));
        Assert.That(match.Setup, Is.SameAs(choices));
        Assert.That(match.MatchId, Is.EqualTo(s.Host.MatchId));
        var owned = s.Host.OwnedSession;
        var settings = owned.Session.Controller.Settings;
        Assert.That(settings.Mode, Is.EqualTo(MatchMode.PlayerVsAI));
        Assert.That(settings.InputScheme, Is.EqualTo(scheme));
        Assert.That(settings.Difficulty, Is.EqualTo(difficulty));
        Assert.That(settings.Seed, Is.EqualTo(-42));
        Assert.That(settings.PlayerOneFighter.FighterId, Is.EqualTo("fighter_titan"));
        Assert.That(settings.PlayerTwoFighter.FighterId, Is.EqualTo("fighter_cyrus"));
        Assert.That(settings.ReactionClaimDurationSeconds, Is.EqualTo(MatchSettings.DefaultReactionClaimDurationSeconds));
        Assert.That(owned.Session.Router.HumanPlayerId, Is.EqualTo(human == 0
            ? s.Host.PlayerOnePublic.PlayerId : s.Host.PlayerTwoPublic.PlayerId));
        Assert.That(owned.Session.Router.IsDeviceConnected(scheme == MatchInputScheme.Gamepad
            ? LocalInputDevice.Gamepad(0) : LocalInputDevice.KeyboardMouse), Is.True);
        Assert.That(owned.Settings.CollectionEnabled, Is.True);
    }

    [TestCase(MatchInputScheme.SharedKeyboardMouse, false)]
    [TestCase(MatchInputScheme.TwoGamepads, false)]
    [TestCase(MatchInputScheme.MixedKeyboardMouseAndGamepad, false)]
    [TestCase(MatchInputScheme.MixedKeyboardMouseAndGamepad, true)]
    public void LocalSetup_UsesApprovedSeatAssignmentsAndAllowsMirrorMatches(MatchInputScheme scheme, bool reverse)
    {
        using var s = new Scope();
        var setup = s.Open();
        var choices = setup.Setup.WithMode(MatchMode.LocalPlayerVsPlayer).With(
            inputScheme: scheme, keyboardOnSecondSeat: reverse,
            playerOneFighterId: "fighter_greg", playerTwoFighterId: "fighter_greg");
        Assert.That(s.Flow.TryConfigure(setup, choices), Is.True);
        Assert.That(s.Flow.TryLaunch(s.Flow.Current), Is.True, s.Flow.LastError);
        var owned = s.Host.OwnedSession;
        var router = owned.Session.Router;
        Assert.That(router.HumanPlayerId, Is.Null);
        Assert.That(router.PlayerOneDevice, Is.EqualTo(scheme == MatchInputScheme.TwoGamepads || reverse
            ? LocalInputDevice.Gamepad(0) : LocalInputDevice.KeyboardMouse));
        Assert.That(router.PlayerTwoDevice, Is.EqualTo(scheme == MatchInputScheme.SharedKeyboardMouse || reverse
            ? LocalInputDevice.KeyboardMouse : LocalInputDevice.Gamepad(1)));
        Assert.That(owned.Session.Controller.Settings.Difficulty, Is.EqualTo(AIDifficulty.None));
        Assert.That(owned.Session.Controller.Settings.PlayerOneFighter.FighterId, Is.EqualTo("fighter_greg"));
        Assert.That(owned.Session.Controller.Settings.PlayerTwoFighter.FighterId, Is.EqualTo("fighter_greg"));
        Assert.That(owned.Settings.CollectionEnabled, Is.False);
    }

    [TestCase(MatchMode.None, MatchInputScheme.KeyboardMouse, AIDifficulty.Easy, 0, false, "fighter_bones")]
    [TestCase(MatchMode.PlayerVsAI, MatchInputScheme.SharedKeyboardMouse, AIDifficulty.Easy, 0, false, "fighter_bones")]
    [TestCase(MatchMode.PlayerVsAI, MatchInputScheme.KeyboardMouse, AIDifficulty.None, 0, false, "fighter_bones")]
    [TestCase(MatchMode.PlayerVsAI, MatchInputScheme.Gamepad, AIDifficulty.Easy, 2, false, "fighter_bones")]
    [TestCase(MatchMode.LocalPlayerVsPlayer, MatchInputScheme.TwoGamepads, AIDifficulty.None, 1, false, "fighter_bones")]
    [TestCase(MatchMode.LocalPlayerVsPlayer, MatchInputScheme.TwoGamepads, AIDifficulty.None, 0, true, "fighter_bones")]
    [TestCase(MatchMode.LocalPlayerVsPlayer, MatchInputScheme.SharedKeyboardMouse, AIDifficulty.Hard, 0, false, "fighter_bones")]
    [TestCase(MatchMode.PlayerVsAI, MatchInputScheme.KeyboardMouse, AIDifficulty.Easy, 0, false, "missing_fighter")]
    public void InvalidSetup_DoesNotReplaceCurrentChoicesOrCreateMatch(MatchMode mode,
        MatchInputScheme scheme, AIDifficulty difficulty, int human, bool reverse, string second)
    {
        using var s = new Scope();
        var setup = s.Open();
        var candidate = new ReleaseMatchSetup(mode, scheme, difficulty, 123, "fighter_abraxas", second, human, reverse);
        Assert.That(s.Flow.TryConfigure(setup, candidate), Is.False);
        Assert.That(s.Flow.LastError, Is.Not.Empty);
        Assert.That(s.Flow.Current, Is.SameAs(setup));
        Assert.That(s.Host.HasSession, Is.False);
    }

    [Test]
    public void ModeChange_NormalizesModeSpecificFieldsWithoutLosingFightersOrSeed()
    {
        using var s = new Scope();
        var original = s.Open().Setup.With(inputScheme: MatchInputScheme.Gamepad, difficulty: AIDifficulty.Hard,
            humanSeat: 1, seed: 77, captureAnalytics: true, playerOneFighterId: "fighter_titan");
        var local = original.WithMode(MatchMode.LocalPlayerVsPlayer);
        Assert.That(local.InputScheme, Is.EqualTo(MatchInputScheme.SharedKeyboardMouse));
        Assert.That(local.Difficulty, Is.EqualTo(AIDifficulty.None));
        Assert.That(local.HumanSeat, Is.Zero);
        var mixed = local.With(inputScheme: MatchInputScheme.MixedKeyboardMouseAndGamepad, keyboardOnSecondSeat: true);
        var pve = mixed.WithMode(MatchMode.PlayerVsAI);
        Assert.That(pve.InputScheme, Is.EqualTo(MatchInputScheme.KeyboardMouse));
        Assert.That(pve.Difficulty, Is.EqualTo(AIDifficulty.Medium));
        Assert.That(pve.KeyboardOnSecondSeat, Is.False);
        Assert.That(pve.Seed, Is.EqualTo(77));
        Assert.That(pve.PlayerOneFighterId, Is.EqualTo("fighter_titan"));
        Assert.That(pve.CaptureAnalytics, Is.True);
        Assert.That(original.HumanSeat, Is.EqualTo(1));
    }

    [Test]
    public void StaleSetupToken_CannotConfigureLaunchOrBack()
    {
        using var s = new Scope();
        var home = s.Flow.Current;
        var original = s.Open();
        Assert.That(s.Flow.TryConfigure(original, original.Setup.With(seed: 91)), Is.True);
        var updated = s.Flow.Current;
        Assert.That(s.Flow.TryConfigure(original, original.Setup), Is.False);
        Assert.That(s.Flow.TryLaunch(original), Is.False);
        Assert.That(s.Flow.TryBackHome(home), Is.False);
        Assert.That(s.Flow.Current, Is.SameAs(updated));
        Assert.That(s.Host.HasSession, Is.False);
        Assert.That(s.Flow.TryBackHome(updated), Is.True);
        var reopened = s.Open();
        Assert.That(reopened.Setup.Seed, Is.EqualTo(91));
        Assert.That(s.Flow.TryLaunch(reopened), Is.True);
        Assert.That(s.Flow.TryLaunch(reopened), Is.False);
    }

    [Test]
    public void MatchLeave_StopsOnlyOwnedSessionAndKeepsChoices()
    {
        using var s = new Scope();
        var match = s.Launch();
        var owned = s.Host.OwnedSession;
        Assert.That(s.Flow.TryLeaveMatch(match), Is.True, s.Flow.LastError);
        Assert.That(owned.Session.IsDisposed, Is.True);
        Assert.That(s.Host.HasSession, Is.False);
        Assert.That(s.Host.LastTerminalStatus, Is.EqualTo(MatchStatus.Aborted));
        Assert.That(s.Flow.Current.Screen, Is.EqualTo(ReleaseFrontEndScreen.Setup));
        Assert.That(s.Flow.Current.Setup, Is.SameAs(match.Setup));
        Assert.That(s.Flow.TryLeaveMatch(match), Is.False);
    }

    [Test]
    public void AuthoritativeTerminalResult_TransitionsOnceAndRematchRetainsConfiguration()
    {
        using var s = new Scope();
        var match = s.Launch();
        Assert.That(s.Host.TryStopMatch(), Is.True);
        var result = s.Flow.Current;
        Assert.That(result.Screen, Is.EqualTo(ReleaseFrontEndScreen.Results));
        Assert.That(result.Result, Is.SameAs(s.Host.LastResult));
        Assert.That(s.Flow.Current, Is.SameAs(result));
        Assert.That(s.Flow.TryLeaveMatch(match), Is.False);
        Assert.That(s.Flow.TryRematch(result), Is.True, s.Flow.LastError);
        var replay = s.Flow.Current;
        Assert.That(replay.Screen, Is.EqualTo(ReleaseFrontEndScreen.Match));
        Assert.That(replay.MatchId, Is.Not.EqualTo(match.MatchId));
        Assert.That(replay.Setup, Is.SameAs(match.Setup));
        Assert.That(s.Flow.TryRematch(result), Is.False);
        Assert.That(s.Flow.TryLeaveMatch(replay), Is.True);
    }

    [Test]
    public void ExternalSession_CannotBeReplacedOrDisposedByStaleFrontEnd()
    {
        using var s = new Scope();
        var match = s.Launch();
        Assert.That(s.Host.TryStopMatch(), Is.True);
        Assert.That(s.Host.TryStartMatch(s.Content, new ReleaseSceneLaunchOptions()), Is.True);
        var replacement = s.Host.MatchId;
        Assert.That(s.Flow.TryLeaveMatch(match), Is.False);
        Assert.That(s.Host.MatchId, Is.EqualTo(replacement));
        Assert.That(s.Host.HasSession, Is.True);
    }

    [Test]
    public void DisabledHost_FailedLaunchRetainsSetupAndCanBeRetried()
    {
        using var s = new Scope();
        var setup = s.Open();
        s.Host.enabled = false;
        Assert.That(s.Flow.TryLaunch(setup), Is.False);
        Assert.That(s.Flow.Current, Is.SameAs(setup));
        Assert.That(s.Host.HasSession, Is.False);
        s.Host.enabled = true;
        Assert.That(s.Flow.TryLaunch(setup), Is.True, s.Flow.LastError);
    }
}

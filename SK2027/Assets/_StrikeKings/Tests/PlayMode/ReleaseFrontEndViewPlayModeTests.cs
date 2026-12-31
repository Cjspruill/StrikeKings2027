#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using StrikeKings.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class ReleaseFrontEndViewPlayModeTests
{
    private static GameObject Spawn()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_StrikeKings/Prefabs/ReleaseFrontEnd.prefab");
        Assert.That(prefab, Is.Not.Null);
        return Object.Instantiate(prefab);
    }

    [UnityTest]
    public IEnumerator HomeSetupMatch_ConfirmLeaveReturnsToSetupAndRetainsChoices()
    {
        var instance = Spawn();
        try
        {
            var host = instance.GetComponent<ReleaseMatchSceneHost>();
            var menu = instance.GetComponent<ReleaseFrontEndView>();
            var match = instance.GetComponent<ReleaseMatchView>();
            yield return null;
            Assert.That(menu.CurrentState, Is.Not.Null, menu.LastError);
            Assert.That(menu.CurrentState.Screen, Is.EqualTo(ReleaseFrontEndScreen.Home));
            Assert.That(menu.IsMenuVisible, Is.True);
            Assert.That(host.HasSession, Is.False);
            Assert.That(match.enabled, Is.False);
            Assert.That(menu.TryOpenSetup(menu.CurrentState), Is.True);
            var setup = menu.CurrentState;
            var choices = setup.Setup.WithMode(MatchMode.LocalPlayerVsPlayer).With(
                inputScheme: MatchInputScheme.SharedKeyboardMouse, playerOneFighterId: "fighter_greg", seed: 75);
            Assert.That(menu.TryConfigure(setup, choices), Is.True);
            Assert.That(menu.TryLaunch(setup), Is.False, "Stale setup must not launch.");
            Assert.That(menu.TryLaunch(menu.CurrentState), Is.True, menu.LastError);
            Assert.That(menu.IsMenuVisible, Is.False);
            Assert.That(match.enabled, Is.True);
            for (int i = 0; i < 120 && !host.IsAwaitingHuman; i++) yield return null;
            Assert.That(host.HasSession, Is.True);
            Assert.That(host.IsAwaitingHuman, Is.True);
            var active = menu.CurrentState;
            Assert.That(active.Screen, Is.EqualTo(ReleaseFrontEndScreen.Match));
            Assert.That(match.TryConfirmLeave(active), Is.False);
            Assert.That(match.TryRequestLeave(active), Is.True);
            Assert.That(match.IsLeaveConfirmationPending, Is.True);
            Assert.That(host.HasSession, Is.True);
            Assert.That(match.TryCancelLeave(active), Is.True);
            Assert.That(match.IsLeaveConfirmationPending, Is.False);
            Assert.That(match.TryConfirmLeave(active), Is.False);
            Assert.That(match.TryRequestLeave(active), Is.True);
            Assert.That(match.TryConfirmLeave(active), Is.True);
            yield return null;
            yield return null;
            Assert.That(host.HasSession, Is.False);
            Assert.That(menu.IsMenuVisible, Is.True);
            Assert.That(match.enabled, Is.False);
            Assert.That(menu.CurrentState.Screen, Is.EqualTo(ReleaseFrontEndScreen.Setup));
            Assert.That(menu.CurrentState.Setup, Is.SameAs(choices));
            Assert.That(instance.GetComponentsInChildren<Canvas>().Length, Is.EqualTo(1));
            Assert.That(menu.TryBackHome(menu.CurrentState), Is.True);
            Assert.That(menu.CurrentState.Screen, Is.EqualTo(ReleaseFrontEndScreen.Home));
        }
        finally { Object.Destroy(instance); }
        yield return null;
    }

    [UnityTest]
    public IEnumerator TerminalRematch_UsesFrontEndTokenAndResultLeaveNeedsNoConfirmation()
    {
        var instance = Spawn();
        try
        {
            var host = instance.GetComponent<ReleaseMatchSceneHost>();
            var menu = instance.GetComponent<ReleaseFrontEndView>();
            var match = instance.GetComponent<ReleaseMatchView>();
            yield return null;
            Assert.That(menu.TryOpenSetup(menu.CurrentState), Is.True);
            Assert.That(menu.TryLaunch(menu.CurrentState), Is.True, menu.LastError);
            yield return null;
            var old = host.MatchId;
            Assert.That(host.TryStopMatch(), Is.True, host.LastError);
            yield return null;
            yield return null;
            var resultState = menu.CurrentState;
            Assert.That(resultState.Screen, Is.EqualTo(ReleaseFrontEndScreen.Results));
            Assert.That(match.HasRenderedResult, Is.True);
            Assert.That(match.TryReplayDisplayedResult(resultState.Result), Is.True);
            Assert.That(menu.CurrentState.Screen, Is.EqualTo(ReleaseFrontEndScreen.Match));
            Assert.That(host.MatchId, Is.Not.EqualTo(old));
            Assert.That(match.TryReplayDisplayedResult(resultState.Result), Is.False);
            yield return null;
            Assert.That(host.TryStopMatch(), Is.True);
            yield return null;
            yield return null;
            Assert.That(menu.CurrentState.Screen, Is.EqualTo(ReleaseFrontEndScreen.Results));
            Assert.That(match.TryRequestLeave(menu.CurrentState), Is.True);
            yield return null;
            yield return null;
            Assert.That(menu.CurrentState.Screen, Is.EqualTo(ReleaseFrontEndScreen.Setup));
            Assert.That(menu.IsMenuVisible, Is.True);
            Assert.That(host.HasSession, Is.False);
        }
        finally { Object.Destroy(instance); }
        yield return null;
    }
}
#endif

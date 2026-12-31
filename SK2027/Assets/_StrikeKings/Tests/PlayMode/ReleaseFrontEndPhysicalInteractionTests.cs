#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using StrikeKings.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

public sealed class ReleaseFrontEndPhysicalInteractionTests
{
    private static GameObject Spawn()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_StrikeKings/Prefabs/ReleaseFrontEnd.prefab");
        Assert.That(prefab, Is.Not.Null);
        return Object.Instantiate(prefab);
    }

    private static ReleasePointerControl Control(GameObject instance, string canvas, string path)
    {
        var target = instance.transform.Find(canvas + "/" + path);
        Assert.That(target, Is.Not.Null, path);
        Assert.That(target.gameObject.activeInHierarchy, Is.True, path);
        var control = target.GetComponent<ReleasePointerControl>();
        Assert.That(control, Is.Not.Null, path);
        return control;
    }

    private static ExtendedPointerEventData Pointer(Mouse mouse, int? pointerId = null)
    {
        Assert.That(EventSystem.current, Is.Not.Null);
        return new ExtendedPointerEventData(EventSystem.current)
        {
            device = mouse,
            pointerId = pointerId ?? mouse.deviceId,
            button = PointerEventData.InputButton.Left
        };
    }

    private static void Click(ReleasePointerControl control, Mouse mouse)
    {
        var data = Pointer(mouse);
        control.OnPointerDown(data);
        control.OnPointerClick(data);
    }

    [UnityTest]
    public IEnumerator ActualMenuPointerControls_SetChoicesLaunchAndRejectStaleClick()
    {
        var fixture = new InputTestFixture();
        fixture.Setup();
        GameObject instance = null;
        try
        {
            var mouse = InputSystem.AddDevice<Mouse>();
            InputSystem.AddDevice<Keyboard>();
            instance = Spawn();
            yield return null;
            yield return null;
            var menu = instance.GetComponent<ReleaseFrontEndView>();
            var host = instance.GetComponent<ReleaseMatchSceneHost>();
            var play = Control(instance, "Release Front End Canvas", "Play");
            var data = Pointer(mouse);
            play.OnPointerClick(data); // no preceding mouse down
            Assert.That(menu.CurrentState.Screen, Is.EqualTo(ReleaseFrontEndScreen.Home));
            play.OnPointerDown(data);
            play.OnPointerClick(Pointer(mouse, mouse.deviceId + 1)); // wrong pointer ID
            Assert.That(menu.CurrentState.Screen, Is.EqualTo(ReleaseFrontEndScreen.Home));
            Click(play, mouse);
            Assert.That(menu.CurrentState.Screen, Is.EqualTo(ReleaseFrontEndScreen.Setup));
            var mode = Control(instance, "Release Front End Canvas", "Next 0");
            Click(mode, mouse);
            Assert.That(menu.CurrentState.Setup.Mode, Is.EqualTo(MatchMode.LocalPlayerVsPlayer));
            // Local shared input has eight rows: mode, input, fighters, seed,
            // analytics, start, back. A captured old fighter click cannot
            // change the newly configured state.
            var fighter = Control(instance, "Release Front End Canvas", "Next 2");
            var old = menu.CurrentState;
            fighter.OnPointerDown(data);
            Assert.That(menu.TryConfigure(old, old.Setup.With(seed: 90)), Is.True);
            var fresh = menu.CurrentState;
            fighter.OnPointerClick(data);
            Assert.That(menu.CurrentState, Is.SameAs(fresh));
            Click(fighter, mouse);
            Assert.That(menu.CurrentState.Setup.PlayerOneFighterId, Is.Not.EqualTo(fresh.Setup.PlayerOneFighterId));
            Click(Control(instance, "Release Front End Canvas", "Choice 6"), mouse);
            Assert.That(host.HasSession, Is.True, menu.LastError);
            Assert.That(menu.CurrentState.Screen, Is.EqualTo(ReleaseFrontEndScreen.Match));
            Assert.That(menu.IsMenuVisible, Is.False);
            Assert.That(host.CurrentDecision, Is.Null, "Launch must not submit a gameplay action.");
            Assert.That(host.TurnNumber, Is.EqualTo(1));
        }
        finally
        {
            if (instance != null) { instance.SetActive(false); Object.Destroy(instance); }
            fixture.TearDown();
        }
        yield return null;
    }

    [UnityTest]
    public IEnumerator KeyboardAndControllerEdges_ChangeActualMenuWithoutDoublePolling()
    {
        var fixture = new InputTestFixture();
        fixture.Setup();
        GameObject instance = null;
        try
        {
            InputSystem.settings.updateMode = InputSettings.UpdateMode.ProcessEventsManually;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var pad = InputSystem.AddDevice<Gamepad>();
            instance = Spawn();
            yield return null;
            yield return null;
            var menu = instance.GetComponent<ReleaseFrontEndView>();
            var host = instance.GetComponent<ReleaseMatchSceneHost>();

            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Enter));
            InputSystem.Update();
            menu.PollMenuControls();
            Assert.That(menu.CurrentState.Screen, Is.EqualTo(ReleaseFrontEndScreen.Setup));
            var opened = menu.CurrentState;
            menu.PollMenuControls();
            Assert.That(menu.CurrentState, Is.SameAs(opened));
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            InputSystem.Update();
            yield return null;

            InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.DpadRight));
            InputSystem.Update();
            menu.PollMenuControls();
            Assert.That(menu.CurrentState.Setup.Mode, Is.EqualTo(MatchMode.LocalPlayerVsPlayer));
            InputSystem.QueueStateEvent(pad, new GamepadState());
            InputSystem.Update();
            yield return null;

            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.DownArrow));
            InputSystem.Update();
            menu.PollMenuControls();
            menu.PollMenuControls();
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            InputSystem.Update();
            yield return null;

            InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.DpadRight));
            InputSystem.Update();
            menu.PollMenuControls();
            Assert.That(menu.CurrentState.Setup.InputScheme, Is.EqualTo(MatchInputScheme.TwoGamepads));
            InputSystem.QueueStateEvent(pad, new GamepadState());
            InputSystem.Update();
            yield return null;

            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Escape));
            InputSystem.Update();
            menu.PollMenuControls();
            Assert.That(menu.CurrentState.Screen, Is.EqualTo(ReleaseFrontEndScreen.Home));
            Assert.That(host.HasSession, Is.False);
        }
        finally
        {
            if (instance != null) { instance.SetActive(false); Object.Destroy(instance); }
            fixture.TearDown();
        }
        yield return null;
    }

    [UnityTest]
    public IEnumerator PhysicalLeave_RequiresSameDeviceAndRejectsOldConfirmationCapture()
    {
        var fixture = new InputTestFixture();
        fixture.Setup();
        GameObject instance = null;
        try
        {
            var one = InputSystem.AddDevice<Mouse>();
            var two = InputSystem.AddDevice<Mouse>();
            InputSystem.AddDevice<Keyboard>();
            instance = Spawn();
            yield return null;
            yield return null;
            var menu = instance.GetComponent<ReleaseFrontEndView>();
            var host = instance.GetComponent<ReleaseMatchSceneHost>();
            var match = instance.GetComponent<ReleaseMatchView>();
            Assert.That(menu.TryOpenSetup(menu.CurrentState), Is.True);
            Assert.That(menu.TryLaunch(menu.CurrentState), Is.True);
            yield return null;
            yield return null;
            var leave = Control(instance, "Release Match Canvas", "Leave match");
            Click(leave, one);
            Assert.That(match.IsLeaveConfirmationPending, Is.True);
            Assert.That(host.HasSession, Is.True);
            yield return null;
            yield return null;
            Click(leave, two);
            Assert.That(match.IsLeaveConfirmationPending, Is.True);
            Assert.That(host.HasSession, Is.True, "Another mouse must not confirm the request.");

            // Capture a confirm press, cancel and re-arm via the trusted
            // presenter boundary. The old physical capture must not confirm it.
            var state = menu.CurrentState;
            var old = Pointer(one);
            leave.OnPointerDown(old);
            Assert.That(match.TryCancelLeave(state), Is.True);
            Assert.That(match.TryRequestLeave(state), Is.True);
            leave.OnPointerClick(old);
            Assert.That(host.HasSession, Is.True);
            Assert.That(match.IsLeaveConfirmationPending, Is.True);
            Assert.That(match.TryCancelLeave(state), Is.True);
            yield return null;
            yield return null;
            Click(leave, one);
            Assert.That(match.IsLeaveConfirmationPending, Is.True);
            yield return null;
            yield return null;
            Click(leave, one);
            Assert.That(host.HasSession, Is.False);
            yield return null;
            yield return null;
            Assert.That(menu.IsMenuVisible, Is.True);
            Assert.That(menu.CurrentState.Screen, Is.EqualTo(ReleaseFrontEndScreen.Setup));
            Assert.That(match.enabled, Is.False);
        }
        finally
        {
            if (instance != null) { instance.SetActive(false); Object.Destroy(instance); }
            fixture.TearDown();
        }
        yield return null;
    }
}
#endif

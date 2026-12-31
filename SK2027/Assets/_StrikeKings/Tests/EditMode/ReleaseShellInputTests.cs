using System;
using NUnit.Framework;
using StrikeKings.Presentation;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

public sealed class ReleaseShellInputTests
{
    private sealed class Scope : IDisposable
    {
        private readonly InputTestFixture fixture = new InputTestFixture();
        internal Keyboard Keyboard { get; }
        internal Gamepad Pad { get; }
        internal Scope()
        {
            fixture.Setup();
            try
            {
                Keyboard = InputSystem.AddDevice<Keyboard>();
                Pad = InputSystem.AddDevice<Gamepad>();
            }
            catch { fixture.TearDown(); throw; }
        }

        internal void Key(Key key)
        {
            InputSystem.QueueStateEvent(Keyboard, new KeyboardState(key));
            InputSystem.Update();
        }

        internal void Button(GamepadButton button)
        {
            InputSystem.QueueStateEvent(Pad, new GamepadState().WithButton(button));
            InputSystem.Update();
        }

        public void Dispose() => fixture.TearDown();
    }

    [TestCase(Key.UpArrow, ReleaseShellCommand.Previous)]
    [TestCase(Key.DownArrow, ReleaseShellCommand.Next)]
    [TestCase(Key.LeftArrow, ReleaseShellCommand.Left)]
    [TestCase(Key.RightArrow, ReleaseShellCommand.Right)]
    [TestCase(Key.Enter, ReleaseShellCommand.Activate)]
    [TestCase(Key.Escape, ReleaseShellCommand.Back)]
    public void MenuKeyboard_ReturnsPhysicalEdge(Key key, ReleaseShellCommand command)
    {
        using var s = new Scope();
        s.Key(key);
        var result = ReleaseShellInput.ReadMenu();
        Assert.That(result.Command, Is.EqualTo(command));
        Assert.That(result.Device, Is.SameAs(s.Keyboard));
        InputSystem.Update();
        Assert.That(ReleaseShellInput.ReadMenu().Command, Is.EqualTo(ReleaseShellCommand.None));
    }

    [TestCase(GamepadButton.DpadUp, ReleaseShellCommand.Previous)]
    [TestCase(GamepadButton.DpadDown, ReleaseShellCommand.Next)]
    [TestCase(GamepadButton.DpadLeft, ReleaseShellCommand.Left)]
    [TestCase(GamepadButton.DpadRight, ReleaseShellCommand.Right)]
    [TestCase(GamepadButton.South, ReleaseShellCommand.Activate)]
    [TestCase(GamepadButton.East, ReleaseShellCommand.Back)]
    public void MenuGamepad_ReturnsPhysicalEdge(GamepadButton button, ReleaseShellCommand command)
    {
        using var s = new Scope();
        s.Button(button);
        var result = ReleaseShellInput.ReadMenu();
        Assert.That(result.Command, Is.EqualTo(command));
        Assert.That(result.Device, Is.SameAs(s.Pad));
    }

    [Test]
    public void Menu_RejectsKeyboardAndControllerEdgesInSameUpdate()
    {
        using var s = new Scope();
        InputSystem.QueueStateEvent(s.Keyboard, new KeyboardState(Key.Enter));
        InputSystem.QueueStateEvent(s.Pad, new GamepadState().WithButton(GamepadButton.South));
        InputSystem.Update();
        var edge = ReleaseShellInput.ReadMenu();
        Assert.That(edge.Command, Is.EqualTo(ReleaseShellCommand.None));
        Assert.That(edge.Device, Is.Null);
    }

    [Test]
    public void Menu_RejectsTwoKeyboardsInSameUpdate()
    {
        using var s = new Scope();
        var second = InputSystem.AddDevice<Keyboard>();
        InputSystem.QueueStateEvent(s.Keyboard, new KeyboardState(Key.Enter));
        InputSystem.QueueStateEvent(second, new KeyboardState(Key.Enter));
        InputSystem.Update();
        Assert.That(ReleaseShellInput.ReadMenu().Command, Is.EqualTo(ReleaseShellCommand.None));
    }

    [Test]
    public void ActiveGameplay_EnterAndStartAreNotShellCommands()
    {
        using var s = new Scope();
        s.Key(Key.Enter);
        Assert.That(ReleaseShellInput.ReadMatch(false, false).Command, Is.EqualTo(ReleaseShellCommand.None));
        Assert.That(ReleaseShellInput.ReadMatch(true, false).Command, Is.EqualTo(ReleaseShellCommand.Replay));
        InputSystem.QueueStateEvent(s.Keyboard, new KeyboardState());
        InputSystem.Update();
        s.Button(GamepadButton.Start);
        Assert.That(ReleaseShellInput.ReadMatch(false, false).Command, Is.EqualTo(ReleaseShellCommand.None));
        Assert.That(ReleaseShellInput.ReadMatch(true, false).Command, Is.EqualTo(ReleaseShellCommand.Replay));
    }

    [Test]
    public void Terminal_RejectsSimultaneousReplayAndReturn()
    {
        using var s = new Scope();
        InputSystem.QueueStateEvent(s.Keyboard, new KeyboardState(Key.Backspace));
        InputSystem.QueueStateEvent(s.Pad, new GamepadState().WithButton(GamepadButton.Start));
        InputSystem.Update();
        Assert.That(ReleaseShellInput.ReadMatch(true, false).Command, Is.EqualTo(ReleaseShellCommand.None));
    }

    [Test]
    public void Terminal_RejectsTwoReplayEdges()
    {
        using var s = new Scope();
        InputSystem.QueueStateEvent(s.Keyboard, new KeyboardState(Key.Enter));
        InputSystem.QueueStateEvent(s.Pad, new GamepadState().WithButton(GamepadButton.Start));
        InputSystem.Update();
        Assert.That(ReleaseShellInput.ReadMatch(true, false).Command, Is.EqualTo(ReleaseShellCommand.None));
    }

    [Test]
    public void LeaveAndCancel_ReturnExactSourceAndCancelRequiresPrompt()
    {
        using var s = new Scope();
        s.Button(GamepadButton.Select);
        var leave = ReleaseShellInput.ReadMatch(false, false);
        Assert.That(leave.Command, Is.EqualTo(ReleaseShellCommand.Leave));
        Assert.That(leave.Device, Is.SameAs(s.Pad));
        InputSystem.QueueStateEvent(s.Pad, new GamepadState());
        InputSystem.Update();
        s.Key(Key.LeftArrow);
        Assert.That(ReleaseShellInput.ReadMatch(false, false).Command, Is.EqualTo(ReleaseShellCommand.None));
        var cancel = ReleaseShellInput.ReadMatch(false, true);
        Assert.That(cancel.Command, Is.EqualTo(ReleaseShellCommand.CancelLeave));
        Assert.That(cancel.Device, Is.SameAs(s.Keyboard));
    }

    [Test]
    public void RemovedDevice_CannotProduceShellCommand()
    {
        using var s = new Scope();
        s.Button(GamepadButton.South);
        InputSystem.RemoveDevice(s.Pad);
        Assert.That(ReleaseShellInput.ReadMenu().Command, Is.EqualTo(ReleaseShellCommand.None));
        Assert.That(ReleaseShellInput.IsConnected(s.Pad), Is.False);
    }
}

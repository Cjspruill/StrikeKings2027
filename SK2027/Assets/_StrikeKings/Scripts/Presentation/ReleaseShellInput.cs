using UnityEngine.InputSystem;

namespace StrikeKings.Presentation
{
    public enum ReleaseShellCommand
    {
        None, Previous, Next, Left, Right, Activate, Back, Leave, CancelLeave, Replay
    }

    public readonly struct ReleaseShellEdge
    {
        public ReleaseShellCommand Command { get; }
        public InputDevice Device { get; }

        internal ReleaseShellEdge(ReleaseShellCommand command, InputDevice device)
        {
            Command = command;
            Device = device;
        }
    }

    // UI-only polling. One independent edge across all connected keyboards
    // and gamepads is required. No gameplay command or logical seat is created.
    public static class ReleaseShellInput
    {
        public static bool IsConnected(InputDevice device) =>
            device != null && device.added && device.enabled;

        public static ReleaseShellEdge ReadMenu() => Read(true, false, false);

        public static ReleaseShellEdge ReadMatch(bool terminal, bool leavePending) =>
            Read(false, terminal, leavePending);

        private static ReleaseShellEdge Read(bool menu, bool terminal, bool leavePending)
        {
            int count = 0;
            ReleaseShellEdge edge = default;
            void Add(InputDevice device, bool pressed, ReleaseShellCommand command)
            {
                if (!pressed) return;
                count++;
                edge = new ReleaseShellEdge(command, device);
            }

            foreach (var device in InputSystem.devices)
            {
                if (!IsConnected(device)) continue;
                if (device is Keyboard key)
                {
                    if (menu)
                    {
                        Add(key, key.upArrowKey.wasPressedThisFrame, ReleaseShellCommand.Previous);
                        Add(key, key.downArrowKey.wasPressedThisFrame, ReleaseShellCommand.Next);
                        Add(key, key.leftArrowKey.wasPressedThisFrame, ReleaseShellCommand.Left);
                        Add(key, key.rightArrowKey.wasPressedThisFrame, ReleaseShellCommand.Right);
                        Add(key, key.enterKey.wasPressedThisFrame, ReleaseShellCommand.Activate);
                        Add(key, key.escapeKey.wasPressedThisFrame, ReleaseShellCommand.Back);
                    }
                    else
                    {
                        Add(key, key.backspaceKey.wasPressedThisFrame, ReleaseShellCommand.Leave);
                        if (leavePending) Add(key, key.leftArrowKey.wasPressedThisFrame, ReleaseShellCommand.CancelLeave);
                        if (terminal) Add(key, key.enterKey.wasPressedThisFrame, ReleaseShellCommand.Replay);
                    }
                }
                else if (device is Gamepad pad)
                {
                    if (menu)
                    {
                        Add(pad, pad.dpad.up.wasPressedThisFrame, ReleaseShellCommand.Previous);
                        Add(pad, pad.dpad.down.wasPressedThisFrame, ReleaseShellCommand.Next);
                        Add(pad, pad.dpad.left.wasPressedThisFrame, ReleaseShellCommand.Left);
                        Add(pad, pad.dpad.right.wasPressedThisFrame, ReleaseShellCommand.Right);
                        Add(pad, pad.buttonSouth.wasPressedThisFrame, ReleaseShellCommand.Activate);
                        Add(pad, pad.buttonEast.wasPressedThisFrame, ReleaseShellCommand.Back);
                    }
                    else
                    {
                        Add(pad, pad.selectButton.wasPressedThisFrame, ReleaseShellCommand.Leave);
                        if (leavePending) Add(pad, pad.dpad.left.wasPressedThisFrame, ReleaseShellCommand.CancelLeave);
                        if (terminal) Add(pad, pad.startButton.wasPressedThisFrame, ReleaseShellCommand.Replay);
                    }
                }
            }
            return count == 1 ? edge : default;
        }
    }
}

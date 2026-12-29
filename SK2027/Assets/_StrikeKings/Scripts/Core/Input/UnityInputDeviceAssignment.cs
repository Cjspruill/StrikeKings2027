using System;
using System.Collections.Generic;
using StrikeKings.Core;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace StrikeKings.Input
{
    // Logical pairing identity is explicitly enrolled by the host. Never
    // infer participant or pairing from Gamepad.current or deviceId.
    internal sealed class UnityInputDeviceAssignment
    {
        internal LocalInputDevice Source { get; }
        internal InputDevice Device { get; }
        private readonly Dictionary<UnityInputIntent, ButtonControl> buttons =
            new Dictionary<UnityInputIntent, ButtonControl>();

        internal UnityInputDeviceAssignment(LocalInputDevice source,
            InputDevice device, UnityInputBindings bindings)
        {
            if (device == null) throw new ArgumentNullException(nameof(device));
            if (bindings == null) throw new ArgumentNullException(nameof(bindings));
            if (!source.IsValid ||
                (source.Kind == LocalInputDeviceKind.KeyboardMouse &&
                    !(device is Keyboard) && !(device is Mouse)) ||
                (source.Kind == LocalInputDeviceKind.Gamepad && !(device is Gamepad)))
                throw new ArgumentException("Physical device does not match the logical source.");

            Source = source;
            Device = device;
            foreach (UnityInputIntent intent in Enum.GetValues(typeof(UnityInputIntent)))
            {
                string path = bindings.Get(intent);
                if (path == null) continue;
                // Resolve to the actual device's control, not a global layout.
                var control = device.TryGetChildControl<ButtonControl>(path);
                if (control == null || !ReferenceEquals(control.device, device))
                    throw new ArgumentException("Unknown button binding: " + path);
                foreach (var existing in buttons.Values)
                    if (ReferenceEquals(existing, control))
                        throw new ArgumentException("A button cannot drive two intents.");
                buttons.Add(intent, control);
            }
        }

        internal IEnumerable<KeyValuePair<UnityInputIntent, ButtonControl>> Buttons => buttons;
        internal bool IsConnected => Device.added && Device.enabled;
    }
}

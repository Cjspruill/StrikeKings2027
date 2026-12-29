using System;

namespace StrikeKings.Core
{
    internal enum LocalInputDeviceKind
    {
        None = 0,
        KeyboardMouse = 1,
        Gamepad = 2
    }

    // A logical input source supplied by the trusted physical input adapter.
    // Keyboard and mouse form one source. Gamepads have distinct pairing IDs.
    // No Unity Input System references and no participant ID in input events.
    internal readonly struct LocalInputDevice : IEquatable<LocalInputDevice>
    {
        internal LocalInputDeviceKind Kind { get; }
        internal int PairingId { get; }

        private LocalInputDevice(LocalInputDeviceKind kind, int pairingId)
        {
            Kind = kind;
            PairingId = pairingId;
        }

        internal static LocalInputDevice KeyboardMouse =>
            new LocalInputDevice(LocalInputDeviceKind.KeyboardMouse, 0);

        internal static LocalInputDevice Gamepad(int pairingId)
        {
            if (pairingId < 0) throw new ArgumentOutOfRangeException(nameof(pairingId));
            return new LocalInputDevice(LocalInputDeviceKind.Gamepad, pairingId);
        }

        internal bool IsValid =>
            (Kind == LocalInputDeviceKind.KeyboardMouse && PairingId == 0) ||
            (Kind == LocalInputDeviceKind.Gamepad && PairingId >= 0);

        public bool Equals(LocalInputDevice other) => Kind == other.Kind && PairingId == other.PairingId;
        public override bool Equals(object obj) => obj is LocalInputDevice other && Equals(other);
        public override int GetHashCode() => unchecked(((int)Kind * 397) ^ PairingId);
        public static bool operator ==(LocalInputDevice left, LocalInputDevice right) => left.Equals(right);
        public static bool operator !=(LocalInputDevice left, LocalInputDevice right) => !left.Equals(right);
    }
}

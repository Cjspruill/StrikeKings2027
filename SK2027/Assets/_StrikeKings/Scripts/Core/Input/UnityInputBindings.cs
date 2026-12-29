using System;

namespace StrikeKings.Input
{
    internal enum UnityInputIntent
    {
        Reaction,
        Decline,
        Readiness,
        Confirm
    }

    // Device-relative ButtonControl names. Null disables an individual
    // binding; different intents cannot use the same physical control.
    // Configuration is immutable, so reconfiguration is an explicit host
    // operation (dispose and recreate the adapter with new bindings).
    internal sealed class UnityInputBindings
    {
        internal string Reaction { get; }
        internal string Decline { get; }
        internal string Readiness { get; }
        internal string Confirm { get; }

        internal UnityInputBindings(string reaction, string decline,
            string readiness, string confirm)
        {
            Reaction = Validate(reaction);
            Decline = Validate(decline);
            Readiness = Validate(readiness);
            Confirm = Validate(confirm);
            if (Reaction == null && Decline == null && Readiness == null && Confirm == null)
                throw new ArgumentException("At least one binding is required.");
        }

        internal static UnityInputBindings KeyboardDefaults =>
            new UnityInputBindings("r", "escape", "space", "enter");
        internal static UnityInputBindings MouseDefaults =>
            new UnityInputBindings(null, null, null, "leftButton");
        internal static UnityInputBindings GamepadDefaults =>
            new UnityInputBindings("leftShoulder", "buttonEast", "buttonNorth", "buttonSouth");

        internal string Get(UnityInputIntent intent)
        {
            switch (intent)
            {
                case UnityInputIntent.Reaction: return Reaction;
                case UnityInputIntent.Decline: return Decline;
                case UnityInputIntent.Readiness: return Readiness;
                case UnityInputIntent.Confirm: return Confirm;
                default: throw new ArgumentOutOfRangeException(nameof(intent));
            }
        }

        private static string Validate(string path)
        {
            if (path != null && (string.IsNullOrWhiteSpace(path) ||
                path.Contains("*") || path.Contains("<") || path.Contains(">") ||
                path.StartsWith("/", StringComparison.Ordinal)))
                throw new ArgumentException("Use an exact device-relative button name.");
            return path;
        }
    }
}

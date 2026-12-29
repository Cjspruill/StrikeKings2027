namespace StrikeKings.Core
{
    // Logical pressed actions, independent of keys, buttons and device APIs.
    // Zero is intentionally invalid (default/uninitialized input).
    internal enum PlayerInputAction
    {
        None = 0,
        Reaction = 1,
        Decline = 2,
        Readiness = 3
    }
}

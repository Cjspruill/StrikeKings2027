using System;

namespace StrikeKings.Core
{
    // Unity gameplay authority is main-thread synchronous. This guard is
    // not a general sandbox, lock or permission system; it protects trusted
    // engine entry points during a synchronous analytics notification.
    // The thread-local flag is scoped to Enter/Exit in a synchronous
    // try/finally. Automatically clearing it across a live notification
    // would break mutation protection. No Unity lifecycle dependency.
#pragma warning disable UAL0010, UAL0013
    internal static class GameplayObserverMutationGuard
    {
        [ThreadStatic]
        private static bool active;
#pragma warning restore UAL0010, UAL0013

        internal static bool IsActive => active;

        internal static void ThrowIfActive()
        {
            if (active)
                throw new InvalidOperationException(
                    "Gameplay mutation is not permitted during event notification.");
        }

        internal static void Enter()
        {
            ThrowIfActive();
            active = true;
        }

        internal static void Exit()
        {
            active = false;
        }
    }
}

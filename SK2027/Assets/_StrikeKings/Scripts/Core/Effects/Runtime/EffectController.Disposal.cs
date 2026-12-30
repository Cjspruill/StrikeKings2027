namespace StrikeKings.Core
{
    public sealed partial class EffectController
    {
        private bool isDisposed;

        public bool IsDisposed =>
            isDisposed;

        internal void Dispose()
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            if (isDisposed)
                return;

            isDisposed = true;

            specialEffect?.TryExpire();
            finisherEffect?.TryExpire();

            specialEffect = null;
            finisherEffect = null;

            acceptedInstanceIds.Clear();
            gameplayEffectPayloads.Clear();
            gameplaySourceCard = null;
        }
    }
}

using System;

namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        private bool developmentComposition;
        internal bool IsDevelopmentComposition => developmentComposition;

        // One-shot, trusted, development-only initialization observer.
        // The engine retains no hand copy, and no public gameplay event or
        // participant snapshot contains the private opening-hand evidence.
        private Action<MatchController, StartingHandInitializationResult, StartingHandInitializationResult> openingEvidenceObserver;

        internal static MatchController CreateDevelopmentBatch(MatchSettings settings)
        {
#if UNITY_EDITOR
            GameplayObserverMutationGuard.ThrowIfActive();
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            if (!settings.IsPlayerVsAI)
                throw new ArgumentException("Development composition requires PvE match settings.", nameof(settings));
            var controller = CreateReactionAware(settings);
            controller.developmentComposition = true;
            return controller;
#else
            throw new PlatformNotSupportedException("Development composition is available only in the Unity Editor.");
#endif
        }

        internal bool TryRegisterDevelopmentOpeningEvidence(
            Action<MatchController, StartingHandInitializationResult, StartingHandInitializationResult> callback)
        {
#if UNITY_EDITOR
            if (GameplayObserverMutationGuard.IsActive || !developmentComposition ||
                IsDisposed || IsInitializingMatch || Status != MatchStatus.NotStarted ||
                GameplayEventCount != 0 || ZoneManager.RegisteredCardCount != 0 ||
                callback == null || openingEvidenceObserver != null)
                return false;
            openingEvidenceObserver = callback;
            return true;
#else
            return false;
#endif
        }

        internal void UnregisterDevelopmentOpeningEvidence(
            Action<MatchController, StartingHandInitializationResult, StartingHandInitializationResult> callback)
        {
            if (!GameplayObserverMutationGuard.IsActive && openingEvidenceObserver == callback)
                openingEvidenceObserver = null;
        }

        private void NotifyDevelopmentOpeningEvidence(StartingHandInitializationResult one,
            StartingHandInitializationResult two)
        {
#if UNITY_EDITOR
            var callback = openingEvidenceObserver;
            openingEvidenceObserver = null;
            if (!developmentComposition || callback == null || IsDisposed ||
                !IsInitializingMatch || Status != MatchStatus.Initializing ||
                one?.Success != true || two?.Success != true)
                return;

            // Optional diagnostics cannot change initialization or RNG state.
            // This uses the same synchronous mutation guard as gameplay observers.
            GameplayObserverMutationGuard.Enter();
            try { callback(this, one, two); }
            catch { /* Optional diagnostic failure must not block gameplay. */ }
            finally { GameplayObserverMutationGuard.Exit(); }
#endif
        }

        private void ClearDevelopmentOpeningEvidenceObserver() => openingEvidenceObserver = null;
    }
}

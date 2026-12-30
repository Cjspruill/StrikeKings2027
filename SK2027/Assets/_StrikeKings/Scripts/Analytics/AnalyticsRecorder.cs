using System;
using StrikeKings.Core;

namespace StrikeKings.Analytics
{
    // One disposable recorder accepts one complete live event stream.
    // Retains metadata, numeric counters and observed card/attack identity flags;
    // no live events, participants, files or RNG; optional editor-only trace is separate.
    public sealed partial class AnalyticsRecorder : IGameplayEventObserver, IDisposable
    {
        private WeakReference<MatchController> subscription;
        private AnalyticsEventSequence sequence;
        private bool disposed;

        public AnalyticsSettings Settings { get; }
        public bool IsDisposed => disposed;
        public Guid? MatchId => sequence?.MatchId;
        public long AcceptedEventCount => sequence?.AcceptedEventCount ?? 0;
        public long LastSequenceNumber => sequence?.LastSequenceNumber ?? 0;
        public bool HasStarted => sequence?.HasStarted ?? false;
        public bool HasTerminalEvent => sequence?.HasTerminalEvent ?? false;

        // A retained registration handle (trusted hosts may remove it externally).
        // Terminal capture is sealed immediately; explicit cleanup or controller
        // disposal releases registration outside the publication scope.
        public bool IsAttached =>
            subscription != null &&
            subscription.TryGetTarget(out MatchController controller) &&
            !controller.IsDisposed;

        // Preserve the original API. An old host that does not provide
        // version provenance is recorded explicitly as unspecified.
        public AnalyticsRecorder(AnalyticsSettings settings)
            : this(settings, UnspecifiedVersion, UnspecifiedVersion)
        {
        }

        public AnalyticsRecorder(AnalyticsSettings settings, string gameVersion, string rulesVersion)
            : this(settings, gameVersion, rulesVersion, null) { }

        public AnalyticsRecorder(AnalyticsSettings settings, string gameVersion, string rulesVersion, string contentRevision)
        {
            Settings = settings ?? throw new ArgumentNullException(nameof(settings));
            if (string.IsNullOrWhiteSpace(gameVersion))
                throw new ArgumentException("Game version is required.", nameof(gameVersion));
            if (string.IsNullOrWhiteSpace(rulesVersion))
                throw new ArgumentException("Rules version is required.", nameof(rulesVersion));
            GameVersion = gameVersion;
            RulesVersion = rulesVersion;
            ContentRevision = AnalyticsMatchStartInfo.ValidateContentRevision(contentRevision);
        }

        // No replay, no partial-match attachment, no reuse after a successful
        // binding. Failed attempts (including disabled capture) are side-effect free.
        public bool TryAttach(MatchController controller)
        {
            if (disposed || !Settings.CollectionEnabled ||
                sequence != null || controller == null ||
                GameplayObserverMutationGuard.IsActive ||
                controller.IsDisposed || controller.Status != MatchStatus.NotStarted ||
                controller.GameplayEventCount != 0)
                return false;

            var candidate = new AnalyticsEventSequence(controller.MatchId);
            var reference = new WeakReference<MatchController>(controller);
            var tally = new AnalyticsEventTallyAccumulator();
            if (!controller.RegisterGameplayObserver(this))
                return false;

            // Registration does not replay history and cannot synchronously
            // invoke callbacks, so publish recorder state only after success.
            sequence = candidate;
            eventTallyAccumulator = tally;
            timelineRows = new System.Collections.Generic.List<AnalyticsObservedEvent>();
            captureSeed = controller.Settings.Seed;
            subscription = reference;
            RegisterDevelopmentOpeningEvidence(controller);
            return true;
        }

        public bool TryDetach() => TryReleaseSubscription(AnalyticsCaptureCloseReason.Detached);

        // Only the registered live dispatcher delivers a record. This is
        // an internal trusted-engine boundary, not an adversarial sandbox.
        // A manual call outside publication never advances the cursor.
        void IGameplayEventObserver.OnGameplayEvent(GameplayEvent entry)
        {
            if (disposed || CaptureClosure != null || captureProcessingFault || !Settings.CollectionEnabled || sequence == null ||
                subscription == null ||
                !subscription.TryGetTarget(out MatchController controller) ||
                controller.IsDisposed || !controller.IsCurrentGameplayObserverEvent(entry) ||
                !GameplayObserverMutationGuard.IsActive || entry == null ||
                entry.MatchId != controller.MatchId || entry.SequenceNumber != controller.GameplayEventCount)
                return;

            if (!sequence.TryAccept(entry))
            {
                // A real missing sequence cannot be repaired by replay. A gap
                // detected on the live match stream closes the observed prefix.
                // Registry mutation is deferred until the host exits delivery.
                if (!HasTerminalEvent && entry != null && entry.MatchId == sequence.MatchId &&
                    entry.SequenceNumber > 0 && entry.SequenceNumber - 1 > LastSequenceNumber)
                    FreezeCapture(AnalyticsCaptureCloseReason.InterruptedEventStream);
                return;
            }

            lastObservedTurn = entry.TurnNumber;
            lastObservedRound = entry.RoundNumber;
            ObserveTimeline(entry, controller);

            try
            {
                eventTallyAccumulator.Accumulate(entry);
                if (entry.EventType == GameplayEventType.MatchStarted)
                {
                    CaptureCommittedStart(controller, entry);
                    if (StartInfo == null)
                        throw new InvalidOperationException("Committed match startup evidence was not captured.");
                    CaptureElapsedTimeOrigin();
                    InitializeParticipantStatistics(controller);
                    InitializeCardStatistics();
                    InitializeEffectStatistics();
                    InitializeReactionStatistics();
                }
                else
                {
                    AccumulateParticipantStatistics(controller, entry);
                    AccumulateCardStatistics(controller, entry);
                    AccumulateEffectStatistics(entry);
                    AccumulateReactionStatistics(controller, entry);
                    FinalizeCommittedMatch(controller, entry);
                }
                lastFullyProcessedSequence = entry.SequenceNumber;
            }
            catch
            {
                // The dispatcher isolates observer exceptions. Stop this stream
                // rather than pretending a partially applied event was complete.
                captureProcessingFault = true;
                throw;
            }

            if (HasTerminalEvent)
                FreezeCapture(AnalyticsCaptureCloseReason.TerminalFinalizationUnavailable);
        }

        public void Dispose()
        {
            if (disposed)
                return;

            // Do not mutate the observer registry or recorder attachment
            // during synchronous publication, including cross-match callbacks.
            GameplayObserverMutationGuard.ThrowIfActive();

            if (subscription != null && !TryReleaseSubscription(AnalyticsCaptureCloseReason.RecorderDisposed))
                throw new InvalidOperationException("Unable to detach analytics recorder.");

            ClearDevelopmentCardTrace();
            disposed = true;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Threading;
using StrikeKings.Core;

namespace StrikeKings.Analytics
{
    public enum AnalyticsBatchExecutionStatus
    {
        Ready, Paused, Completed, StoppedOnFailure, Cancelled, CleanupPending,
        CollectionDisabled, DevelopmentUnavailable, DeferredDuringGameplayPublication,
        Busy, WrongThread, InvalidChunkSize
    }

    public enum AnalyticsBatchEntryStatus
    {
        Succeeded, Failed, SettingsUnavailable, SettingsFactoryFailed,
        RunnerFault, InvalidResult, DuplicateCapture, CleanupPending, ConfigurationChanged
    }

    public sealed class AnalyticsBatchEntryResult
    {
        public AnalyticsBatchMatchPlan Match { get; }
        public AnalyticsBatchEntryStatus Status { get; }
        public AnalyticsBatchMatchResult RunResult { get; }
        public AnalyticsCaptureClosure AcceptedCapture { get; }
        public string FailureType { get; }

        internal AnalyticsBatchEntryResult(AnalyticsBatchMatchPlan match, AnalyticsBatchEntryStatus status,
            AnalyticsBatchMatchResult result = null, AnalyticsCaptureClosure capture = null, string failure = null)
        {
            Match = match;
            Status = status;
            RunResult = result;
            AcceptedCapture = capture;
            FailureType = failure;
        }
    }

    public sealed class AnalyticsBatchExecutionSnapshot
    {
        public Guid BatchId { get; }
        public AnalyticsBatchPlan Plan { get; }
        internal AnalyticsSettings CapturePolicy { get; }
        public bool ContinueOnFailure { get; }
        public int MaximumTicksPerMatch { get; }
        public int MaximumStallTicks { get; }
        public double SyntheticTickSeconds => AnalyticsBatchMatchRunner.SyntheticTickSeconds;
        public int MaximumRecoveryTicksPerAttempt => AnalyticsBatchMatchRunner.MaximumRecoveryTicksPerAttempt;
        public float ReactionClaimDurationSeconds => MatchSettings.DefaultReactionClaimDurationSeconds;
        public AnalyticsBatchExecutionStatus Status { get; }
        public IReadOnlyList<AnalyticsBatchEntryResult> Entries { get; }
        public int AttemptedCount => Entries.Count;
        public int NotAttemptedCount => Plan.MatchCount - AttemptedCount;
        public int SuccessfulCount { get; }
        public int FailedCount { get; }
        public int PendingCount { get; }
        public int AcceptedCaptureCount { get; }
        public int CompletedCaptureCount { get; }
        public int AbortedCaptureCount { get; }
        public int PartialCaptureCount { get; }
        public long TotalTicks { get; }
        public long TotalRecoveryTicks { get; }
        public bool AllSucceeded => Status == AnalyticsBatchExecutionStatus.Completed &&
            SuccessfulCount == Plan.MatchCount;
        public bool IsTerminal => Status == AnalyticsBatchExecutionStatus.Completed ||
            Status == AnalyticsBatchExecutionStatus.StoppedOnFailure ||
            Status == AnalyticsBatchExecutionStatus.Cancelled;

        internal AnalyticsBatchExecutionSnapshot(Guid id, AnalyticsBatchPlan plan,
            AnalyticsBatchExecutionStatus status, IEnumerable<AnalyticsBatchEntryResult> entries, AnalyticsSettings capturePolicy,
            bool continueOnFailure = false, int maximumTicks = AnalyticsBatchMatchRunner.DefaultMaximumTicks,
            int maximumStallTicks = AnalyticsBatchMatchRunner.DefaultStallTicks)
        {
            BatchId = id;
            Plan = plan;
            CapturePolicy = capturePolicy;
            ContinueOnFailure = continueOnFailure;
            MaximumTicksPerMatch = maximumTicks;
            MaximumStallTicks = maximumStallTicks;
            Status = status;
            Entries = new List<AnalyticsBatchEntryResult>(entries).AsReadOnly();
            foreach (var entry in Entries)
            {
                if (entry.Status == AnalyticsBatchEntryStatus.Succeeded) SuccessfulCount++;
                else if (entry.Status == AnalyticsBatchEntryStatus.CleanupPending) PendingCount++;
                else FailedCount++;
                TotalTicks += entry.RunResult?.TickCount ?? 0;
                TotalRecoveryTicks += entry.RunResult?.RecoveryTickCount ?? 0;
                var capture = entry.AcceptedCapture;
                if (capture == null) continue;
                AcceptedCaptureCount++;
                if (capture.IsPartial) PartialCaptureCount++;
                else if (capture.FinalizedMatch.IsCompleted) CompletedCaptureCount++;
                else if (capture.FinalizedMatch.IsAborted) AbortedCaptureCount++;
            }
        }
    }

    // Internal seam permits controlled failure and cleanup tests without opening
    // a public path to substitute a non-authoritative gameplay executor.
    internal interface IAnalyticsBatchMatchExecution
    {
        AnalyticsBatchMatchResult Run(AnalyticsBatchPlan plan, AnalyticsBatchMatchPlan match,
            MatchSettings settings, AnalyticsSettings policy, int ticks, int stall, CancellationToken token);
        bool HasPendingCleanup { get; }
        AnalyticsBatchMatchResult LastResult { get; }
        bool TryCleanup();
    }

    internal sealed class AnalyticsBatchMatchExecution : IAnalyticsBatchMatchExecution
    {
        private readonly AnalyticsBatchMatchRunner runner;
        internal AnalyticsBatchMatchExecution(AnalyticsLocalStorage storage = null)
        { runner = new AnalyticsBatchMatchRunner(storage); }
        public AnalyticsBatchMatchResult Run(AnalyticsBatchPlan plan, AnalyticsBatchMatchPlan match,
            MatchSettings settings, AnalyticsSettings policy, int ticks, int stall, CancellationToken token)
            => runner.Run(plan, match, settings, policy, ticks, stall, token);
        public bool HasPendingCleanup => runner.HasPendingCleanup;
        public AnalyticsBatchMatchResult LastResult => runner.LastResult;
        public bool TryCleanup() => runner.TryCleanup();
    }

    // Construct and advance on Unity's main thread. No asynchronous work,
    // ordinary persistence, automatic retries, or shared match/controller instances.
    public sealed class AnalyticsBatchCoordinator
    {
        public const int MaximumMatchesPerAdvance = 16;
        private readonly AnalyticsBatchPlan plan;
        private readonly AnalyticsSettings policy;
        private readonly Func<AnalyticsBatchMatchPlan, MatchSettings> settingsFactory;
        private readonly Func<IAnalyticsBatchMatchExecution> runnerFactory;
        private readonly bool continueOnFailure;
        private readonly int maximumTicks, maximumStallTicks;
        private readonly int ownerThread = Thread.CurrentThread.ManagedThreadId;
        private readonly Guid batchId = Guid.NewGuid();
        private readonly List<AnalyticsBatchEntryResult> entries = new List<AnalyticsBatchEntryResult>();
        private readonly HashSet<Guid> captureIds = new HashSet<Guid>();
        // Pin data-definition identities for the duration of one experiment.
        // Static definitions must remain immutable, as required by U02.
        private CardDatabase fixedDatabase;
        private string fixedCatalogDigest;
        private bool expectedStartupPinned;
        private string expectedStartupFingerprint;
        private readonly Dictionary<string, string> fixedFighterDigests =
            new Dictionary<string, string>(StringComparer.Ordinal);
        private EffectDefinitionCatalog fixedEffects;
        private readonly Dictionary<string, FighterData> fixedFighters =
            new Dictionary<string, FighterData>(StringComparer.Ordinal);
        private IAnalyticsBatchMatchExecution pending;
        private bool busy, cancellationObserved;
        private volatile AnalyticsBatchExecutionSnapshot snapshot;

        public AnalyticsBatchExecutionSnapshot LastSnapshot => snapshot;

        public AnalyticsBatchCoordinator(AnalyticsBatchPlan plan,
            Func<AnalyticsBatchMatchPlan, MatchSettings> settingsFactory, AnalyticsSettings policy,
            bool continueOnFailure = false,
            int maximumTicks = AnalyticsBatchMatchRunner.DefaultMaximumTicks,
            int maximumStallTicks = AnalyticsBatchMatchRunner.DefaultStallTicks)
            : this(plan, settingsFactory, policy, continueOnFailure, maximumTicks, maximumStallTicks,
                  () => new AnalyticsBatchMatchExecution()) { }

        public AnalyticsBatchCoordinator(AnalyticsBatchPlan plan,
            Func<AnalyticsBatchMatchPlan, MatchSettings> settingsFactory, AnalyticsSettings policy,
            AnalyticsLocalStorage developmentTraceStorage, bool continueOnFailure = false,
            int maximumTicks = AnalyticsBatchMatchRunner.DefaultMaximumTicks,
            int maximumStallTicks = AnalyticsBatchMatchRunner.DefaultStallTicks)
            : this(plan, settingsFactory, policy, continueOnFailure, maximumTicks, maximumStallTicks,
                  () => new AnalyticsBatchMatchExecution(developmentTraceStorage)) { }

        internal AnalyticsBatchCoordinator(AnalyticsBatchPlan plan,
            Func<AnalyticsBatchMatchPlan, MatchSettings> settingsFactory, AnalyticsSettings policy,
            bool continueOnFailure, int maximumTicks, int maximumStallTicks,
            Func<IAnalyticsBatchMatchExecution> runnerFactory)
        {
            this.plan = plan ?? throw new ArgumentNullException(nameof(plan));
            this.settingsFactory = settingsFactory ?? throw new ArgumentNullException(nameof(settingsFactory));
            this.policy = policy ?? throw new ArgumentNullException(nameof(policy));
            this.runnerFactory = runnerFactory ?? throw new ArgumentNullException(nameof(runnerFactory));
            if (maximumTicks < 1 || maximumTicks > AnalyticsBatchMatchRunner.MaximumTicks)
                throw new ArgumentOutOfRangeException(nameof(maximumTicks));
            if (maximumStallTicks < 1 || maximumStallTicks > AnalyticsBatchMatchRunner.MaximumTicks)
                throw new ArgumentOutOfRangeException(nameof(maximumStallTicks));
            this.continueOnFailure = continueOnFailure;
            this.maximumTicks = maximumTicks;
            this.maximumStallTicks = maximumStallTicks;
            Publish(AnalyticsBatchExecutionStatus.Ready);
        }

        public AnalyticsBatchExecutionSnapshot Advance(int maximumMatches = 1,
            CancellationToken cancellationToken = default)
        {
            var rejection = CheckAccess();
            if (rejection.HasValue) return Rejected(rejection.Value);
            if (snapshot.IsTerminal) return snapshot;
            if (maximumMatches < 1 || maximumMatches > MaximumMatchesPerAdvance)
                return Rejected(AnalyticsBatchExecutionStatus.InvalidChunkSize);
            if (pending != null)
            {
                cancellationObserved |= cancellationToken.IsCancellationRequested;
                return snapshot;
            }
            if (!AnalyticsBatchMatchRunner.IsDevelopmentAvailable)
                return Rejected(AnalyticsBatchExecutionStatus.DevelopmentUnavailable);
            if (!policy.CollectionEnabled)
                return Rejected(AnalyticsBatchExecutionStatus.CollectionDisabled);
            busy = true;
            try
            {
                for (int i = 0; i < maximumMatches && entries.Count < plan.MatchCount; i++)
                {
                    if (cancellationToken.IsCancellationRequested)
                        return Publish(AnalyticsBatchExecutionStatus.Cancelled);
                    var match = plan.Matches[entries.Count];
                    var row = Execute(match, cancellationToken);
                    entries.Add(row);
                    cancellationObserved |= cancellationToken.IsCancellationRequested ||
                        row.RunResult?.Status == AnalyticsBatchMatchStatus.Cancelled;
                    if (pending != null) return Publish(AnalyticsBatchExecutionStatus.CleanupPending);
                    var status = NextStatus(row);
                    if (status != AnalyticsBatchExecutionStatus.Paused) return Publish(status);
                }
                return Publish(AnalyticsBatchExecutionStatus.Paused);
            }
            finally { busy = false; }
        }

        public AnalyticsBatchExecutionSnapshot RetryCleanup()
        {
            var rejection = CheckAccess();
            if (rejection.HasValue) return Rejected(rejection.Value);
            if (pending == null) return snapshot;
            busy = true;
            try
            {
                var match = entries[entries.Count - 1].Match;
                try
                {
                    if (!pending.TryCleanup() || pending.HasPendingCleanup)
                    {
                        entries[entries.Count - 1] = new AnalyticsBatchEntryResult(match,
                            AnalyticsBatchEntryStatus.CleanupPending, pending.LastResult);
                        return Publish(AnalyticsBatchExecutionStatus.CleanupPending);
                    }
                    var result = pending.LastResult;
                    if (result != null && result.CleanupPending)
                        return Publish(AnalyticsBatchExecutionStatus.CleanupPending);
                    var row = Classify(match, result);
                    pending = null;
                    entries[entries.Count - 1] = row;
                    cancellationObserved |= result?.Status == AnalyticsBatchMatchStatus.Cancelled;
                    return Publish(NextStatus(row));
                }
                catch (Exception ex)
                {
                    entries[entries.Count - 1] = new AnalyticsBatchEntryResult(match,
                        AnalyticsBatchEntryStatus.CleanupPending, entries[entries.Count - 1].RunResult,
                        failure: ex.GetType().Name);
                    return Publish(AnalyticsBatchExecutionStatus.CleanupPending);
                }
            }
            finally { busy = false; }
        }

        private AnalyticsBatchEntryResult Execute(AnalyticsBatchMatchPlan match, CancellationToken token)
        {
            expectedStartupPinned = false;
            expectedStartupFingerprint = null;
            MatchSettings settings;
            try { settings = settingsFactory(match); }
            catch (Exception ex) { return new AnalyticsBatchEntryResult(match,
                AnalyticsBatchEntryStatus.SettingsFactoryFailed, failure: ex.GetType().Name); }
            if (settings == null) return new AnalyticsBatchEntryResult(match, AnalyticsBatchEntryStatus.SettingsUnavailable);

            // The single-match runner still owns ordinary settings validation.
            // Pin only configurations that actually match the planned entry.
            try
            {
                if (AnalyticsBatchMatchRunner.ValidConfiguration(plan, match, settings) &&
                    !AcceptDefinitions(settings))
                    return new AnalyticsBatchEntryResult(match, AnalyticsBatchEntryStatus.ConfigurationChanged);
            }
            catch (Exception ex)
            {
                return new AnalyticsBatchEntryResult(match, AnalyticsBatchEntryStatus.SettingsFactoryFailed,
                    failure: ex.GetType().Name);
            }

            IAnalyticsBatchMatchExecution runner = null;
            try
            {
                runner = runnerFactory();
                if (runner == null) return new AnalyticsBatchEntryResult(match, AnalyticsBatchEntryStatus.RunnerFault);
                // Reserve ownership BEFORE calling any code that can create a match.
                pending = runner;
                var result = runner.Run(plan, match, settings, policy, maximumTicks, maximumStallTicks, token);
                if (runner.HasPendingCleanup || result?.CleanupPending == true)
                    return new AnalyticsBatchEntryResult(match, AnalyticsBatchEntryStatus.CleanupPending, result);
                pending = null;
                return Classify(match, result);
            }
            catch (Exception ex)
            {
                // If ownership is uncertain, fail closed and require explicit cleanup.
                return new AnalyticsBatchEntryResult(match, pending != null
                    ? AnalyticsBatchEntryStatus.CleanupPending : AnalyticsBatchEntryStatus.RunnerFault,
                    failure: ex.GetType().Name);
            }
        }

        private bool AcceptDefinitions(MatchSettings settings)
        {
            var first = settings.PlayerOneFighter;
            var second = settings.PlayerTwoFighter;
            // A mirror in a controlled experiment must use the same definition
            // in both seats, not two different assets with the same string ID.
            if (first.FighterId == second.FighterId && !ReferenceEquals(first, second)) return false;
            if (!ReferenceEquals(fixedDatabase, null) && (!ReferenceEquals(fixedDatabase, settings.CardDatabase) ||
                !ReferenceEquals(fixedEffects, settings.EffectDefinitionCatalog))) return false;
            if (fixedFighters.TryGetValue(first.FighterId, out var priorFirst) && !ReferenceEquals(priorFirst, first))
                return false;
            if (fixedFighters.TryGetValue(second.FighterId, out var priorSecond) && !ReferenceEquals(priorSecond, second))
                return false;
            // Pin definition values as well as object identities, so an
            // in-place Inspector edit between advances cannot mix revisions.
            // Unknown legacy/malformed evidence is not invented; transitions
            // between known and unknown evidence are also drift.
            AnalyticsContentFingerprint.TryRead(settings, out var content);
            string catalog = content?.CatalogDigest;
            string firstDigest = content?.PlayerOneDigest;
            string secondDigest = content?.PlayerTwoDigest;
            if (!ReferenceEquals(fixedDatabase, null) &&
                !string.Equals(fixedCatalogDigest, catalog, StringComparison.Ordinal)) return false;
            if (fixedFighterDigests.TryGetValue(first.FighterId, out var knownFirst) &&
                !string.Equals(knownFirst, firstDigest, StringComparison.Ordinal)) return false;
            if (fixedFighterDigests.TryGetValue(second.FighterId, out var knownSecond) &&
                !string.Equals(knownSecond, secondDigest, StringComparison.Ordinal)) return false;
            fixedCatalogDigest = catalog;
            fixedFighterDigests[first.FighterId] = firstDigest;
            fixedFighterDigests[second.FighterId] = secondDigest;
            expectedStartupPinned = true;
            expectedStartupFingerprint = content?.Fingerprint;
            fixedDatabase = settings.CardDatabase;
            fixedEffects = settings.EffectDefinitionCatalog;
            fixedFighters[first.FighterId] = first;
            fixedFighters[second.FighterId] = second;
            return true;
        }

        private AnalyticsBatchEntryResult Classify(AnalyticsBatchMatchPlan match, AnalyticsBatchMatchResult result)
        {
            if (result == null || result.MatchIndex != match.MatchIndex || result.Seed != match.Seed ||
                result.CleanupPending)
                return new AnalyticsBatchEntryResult(match, AnalyticsBatchEntryStatus.InvalidResult, result);
            var capture = result.Capture;
            if (capture?.StartInfo != null && expectedStartupPinned &&
                !string.Equals(expectedStartupFingerprint, capture.StartInfo.ContentFingerprint, StringComparison.Ordinal))
                return new AnalyticsBatchEntryResult(match, AnalyticsBatchEntryStatus.ConfigurationChanged, result);
            if (capture != null && !ValidCapture(plan, match, result))
                return new AnalyticsBatchEntryResult(match, AnalyticsBatchEntryStatus.InvalidResult, result);
            if (result.Success && (capture == null || capture.IsPartial || !capture.HasTerminalEvent ||
                capture.HasProcessingFault || capture.LastSequenceNumber != capture.LastFullyProcessedSequence ||
                capture.Reason != AnalyticsCaptureCloseReason.Completed || !capture.FinalizedMatch.IsCompleted ||
                capture.FinalizedMatch.CompletedRecord == null ||
                result.FinalMatchStatus != MatchStatus.Completed ||
                !plan.MatchesStartup(match, capture.StartInfo, capture.Metadata)))
                return new AnalyticsBatchEntryResult(match, AnalyticsBatchEntryStatus.InvalidResult, result);
            if (capture != null && !captureIds.Add(capture.MatchId))
                return new AnalyticsBatchEntryResult(match, AnalyticsBatchEntryStatus.DuplicateCapture, result);
            return new AnalyticsBatchEntryResult(match, result.Success ? AnalyticsBatchEntryStatus.Succeeded :
                AnalyticsBatchEntryStatus.Failed, result, capture, result.FailureType);
        }

        // Admission checks shared by the archive boundary. DA03 independently
        // validates the full wire payload, including sequence and statistics.
        internal static bool ValidCapture(AnalyticsBatchPlan plan, AnalyticsBatchMatchPlan match,
            AnalyticsBatchMatchResult result)
        {
            var capture = result.Capture;
            if (capture == null || capture.MatchId == Guid.Empty || capture.Seed != match.Seed) return false;
            var start = capture.StartInfo;
            var final = capture.FinalizedMatch;
            if (start == null)
            {
                // Initialization can fail before MatchStarted is published.
                // Keep a real pre-start abort, or a partial processing-fault
                // prefix, without fabricating startup or participant data.
                if (capture.Metadata != null || (capture.HasStarted && !capture.HasProcessingFault)) return false;
                if (final == null)
                    return (!capture.HasTerminalEvent || capture.HasProcessingFault ||
                        capture.Reason == AnalyticsCaptureCloseReason.TerminalFinalizationUnavailable) &&
                        capture.Reason != AnalyticsCaptureCloseReason.Completed &&
                        capture.Reason != AnalyticsCaptureCloseReason.Aborted;
                if (capture.HasStarted || !final.IsAborted) return false;
            }
            else
            {
                if (!capture.HasStarted || start.MatchId != capture.MatchId || start.Seed != match.Seed ||
                    start.MatchMode != MatchMode.PlayerVsAI.ToString() ||
                    start.GameVersion != plan.GameVersion || start.RulesVersion != plan.RulesVersion ||
                    start.ContentRevision != plan.ContentRevision || start.DevelopmentScenarioId != null ||
                    start.OpeningPlayerIndex != match.OpeningPlayerIndex ||
                    start.PlayerOneFighterId != match.PlayerOneFighterId ||
                    start.PlayerTwoFighterId != match.PlayerTwoFighterId) return false;
                if (capture.Metadata != null && !plan.MatchesStartup(match, start, capture.Metadata)) return false;
                if (final == null) return capture.Reason != AnalyticsCaptureCloseReason.Completed &&
                    capture.Reason != AnalyticsCaptureCloseReason.Aborted;
            }
            return capture.HasTerminalEvent && !capture.HasProcessingFault &&
                final.MatchId == capture.MatchId && final.Seed == match.Seed &&
                (!result.FinalMatchStatus.HasValue || result.FinalMatchStatus.Value == final.Status) &&
                ((final.IsCompleted && capture.Reason == AnalyticsCaptureCloseReason.Completed) ||
                 (final.IsAborted && capture.Reason == AnalyticsCaptureCloseReason.Aborted));
        }

        private AnalyticsBatchExecutionStatus NextStatus(AnalyticsBatchEntryResult row)
        {
            if (cancellationObserved) return AnalyticsBatchExecutionStatus.Cancelled;
            if (row.Status != AnalyticsBatchEntryStatus.Succeeded && !continueOnFailure)
                return AnalyticsBatchExecutionStatus.StoppedOnFailure;
            return entries.Count == plan.MatchCount ? AnalyticsBatchExecutionStatus.Completed :
                AnalyticsBatchExecutionStatus.Paused;
        }

        private AnalyticsBatchExecutionStatus? CheckAccess()
        {
            if (Thread.CurrentThread.ManagedThreadId != ownerThread) return AnalyticsBatchExecutionStatus.WrongThread;
            if (GameplayObserverMutationGuard.IsActive) return AnalyticsBatchExecutionStatus.DeferredDuringGameplayPublication;
            if (busy) return AnalyticsBatchExecutionStatus.Busy;
            return null;
        }

        private AnalyticsBatchExecutionSnapshot Rejected(AnalyticsBatchExecutionStatus status)
            => new AnalyticsBatchExecutionSnapshot(batchId, plan, status, snapshot.Entries, policy, continueOnFailure, maximumTicks, maximumStallTicks);

        private AnalyticsBatchExecutionSnapshot Publish(AnalyticsBatchExecutionStatus status)
            => snapshot = new AnalyticsBatchExecutionSnapshot(batchId, plan, status, entries, policy, continueOnFailure, maximumTicks, maximumStallTicks);
    }
}

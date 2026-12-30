using System;
using System.Threading;
using StrikeKings.Core;

namespace StrikeKings.Analytics
{
    public enum AnalyticsBatchMatchStatus
    {
        Completed,
        DevelopmentUnavailable,
        CollectionDisabled,
        InvalidConfiguration,
        DeferredDuringGameplayPublication,
        AlreadyRun,
        Busy,
        Cancelled,
        InitializationFailed,
        StartupMismatch,
        CaptureUnavailable,
        TickLimitReached,
        Stalled,
        HostRejected,
        UnexpectedAbort,
        ExecutionFailed,
        WrongThread
    }

    // Immutable diagnostics, not another gameplay outcome. A stopped run
    // can have a genuine completed or aborted capture during recovery.
    // Never invent a winner based on the orchestration status.
    public sealed class AnalyticsBatchMatchResult
    {
        public AnalyticsBatchMatchStatus Status { get; }
        public int? MatchIndex { get; }
        public int? Seed { get; }
        public int TickCount { get; }
        public int RecoveryTickCount { get; }
        public int AICommandCount { get; }
        public int AutomaticStepCount { get; }
        public double SyntheticElapsedSeconds { get; }
        public string LastHostOutcome { get; }
        public string LastAutomaticOutcome { get; }
        public string LastCommandOutcome { get; }
        public string FailureType { get; }
        public string CleanupFailureType { get; }
        public bool CleanupPending { get; }
        public MatchStatus? FinalMatchStatus { get; }
        public AnalyticsCaptureClosure Capture { get; }
        public AnalyticsSaveResult? DevelopmentTraceSaveResult { get; }
        public bool Success => Status == AnalyticsBatchMatchStatus.Completed && !CleanupPending;

        internal AnalyticsBatchMatchResult(AnalyticsBatchMatchStatus status, AnalyticsBatchMatchPlan match,
            int ticks = 0, int recovery = 0, int commands = 0, int automatic = 0,
            double time = 0d, string host = null, string auto = null, string command = null,
            string failure = null, string cleanupFailure = null, bool cleanupPending = false,
            MatchStatus? final = null, AnalyticsCaptureClosure capture = null, AnalyticsSaveResult? developmentTraceSaveResult = null)
        {
            Status = status;
            MatchIndex = match?.MatchIndex;
            Seed = match?.Seed;
            TickCount = ticks;
            RecoveryTickCount = recovery;
            AICommandCount = commands;
            AutomaticStepCount = automatic;
            SyntheticElapsedSeconds = time;
            LastHostOutcome = host;
            LastAutomaticOutcome = auto;
            LastCommandOutcome = command;
            FailureType = failure;
            CleanupFailureType = cleanupFailure;
            CleanupPending = cleanupPending;
            FinalMatchStatus = final;
            Capture = capture;
            DevelopmentTraceSaveResult = developmentTraceSaveResult;
        }
    }

    // Main-thread Editor-only development composition root for ONE planned match.
    // No presentation, router, worker, sleep, ordinary persistence, or public live
    // match handles. Use a separate runner for each subsequent match.
    // If authoritative abort/disposal cannot complete, this instance retains
    // ownership; callers must stop their batch and retry cleanup explicitly.
    public sealed class AnalyticsBatchMatchRunner
    {
        public const int DefaultMaximumTicks = 20000;
        public const int MaximumTicks = 100000;
        public const int DefaultStallTicks = 128;
        public const int MaximumRecoveryTicksPerAttempt = 64;
        // Binary-exact increment. The default 3s claim window is 96 steps.
        // Never jump to a deadline or use recorded wall-clock time.
        public const double SyntheticTickSeconds = 0.03125d;

        public static bool IsDevelopmentAvailable
        {
            get
            {
                // This engine-independent assembly cannot query UnityEngine.Debug.
                // Fail closed outside the Editor; a future standalone development
                // player must use a trusted Unity-side runtime gate.
#if UNITY_EDITOR
                return true;
#else
                return false;
#endif
            }
        }

        private readonly AnalyticsLocalStorage developmentTraceStorage;
        private AnalyticsSaveResult? developmentTraceSaveResult;

        public AnalyticsBatchMatchRunner() : this(null) { }
        public AnalyticsBatchMatchRunner(AnalyticsLocalStorage developmentTraceStorage)
        { this.developmentTraceStorage = developmentTraceStorage; }

        private readonly int ownerThread = Thread.CurrentThread.ManagedThreadId;
        private MatchController controller;
        private AnalyticsRecorder recorder;
        private MatchDecisionHost host;
        private AnalyticsBatchMatchPlan entry;
        private AnalyticsBatchMatchStatus status;
        private AnalyticsCaptureClosure capture;
        private MatchStatus? finalStatus;
        private bool running, used;
        private int ticks, recovery, commands, automatic;
        private double lastTime;
        private string lastHost, lastAutomatic, lastCommand, failure, cleanupFailure;

        public bool HasPendingCleanup => controller != null || recorder != null;
        public AnalyticsBatchMatchResult LastResult { get; private set; }

        public AnalyticsBatchMatchResult Run(AnalyticsBatchPlan plan, AnalyticsBatchMatchPlan match,
            MatchSettings settings, AnalyticsSettings analyticsSettings,
            int maximumTicks = DefaultMaximumTicks, int maximumStallTicks = DefaultStallTicks,
            CancellationToken cancellationToken = default)
        {
            // All invalid calls are side-effect free, including reentrant
            // calls from an event observer and disabled release builds.
            if (Thread.CurrentThread.ManagedThreadId != ownerThread)
                return Rejected(AnalyticsBatchMatchStatus.WrongThread, match);
            if (GameplayObserverMutationGuard.IsActive)
                return Rejected(AnalyticsBatchMatchStatus.DeferredDuringGameplayPublication, match);
            if (running) return new AnalyticsBatchMatchResult(AnalyticsBatchMatchStatus.Busy, match,
                cleanupPending: HasPendingCleanup);
            if (used) return new AnalyticsBatchMatchResult(AnalyticsBatchMatchStatus.AlreadyRun, match,
                cleanupPending: HasPendingCleanup);
            if (!IsDevelopmentAvailable)
                return Rejected(AnalyticsBatchMatchStatus.DevelopmentUnavailable, match);
            if (analyticsSettings == null || !analyticsSettings.CollectionEnabled)
                return Rejected(AnalyticsBatchMatchStatus.CollectionDisabled, match);
            if (!ValidConfiguration(plan, match, settings) || maximumTicks < 1 ||
                maximumTicks > MaximumTicks || maximumStallTicks < 1 || maximumStallTicks > MaximumTicks)
                return Rejected(AnalyticsBatchMatchStatus.InvalidConfiguration, match);
            if (cancellationToken.IsCancellationRequested)
                return Rejected(AnalyticsBatchMatchStatus.Cancelled, match);

            used = true;
            running = true;
            entry = match;
            status = AnalyticsBatchMatchStatus.ExecutionFailed;
            try
            {
                AnalyticsContentFingerprint.TryCreate(settings, out var expectedFingerprint);
                controller = MatchController.CreateDevelopmentBatch(settings);
                recorder = new AnalyticsRecorder(analyticsSettings, plan.GameVersion, plan.RulesVersion, plan.ContentRevision);
                if (!recorder.TryAttach(controller))
                    status = AnalyticsBatchMatchStatus.CaptureUnavailable;
                else if (!controller.InitializeMatch().Success)
                    status = AnalyticsBatchMatchStatus.InitializationFailed;
                else
                {
                    host = MatchDecisionHost.CreateDevelopmentBatch(controller);
                    if (!recorder.TryInitializeParticipants(host) ||
                        !plan.MatchesStartup(match, recorder.StartInfo, recorder.Metadata) ||
                        recorder.StartInfo.MatchId != host.MatchId ||
                        !string.Equals(expectedFingerprint, recorder.StartInfo.ContentFingerprint, StringComparison.Ordinal))
                        status = AnalyticsBatchMatchStatus.StartupMismatch;
                    else
                        status = Execute(maximumTicks, maximumStallTicks, cancellationToken);
                }
            }
            catch (Exception ex)
            {
                failure = ex.GetType().Name;
                status = AnalyticsBatchMatchStatus.ExecutionFailed;
            }
            finally
            {
                try
                {
                    // Drain only an already-in-flight resolution after a
                    // normal bounded stop. Never force an engine lock open.
                    bool recover = status == AnalyticsBatchMatchStatus.TickLimitReached ||
                        status == AnalyticsBatchMatchStatus.Stalled ||
                        status == AnalyticsBatchMatchStatus.Cancelled;
                    Cleanup(recover);
                    LastResult = Snapshot();
                }
                finally { running = false; }
            }
            return LastResult;
        }

        internal static bool ValidConfiguration(AnalyticsBatchPlan plan, AnalyticsBatchMatchPlan match,
            MatchSettings settings)
        {
            if (plan == null || match == null || settings == null ||
                match.MatchIndex < 0 || match.MatchIndex >= plan.Matches.Count ||
                !ReferenceEquals(plan.Matches[match.MatchIndex], match) ||
                !settings.IsPlayerVsAI || settings.InputScheme != MatchInputScheme.KeyboardMouse ||
                settings.Difficulty != match.Difficulty || settings.Seed != match.Seed ||
                settings.ReactionClaimDurationSeconds != MatchSettings.DefaultReactionClaimDurationSeconds ||
                ReferenceEquals(settings.CardDatabase, null) ||
                ReferenceEquals(settings.EffectDefinitionCatalog, null) ||
                ReferenceEquals(settings.PlayerOneFighter, null) ||
                ReferenceEquals(settings.PlayerTwoFighter, null))
                return false;

            return settings.PlayerOneFighter.FighterId == match.PlayerOneFighterId &&
                settings.PlayerTwoFighter.FighterId == match.PlayerTwoFighterId;
        }

        private AnalyticsBatchMatchStatus Execute(int maximumTicks, int maximumStallTicks, CancellationToken token)
        {
            int stalled = 0;
            while (controller.IsActive)
            {
                if (token.IsCancellationRequested) return AnalyticsBatchMatchStatus.Cancelled;
                if (ticks >= maximumTicks) return AnalyticsBatchMatchStatus.TickLimitReached;
                if (recorder.HasCaptureProcessingFault || recorder.IsCaptureClosed)
                    return AnalyticsBatchMatchStatus.CaptureUnavailable;

                bool progress = Tick(false, out bool rejected);
                if (controller.Status == MatchStatus.Completed) break;
                if (controller.Status == MatchStatus.Aborted) break;
                if (rejected) return AnalyticsBatchMatchStatus.HostRejected;
                stalled = progress ? 0 : stalled + 1;
                if (stalled >= maximumStallTicks) return AnalyticsBatchMatchStatus.Stalled;
            }

            if (controller.Status == MatchStatus.Completed)
                return recorder.CaptureClosure?.FinalizedMatch?.IsCompleted == true &&
                    recorder.CompletedRecord != null && !recorder.HasCaptureProcessingFault
                    ? AnalyticsBatchMatchStatus.Completed : AnalyticsBatchMatchStatus.CaptureUnavailable;
            return controller.Status == MatchStatus.Aborted
                ? AnalyticsBatchMatchStatus.UnexpectedAbort : AnalyticsBatchMatchStatus.HostRejected;
        }

        private bool Tick(bool isRecovery, out bool rejected)
        {
            long before = controller.GameplayEventCount;
            // Calculate directly, not by repeated floating point addition.
            lastTime = ((long)ticks + recovery) * SyntheticTickSeconds;
            if (isRecovery) recovery++;
            else ticks++;

            var result = host.Tick(lastTime);
            lastHost = result.Outcome.ToString();
            lastAutomatic = result.Outcome == MatchDecisionHostOutcome.AutomaticStep
                ? result.Automatic.Outcome.ToString() : null;
            lastCommand = result.CommandResult?.Outcome.ToString();

            if (result.Outcome == MatchDecisionHostOutcome.AICommandSubmitted) commands++;
            if (result.Outcome == MatchDecisionHostOutcome.AutomaticStep) automatic++;

            rejected = result.Outcome == MatchDecisionHostOutcome.AwaitingHuman ||
                (result.Outcome == MatchDecisionHostOutcome.AutomaticStep &&
                    (result.Automatic.Outcome == AutomaticResolutionOutcome.ClockRejected ||
                     result.Automatic.Outcome == AutomaticResolutionOutcome.IntegrityRecoveryRequired ||
                     result.Automatic.Outcome == AutomaticResolutionOutcome.MatchUnavailable));

            // Pending reactions and scheduler transitions can produce real
            // committed events even when the submitted command reports pending.
            // Never treat a rejected command as a successful gameplay operation.
            return controller.GameplayEventCount != before ||
                (result.Outcome == MatchDecisionHostOutcome.AutomaticStep && result.Automatic.MadeProgress) ||
                (result.CommandResult != null && (result.CommandResult.Success ||
                    result.CommandResult.WasCommitted || result.CommandResult.WasFinalized));
        }

        // Idempotent if already clean. A failed attempt retains ownership and
        // the recorder; do not proceed with another match while this is false.
        // Explicit recovery uses at most 64 ordinary host ticks per attempt.
        public bool TryCleanup()
        {
            if (Thread.CurrentThread.ManagedThreadId != ownerThread ||
                GameplayObserverMutationGuard.IsActive || running) return false;
            if (!HasPendingCleanup) return true;
            running = true;
            try
            {
                Cleanup(true);
                LastResult = Snapshot();
                return !HasPendingCleanup;
            }
            finally { running = false; }
        }

        private void Cleanup(bool recover)
        {
            cleanupFailure = null;
            try
            {
                if (controller != null && !controller.IsDisposed)
                {
                    if (recover && host != null)
                    {
                        for (int n = 0; n < MaximumRecoveryTicksPerAttempt && controller.IsActive &&
                            !controller.CanAbortMatch(); n++)
                        {
                            Tick(true, out bool rejected);
                            if (rejected) break;
                        }
                    }

                    if (controller.Status == MatchStatus.Active || controller.Status == MatchStatus.Initializing)
                    {
                        if (!controller.CanAbortMatch() || !controller.AbortMatch().Success)
                        {
                            cleanupFailure = "AbortRejected";
                            finalStatus = controller.Status;
                            return;
                        }
                    }
                    finalStatus = controller.Status;
                    controller.Dispose();
                }

                if (recorder != null)
                {
                    if (developmentTraceStorage != null && !developmentTraceSaveResult.HasValue)
                    {
                        try
                        {
                            if (recorder.CaptureClosure == null) recorder.TryCleanupCapture();
                            developmentTraceSaveResult = developmentTraceStorage.SaveDevelopmentCardTrace(recorder);
                        }
                        catch { developmentTraceSaveResult = AnalyticsSaveResult.StorageUnavailable; }
                    }
                    recorder.Dispose();
                    capture = recorder.CaptureClosure;
                    recorder = null;
                }
                controller = null;
                host = null;

                // A terminal event observed without a complete record cannot
                // pass the experiment acceptance gate.
                if (status == AnalyticsBatchMatchStatus.Completed &&
                    (capture?.FinalizedMatch?.IsCompleted != true || capture.FinalizedMatch.CompletedRecord == null ||
                     capture.HasProcessingFault))
                    status = AnalyticsBatchMatchStatus.CaptureUnavailable;
            }
            catch (Exception ex)
            {
                cleanupFailure = ex.GetType().Name;
                // Never clear references after a failed disposal.
            }
        }

        private AnalyticsBatchMatchResult Snapshot() =>
            new AnalyticsBatchMatchResult(status, entry, ticks, recovery, commands, automatic,
                lastTime, lastHost, lastAutomatic, lastCommand, failure, cleanupFailure,
                HasPendingCleanup, finalStatus, recorder?.CaptureClosure ?? capture, developmentTraceSaveResult);

        private static AnalyticsBatchMatchResult Rejected(AnalyticsBatchMatchStatus reason, AnalyticsBatchMatchPlan match) =>
            new AnalyticsBatchMatchResult(reason, match);
    }
}

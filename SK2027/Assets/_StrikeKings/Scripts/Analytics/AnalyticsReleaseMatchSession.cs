using System;
using StrikeKings.Core;

namespace StrikeKings.Analytics
{
    // Trusted, engine-independent local composition. The caller supplies the
    // Unity-side release session factory. Core never references Analytics.
    internal sealed class AnalyticsReleaseMatchSession : IDisposable
    {
        private AnalyticsRecorder recorder;
        internal ReleaseMatchSession Session { get; private set; }
        internal AnalyticsSettings Settings { get; }
        internal string CaptureIssue { get; private set; }
        internal AnalyticsMatchStartInfo StartInfo => recorder?.StartInfo;
        internal AnalyticsMatchMetadata Metadata => recorder?.Metadata;
        internal AnalyticsCaptureClosure Capture => recorder?.CaptureClosure;
        internal long AcceptedEventCount => recorder?.AcceptedEventCount ?? 0;
        internal bool IsCaptureAttached => recorder?.IsAttached == true;

        private AnalyticsReleaseMatchSession(AnalyticsSettings settings)
        {
            Settings = settings ?? throw new ArgumentNullException(nameof(settings));
        }

        internal static AnalyticsReleaseMatchSession Start(
            Func<Action<MatchController>, ReleaseMatchSession> createSession,
            AnalyticsSettings settings, string gameVersion, string rulesVersion,
            string contentRevision = null, bool enableActiveTiming = false)
        {
            if (createSession == null) throw new ArgumentNullException(nameof(createSession));
            var result = new AnalyticsReleaseMatchSession(settings);
            Action<MatchController> beforeInitialize = null;
            bool startupHookOpen = true;
            if (settings.CollectionEnabled)
            {
                beforeInitialize = controller =>
                {
                    // The hook belongs to this synchronous factory invocation only.
                    // A retained callback cannot attach to a later, unrelated match.
                    if (!startupHookOpen) return;
                    result.Attach(controller, gameVersion, rulesVersion,
                        contentRevision, enableActiveTiming);
                };
            }

            try
            {
                try { result.Session = createSession(beforeInitialize); }
                finally { startupHookOpen = false; }
                if (result.Session == null)
                    throw new InvalidOperationException("Release session factory returned no session.");
                result.InitializeParticipantMetadata();
                return result;
            }
            catch
            {
                // Do not replace a gameplay startup exception with an analytics error.
                result.DisposeRecorder();
                throw;
            }
        }

        private void Attach(MatchController controller, string gameVersion, string rulesVersion,
            string contentRevision, bool enableActiveTiming)
        {
            if (recorder != null)
            {
                NoteIssue("DuplicateAttachment");
                return;
            }
            try
            {
                recorder = new AnalyticsRecorder(Settings, gameVersion, rulesVersion, contentRevision);
                if (!recorder.TryAttach(controller))
                {
                    NoteIssue("AttachmentRejected");
                    return;
                }
                if (enableActiveTiming && !recorder.TryEnableActiveGameplayTiming(controller))
                    NoteIssue("ActiveTimingUnavailable");
            }
            catch (Exception ex)
            {
                NoteIssue(ex.GetType().Name);
            }
        }

        private void InitializeParticipantMetadata()
        {
            if (!Settings.CollectionEnabled) return;
            try
            {
                if (recorder == null || recorder.MatchId != Session.Controller.MatchId ||
                    recorder.StartInfo == null || recorder.HasCaptureProcessingFault)
                {
                    NoteIssue("StartupCaptureUnavailable");
                    // Never keep or save a capture from a different match.
                    if (recorder != null && recorder.MatchId.HasValue &&
                        recorder.MatchId != Session.Controller.MatchId)
                    {
                        DisposeRecorder();
                        recorder = null;
                    }
                    return;
                }
                // PvP metadata was captured during MatchStarted. PvE must use
                // actual trusted host enrollment before the first tick.
                if (Session.Controller.Settings.IsPlayerVsAI &&
                    !recorder.TryInitializeParticipants(Session.Host))
                    NoteIssue("ParticipantMetadataUnavailable");
            }
            catch (Exception ex)
            {
                NoteIssue(ex.GetType().Name);
            }
        }

        internal MatchDecisionHostResult Tick(double trustedNowSeconds)
        {
            var result = Session.Tick(trustedNowSeconds);
            CleanupClosedCapture();
            return result;
        }

        private void CleanupClosedCapture()
        {
            if (recorder == null) return;
            try
            {
                if (recorder.HasCaptureProcessingFault)
                    NoteIssue("CaptureProcessingFault");
                if (recorder.IsAttached && (recorder.IsCaptureClosed || recorder.HasCaptureProcessingFault))
                    recorder.TryCleanupCapture();
            }
            catch (Exception ex)
            {
                NoteIssue(ex.GetType().Name);
            }
        }

        // Observation only; actual session pause/resume is owned by the
        // presentation host. No synthetic pause or timing inference.
        internal bool TrySetSessionSuspended(bool suspended)
        {
            try
            {
                return recorder != null && recorder.TrySetGameplaySessionSuspended(Session.Controller, suspended);
            }
            catch (Exception ex)
            {
                NoteIssue(ex.GetType().Name);
                return false;
            }
        }

        // Explicit local persistence, outside the gameplay tick. Storage checks
        // both original capture policy and destination policy.
        internal AnalyticsSaveResult SaveCapture(AnalyticsLocalStorage storage)
        {
            if (GameplayObserverMutationGuard.IsActive)
                return AnalyticsSaveResult.DeferredDuringGameplayPublication;
            if (!Settings.CanPersistNewMatchRecords)
                return AnalyticsSaveResult.Disabled;
            if (storage == null || recorder == null)
                return AnalyticsSaveResult.InvalidCapture;
            try { return storage.SaveRecorderCapture(recorder); }
            catch (Exception ex)
            {
                NoteIssue(ex.GetType().Name);
                return AnalyticsSaveResult.StorageUnavailable;
            }
        }

        public void Dispose()
        {
            // The authoritative controller must publish abort/completion first.
            // A rejected core disposal must retain the live observer for retry.
            Session.Dispose();
            DisposeRecorder();
        }

        private void DisposeRecorder()
        {
            if (recorder == null) return;
            try { recorder.Dispose(); }
            catch (Exception ex) { NoteIssue(ex.GetType().Name); }
        }

        private void NoteIssue(string issue)
        {
            if (CaptureIssue == null) CaptureIssue = issue;
        }
    }
}

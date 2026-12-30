using System;
using System.Linq;
using StrikeKings.Core;

namespace StrikeKings.Analytics
{
    // DA04 balance report is a separate versioned projection, not a new
    // storage format. The shared export result describes transport status,
    // file bytes and matched captures, not an additional statistical sample.
    public sealed class AnalyticsBalanceReportBuilder
    {
        public const int CurrentReportVersion = 2;
        private readonly AnalyticsLocalStorage storage;

        public AnalyticsBalanceReportBuilder(AnalyticsLocalStorage storage)
        {
            this.storage = storage ?? throw new ArgumentNullException(nameof(storage));
        }

        public AnalyticsExportResult Build(AnalyticsExportFormat format,
            AnalyticsRecordQuery query = null, bool skipInvalidRecords = false) =>
            Build(format, query, skipInvalidRecords, AnalyticsExportBuilder.MaximumExportRecords);

        internal AnalyticsExportResult Build(AnalyticsExportFormat format,
            AnalyticsRecordQuery query, bool skipInvalidRecords, int maximumMatchedRecords)
        {
            if (GameplayObserverMutationGuard.IsActive)
                return Failure(AnalyticsExportStatus.DeferredDuringGameplayPublication, format);
            if (!storage.Settings.CanExportLocalRecords)
                return Failure(AnalyticsExportStatus.Disabled, format);
            if (!Enum.IsDefined(typeof(AnalyticsExportFormat), format))
                return Failure(AnalyticsExportStatus.InvalidFormat, format);

            query = query ?? new AnalyticsRecordQuery();
            var analysis = new AnalyticsBalanceAnalyzer(storage).Analyze(query, skipInvalidRecords, maximumMatchedRecords);
            var issues = analysis.Issues.ToArray();
            switch (analysis.Status)
            {
                case AnalyticsBalanceAnalysisStatus.Disabled:
                    return Failure(AnalyticsExportStatus.Disabled, format, issues);
                case AnalyticsBalanceAnalysisStatus.DeferredDuringGameplayPublication:
                    return Failure(AnalyticsExportStatus.DeferredDuringGameplayPublication, format, issues);
                case AnalyticsBalanceAnalysisStatus.DiscoveryIncomplete:
                    return Failure(AnalyticsExportStatus.DiscoveryIncomplete, format, issues);
                case AnalyticsBalanceAnalysisStatus.InvalidStoredRecords:
                    return Failure(AnalyticsExportStatus.InvalidStoredRecords, format, issues);
                case AnalyticsBalanceAnalysisStatus.PayloadTooLarge:
                    return Failure(AnalyticsExportStatus.PayloadTooLarge, format, issues);
                case AnalyticsBalanceAnalysisStatus.Success:
                    break;
                default:
                    return Failure(AnalyticsExportStatus.SerializationFailed, format, issues);
            }

            try
            {
                var files = AnalyticsBalanceReportProjection.Build(analysis, format, query, skipInvalidRecords,
                    AnalyticsExportBuilder.MaximumExportBytes);
                return new AnalyticsExportResult(AnalyticsExportStatus.Success, format,
                    analysis.MatchedRecordCount, files, issues);
            }
            catch (AnalyticsExportBuilder.ExportLimitException)
            {
                return Failure(AnalyticsExportStatus.PayloadTooLarge, format, issues);
            }
            catch (Exception error) when (error is ArgumentException || error is InvalidOperationException ||
                error is OverflowException)
            {
                return Failure(AnalyticsExportStatus.SerializationFailed, format, issues);
            }
        }

        private static AnalyticsExportResult Failure(AnalyticsExportStatus status, AnalyticsExportFormat format,
            AnalyticsDiscoveryIssue[] issues = null) => new AnalyticsExportResult(status, format, 0, null, issues);
    }
}

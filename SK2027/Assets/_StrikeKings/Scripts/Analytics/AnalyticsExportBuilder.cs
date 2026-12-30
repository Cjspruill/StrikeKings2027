using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;
using StrikeKings.Core;

namespace StrikeKings.Analytics
{
    public enum AnalyticsExportFormat { Json, Csv }

    public enum AnalyticsExportStatus
    {
        Success,
        Disabled,
        InvalidFormat,
        DeferredDuringGameplayPublication,
        DiscoveryIncomplete,
        InvalidStoredRecords,
        PayloadTooLarge,
        SerializationFailed
    }

    // Immutable in-memory file, with a fixed exporter-controlled basename.
    // No physical destination path is accepted by the export builder.
    public sealed class AnalyticsExportFile
    {
        public string FileName { get; }
        public string Content { get; }
        public int Utf8ByteCount { get; }

        internal AnalyticsExportFile(string name, string content, int byteCount)
        {
            FileName = name;
            Content = content;
            Utf8ByteCount = byteCount;
        }
    }

    public sealed class AnalyticsExportResult
    {
        public AnalyticsExportStatus Status { get; }
        public AnalyticsExportFormat Format { get; }
        public int ExportVersion => AnalyticsExportBuilder.CurrentExportVersion;
        public int RecordCount { get; }
        public int TotalUtf8Bytes { get; }
        public IReadOnlyList<AnalyticsExportFile> Files { get; }
        public IReadOnlyList<AnalyticsDiscoveryIssue> Issues { get; }

        internal AnalyticsExportResult(AnalyticsExportStatus status, AnalyticsExportFormat format,
            int recordCount, AnalyticsExportFile[] files, AnalyticsDiscoveryIssue[] issues)
        {
            Status = status;
            Format = format;
            RecordCount = recordCount;
            Files = Array.AsReadOnly(files ?? Array.Empty<AnalyticsExportFile>());
            Issues = Array.AsReadOnly(issues ?? Array.Empty<AnalyticsDiscoveryIssue>());
            TotalUtf8Bytes = Files.Sum(x => x.Utf8ByteCount);
        }
    }

    // Export foundation. Only persisted records obtained through DA03
    // discovery can be exported; no arbitrary live capture or raw JSON input.
    // The format version is independent of storage and gameplay schemas.
    // Intentional process-lifetime helpers; no Unity engine dependency.
    // The engine-free analytics assembly cannot reference lifecycle attributes.
#pragma warning disable UAL0010, UAL0013
    public sealed class AnalyticsExportBuilder
    {
        public const int CurrentExportVersion = 1;
        public const int MaximumExportRecords = 10000;
        public const int MaximumExportBytes = 64 * 1024 * 1024;
        internal static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
#pragma warning restore UAL0010, UAL0013

        private readonly AnalyticsLocalStorage storage;

        public AnalyticsExportBuilder(AnalyticsLocalStorage storage)
        {
            this.storage = storage ?? throw new ArgumentNullException(nameof(storage));
        }

        // Strict by default. A trusted host may explicitly allow valid
        // records from a completed scan with bad records; issues are always
        // retained in the result. An incomplete scan never produces files.
        public AnalyticsExportResult Build(AnalyticsExportFormat format,
            AnalyticsRecordQuery query = null, bool skipInvalidRecords = false)
        {
            if (GameplayObserverMutationGuard.IsActive)
                return Failure(AnalyticsExportStatus.DeferredDuringGameplayPublication, format);
            if (!storage.Settings.CanExportLocalRecords)
                return Failure(AnalyticsExportStatus.Disabled, format);
            if (!Enum.IsDefined(typeof(AnalyticsExportFormat), format))
                return Failure(AnalyticsExportStatus.InvalidFormat, format);

            var report = new AnalyticsRecordDiscovery(storage).Discover(query);
            var issues = report.Issues.ToArray();
            if (!report.IsComplete)
                return Failure(AnalyticsExportStatus.DiscoveryIncomplete, format, issues);
            if (issues.Length != 0 && !skipInvalidRecords)
                return Failure(AnalyticsExportStatus.InvalidStoredRecords, format, issues);
            if (report.Records.Count > MaximumExportRecords)
                return Failure(AnalyticsExportStatus.PayloadTooLarge, format, issues);

            try
            {
                // Explicit public wire schema only. Optional redacted timeline is
                // JSON-only; development card traces never enter this exporter.
                var rows = report.Records.Select(x => AnalyticsStorageWire.Envelope.From(x.Capture)).ToArray();
                var files = format == AnalyticsExportFormat.Json
                    ? new[] { BuildJson(rows, report) }
                    : AnalyticsCsvExportProjection.Build(rows, report);
                return new AnalyticsExportResult(AnalyticsExportStatus.Success, format,
                    rows.Length, files, issues);
            }
            catch (Exception error) when (IsOutputLimit(error))
            {
                return Failure(AnalyticsExportStatus.PayloadTooLarge, format, issues);
            }
            catch (Exception error) when (error is SerializationException ||
                error is InvalidDataContractException || error is ArgumentException ||
                error is InvalidOperationException || error is XmlException || error is OverflowException)
            {
                return Failure(AnalyticsExportStatus.SerializationFailed, format, issues);
            }
        }

        private static AnalyticsExportResult Failure(AnalyticsExportStatus status,
            AnalyticsExportFormat format, AnalyticsDiscoveryIssue[] issues = null) =>
            new AnalyticsExportResult(status, format, 0, null, issues);

        [DataContract]
        private sealed class JsonBundle
        {
            [DataMember(Order = 1, IsRequired = true)] public int ExportVersion;
            [DataMember(Order = 2, IsRequired = true)] public int StorageVersion;
            [DataMember(Order = 3, IsRequired = true)] public int RecordCount;
            [DataMember(Order = 4, IsRequired = true)] public int CandidateFileCount;
            [DataMember(Order = 5, IsRequired = true)] public int ValidRecordCount;
            [DataMember(Order = 6, IsRequired = true)] public int DiscoveryIssueCount;
            [DataMember(Order = 7, IsRequired = true)] public bool SkippedInvalidRecords;
            [DataMember(Order = 8, IsRequired = true)] public AnalyticsStorageWire.Envelope[] Records;
        }

        private static AnalyticsExportFile BuildJson(AnalyticsStorageWire.Envelope[] rows, AnalyticsDiscoveryReport report)
        {
            var bundle = new JsonBundle
            {
                ExportVersion = CurrentExportVersion,
                StorageVersion = AnalyticsStorageCodec.CurrentStorageVersion,
                RecordCount = rows.Length,
                CandidateFileCount = report.CandidateFileCount,
                ValidRecordCount = report.ValidRecordCount,
                DiscoveryIssueCount = report.Issues.Count,
                SkippedInvalidRecords = report.Issues.Count != 0,
                Records = rows
            };
            var serializer = new DataContractJsonSerializer(typeof(JsonBundle),
                new DataContractJsonSerializerSettings { MaxItemsInObjectGraph = 1000000 });
            using (var stream = new LimitedStream())
            {
                serializer.WriteObject(stream, bundle);
                if (stream.Length > MaximumExportBytes) throw new ExportLimitException();
                byte[] bytes = stream.ToArray();
                return new AnalyticsExportFile("analytics.json", Utf8.GetString(bytes), bytes.Length);
            }
        }

        internal sealed class ExportLimitException : IOException { }

        private static bool IsOutputLimit(Exception error)
        {
            for (var current = error; current != null; current = current.InnerException)
                if (current is ExportLimitException) return true;
            return false;
        }

        private sealed class LimitedStream : MemoryStream
        {
            public override void Write(byte[] buffer, int offset, int count)
            {
                if (Position + count > MaximumExportBytes) throw new ExportLimitException();
                base.Write(buffer, offset, count);
            }

            public override void WriteByte(byte value)
            {
                if (Position + 1 > MaximumExportBytes) throw new ExportLimitException();
                base.WriteByte(value);
            }

            public override void SetLength(long value)
            {
                if (value > MaximumExportBytes) throw new ExportLimitException();
                base.SetLength(value);
            }
        }
    }
}

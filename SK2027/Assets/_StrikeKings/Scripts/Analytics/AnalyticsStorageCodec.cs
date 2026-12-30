using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;

namespace StrikeKings.Analytics
{
    public enum AnalyticsStoredCaptureKind { Completed, Aborted, Partial }

    // Immutable decoded document. Storage version is independent of the
    // Phase 11.1 completed-match record schema.
    public sealed class AnalyticsStoredCapture
    {
        public int StorageVersion { get; }
        public AnalyticsStoredCaptureKind Kind { get; }
        public AnalyticsCaptureClosure Capture { get; }
        public Guid MatchId => Capture.MatchId;
        public AnalyticsMatchRecord CompletedRecord => Capture.FinalizedMatch?.CompletedRecord;

        internal AnalyticsStoredCapture(int storageVersion, AnalyticsStoredCaptureKind kind,
            AnalyticsCaptureClosure capture)
        {
            StorageVersion = storageVersion;
            Kind = kind;
            Capture = capture;
        }
    }

    // DA03: versioned, storage-only JSON contract. No observer registration,
    // filesystem, export, gameplay command, RNG, Unity object or clock access.
    // Intentional process-lifetime helpers; no Unity engine dependency.
    // The engine-free analytics assembly cannot reference lifecycle attributes.
#pragma warning disable UAL0010, UAL0013
    public static class AnalyticsStorageCodec
    {
        public const int CurrentStorageVersion = 1;
        public const int MaximumPayloadBytes = 16 * 1024 * 1024;
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
#pragma warning restore UAL0010, UAL0013

        internal static AnalyticsStoredCaptureKind Classify(AnalyticsCaptureClosure capture)
        {
            if (capture.FinalizedMatch == null) return AnalyticsStoredCaptureKind.Partial;
            if (capture.FinalizedMatch.IsCompleted) return AnalyticsStoredCaptureKind.Completed;
            if (capture.FinalizedMatch.IsAborted) return AnalyticsStoredCaptureKind.Aborted;
            throw new SerializationException("Nonterminal finalization.");
        }

        private static DataContractJsonSerializer CreateSerializer() =>
            new DataContractJsonSerializer(typeof(AnalyticsStorageWire.Envelope),
                new DataContractJsonSerializerSettings { MaxItemsInObjectGraph = 1000000 });

        // Serialization for new persistence is fail-closed. This is not
        // export authorization and does not grant hidden-hand permissions.
        public static bool TrySerialize(AnalyticsSettings settings, AnalyticsCaptureClosure capture,
            out string json)
        {
            json = null;
            if (settings == null || !settings.CanPersistNewMatchRecords || capture == null)
                return false;
            try
            {
                var envelope = AnalyticsStorageWire.Envelope.From(capture);
                // Validate the same contract on both sides of the boundary.
                envelope.ToCapture();
                using (var stream = new MemoryStream())
                {
                    CreateSerializer().WriteObject(stream, envelope);
                    if (stream.Length > MaximumPayloadBytes) return false;
                    json = Utf8.GetString(stream.ToArray());
                    return true;
                }
            }
            catch (Exception error) when (IsContractError(error))
            {
                return false;
            }
        }

        // Reading an existing local document is independent of collection
        // and new persistence settings. Export remains separately authorized.
        public static bool TryDeserialize(string json, out AnalyticsStoredCapture document)
        {
            document = null;
            if (string.IsNullOrWhiteSpace(json) || json.Length > MaximumPayloadBytes)
                return false;
            try
            {
                if (Utf8.GetByteCount(json) > MaximumPayloadBytes) return false;
                byte[] payload = Utf8.GetBytes(json);
                using (var reader = JsonReaderWriterFactory.CreateJsonReader(payload,
                    new XmlDictionaryReaderQuotas
                    {
                        MaxDepth = 32,
                        MaxStringContentLength = MaximumPayloadBytes,
                        MaxArrayLength = 1000000,
                        MaxBytesPerRead = 4096,
                        MaxNameTableCharCount = 65536
                    }))
                {
                    var envelope = CreateSerializer().ReadObject(reader) as AnalyticsStorageWire.Envelope;
                    if (envelope == null) return false;
                    // Ensure no additional JSON root can be silently accepted.
                    if (reader.MoveToContent() != XmlNodeType.None) return false;
                    var capture = envelope.ToCapture();
                    document = new AnalyticsStoredCapture(envelope.StorageVersion, Classify(capture), capture);
                    return true;
                }
            }
            catch (Exception error) when (IsContractError(error))
            {
                return false;
            }
        }

        private static bool IsContractError(Exception error) =>
            error is SerializationException || error is InvalidDataContractException ||
            error is ArgumentException || error is FormatException || error is OverflowException ||
            error is XmlException || error is InvalidOperationException;
    }
}

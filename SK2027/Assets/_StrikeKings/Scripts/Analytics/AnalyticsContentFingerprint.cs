using StrikeKings.Core;

namespace StrikeKings.Analytics
{
    // Keep the engine-independent Analytics assembly on scalar evidence.
    // Core owns all definition inspection and ScriptableObject type patterns.
    public static class AnalyticsContentFingerprint
    {
        public const string Prefix = GameplayContentFingerprint.Prefix;

        internal sealed class Evidence
        {
            internal string DatabaseRevision { get; }
            internal string CatalogDigest { get; }
            internal string PlayerOneDigest { get; }
            internal string PlayerTwoDigest { get; }
            internal string Fingerprint { get; }

            internal Evidence(string revision, string catalog, string first,
                string second, string fingerprint)
            {
                DatabaseRevision = revision;
                CatalogDigest = catalog;
                PlayerOneDigest = first;
                PlayerTwoDigest = second;
                Fingerprint = fingerprint;
            }
        }

        public static bool TryCreate(MatchSettings settings, out string fingerprint)
            => GameplayContentFingerprint.TryCreate(settings, out fingerprint);

        internal static bool TryRead(MatchSettings settings, out Evidence evidence)
        {
            evidence = null;
            if (!GameplayContentFingerprint.TryRead(settings, out var coreEvidence))
                return false;

            evidence = new Evidence(coreEvidence.DatabaseRevision,
                coreEvidence.CatalogDigest, coreEvidence.PlayerOneDigest,
                coreEvidence.PlayerTwoDigest, coreEvidence.Fingerprint);
            return true;
        }

        internal static bool IsValidRevision(string value)
            => GameplayContentFingerprint.IsValidRevision(value);

        public static bool IsValid(string value)
            => GameplayContentFingerprint.IsValid(value);
    }
}

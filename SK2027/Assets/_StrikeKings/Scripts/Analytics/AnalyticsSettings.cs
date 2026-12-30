namespace StrikeKings.Analytics
{
    // DA06 / V19-V26: immutable policy for observational, local analytics.
    // These are permissions, not actions. No filesystem, network, clock,
    // gameplay objects or gameplay RNG are accessed by this class.
    public sealed class AnalyticsSettings
    {
        public bool CollectionEnabled { get; }
        public bool LocalPersistenceEnabled { get; }
        public bool LocalExportEnabled { get; }

        // A request alone does not authorize access to private hand data.
        public bool DevelopmentHiddenHandDetailsRequested { get; }

        public bool CanPersistNewMatchRecords =>
            CollectionEnabled && LocalPersistenceEnabled;

        // Export may be explicitly enabled for previously saved records
        // without enabling capture or saving new matches.
        public bool CanExportLocalRecords => LocalExportEnabled;

        // Fail closed until the trusted composition root explicitly opts in.
        public AnalyticsSettings(
            bool collectionEnabled = false,
            bool localPersistenceEnabled = false,
            bool localExportEnabled = false,
            bool developmentHiddenHandDetailsRequested = false)
        {
            CollectionEnabled = collectionEnabled;
            LocalPersistenceEnabled = localPersistenceEnabled;
            LocalExportEnabled = localExportEnabled;
            DevelopmentHiddenHandDetailsRequested =
                developmentHiddenHandDetailsRequested;
        }

        // trustedDevelopmentContext must originate from a trusted
        // development-only bootstrap, never a command, player setting,
        // record payload, or unverified host-supplied flag.
        // Normal gameplay must always supply false.
        public bool CanCaptureHiddenHandDetails(bool trustedDevelopmentContext)
        {
            return CollectionEnabled &&
                   DevelopmentHiddenHandDetailsRequested &&
                   trustedDevelopmentContext;
        }

        public bool CanPersistHiddenHandDetails(bool trustedDevelopmentContext)
        {
            return CanPersistNewMatchRecords &&
                   CanCaptureHiddenHandDetails(trustedDevelopmentContext);
        }

        // The exporter must validate record provenance independently of
        // caller-supplied data. Unverified/normal records never qualify.
        // A disabled collection policy may still export prior development
        // records if all export and private-detail permissions are present.
        public bool CanExportHiddenHandDetails(
            bool trustedDevelopmentContext,
            bool recordHasTrustedDevelopmentProvenance)
        {
            return CanExportLocalRecords &&
                   DevelopmentHiddenHandDetailsRequested &&
                   trustedDevelopmentContext &&
                   recordHasTrustedDevelopmentProvenance;
        }
    }
}

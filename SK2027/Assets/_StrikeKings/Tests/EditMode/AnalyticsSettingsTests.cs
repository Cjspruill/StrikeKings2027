using NUnit.Framework;
using StrikeKings.Analytics;

public class AnalyticsSettingsTests
{
    [Test]
    public void Constructor_DefaultPolicyFailsClosed()
    {
        var settings = new AnalyticsSettings();

        Assert.That(settings.CollectionEnabled, Is.False);
        Assert.That(settings.LocalPersistenceEnabled, Is.False);
        Assert.That(settings.LocalExportEnabled, Is.False);
        Assert.That(settings.DevelopmentHiddenHandDetailsRequested, Is.False);
        Assert.That(settings.CanPersistNewMatchRecords, Is.False);
        Assert.That(settings.CanExportLocalRecords, Is.False);
        Assert.That(settings.CanCaptureHiddenHandDetails(true), Is.False);
        Assert.That(settings.CanPersistHiddenHandDetails(true), Is.False);
        Assert.That(settings.CanExportHiddenHandDetails(true, true), Is.False);
    }

    [Test]
    public void Constructor_StoresIndependentImmutablePermissions()
    {
        var settings = new AnalyticsSettings(
            collectionEnabled: true,
            localPersistenceEnabled: false,
            localExportEnabled: true,
            developmentHiddenHandDetailsRequested: true);

        Assert.That(settings.CollectionEnabled, Is.True);
        Assert.That(settings.LocalPersistenceEnabled, Is.False);
        Assert.That(settings.LocalExportEnabled, Is.True);
        Assert.That(settings.DevelopmentHiddenHandDetailsRequested, Is.True);

        Assert.That(typeof(AnalyticsSettings).GetProperty(
            nameof(AnalyticsSettings.CollectionEnabled)).CanWrite, Is.False);
        Assert.That(typeof(AnalyticsSettings).GetProperty(
            nameof(AnalyticsSettings.LocalPersistenceEnabled)).CanWrite, Is.False);
        Assert.That(typeof(AnalyticsSettings).GetProperty(
            nameof(AnalyticsSettings.LocalExportEnabled)).CanWrite, Is.False);
        Assert.That(typeof(AnalyticsSettings).GetProperty(
            nameof(AnalyticsSettings.DevelopmentHiddenHandDetailsRequested)).CanWrite,
            Is.False);
    }

    // All 32 combinations, including release contexts even when the
    // caller requests private detail and every local capability.
    [Test]
    [Combinatorial]
    public void CaptureAndPersistence_RequireApplicablePermissions(
        [Values(false, true)] bool collection,
        [Values(false, true)] bool persistence,
        [Values(false, true)] bool export,
        [Values(false, true)] bool requestHidden,
        [Values(false, true)] bool trustedDevelopment)
    {
        var settings = new AnalyticsSettings(
            collection, persistence, export, requestHidden);

        Assert.That(settings.CollectionEnabled, Is.EqualTo(collection));
        Assert.That(settings.CanPersistNewMatchRecords,
            Is.EqualTo(collection && persistence));
        Assert.That(settings.CanExportLocalRecords, Is.EqualTo(export));
        Assert.That(settings.CanCaptureHiddenHandDetails(trustedDevelopment),
            Is.EqualTo(collection && requestHidden && trustedDevelopment));
        Assert.That(settings.CanPersistHiddenHandDetails(trustedDevelopment),
            Is.EqualTo(collection && persistence && requestHidden && trustedDevelopment));
    }

    // All 32 combinations: existing-record export is independent of
    // new collection and requires actual trusted development provenance.
    [Test]
    [Combinatorial]
    public void HiddenExport_RequiresExplicitPermissionAndTrustedProvenance(
        [Values(false, true)] bool collection,
        [Values(false, true)] bool export,
        [Values(false, true)] bool requestHidden,
        [Values(false, true)] bool trustedDevelopment,
        [Values(false, true)] bool trustedRecord)
    {
        var settings = new AnalyticsSettings(
            collectionEnabled: collection,
            localExportEnabled: export,
            developmentHiddenHandDetailsRequested: requestHidden);

        Assert.That(settings.CanExportLocalRecords, Is.EqualTo(export));
        Assert.That(settings.CanExportHiddenHandDetails(
                trustedDevelopment, trustedRecord),
            Is.EqualTo(export && requestHidden && trustedDevelopment && trustedRecord));
    }
}

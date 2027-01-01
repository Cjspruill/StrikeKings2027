#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using StrikeKings.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class PhysicalPublicBoardZonesPlayModeTests
{
    [UnityTest]
    public IEnumerator ActivePublicPreview_AutomaticallyReconcilesAndClearsOnDisable()
    {
        var root = new GameObject("Public board play test");
        var layout = TabletopPreviewMenu.CreateHierarchy();
        var template = PhysicalCardPreviewMenu.CreateHierarchy();
        try
        {
            var host = root.AddComponent<ReleaseMatchSceneHost>();
            var driver = root.AddComponent<PresentationLifecycleDriver>();
            var view = layout.gameObject.AddComponent<PhysicalEnergyBoardView>();
            Assert.That(view.TryConfigure(driver, layout, template), Is.True);
            view.SetRenderPublicZones(true);
            var content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(
                "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset");
            Assert.That(content, Is.Not.Null);
            var options = new ReleaseSceneLaunchOptions(MatchMode.LocalPlayerVsPlayer,
                MatchInputScheme.SharedKeyboardMouse, AIDifficulty.None, 123,
                "fighter_abraxas", "fighter_bones");
            Assert.That(host.TryStartMatch(content, options), Is.True, host.LastError);
            for (int i = 0; i < 8 && !view.PublicZonesCurrent; i++) yield return null;
            Assert.That(view.PublicZonesCurrent, Is.True);
            Assert.That(view.AppliedFrame, Is.SameAs(driver.CurrentFrame));
            Assert.That(view.TryGetPublicZoneCard(TabletopAnchorRole.SeatOneFighter, 0, out var fighter), Is.True);
            Assert.That(fighter.Face, Is.EqualTo(PhysicalCardFace.CatalogFace));
            Assert.That(view.TryGetPublicZoneCount(TabletopAnchorRole.SeatOneHand, out var handCount), Is.True);
            Assert.That(handCount, Is.EqualTo(view.AppliedFrame.Board.PlayerOne.PublicState.HandCount));
            Assert.That(driver.OwnsInput, Is.False);
            view.enabled = false;
            Assert.That(view.PublicZonesCurrent, Is.False);
            Assert.That(view.PublicZoneVisualCount, Is.Zero);
            Assert.That(fighter.gameObject.activeSelf, Is.False);
            Assert.That(host.HasSession, Is.True);
            yield return null;
            view.enabled = true;
            for (int i = 0; i < 8 && !view.PublicZonesCurrent; i++) yield return null;
            Assert.That(view.PublicZonesCurrent, Is.True);
            Assert.That(view.TryGetPublicZoneCard(TabletopAnchorRole.SeatOneFighter, 0, out _), Is.True);
            Assert.That(host.TryStopMatch(), Is.True, host.LastError);
            yield return null;
            Assert.That(view.PublicZonesCurrent, Is.False);
            Assert.That(view.PublicZoneVisualCount, Is.Zero);
        }
        finally
        {
            Object.Destroy(root);
            Object.Destroy(layout.gameObject);
            Object.Destroy(template.gameObject);
        }
        yield return null;
    }
}
#endif

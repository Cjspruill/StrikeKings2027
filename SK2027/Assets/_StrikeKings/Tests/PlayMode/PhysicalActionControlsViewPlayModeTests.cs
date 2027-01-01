#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using StrikeKings.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class PhysicalActionControlsViewPlayModeTests
{
    [UnityTest]
    public IEnumerator PhysicalActionControls_PassivePreviewRemainsHiddenAcrossCameraCut()
    {
        var root = new GameObject("Private preview play test");
        var layout = TabletopPreviewMenu.CreateHierarchy();
        var template = PhysicalCardPreviewMenu.CreateHierarchy();
        try
        {
            var host = root.AddComponent<ReleaseMatchSceneHost>();
            var driver = root.AddComponent<PresentationLifecycleDriver>();
            var view = layout.gameObject.AddComponent<PhysicalEnergyBoardView>();
            Assert.That(view.TryConfigure(driver, layout, template), Is.True);
            view.SetRenderPublicZones(true);
            view.SetRenderAuthorizedPrivateHand(true);
            var interaction = layout.gameObject.AddComponent<PhysicalHandInteractionView>();
            var combat = layout.gameObject.AddComponent<PhysicalCombatActionView>();
            var controls = layout.gameObject.AddComponent<PhysicalActionControlsView>();
            var content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(
                "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset");
            Assert.That(content, Is.Not.Null);
            var options = new ReleaseSceneLaunchOptions(MatchMode.LocalPlayerVsPlayer,
                MatchInputScheme.SharedKeyboardMouse, AIDifficulty.None, 123,
                "fighter_abraxas", "fighter_bones");
            Assert.That(host.TryStartMatch(content, options), Is.True, host.LastError);
            for (int i = 0; i < 8 && !view.PublicZonesCurrent; i++) yield return null;
            Assert.That(view.PublicZonesCurrent, Is.True);
            Assert.That(view.PrivateHandCurrent, Is.False);
            Assert.That(driver.OwnsInput, Is.False);
            Assert.That(interaction.CurrentDecision, Is.Null);
            Assert.That(combat.CurrentBinding, Is.Null);
            Assert.That(controls.CurrentDecision, Is.Null);
            Assert.That(controls.Controls, Is.Empty);
            Assert.That(controls.ScreenCanvas, Is.Null);
            Assert.That(combat.OrderedCardIds, Is.Empty);
            Assert.That(layout.TryApplyCameraPose(TabletopCameraPose.SeatTwo), Is.True);
            yield return null;
            yield return null;
            Assert.That(view.PublicZonesCurrent, Is.True);
            Assert.That(view.PrivateHandVisualCount, Is.Zero);
            Assert.That(combat.CurrentBinding, Is.Null);
            Assert.That(controls.CurrentDecision, Is.Null);
            Assert.That(controls.Controls, Is.Empty);
            Assert.That(controls.ScreenCanvas, Is.Null);
            Assert.That(layout.TryGetAnchor(TabletopAnchorRole.Combat, out var anchor), Is.True);
            Assert.That(anchor.GetComponentsInChildren<PhysicalCardView>(true), Is.Empty);
            Assert.That(view.TryGetPublicZoneCount(TabletopAnchorRole.SeatTwoHand, out var count), Is.True);
            for (int i = 0; i < count; i++)
            {
                Assert.That(view.TryGetPublicZoneCard(TabletopAnchorRole.SeatTwoHand, i, out var card), Is.True);
                Assert.That(card.Face, Is.EqualTo(PhysicalCardFace.Concealed));
                Assert.That(card.RuntimeIdentity(card.CurrentBinding), Is.Null);
                Assert.That(card.HandHitTargetEnabled, Is.False);
                Assert.That(card.GetComponent<ReleasePointerControl>(), Is.Null);
            }
            Assert.That(host.TryStopMatch(), Is.True, host.LastError);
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

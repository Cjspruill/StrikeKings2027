#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using StrikeKings.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class TabletopFighterBinderViewPlayModeTests
{
    [UnityTest]
    public IEnumerator BinderFollowsSetupAndHomeWithoutStartingMatch()
    {
        var root = new GameObject("Continuous tabletop front-end test");
        var layout = TabletopPreviewMenu.CreateHierarchy();
        var template = PhysicalCardPreviewMenu.CreateHierarchy();
        try
        {
            var host = root.AddComponent<ReleaseMatchSceneHost>();
            var driver = root.AddComponent<PresentationLifecycleDriver>();
            var board = layout.gameObject.AddComponent<PhysicalEnergyBoardView>();
            Assert.That(board.TryConfigure(driver, layout, template), Is.True);
            board.SetRenderPublicZones(true);
            var composition = layout.gameObject.AddComponent<TabletopFrontEndComposition>();
            var content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(
                "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset");
            Assert.That(content, Is.Not.Null);
            Assert.That(composition.TryConfigureContent(content), Is.True);
            var binder = layout.gameObject.AddComponent<TabletopFighterBinderView>();
            Assert.That(binder.TryConfigureCardPrefab(template), Is.True);
            // Prevent the host's normal Start auto-launch independently of the
            // strict composition. This is the same inspector field as in preview.
            var serialized = new SerializedObject(host);
            serialized.FindProperty("startOnStart").boolValue = false;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            Assert.That(driver.TryClaimInput(), Is.True);
            for (int i = 0; i < 8 && composition.CurrentBinding == null; i++) yield return null;
            Assert.That(composition.CurrentBinding, Is.Not.Null);
            Assert.That(composition.CurrentBinding.State.Screen, Is.EqualTo(ReleaseFrontEndScreen.Home));
            Assert.That(host.HasSession, Is.False);
            Assert.That(composition.TryOpenSetup(composition.CurrentBinding), Is.True);
            Assert.That(layout.IsCameraAtPose(TabletopCameraPose.Binder), Is.True);
            for (int i = 0; i < 8 && binder.CurrentPage == null; i++) yield return null;
            Assert.That(binder.CurrentPage, Is.Not.Null);
            Assert.That(binder.PocketCount, Is.EqualTo(9));
            Assert.That(binder.CardCount, Is.EqualTo(8));
            Assert.That(binder.PageCanvas, Is.Not.Null);
            Assert.That(composition.CurrentBinding.CanLaunch, Is.False);
            Assert.That(host.HasSession, Is.False);
            Assert.That(composition.TryBackHome(composition.CurrentBinding), Is.True);
            yield return null;
            yield return null;
            Assert.That(binder.CurrentPage, Is.Null);
            Assert.That(binder.BookRoot, Is.Null);
            Assert.That(binder.PageCanvas, Is.Null);
            Assert.That(host.HasSession, Is.False);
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

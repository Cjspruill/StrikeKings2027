#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using StrikeKings.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

public sealed class TabletopFrontEndMenuViewPlayModeTests
{
    [UnityTest]
    public IEnumerator HomeSetupAndBackUseOneTabletopWithoutStartingMatch()
    {
        var root = new GameObject("Tabletop menu play test");
        var layout = TabletopPreviewMenu.CreateHierarchy();
        var template = PhysicalCardPreviewMenu.CreateHierarchy();
        var mouse = InputSystem.AddDevice<Mouse>();
        try
        {
            var host = root.AddComponent<ReleaseMatchSceneHost>();
            var driver = root.AddComponent<PresentationLifecycleDriver>();
            var board = layout.gameObject.AddComponent<PhysicalEnergyBoardView>();
            Assert.That(board.TryConfigure(driver, layout, template), Is.True);
            board.SetRenderPublicZones(true);
            var composition = layout.gameObject.AddComponent<TabletopFrontEndComposition>();
            var menu = layout.gameObject.AddComponent<TabletopFrontEndMenuView>();
            var content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(
                "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset");
            Assert.That(content, Is.Not.Null);
            Assert.That(composition.TryConfigureContent(content), Is.True);
            var serialized = new SerializedObject(host);
            serialized.FindProperty("startOnStart").boolValue = false;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            Assert.That(driver.TryClaimInput(), Is.True);
            for (int i = 0; i < 8 && menu.CurrentBinding == null; i++) yield return null;
            Assert.That(menu.CurrentBinding, Is.Not.Null);
            Assert.That(menu.CurrentBinding.State.Screen, Is.EqualTo(ReleaseFrontEndScreen.Home));
            var oldPlay = menu.Controls[0];
            Assert.That(menu.TryInvoke(oldPlay, 1, mouse), Is.True);
            Assert.That(menu.CurrentBinding.State.Screen, Is.EqualTo(ReleaseFrontEndScreen.Setup));
            Assert.That(layout.IsCameraAtPose(TabletopCameraPose.Binder), Is.True);
            Assert.That(host.HasSession, Is.False);
            TabletopMenuControl back = null, launch = null;
            foreach (var c in menu.Controls)
            {
                if (c.Kind == TabletopMenuKind.BackHome) back = c;
                if (c.Kind == TabletopMenuKind.Launch) launch = c;
            }
            Assert.That(launch, Is.Not.Null);
            Assert.That(launch.Available, Is.False);
            Assert.That(menu.TryInvoke(launch, 1, mouse), Is.False);
            Assert.That(menu.TryInvoke(back, 1, mouse), Is.True);
            yield return null;
            Assert.That(menu.CurrentBinding.State.Screen, Is.EqualTo(ReleaseFrontEndScreen.Home));
            Assert.That(layout.IsCameraAtPose(TabletopCameraPose.Home), Is.True);
            Assert.That(host.HasSession, Is.False);
            Assert.That(menu.TryInvoke(oldPlay, 1, mouse), Is.False);
        }
        finally
        {
            Object.Destroy(root);
            Object.Destroy(layout.gameObject);
            Object.Destroy(template.gameObject);
            if (mouse.added) InputSystem.RemoveDevice(mouse);
        }
        yield return null;
    }
}
#endif

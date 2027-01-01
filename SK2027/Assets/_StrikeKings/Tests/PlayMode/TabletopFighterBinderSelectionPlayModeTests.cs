#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using StrikeKings.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.InputSystem;

public sealed class TabletopFighterBinderSelectionPlayModeTests
{
    [UnityTest]
    public IEnumerator TwoConfirmedPhysicalSelectionsLaunchExistingMatch()
    {
        var root = new GameObject("Continuous tabletop front-end test");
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
            var content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(
                "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset");
            Assert.That(content, Is.Not.Null);
            Assert.That(composition.TryConfigureContent(content), Is.True);
            var binder = layout.gameObject.AddComponent<TabletopFighterBinderView>();
            Assert.That(binder.TryConfigureCardPrefab(template), Is.True);
            var menu = layout.gameObject.AddComponent<TabletopFrontEndMenuView>();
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
            string[] ids = new string[2];
            for (int seat = 0; seat < 2; seat++)
            {
                Assert.That(menu.RefreshNow(), Is.True);
                var kind = seat == 0 ? TabletopMenuKind.ChooseFirstFighter : TabletopMenuKind.ChooseSecondFighter;
                TabletopMenuControl choose = null;
                foreach (var control in menu.Controls) if (control.Kind == kind) choose = control;
                Assert.That(choose, Is.Not.Null);
                Assert.That(menu.TryInvoke(choose, 1, mouse), Is.True);
                var selected = binder.CurrentSelection;
                Assert.That(selected.Seat, Is.EqualTo(seat));
                Assert.That(binder.TrySelectSlot(selected, seat + 2, mouse), Is.True);
                var candidate = binder.CurrentCandidate;
                ids[seat] = candidate.FighterId;
                yield return null;
                Assert.That(host.HasSession, Is.False);
                Assert.That(binder.TryConfirmSelection(selected, candidate, mouse), Is.True);
                yield return null;
                Assert.That(binder.SelectionCanvas, Is.Null);
            }
            Assert.That(composition.CurrentBinding.CanLaunch, Is.True);
            Assert.That(menu.RefreshNow(), Is.True);
            TabletopMenuControl launch = null;
            foreach (var control in menu.Controls) if (control.Kind == TabletopMenuKind.Launch) launch = control;
            Assert.That(launch, Is.Not.Null);
            Assert.That(menu.TryInvoke(launch, 1, mouse), Is.True, host.LastError);
            for (int i = 0; i < 8 && board.AppliedFrame == null; i++) yield return null;
            Assert.That(host.HasSession, Is.True);
            Assert.That(binder.CurrentPage, Is.Null);
            Assert.That(binder.BookRoot, Is.Null);
            Assert.That(binder.SelectionCanvas, Is.Null);
            var frame = driver.RefreshNow();
            Assert.That(frame.Board.PlayerOne.PublicState.FighterId, Is.EqualTo(ids[0]));
            Assert.That(frame.Board.PlayerTwo.PublicState.FighterId, Is.EqualTo(ids[1]));
        }
        finally
        {
            InputSystem.RemoveDevice(mouse);
            Object.Destroy(root);
            Object.Destroy(layout.gameObject);
            Object.Destroy(template.gameObject);
        }
        yield return null;
    }

    [UnityTest]
    public IEnumerator RuntimeDisableRetiresMenuSelectionAndBinderPage()
    {
        var root = new GameObject("Continuous tabletop front-end test");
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
            var content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(
                "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset");
            Assert.That(content, Is.Not.Null);
            Assert.That(composition.TryConfigureContent(content), Is.True);
            var binder = layout.gameObject.AddComponent<TabletopFighterBinderView>();
            Assert.That(binder.TryConfigureCardPrefab(template), Is.True);
            var menu = layout.gameObject.AddComponent<TabletopFrontEndMenuView>();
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
            Assert.That(menu.RefreshNow(), Is.True);
            TabletopMenuControl choose = null;
            foreach (var control in menu.Controls)
                if (control.Kind == TabletopMenuKind.ChooseFirstFighter) choose = control;
            Assert.That(choose, Is.Not.Null);
            Assert.That(menu.TryInvoke(choose, 1, mouse), Is.True);
            var selected = binder.CurrentSelection;
            Assert.That(binder.TrySelectSlot(selected, 1, mouse), Is.True);
            var chosen = binder.CurrentCandidate;
            Assert.That(binder.TryGetPocket(selected.Page, 1, out var pocket), Is.True);
            var firstPage = binder.CurrentPage;

            // Unlike the Edit Mode harness, runtime behaviours receive
            // Unity lifecycle callbacks for real component enabled changes.
            menu.enabled = false;
            Assert.That(binder.CurrentSelection, Is.Null);
            Assert.That(binder.SelectionCanvas, Is.Null);
            Assert.That(pocket.GetComponent<BoxCollider>().enabled, Is.False);
            Assert.That(binder.TryConfirmSelection(selected, chosen, mouse), Is.False);
            menu.enabled = true;
            Assert.That(menu.RefreshNow(), Is.True);

            binder.enabled = false;
            Assert.That(binder.CurrentPage, Is.Null);
            Assert.That(binder.PageCanvas, Is.Null);
            binder.enabled = true;
            Assert.That(binder.RefreshNow(), Is.True);
            Assert.That(binder.CurrentPage, Is.Not.SameAs(firstPage));
            Assert.That(host.HasSession, Is.False);
            yield return null;
        }
        finally
        {
            InputSystem.RemoveDevice(mouse);
            Object.Destroy(root);
            Object.Destroy(layout.gameObject);
            Object.Destroy(template.gameObject);
        }
        yield return null;
    }
}
#endif

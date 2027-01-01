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

public sealed class TabletopMatchEntryHandoffPlayModeTests
{
    [UnityTest]
    public IEnumerator ConfirmedLaunchAndRematchRetireOutgoingViewsBeforeCameraCut()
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
            var result = layout.gameObject.AddComponent<PhysicalMatchResultView>();
            var navigation = layout.gameObject.AddComponent<PhysicalResultNavigationView>();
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
            var book = binder.BookRoot;
            var setupCanvas = menu.ScreenCanvas;
            int cuts = 0;
            System.Action onLaunchCut = () =>
            {
                cuts++;
                Assert.That(book == null || !book.gameObject.activeSelf, Is.True);
                Assert.That(setupCanvas == null || !setupCanvas.gameObject.activeSelf, Is.True);
                Assert.That(board.PrivateHandCurrent, Is.False);
            };
            layout.CameraPoseChanging += onLaunchCut;
            Assert.That(menu.TryInvoke(launch, 1, mouse), Is.True, host.LastError);
            layout.CameraPoseChanging -= onLaunchCut;
            Assert.That(cuts, Is.EqualTo(1));
            var match = composition.CurrentBinding;
            Assert.That(composition.TryGetMatchEntryFrame(match, out _), Is.False);
            for (int i = 0; i < 8 && !composition.TryGetMatchEntryFrame(match, out _); i++) yield return null;
            Assert.That(composition.TryGetMatchEntryFrame(match, out var applied), Is.True);
            Assert.That(applied.Board.PlayerOne.PublicState.FighterId, Is.EqualTo(ids[0]));
            Assert.That(applied.Board.PlayerTwo.PublicState.FighterId, Is.EqualTo(ids[1]));
            Assert.That(binder.BookRoot, Is.Null);
            Assert.That(menu.ScreenCanvas, Is.Null);

            Assert.That(host.TryStopMatch(), Is.True, host.LastError);
            for (int i = 0; i < 8 && navigation.CurrentBinding == null; i++) yield return null;
            Assert.That(navigation.CurrentBinding, Is.Not.Null);
            var oldResult = result.ScreenCanvas;
            var oldNavigation = navigation.ScreenCanvas;
            var oldId = host.LastResult.MatchId;
            PhysicalResultNavigationControl rematch = null;
            foreach (var control in navigation.Controls)
                if (control.Kind == PhysicalResultNavigationKind.Rematch) rematch = control;
            Assert.That(rematch, Is.Not.Null);
            System.Action onRematchCut = () =>
            {
                cuts++;
                Assert.That(oldResult == null || !oldResult.gameObject.activeSelf, Is.True);
                Assert.That(oldNavigation == null || !oldNavigation.gameObject.activeSelf, Is.True);
            };
            layout.CameraPoseChanging += onRematchCut;
            Assert.That(navigation.TryInvoke(rematch, mouse), Is.True, host.LastError);
            layout.CameraPoseChanging -= onRematchCut;
            Assert.That(cuts, Is.EqualTo(2));
            Assert.That(host.MatchId, Is.Not.EqualTo(oldId));
            Assert.That(composition.TryGetMatchEntryFrame(match, out _), Is.False);
            var newMatch = composition.CurrentBinding;
            for (int i = 0; i < 8 && !composition.TryGetMatchEntryFrame(newMatch, out _); i++) yield return null;
            Assert.That(composition.TryGetMatchEntryFrame(newMatch, out var newFrame), Is.True);
            Assert.That(newFrame.Board.PlayerOne.PublicState.FighterId, Is.EqualTo(ids[0]));
            Assert.That(newFrame.Board.PlayerTwo.PublicState.FighterId, Is.EqualTo(ids[1]));
            Assert.That(result.ScreenCanvas, Is.Null);
            Assert.That(navigation.ScreenCanvas, Is.Null);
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

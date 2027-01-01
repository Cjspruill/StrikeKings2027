#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using StrikeKings.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class TabletopFrontEndCompositionPlayModeTests
{
    [UnityTest]
    public IEnumerator OwnedCompositionCreatesHomeAndLaunchesOnlyAfterTwoConfirmations()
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
            for (int seat = 0; seat < 2; seat++)
            {
                var state = composition.CurrentBinding;
                string id = seat == 0 ? state.State.Setup.PlayerOneFighterId :
                    state.State.Setup.PlayerTwoFighterId;
                var token = composition.BindFighterSeat(state, seat);
                Assert.That(composition.TryConfirmFighter(state, token, seat, id), Is.True);
                Assert.That(host.HasSession, Is.False);
            }
            Assert.That(composition.TryLaunch(composition.CurrentBinding), Is.True, host.LastError);
            for (int i = 0; i < 8 && board.AppliedFrame == null; i++) yield return null;
            Assert.That(host.HasSession, Is.True);
            Assert.That(composition.CurrentBinding.State.MatchId, Is.EqualTo(host.MatchId));
            Assert.That(board.AppliedFrame, Is.Not.Null);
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

#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using StrikeKings.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class PhysicalMatchProgressViewPlayModeTests
{
    [UnityTest]
    public IEnumerator PassiveProgressTracksCurrentFrameAndRemainsNoninteractive()
    {
        var root = new GameObject("Energy consumer play test");
        var layout = TabletopPreviewMenu.CreateHierarchy();
        var template = PhysicalCardPreviewMenu.CreateHierarchy();
        try
        {
            var host = root.AddComponent<ReleaseMatchSceneHost>();
            var driver = root.AddComponent<PresentationLifecycleDriver>();
            var view = layout.gameObject.AddComponent<PhysicalEnergyBoardView>();
            Assert.That(view.TryConfigure(driver, layout, template), Is.True);
            view.SetRenderPublicZones(true);
            var status = layout.gameObject.AddComponent<PhysicalMatchProgressView>();
            var content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(
                "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset");
            Assert.That(content, Is.Not.Null);
            var options = new ReleaseSceneLaunchOptions(MatchMode.LocalPlayerVsPlayer,
                MatchInputScheme.SharedKeyboardMouse, AIDifficulty.None, 123,
                "fighter_abraxas", "fighter_bones");
            Assert.That(host.TryStartMatch(content, options), Is.True, host.LastError);
            for (int i = 0; i < 8 && status.AppliedFrame == null; i++) yield return null;
            var frame = view.AppliedFrame;
            Assert.That(frame, Is.Not.Null);
            Assert.That(frame, Is.SameAs(driver.CurrentFrame));
            Assert.That(status.AppliedFrame, Is.SameAs(frame));
            Assert.That(status.CurrentProgress.RoundNumber, Is.EqualTo(frame.Board.RoundNumber));
            Assert.That(status.CurrentProgress.TurnNumber, Is.EqualTo(frame.Board.TurnNumber));
            Assert.That(status.ScreenCanvas, Is.Not.Null);
            Assert.That(status.ScreenCanvas.GetComponent<CanvasGroup>().blocksRaycasts, Is.False);
            Assert.That(view.RenderedCardCount, Is.EqualTo(frame.Board.PlayerOne.AvailableEnergy +
                frame.Board.PlayerTwo.AvailableEnergy + frame.Board.PlayerOne.ObservedDiscardEnergyCards.Count +
                frame.Board.PlayerTwo.ObservedDiscardEnergyCards.Count));
            Assert.That(driver.OwnsInput, Is.False);
            view.enabled = false;
            Assert.That(view.RenderedCardCount, Is.Zero);
            Assert.That(view.AppliedFrame, Is.Null);
            Assert.That(status.AppliedFrame, Is.Null);
            Assert.That(status.CurrentProgress, Is.Null);
            Assert.That(host.HasSession, Is.True);
            yield return null;
            view.enabled = true;
            for (int i = 0; i < 8 && status.AppliedFrame == null; i++) yield return null;
            Assert.That(view.AppliedFrame, Is.Not.Null);
            Assert.That(view.AppliedFrame, Is.SameAs(driver.CurrentFrame));
            Assert.That(status.AppliedFrame, Is.SameAs(view.AppliedFrame));
            Assert.That(host.TryStopMatch(), Is.True, host.LastError);
            yield return null;
            Assert.That(view.AppliedFrame, Is.Null);
            Assert.That(status.AppliedFrame, Is.Null);
            Assert.That(status.CurrentProgress, Is.Null);
            Assert.That(view.RenderedCardCount, Is.Zero);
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

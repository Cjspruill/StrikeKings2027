#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using StrikeKings.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class PhysicalDicePresentationPlayModeTests
{
    [UnityTest]
    public IEnumerator FreshMatchAndRematchHaveNoHistoricalDice()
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
            var resolution = layout.gameObject.AddComponent<PhysicalActionResolutionView>();
            var content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(
                "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset");
            Assert.That(content, Is.Not.Null);
            var options = new ReleaseSceneLaunchOptions(MatchMode.LocalPlayerVsPlayer,
                MatchInputScheme.SharedKeyboardMouse, AIDifficulty.None, 123,
                "fighter_abraxas", "fighter_bones");
            Assert.That(host.TryStartMatch(content, options), Is.True, host.LastError);
            for (int i = 0; i < 8 && resolution.AppliedFrame == null; i++) yield return null;
            var frame = view.AppliedFrame;
            Assert.That(frame, Is.Not.Null);
            Assert.That(frame, Is.SameAs(driver.CurrentFrame));
            Assert.That(resolution.AppliedFrame, Is.SameAs(frame));
            Assert.That(resolution.VisibleDiceCount, Is.Zero);
            Assert.That(layout.TryGetAnchor(TabletopAnchorRole.Dice, out var dice), Is.True);
            Assert.That(dice.Find("Physical Dice Outcome"), Is.Null);
            Assert.That(view.RenderedCardCount, Is.EqualTo(frame.Board.PlayerOne.AvailableEnergy +
                frame.Board.PlayerTwo.AvailableEnergy + frame.Board.PlayerOne.ObservedDiscardEnergyCards.Count +
                frame.Board.PlayerTwo.ObservedDiscardEnergyCards.Count));
            Assert.That(driver.OwnsInput, Is.False);
            view.enabled = false;
            Assert.That(view.RenderedCardCount, Is.Zero);
            Assert.That(view.AppliedFrame, Is.Null);
            Assert.That(resolution.AppliedFrame, Is.Null);
            Assert.That(host.HasSession, Is.True);
            yield return null;
            view.enabled = true;
            for (int i = 0; i < 8 && resolution.AppliedFrame == null; i++) yield return null;
            Assert.That(view.AppliedFrame, Is.Not.Null);
            Assert.That(view.AppliedFrame, Is.SameAs(driver.CurrentFrame));
            Assert.That(resolution.AppliedFrame, Is.SameAs(view.AppliedFrame));
            Assert.That(host.TryStopMatch(), Is.True, host.LastError);
            yield return null;
            Assert.That(view.AppliedFrame, Is.Null);
            Assert.That(resolution.AppliedFrame, Is.Null);
            Assert.That(view.RenderedCardCount, Is.Zero);
            Assert.That(resolution.VisibleDiceCount, Is.Zero);
            Assert.That(host.TryStartMatch(content, options), Is.True, host.LastError);
            for (int i = 0; i < 8 && resolution.AppliedFrame == null; i++) yield return null;
            Assert.That(resolution.AppliedFrame, Is.Not.Null);
            Assert.That(resolution.VisibleDiceCount, Is.Zero);
            Assert.That(dice.Find("Physical Dice Outcome"), Is.Null);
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

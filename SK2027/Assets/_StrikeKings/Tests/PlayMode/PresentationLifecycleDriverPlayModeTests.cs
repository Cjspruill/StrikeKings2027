#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using StrikeKings.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class PresentationLifecycleDriverPlayModeTests
{
    [UnityTest]
    public IEnumerator PassiveDriver_LateUpdateRebindsAndDisableDoesNotStopHost()
    {
        var content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(
            "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset");
        Assert.That(content, Is.Not.Null);
        var root = new GameObject("Presentation lifecycle Play Mode");
        try
        {
            var host = root.AddComponent<ReleaseMatchSceneHost>();
            var driver = root.AddComponent<PresentationLifecycleDriver>();
            var options = new ReleaseSceneLaunchOptions(MatchMode.LocalPlayerVsPlayer,
                MatchInputScheme.SharedKeyboardMouse, AIDifficulty.None, 123,
                "fighter_abraxas", "fighter_bones");
            // Start synchronously before Unity calls the host's Start.
            Assert.That(host.TryStartMatch(content, options), Is.True, host.LastError);
            for (int i = 0; i < 8 && driver.CurrentFrame == null; i++) yield return null;
            var first = driver.CurrentFrame;
            Assert.That(first, Is.Not.Null);
            Assert.That(first.Board.MatchId, Is.EqualTo(host.MatchId.Value));
            Assert.That(driver.OwnsInput, Is.False);

            driver.enabled = false;
            yield return null;
            Assert.That(driver.CurrentFrame, Is.Null);
            Assert.That(driver.IsGenerationCurrent(first.Generation), Is.False);
            Assert.That(host.HasSession, Is.True);
            driver.enabled = true;
            for (int i = 0; i < 8 && driver.CurrentFrame == null; i++) yield return null;
            Assert.That(driver.CurrentFrame, Is.Not.Null);
            Assert.That(driver.CurrentFrame.Generation, Is.Not.SameAs(first.Generation));

            var old = driver.CurrentFrame;
            Assert.That(host.TryStopMatch(), Is.True, host.LastError);
            yield return null;
            Assert.That(driver.CurrentFrame, Is.Null);
            Assert.That(driver.Result, Is.SameAs(host.LastResult));
            Assert.That(driver.IsGenerationCurrent(old.Generation), Is.False);
            Assert.That(host.TryStartMatch(content, options), Is.True, host.LastError);
            for (int i = 0; i < 8 && driver.CurrentFrame == null; i++) yield return null;
            Assert.That(driver.CurrentFrame, Is.Not.Null);
            Assert.That(driver.CurrentFrame.Board.MatchId, Is.Not.EqualTo(old.Board.MatchId));
            Assert.That(driver.CurrentFrame.Generation, Is.Not.SameAs(old.Generation));
        }
        finally { Object.Destroy(root); }
        yield return null;
    }
}
#endif

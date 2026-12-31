#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using StrikeKings.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class ReleaseResultScreenTests
{
    [UnityTest]
    public IEnumerator AbortedMatch_RendersPublicResultThenExplicitRematchClearsIt()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/_StrikeKings/Prefabs/ReleaseMatchSceneHost.prefab");
        Assert.That(prefab, Is.Not.Null);
        var instance = Object.Instantiate(prefab);
        try
        {
            var host = instance.GetComponent<ReleaseMatchSceneHost>();
            var view = instance.GetComponent<ReleaseMatchView>();
            Assert.That(host, Is.Not.Null);
            Assert.That(view, Is.Not.Null);
            for (int i = 0; i < 120 && !host.IsAwaitingHuman; i++) yield return null;
            Assert.That(host.HasSession, Is.True);
            var oldMatch = host.MatchId;
            Assert.That(host.TryStopMatch(), Is.True, host.LastError);
            yield return null;
            yield return null;
            Assert.That(view.HasRenderedResult, Is.True);
            Assert.That(view.HasRenderedDecision, Is.False);
            Assert.That(view.IsHandRevealed, Is.False);
            var result = host.LastResult;
            Assert.That(result.Status, Is.EqualTo(MatchStatus.Aborted));
            Assert.That(result.MatchId, Is.EqualTo(oldMatch));
            Assert.That(host.TryReplayLastMatch(result), Is.True, host.LastError);
            yield return null;
            yield return null;
            Assert.That(host.MatchId, Is.Not.EqualTo(oldMatch));
            Assert.That(host.HasSession, Is.True);
            Assert.That(view.HasRenderedResult, Is.False);
            Assert.That(instance.GetComponentsInChildren<Canvas>().Length, Is.EqualTo(1));
        }
        finally { Object.Destroy(instance); }
        yield return null;
    }
}
#endif

#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using StrikeKings.Infrastructure;
using StrikeKings.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class ReleaseInteractiveLifecycleTests
{
    [UnityTest]
    public IEnumerator ViewReenable_PreservesMatchAndRebuildsSingleCanvas()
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
            Assert.That(host.IsAwaitingHuman, Is.True);
            yield return null;
            var match = host.MatchId;
            var old = host.CurrentDecision;
            view.enabled = false;
            Assert.That(view.HasRenderedDecision, Is.False);
            Assert.That(host.CurrentDecision, Is.Null);
            Assert.That(host.MatchId, Is.EqualTo(match));
            yield return null;
            view.enabled = true;
            yield return null;
            Assert.That(host.MatchId, Is.EqualTo(match));
            Assert.That(host.HasSession, Is.True);
            if (old != null)
            {
                for (int i = 0; i < 120 && !view.HasRenderedDecision; i++) yield return null;
                Assert.That(host.CurrentDecision, Is.Not.Null);
                Assert.That(host.CurrentDecision, Is.Not.SameAs(old));
            }
            Assert.That(instance.GetComponentsInChildren<Canvas>().Length, Is.EqualTo(1));
        }
        finally { Object.Destroy(instance); }
        yield return null;
    }
}
#endif

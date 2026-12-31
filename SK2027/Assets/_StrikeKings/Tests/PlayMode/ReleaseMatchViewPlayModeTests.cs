#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using StrikeKings.Infrastructure;
using StrikeKings.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class ReleaseMatchViewPlayModeTests
{
    [UnityTest]
    public IEnumerator UpdatedPrefab_BuildsFunctionalCanvasAndWaitsForDecision()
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
            Assert.That(host.HasSession, Is.True, host.LastError);
            Assert.That(host.IsAwaitingHuman, Is.True);
            Assert.That(instance.GetComponentInChildren<Canvas>(), Is.Not.Null);
            yield return null;
            view.enabled = false;
            yield return null;
            Assert.That(instance.GetComponentInChildren<Canvas>(), Is.Null);
            Assert.That(host.HasSession, Is.True, "View teardown must not abort the match.");
        }
        finally { Object.Destroy(instance); }
        yield return null;
    }
}
#endif

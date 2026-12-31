#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class ReleaseMatchSceneHostPlayModeTests
{
    [UnityTest]
    public IEnumerator Prefab_StartsInSceneWaitsForHumanAndAbortsOnDisable()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/_StrikeKings/Prefabs/ReleaseMatchSceneHost.prefab");
        Assert.That(prefab, Is.Not.Null);
        var instance = Object.Instantiate(prefab);
        try
        {
            var host = instance.GetComponent<ReleaseMatchSceneHost>();
            Assert.That(host, Is.Not.Null);
            // Unity calls Start and Update normally; no test-only clock or
            // direct command authority is used by this lifecycle smoke test.
            for (int i = 0; i < 120 && !host.IsAwaitingHuman; i++)
                yield return null;
            Assert.That(host.HasSession, Is.True, host.LastError);
            Assert.That(host.Status, Is.EqualTo(MatchStatus.Active));
            Assert.That(host.IsAwaitingHuman, Is.True);
            host.enabled = false;
            yield return null;
            Assert.That(host.HasSession, Is.False, host.LastError);
            Assert.That(host.LastTerminalStatus, Is.EqualTo(MatchStatus.Aborted));
            host.enabled = true;
            yield return null;
            Assert.That(host.HasSession, Is.False, "Re-enabling must not start another match implicitly.");
        }
        finally { Object.Destroy(instance); }
        yield return null;
    }
}
#endif

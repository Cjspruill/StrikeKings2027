#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class ReleaseFrontEndFlowPlayModeTests
{
    [UnityTest]
    public IEnumerator IdleHost_LaunchAndLeaveWithoutImplicitSecondMatch()
    {
        var content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(
            "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset");
        Assert.That(content, Is.Not.Null);
        var go = new GameObject("Front-end navigation");
        try
        {
            var host = go.AddComponent<ReleaseMatchSceneHost>();
            var serialized = new SerializedObject(host);
            serialized.FindProperty("startOnStart").boolValue = false;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            var flow = new ReleaseFrontEndFlow(content, host);
            yield return null;
            Assert.That(host.HasSession, Is.False);
            Assert.That(flow.TryOpenSetup(flow.Current), Is.True);
            Assert.That(flow.TryLaunch(flow.Current), Is.True, flow.LastError);
            var match = flow.Current;
            for (int i = 0; i < 120 && !host.IsAwaitingHuman; i++) yield return null;
            Assert.That(host.HasSession, Is.True);
            Assert.That(host.IsAwaitingHuman, Is.True);
            Assert.That(flow.TryLeaveMatch(match), Is.True, flow.LastError);
            yield return null;
            Assert.That(host.HasSession, Is.False);
            Assert.That(flow.Current.Screen, Is.EqualTo(ReleaseFrontEndScreen.Setup));
            Assert.That(flow.TryBackHome(flow.Current), Is.True);
            yield return null;
            Assert.That(host.HasSession, Is.False);
            Assert.That(flow.Current.Screen, Is.EqualTo(ReleaseFrontEndScreen.Home));
        }
        finally { Object.Destroy(go); }
        yield return null;
    }
}
#endif

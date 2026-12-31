using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using StrikeKings.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class ReleaseFrontEndSceneAssetTests
{
    private const string PrefabPath = "Assets/_StrikeKings/Prefabs/ReleaseFrontEnd.prefab";
    private const string ScenePath = "Assets/_StrikeKings/Scenes/ReleaseFrontEnd.unity";
    private const string ContentPath = "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset";

    [Test]
    public void FrontEndPrefab_UsesReleaseContentAndDoesNotAutoLaunch()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        Assert.That(prefab, Is.Not.Null);
        var host = prefab.GetComponent<ReleaseMatchSceneHost>();
        var match = prefab.GetComponent<ReleaseMatchView>();
        var menu = prefab.GetComponent<ReleaseFrontEndView>();
        Assert.That(host, Is.Not.Null);
        Assert.That(match, Is.Not.Null);
        Assert.That(menu, Is.Not.Null);
        var content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(ContentPath);
        Assert.That(content, Is.Not.Null);
        var hostData = new SerializedObject(host);
        var menuData = new SerializedObject(menu);
        Assert.That(hostData.FindProperty("releaseContent").objectReferenceValue, Is.SameAs(content));
        Assert.That(menuData.FindProperty("releaseContent").objectReferenceValue, Is.SameAs(content));
        Assert.That(hostData.FindProperty("startOnStart").boolValue, Is.False);
        Assert.That(hostData.FindProperty("collectAnalytics").boolValue, Is.False);
        Assert.That(host.enabled, Is.True);
        Assert.That(menu.enabled, Is.True);
        Assert.That(match.enabled, Is.False);
    }

    [Test]
    public void StandaloneMatchPrefab_RemainsAutoStartingAndHasNoFrontEnd()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/_StrikeKings/Prefabs/ReleaseMatchSceneHost.prefab");
        Assert.That(prefab, Is.Not.Null);
        Assert.That(prefab.GetComponent<ReleaseFrontEndView>(), Is.Null);
        Assert.That(prefab.GetComponent<ReleaseMatchView>().enabled, Is.True);
        Assert.That(new SerializedObject(prefab.GetComponent<ReleaseMatchSceneHost>())
            .FindProperty("startOnStart").boolValue, Is.True);
    }

    [Test]
    public void ReleaseScene_ContainsOneLinkedFrontEndAndCamera()
    {
        Assert.That(AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath), Is.Not.Null);
        var previous = SceneManager.GetActiveScene();
        var scene = SceneManager.GetSceneByPath(ScenePath);
        bool openedHere = !scene.isLoaded;
        if (openedHere) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
        try
        {
            var roots = scene.GetRootGameObjects();
            var menus = roots.SelectMany(r => r.GetComponentsInChildren<ReleaseFrontEndView>(true)).ToArray();
            Assert.That(menus.Length, Is.EqualTo(1));
            Assert.That(roots.SelectMany(r => r.GetComponentsInChildren<ReleaseMatchSceneHost>(true)).Count(), Is.EqualTo(1));
            Assert.That(roots.SelectMany(r => r.GetComponentsInChildren<Camera>(true)).Count(), Is.EqualTo(1));
            Assert.That(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(menus[0].gameObject), Is.EqualTo(PrefabPath));
            Assert.That(menus[0].GetComponent<ReleaseMatchView>().enabled, Is.False);
        }
        finally
        {
            if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
            if (openedHere && scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
        }
    }
}

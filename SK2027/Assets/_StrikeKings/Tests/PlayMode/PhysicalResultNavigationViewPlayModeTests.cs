#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using StrikeKings.Infrastructure;
using StrikeKings.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;
using StrikeKings.Core;

public sealed class PhysicalResultNavigationViewPlayModeTests
{
    [UnityTest]
    public IEnumerator StandaloneResultNavigationReplaysOnlyOnExplicitAction()
    {
        var root = new GameObject("Result navigation play test");
        var layout = TabletopPreviewMenu.CreateHierarchy();
        var template = PhysicalCardPreviewMenu.CreateHierarchy();
        var mouse = InputSystem.AddDevice<Mouse>();
        try
        {
            var host = root.AddComponent<ReleaseMatchSceneHost>();
            var driver = root.AddComponent<PresentationLifecycleDriver>();
            var board = layout.gameObject.AddComponent<PhysicalEnergyBoardView>();
            Assert.That(board.TryConfigure(driver, layout, template), Is.True);
            board.SetRenderPublicZones(true);
            var summary = layout.gameObject.AddComponent<PhysicalMatchResultView>();
            var navigation = layout.gameObject.AddComponent<PhysicalResultNavigationView>();
            var content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(
                "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset");
            Assert.That(content, Is.Not.Null);
            Assert.That(driver.TryClaimInput(), Is.True);
            Assert.That(host.TryStartMatch(content, new ReleaseSceneLaunchOptions()), Is.True, host.LastError);
            yield return null;
            Assert.That(navigation.Controls, Is.Empty);
            Assert.That(host.TryStopMatch(), Is.True, host.LastError);
            yield return null;
            yield return null;
            var terminal = host.LastResult;
            Assert.That(summary.AppliedResult, Is.SameAs(terminal));
            Assert.That(navigation.Controls.Count, Is.EqualTo(1));
            var control = navigation.Controls[0];
            Assert.That(control.Kind, Is.EqualTo(PhysicalResultNavigationKind.Rematch));
            yield return null;
            Assert.That(host.HasSession, Is.False);
            Assert.That(navigation.TryInvoke(control, mouse), Is.True, host.LastError);
            Assert.That(host.MatchId, Is.Not.EqualTo(terminal.MatchId));
            yield return null;
            Assert.That(summary.ScreenCanvas, Is.Null);
            Assert.That(navigation.ScreenCanvas, Is.Null);
            Assert.That(host.HasSession, Is.True);
        }
        finally
        {
            Object.Destroy(root);
            Object.Destroy(layout.gameObject);
            Object.Destroy(template.gameObject);
            if (mouse.added) InputSystem.RemoveDevice(mouse);
        }
        yield return null;
    }
}
#endif

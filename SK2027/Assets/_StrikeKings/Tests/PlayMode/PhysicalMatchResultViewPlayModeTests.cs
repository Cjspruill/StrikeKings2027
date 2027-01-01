#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using StrikeKings.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class PhysicalMatchResultViewPlayModeTests
{
    [UnityTest]
    public IEnumerator TerminalResultSurvivesBoardTeardownAndClearsOnReplay()
    {
        var root = new GameObject("Tabletop terminal play test");
        var layout = TabletopPreviewMenu.CreateHierarchy();
        var template = PhysicalCardPreviewMenu.CreateHierarchy();
        try
        {
            var host = root.AddComponent<ReleaseMatchSceneHost>();
            var driver = root.AddComponent<PresentationLifecycleDriver>();
            var board = layout.gameObject.AddComponent<PhysicalEnergyBoardView>();
            Assert.That(board.TryConfigure(driver, layout, template), Is.True);
            board.SetRenderPublicZones(true);
            var view = layout.gameObject.AddComponent<PhysicalMatchResultView>();
            var content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(
                "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset");
            Assert.That(content, Is.Not.Null);
            Assert.That(host.TryStartMatch(content, new ReleaseSceneLaunchOptions()), Is.True, host.LastError);
            yield return null;
            Assert.That(view.CurrentResult, Is.Null);
            Assert.That(host.TryStopMatch(), Is.True, host.LastError);
            yield return null;
            yield return null;
            var terminal = host.LastResult;
            Assert.That(terminal, Is.Not.Null);
            Assert.That(terminal.Status, Is.EqualTo(MatchStatus.Aborted));
            Assert.That(board.AppliedFrame, Is.Null);
            Assert.That(view.AppliedResult, Is.SameAs(terminal));
            Assert.That(view.ScreenCanvas, Is.Not.Null);
            Assert.That(view.ScreenCanvas.GetComponent<CanvasGroup>().blocksRaycasts, Is.False);
            Assert.That(host.TryReplayLastMatch(terminal), Is.True, host.LastError);
            Assert.That(view.CurrentResult, Is.Null);
            yield return null;
            yield return null;
            Assert.That(view.ScreenCanvas, Is.Null);
            Assert.That(host.HasSession, Is.True);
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

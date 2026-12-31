#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using UnityEditor;
using UnityEditor.Build.Profile;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace StrikeKings.Presentation
{
    // All project-setting mutations remain explicit editor menu operations.
    // No pre-build callback, automatic build or publishing action.
    public static class ReleaseBuildConfigurationMenu
    {
        private const string Menu = "Tools/Strike Kings/Release Build/";

        [MenuItem(Menu + "Validate Configuration")]
        private static void Validate()
        {
            if (!CanInspect())
            {
                EditorUtility.DisplayDialog("Release build", "Exit Play Mode and finish compilation first.", "OK");
                return;
            }
            var report = ReleaseBuildReadiness.Evaluate(CaptureCurrent());
            // Log as info so an intentionally unconfigured development profile
            // does not introduce Unity test-runner error messages.
            Debug.Log(report.ToDisplayString());
            EditorUtility.DisplayDialog("Release build readiness",
                $"{report.BlockingCount} blocking issue(s), {report.WarningCount} warning(s).\nSee Console for details.", "OK");
        }

        [MenuItem(Menu + "Configure Release Startup Scene")]
        private static void ConfigureReleaseStartupScene()
        {
            if (!CanInspect())
            {
                EditorUtility.DisplayDialog("Release build", "Exit Play Mode and finish compilation first.", "OK");
                return;
            }

            var assets = InspectAssets();
            if (!assets.SceneExists || !assets.SceneValid || !assets.PrefabValid || !assets.ContentValid)
            {
                EditorUtility.DisplayDialog("Release build", "Release assets are not ready. Validate Configuration for details.", "OK");
                return;
            }

            var profile = BuildProfile.GetActiveBuildProfile();
            bool overrideScenes = profile != null && profile.overrideGlobalScenes;
            string scope = overrideScenes ? $"active Build Profile '{profile.name}'" :
                "global scene list (shared by profiles that do not override scenes)";
            if (!EditorUtility.DisplayDialog("Configure release startup scene",
                $"Change the {scope}?\n\nReleaseFrontEnd will become the only enabled scene. " +
                "Existing non-release scenes will be retained as disabled entries; no scene asset is deleted.",
                "Configure", "Cancel")) return;

            // Re-read the effective list only after explicit approval. Do not
            // alter any unrelated PlayerSettings or activate a different profile.
            var previous = ReadEffectiveScenes();
            var proposed = ReleaseBuildReadiness.ProposeReleaseSceneList(previous);
            var sceneList = proposed.Select(s => new EditorBuildSettingsScene(s.Path, s.Enabled)).ToArray();
            if (overrideScenes)
            {
                Undo.RecordObject(profile, "Configure Strike Kings release scenes");
                profile.scenes = sceneList;
                EditorUtility.SetDirty(profile);
                AssetDatabase.SaveAssetIfDirty(profile);
            }
            else EditorBuildSettings.globalScenes = sceneList;

            Debug.Log(ReleaseBuildReadiness.Evaluate(CaptureCurrent()).ToDisplayString());
        }

        private static bool CanInspect() => !EditorApplication.isPlayingOrWillChangePlaymode &&
            !EditorApplication.isCompiling && !BuildPipeline.isBuildingPlayer;

        public static IReadOnlyList<ReleaseBuildSceneEntry> ReadEffectiveScenes()
        {
            var profile = BuildProfile.GetActiveBuildProfile();
            var scenes = profile != null ? profile.GetScenesForBuild() : EditorBuildSettings.globalScenes;
            return Array.AsReadOnly((scenes ?? Array.Empty<EditorBuildSettingsScene>()).Select(s => new ReleaseBuildSceneEntry(s.path, s.enabled)).ToArray());
        }

        public static ReleaseBuildSnapshot CaptureCurrent()
        {
            if (!CanInspect())
                throw new InvalidOperationException("Readiness inspection requires an idle Unity Editor.");
            var profile = BuildProfile.GetActiveBuildProfile();
            bool inputEnabled =
#if ENABLE_INPUT_SYSTEM
                true;
#else
                false;
#endif
            bool dynamicUpdate = InputSystem.settings != null &&
                InputSystem.settings.updateMode == InputSettings.UpdateMode.ProcessEventsInDynamicUpdate;
            bool urp = GraphicsSettings.currentRenderPipeline != null &&
                GraphicsSettings.currentRenderPipeline.GetType().Name == "UniversalRenderPipelineAsset";
            return new ReleaseBuildSnapshot(profile != null ? profile.name : "Platform profile / global scenes",
                PlayerSettings.companyName, PlayerSettings.productName, PlayerSettings.bundleVersion,
                EditorUserBuildSettings.activeBuildTarget,
                BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, ReleaseBuildReadiness.ExpectedTarget),
                inputEnabled, dynamicUpdate, EditorUserBuildSettings.development, urp, InspectAssets(), ReadEffectiveScenes());
        }

        public static ReleaseBuildAssetStatus InspectAssets()
        {
            if (!CanInspect())
                throw new InvalidOperationException("Release asset inspection requires an idle Unity Editor.");

            var problems = new List<string>();
            bool sceneExists = AssetDatabase.LoadAssetAtPath<SceneAsset>(ReleaseBuildReadiness.ReleaseScenePath) != null;
            var content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(ReleaseBuildReadiness.ReleaseContentPath);
            bool contentValid = false;
            try
            {
                if (content != null)
                {
                    content.CreateSettings(MatchMode.PlayerVsAI, MatchInputScheme.KeyboardMouse,
                        AIDifficulty.Medium, 123, "fighter_abraxas", "fighter_bones");
                    contentValid = content.Fighters.Count == 8 && content.CardDatabase.ActiveCardCount == 46 &&
                        content.EffectCatalog.CreateLookup().DefinitionCount == 23;
                }
            }
            catch (Exception e) { problems.Add("Content validation: " + e.Message); }
            if (!contentValid) problems.Add("Expected eight fighters, 46 card definitions and 23 effect definitions.");

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ReleaseBuildReadiness.ReleasePrefabPath);
            bool prefabValid = prefab != null && content != null && HasApprovedFrontEnd(new[] { prefab }, content);
            if (!prefabValid) problems.Add("Prefab must contain one enabled idle host and front-end, with match view disabled.");

            bool sceneValid = false;
            if (sceneExists)
            {
                var preview = default(UnityEngine.SceneManagement.Scene);
                try
                {
                    preview = EditorSceneManager.OpenPreviewScene(ReleaseBuildReadiness.ReleaseScenePath);
                    var roots = preview.GetRootGameObjects();
                    sceneValid = content != null && HasApprovedFrontEnd(roots, content) &&
                        roots.SelectMany(r => r.GetComponentsInChildren<Camera>(true)).Count(c => c.enabled && IsActiveObject(c.gameObject)) == 1;
                }
                catch (Exception e) { problems.Add("Scene inspection: " + e.Message); }
                finally { if (preview.IsValid()) EditorSceneManager.ClosePreviewScene(preview); }
            }
            if (!sceneValid) problems.Add("Release scene must contain exactly one approved front-end and one enabled camera.");

            return new ReleaseBuildAssetStatus(sceneExists, sceneValid, prefabValid, contentValid,
                string.Join("\n", problems));
        }

        private static bool IsActiveObject(GameObject obj)
        {
            for (var current = obj.transform; current != null; current = current.parent)
                if (!current.gameObject.activeSelf) return false;
            return true;
        }

        private static bool HasApprovedFrontEnd(GameObject[] roots, ReleaseMatchContent content)
        {
            var hosts = roots.SelectMany(r => r.GetComponentsInChildren<ReleaseMatchSceneHost>(true)).ToArray();
            var menus = roots.SelectMany(r => r.GetComponentsInChildren<ReleaseFrontEndView>(true)).ToArray();
            var views = roots.SelectMany(r => r.GetComponentsInChildren<ReleaseMatchView>(true)).ToArray();
            if (hosts.Length != 1 || menus.Length != 1 || views.Length != 1) return false;
            var host = hosts[0];
            var menu = menus[0];
            var view = views[0];
            if (host.gameObject != menu.gameObject || host.gameObject != view.gameObject ||
                !IsActiveObject(host.gameObject) || !host.enabled || !menu.enabled || view.enabled) return false;
            var h = new SerializedObject(host);
            var m = new SerializedObject(menu);
            return h.FindProperty("releaseContent")?.objectReferenceValue == content &&
                m.FindProperty("releaseContent")?.objectReferenceValue == content &&
                h.FindProperty("startOnStart")?.boolValue == false &&
                h.FindProperty("collectAnalytics")?.boolValue == false;
        }
    }
}
#endif

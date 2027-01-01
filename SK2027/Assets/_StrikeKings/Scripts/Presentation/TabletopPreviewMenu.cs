#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace StrikeKings.Presentation
{
    // Explicit greybox generator. Never edits release scenes or build settings.
    public static class TabletopPreviewMenu
    {
        [MenuItem("Tools/Strike Kings/Tabletop/Create Preview Scene")]
        private static void CreatePreviewScene()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling ||
                BuildPipeline.isBuildingPlayer) return;
            if (!EditorUtility.DisplayDialog("Create tabletop preview",
                "Create a separate saved greybox scene and preview materials? " +
                "The release scenes and build configuration will not be modified.",
                "Create", "Cancel")) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var folderId = AssetDatabase.CreateFolder("Assets/_StrikeKings/Scenes", "TabletopPreview");
            string folder = AssetDatabase.GUIDToAssetPath(folderId);
            if (string.IsNullOrEmpty(folder))
                throw new InvalidOperationException("Could not create a unique tabletop preview folder.");

            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            if (shader == null) throw new InvalidOperationException("No preview material shader found.");
            var table = MakeMaterial(folder, "Table", shader, new Color(0.20f, 0.14f, 0.10f));
            var mat = MakeMaterial(folder, "Playmat", shader, new Color(0.075f, 0.10f, 0.12f));
            var one = MakeMaterial(folder, "SeatOne", shader, new Color(0.17f, 0.32f, 0.44f));
            var two = MakeMaterial(folder, "SeatTwo", shader, new Color(0.43f, 0.22f, 0.19f));
            var shared = MakeMaterial(folder, "Shared", shader, new Color(0.28f, 0.30f, 0.31f));

            var layout = CreateHierarchy(table, mat, one, two, shared);
            string scenePath = folder + "/TabletopPreview.unity";
            if (!EditorSceneManager.SaveScene(scene, scenePath))
                throw new InvalidOperationException("Preview scene could not be saved.");
            AssetDatabase.SaveAssets();
            Selection.activeGameObject = layout.gameObject;
            Debug.Log("Created isolated tabletop preview: " + scenePath);
        }

        [MenuItem("Tools/Strike Kings/Tabletop/Preview Home Camera")]
        private static void HomeCamera() => ApplySelectedPose(TabletopCameraPose.Home);

        [MenuItem("Tools/Strike Kings/Tabletop/Preview Binder Camera")]
        private static void BinderCamera() => ApplySelectedPose(TabletopCameraPose.Binder);

        [MenuItem("Tools/Strike Kings/Tabletop/Preview Seat One Camera")]
        private static void SeatOneCamera() => ApplySelectedPose(TabletopCameraPose.SeatOne);

        [MenuItem("Tools/Strike Kings/Tabletop/Preview Seat Two Camera")]
        private static void SeatTwoCamera() => ApplySelectedPose(TabletopCameraPose.SeatTwo);

        private static void ApplySelectedPose(TabletopCameraPose pose)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling ||
                BuildPipeline.isBuildingPlayer) return;
            var selected = Selection.activeGameObject;
            var layout = selected != null ? selected.GetComponentInParent<TabletopLayout>() : null;
            if (layout == null || !layout.IsConfigured || EditorUtility.IsPersistent(layout))
            {
                Debug.Log("Select a valid tabletop scene object to preview a camera pose.");
                return;
            }

            Undo.RecordObjects(new UnityEngine.Object[]
            {
                layout.PresentationCamera, layout.PresentationCamera.transform
            }, "Preview tabletop camera");
            if (layout.TryApplyCameraPose(pose))
                EditorSceneManager.MarkSceneDirty(layout.gameObject.scene);
        }

        private static Material MakeMaterial(string folder, string name, Shader shader, Color color)
        {
            var material = new Material(shader) { name = name, color = color };
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.15f);
            AssetDatabase.CreateAsset(material, folder + "/" + name + ".mat");
            return material;
        }

        // Testable creation seam: no file writes, no host, no scene switching.
        // Null materials retain Unity's default primitive material.
        public static TabletopLayout CreateHierarchy(Material table = null, Material mat = null,
            Material seatOne = null, Material seatTwo = null, Material shared = null)
        {
            var root = new GameObject("Strike Kings Tabletop");
            try
            {
                var layout = root.AddComponent<TabletopLayout>();
                var environment = Child(root.transform, "Environment");
                Cube(environment, "Table", new Vector3(0, -0.24f, 0),
                    new Vector3(15.2f, 0.4f, 10.8f), table);
                Cube(environment, "Playmat", new Vector3(0, -0.02f, 0),
                    new Vector3(TabletopLayoutDefinition.MatWidth, 0.04f,
                        TabletopLayoutDefinition.MatDepth), mat);

                var zones = Child(root.transform, "Anchors");
                var first = Child(zones, "Seat One");
                var second = Child(zones, "Seat Two");
                var common = Child(zones, "Shared");
                var overlay = Child(zones, "Pre-match");
                var markings = Child(root.transform, "Greybox Markings");
                var bindings = new List<TabletopAnchorBinding>();

                foreach (var spec in TabletopLayoutDefinition.Anchors)
                {
                    bool isOne = (int)spec.Role <= (int)TabletopAnchorRole.SeatOneEffects;
                    bool isTwo = (int)spec.Role >= (int)TabletopAnchorRole.SeatTwoHand &&
                        (int)spec.Role <= (int)TabletopAnchorRole.SeatTwoEffects;
                    bool binder = spec.Role == TabletopAnchorRole.Binder;
                    var anchor = Child(isOne ? first : isTwo ? second : binder ? overlay : common,
                        spec.Role.ToString());
                    anchor.localPosition = spec.Position;
                    anchor.localRotation = Quaternion.Euler(0, spec.Yaw, 0);
                    bindings.Add(new TabletopAnchorBinding(spec.Role, anchor));

                    // Only mark gameplay footprints. Binder shares the centre
                    // before the match; it is not a permanent board obstruction.
                    if (binder) continue;
                    var marker = Cube(markings, spec.Role + " Footprint",
                        new Vector3(spec.Position.x, 0.006f, spec.Position.z),
                        new Vector3(spec.Footprint.x, 0.012f, spec.Footprint.y),
                        isOne ? seatOne : isTwo ? seatTwo : shared);
                    marker.localRotation = Quaternion.Euler(0, spec.Yaw, 0);
                    var label = Child(markings, spec.Role + " Label");
                    label.localPosition = new Vector3(spec.Position.x, 0.018f, spec.Position.z);
                    label.localRotation = Quaternion.Euler(90, spec.Yaw, 0);
                    var text = label.gameObject.AddComponent<TextMesh>();
                    text.text = isOne ? spec.Role.ToString().Substring("SeatOne".Length)
                        : isTwo ? spec.Role.ToString().Substring("SeatTwo".Length) : spec.Role.ToString();
                    text.anchor = TextAnchor.MiddleCenter;
                    text.alignment = TextAlignment.Center;
                    text.fontSize = 48;
                    text.characterSize = 0.08f;
                    text.color = Color.white;
                }

                var camera = Child(root.transform, "Presentation Camera").gameObject.AddComponent<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.035f, 0.045f, 0.055f);
                camera.nearClipPlane = 0.1f;
                camera.farClipPlane = 100f;
                var light = Child(root.transform, "Preview Light").gameObject.AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 1.25f;
                light.transform.localRotation = Quaternion.Euler(55, -30, 0);

                if (!layout.TryConfigure(bindings, camera) ||
                    !layout.TryApplyCameraPose(TabletopCameraPose.SeatOne))
                    throw new InvalidOperationException("Generated tabletop layout is incomplete.");
                return layout;
            }
            catch
            {
                UnityEngine.Object.DestroyImmediate(root);
                throw;
            }
        }

        private static Transform Child(Transform parent, string name)
        {
            var child = new GameObject(name).transform;
            child.SetParent(parent, false);
            return child;
        }

        private static Transform Cube(Transform parent, string name, Vector3 position,
            Vector3 scale, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
            // Greybox geometry is deliberately not a gameplay hit target.
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            if (material != null) go.GetComponent<Renderer>().sharedMaterial = material;
            return go.transform;
        }
    }
}
#endif

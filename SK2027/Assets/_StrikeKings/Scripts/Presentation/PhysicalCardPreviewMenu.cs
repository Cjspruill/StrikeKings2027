#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace StrikeKings.Presentation
{
    // Generates a reusable greybox prefab only on explicit editor request.
    // No automatic asset creation or changes to release scenes.
    public static class PhysicalCardPreviewMenu
    {
        [MenuItem("Tools/Strike Kings/Tabletop/Create Card View Prefab")]
        private static void CreatePrefab()
        {
            if (!CanEdit()) return;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            if (shader == null) throw new InvalidOperationException("No card preview shader found.");

            string folder = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder(
                "Assets/_StrikeKings/Prefabs", "PhysicalCardPreview"));
            if (string.IsNullOrEmpty(folder)) throw new InvalidOperationException("Cannot create card prefab folder.");
            var edge = MakeMaterial(folder, "Card Edge", shader, new Color(0.20f, 0.20f, 0.22f));
            var face = MakeMaterial(folder, "Card Face", shader, new Color(0.88f, 0.86f, 0.79f));
            var reverse = MakeMaterial(folder, "Card Back", shader, new Color(0.07f, 0.16f, 0.25f));
            var accent = MakeMaterial(folder, "Card Back Accent", shader, new Color(0.29f, 0.48f, 0.62f));

            var card = CreateHierarchy(edge, face, reverse, accent);
            try
            {
                var prefab = PrefabUtility.SaveAsPrefabAsset(card.gameObject, folder + "/PhysicalCardView.prefab");
                if (prefab == null) throw new InvalidOperationException("Card prefab could not be saved.");
                AssetDatabase.SaveAssets();
                Selection.activeObject = prefab;
                Debug.Log("Created reusable unbound physical card prefab: " + folder);
            }
            finally { UnityEngine.Object.DestroyImmediate(card.gameObject); }
        }

        [MenuItem("Tools/Strike Kings/Tabletop/Add Greybox Sample Cards")]
        private static void AddSamples()
        {
            if (!CanEdit()) return;
            var selected = Selection.activeGameObject;
            var layout = selected != null ? selected.GetComponentInParent<TabletopLayout>() : null;
            if (layout == null || !layout.IsConfigured || EditorUtility.IsPersistent(layout) ||
                !layout.gameObject.scene.path.StartsWith("Assets/_StrikeKings/Scenes/TabletopPreview",
                    StringComparison.Ordinal))
            {
                Debug.Log("Select the generated TabletopPreview scene's root before adding sample cards.");
                return;
            }
            RemoveSamples(layout);

            var lifetime = new PresentationLifetime();
            var generation = lifetime.Begin(Guid.NewGuid());
            for (int seat = 0; seat < 2; seat++)
            {
                var energyRole = seat == 0 ? TabletopAnchorRole.SeatOneEnergy : TabletopAnchorRole.SeatTwoEnergy;
                var handRole = seat == 0 ? TabletopAnchorRole.SeatOneHand : TabletopAnchorRole.SeatTwoHand;
                for (int i = 0; i < 3; i++)
                {
                    var energy = Sample(layout, energyRole);
                    var token = energy.TryBindRuntimeFace(generation,
                        new PresentationCardIdentity(generation.MatchId.Value, seat * 3 + i + 1),
                        "ENERGY", lifetime.IsCurrent);
                    if (!energy.TryPlaceInRow(token, layout, energyRole, i, 3))
                        UnityEngine.Object.DestroyImmediate(energy.gameObject);
                    else Undo.RegisterCreatedObjectUndo(energy.gameObject, "Add greybox sample card");
                }
                for (int i = 0; i < 5; i++)
                {
                    var hand = Sample(layout, handRole);
                    var token = hand.TryBindConcealed(generation, lifetime.IsCurrent);
                    if (!hand.TryPlaceInRow(token, layout, handRole, i, 5))
                        UnityEngine.Object.DestroyImmediate(hand.gameObject);
                    else Undo.RegisterCreatedObjectUndo(hand.gameObject, "Add greybox sample card");
                }
            }
            EditorSceneManager.MarkSceneDirty(layout.gameObject.scene);
            Debug.Log("Synthetic greybox samples added. Remove them before integrating a real match.");
        }

        [MenuItem("Tools/Strike Kings/Tabletop/Remove Greybox Sample Cards")]
        private static void RemoveSelectedSamples()
        {
            if (!CanEdit()) return;
            var selected = Selection.activeGameObject;
            var layout = selected != null ? selected.GetComponentInParent<TabletopLayout>() : null;
            if (layout == null || EditorUtility.IsPersistent(layout) ||
                !layout.gameObject.scene.path.StartsWith("Assets/_StrikeKings/Scenes/TabletopPreview",
                    StringComparison.Ordinal)) return;
            RemoveSamples(layout);
            EditorSceneManager.MarkSceneDirty(layout.gameObject.scene);
        }

        private static void RemoveSamples(TabletopLayout layout)
        {
            foreach (var existing in layout.GetComponentsInChildren<PhysicalCardView>(true))
                if (existing != null && existing.gameObject.name == "Temporary Greybox Card")
                    Undo.DestroyObjectImmediate(existing.gameObject);
        }

        private static PhysicalCardView Sample(TabletopLayout layout, TabletopAnchorRole role)
        {
            var matRenderer = layout.transform.Find("Environment/Playmat")?.GetComponent<Renderer>();
            var marker = layout.transform.Find("Greybox Markings/" + role + " Footprint")?.GetComponent<Renderer>();
            var table = layout.transform.Find("Environment/Table")?.GetComponent<Renderer>();
            var card = CreateHierarchy(table != null ? table.sharedMaterial : null,
                marker != null ? marker.sharedMaterial : null,
                matRenderer != null ? matRenderer.sharedMaterial : null,
                marker != null ? marker.sharedMaterial : null);
            card.gameObject.name = "Temporary Greybox Card";
            // Only fake sample text can be serialized in the preview scene.
            // Runtime binding and identity fields are intentionally nonserialized.
            return card;
        }

        private static bool CanEdit() => !EditorApplication.isPlayingOrWillChangePlaymode &&
            !EditorApplication.isCompiling && !BuildPipeline.isBuildingPlayer;

        private static Material MakeMaterial(string folder, string name, Shader shader, Color color)
        {
            var mat = new Material(shader) { name = name, color = color };
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.2f);
            AssetDatabase.CreateAsset(mat, folder + "/" + name + ".mat");
            return mat;
        }

        // Does not save assets; used directly in Edit/Play Mode tests.
        public static PhysicalCardView CreateHierarchy(Material edge = null, Material face = null,
            Material reverse = null, Material accent = null)
        {
            var root = new GameObject("Physical Card");
            try
            {
                var view = root.AddComponent<PhysicalCardView>();
                var geometry = Child(root.transform, "Geometry");
                var size = TabletopLayoutDefinition.CardFootprint;
                Cube(geometry, "Card Body", new Vector3(0, 0.0125f, 0),
                    new Vector3(size.x, 0.025f, size.y), edge);

                var front = Child(geometry, "Front");
                Cube(front, "Face Surface", new Vector3(0, 0.0275f, 0),
                    new Vector3(size.x - 0.02f, 0.005f, size.y - 0.02f), face);
                var label = Child(front, "Card Title");
                label.localPosition = new Vector3(0, 0.031f, 0);
                label.localRotation = Quaternion.Euler(90, 0, 0);
                var title = label.gameObject.AddComponent<TextMesh>();
                title.text = string.Empty;
                title.anchor = TextAnchor.MiddleCenter;
                title.alignment = TextAlignment.Center;
                title.fontSize = 48;
                title.characterSize = 0.025f;
                title.color = new Color(0.08f, 0.08f, 0.08f);
                title.richText = false;

                var back = Child(geometry, "Back");
                Cube(back, "Back Surface", new Vector3(0, 0.0275f, 0),
                    new Vector3(size.x - 0.02f, 0.005f, size.y - 0.02f), reverse);
                Cube(back, "Back Accent", new Vector3(0, 0.031f, 0),
                    new Vector3(size.x * 0.58f, 0.002f, size.y * 0.62f), accent);
                if (!view.TryConfigure(geometry.gameObject, front.gameObject, back.gameObject, title))
                    throw new InvalidOperationException("Invalid generated card hierarchy.");
                return view;
            }
            catch
            {
                UnityEngine.Object.DestroyImmediate(root);
                throw;
            }
        }

        private static Transform Child(Transform parent, string name)
        {
            var obj = new GameObject(name).transform;
            obj.SetParent(parent, false);
            return obj;
        }

        private static void Cube(Transform parent, string name, Vector3 position,
            Vector3 size, Material material)
        {
            var obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            obj.name = name;
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = position;
            obj.transform.localScale = size;
            // No physics hit targets until the separate authorized input layer.
            UnityEngine.Object.DestroyImmediate(obj.GetComponent<Collider>());
            if (material != null) obj.GetComponent<Renderer>().sharedMaterial = material;
        }
    }
}
#endif

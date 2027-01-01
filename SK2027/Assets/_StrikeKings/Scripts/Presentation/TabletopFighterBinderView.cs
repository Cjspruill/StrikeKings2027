using System;
using System.Collections.Generic;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace StrikeKings.Presentation
{
    // One page of nine physical pockets. Row zero is the far/top row as
    // viewed from the binder camera. Counts are derived from the roster.
    public static class FighterBinderPageLayout
    {
        public const int Columns = 3;
        public const int Rows = 3;
        public const int SlotsPerPage = Columns * Rows;
        public const float ColumnPitch = 0.91f;
        public const float RowPitch = 1.20f;

        public static int PageCount(int fighterCount)
            => fighterCount <= 0 ? 0 : 1 + (fighterCount - 1) / SlotsPerPage;

        public static bool TryGetRosterIndex(int fighterCount, int page, int slot, out int index)
        {
            index = -1;
            if (page < 0 || page >= PageCount(fighterCount) || slot < 0 || slot >= SlotsPerPage)
                return false;
            long candidate = (long)page * SlotsPerPage + slot;
            if (candidate >= fighterCount) return false;
            index = (int)candidate;
            return true;
        }

        public static bool TryGetSlotOffset(int slot, out Vector3 offset)
        {
            offset = Vector3.zero;
            if (slot < 0 || slot >= SlotsPerPage) return false;
            offset = new Vector3((slot % Columns - 1) * ColumnPitch, 0,
                (1 - slot / Columns) * RowPitch);
            return true;
        }
    }

    // Immutable catalogue page, never a gameplay hand or assigned fighter.
    public sealed class FighterBinderPageBinding
    {
        public TabletopFrontEndBinding FrontEnd { get; }
        public PresentationLifetimeToken Generation { get; }
        public int PageIndex { get; }
        public int PageCount { get; }
        public int OccupiedSlotCount { get; }
        private readonly ReleaseFighterMenuEntry[] slots = new ReleaseFighterMenuEntry[FighterBinderPageLayout.SlotsPerPage];

        internal FighterBinderPageBinding(TabletopFrontEndBinding frontEnd, PresentationLifetimeToken generation,
            IReadOnlyList<ReleaseFighterMenuEntry> roster, int page)
        {
            FrontEnd = frontEnd;
            Generation = generation;
            PageIndex = page;
            PageCount = FighterBinderPageLayout.PageCount(roster.Count);
            int occupied = 0;
            for (int i = 0; i < slots.Length; i++)
                if (FighterBinderPageLayout.TryGetRosterIndex(roster.Count, page, i, out int index))
                {
                    slots[i] = roster[index];
                    if (slots[i] != null) occupied++;
                }
            OccupiedSlotCount = occupied;
        }

        public ReleaseFighterMenuEntry FighterAt(int slot) =>
            slot >= 0 && slot < slots.Length ? slots[slot] : null;
    }

    // Physical binder exists only during strict tabletop setup. Cards use
    // catalog identities and the existing greybox prefab, never runtime cards.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(TabletopFrontEndComposition))]
    [DefaultExecutionOrder(51)]
    public sealed partial class TabletopFighterBinderView : MonoBehaviour
    {
        [SerializeField] private bool renderBinder = true;
        [SerializeField] private PhysicalCardView cardPrefab;
        [SerializeField] private bool renderPageControls = true;
        private TabletopFrontEndComposition composition;
        private PhysicalEnergyBoardView board;
        private readonly PresentationLifetime lifetime = new PresentationLifetime();
        private FighterBinderPageBinding binding;
        private Transform book, pageRoot, appliedAnchor;
        private GameObject pageCanvas;
        private Material ownedMaterial;
        private PhysicalCardView appliedPrefab;
        private readonly PhysicalCardView[] cards = new PhysicalCardView[FighterBinderPageLayout.SlotsPerPage];
        private readonly Transform[] pockets = new Transform[FighterBinderPageLayout.SlotsPerPage];
        private bool focused = true;
        private int pageIndex;

        private TabletopFrontEndBinding ReadSetup()
        {
            if (!isActiveAndEnabled || !focused || !renderBinder ||
                composition == null || !composition.isActiveAndEnabled || board == null ||
                !board.isActiveAndEnabled || board.SourceLayout == null ||
                cardPrefab == null || !cardPrefab.enabled ||
                cardPrefab.CurrentBinding != null) return null;
            var next = composition.CurrentBinding;
            return next != null && next.State.Screen == ReleaseFrontEndScreen.Setup ? next : null;
        }

        private bool Current => binding != null && ReferenceEquals(binding.FrontEnd, ReadSetup()) &&
            lifetime.IsCurrent(binding.Generation) && book != null && pageRoot != null &&
            book.parent == appliedAnchor && cardPrefab == appliedPrefab;

        public FighterBinderPageBinding CurrentPage => Current ? binding : null;
        public Transform BookRoot => Current ? book : null;
        public Canvas PageCanvas => Current && pageCanvas != null ? pageCanvas.GetComponent<Canvas>() : null;
        public int PocketCount => Current ? pockets.Length : 0;
        public int CardCount => Current ? binding.OccupiedSlotCount : 0;

        private bool IsPageCurrent(PresentationLifetimeToken expected)
            => Current && lifetime.IsCurrent(expected);

        public bool TryGetPocket(FighterBinderPageBinding expected, int slot, out Transform pocket)
        {
            pocket = null;
            if (expected == null || !ReferenceEquals(expected, CurrentPage) ||
                slot < 0 || slot >= pockets.Length || pockets[slot] == null) return false;
            pocket = pockets[slot];
            return true;
        }

        public bool TryGetCard(FighterBinderPageBinding expected, int slot, out PhysicalCardView card)
        {
            card = null;
            if (!TryGetPocket(expected, slot, out _) || cards[slot] == null ||
                cards[slot].CurrentBinding == null) return false;
            card = cards[slot];
            return true;
        }

        public bool TryConfigureCardPrefab(PhysicalCardView prefab)
        {
            if (prefab == null || !prefab.enabled || prefab.CurrentBinding != null ||
                (book != null && prefab.transform.IsChildOf(book))) return false;
            if (cardPrefab == prefab) return true;
            ClearOwnedVisuals();
            cardPrefab = prefab;
            return true;
        }

        public void SetRenderBinder(bool enabled)
        {
            if (renderBinder == enabled) return;
            renderBinder = enabled;
            ClearOwnedVisuals();
        }

        public void SetRenderPageControls(bool enabled)
        {
            if (renderPageControls == enabled) return;
            renderPageControls = enabled;
            RetireCanvas();
        }

        private void OnEnable() => focused = true;
        private void OnDisable() => ClearOwnedVisuals();

        // Deterministic owner-side lifecycle boundary for runtime callers
        // and Edit Mode harnesses. Runtime Inspector changes still use
        // OnDisable; Edit Mode does not guarantee that message.
        public void SetPresentationEnabled(bool value)
        {
            if (!value)
            {
                enabled = false;
                ClearOwnedVisuals();
                return;
            }
            if (enabled) return;
            ClearOwnedVisuals();
            enabled = true;
        }

        private void OnDestroy() => ClearOwnedVisuals();
        private void OnApplicationFocus(bool value)
        {
            focused = value;
            if (!value) ClearOwnedVisuals();
        }

        private void LateUpdate() => RefreshNow();

        public bool RefreshNow()
        {
            if (composition == null) composition = GetComponent<TabletopFrontEndComposition>();
            if (board == null) board = GetComponent<PhysicalEnergyBoardView>();
            var next = ReadSetup();
            if (next == null || !board.SourceLayout.TryGetAnchor(TabletopAnchorRole.Binder, out var anchor))
            {
                ClearOwnedVisuals();
                return false;
            }
            var roster = composition.Fighters;
            int count = FighterBinderPageLayout.PageCount(roster.Count);
            if (count == 0)
            {
                ClearOwnedVisuals();
                return false;
            }
            if (book == null || appliedAnchor != anchor || book.parent != anchor || appliedPrefab != cardPrefab)
            {
                ClearOwnedVisuals();
                if (!CreateBook(anchor, cardPrefab)) { ClearOwnedVisuals(); return false; }
            }
            if (binding != null && !ReferenceEquals(binding.FrontEnd.Generation, next.Generation))
                pageIndex = 0;
            pageIndex = Mathf.Clamp(pageIndex, 0, count - 1);
            if (binding == null || !ReferenceEquals(binding.FrontEnd, next) || binding.PageIndex != pageIndex ||
                binding.PageCount != count || pageRoot == null || !CardsStillCurrent())
            {
                // A changed setup/page gets exact new view tokens. The physical
                // cover and spine stay in place while the page is replaced.
                RetirePage();
                if (!CreatePage(next, roster, pageIndex))
                { ClearOwnedVisuals(); return false; }
            }
            if (renderPageControls && pageCanvas == null && !CreatePageCanvas())
            { ClearOwnedVisuals(); return false; }
            if (!renderPageControls) RetireCanvas();
            if (selection != null && !SelectionCurrent) EndSelection();
            return Current;
        }

        private bool CardsStillCurrent()
        {
            if (!Current) return false;
            for (int i = 0; i < pockets.Length; i++)
            {
                if (pockets[i] == null) return false;
                if (binding.FighterAt(i) != null && (cards[i] == null || cards[i].CurrentBinding == null))
                    return false;
            }
            return true;
        }

        // Browsing is passive unless a seat selection is active.
        public bool TryTurnPage(FighterBinderPageBinding expected, int direction, Mouse mouse)
        {
            if (expected == null || !ReleaseShellInput.IsConnected(mouse) ||
                (direction != -1 && direction != 1) || !RefreshNow() ||
                !ReferenceEquals(expected, CurrentPage)) return false;
            int requested = expected.PageIndex + direction;
            if (requested < 0 || requested >= expected.PageCount) return false;
            return ChangePage(requested, mouse, -1);
        }

        private bool CreateBook(Transform anchor, PhysicalCardView prefab)
        {
            // One owned material per visible binder, shared by its geometry;
            // per-renderer colors do not modify the card prefab's assets.
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            if (shader == null) return false;
            ownedMaterial = new Material(shader) { name = "Tabletop Binder Greybox" };
            appliedAnchor = anchor;
            appliedPrefab = prefab;
            book = Child(anchor, "Physical Fighter Binder");
            var cover = new Color(0.11f, 0.15f, 0.21f);
            var lining = new Color(0.20f, 0.25f, 0.32f);
            var metal = new Color(0.52f, 0.57f, 0.62f);
            Cube(book, "Left cover", new Vector3(-1.60f, 0.042f, 0),
                new Vector3(3.04f, 0.084f, 4.20f), cover);
            Cube(book, "Right cover", new Vector3(1.60f, 0.042f, 0),
                new Vector3(3.04f, 0.084f, 4.20f), cover);
            Cube(book, "Spine", new Vector3(0, 0.055f, 0), new Vector3(0.20f, 0.11f, 4.20f), cover);
            Cube(book, "Inside cover", new Vector3(-1.60f, 0.091f, 0),
                new Vector3(2.84f, 0.018f, 3.96f), lining);
            // A shallow stack supports the single visible 3x3 pocket page.
            Cube(book, "Page backing", new Vector3(1.60f, 0.104f, 0),
                new Vector3(2.94f, 0.040f, 4.00f), new Color(0.63f, 0.65f, 0.68f));
            for (int i = -1; i <= 1; i++)
            {
                float z = i * 1.34f;
                Cube(book, "Ring left", new Vector3(-0.13f, 0.17f, z),
                    new Vector3(0.035f, 0.14f, 0.055f), metal);
                Cube(book, "Ring right", new Vector3(0.13f, 0.17f, z),
                    new Vector3(0.035f, 0.14f, 0.055f), metal);
                Cube(book, "Ring arch", new Vector3(0, 0.245f, z),
                    new Vector3(0.29f, 0.035f, 0.055f), metal);
            }
            var title = Child(book, "Collection title");
            title.localPosition = new Vector3(-1.60f, 0.112f, 0.30f);
            title.localRotation = Quaternion.Euler(90f, 0, 0);
            var text = title.gameObject.AddComponent<TextMesh>();
            text.text = "STRIKE KINGS\nFIGHTERS";
            text.color = new Color(0.86f, 0.89f, 0.94f);
            text.fontSize = 48;
            text.characterSize = 0.062f;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.richText = false;
            return true;
        }

        private bool CreatePage(TabletopFrontEndBinding next, IReadOnlyList<ReleaseFighterMenuEntry> roster, int page)
        {
            pageRoot = Child(book, "Fighter pocket page");
            pageRoot.localPosition = new Vector3(1.60f, 0.13f, 0);
            binding = new FighterBinderPageBinding(next, lifetime.Begin(), roster, page);
            Cube(pageRoot, "Page surface", new Vector3(0, 0.01f, 0),
                new Vector3(2.94f, 0.02f, 4.00f), new Color(0.72f, 0.75f, 0.79f));

            for (int i = 0; i < pockets.Length; i++)
            {
                if (!FighterBinderPageLayout.TryGetSlotOffset(i, out var offset)) return false;
                var pocket = Child(pageRoot, "Pocket " + (i + 1));
                pockets[i] = pocket;
                pocket.localPosition = offset;
                Cube(pocket, "Pocket border", new Vector3(0, 0.025f, 0),
                    new Vector3(0.83f, 0.012f, 1.12f), new Color(0.24f, 0.35f, 0.44f));
                Cube(pocket, "Pocket backing", new Vector3(0, 0.033f, 0),
                    new Vector3(0.79f, 0.010f, 1.08f), new Color(0.38f, 0.46f, 0.53f));

                var fighter = binding.FighterAt(i);
                if (fighter == null) continue; // Empty slot is not a fake card.
                var view = Instantiate(cardPrefab, pocket);
                cards[i] = view;
                view.gameObject.name = "Fighter Card " + (i + 1);
                view.transform.localPosition = new Vector3(0, 0.041f, 0);
                view.transform.localRotation = Quaternion.identity;
                view.transform.localScale = Vector3.one;
                view.gameObject.SetActive(true);
                if (view.TryBindCatalogFace(binding.Generation, fighter.FighterId,
                    fighter.DisplayName, IsPageCurrent) == null) return false;
                // This step deliberately creates no selectable card hitboxes.
                foreach (var collider in view.GetComponentsInChildren<Collider>(true))
                    collider.enabled = false;
            }

            // The page collider is a scroll target only. Later slot interaction
            // may route scroll through this page's parent handler.
            var surface = pageRoot.gameObject.AddComponent<BoxCollider>();
            surface.center = new Vector3(0, 0.04f, 0);
            surface.size = new Vector3(2.94f, 0.026f, 4.0f);
            var scroll = pageRoot.gameObject.AddComponent<TabletopBinderScrollSurface>();
            var captured = binding;
            scroll.Scroll = (direction, mouse) => TryTurnPage(captured, direction, mouse);
            return true;
        }

        private bool CreatePageCanvas()
        {
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) return false;
            pageCanvas = new GameObject("Tabletop Binder Page Controls", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            if (gameObject.scene.IsValid() && gameObject.scene.isLoaded && pageCanvas.scene != gameObject.scene)
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(pageCanvas, gameObject.scene);
            var canvas = pageCanvas.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 24;
            var scaler = pageCanvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            var strip = Rect("Page strip", pageCanvas.transform);
            strip.anchorMin = strip.anchorMax = new Vector2(0.5f, 0);
            strip.pivot = new Vector2(0.5f, 0);
            strip.anchoredPosition = new Vector2(0, 22);
            strip.sizeDelta = new Vector2(410, 60);
            var background = strip.gameObject.AddComponent<Image>();
            background.color = new Color(0.07f, 0.10f, 0.15f, 0.94f);
            background.raycastTarget = false;
            var expected = binding;
            AddPageButton(strip, font, "Previous", 0, 0.31f, expected.PageIndex > 0, expected, -1);
            var number = Rect("Page number", strip);
            Stretch(number, 0.31f, 0.69f);
            AddText(number, font, "Page " + (expected.PageIndex + 1) + " / " + expected.PageCount, true);
            AddPageButton(strip, font, "Next", 0.69f, 1, expected.PageIndex + 1 < expected.PageCount, expected, 1);
            return true;
        }

        private void AddPageButton(RectTransform parent, Font font, string name, float min, float max,
            bool available, FighterBinderPageBinding expected, int direction)
        {
            var row = Rect(name, parent);
            Stretch(row, min, max);
            var image = row.gameObject.AddComponent<Image>();
            image.color = available ? new Color(0.13f, 0.24f, 0.33f) : new Color(0.11f, 0.14f, 0.18f);
            image.raycastTarget = available;
            if (available)
                row.gameObject.AddComponent<ReleasePointerControl>().Click =
                    mouse => TryTurnPage(expected, direction, mouse);
            var label = Rect("Label", row);
            label.anchorMin = Vector2.zero;
            label.anchorMax = Vector2.one;
            label.offsetMin = label.offsetMax = Vector2.zero;
            AddText(label, font, name, available);
        }

        private static void AddText(RectTransform rect, Font font, string label, bool enabled)
        {
            var text = rect.gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = 20;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = enabled ? Color.white : new Color(0.55f, 0.60f, 0.65f);
            text.text = label;
            text.supportRichText = false;
            text.raycastTarget = false;
        }

        private static void Stretch(RectTransform rect, float min, float max)
        {
            rect.anchorMin = new Vector2(min, 0);
            rect.anchorMax = new Vector2(max, 1);
            rect.offsetMin = new Vector2(3, 4);
            rect.offsetMax = new Vector2(-3, -4);
        }

        private static RectTransform Rect(string name, Transform parent)
        {
            var child = new GameObject(name, typeof(RectTransform));
            child.transform.SetParent(parent, false);
            return (RectTransform)child.transform;
        }

        private static Transform Child(Transform parent, string name)
        {
            var child = new GameObject(name).transform;
            child.SetParent(parent, false);
            return child;
        }

        private void Cube(Transform parent, string name, Vector3 position, Vector3 size, Color color)
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = name;
            cube.transform.SetParent(parent, false);
            cube.transform.localPosition = position;
            cube.transform.localScale = size;
            var collider = cube.GetComponent<Collider>();
            if (collider != null)
            {
                collider.enabled = false;
                DestroyOwned(collider);
            }
            var renderer = cube.GetComponent<Renderer>();
            renderer.sharedMaterial = ownedMaterial;
            var properties = new MaterialPropertyBlock();
            properties.SetColor("_BaseColor", color);
            properties.SetColor("_Color", color);
            renderer.SetPropertyBlock(properties);
        }

        private static void DestroyOwned(UnityEngine.Object value)
        {
            if (value == null) return;
            if (Application.isPlaying) Destroy(value);
            else DestroyImmediate(value);
        }

        private void RetireCanvas()
        {
            if (pageCanvas == null) return;
            foreach (var p in pageCanvas.GetComponentsInChildren<ReleasePointerControl>(true)) p.Click = null;
            pageCanvas.SetActive(false);
            DestroyOwned(pageCanvas);
            pageCanvas = null;
        }

        private void RetirePage()
        {
            EndSelection();
            Array.Clear(slotColliders, 0, slotColliders.Length);
            Array.Clear(slotPointers, 0, slotPointers.Length);
            lifetime.Invalidate();
            binding = null;
            RetireCanvas();
            for (int i = 0; i < cards.Length; i++)
            {
                if (cards[i] != null) { cards[i].Clear(); cards[i].gameObject.SetActive(false); }
                cards[i] = null;
                pockets[i] = null;
            }
            if (pageRoot != null)
            {
                var surface = pageRoot.GetComponent<TabletopBinderScrollSurface>();
                if (surface != null) surface.Scroll = null;
                pageRoot.gameObject.SetActive(false);
                DestroyOwned(pageRoot.gameObject);
            }
            pageRoot = null;
        }

        public void ClearOwnedVisuals()
        {
            RetirePage();
            if (book != null)
            {
                book.gameObject.SetActive(false);
                DestroyOwned(book.gameObject);
            }
            book = null;
            DestroyOwned(ownedMaterial);
            ownedMaterial = null;
            appliedAnchor = null;
            appliedPrefab = null;
            pageIndex = 0;
        }
    }
}

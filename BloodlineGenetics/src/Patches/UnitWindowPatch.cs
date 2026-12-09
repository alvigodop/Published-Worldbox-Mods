using GeneticsPlus.UI;
using HarmonyLib;
using NeoModLoader.General;
using UnityEngine;
using UnityEngine.UI;

namespace GeneticsPlus.Patches
{
    [HarmonyPatch(typeof(UnitWindow), "OnEnable")]
    public static class UnitWindowOpenPatch
    {
        public const string BUTTON_NAME = "gp_genetics_button";
        private const float ROW_SPACING = 2f;

        public static void Postfix(UnitWindow __instance)
        {
            try { EnsureButton(__instance); }
            catch (System.Exception ex)
            {
                Debug.LogError($"{GeneticsPlusMain.LOG_TAG} EnsureButton failed: {ex}");
            }
        }

        private static void EnsureButton(UnitWindow window)
        {
            if (window == null) return;

            var fld = AccessTools.Field(typeof(UnitWindow), "_button_trait_editor");
            var traitTab = fld?.GetValue(window) as WindowMetaTab;
            if (traitTab == null) return;

            Transform parent = traitTab.transform.parent;
            if (parent == null) return;
            if (parent.Find(BUTTON_NAME) != null) return;

            var srcRt = traitTab.GetComponent<RectTransform>();
            if (srcRt == null) return;

            var go = new GameObject(BUTTON_NAME, typeof(RectTransform), typeof(Image), typeof(Button), typeof(TipButton));
            go.transform.SetParent(parent, false);
            go.transform.localScale = Vector3.one;

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = srcRt.anchorMin;
            rt.anchorMax = srcRt.anchorMax;
            rt.pivot = srcRt.pivot;
            rt.sizeDelta = srcRt.sizeDelta;

            float buttonH = srcRt.sizeDelta.y;
            float lowestY = float.MaxValue;
            foreach (Transform child in parent)
            {
                if (child == go.transform) continue;
                var crt = child.GetComponent<RectTransform>();
                if (crt == null) continue;
                if (!child.gameObject.activeInHierarchy) continue;
                if (crt.anchoredPosition.y < lowestY) lowestY = crt.anchoredPosition.y;
            }
            float ourY = (lowestY < float.MaxValue) ? (lowestY - buttonH - ROW_SPACING) : srcRt.anchoredPosition.y;
            rt.anchoredPosition = new Vector2(srcRt.anchoredPosition.x, ourY);

            var bgImg = go.GetComponent<Image>();
            Sprite frame = SpriteTextureLoader.getSprite("ui/tab_button_vertical");
            if (frame == null)
            {
                var srcImg = traitTab.GetComponent<Image>();
                if (srcImg != null) frame = srcImg.sprite;
            }
            bgImg.sprite = frame;
            bgImg.type = Image.Type.Sliced;
            bgImg.raycastTarget = true;

            var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(go.transform, false);
            iconGo.transform.localScale = Vector3.one;
            var iconRt = iconGo.GetComponent<RectTransform>();
            iconRt.anchorMin = Vector2.zero;
            iconRt.anchorMax = Vector2.one;
            iconRt.offsetMin = new Vector2(4f, 4f);
            iconRt.offsetMax = new Vector2(-4f, -4f);
            var iconImg = iconGo.GetComponent<Image>();
            Sprite dna = SpriteTextureLoader.getSprite("ui/Icons/iconHelixDNA");
            if (dna == null) dna = SpriteTextureLoader.getSprite("ui/Icons/iconGene");
            iconImg.sprite = dna;
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = bgImg;
            btn.onClick.RemoveAllListeners();
            btn.onClick.AddListener(() =>
            {
                Actor a = SelectedUnit.unit;
                if (a == null)
                {
                    WorldTip.showNow(LM.Get("gp.tip.no_unit"), pTranslate: false, "top", 2f, "#ffaa66");
                    return;
                }
                GeneticsWindow.OpenFor(a);
            });

            var tip = go.GetComponent<TipButton>();
            tip.type = "tip";
            tip.textOnClick = "gp.button.dna_title";
            tip.textOnClickDescription = "gp.button.dna_desc";
            tip.showOnClick = false;

            // Genetics opens a separate window; keep its button action rather than
            // registering it as a content tab with an inherited native callback.
            var nativeDrag = traitTab.GetComponent<DragOrderElement>();
            var rail = parent.GetComponent<DragOrderContainer>();
            if (nativeDrag != null && rail != null)
            {
                var transformField = AccessTools.Field(typeof(DragOrderElement), "main_transform");
                var draggableField = AccessTools.Field(typeof(DragOrderElement), "can_be_dragged");
                if (transformField != null && draggableField != null)
                {
                    var drag = go.AddComponent<DragOrderElement>();
                    transformField.SetValue(drag, rt);
                    draggableField.SetValue(drag, true);
                    window.StartCoroutine(ObserveRail(window, rail, drag));
                }
                else Debug.LogWarning("[GP] N4a native drag fields unavailable; keeping Genetics action.");
            }
            else Debug.LogWarning("[GP] N4a native drag rail unavailable; keeping Genetics action.");

            Debug.Log($"{GeneticsPlusMain.LOG_TAG} Genetics button injected into UnitWindow at y={ourY}.");
        }

        // Wait for native Start/layout. Do not reposition or resize a rail in flight.
        private static System.Collections.IEnumerator ObserveRail(UnitWindow window, DragOrderContainer rail, DragOrderElement drag)
        {
            yield return null;
            yield return new WaitForEndOfFrame();
            if (window == null || rail == null || drag == null || !rail.gameObject.activeInHierarchy) yield break;
            try
            {
                var ownerField = AccessTools.Field(typeof(DragOrderElement), "_container");
                var elementsField = AccessTools.Field(typeof(DragOrderContainer), "_elements");
                var activeField = AccessTools.Field(typeof(DragOrderContainer), "is_anything_dragging");
                if (activeField != null && !(bool)activeField.GetValue(rail)) rail.updateChildrenData();
                var elements = elementsField?.GetValue(rail) as System.Collections.IList;
                Debug.Log("[GP] N4a rail owner=" + (ownerField?.GetValue(drag) == rail) +
                    " registered=" + (elements != null && elements.Contains(drag)) +
                    " elements=" + (elements == null ? -1 : elements.Count));
                var frame = window.transform.Find("Background") as RectTransform;
                var railRect = rail.transform as RectTransform;
                if (frame == null || railRect == null) { Debug.Log("[GP] N4a geometry unavailable"); yield break; }
                float low = float.PositiveInfinity, high = float.NegativeInfinity;
                int count = 0;
                var corners = new Vector3[4];
                foreach (Transform child in rail.transform)
                {
                    var childRect = child as RectTransform;
                    if (childRect == null || !child.gameObject.activeInHierarchy || child.GetComponent<DragOrderElement>() == null) continue;
                    childRect.GetWorldCorners(corners);
                    foreach (var corner in corners)
                    {
                        float y = frame.InverseTransformPoint(corner).y;
                        low = Mathf.Min(low, y); high = Mathf.Max(high, y);
                    }
                    count++;
                }
                var grid = rail.GetComponent<LayoutGroup>();
                Debug.Log("[GP] N4a geometry frame=" + frame.rect + " rail=" + railRect.rect +
                    " scale=" + railRect.localScale + " active=" + count + " minY=" + low + " maxY=" + high +
                    " layout=" + (grid == null ? "none" : grid.GetType().Name));
                NativeUnitRailFit.Attach(frame, rail);
            }
            catch (System.Exception ex) { Debug.LogWarning("[GP] N4a rail diagnostic: " + ex.Message); }
        }
    }

    // Refit the game's own grid and let DragOrderContainer capture the settled
    // layout. The native drag code uses the grid metrics in canvas coordinates.
    internal sealed class NativeUnitRailFit : MonoBehaviour
    {
        const float Inset = 4f;
        const float MinimumCell = 16f;
        readonly Vector3[] corners = new Vector3[4];
        RectTransform frame, railRect, parent, viewport;
        DragOrderContainer rail;
        GridLayoutGroup grid;
        MonoBehaviour nativeScroll;
        Vector2 cell, spacing, anchorMin, anchorMax, pivot, size, position;
        TextAnchor alignment;
        GridLayoutGroup.Constraint constraint;
        int constraintCount, siblingIndex, previousCount = -1;
        float headInset, previousTop = float.NaN, previousBottom = float.NaN;
        ScrollRect scroll;

        internal static void Attach(RectTransform frame, DragOrderContainer rail)
        {
            if (frame == null || rail == null || frame.GetComponent<NativeUnitRailFit>() != null) return;
            var grid = rail.GetComponent<GridLayoutGroup>();
            var rect = rail.transform as RectTransform;
            if (grid == null || rect == null || !(rect.parent is RectTransform parent)) return;
            var fit = frame.gameObject.AddComponent<NativeUnitRailFit>();
            fit.frame = frame;
            fit.rail = rail;
            fit.grid = grid;
            fit.railRect = rect;
            fit.parent = parent;
            fit.nativeScroll = rail.scroll_rect;
            fit.cell = grid.cellSize;
            fit.spacing = grid.spacing;
            fit.alignment = grid.childAlignment;
            fit.constraint = grid.constraint;
            fit.constraintCount = grid.constraintCount;
            fit.anchorMin = rect.anchorMin;
            fit.anchorMax = rect.anchorMax;
            fit.pivot = rect.pivot;
            fit.size = rect.sizeDelta;
            fit.position = rect.anchoredPosition;
            fit.siblingIndex = rect.GetSiblingIndex();
            fit.Bounds(out _, out float top);
            fit.headInset = float.IsInfinity(top) ? Inset : Mathf.Max(Inset, frame.rect.yMax - top);
        }

        void LateUpdate()
        {
            if (rail == null || !rail.isActiveAndEnabled || rail.is_anything_dragging) return;
            int count = Bounds(out _, out _);
            if (count == 0) return;
            float top = frame.rect.yMax - headInset;
            float bottom = frame.rect.yMin + Inset;
            var canvas = frame.GetComponentInParent<Canvas>();
            Camera camera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(frame,
                new Vector2(Screen.width * .5f, Screen.height - Inset), camera, out var screenTop))
                top = Mathf.Min(top, screenTop.y);
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(frame,
                new Vector2(Screen.width * .5f, Inset), camera, out var screenBottom))
                bottom = Mathf.Max(bottom, screenBottom.y);
            if (count == previousCount && Mathf.Abs(top - previousTop) < .25f &&
                Mathf.Abs(bottom - previousBottom) < .25f) return;
            if (top <= bottom || cell.y <= 0f) return;

            float framePerCellUnit = Mathf.Abs(frame.InverseTransformVector(railRect.TransformVector(Vector3.up)).y);
            if (framePerCellUnit < .001f) return;
            float available = (top - bottom) / framePerCellUnit;
            float natural = count * cell.y + Mathf.Max(0, count - 1) * spacing.y;
            float ratio = Mathf.Clamp((available - grid.padding.vertical) / Mathf.Max(1f, natural),
                Mathf.Min(1f, MinimumCell / cell.y), 1f);
            float required = grid.padding.vertical + natural * ratio;
            previousCount = count;
            previousTop = top;
            previousBottom = bottom;

            grid.cellSize = cell * ratio;
            grid.spacing = spacing * ratio;
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 1;
            if (required > available + .25f) Scroll(top, available, required);
            else ResetRail();

            bool enabled = grid.enabled;
            grid.enabled = true;
            LayoutRebuilder.ForceRebuildLayoutImmediate(railRect);
            grid.enabled = enabled;
            if (viewport == null)
            {
                Bounds(out float actualLow, out float actualHigh);
                float delta = Mathf.Min(top - actualHigh, Mathf.Max(0f, bottom - actualLow));
                if (Mathf.Abs(delta) > .25f)
                    railRect.position += frame.TransformVector(new Vector3(0f, delta));
            }
            rail.updateChildrenData();
            Bounds(out float fittedLow, out float fittedHigh);
            Debug.Log($"[GP] N4b rail count={count} scale={ratio:F3} scroll={viewport != null} frameY={bottom:F1}..{top:F1} tabsY={fittedLow:F1}..{fittedHigh:F1}");
        }

        int Bounds(out float low, out float high)
        {
            low = float.PositiveInfinity;
            high = float.NegativeInfinity;
            int count = 0;
            foreach (Transform child in railRect)
            {
                if (!(child is RectTransform rect) || !child.gameObject.activeInHierarchy ||
                    child.GetComponent<DragOrderElement>() == null) continue;
                rect.GetWorldCorners(corners);
                foreach (var corner in corners)
                {
                    float y = frame.InverseTransformPoint(corner).y;
                    low = Mathf.Min(low, y);
                    high = Mathf.Max(high, y);
                }
                count++;
            }
            return count;
        }

        void Scroll(float top, float height, float contentHeight)
        {
            if (viewport == null)
            {
                var host = new GameObject("GeneticsNativeRailScroll", typeof(RectTransform),
                    typeof(RectMask2D), typeof(ScrollRect));
                viewport = (RectTransform)host.transform;
                viewport.SetParent(parent, false);
                viewport.SetSiblingIndex(siblingIndex);
                viewport.pivot = new Vector2(.5f, 1f);
                scroll = host.GetComponent<ScrollRect>();
                scroll.viewport = viewport;
                scroll.horizontal = false;
                scroll.vertical = true;
                scroll.movementType = ScrollRect.MovementType.Clamped;
                scroll.scrollSensitivity = cell.y;
                railRect.SetParent(viewport, false);
                railRect.anchorMin = new Vector2(0f, 1f);
                railRect.anchorMax = Vector2.one;
                railRect.pivot = new Vector2(.5f, 1f);
                railRect.anchoredPosition = Vector2.zero;
                scroll.content = railRect;
                rail.scroll_rect = scroll;
                grid.childAlignment = TextAnchor.UpperCenter;
            }

            Vector3 home = frame.InverseTransformPoint(parent.TransformPoint(
                new Vector3(parent.rect.xMin + parent.rect.width * anchorMin.x + position.x, 0f)));
            viewport.sizeDelta = new Vector2(Mathf.Max(cell.x + grid.padding.horizontal, size.x), height);
            viewport.position = frame.TransformPoint(new Vector3(home.x, top, 0f));
            railRect.sizeDelta = new Vector2(0f, contentHeight);
        }

        void ResetRail()
        {
            if (viewport != null)
            {
                railRect.SetParent(parent, false);
                railRect.SetSiblingIndex(siblingIndex);
                rail.scroll_rect = nativeScroll;
                Destroy(viewport.gameObject);
                viewport = null;
                scroll = null;
            }
            railRect.anchorMin = anchorMin;
            railRect.anchorMax = anchorMax;
            railRect.pivot = pivot;
            railRect.sizeDelta = size;
            railRect.anchoredPosition = position;
            grid.childAlignment = alignment;
            grid.constraint = constraint;
            grid.constraintCount = constraintCount;
        }
    }

}

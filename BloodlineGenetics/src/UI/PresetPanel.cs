using System.Collections.Generic;
using GeneticsPlus.Data;
using NeoModLoader.General;
using UnityEngine;
using UnityEngine.UI;

namespace GeneticsPlus.UI
{
    public class PresetPanel
    {
        private const float ROW_WIDTH = 220f;
        private const float ROW_HEIGHT = 20f;
        private const float NAV_BTN_WIDTH = 22f;
        private const float ACTION_BTN_WIDTH = 52f;
        private const float ACTION_GAP = 2f;

        private readonly GeneticsWindow _window;
        private int _index = -1;
        private Text _nameText;
        private Button _prevBtn;
        private Button _nextBtn;
        private Button _applyBtn;
        private Button _applyAllBtn;
        private Button _saveBtn;
        private Button _deleteBtn;

        public Preset CurrentPreset
        {
            get
            {
                var all = PresetStore.All;
                if (all == null || all.Count == 0 || _index < 0 || _index >= all.Count) return null;
                return all[_index];
            }
        }

        public PresetPanel(GeneticsWindow window) { _window = window; }

        public void Build(Transform parent)
        {
            BuildSelectorRow(parent);
            BuildActionsRow(parent);
            Refresh();
        }

        public void Refresh()
        {
            var all = PresetStore.All;
            int count = all?.Count ?? 0;

            if (count == 0)
            {
                _index = -1;
                if (_nameText != null) _nameText.text = LM.Get("gp.preset.none");
            }
            else
            {
                if (_index < 0) _index = 0;
                if (_index >= count) _index = count - 1;
                var p = all[_index];
                string prefix = p.IsBuiltin ? "<color=#ffcc66>★</color> " : "";
                _nameText.text = prefix + p.Name;
            }

            bool hasPreset = CurrentPreset != null;
            bool deletable = hasPreset && !CurrentPreset.IsBuiltin;
            bool hasActor = _window.CurrentActor != null;

            if (_prevBtn != null) _prevBtn.interactable = count > 1;
            if (_nextBtn != null) _nextBtn.interactable = count > 1;
            if (_applyBtn != null) _applyBtn.interactable = hasPreset && hasActor;
            if (_applyAllBtn != null) _applyAllBtn.interactable = hasPreset;
            if (_saveBtn != null) _saveBtn.interactable = hasActor;
            if (_deleteBtn != null) _deleteBtn.interactable = deletable;
        }

        private void OnPrev()
        {
            var all = PresetStore.All;
            if (all == null || all.Count == 0) return;
            _index = (_index - 1 + all.Count) % all.Count;
            Refresh();
        }

        private void OnNext()
        {
            var all = PresetStore.All;
            if (all == null || all.Count == 0) return;
            _index = (_index + 1) % all.Count;
            Refresh();
        }

        private void OnApply()
        {
            var p = CurrentPreset;
            var a = _window.CurrentActor;
            if (p == null || a == null) return;

            int n = PresetStore.Apply(p, a);
            _window.RefreshRowsForCurrentActor();
            string msg = n < 0
                ? LM.Get("gp.preset.tip.cleared")
                : string.Format(LM.Get("gp.preset.tip.applied"), p.Name, n);
            WorldTip.showNow(msg, pTranslate: false, "top", 1.8f, "#aaff88");
        }

        private void OnApplyAll()
        {
            var p = CurrentPreset;
            if (p == null) return;

            int actors = 0;
            foreach (Actor a in EnumerateSelected())
            {
                actors++;
                PresetStore.Apply(p, a);
            }
            _window.RefreshRowsForCurrentActor();

            string msg = actors == 0
                ? LM.Get("gp.preset.tip.no_selection")
                : string.Format(LM.Get("gp.preset.tip.applied_all"), p.Name, actors);
            WorldTip.showNow(msg, pTranslate: false, "top", 1.8f, actors == 0 ? "#ffaa66" : "#aaff88");
        }

        private void OnSave()
        {
            var a = _window.CurrentActor;
            if (a == null) return;

            string name = a.data?.name ?? "preset";
            var preset = PresetStore.CaptureFromActor(a, name);
            bool ok = PresetStore.Save(preset);
            if (!ok)
            {
                WorldTip.showNow(LM.Get("gp.preset.tip.save_failed"), pTranslate: false, "top", 2f, "#ffaa66");
                return;
            }
            _index = FindIndexByPath(preset.FilePath);
            Refresh();
            WorldTip.showNow(string.Format(LM.Get("gp.preset.tip.saved"), preset.Name),
                pTranslate: false, "top", 1.8f, "#aaff88");
        }

        private void OnDelete()
        {
            var p = CurrentPreset;
            if (p == null || p.IsBuiltin) return;
            string deletedName = p.Name;
            if (!PresetStore.Delete(p))
            {
                WorldTip.showNow(LM.Get("gp.preset.tip.delete_failed"), pTranslate: false, "top", 2f, "#ffaa66");
                return;
            }
            _index = -1;
            Refresh();
            WorldTip.showNow(string.Format(LM.Get("gp.preset.tip.deleted"), deletedName),
                pTranslate: false, "top", 1.8f, "#ffaa66");
        }

        private int FindIndexByPath(string path)
        {
            var all = PresetStore.All;
            if (all == null || string.IsNullOrEmpty(path)) return -1;
            for (int i = 0; i < all.Count; i++)
            {
                if (string.Equals(all[i].FilePath, path, System.StringComparison.OrdinalIgnoreCase)) return i;
            }
            return -1;
        }

        private static IEnumerable<Actor> EnumerateSelected()
        {
            if (!SelectedUnit.isSet()) yield break;
            var list = SelectedUnit.getAllSelectedList();
            if (list != null && list.Count > 0)
            {
                foreach (var a in list) if (a != null) yield return a;
            }
            else if (SelectedUnit.unit != null)
            {
                yield return SelectedUnit.unit;
            }
        }

        private void BuildSelectorRow(Transform parent)
        {
            var row = MakeRow(parent, "PresetSelector");

            _prevBtn = BuildAnchoredButton(row.transform, "Prev", "<",
                leftAligned: true, offset: 0f, width: NAV_BTN_WIDTH,
                spritePath: "ui/special/special_buttonGray", onClick: OnPrev);

            _nameText = BuildStretchedLabel(row.transform, "Name",
                leftPad: NAV_BTN_WIDTH + 2f, rightPad: NAV_BTN_WIDTH + 2f);

            _nextBtn = BuildAnchoredButton(row.transform, "Next", ">",
                leftAligned: false, offset: 0f, width: NAV_BTN_WIDTH,
                spritePath: "ui/special/special_buttonGray", onClick: OnNext);
        }

        private void BuildActionsRow(Transform parent)
        {
            var row = MakeRow(parent, "PresetActions");

            float x = 0f;
            _applyBtn = BuildAnchoredButton(row.transform, "Apply", LM.Get("gp.preset.btn.apply"),
                leftAligned: true, offset: x, width: ACTION_BTN_WIDTH,
                spritePath: "ui/special/special_buttonRed", onClick: OnApply);
            x += ACTION_BTN_WIDTH + ACTION_GAP;

            _applyAllBtn = BuildAnchoredButton(row.transform, "ApplyAll", LM.Get("gp.preset.btn.apply_all"),
                leftAligned: true, offset: x, width: ACTION_BTN_WIDTH,
                spritePath: "ui/special/special_buttonRed", onClick: OnApplyAll);

            _deleteBtn = BuildAnchoredButton(row.transform, "Delete", LM.Get("gp.preset.btn.delete"),
                leftAligned: false, offset: 0f, width: ACTION_BTN_WIDTH,
                spritePath: "ui/special/special_buttonGray", onClick: OnDelete);

            _saveBtn = BuildAnchoredButton(row.transform, "Save", LM.Get("gp.preset.btn.save"),
                leftAligned: false, offset: ACTION_BTN_WIDTH + ACTION_GAP, width: ACTION_BTN_WIDTH,
                spritePath: "ui/special/special_buttonGray", onClick: OnSave);
        }

        private static GameObject MakeRow(Transform parent, string name)
        {
            var row = new GameObject(name, typeof(RectTransform), typeof(LayoutElement));
            row.transform.SetParent(parent, false);
            row.transform.localScale = Vector3.one;

            var rt = row.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(ROW_WIDTH, ROW_HEIGHT);

            var le = row.GetComponent<LayoutElement>();
            le.preferredWidth = ROW_WIDTH;
            le.minWidth = ROW_WIDTH;
            le.preferredHeight = ROW_HEIGHT;
            le.minHeight = ROW_HEIGHT;
            le.flexibleWidth = 0f;
            le.flexibleHeight = 0f;

            return row;
        }

        private static Button BuildAnchoredButton(Transform parent, string name, string label,
            bool leftAligned, float offset, float width, string spritePath,
            UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            go.transform.localScale = Vector3.one;

            var rt = go.GetComponent<RectTransform>();
            if (leftAligned)
            {
                rt.anchorMin = new Vector2(0f, 0f);
                rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0f, 0.5f);
                rt.anchoredPosition = new Vector2(offset, 0f);
            }
            else
            {
                rt.anchorMin = new Vector2(1f, 0f);
                rt.anchorMax = new Vector2(1f, 1f);
                rt.pivot = new Vector2(1f, 0.5f);
                rt.anchoredPosition = new Vector2(-offset, 0f);
            }
            rt.sizeDelta = new Vector2(width, 0f);

            var img = go.GetComponent<Image>();
            img.sprite = SpriteTextureLoader.getSprite(spritePath);
            img.type = Image.Type.Sliced;

            var labelGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            labelGo.transform.SetParent(go.transform, false);
            labelGo.transform.localScale = Vector3.one;
            var lrt = labelGo.GetComponent<RectTransform>();
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = Vector2.zero;
            lrt.offsetMax = Vector2.zero;
            var text = labelGo.GetComponent<Text>();
            OT.InitializeCommonText(text);
            text.alignment = TextAnchor.MiddleCenter;
            text.fontSize = 9;
            text.color = Color.white;
            text.text = label;
            text.raycastTarget = false;

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(onClick);
            return btn;
        }

        private static Text BuildStretchedLabel(Transform parent, string name, float leftPad, float rightPad)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            go.transform.localScale = Vector3.one;

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.offsetMin = new Vector2(leftPad, 0f);
            rt.offsetMax = new Vector2(-rightPad, 0f);

            var bg = go.GetComponent<Image>();
            bg.sprite = SpriteTextureLoader.getSprite("ui/special/special_buttonGray");
            bg.type = Image.Type.Sliced;
            bg.raycastTarget = false;

            var textGo = new GameObject("Text", typeof(RectTransform), typeof(Text));
            textGo.transform.SetParent(go.transform, false);
            textGo.transform.localScale = Vector3.one;
            var trt = textGo.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(4f, 0f);
            trt.offsetMax = new Vector2(-4f, 0f);

            var text = textGo.GetComponent<Text>();
            OT.InitializeCommonText(text);
            text.alignment = TextAnchor.MiddleCenter;
            text.fontSize = 10;
            text.color = Color.white;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.raycastTarget = false;
            text.supportRichText = true;
            return text;
        }
    }
}

using GeneticsPlus.Data;
using NeoModLoader.General;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace GeneticsPlus.UI
{
    public static class TraitRow
    {
        public const float ROW_WIDTH = 220f;
        public const float ROW_HEIGHT = 22f;
        public const float ICON_SIZE = 20f;
        public const float SLIDER_WIDTH = 140f;
        public const float SLIDER_HEIGHT = 14f;
        public const float VALUE_WIDTH = 42f;
        public const float SIDE_PAD = 4f;

        public class Handle
        {
            public Actor Actor;
            public ActorTrait Trait;
            public GameObject Row;
            public Slider Slider;
            public Text Value;

            public void SetValue(float v)
            {
                v = Mathf.Clamp01(v);
                if (Slider != null) Slider.value = v;
                if (Value != null) Value.text = $"{(int)(v * 100f + 0.5f)}%";
                GeneticsStore.SetChance(Actor, Trait.id, v);
            }
        }

        public static Handle Build(Actor actor, ActorTrait trait, Transform parent)
        {
            if (actor == null || trait == null) return null;

            var row = new GameObject($"Row_{trait.id}", typeof(RectTransform), typeof(LayoutElement));
            row.transform.SetParent(parent, false);
            row.transform.localScale = Vector3.one;

            var rt = row.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(ROW_WIDTH, ROW_HEIGHT);

            var le = row.GetComponent<LayoutElement>();
            le.preferredHeight = ROW_HEIGHT;
            le.minHeight = ROW_HEIGHT;
            le.preferredWidth = ROW_WIDTH;
            le.minWidth = ROW_WIDTH;
            le.flexibleHeight = 0f;
            le.flexibleWidth = 0f;

            var handle = new Handle { Actor = actor, Trait = trait, Row = row };

            BuildIcon(trait, row.transform);
            handle.Value = BuildValueLabel(row.transform);
            handle.Slider = BuildSlider(actor, trait, row.transform, handle.Value);

            float initial = GeneticsStore.HasChance(actor, trait.id)
                ? GeneticsStore.GetChance(actor, trait.id, 0f)
                : 0f;
            handle.Slider.value = initial;
            handle.Value.text = $"{(int)(initial * 100f + 0.5f)}%";

            return handle;
        }

        private static void BuildIcon(ActorTrait trait, Transform parent)
        {
            var go = new GameObject("Icon", typeof(RectTransform), typeof(Image), typeof(Button), typeof(TipButton));
            go.transform.SetParent(parent, false);
            go.transform.localScale = Vector3.one;

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 0.5f);
            rt.anchorMax = new Vector2(0f, 0.5f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = new Vector2(SIDE_PAD, 0f);
            rt.sizeDelta = new Vector2(ICON_SIZE, ICON_SIZE);

            var img = go.GetComponent<Image>();
            Sprite icon = !string.IsNullOrEmpty(trait.path_icon)
                ? SpriteTextureLoader.getSprite(trait.path_icon)
                : null;
            if (icon == null) icon = SpriteTextureLoader.getSprite("ui/Icons/iconGene");
            img.sprite = icon;
            img.preserveAspect = true;
            img.raycastTarget = true;

            var btn = go.GetComponent<Button>();
            btn.transition = Selectable.Transition.None;

            var tip = go.GetComponent<TipButton>();
            tip.type = "tip";
            tip.textOnClick = trait.getLocaleID() ?? trait.id;
            tip.textOnClickDescription = trait.getDescriptionID();
            tip.showOnClick = false;
        }

        private static Text BuildValueLabel(Transform parent)
        {
            var go = new GameObject("Value", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            go.transform.localScale = Vector3.one;

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(1f, 0.5f);
            rt.anchorMax = new Vector2(1f, 0.5f);
            rt.pivot = new Vector2(1f, 0.5f);
            rt.anchoredPosition = new Vector2(-SIDE_PAD, 0f);
            rt.sizeDelta = new Vector2(VALUE_WIDTH, ROW_HEIGHT - 2);

            var text = go.GetComponent<Text>();
            OT.InitializeCommonText(text);
            text.alignment = TextAnchor.MiddleRight;
            text.fontSize = 9;
            text.color = Color.white;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;

            return text;
        }

        private static Slider BuildSlider(Actor actor, ActorTrait trait, Transform parent, Text valText)
        {
            var go = new GameObject("Slider", typeof(RectTransform), typeof(Slider));
            go.transform.SetParent(parent, false);
            go.transform.localScale = Vector3.one;

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 0.5f);
            rt.anchorMax = new Vector2(0f, 0.5f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = new Vector2(SIDE_PAD + ICON_SIZE + 4f, 0f);
            rt.sizeDelta = new Vector2(SLIDER_WIDTH, SLIDER_HEIGHT);

            var bgGo = new GameObject("Background", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(go.transform, false);
            bgGo.transform.localScale = Vector3.one;
            var bgRt = bgGo.GetComponent<RectTransform>();
            bgRt.anchorMin = new Vector2(0f, 0.25f);
            bgRt.anchorMax = new Vector2(1f, 0.75f);
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;
            var bgImg = bgGo.GetComponent<Image>();
            bgImg.sprite = SpriteTextureLoader.getSprite("ui/special/special_buttonGray");
            bgImg.type = Image.Type.Sliced;

            var fillAreaGo = new GameObject("Fill Area", typeof(RectTransform));
            fillAreaGo.transform.SetParent(go.transform, false);
            fillAreaGo.transform.localScale = Vector3.one;
            var faRt = fillAreaGo.GetComponent<RectTransform>();
            faRt.anchorMin = new Vector2(0f, 0.25f);
            faRt.anchorMax = new Vector2(1f, 0.75f);
            faRt.offsetMin = new Vector2(5f, 0f);
            faRt.offsetMax = new Vector2(-5f, 0f);

            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(fillAreaGo.transform, false);
            fillGo.transform.localScale = Vector3.one;
            var fillRt = fillGo.GetComponent<RectTransform>();
            fillRt.anchorMin = new Vector2(0f, 0f);
            fillRt.anchorMax = new Vector2(1f, 1f);
            fillRt.offsetMin = Vector2.zero;
            fillRt.offsetMax = Vector2.zero;
            var fillImg = fillGo.GetComponent<Image>();
            fillImg.sprite = SpriteTextureLoader.getSprite("ui/special/special_buttonRed");
            fillImg.type = Image.Type.Sliced;

            var handleAreaGo = new GameObject("Handle Slide Area", typeof(RectTransform));
            handleAreaGo.transform.SetParent(go.transform, false);
            handleAreaGo.transform.localScale = Vector3.one;
            var haRt = handleAreaGo.GetComponent<RectTransform>();
            haRt.anchorMin = new Vector2(0f, 0f);
            haRt.anchorMax = new Vector2(1f, 1f);
            haRt.offsetMin = new Vector2(5f, 0f);
            haRt.offsetMax = new Vector2(-5f, 0f);

            var handleGo = new GameObject("Handle", typeof(RectTransform), typeof(Image));
            handleGo.transform.SetParent(handleAreaGo.transform, false);
            handleGo.transform.localScale = Vector3.one;
            var hRt = handleGo.GetComponent<RectTransform>();
            hRt.anchorMin = new Vector2(0f, 0f);
            hRt.anchorMax = new Vector2(0f, 1f);
            hRt.sizeDelta = new Vector2(10f, 0f);
            var hImg = handleGo.GetComponent<Image>();
            hImg.sprite = SpriteTextureLoader.getSprite("ui/special/special_buttonRed");
            hImg.type = Image.Type.Sliced;

            var slider = go.GetComponent<Slider>();
            slider.targetGraphic = hImg;
            slider.fillRect = fillRt;
            slider.handleRect = hRt;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.wholeNumbers = false;

            Actor localActor = actor;
            string localTraitId = trait.id;
            Text localVal = valText;

            slider.onValueChanged.AddListener((UnityAction<float>)(v =>
            {
                GeneticsStore.SetChance(localActor, localTraitId, v);
                if (localVal != null) localVal.text = $"{(int)(v * 100f + 0.5f)}%";
            }));

            return slider;
        }
    }
}

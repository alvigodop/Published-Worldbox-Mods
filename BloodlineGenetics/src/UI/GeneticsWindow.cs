using System;
using System.Collections;
using System.Collections.Generic;
using GeneticsPlus.Data;
using HarmonyLib;
using NeoModLoader.api;
using NeoModLoader.General;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace GeneticsPlus.UI
{
    public class GeneticsWindow : AbstractWideWindow<GeneticsWindow>
    {
        public const string WINDOW_ID = "gp_genetics";

        private static Actor _pendingTarget;
        private static MapStats _birthReturnWorld;
        private static long _birthReturnId;

        internal static void RememberBirthSubject(Actor actor)
        {
            _birthReturnWorld = World.world?.map_stats;
            _birthReturnId = actor.data.id;
        }

        static Actor TakeBirthSubject()
        {
            MapStats world = _birthReturnWorld;
            _birthReturnWorld = null;
            if (world == null || !ReferenceEquals(world, World.world?.map_stats)) return null;
            var actor = World.world?.units?.get(_birthReturnId);
            return actor != null && actor.isAlive() ? actor : null;
        }
        private Actor _currentActor;

        public const float ROW_WIDTH = 220f;

        private Text _headerText;
        private Button _applyAllButton;
        private Image _propagateIcon;
        private PresetPanel _presetPanel;
        private readonly List<TraitRow.Handle> _rows = new List<TraitRow.Handle>();

        public Actor CurrentActor => _currentActor;

        public static void OpenFor(Actor actor)
        {
            if (actor == null)
            {
                WorldTip.showNow(LM.Get("gp.tip.no_unit"), pTranslate: false, "top", 2f, "#ffaa66");
                return;
            }
            _birthReturnWorld = null;
            _pendingTarget = actor;
            ScrollWindow.showWindow(WINDOW_ID);
        }

        protected override void Init()
        {
            var scrollWindow = GetComponent<ScrollWindow>();
            ApplyTitleFix(scrollWindow);
            RewireBackButton(scrollWindow);

            var headerGo = new GameObject("HeaderText", typeof(RectTransform), typeof(Text), typeof(LayoutElement));
            headerGo.transform.SetParent(ContentTransform, false);
            headerGo.transform.localScale = Vector3.one;

            var headerRt = headerGo.GetComponent<RectTransform>();
            headerRt.anchorMin = new Vector2(0.5f, 1f);
            headerRt.anchorMax = new Vector2(0.5f, 1f);
            headerRt.pivot = new Vector2(0.5f, 1f);
            headerRt.sizeDelta = new Vector2(ROW_WIDTH, 22f);

            _headerText = headerGo.GetComponent<Text>();
            OT.InitializeCommonText(_headerText);
            _headerText.alignment = TextAnchor.MiddleCenter;
            _headerText.fontSize = 11;
            _headerText.color = Color.white;
            _headerText.text = LM.Get("gp.window.prompt_select");

            var headerLe = headerGo.GetComponent<LayoutElement>();
            headerLe.preferredHeight = 22f;
            headerLe.minHeight = 22f;

            BuildPropagateToggle();
            BirthPolicyWindow.AttachGear(BackgroundTransform, () => _currentActor);
            BuildApplyAllButton();

            _presetPanel = new PresetPanel(this);
            _presetPanel.Build(ContentTransform);

            var vlg = ContentTransform.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.childControlWidth = false;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = false;
            vlg.childForceExpandHeight = false;
            vlg.spacing = 2f;
            vlg.padding = new RectOffset(2, 2, 4, 4);

            var fitter = ContentTransform.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;

            Debug.Log($"{GeneticsPlusMain.LOG_TAG} GeneticsWindow Init complete.");
        }

        private void BuildApplyAllButton()
        {
            var go = new GameObject("ApplyAll", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(ContentTransform, false);
            go.transform.localScale = Vector3.one;

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(ROW_WIDTH, 20f);

            var le = go.GetComponent<LayoutElement>();
            le.preferredHeight = 20f;
            le.minHeight = 20f;
            le.preferredWidth = ROW_WIDTH;
            le.minWidth = ROW_WIDTH;
            le.flexibleHeight = 0f;
            le.flexibleWidth = 0f;

            var img = go.GetComponent<Image>();
            img.sprite = SpriteTextureLoader.getSprite("ui/special/special_buttonRed");
            img.type = Image.Type.Sliced;

            var labelGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            labelGo.transform.SetParent(go.transform, false);
            labelGo.transform.localScale = Vector3.one;
            var lrt = labelGo.GetComponent<RectTransform>();
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = Vector2.zero;
            lrt.offsetMax = Vector2.zero;
            var label = labelGo.GetComponent<Text>();
            OT.InitializeCommonText(label);
            label.alignment = TextAnchor.MiddleCenter;
            label.fontSize = 10;
            label.color = Color.white;
            label.text = LM.Get("gp.btn.apply_all");

            _applyAllButton = go.GetComponent<Button>();
            _applyAllButton.targetGraphic = img;
            _applyAllButton.onClick.AddListener(OnApplyAllClicked);
        }

        private void BuildPropagateToggle()
        {
            var go = new GameObject("PropagateToggle", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(ContentTransform, false);
            go.transform.localScale = Vector3.one;

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(ROW_WIDTH, 20f);

            var le = go.GetComponent<LayoutElement>();
            le.preferredHeight = 20f;
            le.minHeight = 20f;
            le.preferredWidth = ROW_WIDTH;
            le.minWidth = ROW_WIDTH;
            le.flexibleHeight = 0f;
            le.flexibleWidth = 0f;

            var bg = go.GetComponent<Image>();
            bg.sprite = SpriteTextureLoader.getSprite("ui/special/special_buttonGray");
            bg.type = Image.Type.Sliced;

            var iconGo = new GameObject("Check", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(go.transform, false);
            iconGo.transform.localScale = Vector3.one;
            var iconRt = iconGo.GetComponent<RectTransform>();
            iconRt.anchorMin = new Vector2(0f, 0.5f);
            iconRt.anchorMax = new Vector2(0f, 0.5f);
            iconRt.pivot = new Vector2(0f, 0.5f);
            iconRt.anchoredPosition = new Vector2(4f, 0f);
            iconRt.sizeDelta = new Vector2(16f, 16f);
            _propagateIcon = iconGo.GetComponent<Image>();
            _propagateIcon.sprite = SpriteTextureLoader.getSprite("ui/icons/iconOff");
            _propagateIcon.preserveAspect = true;
            _propagateIcon.raycastTarget = false;

            var labelGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            labelGo.transform.SetParent(go.transform, false);
            labelGo.transform.localScale = Vector3.one;
            var lrt = labelGo.GetComponent<RectTransform>();
            lrt.anchorMin = new Vector2(0f, 0f);
            lrt.anchorMax = new Vector2(1f, 1f);
            lrt.offsetMin = new Vector2(24f, 0f);
            lrt.offsetMax = new Vector2(-4f, 0f);
            var label = labelGo.GetComponent<Text>();
            OT.InitializeCommonText(label);
            label.alignment = TextAnchor.MiddleCenter;
            label.fontSize = 10;
            label.color = Color.white;
            label.text = LM.Get("gp.btn.auto_inherit");
            label.raycastTarget = false;

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = bg;
            btn.onClick.AddListener(OnPropagateClicked);
        }

        private void OnPropagateClicked()
        {
            if (_currentActor == null) return;
            bool current = GeneticsStore.GetPropagate(_currentActor);
            bool next = !current;
            GeneticsStore.SetPropagate(_currentActor, next);
            RefreshPropagateIcon(next);
            WorldTip.showNow(
                LM.Get(next ? "gp.tip.auto_on" : "gp.tip.auto_off"),
                pTranslate: false, "top", 1.5f, next ? "#aaff88" : "#ffaa66");
        }

        private void RefreshPropagateIcon(bool on)
        {
            if (_propagateIcon == null) return;
            _propagateIcon.sprite = SpriteTextureLoader.getSprite(on ? "ui/icons/iconOn" : "ui/icons/iconOff");
        }

        private void OnApplyAllClicked()
        {
            if (_currentActor == null) return;
            foreach (var h in _rows)
            {
                h.SetValue(1f);
            }
            WorldTip.showNow(string.Format(LM.Get("gp.tip.all_100"), _currentActor.data?.name ?? "?"),
                pTranslate: false, "top", 1.5f, "#aaff88");
        }

        public override void OnNormalEnable()
        {
            var scrollWindow = GetComponent<ScrollWindow>();
            ApplyTitleFix(scrollWindow);
            RewireBackButton(scrollWindow);

            ClearRows();

            Actor a = _pendingTarget ?? TakeBirthSubject() ?? SelectedUnit.unit;
            _pendingTarget = null;
            _currentActor = a;

            if (a == null || a.data == null)
            {
                _headerText.text = $"<color=#ffaa66>{LM.Get("gp.window.no_unit")}</color>";
                return;
            }

            string name = a.data.name ?? "?";
            string race = a.asset?.id ?? a.data.asset_id ?? "?";
            var traits = a.getTraits();
            int traitCount = traits?.Count ?? 0;
            string traitsLine = string.Format(LM.Get("gp.window.traits_count"), traitCount);
            _headerText.text = $"<color=#aaffaa>{name}</color>  <size=9>({race}, {traitsLine})</size>";

            RefreshPropagateIcon(GeneticsStore.GetPropagate(a));

            PresetStore.Reload();
            _presetPanel?.Refresh();

            if (traits == null) return;

            int built = 0;
            foreach (var t in traits)
            {
                if (t == null) continue;
                var handle = TraitRow.Build(a, t, ContentTransform);
                if (handle != null)
                {
                    _rows.Add(handle);
                    built++;
                }
            }

            Debug.Log($"{GeneticsPlusMain.LOG_TAG} GeneticsWindow populated for {name}: {built} row(s).");
        }

        public void RefreshRowsForCurrentActor()
        {
            if (_currentActor == null) return;
            ClearRows();
            var traits = _currentActor.getTraits();
            if (traits != null)
            {
                foreach (var t in traits)
                {
                    if (t == null) continue;
                    var handle = TraitRow.Build(_currentActor, t, ContentTransform);
                    if (handle != null) _rows.Add(handle);
                }
            }
            RefreshPropagateIcon(GeneticsStore.GetPropagate(_currentActor));
        }

        public override void OnNormalDisable()
        {
            ClearRows();
            _currentActor = null;
        }

        private static void RewireBackButton(ScrollWindow scrollWindow)
        {
            if (scrollWindow == null) return;

            var containerField = AccessTools.Field(typeof(ScrollWindow), "_back_button_container");
            var container = containerField?.GetValue(scrollWindow) as GameObject;
            if (container != null) container.SetActive(false);

            if (scrollWindow.previous_window_icon != null)
                scrollWindow.previous_window_icon.gameObject.SetActive(false);
        }

        private static void ApplyTitleFix(ScrollWindow scrollWindow)
        {
            if (scrollWindow == null || scrollWindow.titleText == null) return;
            var titleGo = scrollWindow.titleText.gameObject;
            var localized = titleGo.GetComponent<LocalizedText>();
            if (localized != null)
            {
                localized.autoField = false;
                localized.enabled = false;
                Object.Destroy(localized);
            }
            scrollWindow.titleText.text = LM.Get("gp.window.title");
        }

        private void ClearRows()
        {
            foreach (var h in _rows)
            {
                if (h?.Row != null) Object.Destroy(h.Row);
            }
            _rows.Clear();
        }
    }


    public sealed class BirthPolicyWindow : AbstractWideWindow<BirthPolicyWindow>
    {
        internal const string Id = "gp_birth_rules";
        const float Width = 208f;
        const float ViewWidth = 216f;
        const float ViewHeight = 276f;
        const string GearTitle = "gp.birth_rules.title";
        const string GearDescription = "gp.birth_rules.description";
        const string Gray = "ui/special/special_buttonGray";
        const string Slot = "ui/special/windowInnerSlicedRound";
        const string GearIcon = "ui/Icons/iconOptions";
        const string TraitIcon = "ui/Icons/iconTraits";
        const string BloodlineIcon = "ui/Icons/iconGene";
        const string Red = "ui/special/special_buttonRed";
        static readonly List<string> DeclarationPickerKinds = CreateDeclarationPickerKinds();
        const int ChoiceLimit = 160;
        static readonly Color Gold = new Color(1f, .66f, .15f);
        static readonly Color Ink = new Color(.96f, .95f, .91f);
        static readonly Color Muted = new Color(.81f, .78f, .71f);
        static readonly string[] RequirementKinds =
        {
            "Trait", "Bloodline", "Subspecies", "Clan", "Culture", "Religion", "Language",
            "Kingdom", "City", "Family"
        };

        enum Screen { Rules, Bloodlines, ChooseRequirement, ChooseDeclaration }
        sealed class Choice
        {
            public string Name, Trait;
            public long Id;
            public string Label => Id > 0 ? Name + " #" + Id : Name;
        }

        MapStats _world;
        long _actorId;
        Screen _screen;
        string _kind, _search = "";
        bool _newborn, _negated;
        ScrollRect _scroll;
        bool _ready;
        RectTransform _fixedControls;
        readonly List<Choice> _choices = new List<Choice>();
        IReadOnlyList<string> Kinds => _screen == Screen.ChooseDeclaration ? DeclarationPickerKinds : RequirementKinds;

        static List<string> CreateDeclarationPickerKinds()
        {
            var kinds = new List<string> { "Trait" };
            kinds.AddRange(BirthPolicyLogic.DeclarationKinds);
            return kinds;
        }

        internal static void AttachGear(Transform background, Func<Actor> subject)
        {
            LM.AddToCurrentLocale(GearTitle, "Birth rules & Bloodline");
            LM.AddToCurrentLocale(GearDescription, "Requirements for inheritance, offspring declarations and family bloodlines");
            var go = new GameObject("BirthRulesGear", typeof(RectTransform), typeof(Image), typeof(Button), typeof(TipButton));
            var tab = (RectTransform)go.transform;
            tab.SetParent(background, false);
            tab.anchorMin = tab.anchorMax = tab.pivot = new Vector2(0f, 1f);
            // Use the upper side rail where the native window places its auxiliary tabs.
            tab.anchoredPosition = new Vector2(-22f, -38f);
            tab.sizeDelta = new Vector2(22f, 22f);
            var backgroundImage = go.GetComponent<Image>();
            backgroundImage.sprite = SpriteTextureLoader.getSprite("ui/tab_button_vertical");
            backgroundImage.type = Image.Type.Sliced;
            var icon = new GameObject("Icon", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            icon.transform.SetParent(tab, false);
            icon.rectTransform.sizeDelta = new Vector2(14f, 14f);
            icon.sprite = SpriteTextureLoader.getSprite(GearIcon);
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            var tip = go.GetComponent<TipButton>();
            tip.textOnClick = GearTitle;
            tip.textOnClickDescription = GearDescription;
            var button = go.GetComponent<Button>();
            button.targetGraphic = backgroundImage;
            button.onClick.AddListener(() =>
            {
                Open(subject());
            });
            var traitGroup = Resources.Load<ActorTraitGroupElement>("ui/unit_window_elements/ActorTraitGroup");
            var traitButton = Resources.Load<ActorTraitEditorButton>("ui/unit_window_elements/ActorTraitEditorButton");
            NativeRuleUi.TryBind();
            Debug.Log($"[GP] Birth UI: external gear={icon.sprite != null} rail={backgroundImage.sprite != null} native group={traitGroup != null} native trait button={traitButton != null}.");
        }

        internal static void Register()
        {
            if (Instance != null) return;
            LM.AddToCurrentLocale(Id + " Title", "Birth rules & Bloodline");
            CreateAndInit(Id, new Vector2(248f, 316f));
        }

        internal static void Open(Actor actor)
        {
            if (actor?.data == null || !actor.isAlive() || World.world?.map_stats == null)
            {
                return;
            }
            if (Instance == null || !Instance._ready || !NativeRuleUi.TryBind())
            {
                WorldTip.showNow("Birth Rules could not initialize. Check the game log and Meta Rules compatibility.", pTranslate: false, "top", 3f, "#ffaa66");
                return;
            }
            if (ScrollWindow.isAnimationActive())
            {
                return;
            }

            Instance._world = World.world.map_stats;
            Instance._actorId = actor.data.id;
            Instance._screen = Screen.Rules;
            GeneticsWindow.RememberBirthSubject(actor);
            if (ScrollWindow.isCurrentWindow(Id)) Instance.Draw();
            else ScrollWindow.showWindow(Id);
        }

        Actor Subject()
        {
            if (_world == null || !ReferenceEquals(_world, World.world?.map_stats)) return null;
            Actor actor = World.world?.units?.get(_actorId);
            return actor != null && actor.isAlive() && actor.data?.id == _actorId ? actor : null;
        }

        protected override void Init()
        {
            var body = (RectTransform)ContentTransform;
            // NeoModLoader initializes the clone before it is active in the scene.
            var view = BackgroundTransform.Find("Scroll View") as RectTransform;
            _scroll = view != null ? view.GetComponent<ScrollRect>() : null;
            if (_scroll == null || _scroll.viewport == null || !body.IsChildOf(_scroll.viewport))
            {
                Debug.LogError("[GP] Birth UI: native scroll view or content missing; navigation remains disabled.");
                return;
            }
            _scroll.content = body;
            _scroll.horizontal = false;
            _scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;

            view.anchorMin = view.anchorMax = view.pivot = new Vector2(.5f, .5f);
            var viewport = _scroll.viewport;
            viewport.anchorMin = Vector2.zero;
            viewport.anchorMax = Vector2.one;
            viewport.offsetMin = viewport.offsetMax = Vector2.zero;
            body.anchorMin = new Vector2(0f, 1f);
            body.anchorMax = Vector2.one;
            body.pivot = new Vector2(.5f, 1f);
            body.sizeDelta = body.anchoredPosition = Vector2.zero;
            var stack = body.GetComponent<VerticalLayoutGroup>() ?? body.gameObject.AddComponent<VerticalLayoutGroup>();
            stack.padding = new RectOffset(4, 4, 3, 8);
            stack.childAlignment = TextAnchor.UpperCenter;
            stack.spacing = 5f;
            stack.childControlWidth = stack.childControlHeight = false;
            stack.childForceExpandWidth = stack.childForceExpandHeight = false;
            var fitter = body.GetComponent<ContentSizeFitter>() ?? body.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            view.Find("Scrollbar Horizontal")?.gameObject.SetActive(false);
            if (view.Find("Scrollbar Vertical Mask") is RectTransform mask)
            {
                mask.anchorMin = new Vector2(1f, 0f);
                mask.anchorMax = Vector2.one;
                mask.pivot = new Vector2(.5f, .5f);
                mask.sizeDelta = new Vector2(17.4f, -8f);
                mask.anchoredPosition = new Vector2(8.7f, 0f);
                if (mask.Find("Scrollbar Vertical") is RectTransform bar)
                {
                    bar.anchorMin = Vector2.zero;
                    bar.anchorMax = Vector2.one;
                    bar.sizeDelta = new Vector2(-.2f, 0f);
                    bar.anchoredPosition = Vector2.zero;
                    if (bar.Find("Background") is RectTransform track)
                    {
                        track.anchorMin = new Vector2(.5f, 0f);
                        track.anchorMax = new Vector2(.5f, 1f);
                        track.sizeDelta = new Vector2(36f, 0f);
                        track.anchoredPosition = new Vector2(-4.3f, 0f);
                    }
                }
            }
            _fixedControls = new GameObject("BirthPickerHeader", typeof(RectTransform)).GetComponent<RectTransform>();
            _fixedControls.SetParent(BackgroundTransform, false);
            _fixedControls.sizeDelta = new Vector2(Width, 0);
            _fixedControls.anchorMin = _fixedControls.anchorMax = new Vector2(.5f, 1f);
            _fixedControls.pivot = new Vector2(.5f, 1f);
            _fixedControls.anchoredPosition = new Vector2(0f, -23f);
            SizeView(0);
            _ready = true;
        }

        public override void OnNormalEnable() { if (_ready) Draw(); }
        public override void OnNormalDisable() => Tooltip.hideTooltip();

        void Draw()
        {
            try
            {
                Render();
            }
            catch (Exception error)
            {
                Debug.LogError("[GP] Birth UI render failed on " + _screen + ": " + error);
                Clear(ContentTransform);
                Clear(_fixedControls);
                SizeView(0);
                Message("Birth Rules could not render. See the game log for details.", 28);
            }
        }

        void Render()
        {
            Clear(ContentTransform);
            Clear(_fixedControls);
            Actor actor = Subject();
            if (actor == null)
            {
                SizeView(0);
                Message("This character is no longer available.", 24);
                return;
            }
            switch (_screen)
            {
                case Screen.Rules:
                    SizeView(0);
                    DrawRules(actor);
                    break;
                case Screen.Bloodlines:
                    SizeView(22);
                    Subheading("Bloodline");
                    DrawBloodlines(actor);
                    break;
                default:
                    DrawPicker(actor);
                    break;
            }
            ResetScroll();
        }

        void Show(Screen screen)
        {
            if (Subject() == null) return;
            _screen = screen;
            _search = "";
            _newborn = _negated = false;
            _kind = screen == Screen.ChooseDeclaration || screen == Screen.ChooseRequirement ? Kinds[0] : null;
            Draw();
        }

        void SizeView(float inset)
        {
            var view = (RectTransform)_scroll.transform;
            view.sizeDelta = new Vector2(ViewWidth, ViewHeight - inset);
            view.anchoredPosition = new Vector2(0f, -3f - inset / 2f);
        }

        void ResetScroll()
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)ContentTransform);
            _scroll.StopMovement();
            _scroll.verticalNormalizedPosition = 1f;
        }

        void DrawRules(Actor actor)
        {
            BirthPolicy policy = BirthPolicyStore.Read(actor);
            if (policy == null)
            {
                Message("This saved policy could not be read.", 24);
                return;
            }

            var header = Block("CharacterHeader", 48);
            Label(header, actor.getName(), 0, 0, Width, 16, 11, Ink, TextAnchor.MiddleCenter);
            bool auto = GeneticsStore.GetPropagate(actor);
            Command(header, auto ? "● Auto-inherit on" : "Auto-inherit off", 2, 20, 100, 19, () =>
            {
                Actor target = Subject();
                if (target == null) return;
                GeneticsStore.SetPropagate(target, !GeneticsStore.GetPropagate(target));
                Draw();
            }, skin: auto ? Red : Gray);
            Command(header, "Bloodline  ›", 106, 20, 100, 19, () => Show(Screen.Bloodlines));
            if (!GeneticsPlus.Patches.MetaPolicyBridge.Ready())
                Message("Meta Rules is required to apply trait and group checks.", 24);

            int declarationCount = policy.Declarations.Count + policy.TraitDeclarations.Count;
            var declarations = NativeRuleUi.Group(ContentTransform, "Declarations", Gold, declarationCount);
            NativeRuleUi.SetCellSize(declarations, new Vector2(36, 36));
            foreach (BirthDeclaration effect in policy.Declarations)
            {
                string label = effect.Label ?? "#" + effect.Id;
                Action remove = () => Change(p => p.Declarations.RemoveAll(d => d.Kind == effect.Kind && d.Id == effect.Id) > 0);
                var card = NativeRuleUi.Box(declarations.Grid, 0, 0, 36, 36, "Declaration");
                Symbol(card, effect.Kind, label, effect.Id, 32, () => ShowKind(Screen.ChooseDeclaration, effect.Kind));
                Command(card, "×", 23, 0, 13, 12, remove, "Remove " + label);
            }
            foreach (string id in policy.TraitDeclarations)
            {
                ActorTrait trait = AssetManager.traits?.get(id);
                string label = trait?.getTranslatedName() ?? id;
                var card = NativeRuleUi.Box(declarations.Grid, 0, 0, 36, 36, "TraitDeclaration");
                if (trait != null)
                    NativeRuleUi.TraitButton(card, trait, false, () => ShowKind(Screen.ChooseDeclaration, "Trait"));
                else
                    Label(card, "?", 0, 0, 24, 32, 9, Muted, TextAnchor.MiddleCenter);
                Command(card, "×", 23, 0, 13, 12, () => Change(p => p.TraitDeclarations.Remove(id)), "Remove " + label);
            }
            Command(declarations.Grid, "+", 0, 0, 24, 24, () => Show(Screen.ChooseDeclaration), "Declare a trait or group");
            Message("Traits and groups granted to eligible newborns.", 15);

            var requirements = NativeRuleUi.Group(ContentTransform, "Requirements", Gold, policy.Requirements.Count);
            float rowWidth = NativeRuleUi.MakeList(requirements);
            foreach (BirthRequirement condition in policy.Requirements)
            {
                string title = condition.Label ?? condition.Trait ?? condition.Kind;
                string scope = (condition.Newborn ? "Newborn" : "Parent") + (condition.Negated ? " · Must not match" : " · Must match");
                var row = NativeRuleUi.Surface(requirements.Grid, Slot, 0, 0, rowWidth, 25);
                Sprite graphic = condition.Kind == "Trait" ? AssetManager.traits.get(condition.Trait)?.getSprite() : NativeRuleUi.KindSprite(condition.Kind);
                if (condition.Kind == "Bloodline" && Bloodlines.TryGet(condition.Id, out BloodlineRecord group))
                    graphic = Bloodlines.Icon(group);
                if (graphic != null) NativeRuleUi.Picture(row, graphic, 4, 4, 16, 16);
                Label(row, title, 24, 1, rowWidth - 51, 12, 8, Ink);
                Label(row, scope, 24, 13, rowWidth - 51, 10, 7, Muted);
                NativeRuleUi.Tip(row, () => title, () => scope);
                Command(row, "×", rowWidth - 23, 4, 18, 17,
                    () => Change(p => p.Requirements.RemoveAll(r => Same(r, condition)) > 0), "Remove " + title);
            }
            var add = Command(requirements.Grid, "+  Add requirement", 0, 0, rowWidth, 19,
                () => Show(Screen.ChooseRequirement));
            add.GetComponent<Button>().interactable = policy.Requirements.Count < 24;
            Message("Every requirement must pass at birth.", 16);
            actor.data.get("gp_birth_policy_last_refusals", out string refused, "");
            if (!string.IsNullOrEmpty(refused)) Message("At this creature’s birth · " + refused, 44);
        }

        void ShowKind(Screen screen, string kind)
        {
            _screen = screen;
            _kind = kind;
            _search = "";
            Draw();
        }

        void DrawBloodlines(Actor actor)
        {
            var memberships = Bloodlines.Membership(actor);
            var group = NativeRuleUi.Group(ContentTransform, actor.getName(), Gold, memberships.Count);
            float rowWidth = NativeRuleUi.MakeList(group);
            foreach (BloodlineRecord record in Bloodlines.Groups(Bloodlines.Race(actor)))
            {
                if (!memberships.Contains(record.Founder)) continue;
                var row = NativeRuleUi.Surface(group.Grid, Slot, 0, 0, rowWidth, 30);
                var sprite = Bloodlines.Icon(record);
                if (sprite != null) NativeRuleUi.Picture(row, sprite, 3, 3, 24, 24);
                Label(row, record.Name, 32, 0, rowWidth - 38, 30, 9, Ink);
            }
            if (memberships.Count == 0) Message("No recorded bloodline.", 20);
            Message("Membership follows known ancestry within the same base race.", 22);
            if (actor.data.id <= 0 || Bloodlines.TryGet(actor.data.id, out _)) return;
            Command(Block("FoundBloodline", 22), "Found a bloodline from this character", 0, 0, Width, 20, () =>
            {
                Actor founder = Subject();
                if (founder == null) return;
                if (Bloodlines.Found(founder) == null)
                    WorldTip.showNow("A bloodline could not be recorded for this character.", pTranslate: false, "top", 2f, "#ffaa66");
                Draw();
            });
        }

        void Subheading(string title)
        {
            Command(_fixedControls, "‹", 0, 0, 17, 17, () => Show(Screen.Rules), "Back to Birth Rules");
            Label(_fixedControls, title, 23, 0, Width - 23, 17, 10, Gold);
        }

        void DrawPicker(Actor actor)
        {
            bool requirement = _screen == Screen.ChooseRequirement;
            Subheading((requirement ? "Add requirement" : "Add declaration") + " · " + _kind);
            float y = 21;
            if (requirement)
            {
                Command(_fixedControls, _newborn ? "Check newborn" : "Check parent", 0, y, 102, 17, () =>
                {
                    _newborn = !_newborn;
                    Draw();
                });
                Command(_fixedControls, _negated ? "Must not match" : "Must match", 106, y, 102, 17, () =>
                {
                    _negated = !_negated;
                    Draw();
                });
                y += 21;
            }
            int columns = requirement ? 5 : Kinds.Count;
            float cell = (Width - (columns - 1) * 3) / columns;
            for (int i = 0; i < Kinds.Count; i++)
            {
                string kind = Kinds[i];
                var button = NativeRuleUi.Button(_fixedControls, i % columns * (cell + 3), y + i / columns * 21, cell, 18, Slot, () =>
                {
                    if (_kind != kind) ShowKind(_screen, kind);
                });
                var icon = NativeRuleUi.KindSprite(kind);
                if (icon != null) NativeRuleUi.Picture(button, icon, (cell - 13) / 2, 2.5f, 13, 13);
                else Label(button, kind, 1, 0, cell - 2, 18, 7, Ink, TextAnchor.MiddleCenter);
                NativeRuleUi.Tip(button, () => kind, null);
                if (_kind == kind) NativeRuleUi.Frame(button, 0);
            }
            y += 21 * ((Kinds.Count + columns - 1) / columns);
            BuildSearch(y);
            SizeView(y + 22);
            _choices.Clear();
            _choices.AddRange(GetChoices(actor, _kind));
            DrawChoices();
        }

        void BuildSearch(float y)
        {
            var frame = NativeRuleUi.Surface(_fixedControls, "ui/special/darkInputFieldEmpty", 0, y, Width, 17);
            var field = frame.gameObject.AddComponent<InputField>();
            var image = frame.GetComponent<Image>();
            image.raycastTarget = true;
            field.targetGraphic = image;
            field.textComponent = Label(frame, "", 5, 0, Width - 10, 17, 8, Ink);
            field.placeholder = Label(frame, "Search…", 5, 0, Width - 10, 17, 8, Muted);
            field.characterLimit = 100;
            field.SetTextWithoutNotify(_search);
            field.onValueChanged.AddListener(value =>
            {
                _search = value;
                DrawChoices();
                ResetScroll();
            });
        }

        void DrawChoices()
        {
            Clear(ContentTransform);
            if (Subject() == null) return;
            string query = _search.Trim();
            var matches = _choices.FindAll(choice => query.Length == 0 ||
                choice.Label.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0 ||
                (choice.Trait != null && choice.Trait.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0));
            if (matches.Count == 0)
            {
                Message("No matching choices.", 20);
                return;
            }

            var shown = matches.GetRange(0, Math.Min(ChoiceLimit, matches.Count));
            if (_kind == "Trait") DrawTraitGroups(shown);
            else
            {
                var group = NativeRuleUi.Group(ContentTransform, _kind, Gold, matches.Count);
                NativeRuleUi.SetCellSize(group, new Vector2(42, 42));
                string kind = _kind;
                foreach (Choice choice in shown)
                    Symbol(group.Grid, kind, choice.Label, choice.Id, 40, () => Pick(choice, kind));
            }
            if (matches.Count > shown.Count) Message("Showing " + shown.Count + " of " + matches.Count + ". Search to narrow the list.", 22);
        }

        void DrawTraitGroups(List<Choice> matches)
        {
            var groups = new Dictionary<string, List<Choice>>();
            var others = new List<Choice>();
            foreach (ActorTraitGroupAsset asset in AssetManager.trait_groups.list)
                if (asset?.id != null) groups[asset.id] = new List<Choice>();
            foreach (Choice choice in matches)
            {
                ActorTrait trait = AssetManager.traits.get(choice.Trait);
                if (trait?.group_id != null && groups.TryGetValue(trait.group_id, out var list)) list.Add(choice);
                else others.Add(choice);
            }
            foreach (ActorTraitGroupAsset asset in AssetManager.trait_groups.list)
            {
                if (asset?.id == null || groups[asset.id].Count == 0) continue;
                string locale = asset.getLocaleID();
                string title = LocalizedTextManager.stringExists(locale) ? LocalizedTextManager.getText(locale) : asset.id;
                DrawTraitGroup(title, string.IsNullOrEmpty(asset.color) ? Gold : asset.getColor(), groups[asset.id]);
            }
            if (others.Count > 0) DrawTraitGroup("Other traits", Gold, others);
        }

        void DrawTraitGroup(string title, Color color, List<Choice> choices)
        {
            var group = NativeRuleUi.Group(ContentTransform, title, color, choices.Count);
            NativeRuleUi.SetCellSize(group, new Vector2(26, 26));
            Actor actor = Subject();
            var existing = BirthPolicyStore.Read(actor);
            foreach (Choice choice in choices)
            {
                ActorTrait trait = AssetManager.traits.get(choice.Trait);
                bool marked = existing != null && (_screen == Screen.ChooseDeclaration
                    ? existing.TraitDeclarations.Contains(choice.Trait)
                    : existing.Requirements.Exists(rule => rule.Kind == "Trait" && rule.Trait == choice.Trait &&
                        rule.Newborn == _newborn && rule.Negated == _negated));
                NativeRuleUi.TraitButton(group.Grid, trait, marked, () => Pick(choice, "Trait"));
            }
        }

        RectTransform Symbol(Transform parent, string kind, string label, long id, float size, Action click)
        {
            var token = NativeRuleUi.Banner(parent, kind, id, size, click);
            if (token == null)
            {
                token = NativeRuleUi.Button(parent, 0, 0, size, size, Slot, click);
                var sprite = kind == "Bloodline" && Bloodlines.TryGet(id, out BloodlineRecord group)
                    ? Bloodlines.Icon(group) : NativeRuleUi.KindSprite(kind);
                if (sprite != null) NativeRuleUi.Picture(token, sprite, 4, 4, size - 8, size - 8);
                else Label(token, label, 2, 0, size - 4, size, 7, Ink, TextAnchor.MiddleCenter);
            }
            NativeRuleUi.Tip(token, () => label, () => kind);
            return token;
        }

        static bool Same(BirthRequirement a, BirthRequirement b)
        {
            return a.Kind == b.Kind && a.Id == b.Id && a.Trait == b.Trait && a.Negated == b.Negated && a.Newborn == b.Newborn;
        }

        void Change(Func<BirthPolicy, bool> edit)
        {
            Actor actor = Subject();
            BirthPolicy policy = BirthPolicyStore.Read(actor);
            if (policy == null || !edit(policy) || !BirthPolicyLogic.Valid(policy)) return;
            BirthPolicyStore.Save(actor, policy);
            _screen = Screen.Rules;
            Draw();
        }

        void Pick(Choice choice, string kind)
        {
            Actor actor = Subject();
            if (actor == null) return;

            if (_screen == Screen.ChooseRequirement)
            {
                var rule = new BirthRequirement
                {
                    Kind = kind, Id = choice.Id, Trait = choice.Trait, Label = Clip(choice.Label),
                    Newborn = _newborn, Negated = _negated
                };
                Change(p =>
                {
                    if (p.Requirements.Count >= 24) return false;
                    if (!p.Requirements.Exists(r => Same(r, rule))) p.Requirements.Add(rule);
                    return true;
                });
                return;
            }
            if (kind == "Trait")
            {
                if (AssetManager.traits?.get(choice.Trait) == null) return;
                Change(p =>
                {
                    if (p.TraitDeclarations.Contains(choice.Trait)) return false;
                    if (p.TraitDeclarations.Count >= BirthPolicyLogic.TraitDeclarationLimit)
                    {
                        WorldTip.showNow("This policy already has 24 trait declarations.", pTranslate: false, "top", 2f, "#ffaa66");
                        return false;
                    }
                    p.TraitDeclarations.Add(choice.Trait);
                    return true;
                });
                return;
            }
            Change(p =>
            {
                p.Declarations.RemoveAll(d => d.Kind == kind);
                p.Declarations.Add(new BirthDeclaration { Kind = kind, Id = choice.Id, Label = Clip(choice.Label) });
                return true;
            });
        }

        static string Clip(string text) => text.Length <= 150 ? text : text.Substring(0, 150);

        List<Choice> GetChoices(Actor actor, string kind)
        {
            var result = new List<Choice>();
            if (kind == "Trait" && AssetManager.traits?.list != null)
            {
                foreach (ActorTrait trait in AssetManager.traits.list)
                    if (trait != null && !string.IsNullOrEmpty(trait.id))
                        result.Add(new Choice { Name = trait.getTranslatedName() ?? trait.id, Trait = trait.id });
            }
            else if (kind == "Bloodline")
            {
                foreach (BloodlineRecord group in Bloodlines.Groups(Bloodlines.Race(actor)))
                    result.Add(new Choice { Name = group.Name, Id = group.Founder });
            }
            else
            {
                foreach (NanoObject group in Groups(kind))
                {
                    if (group == null || !group.isAlive() || group.getID() <= 0) continue;
                    if (_screen == Screen.ChooseDeclaration && group is Subspecies subspecies &&
                        subspecies.data?.species_id != Bloodlines.Race(actor)) continue;
                    string name = string.IsNullOrEmpty(group.name) ? kind : group.name;
                    result.Add(new Choice { Name = name, Id = group.getID() });
                }
            }
            result.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
            return result;
        }

        static IEnumerable<NanoObject> Groups(string kind)
        {
            MapBox world = World.world;
            if (world == null) return Array.Empty<NanoObject>();
            switch (kind)
            {
                case "Subspecies": return world.subspecies;
                case "Clan": return world.clans;
                case "Culture": return world.cultures;
                case "Religion": return world.religions;
                case "Language": return world.languages;
                case "Kingdom": return world.kingdoms;
                case "City": return world.cities;
                case "Family": return world.families;
                default: return Array.Empty<NanoObject>();
            }
        }

        RectTransform Block(string name, float height) => NativeRuleUi.Box(ContentTransform, 0, 0, Width, height, name);

        void Message(string text, float height)
        {
            var label = Label(Block("Note", height), text, 0, 0, Width, height, 8, Muted, TextAnchor.MiddleCenter);
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
        }

        static Text Label(Transform parent, string title, float x, float y, float w, float h, int size, Color tint,
            TextAnchor alignment = TextAnchor.MiddleLeft)
        {
            var label = NativeRuleUi.Text(parent, title ?? "", x, y, w, h, size, tint, alignment).GetComponent<Text>();
            label.supportRichText = false;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            return label;
        }

        static RectTransform Command(Transform parent, string title, float x, float y, float w, float h, Action click,
            string help = null, string skin = Gray)
        {
            var button = NativeRuleUi.Button(parent, x, y, w, h, skin, click);
            Label(button, title, 2, 0, w - 4, h, 8, Ink, TextAnchor.MiddleCenter);
            if (help != null) NativeRuleUi.Tip(button, () => help, null);
            return button;
        }

        static void Clear(Transform parent)
        {
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                Transform child = parent.GetChild(i);
                child.gameObject.SetActive(false);
                child.SetParent(null, false);
                UnityEngine.Object.Destroy(child.gameObject);
            }
        }

        // These are WorldBox's asset keys from the installed UI. The editor owns its actor policy and
        // uses Meta Rules only for rendering controls and resolving current banner data.
        internal static class NativeRuleUi
        {
            static readonly Dictionary<string, System.Reflection.MethodInfo> Methods =
                new Dictionary<string, System.Reflection.MethodInfo>();
            static System.Type _kind;
            static System.Reflection.FieldInfo _grid, _counter;
            static object Call(string name, params object[] args) => Methods[name].Invoke(null, args);

            internal static bool TryBind()
            {
                if (_counter != null) return true;
                Methods.Clear();
                var signatures = new Dictionary<string, (string type, System.Type[] args)>
                {
                    ["Box"] = ("UI.UiKit", new[] { typeof(Transform), typeof(float), typeof(float), typeof(float), typeof(float), typeof(string) }),
                    ["Sliced"] = ("UI.UiKit", new[] { typeof(Transform), typeof(string), typeof(float), typeof(float), typeof(float), typeof(float) }),
                    ["Button"] = ("UI.UiKit", new[] { typeof(Transform), typeof(float), typeof(float), typeof(float), typeof(float), typeof(string), typeof(Action) }),
                    ["Text"] = ("UI.UiKit", new[] { typeof(Transform), typeof(string), typeof(float), typeof(float), typeof(float), typeof(float), typeof(int), typeof(Color), typeof(TextAnchor) }),
                    ["Picture"] = ("UI.UiKit", new[] { typeof(Transform), typeof(Sprite), typeof(float), typeof(float), typeof(float), typeof(float) }),
                    ["Frame"] = ("UI.UiKit", new[] { typeof(RectTransform), typeof(float) }),
                    ["CreateGroup"] = ("UI.NativeUi", new[] { typeof(Transform), typeof(string), typeof(Color) }),
                    ["TraitButton"] = ("UI.NativeUi", new[] { typeof(Transform), typeof(ActorTrait), typeof(bool), typeof(Action) }),
                    ["Tip"] = ("UI.MetaSymbols", new[] { typeof(RectTransform), typeof(Func<string>), typeof(Func<string>) })
                };
                _kind = AccessTools.TypeByName("MetaRules.Core.MetaKind");
                var group = AccessTools.TypeByName("MetaRules.UI.NativeUi+Group");
                var handle = AccessTools.TypeByName("MetaRules.Game.MetaHandle");
                if (_kind == null || group == null || handle == null) return false;
                signatures["KindSprite"] = ("UI.MetaSymbols", new[] { _kind });
                signatures["Banner"] = ("UI.NativeUi", new[] { typeof(Transform), handle, typeof(float), typeof(Action) });
                signatures["SetCellSize"] = ("UI.NativeUi", new[] { group, typeof(Vector2) });
                signatures["MakeList"] = ("UI.NativeUi", new[] { group, typeof(float) });
                signatures["Find"] = ("Game.WorldRules", new[] { _kind, typeof(long) });
                foreach (var entry in signatures)
                {
                    var type = AccessTools.TypeByName("MetaRules." + entry.Value.type);
                    var method = type?.GetMethod(entry.Key, entry.Value.args);
                    if (method == null || !method.IsStatic)
                    {
                        Debug.LogWarning("[GP] Birth UI: missing Meta Rules component " + entry.Value.type + "." + entry.Key);
                        return false;
                    }
                    Methods.Add(entry.Key, method);
                }
                _grid = group.GetField("Grid");
                _counter = _grid != null ? group.GetField("Counter") : null;
                if (_counter == null) return false;
                Debug.Log("[GP] Birth UI: native Meta Rules components ready.");
                return true;
            }

            internal sealed class Section
            {
                internal object Native;
                internal Transform Grid;
            }

            internal static RectTransform Box(Transform p, float x, float y, float w, float h, string name) =>
                (RectTransform)Call("Box", p, x, y, w, h, name);
            internal static RectTransform Surface(Transform p, string sprite, float x, float y, float w, float h) =>
                (RectTransform)Call("Sliced", p, sprite, x, y, w, h);
            internal static RectTransform Button(Transform p, float x, float y, float w, float h, string sprite, Action click) =>
                (RectTransform)Call("Button", p, x, y, w, h, sprite, click);
            internal static RectTransform Text(Transform p, string text, float x, float y, float w, float h, int size, Color color, TextAnchor align) =>
                (RectTransform)Call("Text", p, text, x, y, w, h, size, color, align);
            internal static void Picture(Transform p, Sprite sprite, float x, float y, float w, float h) => Call("Picture", p, sprite, x, y, w, h);
            internal static void Frame(RectTransform target, float inset) => Call("Frame", target, inset);
            internal static void Tip(RectTransform target, Func<string> title, Func<string> body) => Call("Tip", target, title, body);
            internal static Section Group(Transform parent, string title, Color color, int count)
            {
                object group = Call("CreateGroup", parent, title, color);
                if (_counter.GetValue(group) is Text counter) counter.text = count.ToString();
                return new Section { Native = group, Grid = (Transform)_grid.GetValue(group) };
            }
            internal static void SetCellSize(Section group, Vector2 size) => Call("SetCellSize", group.Native, size);
            internal static float MakeList(Section group) => (float)Call("MakeList", group.Native, 2f);

            internal static void TraitButton(Transform parent, ActorTrait trait, bool marked, Action click)
            {
                if (trait == null) return;
                if (Call("TraitButton", parent, trait, marked, click) != null) return;
                var token = Button(parent, 0, 0, 24, 24, Slot, click);
                var sprite = trait.getSprite();
                if (sprite != null) Picture(token, sprite, 3, 3, 18, 18);
                if (marked) Frame(token, 0);
                Tip(token, () => trait.getTranslatedName() ?? trait.id, null);
            }

            internal static Sprite KindSprite(string kind)
            {
                if (kind == "Trait") return SpriteTextureLoader.getSprite(TraitIcon);
                if (kind == "Bloodline") return SpriteTextureLoader.getSprite(BloodlineIcon);
                return Enum.TryParse(_kind, kind, out var value) ? (Sprite)Call("KindSprite", value) : null;
            }

            internal static RectTransform Banner(Transform parent, string kind, long id, float size, Action click)
            {
                if (!Enum.TryParse(_kind, kind, out var value)) return null;
                object handle = Call("Find", value, id);
                return handle != null ? (RectTransform)Call("Banner", parent, handle, size, click) : null;
            }
        }
    }
}

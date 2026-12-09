using System.Collections.Generic;
using GeneticsPlus.Config;
using GeneticsPlus.Data;
using GeneticsPlus.UI;
using HarmonyLib;
using NeoModLoader.api;
using NeoModLoader.api.attributes;
using NeoModLoader.General;
using UnityEngine;

namespace GeneticsPlus
{
    public class GeneticsPlusMain : BasicMod<GeneticsPlusMain>, IReloadable, IUnloadable
    {
        public const string HARMONY_ID = "GeneticsPlus";
        public const string LOG_TAG = "[GP]";

        private Harmony _harmony;

        protected override void OnModLoad()
        {
            Debug.Log($"{LOG_TAG} OnModLoad start.");

            Hotkeys.EnsureRegistered();

            _harmony = new Harmony(HARMONY_ID);
            _harmony.PatchAll(typeof(GeneticsPlusMain).Assembly);

            int traitCount = AssetManager.traits != null ? AssetManager.traits.list.Count : -1;
            Debug.Log($"{LOG_TAG} Harmony patched. Trait library size = {traitCount}.");
            Debug.Log($"{LOG_TAG} Hotkeys: {Hotkeys.OpenWindow}=open, {Hotkeys.SetSelected100}=100%, {Hotkeys.ClearSelected}=clear.");
        }

        public override void PostInit()
        {
            base.PostInit();
            try
            {
                GeneticsWindow.CreateAndInit(GeneticsWindow.WINDOW_ID, new Vector2(260f, 320f));
                BirthPolicyWindow.Register();
                Debug.Log($"{LOG_TAG} UI installed in PostInit.");
                Debug.Log(LOG_TAG + (GeneticsPlus.Patches.MetaPolicyBridge.Ready()
                    ? " Birth Rules: Meta Rules bridge ready." : " Birth Rules: Meta Rules bridge unavailable."));
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"{LOG_TAG} PostInit UI install failed: {ex}");
            }
        }

        private void Update()
        {
            if (Input.GetKeyDown(Hotkeys.OpenWindow)) OpenForSelected();
            else if (Input.GetKeyDown(Hotkeys.SetSelected100)) DebugSetSelectedTo100();
            else if (Input.GetKeyDown(Hotkeys.ClearSelected)) DebugClearSelected();
        }

        private static void OpenForSelected()
        {
            if (!SelectedUnit.isSet() || SelectedUnit.unit == null)
            {
                WorldTip.showNow(LM.Get("gp.tip.select_unit"), pTranslate: false, "top", 2f, "#ffaa66");
                return;
            }
            GeneticsWindow.OpenFor(SelectedUnit.unit);
        }

        private static IEnumerable<Actor> SelectedActors()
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

        private static void DebugSetSelectedTo100()
        {
            int actors = 0, traits = 0;
            foreach (Actor a in SelectedActors())
            {
                actors++;
                var ts = a.getTraits();
                if (ts == null) continue;
                foreach (var t in ts)
                {
                    if (t == null) continue;
                    GeneticsStore.SetChance(a, t.id, 1f);
                    traits++;
                }
            }
            string msg = actors == 0
                ? LM.Get("gp.tip.set100_empty")
                : string.Format(LM.Get("gp.tip.set100"), traits, actors);
            Debug.Log(msg);
            WorldTip.showNow(msg, pTranslate: false, "top", 2f, "#aaff88");
        }

        private static void DebugClearSelected()
        {
            int actors = 0;
            foreach (Actor a in SelectedActors())
            {
                actors++;
                GeneticsStore.ClearAll(a);
            }
            string msg = actors == 0
                ? LM.Get("gp.tip.cleared_empty")
                : string.Format(LM.Get("gp.tip.cleared"), actors);
            Debug.Log(msg);
            WorldTip.showNow(msg, pTranslate: false, "top", 2f, "#ffaa66");
        }

        [Hotfixable]
        public void Reload()
        {
        }

        public void OnUnload()
        {
            if (_harmony != null)
            {
                _harmony.UnpatchSelf();
                _harmony = null;
                Debug.Log($"{LOG_TAG} Unloaded, Harmony patches removed.");
            }
        }
    }
}

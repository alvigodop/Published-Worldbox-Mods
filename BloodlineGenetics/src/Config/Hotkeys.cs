using System;
using NeoModLoader.api;
using UnityEngine;

namespace GeneticsPlus.Config
{
    public static class Hotkeys
    {
        public const string GROUP = "gp.config.group.hotkeys";
        public const string OPEN_WINDOW = "gp.config.open_window";
        public const string SET_SELECTED_100 = "gp.config.set_selected_100";
        public const string CLEAR_SELECTED = "gp.config.clear_selected";

        public const KeyCode DEFAULT_OPEN = KeyCode.F7;
        public const KeyCode DEFAULT_SET100 = KeyCode.F8;
        public const KeyCode DEFAULT_CLEAR = KeyCode.F9;

        public static KeyCode OpenWindow => Read(OPEN_WINDOW, DEFAULT_OPEN);
        public static KeyCode SetSelected100 => Read(SET_SELECTED_100, DEFAULT_SET100);
        public static KeyCode ClearSelected => Read(CLEAR_SELECTED, DEFAULT_CLEAR);

        public static void EnsureRegistered()
        {
            var config = GeneticsPlusMain.Instance?.GetConfig();
            if (config == null) return;

            TryAdd(config, OPEN_WINDOW, DEFAULT_OPEN);
            TryAdd(config, SET_SELECTED_100, DEFAULT_SET100);
            TryAdd(config, CLEAR_SELECTED, DEFAULT_CLEAR);
        }

        private static void TryAdd(ModConfig config, string id, KeyCode def)
        {
            bool exists = false;
            try
            {
                var group = config[GROUP];
                exists = group != null && group.ContainsKey(id);
            }
            catch
            {
                exists = false;
            }
            if (!exists)
            {
                config.AddConfigItem(GROUP, id, ConfigItemType.TEXT, def.ToString());
            }
        }

        private static KeyCode Read(string id, KeyCode fallback)
        {
            try
            {
                var config = GeneticsPlusMain.Instance?.GetConfig();
                if (config == null) return fallback;
                var item = config[GROUP][id];
                string s = item?.GetValue() as string;
                if (string.IsNullOrEmpty(s)) return fallback;
                if (Enum.TryParse<KeyCode>(s.Trim(), ignoreCase: true, out var k)) return k;
                return fallback;
            }
            catch
            {
                return fallback;
            }
        }
    }
}

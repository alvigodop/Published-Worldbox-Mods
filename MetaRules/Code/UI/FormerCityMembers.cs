using System;
using System.Globalization;
using MetaRules.Game;
using UnityEngine;
using UnityEngine.UI;
using static MetaRules.UI.UiKit;

namespace MetaRules.UI
{
    public static partial class RulesWindow
    {
        const int FormerCityLimit = 24;

        static Func<Actor>[] ReadFormerCity(City city)
        {
            return StandaloneHistoryFallback.ReadFormerCityMembers(World.world?.map_stats, city, FormerCityLimit);
        }

        static void BuildFormerCityMembers()
        {
            var target = selected;
            var city = target?.Target as City;
            var head = Block(52, "member_former_city");
            EditorHeader(head, T("archive_former_city"), () => { ResetHistoricalMembers(); Build(); });
            Segment(head, 0, 22, CW, new[] { People, T("archive_members"), T("archive_former_city") }, 2, i =>
            {
                ResetHistoricalMembers();
                historicalMembers = i == 1;
            });
            var view = NativeUi.CreateGroup(content, T("archive_former_city"), HeaderGold);
            NativeUi.MakeList(view, 2f);
            var rows = city == null ? null : ReadFormerCity(city);
            float width = CW - 8;
            if (view.Counter != null) view.Counter.text = rows == null ? "?" : rows.Length.ToString(CultureInfo.CurrentCulture);
            if (rows == null || rows.Length == 0)
                Text(Box(view.Grid, 0, 0, width, 20, "former_status"),
                    T(rows == null ? "archive_former_unavailable" : "archive_former_empty"),
                    0, 0, width, 20, 7, Muted, TextAnchor.MiddleCenter);
            foreach (var resolve in rows ?? Array.Empty<Func<Actor>>())
            {
                var actor = resolve();
                if (actor == null) continue;
                var row = Sliced(view.Grid, Slot, 0, 0, width, 24);
                row.gameObject.name = "mr_former_city_member_" + actor.getID();
                var name = actor.getName() ?? "#" + actor.getID().ToString(CultureInfo.InvariantCulture);
                Avatar(row, actor);
                var open = Button(row, 22, 0, width - 24, 24, null, () =>
                {
                    if (!historicalMembers || !historyFormerCity || !ReferenceEquals(selected, target)) return;
                    var live = resolve();
                    if (live == null) { Build(); return; }
                    SelectedUnit.select(live);
                    ScrollWindow.showWindow("unit");
                });
                Text(open, Fit(name, 7, width - 26), 0, 0, width - 24, 24, 7, Ink,
                    TextAnchor.MiddleLeft).GetComponent<Text>().supportRichText = false;
            }
            HelpBlock(T("archive_former_help"));
        }
    }
}

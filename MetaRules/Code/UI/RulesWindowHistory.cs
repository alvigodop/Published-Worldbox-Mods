using System;
using System.Globalization;
using System.Linq;
using MetaRules.Game;
using UnityEngine;
using UnityEngine.UI;
using static MetaRules.UI.UiKit;

namespace MetaRules.UI
{
    public static partial class RulesWindow
    {
        const int HistoryPageSize = 24;
        static bool historicalMembers, historyNewest, historyLeadershipOnly, historyFormerCity;
        static int historyPage;
        static string historyQuery = "";
        static LineageMemberCounts.Roster historyMembers;
        static LineageMemberCounts.Entry[] historyOrder;
        static NativeUi.Group historyList;
        static Text archiveFeedback;

        static void ResetHistoricalMembers()
        {
            historicalMembers = false;
            historyNewest = true;
            historyLeadershipOnly = false;
            historyFormerCity = false;
            historyPage = 0;
            historyQuery = "";
            historyMembers = null;
            historyOrder = null;
            historyList = null;
            archiveFeedback = null;
        }

        static void LoadHistoricalMembers()
        {
            historyMembers = LineageMemberCounts.Read(selected);
            SortHistoricalMembers();
        }

        static void SortHistoricalMembers()
        {
            historyPage = 0;
            if (historyMembers == null) { historyOrder = null; return; }
            var byName = StringComparer.CurrentCultureIgnoreCase;
            historyOrder = (historyNewest
                ? historyMembers.Entries.OrderByDescending(e => e.Year).ThenBy(e => e.Name, byName)
                : historyMembers.Entries.OrderBy(e => e.Name, byName).ThenByDescending(e => e.Year))
                .ThenBy(e => e.Id).ToArray();
        }

        static void BuildHistoricalMembers()
        {
            if (historyFormerCity && selected?.Target is City) { BuildFormerCityMembers(); return; }
            var head = Block(132, "member_history");
            EditorHeader(head, T("archive_members"), () => { ResetHistoricalMembers(); Build(); });
            var archiveTabs = selected?.Target is City ?
                new[] { People, T("archive_members"), T("archive_former_city") } :
                new[] { People, T("archive_members") };
            Segment(head, 0, 22, CW, archiveTabs, 1, i =>
            {
                if (i == 0) ResetHistoricalMembers();
                else if (i == 2) historyFormerCity = true;
            });
            Segment(head, 0, 44, CW, new[] { T("archive_sort_recent"), T("archive_sort_name") },
                historyNewest ? 0 : 1, i => { historyNewest = i == 0; SortHistoricalMembers(); });
            Segment(head, 0, 66, CW, new[] { T("archive_rank_all"), T("archive_leadership_only") },
                historyLeadershipOnly ? 1 : 0,
                i => { historyLeadershipOnly = i == 1; historyPage = 0; });
            Input(head, historyQuery, T("search_name_id"), 0, 88, CW, 17,
                value => { historyQuery = value; historyPage = 0; FillHistoricalMembers(); });
            Label(head, T("archive_refresh"), CW - 75, 109, 75, 18,
                () => { LoadHistoricalMembers(); FillHistoricalMembers(); });
            archiveFeedback = Text(head, "", 0, 109, CW - 77, 18, 6, Muted, TextAnchor.MiddleLeft).GetComponent<Text>();
            historyList = NativeUi.CreateGroup(content, T("archive_members"), HeaderGold);
            NativeUi.MakeList(historyList, 2f);
            // Returning through the game's own Back control keeps the same snapshot.
            if (!LineageMemberCounts.MatchesTarget(historyMembers, selected))
                LoadHistoricalMembers();
            FillHistoricalMembers();
            HelpBlock(T("archive_members_help"));
        }

        static void FillHistoricalMembers()
        {
            if (historyList == null || archiveFeedback == null) return;
            Clear(historyList.Grid);
            archiveFeedback.text = "";
            if (!LineageMemberCounts.MatchesTarget(historyMembers, selected) || historyOrder == null)
            {
                if (historyList.Counter != null) historyList.Counter.text = "?";
                var unavailable = Box(historyList.Grid, 0, 0, CW - 8, 18, "archive_unavailable");
                Text(unavailable, T("archive_members_missing"), 0, 0, CW - 8, 18, 7, Muted, TextAnchor.MiddleCenter);
                LayoutRebuilder.ForceRebuildLayoutImmediate(content);
                return;
            }

            var matches = historyOrder.Where(e =>
                (!historyLeadershipOnly || ArchiveRank.Leadership(e.Rank)) &&
                Matches(e.Name + " #" + e.Id.ToString(CultureInfo.InvariantCulture), historyQuery)).ToArray();
            if (historyList.Counter != null) historyList.Counter.text = (historyMembers.Partial ? ">=" : "") + matches.Length;
            float rowW = Mathf.Min(CW, ((RectTransform)historyList.Grid).rect.width > 1 ? ((RectTransform)historyList.Grid).rect.width : CW) - 8;
            int totalPages = Math.Max(1, (matches.Length + HistoryPageSize - 1) / HistoryPageSize);
            historyPage = Math.Min(historyPage, totalPages - 1);
            var roster = historyMembers;
            var target = selected;
            foreach (var entry in matches.Skip(historyPage * HistoryPageSize).Take(HistoryPageSize))
            {
                var row = Sliced(historyList.Grid, Slot, 0, 0, rowW, 40);
                row.gameObject.name = "mr_archive_member_" + entry.Id;
                var sprite = LineageMemberCounts.Portrait(roster, target, entry);
                if (sprite != null)
                {
                    var picture = Picture(row, sprite, 4, 5, 18, 18).GetComponent<Image>();
                    picture.color = new Color(0.63f, 0.63f, 0.63f, 0.95f);
                    picture.preserveAspect = true;
                }
                else Text(row, "?", 4, 5, 18, 18, 8, Muted, TextAnchor.MiddleCenter);
                string id = "#" + entry.Id.ToString(CultureInfo.InvariantCulture);
                string name = string.IsNullOrEmpty(entry.Name) ? id : entry.Name;
                string unknown = T("archive_unknown");
                string lifetime = string.Format(T("archive_member_detail"), id,
                    entry.Year >= 0 ? entry.Year.ToString(CultureInfo.CurrentCulture) : unknown,
                    entry.Age >= 0 ? entry.Age.ToString(CultureInfo.CurrentCulture) : unknown);
                var open = Button(row, 24, 0, rowW - 26, 40, null, () =>
                {
                    if (!historicalMembers || !ReferenceEquals(selected, target) || !ReferenceEquals(historyMembers, roster)) return;
                    if (!LineageMemberCounts.Open(roster, target, entry))
                        archiveFeedback.text = T("archive_open_missing");
                });
                var title = Text(open, Fit(name, 8, rowW - 30), 0, 1, rowW - 28, 14, 8, Ink,
                    TextAnchor.MiddleLeft).GetComponent<Text>();
                title.supportRichText = false;
                Text(open, Fit(lifetime, 6, rowW - 30), 0, 15, rowW - 28, 12, 6, Muted, TextAnchor.MiddleLeft);
                string rank = T(ArchiveRank.Label(entry.Rank));
                Text(open, Fit(rank, 6, rowW - 30), 0, 27, rowW - 28, 12, 6, Muted, TextAnchor.MiddleLeft);
                MetaSymbols.Tip(open, () => name + " " + id, () => rank + "\n" + T("archive_open"));
            }

            if (matches.Length == 0)
                Text(Box(historyList.Grid, 0, 0, rowW, 16, "none"), T("no_results"), 0, 0, rowW, 16, 6, Muted, TextAnchor.MiddleCenter);
            if (totalPages > 1)
            {
                var footer = Box(historyList.Grid, 0, 0, rowW, 22, "archive_paging");
                if (historyPage > 0)
                    Label(footer, "<", 0, 2, 36, 18, () => { historyPage--; FillHistoricalMembers(); });
                if (historyPage + 1 < totalPages)
                    Label(footer, ">", rowW - 36, 2, 36, 18, () => { historyPage++; FillHistoricalMembers(); });
                Text(footer, (historyPage + 1) + " / " + totalPages, 38, 0, rowW - 76, 22, 7, Muted, TextAnchor.MiddleCenter);
            }
            if (historyMembers.Partial)
                Text(Box(historyList.Grid, 0, 0, rowW, 16, "partial"), T("archive_results_partial"),
                    0, 0, rowW, 16, 6, Muted, TextAnchor.MiddleCenter);
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);
        }
    }
}

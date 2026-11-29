using System;
using System.Collections.Generic;
using UnityEngine;

namespace MaoBingForge
{
    /// <summary>
    /// 给某个 NPC 挑「要带的货」——全部物品（原版 + 自建），带图标、搜索、拼音、分页。
    /// 图标走 MbfWindow.IconQueue 异步补，打开时不卡。
    /// </summary>
    internal static class MbfNpcStockPicker
    {
        internal const string WindowId = "maobingforge_npcstock";
        const int PageSize = 60;
        const float CellW = 168f, IconSize = 88f, CellH = IconSize + 46f;

        static string _npcId;
        static string _search = "";
        static int _page;

        static bool PinyinOn
        {
            get { try { return PlayerPrefs.GetInt("MaoBingForge.pinyin", 1) == 1; } catch { return true; } }
        }

        internal static void Open(string npcId)
        {
            try
            {
                var ui = CustomUIManager.Instance;
                if (ui == null) return;
                if (_npcId != npcId) { _npcId = npcId; _page = 0; }
                ui.CloseWindow(WindowId);

                var all = new List<MbfRegistry.Entry>();
                foreach (var e in MbfRegistry.All)
                {
                    if (e == null || string.IsNullOrEmpty(e.id)) continue;
                    if (MbfNpcSales.IsBound(npcId, e.id)) continue;
                    if (!Match(e)) continue;
                    all.Add(e);
                }

                int pages = Mathf.Max(1, (all.Count + PageSize - 1) / PageSize);
                if (_page >= pages) _page = pages - 1;
                if (_page < 0) _page = 0;

                var b = CustomUIManager.Window(WindowId, MbfText.L("选择要带的货", "Pick stock"), "overlay")
                    .SetSize(940f, 680f)
                    .Center()
                    .SetDraggable(true)
                    .SetCloseOnEscape(true);

                b.AddHeader(MbfText.L("给这个 NPC 加货：", "Add stock for: ") + npcId);

                b.BeginRow(8f);
                b.AddInput(MbfText.L("搜索物品名 / id / 拼音…", "search item…"), _search, v => { _search = v ?? ""; _page = 0; Open(npcId); }, "s_search");
                b.Last?.SetFixedWidth(340f);
                b.AddButton("◀", () => { _page = Mathf.Max(0, _page - 1); Open(npcId); }, "s_prev");
                b.AddLabel($"{_page + 1}/{pages}");
                b.AddButton("▶", () => { _page = Mathf.Min(pages - 1, _page + 1); Open(npcId); }, "s_next");
                b.AddFlexibleSpace();
                b.AddLabel(MbfText.L($"共 {all.Count} 件（点一下加入，默认 1 件 / 100%）", $"{all.Count} item(s); click to add (1 pc / 100%)"));
                b.End();

                b.BeginScroll(500f);
                b.BeginGrid(5, CellW, CellH, 6f);
                int start = _page * PageSize;
                for (int n = 0; n < PageSize; n++)
                {
                    int i = start + n;
                    if (i < 0 || i >= all.Count) break;
                    var e = all[i];
                    string id = e.id;

                    b.BeginPanel(CellW, CellH, padding: 3f, spacing: 2f, id: "sc_" + i);
                    var icon = MbfRegistry.IconCached(id);
                    Action pick = () =>
                    {
                        MbfNpcSales.Bind(npcId, id, 1, 100);
                        ModEntry.Log?.Log($"[MaoBingForge] stock add: {id} -> {npcId}");
                        Open(npcId);
                    };

                    if (icon != null)
                    {
                        b.AddIconButton(icon, IconSize, pick, null, "si_" + i);
                        b.Last?.SetPreferredSize(IconSize, IconSize);
                    }
                    else
                    {
                        b.AddButton("…", pick, "si_" + i);
                        b.Last?.SetPreferredSize(IconSize, IconSize);
                        MbfWindow.IconQueue.Enqueue((id, "si_" + i));
                    }

                    string label = MbfRegistry.LabelOf(e);
                    int maxChars = Mathf.Max(4, (int)((CellW - 12f) / 15f));
                    if (label.Length > maxChars) label = label.Substring(0, Mathf.Max(1, maxChars - 1)) + "…";
                    b.AddLabel(label);
                    b.Last?.SetFixedWidth(CellW - 6f);
                    b.End();
                }
                b.End();
                b.End();

                b.BeginRow(8f);
                b.AddButton(MbfText.L("关闭", "Close"), () => CustomUIManager.Instance?.CloseWindow(WindowId), "s_close");
                b.End();

                b.Show();
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] stock picker failed: " + ex.Message); }
        }

        static bool Match(MbfRegistry.Entry e)
        {
            if (string.IsNullOrEmpty(_search)) return true;
            string q = _search.Trim();
            if (e.id.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;

            // 名字只在已经取过时比对，避免搜索时触发大量实例化
            string name = e.nameTried ? e.displayName : null;
            if (!string.IsNullOrEmpty(name) && name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;

            if (PinyinOn && MbfPinyin.LooksLikePinyin(q))
            {
                string py = e.pyTried ? e.py : null;
                if (!string.IsNullOrEmpty(py) && py.IndexOf(q.ToLowerInvariant(), StringComparison.Ordinal) >= 0) return true;
            }
            return false;
        }
    }
}

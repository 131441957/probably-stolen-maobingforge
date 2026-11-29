using System;
using System.Collections.Generic;
using UnityEngine;

namespace MaoBingForge
{
    /// <summary>给自建物品挑一个「让它来卖」的 NPC（列表来自实际遇到过的客人）。</summary>
    internal static class MbfNpcPicker
    {
        internal const string WindowId = "maobingforge_npcpick";
        static string _itemId;
        static string _search = "";
        static bool _scanned;

        /// <summary>拼音搜索开关（与物品墙共用一个设置）。</summary>
        static bool PinyinOn
        {
            get { try { return PlayerPrefs.GetInt("MaoBingForge.pinyin", 1) == 1; } catch { return true; } }
        }
        internal static Action<string> OnPicked;   // 非空 = 回调式（表单里用），不直接落盘

        /// <summary>来源 mod 还在不在（移除后仍会把记录留着，但标出来免得误会）。</summary>
        static bool SourceAlive(string source)
        {
            if (string.IsNullOrEmpty(source)) return true;
            if (source == "原版" || source == "手动") return true;
            try
            {
                foreach (var m in ModLoader.Mods)
                {
                    if (m?.Manifest == null) continue;
                    if (m.Manifest.Name == source) return true;
                    string label = null;
                    try { label = ModSourceHelper.GetModDisplayName(m.Manifest.ID); } catch { }
                    if (label == source) return true;
                }
            }
            catch { }
            return false;
        }

        internal static void Open(string itemId)
        {
            try
            {
                var ui = CustomUIManager.Instance;
                if (ui == null) return;
                _itemId = itemId;
                ui.CloseWindow(WindowId);
                MbfNpcSales.Load();
                if (!_scanned) { _scanned = true; MbfNpcSales.ScanAllNpcs(); }

                var b = CustomUIManager.Window(WindowId, MbfText.L("配货给 NPC", "Stock for NPC"), "overlay")
                    .SetSize(760f, 600f)
                    .Center()
                    .SetDraggable(true)
                    .SetCloseOnEscape(true);

                b.AddHeader(MbfText.L("让哪几位客人带这件货（点一次绑定，再点解除）", "Which clients should carry this item (click to bind, click again to unbind)"));
                b.AddLabel(MbfText.L("物品：", "Item: ") + itemId);
                b.BeginRow(8f);
                b.AddInput(MbfText.L("搜索 NPC id / 名字 / 拼音…", "search npc / pinyin…"), _search, v => { _search = v ?? ""; Open(itemId); }, "npc_search");
                b.Last?.SetFixedWidth(320f);
                b.End();

                var list = new List<MbfNpcSales.Npc>();
                foreach (var n in MbfNpcSales.Known)
                {
                    if (!string.IsNullOrEmpty(_search))
                    {
                        string q = _search.Trim();
                        bool hit = (n.id ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                                || (n.name ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
                        if (!hit && PinyinOn && MbfPinyin.LooksLikePinyin(q))
                        {
                            string py = MbfPinyin.Initials(n.name ?? "");
                            if (!string.IsNullOrEmpty(py) && py.IndexOf(q.ToLowerInvariant(), StringComparison.Ordinal) >= 0) hit = true;
                        }
                        if (!hit) continue;
                    }
                    list.Add(n);
                }

                if (MbfNpcSales.Known.Count == 0)
                {
                    b.AddWarning(MbfText.L(
                        "还没有记录到任何 NPC。先去接待几个客人（开门营业），再回来这里选。",
                        "No NPC recorded yet. Open the store and serve a few customers, then come back."));
                }

                // 按来源分组：原版在最前，其后各 mod
                var groups = new List<string>();
                foreach (var n in list)
                {
                    string src = string.IsNullOrEmpty(n.source) ? "原版" : n.source;
                    if (!groups.Contains(src)) groups.Add(src);
                }
                groups.Sort((x, y) => x == "原版" ? -1 : (y == "原版" ? 1 : string.Compare(x, y, StringComparison.OrdinalIgnoreCase)));

                b.BeginScroll(360f);
                foreach (var src in groups)
                {
                    b.AddHeader(src);
                    foreach (var n in list)
                    {
                        if ((string.IsNullOrEmpty(n.source) ? "原版" : n.source) != src) continue;
                        var npc = n;
                        bool bound = MbfNpcSales.IsBound(npc.id, _itemId);
                        b.BeginRow(6f);
                        // 整行就是一个按钮：点哪都算选中；已选中的前面有 ▶ 并高亮
                        bool alive = SourceAlive(npc.source);
                        string rowText = (bound ? "▶ " : "   ")
                            + (string.IsNullOrEmpty(npc.name) ? npc.id : npc.name)
                            + "  (" + npc.id + ")"
                            + (alive ? "" : MbfText.L("  [来源 mod 已移除]", "  [source mod removed]"));
                        b.AddButton(rowText, () =>
                    {
                        if (OnPicked != null)
                        {
                            var cb = OnPicked;
                            OnPicked = null;
                            CustomUIManager.Instance?.CloseWindow(WindowId);
                            cb(npc.id);
                            return;
                        }
                        if (bound) MbfNpcSales.Unbind(npc.id, _itemId);
                        else MbfNpcSales.Bind(npc.id, _itemId);
                        Open(_itemId);
                        }, "bind_" + npc.id);
                        if (bound) { try { b.Last?.SetImageColor(new Color(0.55f, 0.85f, 0.55f, 1f)); } catch { } }
                        b.End();
                    }
                }
                b.End();

                b.BeginRow(8f);
                b.AddButton(MbfText.L("关闭", "Close"), () => CustomUIManager.Instance?.CloseWindow(WindowId), "close");
                b.End();

                b.Show();
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] npc picker failed: " + ex.Message); }
        }
    }
}

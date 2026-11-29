using System;
using System.Collections.Generic;
using UnityEngine;

namespace MaoBingForge
{
    /// <summary>
    /// NPC 库存管理：左边选 NPC（可按来源筛选 + 拼音搜索），右边看/改该 NPC 在卖什么。
    /// </summary>
    internal static class MbfNpcManager
    {
        internal const string WindowId = "maobingforge_npcmgr";

        static string _npcId;
        static string _search = "";
        static string _sourceFilter;      // null = 全部
        static string _msg = "";
        static string _newId = "";
        static string _newName = "";

        // 分类里的两个特殊子条目（不是来源名）
        const string FilterSellers = "\u0001sellers";
        const string FilterNonSellers = "\u0001nonsellers";
        static float _listScroll = 1f;    // 左栏 NPC 列表的滚动位置（1 = 顶）

        static void SaveListScroll()
        {
            try
            {
                var win = CustomUIManager.Instance?.GetWindow(WindowId);
                var sr = win?.Rect != null ? win.Rect.GetComponentInChildren<UnityEngine.UI.ScrollRect>() : null;
                if (sr != null) _listScroll = sr.verticalNormalizedPosition;
            }
            catch { }
        }

        static void RestoreListScroll()
        {
            try
            {
                var win = CustomUIManager.Instance?.GetWindow(WindowId);
                var sr = win?.Rect != null ? win.Rect.GetComponentInChildren<UnityEngine.UI.ScrollRect>() : null;
                if (sr != null) sr.verticalNormalizedPosition = _listScroll;
            }
            catch { }
        }

        // 右栏物品格子（与物品墙同风格）
        const float CellW = 176f;
        const float IconSize = 92f;
        const float CellH = IconSize + 42f;

        static bool PinyinOn
        {
            get { try { return PlayerPrefs.GetInt("MaoBingForge.pinyin", 1) == 1; } catch { return true; } }
        }

        /// <summary>
        /// 这位 NPC 算不算「带货」：我们绑了规则，**或者它本来就自带货**（`nativeStock` 非空）。
        /// 只看规则会把原版商人全判成「不带货」，于是「★ 带货 NPC」永远是 0（玩家 2026-11-29 报的就是这个）。
        /// </summary>
        static bool Sells(MbfNpcSales.Npc n)
        {
            if (n == null) return false;
            try { if (MbfNpcSales.RulesFor(n.id).Count > 0) return true; } catch { }
            if (n.nativeStock != null && n.nativeStock.Count > 0) return true;

            // 我们自己造的「卖货型」NPC：即使还没配货，它也是带货的
            try
            {
                var def = MbfNpcCustom.All.Find(x => x != null && x.id == n.id);
                if (def != null) return def.intent != "BUY";
            }
            catch { }
            return false;
        }

        static bool SourceAliveFor(string source)        {
            if (string.IsNullOrEmpty(source) || source == "原版" || source == "手动") return true;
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

        /// <summary>柜台现况：不属于玩家的物品 = 客人寄卖的货（实时拉取，不做缓存）。</summary>
        static List<string> CounterStockNow()
        {
            var list = new List<string>();
            try
            {
                var front = EmporiumEntry.Instance?.frontInvinvElement;
                if (front?.childItems == null) return list;
                foreach (var it in front.childItems)
                {
                    if (it == null || string.IsNullOrEmpty(it.identifier)) continue;
                    try { if (GeneralHelper.IsItemOwned(it)) continue; } catch { }
                    if (!list.Contains(it.identifier)) list.Add(it.identifier);
                }
            }
            catch { }
            return list;
        }

        /// <summary>这位 NPC 现在是不是店里的那位客人。</summary>
        static bool IsHereNow(string npcId)
        {
            try
            {
                var bp = PlayerStore.Instance?.currentClientInstance?.GetClientBlueprint();
                return bp != null && bp.identifier == npcId;
            }
            catch { return false; }
        }

        /// <summary>买家想买什么：读当前客人的 clientBuyingTagList / clientBuyingIdList（不在场就空）。</summary>
        static List<string> BuyWantsNow(string npcId)
        {
            var list = new List<string>();
            try
            {
                var bp = PlayerStore.Instance?.currentClientInstance?.GetClientBlueprint();
                if (bp == null || bp.identifier != npcId) return list;

                try
                {
                    if (bp.clientBuyingTagList != null)
                        foreach (var t in bp.clientBuyingTagList)
                            if (!string.IsNullOrEmpty(t) && !list.Contains(t)) list.Add(t);
                }
                catch { }
                try
                {
                    if (bp.clientBuyingIdList != null)
                        foreach (var id in bp.clientBuyingIdList)
                            if (!string.IsNullOrEmpty(id) && !list.Contains(id)) list.Add(PrettyItem(id));
                }
                catch { }
            }
            catch { }
            return list;
        }

        /// <summary>掉落表短名（按钮里放得下）。</summary>
        static string ShortTable(string t)
        {
            switch (t)
            {
                case "packedFoodTable": return MbfText.L("食品", "Food");
                case "materialTable": return MbfText.L("材料", "Material");
                case "junkTable": return MbfText.L("废料", "Junk");
                case "householdTable": return MbfText.L("家居", "Household");
                case "medicalTable": return MbfText.L("医疗", "Medical");
                case "toolTable": return MbfText.L("工具", "Tool");
                case "makeshiftWeaponTable": return MbfText.L("武器", "Weapon");
                case "allModuleTable": return MbfText.L("模块", "Module");
                default: return string.IsNullOrEmpty(t) ? "?" : t;
            }
        }

        /// <summary>CustomUI 的 label 会按父级居中，统一加限宽让它左对齐。</summary>
        static void AlignLeft(CustomUIBuilder b, string text, float width = 620f)
        {
            try { b.AddLabel(text); b.Last?.SetFixedWidth(width); }
            catch { }
        }

        /// <summary>物品 id → 显示名（自建物品用玩家起的名字）。</summary>
        static string PrettyItem(string id)
        {
            try
            {
                foreach (var it in MbfItems.All)
                {
                    if (it.id != id) continue;
                    return string.IsNullOrEmpty(it.nameZh) ? id : (it.nameZh + " (" + id + ")");
                }
                var e = MbfRegistry.ById(id);
                if (e != null) return MbfRegistry.LabelOf(e) + " (" + id + ")";
            }
            catch { }
            return id;
        }

        /// <summary>从「新建 NPC」窗口跳过来配货：选中某位 NPC 再开面板。</summary>
        internal static void OpenFor(string npcId)
        {
            if (!string.IsNullOrEmpty(npcId))
            {
                _npcId = npcId;
                _sourceFilter = null;
                _search = "";
            }
            Open();
        }

        internal static void Open()
        {
            try
            {
                var ui = CustomUIManager.Instance;
                if (ui == null) return;
                SaveListScroll();                 // 重建前记住左栏滚动位置
                ModEntry.Log?.Log("[MaoBingForge] npc manager open");
                try { MbfNpcSales.CleanInvalidRules(); } catch { }   // 物品被删了，规则也要跟着清
                ui.CloseWindow(WindowId);
                MbfNpcSales.Load();

                // 来源列表（带每类数量：一眼看出哪类是被我们的规则挑出来的）
                var sources = new List<string>();
                var set = new HashSet<string>();
                foreach (var n in MbfNpcSales.Known)
                {
                    string src = string.IsNullOrEmpty(n.source) ? "原版" : n.source;
                    if (set.Add(src)) sources.Add(src);
                }
                sources.Sort((a, b) => a == "原版" ? -1 : (b == "原版" ? 1 : string.Compare(a, b, StringComparison.OrdinalIgnoreCase)));
                if (_sourceFilter != null && _sourceFilter != FilterSellers && _sourceFilter != FilterNonSellers && !set.Contains(_sourceFilter)) _sourceFilter = null;

                // 「带货」判定：**自己带的货（nativeStock）也算**——只看我们绑的规则会把原版商人判成不带货（玩家 报「带货 NPC 分类为 0」）
                int sellerCount = 0, nonSellerCount = 0;
                var sourceCount = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (var n in MbfNpcSales.Known)
                {
                    bool sells0 = Sells(n);
                    if (sells0) sellerCount++; else nonSellerCount++;
                    string src0 = string.IsNullOrEmpty(n.source) ? "原版" : n.source;
                    sourceCount[src0] = (sourceCount.TryGetValue(src0, out var c0) ? c0 : 0) + 1;
                }

                var visible = new List<MbfNpcSales.Npc>();
                foreach (var n in MbfNpcSales.Known)
                {
                    string src = string.IsNullOrEmpty(n.source) ? "原版" : n.source;
                    bool sells = Sells(n);

                    if (_sourceFilter == FilterSellers && !sells) continue;
                    if (_sourceFilter == FilterNonSellers && sells) continue;
                    if (_sourceFilter != null && _sourceFilter != FilterSellers && _sourceFilter != FilterNonSellers
                        && src != _sourceFilter) continue;

                    if (!string.IsNullOrEmpty(_search))
                    {
                        string q = _search.Trim();
                        bool hit = (n.id ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                                || (n.name ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
                        if (!hit && MbfPinyin.LooksLikePinyin(q))
                        {
                            string py = MbfPinyin.Initials(n.name ?? "");
                            if (!string.IsNullOrEmpty(py) && py.IndexOf(q.ToLowerInvariant(), StringComparison.Ordinal) >= 0) hit = true;
                        }
                        if (!hit) continue;
                    }
                    visible.Add(n);
                }

                var b = CustomUIManager.Window(WindowId, MbfText.L("NPC 库存", "NPC stock"), "overlay")
                    .SetSize(1100f, 680f)
                    .Center()
                    .SetDraggable(true)
                    .SetCloseOnEscape(true);

                b.AddHeader(MbfText.L("NPC 库存", "NPC stock"));

                b.BeginRow(8f);
                b.AddInput(MbfText.L("搜索 NPC 名字 / id / 拼音…", "search npc…"), _search, v => { _search = v ?? ""; Open(); }, "m_search");
                b.Last?.SetFixedWidth(280f);
                var srcOptions = new List<string>
                {
                    MbfText.L($"全部（{MbfNpcSales.Known.Count}）", $"All ({MbfNpcSales.Known.Count})"),
                    MbfText.L($"★ 带货 NPC（{sellerCount}）", $"★ Selling ({sellerCount})"),
                    MbfText.L($"不带货 NPC（{nonSellerCount}）", $"Not selling ({nonSellerCount})"),
                };
                foreach (var s in sources)
                    srcOptions.Add(s + "（" + (sourceCount.TryGetValue(s, out var sc) ? sc : 0) + "）");
                int cur = _sourceFilter == null ? 0
                        : (_sourceFilter == FilterSellers ? 1
                        : (_sourceFilter == FilterNonSellers ? 2
                        : Math.Max(3, 3 + sources.IndexOf(_sourceFilter))));
                b.AddDropdown(srcOptions, cur, idx =>
                {
                    if (idx <= 0) _sourceFilter = null;
                    else if (idx == 1) _sourceFilter = FilterSellers;
                    else if (idx == 2) _sourceFilter = FilterNonSellers;
                    else
                    {
                        int si = idx - 3;   // 后面每项都带「（数量）」，必须回到 sources 取原名
                        _sourceFilter = (si >= 0 && si < sources.Count) ? sources[si] : null;
                    }
                    Open();
                }, "m_src");
                b.Last?.SetFixedWidth(220f);
                b.AddFlexibleSpace();
                b.AddLabel(MbfText.L($"NPC {MbfNpcSales.Known.Count} 个 / 显示 {visible.Count} 个",
                                     $"{MbfNpcSales.Known.Count} NPC / {visible.Count} shown"));
                b.AddButton(MbfText.L("清理列表", "Prune"), () =>
                {
                    int n = MbfNpcSales.PruneKnown();
                    _msg = MbfText.L($"清理了 {n} 条无用 NPC 记录", $"Pruned {n} unused NPC entries");
                    Open();
                }, "prune");
                b.End();

                // 「添加带货 NPC」：大部分 NPC 不带货，也要能手动登记进来
                b.BeginRow(8f);
                b.AddInput(MbfText.L("NPC id（如 wio.chem_lab.seed_vendor）", "npc id"), _newId, v => { _newId = v ?? ""; }, "new_npc_id");
                b.Last?.SetFixedWidth(300f);
                b.AddInput(MbfText.L("显示名（可空）", "display name"), _newName, v => { _newName = v ?? ""; }, "new_npc_name");
                b.Last?.SetFixedWidth(200f);
                b.AddButton(MbfText.L("＋ 登记已有 NPC", "+ Register existing"), () =>
                {
                    string id = (_newId ?? "").Trim();
                    if (string.IsNullOrEmpty(id)) { _msg = MbfText.L("先填 NPC id", "Enter an npc id first"); Open(); return; }
                    MbfNpcSales.NoteManual(id, string.IsNullOrEmpty(_newName) ? null : _newName.Trim());
                    _msg = MbfText.L("已添加：" + id, "Added: " + id);
                    _npcId = id;
                    _newId = "";
                    _newName = "";
                    Open();
                }, "add_npc");
                b.End();

                // 自定义 NPC 的一切编辑都在物品墙「自定义 NPC」里（MbfNpcHub：新建/立绘/台词/配货四个页签），这里只管库存与配货
                b.BeginRow(10f);

                // 左：NPC 列表
                b.BeginPanel(360f, 480f, padding: 6f, spacing: 2f, id: "npc_list");
                var listPanel = b.Last?.Rect;
                if (listPanel != null) MbfWindow.AddPanelBackground(listPanel, new Color(0f, 0f, 0f, 0.35f));
                b.Last?.SetFixedWidth(360f);
                b.BeginScroll(460f);
                foreach (var n in visible)
                {
                    var npc = n;
                    bool on = _npcId == npc.id;
                    string label = (on ? "▶ " : "   ") + (string.IsNullOrEmpty(npc.name) ? npc.id : npc.name);
                    b.AddButton(label, () => { _npcId = npc.id; Open(); }, "npc_" + npc.id);
                    if (on) { try { b.Last?.SetImageColor(new Color(0.55f, 0.85f, 0.55f, 1f)); } catch { } }
                }
                b.End();
                b.End();

                // 右：该 NPC 的售卖清单
                b.BeginPanel(660f, 480f, padding: 8f, spacing: 4f, id: "npc_detail");
                var detailPanel = b.Last?.Rect;
                if (detailPanel != null) MbfWindow.AddPanelBackground(detailPanel, new Color(0f, 0f, 0f, 0.25f));
                b.Last?.SetFixedWidth(660f);
                // 内容可能很长（货多/自建物品多）→ 整栏可滚，避免撑出面板
                b.BeginScroll(430f);
                var sel = MbfNpcSales.Known.Find(x => x.id == _npcId);
                if (sel == null)
                {
                    b.AddLabel(MbfText.L("左边点一个 NPC 看它在卖什么。", "Pick an NPC on the left."));
                }
                else
                {
                    b.AddHeader((string.IsNullOrEmpty(sel.name) ? sel.id : sel.name) + "  (" + sel.id + ")");
                    AlignLeft(b, MbfText.L("来源：", "Source: ") + (string.IsNullOrEmpty(sel.source) ? "原版" : sel.source));

                    // ① 实时：柜台现在摆着的「客人带来的货」（不属于玩家 = 客人的）
                    var live = CounterStockNow();
                    bool inStore = IsHereNow(sel.id);
                    AlignLeft(b, MbfText.L("当前柜台在售（实时）：", "On the counter right now: ")
                                  + (inStore ? MbfText.L("（当前在场）", " (in store)") : MbfText.L("（当前不在场，下面是柜台现状）", " (not in store; counter only)")));
                    if (live.Count == 0)
                    {
                        AlignLeft(b, MbfText.L("  （柜台上没有客人寄卖的货）", "  (nothing on consignment)"));
                    }
                    else
                    {
                        foreach (var id0 in live) AlignLeft(b, "  · " + PrettyItem(id0));
                    }

                    // ② 原版写死的带货表（静态从 IL 读出来，不用等来访）
                    var vanilla = MbfVanillaStock.For(sel.id);
                    if (vanilla.Count > 0)
                    {
                        b.AddSeparator();
                        AlignLeft(b, MbfText.L("原版写死的带货（静态读取）：", "Vanilla hard-coded stock (static): "));
                        foreach (var id0 in vanilla) AlignLeft(b, "  · " + PrettyItem(id0));
                    }

                    // ②b 买家：想买什么（在场时实时读；不在场就只能看类型）
                    var wants = BuyWantsNow(sel.id);
                    if (wants.Count > 0)
                    {
                        b.AddSeparator();
                        AlignLeft(b, MbfText.L("想买什么（实时）：", "Wants to buy (live): "));
                        foreach (var w in wants) AlignLeft(b, "  · " + w);
                    }

                    // ②c 随机池：可能带的所有候选（如药铺种子贩子的种子池）
                    var pool = MbfVanillaStock.RandomPool(sel.id);
                    if (pool.Count > 0)
                    {
                        b.AddSeparator();
                        AlignLeft(b, MbfText.L($"随机候选池（共 {pool.Count} 种）：",
                                               $"Random pool ({pool.Count} kinds): "));
                        foreach (var id0 in pool) AlignLeft(b, "  · " + PrettyItem(id0));
                    }

                    // ③ 以往带过什么（观察记录，仅作参考）
                    if (sel.nativeStock != null && sel.nativeStock.Count > 0)
                    {
                        b.AddSeparator();
                        AlignLeft(b, MbfText.L("以往带过（累计记录）：", "Seen before (accumulated): "));
                        var shown = 0;
                        foreach (var id0 in sel.nativeStock)
                        {
                            if (shown++ >= 12) { AlignLeft(b, MbfText.L($"… 还有 {sel.nativeStock.Count - 12} 件", $"... {sel.nativeStock.Count - 12} more")); break; }
                            AlignLeft(b, "  · " + PrettyItem(id0));
                        }
                    }

                    b.AddSeparator();
                    AlignLeft(b, MbfText.L("要带的货（可编辑：数量 / 概率）：", "NPC stock (editable: qty / chance): "));
                    var rules = MbfNpcSales.RulesFor(sel.id);
                    if (rules.Count == 0) AlignLeft(b, MbfText.L("（没有绑定任何物品）", "(no items bound)"));
                    foreach (var r in rules)
                    {
                        var rule = r;
                        bool isLoot = string.Equals(rule.mode, "loot", StringComparison.OrdinalIgnoreCase);

                        // 一条规则 = 一张卡片（两行都包在里面，避免和上一条混在一起）
                        b.BeginPanel(628f, 78f, padding: 4f, spacing: 2f, id: "rule_" + rule.itemId);
                        var card = b.Last?.Rect;
                        if (card != null) MbfWindow.AddPanelBackground(card, new Color(0f, 0f, 0f, 0.28f));

                        // 第一行：物品名 + 数量（占满宽度，避免和按钮挤在一起）
                        b.BeginRow(6f);
                        AlignLeft(b, "▸ " + PrettyItem(rule.itemId) + $"   x{Mathf.Max(1, rule.count)}", 600f);
                        b.End();

                        // 第二行：操作按钮（短标签）
                        b.BeginRow(6f);
                        b.AddButton(isLoot ? MbfText.L("概率", "Chance") : MbfText.L("指定", "Fixed"), () =>
                        {
                            MbfNpcSales.SetMode(rule.npcId, rule.itemId, isLoot ? "npc" : "loot");
                            MbfNpcSales.ApplyLootRules();
                            Open();
                        }, "md_" + rule.itemId);
                        if (isLoot)
                        {
                            int ti = Mathf.Max(0, Array.IndexOf(MbfNpcSales.LootTables, rule.table));
                            b.AddButton(ShortTable(MbfNpcSales.LootTables[ti]), () =>
                            {
                                int next = (Array.IndexOf(MbfNpcSales.LootTables, rule.table) + 1) % MbfNpcSales.LootTables.Length;
                                MbfNpcSales.SetTable(rule.npcId, rule.itemId, MbfNpcSales.LootTables[next]);
                                MbfNpcSales.ApplyLootRules();
                                Open();
                            }, "tb_" + rule.itemId);
                        }
                        b.AddButton(MbfText.L("－", "-"), () =>
                        {
                            MbfNpcSales.Bind(rule.npcId, rule.itemId, Mathf.Max(1, rule.count - 1), rule.chance);
                            Open();
                        }, "q_m_" + rule.itemId);
                        b.AddButton(MbfText.L("＋", "+"), () =>
                        {
                            MbfNpcSales.Bind(rule.npcId, rule.itemId, Mathf.Min(20, Mathf.Max(1, rule.count) + 1), rule.chance);
                            Open();
                        }, "q_p_" + rule.itemId);
                        b.AddButton(MbfText.L($"{Mathf.Clamp(rule.chance, 1, 100)}%", $"{Mathf.Clamp(rule.chance, 1, 100)}%"), () =>
                        {
                            int cur = Mathf.Clamp(rule.chance, 1, 100);
                            int next = cur >= 100 ? 25 : (cur >= 75 ? 100 : (cur >= 50 ? 75 : (cur >= 25 ? 50 : 25)));
                            MbfNpcSales.SetChance(rule.npcId, rule.itemId, next);
                            Open();
                        }, "ch_" + rule.itemId);
                        b.AddButton(MbfText.L("上架", "Place"), () =>
                        {
                            int placed = 0;
                            int times = Mathf.Clamp(rule.count <= 0 ? 1 : rule.count, 1, 20);
                            for (int i = 0; i < times; i++)
                                if (MbfNpcSales.DeliverToCounter(rule.itemId)) placed++;
                            _msg = MbfText.L($"已上架 {placed} 件 {PrettyItem(rule.itemId)}", $"Placed {placed} x {PrettyItem(rule.itemId)}");
                            Open();
                        }, "pl_" + rule.itemId);
                        b.AddButton(MbfText.L("移除", "Remove"), () =>
                        {
                            MbfNpcSales.Unbind(rule.npcId, rule.itemId);
                            Open();
                        }, "rm_" + rule.itemId);
                        b.End();      // 第二行
                        b.End();      // 这张卡片
                    }

                    b.AddSeparator();
                    b.AddLabel(MbfText.L(
                        "说明：\n"
                        + "· 指定 —— 只有这位客人来访时才会带出这件货；概率＝该 NPC 每次来访带出它的机会。\n"
                        + "· 概率 —— 把这件货投进原版掉落表；谁掷到那张表都可能带出它（供应商、客人、箱子…），\n"
                        + "　　　　　 概率同时是表里的权重：100% ≈ 10%、50% ≈ 5%、10% ≈ 1%。\n"
                        + "· 种类 —— 投进哪张掉落表（食品 / 材料 / 废料 / 家居 / 医疗 / 工具 / 武器 / 模块），\n"
                        + "　　　　　 点按钮循环切换，决定「哪些人或箱子会掷到它」。",
                        "Notes:\n"
                        + "· Fixed — only THIS client brings it when visiting; the chance is how often it brings one.\n"
                        + "· Chance — put it into a vanilla loot table; anyone rolling that table may bring it\n"
                        + "　　　　 (suppliers, customers, containers...). The chance is also the table weight:\n"
                        + "　　　　 100%% = about 10%%, 50%% = about 5%%, 10%% = about 1%%.\n"
                        + "· Kind — which loot table it goes into (food / material / junk / household / medical /\n"
                        + "　　　　 tool / weapon / module). Click to cycle; it decides who can roll it."));
                    b.AddSeparator();

                    b.AddButton(MbfText.L($"全部上架（{MbfNpcSales.RulesFor(sel.id).Count} 条规则）", "Place all"), () =>
                    {
                        int n = 0;
                        foreach (var rule in MbfNpcSales.RulesFor(sel.id))
                        {
                            int times = Mathf.Clamp(rule.count <= 0 ? 1 : rule.count, 1, 20);
                            for (int i = 0; i < times; i++)
                            {
                                try { if (MbfNpcSales.DeliverToCounter(rule.itemId)) n++; }
                                catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] manual stock failed: " + ex.Message); }
                            }
                        }
                        _msg = MbfText.L($"已上架 {n} 件到柜台", $"Placed {n} item(s) on the counter");
                        ModEntry.Log?.Log($"[MaoBingForge] manual stock: {n} item(s) for {sel.id}");
                        Open();
                    }, "manual_stock");
                    b.AddLabel(MbfText.L("（来访时自动上架；也可点上面按钮立刻上架）",
                                         "(Placed automatically on visit; the button above places it now.)"));

                    b.AddSeparator();
                    b.AddButton(MbfText.L("＋ 添加要带的货（全部物品）", "+ Add stock (all items)"), () =>
                    {
                        MbfNpcStockPicker.Open(sel.id);
                    }, "add_stock");
                    AlignLeft(b, MbfText.L("要加新货？也可以从物品墙选中物品 → 「NPC 售卖」。",
                                           "Or: pick an item on the wall -> \"Sell via NPC\"."));
                }
                b.End();      // scroll
                b.End();      // panel

                b.End();   // row

                if (!string.IsNullOrEmpty(_msg)) b.AddWarning(_msg);

                b.BeginRow(8f);
                b.AddButton(MbfText.L("关闭", "Close"), () => CustomUIManager.Instance?.CloseWindow(WindowId), "m_close");
                b.End();

                b.Show();
                RestoreListScroll();              // 重建后回到原来的滚动位置
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] npc manager failed: " + ex.Message); }
        }
    }
}

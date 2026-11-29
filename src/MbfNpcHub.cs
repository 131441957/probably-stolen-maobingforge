using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace MaoBingForge
{
    /// <summary>
    /// 「自定义 NPC」总管理界面（一个入口，四个页签：新建/编辑、立绘、台词、配货）。
    ///
    /// 两个刻意的设计：
    ///   · **不用左右分栏**——页签里放 `BeginPanel` 容易在重建后塌成一条；
    ///     改成「下拉选 NPC + 整行编辑」，布局稳、窗口窄也能用。
    ///   · **重建后要回到原页签**——`EndTabs()` 永远选中第一页，所以 `_tabKey` 记住当前页，
    ///     建完后用 `HookTabs()` 把该页打开（与新建物品表单同一套做法）。
    /// </summary>
    internal static class MbfNpcHub
    {
        internal const string WindowId = "maobingforge_npchub";

        static string _tabKey = "new";       // new / pic / talk / stock
        static readonly string[] TabKeys = { "new", "pic", "talk", "stock" };

        // ① 新建/编辑
        static string _nameZh = "";
        static string _nameEn = "";
        static int _intent;
        static string _cycle = "7";
        static string _offset = "3";
        static string _budget = "800";
        static readonly List<string> _buyTags = new List<string>();
        static bool _buyTagsDirty;
        static string _faction = "";                    // 要挂的势力（空 = 不挂；只能挂一个，且只复用已有势力）

        // ② 立绘 / ③ 台词 共用的「当前选中的 NPC」
        static string _selId;
        static string _stage = "first";
        static readonly List<string> _draft = new List<string>();

        static string _msg;
        static string _delArmed;

        // 滚动位置：重建后按**像素**拨回原处（不能用归一化——内容高度一变就算歪）
        static float _scrollV = -1f;
        static int _scrollRestoreFrames;
        static bool _scrollLogged;

        static string TabTitle(string key)
        {
            switch (key)
            {
                case "pic": return MbfText.L("立绘", "Portrait");
                case "talk": return MbfText.L("台词", "Dialogue");
                case "stock": return MbfText.L("配货", "Stock");
                default: return MbfText.L("新建 / 编辑", "New / Edit");
            }
        }

        internal static void Open(string npcId = null)
        {
            try
            {
                var ui = CustomUIManager.Instance;
                if (ui == null) return;
                CaptureScroll();
                ui.CloseWindow(WindowId);
                MbfNpcCustom.EnsureLoaded();

                if (!string.IsNullOrEmpty(npcId) && MbfNpcCustom.All.Find(x => x != null && x.id == npcId) != null)
                    _selId = npcId;
                if (string.IsNullOrEmpty(_selId) || MbfNpcCustom.All.Find(x => x != null && x.id == _selId) == null)
                    _selId = MbfNpcCustom.All.Count > 0 ? MbfNpcCustom.All[0].id : null;

                if (!_buyTagsDirty) LoadBuyTagsIfEditing();

                var b = CustomUIManager.Window(WindowId, MbfText.L("自定义 NPC", "Custom NPCs"), "overlay")
                    .SetSize(1000f, 700f)
                    .Center()
                    .SetDraggable(true)
                    .SetCloseOnEscape(true);

                b.AddHeader(MbfText.L("自定义 NPC", "Custom NPCs"));
                if (!string.IsNullOrEmpty(_msg)) b.AddLabel(_msg, "hub_msg");

                b.BeginTabs(6f);
                b.BeginTab(TabTitle("new"));
                BuildNewTab(b);
                b.BeginTab(TabTitle("pic"));
                BuildPortraitTab(b);
                b.BeginTab(TabTitle("talk"));
                BuildTalkTab(b);
                b.BeginTab(TabTitle("stock"));
                BuildStockTab(b);
                b.EndTabs();
                HookTabs();

                b.BeginRow(8f);
                b.AddButton(MbfText.L("关闭", "Close"), () => CustomUIManager.Instance?.CloseWindow(WindowId), "hub_close");
                b.End();

                b.Show();
                QueueScrollRestore();
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] npc hub failed: " + ex.Message); }
        }

        // ---------------- 滚动：重建不跳回顶部 ----------------

        static UnityEngine.UI.ScrollRect FindScroll()
        {
            try
            {
                var w = CustomUIManager.Instance?.GetWindow(WindowId);
                if (w?.Rect == null) return null;
                var all = w.Rect.GetComponentsInChildren<UnityEngine.UI.ScrollRect>(true);
                foreach (var sr in all)
                    if (sr != null && sr.gameObject.activeInHierarchy) return sr;
                return all != null && all.Length > 0 ? all[0] : null;
            }
            catch { return null; }
        }

        static void CaptureScroll()
        {
            try
            {
                var sr = FindScroll();
                if (sr?.content != null) _scrollV = sr.content.anchoredPosition.y;
            }
            catch { }
        }

        static void QueueScrollRestore()
        {
            if (_scrollV > 0f)
            {
                _scrollRestoreFrames = 10;     // 布局要几帧才算完
                _scrollLogged = false;
            }
        }

        /// <summary>由 `MbfGridPump` 每帧调：按像素把内容拨回原处。</summary>
        internal static void TickScrollRestore()
        {
            if (_scrollRestoreFrames <= 0) return;
            _scrollRestoreFrames--;
            try
            {
                UnityEngine.Canvas.ForceUpdateCanvases();
                var sr = FindScroll();
                if (sr == null || sr.content == null || sr.viewport == null) return;

                try { UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(sr.content); } catch { }

                float max = Mathf.Max(0f, sr.content.rect.height - sr.viewport.rect.height);
                if (max <= 1f) return;                        // 还没算出来 → 下帧再试

                float y = Mathf.Clamp(_scrollV, 0f, max);
                var p = sr.content.anchoredPosition;
                p.y = y;
                sr.content.anchoredPosition = p;
                sr.verticalNormalizedPosition = Mathf.Clamp01(1f - y / max);

                if (!_scrollLogged)
                {
                    _scrollLogged = true;
                    ModEntry.Log?.Log($"[MaoBingForge] hub scroll: restored y={y:0.#}px (max={max:0.#})");
                }
            }
            catch { }
        }

        /// <summary>`EndTabs()` 永远回到第一页 → 按 `_tabKey` 打开该页，并给页签按钮挂「点了就记住」。</summary>
        static void HookTabs()
        {
            try
            {
                var w = CustomUIManager.Instance?.GetWindow(WindowId);
                if (w?.Rect == null) return;
                var all = w.Rect.GetComponentsInChildren<Transform>(true);

                foreach (var key in TabKeys)
                {
                    string title = TabTitle(key);
                    Transform page = null, tab = null;
                    foreach (var t in all)
                    {
                        if (t.name == "page_" + title) page = t;
                        else if (t.name == "tab_" + title) tab = t;
                    }
                    if (tab != null)
                    {
                        var btn = tab.GetComponent<UnityEngine.UI.Button>();
                        if (btn != null)
                        {
                            string k = key;
                            btn.onClick.AddListener(() => { _tabKey = k; });
                        }
                    }
                    bool on = key == _tabKey;
                    if (page != null) page.gameObject.SetActive(on);
                    if (tab != null)
                    {
                        // 页签的「选中」外观 = 按钮不可点（游戏内置页签就靠这个表现），
                        // 用 Select() 只会拿到焦点、颜色不变（玩家 截图：显示台词页、高亮却在新建页）
                        var btn2 = tab.GetComponent<UnityEngine.UI.Button>();
                        if (btn2 != null) btn2.interactable = !on;
                    }
                }
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] hub tabs hook failed: " + ex.Message); }
        }

        // ---------------- ① 新建 / 编辑 ----------------

        static void BuildNewTab(CustomUIBuilder b)
        {
            b.AddLabel(MbfText.L("按周期自己进店的客人。造好后可在「立绘 / 台词 / 配货」里继续完善。",
                                 "A client that walks in on a schedule. Refine it in the Portrait / Dialogue / Stock tabs."));

            b.BeginRow(8f);
            b.AddLabel(MbfText.L("中文名", "Name zh"));
            b.AddInput("采药人", _nameZh, v => { _nameZh = v ?? ""; }, "hub_zh");
            b.Last?.SetFixedWidth(170f);
            b.AddLabel(MbfText.L("英文名（同时是 id）", "Name en (also the id)"));
            b.AddInput("Herbalist", _nameEn, v => { _nameEn = v ?? ""; }, "hub_en");
            b.Last?.SetFixedWidth(190f);
            b.End();
            b.AddLabel(MbfText.L("NPC 的 id 由英文名生成；同名即同一位 NPC，再保存就是修改。",
                                 "The id comes from the English name; same name = same NPC (saving again edits it)."));

            b.BeginRow(8f);
            b.AddLabel(MbfText.L("类型", "Intent"));
            b.AddDropdown(new List<string> { MbfText.L("卖货", "Sells"), MbfText.L("收购", "Buys") }, _intent,
                idx => { _intent = idx; Open(null); }, "hub_intent");
            b.Last?.SetFixedWidth(120f);
            b.AddLabel(MbfText.L("每几天来", "Every N days"));
            b.AddInput("7", _cycle, v => { _cycle = v ?? ""; }, "hub_cycle");
            b.Last?.SetFixedWidth(60f);
            b.AddLabel(MbfText.L("第几天", "On day"));
            b.AddInput("3", _offset, v => { _offset = v ?? ""; }, "hub_offset");
            b.Last?.SetFixedWidth(60f);
            b.AddLabel(MbfText.L("预算", "Budget"));
            b.AddInput("800", _budget, v => { _budget = v ?? ""; }, "hub_budget");
            b.Last?.SetFixedWidth(90f);
            b.End();

            b.BeginRow(8f);
            b.AddLabel(MbfText.L("势力", "Faction"));
            var facIds = new List<string> { "" };
            var facLabels = new List<string> { MbfText.L("不挂势力", "None") };
            try
            {
                foreach (var kv in MbfNpcFaction.ListAll())
                {
                    facIds.Add(kv.Key);
                    facLabels.Add(kv.Value + "（" + kv.Key + "）");
                }
            }
            catch { }
            b.AddDropdown(facLabels, Math.Max(0, facIds.IndexOf(_faction)), idx =>
            {
                _faction = (idx >= 0 && idx < facIds.Count) ? facIds[idx] : "";
            }, "hub_faction");
            b.Last?.SetFixedWidth(320f);
            b.End();
            b.AddLabel(MbfText.L("列表里包含原版势力和其它模组注册的势力（例如「药渣」）；一位 NPC 只能挂一个。",
                                 "The list includes vanilla factions and factions registered by other mods; one NPC can join one."));

            if (_intent == 1)
            {
                LoadBuyTagsIfEditing();
                b.AddHeader(MbfText.L("要买什么（收购型）", "What it buys (BUY type)"));
                b.AddLabel(MbfText.L("勾选它收的类别（物品类型 + 附加标签）；一个都不勾 = 什么都收。",
                                     "Tick the categories it buys; none ticked = buys anything."));
                var tags = new List<string>();
                try { tags.AddRange(MbfItemTypes.AllTags()); } catch { }
                try { tags.AddRange(MbfItemTypes.ExtraTags()); } catch { }
                b.BeginScroll(140f);
                b.BeginGrid(3, 220f, 30f, 6f);
                foreach (var tg in tags)
                {
                    string tag = tg;
                    b.AddToggle(MbfItemTypes.TagLabel(tag), _buyTags.Contains(tag), v =>
                    {
                        _buyTagsDirty = true;
                        if (v) { if (!_buyTags.Contains(tag)) _buyTags.Add(tag); } else _buyTags.Remove(tag);
                    }, "hub_buy_" + tag);
                }
                b.End();
                b.End();
            }

            b.BeginRow(8f);
            b.AddButton(MbfText.L("保存", "Save"), SaveNew, "hub_save");
            b.AddButton(MbfText.L("清空输入", "Clear"), () =>
            {
                _nameZh = ""; _nameEn = ""; _intent = 0; _cycle = "7"; _offset = "3"; _budget = "800";
                _buyTags.Clear(); _buyTagsDirty = false; _faction = ""; _tabKey = "new"; Open(null);
            }, "hub_clear");
            b.End();

            b.AddSeparator();
            b.AddHeader(MbfText.L("已有的来访 NPC", "Existing visiting NPCs"));
            if (MbfNpcCustom.All.Count == 0)
            {
                b.AddLabel(MbfText.L("还没有。填上面 → 保存。", "None yet. Fill the row above and save."));
                return;
            }

            b.BeginScroll(170f);
            foreach (var cd in MbfNpcCustom.All.ToArray())
            {
                var def = cd;
                b.BeginRow(6f);
                b.AddLabel(RowLabel(def), "hub_row_" + def.id);
                b.Last?.SetFlexible(1f, 0f);

                b.AddButton(MbfText.L("载入", "Load"), () =>
                {
                    _nameZh = def.nameZh ?? "";
                    _nameEn = def.nameEn ?? "";
                    _intent = def.intent == "BUY" ? 1 : 0;
                    _cycle = def.cycleDays.ToString();
                    _offset = def.dayOffset.ToString();
                    _budget = def.budget.ToString();
                    _buyTags.Clear();
                    if (def.buyTags != null) _buyTags.AddRange(def.buyTags);
                    _buyTagsDirty = true;
                    _faction = def.faction ?? "";
                    _selId = def.id;
                    _msg = MbfText.L("已载入：" + def.id + "（改完点保存）", "Loaded: " + def.id + " (save to apply)");
                    _tabKey = "new";
                    Open(def.id);
                }, "hub_load_" + def.id);

                if (_delArmed == def.id)
                {
                    b.AddButton(MbfText.L("确认删除", "Confirm"), () =>
                    {
                        MbfNpcCustom.Remove(def.id);
                        _delArmed = null;
                        _msg = MbfText.L("已删除：" + def.id + "",
                                         "Removed: " + def.id + " (stock rules and portrait copy cleared)");
                        Open(null);
                    }, "hub_delok_" + def.id);
                }
                else
                {
                    b.AddButton(MbfText.L("删除", "Del"), () => { _delArmed = def.id; Open(null); }, "hub_del_" + def.id);
                }
                b.End();
            }
            b.End();
        }

        /// <summary>立绘大小/上下位置的步进（按钮用）。</summary>
        static void NudgePortrait(bool vertical, float dScale, float dY)
        {
            try
            {
                var d = MbfNpcCustom.All.Find(x => x != null && x.id == _selId);
                if (d == null) return;

                if (vertical) d.portraitY = Mathf.Clamp(d.portraitY + dY, -1f, 1f);
                else
                {
                    float cur = d.portraitScale > 0.005f ? d.portraitScale : 1f;
                    d.portraitScale = Mathf.Clamp(cur + dScale, 0.01f, 5f);   // 下限放到 0.01：别的玩家图片可能大得多
                }
                MbfNpcCustom.Save();
                Open(null);
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] portrait nudge failed: " + ex.Message); }
        }

        /// <summary>按倍率缩放立绘（÷2 对折、×2 放大），给「其它玩家图片特别大/特别小」用。</summary>
        static void ScalePortrait(float factor)
        {
            try
            {
                var d = MbfNpcCustom.All.Find(x => x != null && x.id == _selId);
                if (d == null) return;
                float cur = d.portraitScale > 0.005f ? d.portraitScale : 1f;
                d.portraitScale = Mathf.Clamp(cur * factor, 0.01f, 5f);
                MbfNpcCustom.Save();
                Open(null);
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] portrait scale failed: " + ex.Message); }
        }

        static string RowLabel(MbfNpcCustom.Def def)
        {
            string buyInfo = "";
            if (def.intent == "BUY")
            {
                var names = new List<string>();
                try
                {
                    if (def.buyTags != null)
                        foreach (var t in def.buyTags)
                            if (!string.IsNullOrEmpty(t)) names.Add(MbfItemTypes.TagLabel(t));
                }
                catch { }
                buyInfo = names.Count == 0
                    ? MbfText.L("  · 收：什么都收", "  · buys: anything")
                    : MbfText.L("  · 收：" + string.Join(" · ", names.ToArray(), 0, Math.Min(3, names.Count))
                                + (names.Count > 3 ? $" 等{names.Count}项" : ""),
                                "  · buys: " + string.Join(" · ", names.ToArray(), 0, Math.Min(3, names.Count))
                                + (names.Count > 3 ? $" +{names.Count - 3}" : ""));
            }
            int total = 0;
            try { foreach (var st in def.talk ?? new List<MbfNpcCustom.TalkStage>()) if (st?.lines != null) total += st.lines.Count; } catch { }
            string lines = total > 0 ? MbfText.L($"  · 台词池{total}句", $"  · {total} line(s)") : MbfText.L("  · 默认台词", "  · defaults");
            return $"{def.id}  ·  "
                 + (def.intent == "BUY" ? MbfText.L("收购", "buys") : MbfText.L("卖货", "sells"))
                 + MbfText.L($"  · 每 {def.cycleDays} 天第 {def.dayOffset} 天  · 预算 {def.budget}  · 来过{def.visits}次",
                             $"  · every {def.cycleDays}d day {def.dayOffset}  · budget {def.budget}  · visits {def.visits}")
                 + (string.IsNullOrEmpty(def.faction) ? MbfText.L("  · 无势力", "  · no faction") : "  · " + def.faction)
                 + buyInfo + lines
                 + (MbfNpcPortrait.FileFor(def.id) != null ? MbfText.L("  · 立绘✓", "  · portrait✓") : "");
        }

        static void SaveNew()
        {
            string key = (_nameEn ?? "").Trim();
            if (string.IsNullOrEmpty(key))
            {
                _msg = MbfText.L("请先填英文名", "Enter an English name first - the npc id comes from it");
                Open(null);
                return;
            }

            int cycle = 7, off = 3, budget = 800;
            int.TryParse(_cycle, out cycle);
            int.TryParse(_offset, out off);
            int.TryParse(_budget, out budget);

            var d = MbfNpcCustom.Upsert(key, (_nameZh ?? "").Trim(), key, _intent == 1 ? "BUY" : "SELL",
                cycle, off, budget, _intent == 1 ? new List<string>(_buyTags) : null, _faction);

            if (d == null)
            {
                _msg = MbfText.L("保存失败：英文名里要有字母或数字",
                                 "Save failed: the English name needs letters/digits (id is a-z0-9_ only)");
                Open(null);
                return;
            }

            _msg = MbfText.L("已保存：" + d.id, "Saved: " + d.id);
            _nameZh = ""; _nameEn = ""; _buyTags.Clear(); _buyTagsDirty = false;
            _selId = d.id;
            Open(d.id);
        }

        static void LoadBuyTagsIfEditing()
        {
            try
            {
                string id = MbfNpcCustom.IdFor((_nameEn ?? "").Trim());
                if (string.IsNullOrEmpty(id)) return;
                var def = MbfNpcCustom.All.Find(x => x != null && x.id == id);
                if (def == null) return;
                _buyTags.Clear();
                if (def.buyTags != null) _buyTags.AddRange(def.buyTags);
            }
            catch { }
        }

        // ---------------- 通用：选 NPC 的下拉 ----------------

        static void AddNpcPicker(CustomUIBuilder b, string idPrefix)
        {
            var ids = new List<string>();
            var labels = new List<string>();
            foreach (var d in MbfNpcCustom.All)
            {
                if (d == null) continue;
                ids.Add(d.id);
                labels.Add((string.IsNullOrEmpty(d.nameZh) ? d.id : d.nameZh) + "（" + d.id + "）");
            }
            if (ids.Count == 0) return;

            int cur = Math.Max(0, ids.IndexOf(_selId));
            b.BeginRow(8f);
            b.AddLabel(MbfText.L("NPC", "NPC"));
            b.AddDropdown(labels, cur, idx =>
            {
                if (idx >= 0 && idx < ids.Count)
                {
                    _selId = ids[idx];
                    _draft.Clear();
                    Open(null);
                }
            }, idPrefix + "_pick");
            b.Last?.SetFixedWidth(420f);
            b.End();
        }

        // ---------------- ② 立绘 ----------------

        static void BuildPortraitTab(CustomUIBuilder b)
        {
            if (MbfNpcCustom.All.Count == 0)
            {
                b.AddLabel(MbfText.L("先造一位 NPC，再来配立绘。", "Create an NPC first."));
                return;
            }

            AddNpcPicker(b, "hub_pic");

            var spr = MbfNpcPortrait.Load(_selId);
            if (spr != null)
            {
                b.BeginRow(10f);
                b.AddImage(spr, 170f, 170f);
                b.AddLabel(MbfText.L("已绑定：", "Bound: ") + Path.GetFileName(MbfNpcPortrait.FileFor(_selId))
                         + "\n" + MbfText.L("原始尺寸 ", "size ") + spr.texture.width + "×" + spr.texture.height);
                b.End();
            }
            else
            {
                b.AddLabel(MbfText.L("这位还没有立绘，进店会用原版农民立绘。", "No portrait yet (random vanilla farmer sprite)."));
            }

            // 大小 / 上下位置：用按钮步进（滑条在这个窗口里不显示，改成 −/+ 更可靠）
            var pdef = MbfNpcCustom.All.Find(x => x != null && x.id == _selId);
            float curScale = (pdef != null && pdef.portraitScale > 0.005f) ? pdef.portraitScale : 1f;
            float curY = pdef != null ? pdef.portraitY : 0f;

            b.BeginRow(8f);
            b.AddLabel(MbfText.L("大小", "Size"));
            b.AddButton("−", () => NudgePortrait(false, -0.05f, 0f), "hub_ps_minus");
            b.AddLabel(curScale.ToString("0.00") + "×", "hub_ps_val");
            b.Last?.SetFixedWidth(70f);
            b.AddButton("＋", () => NudgePortrait(false, 0.05f, 0f), "hub_ps_plus");
            b.AddButton(MbfText.L("大", "Big"), () => NudgePortrait(false, 0.25f, 0f), "hub_ps_big");
            b.AddButton(MbfText.L("小", "Small"), () => NudgePortrait(false, -0.25f, 0f), "hub_ps_small");
            b.AddButton("÷2", () => ScalePortrait(0.5f), "hub_ps_half");
            b.AddButton("×2", () => ScalePortrait(2f), "hub_ps_double");
            b.End();

            b.BeginRow(8f);
            b.AddLabel(MbfText.L("上下", "Vertical"));
            b.AddButton("↓", () => NudgePortrait(true, 0f, -0.05f), "hub_py_down");
            b.AddLabel(curY.ToString("0.00"), "hub_py_val");
            b.Last?.SetFixedWidth(70f);
            b.AddButton("↑", () => NudgePortrait(true, 0f, 0.05f), "hub_py_up");
            b.AddButton(MbfText.L("恢复默认", "Reset"), () =>
            {
                var d = MbfNpcCustom.All.Find(x => x != null && x.id == _selId);
                if (d != null) { d.portraitScale = 1f; d.portraitY = 0f; MbfNpcCustom.Save(); }
                _msg = MbfText.L("已恢复默认大小与位置", "Reset size and position");
                Open(null);
            }, "hub_preset");
            b.End();
            b.AddLabel(MbfText.L("改完下次进店生效；想马上看效果，去「配货」页点「立刻让它来一次」。",
                                 "Applies on the next visit; use the Stock tab -> Make it visit now to preview."));

            b.BeginRow(8f);
            b.AddButton(MbfText.L("解除绑定", "Unbind"), () =>
            {
                try
                {
                    foreach (var ext in new[] { ".png", ".jpg", ".jpeg" })
                    {
                        string p = Path.Combine(MbfNpcPortrait.BoundFolder, _selId + ext);
                        if (File.Exists(p)) File.Delete(p);
                    }
                    _msg = MbfText.L("已解除绑定", "Unbound (library source untouched)");
                }
                catch (Exception ex) { _msg = MbfText.L("解除失败：", "Unbind failed: ") + ex.Message; }
                Open(null);
            }, "hub_unbind");
            b.AddButton(MbfText.L("刷新", "Refresh"), () => Open(null), "hub_picrefresh");
            b.End();

            b.AddSeparator();
            var files = MbfNpcPortrait.Files();
            b.AddLabel(MbfText.L("从图库选一张（会自动复制一份，原图不变）：",
                                 "Library NpcPortraits (click a file name to bind it to Textures\\NpcPortraits\\<id>.png; source untouched):"));
            if (files.Count == 0)
            {
                b.AddLabel(MbfText.L("图库还是空的：把图片放进 Mods\\MaoBingForge\\NpcPortraits\\ 就行。",
                                     "Library is empty - drop png/jpg into Mods\\MaoBingForge\\NpcPortraits\\."));
                return;
            }

            b.BeginScroll(220f);
            foreach (var fn in files)
            {
                string file = fn;
                // 整行都是按钮（点路径条任意位置就绑定）；已绑定的那行高亮 + ✔ + 后缀说明
                string boundName = _selId != null ? Path.GetFileName(MbfNpcPortrait.FileFor(_selId) ?? "") : "";
                bool isBound = !string.IsNullOrEmpty(boundName)
                            && string.Equals(Path.GetFileNameWithoutExtension(boundName), Path.GetFileNameWithoutExtension(file), StringComparison.OrdinalIgnoreCase);

                string label = (isBound ? "✔ " : "   ") + file
                             + (isBound ? MbfText.L("　← 当前立绘", "  <- current portrait (selected)") : "");

                b.AddButton(label, () =>
                {
                    if (isBound) return;    // 已经选中，别重复复制
                    bool ok = !string.IsNullOrEmpty(_selId) && MbfNpcPortrait.UseExisting(_selId, file);
                    _msg = ok ? MbfText.L("立绘已绑定：" + file, "Portrait bound: " + file)
                              : MbfText.L("绑定失败，请先选一位 NPC", "Bind failed (select an NPC first)");
                    Open(null);
                }, "hub_use_" + file);
                b.Last?.SetFlexible(1f, 0f);   // 撑满整行，方便点
                if (isBound)
                {
                    try
                    {
                        b.Last?.SetImageColor(new Color(0.42f, 0.78f, 0.5f, 1f));   // 选中：绿底
                        b.Last?.SetTextColor(new Color(0.06f, 0.12f, 0.06f, 1f));   // 深字，保证对比
                    }
                    catch { }
                }
            }
            b.End();
        }

        // ---------------- ③ 台词（台词池）----------------

        static void BuildTalkTab(CustomUIBuilder b)
        {
            if (MbfNpcCustom.All.Count == 0)
            {
                b.AddLabel(MbfText.L("先造一位 NPC，再来写台词。", "Create an NPC first."));
                return;
            }

            AddNpcPicker(b, "hub_talk");

            var def = MbfNpcCustom.All.Find(x => x != null && x.id == _selId);
            if (def == null) return;

            // 台词池：四段，点一下切换
            b.AddLabel(MbfText.L("每段写多句，进店时随机取一句；第一次来用「初次见面」，之后用「平常」。",
                                 "Line pool: each stage holds several lines; a random one is used per visit (first visit = First, then Regular)."));
            b.BeginRow(6f);
            foreach (var st in MbfNpcCustom.StageNames)
            {
                string stage = st;
                int cnt = MbfNpcCustom.StageLines(def, stage).Count;
                string label = (stage == _stage ? "▶ " : "") + MbfNpcCustom.StageLabel(stage) + (cnt > 0 ? $"（{cnt}）" : "");
                b.AddButton(label, () =>
                {
                    _stage = stage;
                    _draft.Clear();
                    _draft.AddRange(MbfNpcCustom.StageLines(def, stage));
                    Open(null);
                }, "hub_stage_" + stage);
            }
            b.End();

            if (_draft.Count == 0)
            {
                // 该段还没配：把默认句当作草稿起点，方便直接改
                _draft.AddRange(MbfNpcCustom.StageLines(def, _stage));
                if (_draft.Count == 0 && _stage == "regular")
                    _draft.AddRange(MbfNpcCustom.DefaultLines(def.intent == "BUY"));
            }

            b.AddSeparator();
            b.AddLabel(MbfText.L("正在编辑：", "Editing: ") + MbfNpcCustom.StageLabel(_stage)
                     + MbfText.L("", "  (empty falls back: first -> regular -> default)"));

            if (_draft.Count == 0)
                b.AddLabel(MbfText.L("这一段还没有台词，点「＋ 加一句」开始写。",
                                     "This stage is empty (falls back to Regular -> defaults). Click + Add line to start."));

            b.BeginScroll(260f);
            for (int i = 0; i < _draft.Count; i++)
            {
                int idx = i;
                b.BeginRow(6f);
                b.AddLabel((idx + 1).ToString(), "hub_no_" + idx);
                b.Last?.SetFixedWidth(24f);
                b.AddInput(MbfText.L("这一句…", "line…"), _draft[idx], v => { _draft[idx] = v ?? ""; }, "hub_line_" + idx);
                b.Last?.SetFlexible(1f, 0f);
                b.AddButton("✕", () => { if (idx < _draft.Count) _draft.RemoveAt(idx); Open(null); }, "hub_ldel_" + idx);
                b.End();
            }
            b.End();

            b.BeginRow(8f);
            b.AddButton(MbfText.L("＋ 加一句", "+ Add line"), () => { _draft.Add(""); Open(null); }, "hub_ladd");
            b.AddButton(MbfText.L("保存这一段", "Save stage"), () =>
            {
                var target = MbfNpcCustom.All.Find(x => x != null && x.id == _selId);
                if (target == null) { _msg = MbfText.L("找不到这位 NPC", "NPC not found"); Open(null); return; }

                var lines = MbfNpcCustom.EnsureStage(target, _stage);
                lines.Clear();
                foreach (var s in _draft)
                {
                    string t = (s ?? "").Trim();
                    if (!string.IsNullOrEmpty(t)) lines.Add(t);
                }
                MbfNpcCustom.Save();
                _msg = MbfText.L($"已保存「{MbfNpcCustom.StageLabel(_stage)}」{lines.Count} 句", $"Saved {lines.Count} line(s) in this stage");
                Open(null);
            }, "hub_lsave");
            b.AddButton(MbfText.L("清空这一段", "Clear stage"), () =>
            {
                var target = MbfNpcCustom.All.Find(x => x != null && x.id == _selId);
                if (target != null) { MbfNpcCustom.EnsureStage(target, _stage).Clear(); MbfNpcCustom.Save(); }
                _draft.Clear();
                _msg = MbfText.L("已清空这一段", "Stage cleared");
                Open(null);
            }, "hub_lreset");
            b.End();
        }

        // ---------------- ④ 配货 ----------------

        static void BuildStockTab(CustomUIBuilder b)
        {
            b.AddLabel(MbfText.L("配货（谁带哪些货）在「NPC 库存」里做。",
                                 "Assigning stock lives in the NPC stock window (it pulls the counter and every item)."));
            if (MbfNpcCustom.All.Count > 0) AddNpcPicker(b, "hub_stock");

            b.BeginRow(8f);
            b.AddButton(MbfText.L("打开 NPC 库存面板", "Open NPC stock"), () =>
            {
                CustomUIManager.Instance?.CloseWindow(WindowId);
                MbfNpcManager.OpenFor(_selId);
            }, "hub_openstock");
            b.AddButton(MbfText.L("立刻让它来一次", "Make it visit now"), () =>
            {
                _msg = MbfNpcCustom.ForceSpawn(_selId);
                Open(null);
            }, "hub_force");
            b.AddButton(MbfText.L("清空来访记录", "Clear visit count"), () =>
            {
                var d = MbfNpcCustom.All.Find(x => x != null && x.id == _selId);
                if (d == null) { _msg = MbfText.L("当前没选中 NPC", "No NPC selected"); Open(null); return; }
                d.visits = 0;
                MbfNpcCustom.Save();
                _msg = MbfText.L("已清空「" + d.id + "」的来访记录（下次算初次见面）",
                                 "Cleared visit count for " + d.id + " (next visit counts as first meeting)");
                Open(null);
            }, "hub_clearvisits");
            b.End();

            var def = MbfNpcCustom.All.Find(x => x != null && x.id == _selId);
            b.AddLabel(def == null
                ? MbfText.L("当前没选中 NPC。", "No NPC selected.")
                : MbfText.L("当前选中：", "Selected: ") + def.id
                  + MbfText.L($"　来过 {def.visits} 次", $"  visits: {def.visits}"));
        }
    }
}

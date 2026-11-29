using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace MaoBingForge
{
    /// <summary>
    /// 自定义来访 NPC：每天刷客人时（`ModHook.OnGenerateCustomerNormal`）按「周期 + 日偏移」进店。
    ///
    /// 写法照抄原版/ ChemLab 的范式（笔记 #9）：
    ///   · `new StoreClient()` → 填 identifier / displayName / spriteName / clientIntent
    ///   · 买卖用 `clientBuyingTagList`（**tag 驱动**，和原版客人同一套判定）
    ///   · `AddBasicDialog()` + `CompleteClientCreation(false)` 收尾
    ///   · `ModHelper.SetClientSource(client, ModId)` 让审计/面板认得是我们的
    ///   · 只能通过 `manager.AddClient(client)` 进店（队列由原版管）
    /// 卖什么货不在这里配：走现有 `MbfNpcSales.Rules`（npcId 对得上就上架），
    /// 所以「新建 NPC → 在管理面板给它配货」是同一条老链路。
    /// </summary>
    internal static class MbfNpcCustom
    {
        internal class Def
        {
            public string id;                     // mbf_npc_<key>
            public string nameZh;
            public string nameEn;
            public string intent = "SELL";        // SELL = 卖货 / BUY = 收购
            public int budget = 800;
            public int cycleDays = 7;             // 每 N 天来一次
            public int dayOffset = 3;             // 在周期的第几天（0..N-1）
            public List<string> buyTags = new List<string>();   // BUY 时收什么（tag；空 = ALL_TYPE 什么都收）
            public List<string> lines = new List<string>();     // 旧版单串台词（兼容；等同 regular 段）
            public List<TalkStage> talk = new List<TalkStage>(); // 台词池：first / regular / pick / late 四段
            public int visits;                                  // 来过几次（决定用哪段台词）
            public bool enabled = true;
            public string faction = "";                  // 挂哪个势力（空 = 不挂；只复用别人的势力）
            public string sprite = "";                          // 空 = 随机原版农民立绘
            public float portraitScale = 1f;                    // 立绘缩放倍率（1 = 自动贴合原版高度）
            public float portraitY = 0f;                        // 立绘垂直微调（世界单位）
        }

        /// <summary>台词池里的一段：名字 + 若干句（随机取一句，按顺序也可）。</summary>
        internal class TalkStage
        {
            public string name;
            public List<string> lines = new List<string>();
        }

        internal static readonly string[] StageNames = { "first", "regular", "pick", "late" };

        internal static string StageLabel(string name)
        {
            switch (name)
            {
                case "first": return MbfText.L("初次见面", "First meeting");
                case "regular": return MbfText.L("平常", "Regular");
                case "pick": return MbfText.L("挑货时", "While picking");
                case "late": return MbfText.L("老主顾", "Regular customer");
                default: return name;
            }
        }

        class FileShape
        {
            public int version = 1;
            public List<Def> npcs = new List<Def>();
        }

        internal static readonly List<Def> All = new List<Def>();

        static readonly Dictionary<string, int> _lastDay = new Dictionary<string, int>(StringComparer.Ordinal);
        static StoreClientManager _lastManager;      // 最近一次刷客人拿到的 manager（「立刻来一次」用）
        static bool _loaded;
        static bool _hooked;

        internal static string DataFile => Path.Combine(MbfItems.ModFolder, "Data", "custom_npcs.json");

        internal static void EnsureLoaded()
        {
            if (!_loaded)
            {
                _loaded = true;
                Load();
            }
            Hook();
        }

        internal static void Load()
        {
            try
            {
                All.Clear();
                if (!File.Exists(DataFile)) return;
                var shape = JsonConvert.DeserializeObject<FileShape>(File.ReadAllText(DataFile));
                if (shape?.npcs == null) return;
                foreach (var d in shape.npcs)
                {
                    if (d == null || string.IsNullOrEmpty(d.id)) continue;
                    // 迁移：早期版本给 NPC 挂过本模组自建的 FACTION_MBF_TRADERS，现在不再注册该势力
                    if (d.faction == "FACTION_MBF_TRADERS") d.faction = "";
                    All.Add(d);
                }
                ModEntry.Log?.Log($"[MaoBingForge] custom npcs: {All.Count}");
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] custom npc load failed: " + ex.Message); }
        }

        internal static void Save()
        {
            try
            {
                System.IO.Directory.CreateDirectory(Path.GetDirectoryName(DataFile));
                var shape = new FileShape { npcs = All };
                File.WriteAllText(DataFile, JsonConvert.SerializeObject(shape, Formatting.Indented));
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] custom npc save failed: " + ex.Message); }
        }

        /// <summary>新建/覆盖一个 NPC（id 由英文名派生，撞了就加后缀）。</summary>
        internal static Def Upsert(string key, string nameZh, string nameEn, string intent, int cycleDays, int dayOffset, int budget, List<string> buyTags = null, string faction = null)

        {
            string id = "mbf_npc_" + SafeKey(key);
            if (string.IsNullOrEmpty(SafeKey(key))) return null;

            var def = All.Find(x => x.id == id);
            if (def == null)
            {
                def = new Def { id = id };
                All.Add(def);
            }
            def.nameZh = string.IsNullOrEmpty(nameZh) ? nameEn : nameZh;
            def.nameEn = string.IsNullOrEmpty(nameEn) ? def.nameZh : nameEn;
            def.intent = intent == "BUY" ? "BUY" : "SELL";
            def.cycleDays = Mathf.Clamp(cycleDays, 1, 60);
            def.dayOffset = ((dayOffset % def.cycleDays) + def.cycleDays) % def.cycleDays;
            def.budget = Mathf.Clamp(budget, 1, 1000000);

            // 收购范围（tag）：传 null = 不动；传空表 = 清空（回到「什么都收」的 ALL_TYPE 兜底）
            if (faction != null) def.faction = faction;

            if (buyTags != null)
            {
                def.buyTags = new List<string>();
                foreach (var t in buyTags)
                    if (!string.IsNullOrEmpty(t) && !def.buyTags.Contains(t)) def.buyTags.Add(t);
            }
            Save();
            // 先登记进「已知 NPC」，这样第一次来访之前就能在管理面板给它配货
            try { MbfNpcSales.NoteManual(def.id, def.nameZh); } catch { }
            ModEntry.Log?.Log($"[MaoBingForge] custom npc saved: {def.id} ({def.intent}, every {def.cycleDays}d +{def.dayOffset}, budget {def.budget})");
            return def;
        }

        /// <summary>
        /// 彻底删掉一位自建 NPC：**配置 + 配货规则 + 已知记录 + 立绘文件**全部清掉。
        /// 只删 json 里的条目会在管理面板留幽灵记录（`NoteManual` 加的那条），也会让立绘文件一直躺着。
        /// </summary>
        internal static void Remove(string id)
        {
            try
            {
                if (string.IsNullOrEmpty(id)) return;

                All.RemoveAll(x => x != null && x.id == id);
                _lastDay.Remove(id);
                Save();

                // 配货规则 + 已知 NPC 记录
                try { MbfNpcSales.ForgetNpc(id); } catch { }

                // 立绘文件：**只删运行目录里复制出来的那份**，图库 NpcPortraits 里的源文件绝不动
                try
                {
                    foreach (var ext in new[] { ".png", ".jpg", ".jpeg" })
                    {
                        string p = System.IO.Path.Combine(MbfNpcPortrait.BoundFolder, id + ext);
                        if (File.Exists(p)) { File.Delete(p); ModEntry.Log?.Log("[MaoBingForge] portrait copy deleted: " + id + ext); }
                    }
                }
                catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] portrait delete failed: " + ex.Message); }

                ModEntry.Log?.Log("[MaoBingForge] custom npc removed: " + id);
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] custom npc remove failed: " + ex.Message); }
        }

        /// <summary>英文名 → 正式 id（`mbf_npc_&lt;a-z0-9_&gt;`）。UI 预览立绘时用同一个规则，避免两处算法走偏。</summary>
        internal static string IdFor(string name)
        {
            string key = SafeKey(name);
            return string.IsNullOrEmpty(key) ? null : "mbf_npc_" + key;
        }

        internal static string SafeKey(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            var sb = new System.Text.StringBuilder();
            foreach (char c in raw.ToLowerInvariant())
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_') sb.Append(c);
            return sb.ToString();
        }

        static void Hook()
        {
            if (_hooked) return;
            _hooked = true;
            try
            {
                ModHook.OnGenerateCustomerNormal += OnGenerate;
                ModEntry.Log?.Log("[MaoBingForge] custom npc hook installed");
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] custom npc hook failed: " + ex.Message); }
        }

        static void OnGenerate(StoreClientManager manager)
        {
            try
            {
                if (manager == null || All.Count == 0) return;
                EnsureLoaded();
                _lastManager = manager;
                int day = StoreStation.GetDayCounter();

                foreach (var d in All.ToArray())
                {
                    if (d == null || !d.enabled || string.IsNullOrEmpty(d.id)) continue;

                    int cycle = Mathf.Max(1, d.cycleDays);
                    if (day % cycle != d.dayOffset) continue;

                    if (_lastDay.TryGetValue(d.id, out var last) && last == day) continue;   // 一天只来一次

                    Spawn(manager, d, day);
                }
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] custom npc spawn failed: " + ex.Message); }
        }

        /// <summary>
        /// 不等周期，立刻让这位 NPC 进店一次（调试/验收用）。
        /// 只有本局已经刷过一次客人、我们拿到过 manager 才办得到——返回一句人话给 UI 显示。
        /// </summary>
        internal static string ForceSpawn(string id)
        {
            try
            {
                EnsureLoaded();
                var d = All.Find(x => x != null && x.id == id);
                if (d == null) return "找不到这位 NPC";
                if (_lastManager == null) return "还没刷过客人：先在店里过一天，再点这里";

                int day = StoreStation.GetDayCounter();
                Spawn(_lastManager, d, day);
                return "已让它进店";
            }
            catch (Exception ex)
            {
                ModEntry.Log?.Warning("[MaoBingForge] custom npc force spawn failed: " + ex.Message);
                return "失败：" + ex.Message;
            }
        }

        /// <summary>默认台词（没配台词时用）。返回 2 句。</summary>
        internal static List<string> DefaultLines(bool buy)
        {
            return buy
                ? new List<string>
                {
                    MbfText.L("听说这儿有好东西，我看看。", "Heard there's good stock here. Let me see."),
                    MbfText.L("价钱好说我就要。", "If the price is right, I'll take it."),
                }
                : new List<string>
                {
                    MbfText.L("货带来了，自己挑。", "Brought my goods. Pick what you like."),
                    MbfText.L("下次还不知道什么时候来。", "No telling when I'll be back."),
                };
        }

        /// <summary>
        /// 这位 NPC 这次要念的台词。按台词池取：
        ///   ① 第一次来 → `first` 段；之后 → `regular` 段；
        ///   ② 该段没配就退回 `regular`，再退回旧版 `lines[]`，最后退回默认两句。
        /// 段内**随机取一句**（同一段写得越多越耐听）。
        /// </summary>
        internal static List<string> LinesOf(Def d)
        {
            var outList = new List<string>();

            if (d != null)
            {
                string stage = d.visits <= 0 ? "first" : "regular";
                var got = StageLines(d, stage);
                if (got.Count == 0 && stage != "regular") got = StageLines(d, "regular");
                if (got.Count > 0)
                {
                    // 段里随机挑一句（不是按顺序念完，避免每次来访都一模一样）
                    int pick = UnityEngine.Random.Range(0, got.Count);
                    outList.Add(got[pick]);
                    outList.AddRange(DefaultLines(d.intent == "BUY").GetRange(1, 1));   // 收尾那句保持固定
                    return outList;
                }

                if (d.lines != null)
                    foreach (var s in d.lines)
                        if (!string.IsNullOrEmpty(s)) outList.Add(s);
            }

            if (outList.Count == 0) outList = DefaultLines(d != null && d.intent == "BUY");
            return outList;
        }

        /// <summary>取某一段里配了的句子（空行过滤）。</summary>
        internal static List<string> StageLines(Def d, string stage)
        {
            var list = new List<string>();
            try
            {
                if (d?.talk == null) return list;
                foreach (var st in d.talk)
                {
                    if (st == null || st.name != stage || st.lines == null) continue;
                    foreach (var s in st.lines)
                        if (!string.IsNullOrEmpty(s) && s.Trim().Length > 0) list.Add(s);
                }
            }
            catch { }
            return list;
        }

        /// <summary>确保四个段都存在（UI 编辑时用）。</summary>
        internal static List<string> EnsureStage(Def d, string stage)
        {
            if (d == null) return new List<string>();
            if (d.talk == null) d.talk = new List<TalkStage>();
            var st = d.talk.Find(x => x != null && x.name == stage);
            if (st == null)
            {
                st = new TalkStage { name = stage };
                d.talk.Add(st);
            }
            if (st.lines == null) st.lines = new List<string>();
            return st.lines;
        }

        static void Spawn(StoreClientManager manager, Def d, int day)
        {
            try
            {
                var c = new StoreClient();
                c.identifier = d.id;
                c.displayName = MbfText.L(
                    string.IsNullOrEmpty(d.nameZh) ? d.id : d.nameZh,
                    string.IsNullOrEmpty(d.nameEn) ? d.id : d.nameEn);
                try { c.spriteName = string.IsNullOrEmpty(d.sprite) ? SpriteDict.GetRandomFarmerSpriteName() : d.sprite; } catch { }

                // 势力：只挂玩家选的、且此刻真实存在的（空/失效就保持默认——本模组不自建势力）
                try
                {
                    if (!string.IsNullOrEmpty(d.faction) && MbfNpcFaction.IsValid(d.faction))
                        c.clientFaction = d.faction;
                }
                catch { }

                bool buy = d.intent == "BUY";
                c.clientIntent = buy ? StoreClient.ClientIntent.BUY : StoreClient.ClientIntent.SELL;
                if (buy)
                {
                    try { c.SetBudget(Mathf.Max(1, d.budget)); } catch { }
                    try
                    {
                        c.clientBuyingTagList.Clear();
                        if (d.buyTags != null)
                            foreach (var t in d.buyTags)
                                if (!string.IsNullOrEmpty(t) && !c.clientBuyingTagList.Contains(t)) c.clientBuyingTagList.Add(t);
                        if (c.clientBuyingTagList.Count == 0) c.clientBuyingTagList.Add("ALL_TYPE");   // 兜底：什么都收
                    }
                    catch { }
                }

                string who = c.displayName;
                var lines = LinesOf(d);      // 台词管理器里配的台词（空则默认两句）

                try
                {
                    // 按顺序念：第一句 SetText，其余 NextDialogue()，最后一句挂「对话结束」的回调
                    var dlg = c.mainDialogue.SetText(who, lines[0]);
                    for (int i = 1; i < lines.Count; i++)
                        dlg = dlg.NextDialogue().SetText(who, lines[i]);

                    dlg.SetEndAction(() =>
                    {
                        try
                        {
                            if (!buy) MbfNpcSales.StockFor(d.id, "custom-npc");
                        }
                        catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] custom npc stock failed: " + ex.Message); }
                    });
                }
                catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] custom npc dialogue failed: " + ex.Message); }

                try { c.AddBasicDialog(); } catch { }
                try { c.CompleteClientCreation(false); } catch { }
                try { ModHelper.SetClientSource(c, ModEntry.ModId); } catch { }

                manager.AddClient(c);
                _lastDay[d.id] = day;
                try { d.visits++; Save(); } catch { }   // 记一次来访：决定下次用 first 还是 regular 段
                ModEntry.Log?.Log($"[MaoBingForge] custom npc spawned: {d.id} ({d.intent}) day={day} faction={c.clientFaction} portrait={(MbfNpcPortrait.FileFor(d.id) != null ? "yes" : "no")}");
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] custom npc build failed (" + d.id + "): " + ex.Message); }
        }
    }
}

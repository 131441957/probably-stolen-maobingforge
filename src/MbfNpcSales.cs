using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using UnityEngine;

namespace MaoBingForge
{
    /// <summary>
    /// 让指定的 NPC（客人）来卖自建物品。
    ///
    /// 做法：在 `ModHook.OnGenerateCustomerNormal` 时看当前客人的 identifier，
    /// 命中配置就把物品塞进 `currentClientInstance.gridInv`（客人携带的 10x10 网格）。
    /// 放置用原版写法：`storage.TryFindOneValidInventorySlot(item).TryAcceptOnce(-1)`。
    ///
    /// NPC 列表是**懒收集**的：每来一个客人就记下其 identifier/displayName，
    /// 这样原生 NPC 和其他 mod 的 NPC 都会自然出现在列表里（不去反射调用 create()，避免副作用）。
    /// </summary>
    internal static class MbfNpcSales
    {
        internal class Npc
        {
            public string id;
            public string name;
            public string source;
            public List<string> nativeStock = new List<string>();   // 上次自带的货（原版/所属 mod）
        }

        internal class Rule
        {
            public string npcId;
            public string itemId;
            public int count = 1;
            public int chance = 100;   // 每次来访出现的概率（%）
            public string mode = "npc";  // "npc" = 指定这位客人带；"loot" = 投放到掉落表（全局随机）
            public string table = "packedFoodTable";   // mode=="loot" 时用哪张表
        }

        class FileShape
        {
            public int version = 1;
            public List<Npc> known = new List<Npc>();
            public List<Rule> rules = new List<Rule>();
        }

        internal static readonly List<Npc> Known = new List<Npc>();
        internal static readonly List<Rule> Rules = new List<Rule>();

        // 同一次来访只上架一次（多条触发路径可能同时命中）
        static string _stockedNpc;
        static float _stockedAt = -999f;
        static bool _loaded;

        static string DataFile => Path.Combine(MbfItems.ModFolder, "Data", "npc_sales.json");

        internal static void Load()
        {
            if (_loaded) return;
            try
            {
                if (!File.Exists(DataFile)) { _loaded = true; return; }
                var f = JsonConvert.DeserializeObject<FileShape>(File.ReadAllText(DataFile, Encoding.UTF8));
                Known.Clear();
                Rules.Clear();
                if (f?.known != null) foreach (var n in f.known) if (n != null && !string.IsNullOrEmpty(n.id)) Known.Add(n);
                if (f?.rules != null) foreach (var r in f.rules) if (r != null && !string.IsNullOrEmpty(r.npcId)) Rules.Add(r);
                _loaded = true;
                ModEntry.Log?.Log($"[MaoBingForge] npc sales: {Known.Count} known npc, {Rules.Count} rule(s)");
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] npc sales load failed: " + ex.Message); }
        }

        internal static void Save()
        {
            try
            {
                var f = new FileShape { known = Known, rules = Rules };
                byte[] bytes = new UTF8Encoding(false).GetBytes(JsonConvert.SerializeObject(f, Formatting.Indented));
                string dir = Path.Combine(MbfItems.ModFolder, "Data");
                System.IO.Directory.CreateDirectory(dir);
                File.WriteAllBytes(DataFile, bytes);
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] npc sales save failed: " + ex.Message); }
        }

        /// <summary>
        /// 主动扫描全局 NPC：反射所有「返回 StoreClient 的静态无参方法」并调用一次，
        /// 取 identifier / displayName（游戏昵称）+ 来源（原版 / 哪个 mod）。
        /// mod 的 NPC 如果也是这种工厂写法，会被一并扫到。
        /// </summary>
        internal static int ScanAllNpcs()
        {
            int found = 0;
            try
            {
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type[] types;
                    try { types = asm.GetTypes(); } catch { continue; }
                    foreach (var type in types)
                    {
                        if (type == null) continue;
                        System.Reflection.MethodInfo[] methods;
                        try
                        {
                            methods = type.GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                        }
                        catch { continue; }

                        foreach (var m in methods)
                        {
                            try
                            {
                                if (m.ReturnType != typeof(StoreClient)) continue;
                                if (m.GetParameters().Length != 0) continue;
                                var client = m.Invoke(null, null) as StoreClient;
                                if (client == null || string.IsNullOrEmpty(client.identifier)) continue;
                                if (Remember(client, SourceOf(type.Assembly))) found++;
                            }
                            catch { }
                        }
                    }
                }
                // ② 派系池里的 entries（mod 的 NPC 通常注册在这里）
                try
                {
                    var pools = new List<RandomClientPool>();
                    var f = typeof(StoreClientList).GetField("factionPools",
                        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                    if (f?.GetValue(null) is System.Collections.IEnumerable list)
                        foreach (var p in list) if (p is RandomClientPool pool) pools.Add(pool);

                    var g = typeof(StoreClientList).GetField("generalPool",
                        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                    if (g?.GetValue(null) is RandomClientPool gp) pools.Add(gp);

                    foreach (var pool in pools)
                    {
                        if (pool?.entries == null) continue;
                        foreach (var entry in pool.entries)
                        {
                            try
                            {
                                if (entry?.create == null) continue;
                                var client = entry.create() as StoreClient;
                                if (client == null || string.IsNullOrEmpty(client.identifier)) continue;
                                string src = SourceOf(entry.create.Method.DeclaringType.Assembly);
                                if (Remember(client, src)) found++;
                            }
                            catch { }
                        }
                    }
                }
                catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] pool scan failed: " + ex.Message); }

                if (found > 0) { Save(); ModEntry.Log?.Log($"[MaoBingForge] npc scan: +{found} new"); }
                else ModEntry.Log?.Log("[MaoBingForge] npc scan: nothing new");
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] npc scan failed: " + ex.Message); }
            return found;
        }

        /// <summary>常用的原版掉落表（官方文档列出）。</summary>
        internal static readonly string[] LootTables =
        {
            "packedFoodTable", "materialTable", "junkTable", "householdTable",
            "medicalTable", "toolTable", "makeshiftWeaponTable", "allModuleTable",
        };

        /// <summary>
        /// 把一件物品摆成「客人带来的货」——官方文档推荐的三件套：
        ///   ModHelper.SpawnItem → SetItemOwnerShip(item, false) → MoveItemToFrontCounter(item)
        /// </summary>
        internal static bool DeliverToCounter(string itemId)
        {
            try
            {
                var item = ModHelper.SpawnItem(itemId);
                if (item == null) return false;
                ModHelper.SetItemOwnerShip(item, false);          // false = 客人的货
                ModHelper.MoveItemToFrontCounter(item);
                return true;
            }
            catch (Exception ex)
            {
                ModEntry.Log?.Warning("[MaoBingForge] deliver failed for " + itemId + ": " + ex.Message);
                return false;
            }
        }

        /// <summary>把「模式 = 概率」的规则投进原版掉落表（官方 API：ModHelper.AddLootEntry）。</summary>
        internal static void ApplyLootRules()
        {
            Load();
            int n = 0;
            foreach (var r in Rules)
            {
                if (r == null || string.IsNullOrEmpty(r.itemId)) continue;
                if (!string.Equals(r.mode, "loot", StringComparison.OrdinalIgnoreCase)) continue;

                string table = string.IsNullOrEmpty(r.table) ? "packedFoodTable" : r.table;
                int weight = Mathf.Clamp(r.chance, 1, 100);
                try
                {
                    ModHelper.AddLootEntry(ModEntry.ModId, table, r.itemId, weight);
                    n++;
                }
                catch (Exception ex) { ModEntry.Log?.Warning($"[MaoBingForge] loot entry failed ({table}/{r.itemId}): {ex.Message}"); }
            }
            if (n > 0) ModEntry.Log?.Log($"[MaoBingForge] loot rules applied: {n}");
        }

        internal static void SetMode(string npcId, string itemId, string mode)
        {
            Load();
            foreach (var r in Rules)
            {
                if (r.npcId != npcId || r.itemId != itemId) continue;
                r.mode = mode;
                Save();
                return;
            }
        }

        internal static void SetTable(string npcId, string itemId, string table)
        {
            Load();
            foreach (var r in Rules)
            {
                if (r.npcId != npcId || r.itemId != itemId) continue;
                r.table = table;
                Save();
                return;
            }
        }

        /// <summary>把某个 NPC 的绑定物品摆上柜台（带概率与日志）。同一次来访只上架一次。</summary>
        internal static void StockFor(string npcId, string reason)
        {
            try
            {
                // 去重：同一个 NPC 在 10 秒内只上架一次（三条路径可能同时命中）
                if (_stockedNpc == npcId && UnityEngine.Time.realtimeSinceStartup - _stockedAt < 10f)
                {
                    ModEntry.Log?.Log($"[MaoBingForge] inject skipped (dup, {reason}): {npcId}");
                    return;
                }
                _stockedNpc = npcId;
                _stockedAt = UnityEngine.Time.realtimeSinceStartup;

                var rules = RulesFor(npcId);
                if (rules.Count == 0) return;
                int n = 0;
                foreach (var r in rules)
                {
                    if (!RollChance(r))
                    {
                        ModEntry.Log?.Log($"[MaoBingForge] inject skipped by chance: {r.itemId} ({r.chance}%)");
                        continue;
                    }
                    int times = Math.Clamp(r.count <= 0 ? 1 : r.count, 1, 20);
                    for (int i = 0; i < times; i++)
                    {
                        try
                        {
                            if (DeliverToCounter(r.itemId)) n++;
                        }
                        catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] stock item failed: " + ex.Message); }
                    }
                }
                if (n > 0) ModEntry.Log?.Log($"[MaoBingForge] inject ({reason}): {n} item(s) for {npcId}");
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] StockFor failed: " + ex.Message); }
        }

        /// <summary>Harmony 钩子（AddClient）调这里：记下客人 + 立刻存盘。</summary>
        internal static void RememberFromHook(StoreClient client)
        {
            try
            {
                Load();
                if (Remember(client, SourceOfClient(client))) Save();
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] remember hook failed: " + ex.Message); }
        }

        /// <summary>客人来源：优先用它自己的 sourceModId（mod 通过 ModHelper.SetClientSource 写的）。</summary>
        static string SourceOfClient(StoreClient c)
        {
            try
            {
                string modId = null;
                try { modId = c?.sourceModId; } catch { }
                if (string.IsNullOrEmpty(modId)) return "原版";
                string label = null;
                try { label = ModSourceHelper.GetModDisplayName(modId); } catch { }
                return string.IsNullOrEmpty(label) ? modId : label;
            }
            catch { return "原版"; }
        }

        static string SourceOf(System.Reflection.Assembly asm)
        {
            try
            {
                var mod = ModSourceHelper.FindModByAssembly(asm);
                if (mod?.Manifest != null)
                {
                    string label = null;
                    try { label = ModSourceHelper.GetModDisplayName(mod.Manifest.ID); } catch { }
                    if (string.IsNullOrEmpty(label)) label = mod.Manifest.Name;
                    if (string.IsNullOrEmpty(label)) label = mod.Manifest.ID;
                    return label;
                }
            }
            catch { }
            return "原版";
        }

        /// <summary>每个客人生成时调用：记录 NPC（含 mod 用 AddClient 塞进来的）+ 按规则塞货。</summary>
        internal static void OnClientGenerated(StoreClientManager manager)
        {
            try
            {
                Load();

                // ① manager.clientStack 是 public List<StoreClient>，mod 的客人就在里面
                try
                {
                    if (manager?.clientStack != null)
                    {
                        foreach (var c in manager.clientStack)
                            if (c != null && !string.IsNullOrEmpty(c.identifier)) Remember(c, SourceOfClient(c));
                        Save();
                    }
                }
                catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] clientStack scan failed: " + ex.Message); }

                var inst = PlayerStore.Instance?.currentClientInstance;
                var bp = inst?.GetClientBlueprint();
                if (bp == null) return;

                string id = bp.identifier;
                if (string.IsNullOrEmpty(id)) return;
                Remember(bp, SourceOfClient(bp));

                // 这里不再塞货：客人生成时往柜台/前台塞东西会干扰原版的排队与到店判断，
                // 甚至把客人挤出队列。货改在「客人离开后」由 OnClientLeft 摆上柜台。
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] npc inject failed: " + ex.Message); }
        }

        internal static bool Remember(StoreClient bp, string source = "原版")
        {
            if (bp == null || string.IsNullOrEmpty(bp.identifier)) return false;
            foreach (var n in Known)
            {
                if (n.id != bp.identifier) continue;
                if (!string.IsNullOrEmpty(bp.displayName)) n.name = bp.displayName;
                if (!string.IsNullOrEmpty(source)) n.source = source;
                return false;
            }
            Known.Add(new Npc
            {
                id = bp.identifier,
                name = string.IsNullOrEmpty(bp.displayName) ? bp.identifier : bp.displayName,
                source = source,
            });
            return true;
        }

        internal static void Bind(string npcId, string itemId, int count = 1, int chance = 100)
        {
            Load();
            int ch = Mathf.Clamp(chance, 1, 100);
            foreach (var r in Rules)
            {
                if (r.npcId != npcId || r.itemId != itemId) continue;
                r.count = Mathf.Clamp(count <= 0 ? 1 : count, 1, 20);
                if (chance > 0) r.chance = ch;
                Save();
                return;
            }
            Rules.Add(new Rule { npcId = npcId, itemId = itemId, count = Mathf.Clamp(count <= 0 ? 1 : count, 1, 20), chance = ch });
            Save();
            ModEntry.Log?.Log($"[MaoBingForge] npc rule: {npcId} sells {itemId} x{count} @{ch}%");
        }

        /// <summary>按概率决定这次要不要带该物品。</summary>
        internal static bool RollChance(Rule r)
        {
            try
            {
                int ch = r == null ? 100 : Mathf.Clamp(r.chance, 1, 100);
                if (ch >= 100) return true;
                return RNG.Roll(ch);
            }
            catch { return true; }
        }

        /// <summary>改概率（UI 里循环 25→50→75→100）。</summary>
        internal static void SetChance(string npcId, string itemId, int chance)
        {
            Load();
            foreach (var r in Rules)
            {
                if (r.npcId != npcId || r.itemId != itemId) continue;
                r.chance = Mathf.Clamp(chance, 1, 100);
                Save();
                return;
            }
        }

        /// <summary>记下这位 NPC 这次自带的货（供界面展示“本来卖什么”）。合并去重，不会丢历史。</summary>
        internal static void RecordNativeStock(string npcId, List<string> ids)
        {
            if (string.IsNullOrEmpty(npcId) || ids == null || ids.Count == 0) return;
            try
            {
                Load();
                foreach (var n in Known)
                {
                    if (n.id != npcId) continue;
                    if (n.nativeStock == null) n.nativeStock = new List<string>();
                    bool changed = false;
                    foreach (var id in ids)
                    {
                        if (string.IsNullOrEmpty(id) || n.nativeStock.Contains(id)) continue;
                        n.nativeStock.Add(id);
                        changed = true;
                    }
                    if (changed) Save();
                    return;
                }
            }
            catch { }
        }

        /// <summary>
        /// 瘦身 NPC 列表：只保留「有绑定规则的」和「非原版的（mod NPC）」，
        /// 把扫描时灌进来的几百条原版记录清掉（原版带货已由 vanilla_stock.json 提供）。
        /// </summary>
        internal static int PruneKnown()
        {
            Load();
            var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in Rules) if (r != null && !string.IsNullOrEmpty(r.npcId)) keep.Add(r.npcId);

            int before = Known.Count;
            Known.RemoveAll(n => n == null || (string.IsNullOrEmpty(n.id))
                              || (!keep.Contains(n.id) && (string.IsNullOrEmpty(n.source) || n.source == "原版")));
            int removed = before - Known.Count;
            if (removed > 0) Save();
            ModEntry.Log?.Log($"[MaoBingForge] prune known: -{removed} (left {Known.Count})");
            return removed;
        }

        /// <summary>
        /// 清掉「指向已不存在物品」的规则（物品被删了，规则还留着 → 界面上会看到幽灵条目）。
        /// 判定：该 id 既不是自建物品，也不在游戏物品目录里。
        /// </summary>
        internal static int CleanInvalidRules()
        {
            Load();
            int removed = 0;
            for (int i = Rules.Count - 1; i >= 0; i--)
            {
                var r = Rules[i];
                if (r == null || string.IsNullOrEmpty(r.itemId)) { Rules.RemoveAt(i); removed++; continue; }
                if (Exists(r.itemId)) continue;

                Rules.RemoveAt(i);
                removed++;
                ModEntry.Log?.Log($"[MaoBingForge] rule dropped (item gone): {r.npcId} / {r.itemId}");
            }
            if (removed > 0) Save();
            return removed;
        }

        static bool Exists(string itemId)
        {
            try
            {
                foreach (var it in MbfItems.All) if (it != null && it.id == itemId) return true;
            }
            catch { }
            try
            {
                if (MbfRegistry.ById(itemId) != null) return true;
            }
            catch { }
            try
            {
                var item = DirectoryMaster.Item(itemId, false);
                if (item != null) return true;
            }
            catch { }
            return false;
        }

        /// <summary>手动登记一个 NPC（不等它出现）。</summary>
        internal static void NoteManual(string npcId, string displayName)
        {
            Load();
            foreach (var n in Known) if (n.id == npcId) return;
            Known.Add(new Npc { id = npcId, name = string.IsNullOrEmpty(displayName) ? npcId : displayName, source = "手动" });
            Save();
            ModEntry.Log?.Log($"[MaoBingForge] npc noted manually: {npcId}");
        }

        internal static void Unbind(string npcId, string itemId)
        {
            Load();
            Rules.RemoveAll(r => r.npcId == npcId && r.itemId == itemId);
            Save();
        }

        /// <summary>
        /// 彻底忘掉一位 NPC：删掉它全部的配货规则 + 从「已知 NPC」列表里移除。
        /// 删我们自建的 NPC 时必须调这个，否则管理面板里会留一条点了没反应的幽灵记录。
        /// </summary>
        internal static void ForgetNpc(string npcId)
        {
            try
            {
                if (string.IsNullOrEmpty(npcId)) return;
                Load();
                int rules = Rules.RemoveAll(r => r != null && r.npcId == npcId);
                int known = Known.RemoveAll(n => n != null && n.id == npcId);
                Save();
                ModEntry.Log?.Log($"[MaoBingForge] npc forgotten: {npcId} (rules={rules}, known={known})");
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] npc forget failed: " + ex.Message); }
        }

        /// <summary>某个 NPC 的所有售卖规则（供注入钩子用）。</summary>
        internal static List<Rule> RulesFor(string npcId)
        {
            var list = new List<Rule>();
            try
            {
                Load();
                foreach (var r in Rules) if (r.npcId == npcId) list.Add(r);
            }
            catch { }
            return list;
        }

        internal static bool IsBound(string npcId, string itemId)
        {
            Load();
            foreach (var r in Rules) if (r.npcId == npcId && r.itemId == itemId) return true;
            return false;
        }
    }
}

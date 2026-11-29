using System;
using System.Collections.Generic;
using System.Reflection;

namespace MaoBingForge
{
    /// <summary>
    /// 从原版客人工厂里「静态读出」带货清单。
    ///
    /// 原版没有数据表：货是写死在 `CreateXxx()` 的 `SetEndAction` 里的
    ///   `PlayerStore.Instance.AddDirectSellingItemToTable("scrap_metal", false, …)`
    /// 所以只能读 IL：抓 `AddDirectSellingItemToTable` 调用前最近的一个 `ldstr`，
    /// 那就是物品 id；同时抓 `storeClient.identifier = "..."` 的赋值拿到 NPC id。
    ///
    /// 结果用于界面上「原版会带什么」的展示（不改游戏行为）。
    /// </summary>
    internal static class MbfVanillaStock
    {
        static Dictionary<string, List<string>> _cache;

        internal static List<string> For(string npcId)
        {
            var all = All();
            return all.TryGetValue(npcId ?? "", out var list) ? list : new List<string>();
        }

        /// <summary>
        /// 随机池：有些 mod 的客人是「从一堆候选里随机抽几件」（如 ChemLab 的种子贩子
        /// 从 `ChemPlants.All` 抽 3 个 seedId）。这类静态读不出“这一期带什么”，
        /// 但能把**候选池**读出来给玩家看。
        /// </summary>
        internal static List<string> RandomPool(string npcId)
        {
            var list = new List<string>();
            try
            {
                if (string.IsNullOrEmpty(npcId)) return list;
                bool chem = npcId.IndexOf("chem_lab", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!chem) return list;

                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type[] types;
                    try { types = asm.GetTypes(); } catch { continue; }
                    foreach (var t in types)
                    {
                        if (t == null || t.Name != "ChemPlants") continue;

                        var f = t.GetField("All", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                        object allObj = f != null ? f.GetValue(null) : null;
                        if (allObj == null)
                        {
                            // All 通常是属性（ChemPlants.All => _plants）
                            var p = t.GetProperty("All", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                            if (p != null) allObj = p.GetValue(null);
                        }

                        if (allObj is System.Collections.IEnumerable all)
                        {
                            foreach (var p in all)
                            {
                                if (p == null) continue;
                                var pt = p.GetType();
                                string seedId = pt.GetField("seedId")?.GetValue(p) as string;
                                string pid = pt.GetField("id")?.GetValue(p) as string;
                                if (string.IsNullOrEmpty(seedId)) continue;
                                if (!string.IsNullOrEmpty(pid) && pid.Contains("relic_herb")) continue;
                                if (!list.Contains(seedId)) list.Add(seedId);
                            }
                        }
                        if (list.Count > 0) break;
                    }
                    if (list.Count > 0) break;
                }
                if (list.Count > 0) ModEntry.Log?.Log($"[MaoBingForge] random pool for {npcId}: {list.Count}");
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] random pool failed: " + ex.Message); }
            return list;
        }

        internal static Dictionary<string, List<string>> All()
        {
            if (_cache != null) return _cache;

            // ① 优先读打包好的静态表（由反编译源码生成，最准、零运行时开销）
            try
            {
                string path = System.IO.Path.Combine(MbfItems.ModFolder, "Data", "vanilla_stock.json");
                if (System.IO.File.Exists(path))
                {
                    var root = Newtonsoft.Json.Linq.JObject.Parse(System.IO.File.ReadAllText(path, System.Text.Encoding.UTF8));
                    var stock = root["stock"] as Newtonsoft.Json.Linq.JObject;
                    if (stock != null)
                    {
                        var map0 = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                        foreach (var kv in stock)
                        {
                            var list = new List<string>();
                            var arr = kv.Value as Newtonsoft.Json.Linq.JArray;
                            if (arr != null) foreach (var t in arr) { var s = t?.ToString(); if (!string.IsNullOrEmpty(s)) list.Add(s); }
                            if (list.Count > 0) map0[kv.Key] = list;
                        }
                        if (map0.Count > 0)
                        {
                            _cache = map0;
                            ModEntry.Log?.Log($"[MaoBingForge] vanilla stock table (json): {map0.Count} npc(s)");
                            return _cache;
                        }
                    }
                }
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] vanilla stock json failed: " + ex.Message); }

            var map = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var m in typeof(StoreClientList).GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
                {
                    try
                    {
                        if (m.ReturnType != typeof(StoreClient)) continue;
                        if (m.GetParameters().Length != 0) continue;

                        var body = m.GetMethodBody();
                        if (body == null) continue;
                        var il = body.GetILAsByteArray();
                        if (il == null || il.Length == 0) continue;

                        string npcId = null;
                        string lastStr = null;
                        var items = new List<string>();
                        int i = 0;
                        while (i < il.Length)
                        {
                            int size = OpSizeAt(il, i, out ushort key);
                            if (size <= 0) break;

                            if (key == 0x72 && i + 4 < il.Length)              // ldstr
                            {
                                try
                                {
                                    int token = BitConverter.ToInt32(il, i + 1);
                                    lastStr = m.Module.ResolveString(token);
                                }
                                catch { lastStr = null; }
                            }
                            else if ((key == 0x7D || key == 0x7E) && i + 4 < il.Length)   // stfld / stsfld
                            {
                                try
                                {
                                    int token = BitConverter.ToInt32(il, i + 1);
                                    var f = m.Module.ResolveField(token, m.DeclaringType?.GetGenericArguments(), null);
                                    if (f != null && f.Name == "identifier" && npcId == null && !string.IsNullOrEmpty(lastStr))
                                        npcId = lastStr;
                                }
                                catch { }
                            }
                            else if ((key == 0x28 || key == 0x6F) && i + 4 < il.Length)   // call / callvirt
                            {
                                try
                                {
                                    int token = BitConverter.ToInt32(il, i + 1);
                                    var callee = m.Module.ResolveMethod(token, m.DeclaringType?.GetGenericArguments(), null);
                                    if (callee != null && callee.Name == "AddDirectSellingItemToTable"
                                        && !string.IsNullOrEmpty(lastStr) && !items.Contains(lastStr))
                                    {
                                        items.Add(lastStr);
                                    }
                                }
                                catch { }
                                lastStr = null;
                            }
                            i += size;
                        }

                        if (!string.IsNullOrEmpty(npcId) && items.Count > 0)
                        {
                            if (!map.TryGetValue(npcId, out var list)) { list = new List<string>(); map[npcId] = list; }
                            foreach (var id in items) if (!list.Contains(id)) list.Add(id);
                        }
                    }
                    catch { }
                }
                _cache = map;
                ModEntry.Log?.Log($"[MaoBingForge] vanilla stock table: {map.Count} npc(s)");
            }
            catch (Exception ex)
            {
                ModEntry.Log?.Warning("[MaoBingForge] vanilla stock scan failed: " + ex.Message);
                _cache = map;
            }
            return map;
        }

        /// <summary>返回这条 IL 指令的字节长度与 opcode key（双字节 opcode = 0xFE00 | 次字节）。</summary>
        static int OpSizeAt(byte[] il, int i, out ushort key)
        {
            key = il[i];
            int size;
            if (il[i] == 0xFE && i + 1 < il.Length)
            {
                key = (ushort)(0xFE00 | il[i + 1]);
                size = _opSize.TryGetValue(key, out var s2) ? s2 : 2;
            }
            else
            {
                size = _opSize.TryGetValue(key, out var s1) ? s1 : 1;
            }
            if (i + size > il.Length) return 0;
            return size;
        }

        static readonly Dictionary<ushort, int> _opSize = BuildOpSize();

        static Dictionary<ushort, int> BuildOpSize()
        {
            var map = new Dictionary<ushort, int>();
            try
            {
                foreach (var f in typeof(System.Reflection.Emit.OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
                {
                    if (!(f.GetValue(null) is System.Reflection.Emit.OpCode oc)) continue;
                    int size;
                    switch (oc.OperandType)
                    {
                        case System.Reflection.Emit.OperandType.InlineNone: size = oc.Size == 2 ? 2 : 1; break;
                        case System.Reflection.Emit.OperandType.ShortInlineBrTarget:
                        case System.Reflection.Emit.OperandType.ShortInlineI:
                        case System.Reflection.Emit.OperandType.ShortInlineVar: size = oc.Size + 1; break;
                        case System.Reflection.Emit.OperandType.InlineVar: size = oc.Size + 1; break;
                        case System.Reflection.Emit.OperandType.InlineI8:
                        case System.Reflection.Emit.OperandType.InlineR: size = oc.Size + 1; break;
                        case System.Reflection.Emit.OperandType.InlineSwitch: size = -1; break;   // 变长，遇到就停
                        default: size = oc.Size + 1; break;
                    }
                    map[(ushort)oc.Value] = size;
                }
            }
            catch { }
            return map;
        }
    }
}

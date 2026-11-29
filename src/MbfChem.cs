using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using HarmonyLib;
using Newtonsoft.Json;
using UnityEngine;

namespace MaoBingForge
{
    /// <summary>
    /// 化学「产物线」：自己注册液体 + 自己跑反应规则。
    ///
    /// 0.46D 的机制（反编译 + ChemLab 实践核实）：
    ///   · 原版 `ChemicalHelper.HandleTemperatureReaction(container)` 每帧跑完它自己那 23 个反应；
    ///     任何 mod 都可以在它后面挂 Postfix，读同一个容器的液体标签做自己的事。
    ///   · 容器必须有 `CONTAINER_TEMP_TAG`（加热板 / 冰箱提供），温度是 double。
    ///   · 液体就是容器上的一个 int 标签：key = `Liquid.currentPart`（`CURRENT_PART_<ID大写>`），
    ///     值 = 微升（µL）。读写都是 `container.ModifyTag(liquid.currentPart, s => s.Enable().SetInt(n), true)`。
    ///   · **加新液体** = 往 `Liquid.Liquids` 和 `Liquid.LiquidDict` 里塞一条（两处都要，否则查不到）；
    ///     `SetIdentifier` 不是 public，直接写 `identifier` / `part` / `currentPart` 三个字段。
    ///
    /// 所以「产物」不需要改游戏代码：注册我们的液体 + 一条规则表就够了。
    /// 数据：`Data/liquids_mbf.json`（自定义液体）、`Data/reactions_mbf.json`（反应规则）。
    /// </summary>
    internal static class MbfChem
    {
        // ---------------- 数据模型 ----------------

        internal class LiquidDef
        {
            public string id;
            public string name;      // 中文显示名（游戏中文环境）
            public string nameEn;    // 英文显示名（英文环境必须给，否则中文会变方块）
            public string color = "cccccc";
            public float lethality;
            public float euphoria;
            public double boil = 100;
            public int purifier;
        }

        internal class LiquidFile { public List<LiquidDef> liquids = new List<LiquidDef>(); }

        internal class ReactionInput
        {
            public string liquid;
            public int min = 1;
            public string ratioOf;      // 相对量：按「ratioOf 那种液体的处理量」算
            public double ratio;
            public bool consume = true; // 溶剂可以写 false（不消耗）
        }

        internal class ReactionBonus { public string liquid; public double share; }

        internal class ReactionRule
        {
            public string id;
            public string note;
            public List<ReactionInput> inputs = new List<ReactionInput>();
            public double tempMin;
            public double tempMax = 1000;
            // 两段式（可选）：先在这个温区「熔融」打标记，降温后再结晶/反应
            public double meltTempMin = -1;
            public double meltTempMax = -1;
            public string outLiquid;
            public double outYield = 1.0;
            public string waste;
            public ReactionBonus bonus;
            // 产物也可以是「物品」：直接生成一件塞进玩家背包（机器输出格 API 还没接）
            public string outItem;
            public int outItemCount = 1;
        }

        internal class ReactionFile { public List<ReactionRule> reactions = new List<ReactionRule>(); }

        /// <summary>成型机配方：给「某种液体」配一件产出物品（原版 `ChemFinisherRecipe`）。</summary>
        internal class FinisherDef
        {
            public string item;      // 产出物品 id（必须是已注册的自建物品）
            public string liquid;    // 活性成分（我们的或原版液体 id）
            public int volume = 2000;
            public bool dry = true;
        }

        internal class FinisherFile { public List<FinisherDef> finishers = new List<FinisherDef>(); }

        // ---------------- 状态 ----------------

        internal const string LiquidPath = "Data/liquids_mbf.json";
        internal const string RulePath = "Data/reactions_mbf.json";
        internal const string FinisherPath = "Data/finisher_mbf.json";
        const int MinProcessPerTick = 4000;      // 单次至少处理 4mL，避免一帧只动一点点

        static readonly List<ReactionRule> _rules = new List<ReactionRule>();
        static readonly List<LiquidDef> _liquidDefs = new List<LiquidDef>();
        static readonly List<FinisherDef> _finishers = new List<FinisherDef>();
        static bool _loaded;
        static int _liquidCount;
        static readonly Dictionary<string, float> _lastLog = new Dictionary<string, float>();

        internal static int RuleCount { get { return _rules.Count; } }

        /// <summary>注册液体 + 读规则表；可以重复调用（幂等）。挂在 OnModAssetsLoaded 上。</summary>
        internal static void EnsureLoaded()
        {
            if (_loaded) return;
            try
            {
                RegisterLiquids();
                LoadRules();
                LoadFinishers();
                _loaded = true;
                ModEntry.Log?.Log($"[MaoBingForge] chem: {_liquidCount} liquid(s), {_rules.Count} reaction rule(s), {_finishers.Count} finisher recipe(s)");
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] chem load failed: " + ex.Message); }
        }

        static string ReadModText(string rel)
        {
            try
            {
                string path = Path.Combine(MbfItems.ModFolder, rel);
                return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : null;
            }
            catch (Exception ex)
            {
                ModEntry.Log?.Warning("[MaoBingForge] read " + rel + " failed: " + ex.Message);
                return null;
            }
        }

        static void RegisterLiquids()
        {
            string text = ReadModText(LiquidPath);
            var file = string.IsNullOrEmpty(text) ? DefaultLiquids() : JsonConvert.DeserializeObject<LiquidFile>(text);
            if (file?.liquids == null) return;

            bool missing = string.IsNullOrEmpty(text);
            _liquidDefs.Clear();
            foreach (var d in file.liquids)
            {
                if (d == null || string.IsNullOrEmpty(d.id)) continue;
                if (!d.id.StartsWith("mbf_", StringComparison.OrdinalIgnoreCase))
                {
                    // 只注册我们自己的液体，别去抢原版 / 别的 mod 的 id
                    ModEntry.Log?.Warning("[MaoBingForge] liquid skipped (needs mbf_ prefix): " + d.id);
                    continue;
                }
                _liquidDefs.Add(d);
                RegisterOne(d);
            }
            if (missing)
            {
                SaveLiquids();
                ModEntry.Log?.Log("[MaoBingForge] liquids_mbf.json created with built-in demo liquids");
            }
        }

        /// <summary>把一条液体定义塞进游戏的两张表（幂等）。</summary>
        static bool RegisterOne(LiquidDef d)
        {
            if (d == null || string.IsNullOrEmpty(d.id)) return false;
            if (Liquid.Liquids.Exists(l => l != null && l.identifier == d.id)) return true;

            var liquid = new Liquid();
            // 英文环境没有 nameEn 就退回 id，别让中文名漏进英文界面
            liquid.displayName = MbfText.L(string.IsNullOrEmpty(d.name) ? d.id : d.name,
                                          string.IsNullOrEmpty(d.nameEn) ? d.id : d.nameEn);
            liquid.identifier = d.id;
            liquid.part = "PART_" + d.id.ToUpperInvariant();
            liquid.currentPart = "CURRENT_PART_" + d.id.ToUpperInvariant();
            liquid.lethality = d.lethality;
            liquid.euphoria = d.euphoria;
            liquid.color = string.IsNullOrEmpty(d.color) ? "cccccc" : d.color;
            liquid.colorMultiplier = 4;
            liquid.particleSize = 6;
            liquid.baseMaxPurityFromMachine = 0;          // 0 = 机器不能自己提纯它
            liquid.basePurifierRemoveAmount = d.purifier;
            liquid.canBeRemovedByPurifier = true;
            liquid.boilingPoint = d.boil;   // SetBoilingPoint 是 private，字段是 public

            Liquid.Liquids.Add(liquid);
            Liquid.LiquidDict[d.id] = liquid;              // 必须同步，否则 GetCurrentPartFromId 查不到
            _liquidCount++;
            ModEntry.Log?.Log($"[MaoBingForge] liquid registered: {d.id}");
            return true;
        }

        /// <summary>当前我们注册的液体定义（表单用）。</summary>
        internal static List<LiquidDef> Liquids
        {
            get { if (!_loaded) EnsureLoaded(); return _liquidDefs; }
        }

        /// <summary>新增一条自定义流体：立刻生效 + 写盘。</summary>
        internal static LiquidDef AddLiquid(string id, string nameZh, string nameEn, string color, float lethality, float euphoria, double boil)
        {
            try
            {
                if (string.IsNullOrEmpty(id) || !id.StartsWith("mbf_", StringComparison.OrdinalIgnoreCase)) return null;
                if (Liquid.LiquidDict.ContainsKey(id)) return null;

                var d = new LiquidDef
                {
                    id = id, name = nameZh, nameEn = nameEn,
                    color = string.IsNullOrEmpty(color) ? "cccccc" : color,
                    lethality = lethality, euphoria = euphoria, boil = boil,
                };
                _liquidDefs.Add(d);
                RegisterOne(d);
                SaveLiquids();
                return d;
            }
            catch (Exception ex)
            {
                ModEntry.Log?.Warning("[MaoBingForge] add liquid failed: " + ex.Message);
                return null;
            }
        }

        /// <summary>
        /// 从配置里删掉一条流体。**运行期不摘 `Liquid.Liquids`**（已有容器还引用着它，硬摘会出孤儿），
        /// 所以本次游戏内它仍然可用，重启后才彻底消失。
        /// </summary>
        internal static bool RemoveLiquid(string id)
        {
            try
            {
                if (string.IsNullOrEmpty(id)) return false;
                int n = _liquidDefs.RemoveAll(x => x != null && string.Equals(x.id, id, StringComparison.OrdinalIgnoreCase));
                if (n <= 0) return false;
                SaveLiquids();
                ModEntry.Log?.Log($"[MaoBingForge] liquid removed from config: {id} (still registered until restart)");
                return true;
            }
            catch (Exception ex)
            {
                ModEntry.Log?.Warning("[MaoBingForge] remove liquid failed: " + ex.Message);
                return false;
            }
        }

        /// <summary>把液体表写回 `Data/liquids_mbf.json`。</summary>
        internal static bool SaveLiquids()        {
            try
            {
                string path = Path.Combine(MbfItems.ModFolder, LiquidPath);
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) System.IO.Directory.CreateDirectory(dir);
                var file = new LiquidFile { liquids = _liquidDefs };
                byte[] bytes = new UTF8Encoding(false).GetBytes(JsonConvert.SerializeObject(file, Formatting.Indented));
                File.WriteAllBytes(path, bytes);
                ModEntry.Log?.Log($"[MaoBingForge] liquids saved: {_liquidDefs.Count} -> {path}");
                return true;
            }
            catch (Exception ex)
            {
                ModEntry.Log?.Warning("[MaoBingForge] liquids save failed: " + ex.Message);
                return false;
            }
        }

        // ---------------- 成型机配方（原版 ChemFinisherRecipe） ----------------

        static void LoadFinishers()
        {
            string text = ReadModText(FinisherPath);
            if (string.IsNullOrEmpty(text)) return;
            var file = JsonConvert.DeserializeObject<FinisherFile>(text);
            if (file?.finishers == null) return;

            _finishers.Clear();
            foreach (var f in file.finishers)
            {
                if (f == null || string.IsNullOrEmpty(f.item) || string.IsNullOrEmpty(f.liquid)) continue;
                _finishers.Add(f);
                RegisterFinisher(f);
            }
        }

        /// <summary>把一条配方塞进原版成型机的配方表（identifier = 产出物品 id）。</summary>
        static void RegisterFinisher(FinisherDef f)
        {
            try
            {
                if (ChemFinisherRecipe.chemFinisherRecipes.Exists(r => r != null && r.identifier == f.item)) return;
                var recipe = new ChemFinisherRecipe
                {
                    identifier = f.item,
                    displayName = ItemNameOf(f.item),
                    requiredVolume = Mathf.Max(1, f.volume),
                    isRequireDry = f.dry,
                    activeIngredientId = f.liquid,
                };
                ChemFinisherRecipe.chemFinisherRecipes.Add(recipe);
                ModEntry.Log?.Log($"[MaoBingForge] finisher recipe: {f.item} <- {f.liquid} x{f.volume}uL dry={f.dry}");
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] finisher register failed: " + ex.Message); }
        }

        static string ItemNameOf(string id)
        {
            try
            {
                var it = MbfItems.All.Find(x => x != null && x.id == id);
                if (it != null && !string.IsNullOrEmpty(it.nameZh)) return it.nameZh;
            }
            catch { }
            return id;
        }

        internal static List<FinisherDef> Finishers
        {
            get { if (!_loaded) EnsureLoaded(); return _finishers; }
        }

        internal static bool AddFinisher(string item, string liquid, int volume, bool dry)
        {
            try
            {
                if (string.IsNullOrEmpty(item) || string.IsNullOrEmpty(liquid)) return false;
                if (_finishers.Exists(f => f != null && f.item == item)) return false;
                var f = new FinisherDef { item = item, liquid = liquid, volume = Mathf.Max(1, volume), dry = dry };
                _finishers.Add(f);
                RegisterFinisher(f);
                SaveFinishers();
                return true;
            }
            catch (Exception ex)
            {
                ModEntry.Log?.Warning("[MaoBingForge] add finisher failed: " + ex.Message);
                return false;
            }
        }

        internal static bool RemoveFinisher(string item)
        {
            try
            {
                int n = _finishers.RemoveAll(f => f != null && f.item == item);
                if (n <= 0) return false;
                SaveFinishers();
                try { ChemFinisherRecipe.chemFinisherRecipes.RemoveAll(r => r != null && r.identifier == item); } catch { }
                ModEntry.Log?.Log($"[MaoBingForge] finisher removed: {item}");
                return true;
            }
            catch (Exception ex)
            {
                ModEntry.Log?.Warning("[MaoBingForge] remove finisher failed: " + ex.Message);
                return false;
            }
        }

        internal static bool SaveFinishers()
        {
            try
            {
                string path = Path.Combine(MbfItems.ModFolder, FinisherPath);
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) System.IO.Directory.CreateDirectory(dir);
                var file = new FinisherFile { finishers = _finishers };
                byte[] bytes = new UTF8Encoding(false).GetBytes(JsonConvert.SerializeObject(file, Formatting.Indented));
                File.WriteAllBytes(path, bytes);
                ModEntry.Log?.Log($"[MaoBingForge] finishers saved: {_finishers.Count}");
                return true;
            }
            catch (Exception ex)
            {
                ModEntry.Log?.Warning("[MaoBingForge] finishers save failed: " + ex.Message);
                return false;
            }
        }

        static void LoadRules()
        {
            string text = ReadModText(RulePath);
            bool missing = string.IsNullOrEmpty(text);
            var file = missing ? DefaultRules() : JsonConvert.DeserializeObject<ReactionFile>(text);
            if (file?.reactions == null) return;

            _rules.Clear();
            foreach (var r in file.reactions)
            {
                if (r == null || string.IsNullOrEmpty(r.id) || r.inputs == null || r.inputs.Count == 0) continue;
                _rules.Add(r);
            }
            if (missing)
            {
                // 第一次运行：把内置示例写出去，之后就是玩家自己的数据（重建 mod 不覆盖）
                SaveRules();
                ModEntry.Log?.Log("[MaoBingForge] reactions_mbf.json created with built-in demo rules");
            }
        }

        /// <summary>没有 liquids_mbf.json 时的内置液体（首次运行 / 被删掉都走这里）。</summary>
        static LiquidFile DefaultLiquids()
        {
            var f = new LiquidFile();
            f.liquids.Add(new LiquidDef { id = "mbf_demo_pulp", name = "演示浆料", nameEn = "Demo pulp", color = "b06ad0", euphoria = 0.15f, boil = 105 });
            f.liquids.Add(new LiquidDef { id = "mbf_demo_extract", name = "演示萃取液", nameEn = "Demo extract", color = "e0c060", euphoria = 0.6f, boil = 120 });
            return f;
        }

        /// <summary>没有 reactions_mbf.json 时的内置示例规则。</summary>
        static ReactionFile DefaultRules()
        {
            var f = new ReactionFile();
            f.reactions.Add(new ReactionRule
            {
                id = "mbf_demo_pulp",
                note = "矿物质 + 酸 60~90 度 -> 演示浆料（产率 0.6）",
                inputs = new List<ReactionInput>
                {
                    new ReactionInput { liquid = "mineral", min = 2000 },
                    new ReactionInput { liquid = "acid", min = 500, ratioOf = "mineral", ratio = 0.2, consume = true },
                },
                tempMin = 60, tempMax = 90,
                outLiquid = "mbf_demo_pulp", outYield = 0.6, waste = "physical_contaminant",
            });
            f.reactions.Add(new ReactionRule
            {
                id = "mbf_demo_extract",
                note = "演示浆料 85~95 度 -> 演示萃取液（产率 0.4）",
                inputs = new List<ReactionInput> { new ReactionInput { liquid = "mbf_demo_pulp", min = 2000 } },
                tempMin = 85, tempMax = 95,
                outLiquid = "mbf_demo_extract", outYield = 0.4, waste = "mineral",
            });
            return f;
        }

        // ---------------- 每条容器的规则执行 ----------------

        internal static void Tick(GameItem container)
        {
            if (container == null) return;
            if (!_loaded) { EnsureLoaded(); if (_rules.Count == 0) return; }

            try
            {
                if (WaterHelper.IsEmpty(container)) return;
                if (!container.IsTag(ChemicalHelper.CONTAINER_TEMP_TAG)) return;

                double temp;
                try { temp = container.GetTagReadonly(ChemicalHelper.CONTAINER_TEMP_TAG).GetDouble(); }
                catch { return; }

                // 稳定剂是「反应刹车」：有它在，我们的规则一律不跑（跟 ChemLab 的设定一致）
                if (HasLiquid(container, "stabilizing_agent")) return;

                foreach (var rule in _rules)
                {
                    if (rule.meltTempMin >= 0 && rule.meltTempMax > rule.meltTempMin)
                    {
                        string meltTag = "MBF_MELT_" + rule.id;
                        if (temp >= rule.meltTempMin && temp <= rule.meltTempMax)
                        {
                            bool canMelt = true;
                            foreach (var inp in rule.inputs)
                            {
                                if (inp == null || string.IsNullOrEmpty(inp.liquid)) continue;
                                if (TryAmount(container, inp.liquid, out int cur) && cur < Math.Max(1, inp.min)) { canMelt = false; break; }
                            }
                            if (canMelt)
                            {
                                container.ModifyTag(meltTag, st => st.Enable().SetInt(1), true);
                                LogThrottled(rule.id + ":melt", $"[MaoBingForge] {rule.id}: melted at {temp:0.#}C");
                            }
                            continue;   // 熔融阶段不产出
                        }

                        bool melted = container.IsTag(meltTag) && container.GetTagReadonly(meltTag).GetInt() > 0;
                        if (!melted) continue;
                        if (temp > rule.tempMax) continue;
                    }

                    if (temp < rule.tempMin || temp > rule.tempMax) continue;
                    TryRun(container, rule);
                }
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] reaction tick failed: " + ex.Message); }
        }

        static void TryRun(GameItem container, ReactionRule rule)
        {
            try
            {
                // ① 主输入
                var main = rule.inputs[0];
                if (main == null || string.IsNullOrEmpty(main.liquid)) return;
                if (!TryAmount(container, main.liquid, out int mainAmount)) return;
                if (mainAmount < Math.Max(main.min, 1)) return;

                // ② 其它输入：限制试剂（不够就少做，不是完全不做）
                var secondary = new List<KeyValuePair<ReactionInput, int>>();
                int limit = mainAmount;
                for (int i = 1; i < rule.inputs.Count; i++)
                {
                    var inp = rule.inputs[i];
                    if (inp == null || string.IsNullOrEmpty(inp.liquid)) continue;
                    if (!TryAmount(container, inp.liquid, out int amt)) return;
                    if (amt < inp.min) return;

                    double ratio = (!string.IsNullOrEmpty(inp.ratioOf) && inp.ratioOf.Equals(main.liquid, StringComparison.OrdinalIgnoreCase))
                        ? Math.Max(0.0001, inp.ratio) : 0;
                    if (ratio > 0 && inp.consume)
                    {
                        int maxByThis = (int)Math.Floor(amt / ratio);
                        if (maxByThis < limit) limit = maxByThis;
                    }
                    secondary.Add(new KeyValuePair<ReactionInput, int>(inp, amt));
                }
                if (limit < Math.Max(main.min, 1)) return;

                // ③ 单次量：25%，且不低于 MinProcessPerTick
                int process = Math.Min(limit, Math.Max(MinProcessPerTick, (int)Math.Round(limit * 0.25)));
                if (process <= 0) return;

                int outAmount = (int)Math.Round(process * rule.outYield);
                int wasteAmount = Math.Max(0, process - outAmount);

                // ④ 扣输入
                AddLiquid(container, main.liquid, -process);
                foreach (var kv in secondary)
                {
                    var inp = kv.Key;
                    if (!inp.consume) continue;
                    int used = (int)Math.Round(process * inp.ratio);
                    if (used <= 0) used = process / 4;
                    if (used > kv.Value) used = kv.Value;
                    AddLiquid(container, inp.liquid, -used);
                }

                // ⑤ 出产物 / 残渣 / 副产物
                if (!string.IsNullOrEmpty(rule.outLiquid)) AddLiquid(container, rule.outLiquid, outAmount);
                if (!string.IsNullOrEmpty(rule.waste) && wasteAmount > 0) AddLiquid(container, rule.waste, wasteAmount);
                if (rule.bonus != null && !string.IsNullOrEmpty(rule.bonus.liquid))
                {
                    int bonusAmount = (int)Math.Round(process * rule.bonus.share);
                    if (bonusAmount > 0) AddLiquid(container, rule.bonus.liquid, bonusAmount);
                }

                // ⑥ 物品产物（可选）：按次数生成，直接进背包
                if (!string.IsNullOrEmpty(rule.outItem)) SpawnProduct(rule.outItem, Math.Max(1, rule.outItemCount));

                LogThrottled(rule.id, $"[MaoBingForge] {rule.id}: {process}uL -> {(string.IsNullOrEmpty(rule.outLiquid) ? "-" : rule.outLiquid)} {outAmount}uL" +
                                        (string.IsNullOrEmpty(rule.outItem) ? "" : $" + item {rule.outItem} x{rule.outItemCount}"));
            }
            catch (Exception ex) { ModEntry.Log?.Warning($"[MaoBingForge] rule {rule.id} failed: {ex.Message}"); }
        }

        // ---------------- 液体读写 ----------------

        static bool TryAmount(GameItem container, string liquidId, out int amount)
        {
            amount = 0;
            if (string.IsNullOrEmpty(liquidId)) return false;
            if (!Liquid.LiquidDict.TryGetValue(liquidId, out var liquid) || liquid == null) return false;
            if (!container.IsTag(liquid.currentPart)) return true;   // 标签还没建 → 量是 0
            amount = container.GetTagReadonly(liquid.currentPart).GetInt();
            return true;
        }

        static bool HasLiquid(GameItem container, string liquidId)
        {
            return TryAmount(container, liquidId, out int amount) && amount > 0;
        }

        static void AddLiquid(GameItem container, string liquidId, int delta)
        {
            if (delta == 0) return;
            if (!Liquid.LiquidDict.TryGetValue(liquidId, out var liquid) || liquid == null) return;

            int current = container.IsTag(liquid.currentPart) ? container.GetTagReadonly(liquid.currentPart).GetInt() : 0;
            int next = Math.Max(0, current + delta);
            container.ModifyTag(liquid.currentPart, s => s.Enable().SetInt(next), true);
        }

        /// <summary>同一条规则 3 秒内只打一行日志，别刷屏。</summary>
        static void LogThrottled(string key, string line)
        {
            try
            {
                float now = Time.realtimeSinceStartup;
                if (_lastLog.TryGetValue(key, out float last) && now - last < 3f) return;
                _lastLog[key] = now;
                ModEntry.Log?.Log(line);
            }
            catch { }
        }

        // ---------------- 物品产物 / 规则读写（给表单用） ----------------

        /// <summary>生成一件物品产物，直接进背包（机器输出格的 API 还没接）。</summary>
        static void SpawnProduct(string id, int count)
        {
            try
            {
                for (int i = 0; i < count; i++)
                {
                    var item = DirectoryMaster.Create<GameItem>(id);
                    if (item == null) { ModEntry.Log?.Warning("[MaoBingForge] product item missing: " + id); return; }
                    ModHelper.MoveItemToInventory(item);
                }
                LogThrottled("item:" + id, $"[MaoBingForge] product item: {id} x{count}");
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] product spawn failed: " + ex.Message); }
        }

        /// <summary>当前规则表（表单直接改这个 List，改完调 SaveRules）。</summary>
        internal static List<ReactionRule> Rules
        {
            get { if (!_loaded) EnsureLoaded(); return _rules; }
        }

        /// <summary>重新读盘（外部改了 json 之后调用）。</summary>
        internal static void Reload()
        {
            try
            {
                _loaded = false;
                _rules.Clear();
                EnsureLoaded();
                ModEntry.Log?.Log($"[MaoBingForge] reactions reloaded: {_rules.Count}");
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] reload failed: " + ex.Message); }
        }

        /// <summary>把当前规则表写回 `Data/reactions_mbf.json`。</summary>
        internal static bool SaveRules()
        {
            try
            {
                string path = Path.Combine(MbfItems.ModFolder, RulePath);
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) System.IO.Directory.CreateDirectory(dir);
                var file = new ReactionFile { reactions = _rules };
                byte[] bytes = new UTF8Encoding(false).GetBytes(JsonConvert.SerializeObject(file, Formatting.Indented));
                File.WriteAllBytes(path, bytes);
                ModEntry.Log?.Log($"[MaoBingForge] reactions saved: {_rules.Count} -> {path}");
                return true;
            }
            catch (Exception ex)
            {
                ModEntry.Log?.Warning("[MaoBingForge] reactions save failed: " + ex.Message);
                return false;
            }
        }
    }

    /// <summary>挂原版温度反应之后：原版跑完它自己的反应，我们再跑我们的规则表（与 ChemLab 同款挂法，互不干扰）。</summary>
    [HarmonyPatch(typeof(ChemicalHelper), nameof(ChemicalHelper.HandleTemperatureReaction))]
    internal static class MbfReactionPatch
    {
        static void Postfix(GameItem container)
        {
            try { MbfChem.Tick(container); } catch { }
        }
    }
}

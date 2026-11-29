using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MaoBingForge
{
    /// <summary>
    /// 植物：把「一对自建物品」注册成原版可种植的植物。
    ///
    /// 一个植物 = 两个自建物品：
    ///   · `kind = "seed"`    种子（带 harvestId / growthProgress / harvestQuantity / returnsSeeds）
    ///   · `kind = "harvest"` 果实（可选 liquid + volumeUL，进搅拌机时自带成分）
    ///
    /// 关键顺序（0.46D）：`PlantDefinition` 的 id 就是**种子物品 id**，
    /// 且 `HydroponicHelper.InitSeedItem(item, seedId)` 会去 `PlantRegistry.Get(seedId)`，
    /// 所以必须**先注册 PlantDefinition，再创建种子物品**。
    ///
    /// 收获必须自己写 `OnHarvest`：走原版 `DefaultHarvest` 只会出作物、永不返种子。
    /// </summary>
    internal static class MbfPlants
    {
        /// <summary>原版可用的固有基因（trait id + 中文显示名）。</summary>
        internal static readonly (string id, string zh, string en)[] VanillaTraits =
        {
            ("potent",        "效力强",   "Potent"),
            ("bountiful",     "高产",     "Bountiful"),
            ("nutritious",    "营养",     "Nutritious"),
            ("hardy",         "耐活",     "Hardy"),
            ("frail",         "脆弱",     "Frail"),
            ("weak",          "虚弱",     "Weak"),
            ("fertile",       "易繁殖",   "Fertile"),
            ("infertile",     "不育",     "Infertile"),
            ("thirsty",       "耗水",     "Thirsty"),
            ("fast_grower",   "快生",     "Fast grower"),
            ("slow_grower",   "慢生",     "Slow grower"),
            ("complex_genome","复杂基因", "Complex genome"),
        };

        /// <summary>把所有 kind=seed 的物品注册进原版 PlantRegistry（幂等）。</summary>
        internal static int RegisterDefinitions()
        {
            int n = 0;
            try
            {
                foreach (var it in MbfItems.All.ToArray())
                {
                    if (it == null || it.kind != "seed") continue;
                    if (string.IsNullOrEmpty(it.harvestId)) continue;
                    // 已注册过也重建一次：(重新)注册才能让「基因 / 返种子」的改动生效
                    if (PlantRegistry.Contains(it.id)) { try { PlantRegistry.Remove(it.id); } catch { } }

                    var def = new PlantDefinition(
                        it.id,                                    // 第一个参数必须是「种子物品 id」
                        string.IsNullOrEmpty(it.nameZh) ? it.id : it.nameZh,
                        it.harvestId,
                        Mathf.Max(1, it.growthProgress),
                        Mathf.Max(1, it.harvestQuantity));

                    if (it.returnsSeeds) def.ReturnsSeeds();

                    // 生长参数：用玩家设的（默认 250/75/30/100/1.0，比原版 50/50/50 宽松）
                    try
                    {
                        def.Nutriment(Mathf.Max(1, it.nutriLevel), Mathf.Max(1, it.nutriRange), Mathf.Max(1, it.mineralUse))
                           .Water(Mathf.Max(1, it.waterUse))
                           .Contaminant(it.contaminant <= 0f ? 1.0 : it.contaminant);
                    }
                    catch { }

                    // 固有基因（玩家在表单里勾选的，格式 "traitId:rank"）
                    if (it.innate != null)
                    {
                        foreach (var raw in it.innate)
                        {
                            if (string.IsNullOrEmpty(raw)) continue;
                            string traitId = raw;
                            int rank = 1;
                            int cut = raw.LastIndexOf(':');
                            if (cut > 0)
                            {
                                traitId = raw.Substring(0, cut);
                                int.TryParse(raw.Substring(cut + 1), out rank);
                                rank = Mathf.Clamp(rank, 1, 3);
                            }
                            try
                            {
                                if (!PlantTraitRegistry.Contains(traitId)) continue;
                                def.Innate(traitId, rank);
                            }
                            catch (Exception ex) { ModEntry.Log?.Warning($"[MaoBingForge] innate {traitId} failed: {ex.Message}"); }
                        }
                    }

                    var seedId = it.id;
                    var harvestId = it.harvestId;
                    var harvestSmall = it.harvestIdSmall;
                    var harvestLarge = it.harvestIdLarge;
                    bool returns = it.returnsSeeds;

                    def.OnHarvest(ctx =>
                    {
                        try
                        {
                            bool split = !string.IsNullOrEmpty(harvestSmall) || !string.IsNullOrEmpty(harvestLarge);
                            if (split)
                            {
                                // 按植株健康度分小/中/大（照原版 PlantList 的写法，allowHuge=false）
                                var sp = PlantHarvest.SplitByHealth(ctx.harvestCount, ctx.health, true, false, 0);
                                Func<GameItem> fSmall = () => Make(harvestSmall, harvestId);
                                Func<GameItem> fNormal = () => Make(harvestId, harvestId);
                                Func<GameItem> fLarge = () => Make(harvestLarge, harvestId);
                                PlantHarvest.OutputSplit(ctx, sp, fSmall, fNormal, fLarge);
                            }
                            else
                            {
                                int count = Mathf.Max(1, ctx.harvestCount);
                                for (int i = 0; i < count; i++) ctx.Output(Make(harvestId, harvestId));
                            }
                            if (returns) ctx.OutputById(seedId, 1);

                            // 收获留证据：哪天「返种子」看着不对，日志里能直接对账
                            // （旧 dll 实测返种子是好的，2026-11-29 玩家 确认）
                            ModEntry.Log?.Log($"[MaoBingForge] harvest: {seedId} count={ctx.harvestCount} health={ctx.health} split={split} returnsSeeds={returns}");
                        }
                        catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] harvest failed: " + ex.Message); }
                    });

                    PlantRegistry.Add(def);
                    n++;
                    ModEntry.Log?.Log($"[MaoBingForge] plant registered: {seedId} -> {harvestId}");
                }
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] plant register failed: " + ex.Message); }
            return n;
        }

        /// <summary>种子物品的额外初始化（在 Build 里调用，此时 PlantDefinition 必须已注册）。</summary>
        internal static void InitSeed(GameItem item, MbfItems.CustomItem def)
        {
            try
            {
                if (item == null || def == null) return;
                if (!PlantRegistry.Contains(def.id))
                {
                    ModEntry.Log?.Warning("[MaoBingForge] seed init skipped (plant not registered): " + def.id);
                    return;
                }
                HydroponicHelper.InitSeedItem(item, def.id);
                try { item.SetGameItemType(TypeHelper.SEED); } catch { }
                // 种子固定占 1 格（原版种子都是 1×1，格数大了水培箱塞不下）
                try { item.SetShape(new GridShapeBuilder(1, 1).SetDataFill(1)); } catch { }
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] seed init failed: " + ex.Message); }
        }

        /// <summary>果实物品的额外初始化（已拥有 + 可搅拌 + 携带液体）。化学那部分统一在 Build 里做。</summary>
        internal static void InitHarvest(GameItem item, MbfItems.CustomItem def)
        {
            try
            {
                if (item == null || def == null) return;
                try { GeneralHelper.SetItemOwned(item, true); } catch { }   // 不设会显示「未拥有」
                try { item.SetGameItemType(TypeHelper.CHEMICAL_SUPPLIES); } catch { }
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] harvest init failed: " + ex.Message); }
        }

        /// <summary>某个物品是不是我们注册的植物种子。</summary>
        internal static bool IsSeed(string id)
        {
            try { return PlantRegistry.Contains(id); } catch { return false; }
        }

        // ---------------- 水培箱里「生长中」的贴图 ----------------

        // 种子 id → 生长图**文件名**（图在 ItemImages 里，不在 Textures/Items，
        // 所以不能用 CustomUIManager.GetModSprite，得自己加载）。
        // 只存文件名，不存 Sprite：尺寸要等显示时按「机器占几格」现场算（见 GrowthSpriteFor）。
        static readonly Dictionary<string, string> _growthFiles =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>注册生长贴图（在物品注册后调用）。图取 growthImage，缺省用果实图。</summary>
        internal static void RegisterGrowthSprites()
        {
            try
            {
                _growthFiles.Clear();
                MbfItems.ClearFittedSprites();   // 图换了就得重新采样
                foreach (var it in MbfItems.All)
                {
                    if (it == null || it.kind != "seed") continue;

                    string img = !string.IsNullOrEmpty(it.growthImage) ? it.growthImage
                               : (FindHarvestImage(it.harvestId) ?? it.image);
                    string file = FileNameOf(img);
                    if (string.IsNullOrEmpty(file)) continue;
                    try { if (!System.IO.File.Exists(System.IO.Path.Combine(MbfItems.ItemsFolder, file))) continue; }
                    catch { continue; }

                    _growthFiles[it.id] = file;
                }
                if (_growthFiles.Count > 0)
                    ModEntry.Log?.Log($"[MaoBingForge] growth sprites: {_growthFiles.Count}");
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] growth sprites failed: " + ex.Message); }
        }

        /// <summary>按 id 造一件果实；`id` 为空时退回 `fallback`。</summary>
        static GameItem Make(string id, string fallback)
        {
            try
            {
                string want = string.IsNullOrEmpty(id) ? fallback : id;
                var item = DirectoryMaster.Create<GameItem>(want);
                if (item != null) return item;
                return DirectoryMaster.Create<GameItem>(fallback);
            }
            catch { return null; }
        }

        static string FindHarvestImage(string harvestId)        {
            try
            {
                foreach (var it in MbfItems.All)
                    if (it != null && it.id == harvestId) return it.image;
            }
            catch { }
            return null;
        }

        /// <summary>`ItemImages/xxx.png` → `xxx.png`（LoadPreview 只认 ItemImages 下的文件名）。</summary>
        static string FileNameOf(string rel)
        {
            try { return System.IO.Path.GetFileName(rel ?? ""); }
            catch { return rel; }
        }

        /// <summary>
        /// 水培箱里「生长中」的图：按**机器占的格子数**重采样后返回。
        ///
        /// 为什么不能直接把原图塞进 ItemSpriteModifier（0.46D 实测语义）：
        /// `GameItemElement.UpdateModSprite` 里是 `image.SetNativeSize()` +
        /// `anchoredPosition = position + 背景位置`，也就是**按 sprite 原始像素尺寸铺开**。
        /// 原版植物图是图集里切好、正好铺满机器的那一张；玩家随手放的图动辄 1000+ 像素，
        /// 直接塞进去会糊满整个屏幕。所以必须先缩到 cellsW×cellsH 格，位置仍旧是 (0,0)
        /// （= 机器形状的左上角，和原版一致）。
        /// </summary>
        internal static Sprite GrowthSpriteFor(string seedId, int cellsW, int cellsH)
        {
            if (string.IsNullOrEmpty(seedId)) return null;
            if (!_growthFiles.TryGetValue(seedId, out var file) || string.IsNullOrEmpty(file)) return null;
            return MbfItems.FitFromFile(file, cellsW, cellsH);
        }

        internal static bool TryGetGrowthSprite(string seedId, out string key)
        {
            key = null;
            if (string.IsNullOrEmpty(seedId)) return false;
            key = seedId;
            return _growthFiles.ContainsKey(seedId);
        }
    }
}

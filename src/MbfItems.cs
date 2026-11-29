using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using UnityEngine;

namespace MaoBingForge
{
    /// <summary>
    /// 自建物品：数据 + 注册到原版物品目录。
    ///
    /// 数据存 `Data/custom_items.json`（用 ModHelper.WriteModDataFileBytes 写，运行期可写）。
    /// 图片放 `Items\<id>.png`，加载后塞进本 mod 的 `LoadedMod.Sprites[id]`，
    /// 再用 `SetSpriteAndShapeFromMod` 一步设图 + 形状。
    /// </summary>
    internal static class MbfItems
    {
        internal class CustomItem
        {
            public string id;
            public string sig;            // 署名（英文小写）
            public string nameZh;
            public string nameEn;
            public string descZh;
            public string descEn;
            public string image;          // 相对 mod 根目录，如 Items/mbf_box.png
            public int gridW = 1;
            public int gridH = 1;
            public string fit = "keep";   // keep / stretch / axis
            public float imgX;            // 图片中心相对格子框的横向偏移（-0.5~0.5）
            public float imgY;            // 纵向偏移
            public float imgScale = 1f;   // 兼容：等比时的宽度占比
            public float imgScaleW = 1f;  // 宽占框宽比例
            public float imgScaleH = 1f;  // 高占框高比例
            public long price = 10;
            public string type = "MATERIAL";  // itemType tag（必须是 TypeHelper 里真实存在的类型）
            public bool sellable = true;
            public bool lootable = false;
            public bool appraisable = false;

            // ── 化学线（0.46D：可搅拌 → 糊 → 加热板控温 → 反应规则）──
            public bool blendable = false;     // 能被原版搅拌机处理（BLENDABLE_TAG）
            public bool soluble = false;       // 能溶进液体里（SOLUBLE_TAG）
            // 污染物：搅拌时带进糊里（量 = 主成分体积 × share），否则「搅」没有代价
            public List<ChemContaminant> contaminants = new List<ChemContaminant>();

            // ── 植物（成对：种子 ←→ 果实）──
            public string kind = "item";       // item / seed / harvest
            public string harvestId;           // kind=seed 时：种出来的果实 id
            public int growthProgress = 12;    // 生长所需进度
            public int harvestQuantity = 3;    // 一次收获件数
            public bool returnsSeeds = true;   // 收获时是否返种子
            public string liquid;              // kind=harvest 时：携带的液体（可空）
            public int volumeUL;               // 携带液体体积（毫升）
            public string track;               // kind=cassette 时：磁带里的曲目 id（CASSETTE_CONTENT）
            public string growthImage;         // kind=seed 时：水培箱里生长中显示的大图（可空 = 用果实图）
            public string harvestImageSmall;   // 果实「小型」图（可空 = 不分档）
            public string harvestImageLarge;   // 果实「大型」图（可空 = 不分档）
            public string harvestIdSmall;      // 自动生成的 <harvestId>_small
            public string harvestIdLarge;      // 自动生成的 <harvestId>_large
            public System.Collections.Generic.List<string> innate = new System.Collections.Generic.List<string>();   // 固有基因（trait id）
            public System.Collections.Generic.List<string> extraTags = new System.Collections.Generic.List<string>();   // 附加标签（可多个）
            // 生长参数（水培箱 tooltip 上那四项）
            public int nutriLevel = 250;      // 最佳养分浓度（×0.01%）
            public int nutriRange = 75;       // 浓度容差
            public int mineralUse = 30;       // 矿物质消耗（×0.001 毫升/阶段）
            public int waterUse = 100;        // 耗水量（毫升/天）
            public float contaminant = 1.0f;  // 污染物敏感度（1.0 = 一般）
        }

        /// <summary>一条污染物：搅拌时按「主成分体积 × share」写进物品的化学成分。</summary>
        internal class ChemContaminant
        {
            public string liquid;
            public float share = 0.1f;
        }

        class FileShape
        {
            public int version = 1;
            public List<CustomItem> items = new List<CustomItem>();
        }

        internal static readonly List<CustomItem> All = new List<CustomItem>();
        static bool _loaded;
        static bool _registered;
        static ItemDirectory _dir;

        /// <summary>没注册成功就一直重试（主菜单阶段没有目录实例，进游戏后才有）。</summary>
        internal static void TryRegisterLazy()
        {
            if (_registered) return;
            Load();
            if (All.Count == 0) return;
            try
            {
                var dir = _dir != null ? _dir : UnityEngine.Object.FindObjectOfType<ModItemDirectory>(true);
                if (dir == null) return;
                _dir = dir;
                RegisterAll(dir);
                if (_registered) MbfRegistry.Refresh();   // 注册成功后立刻重扫，墙里才看得到
            }
            catch { }
        }

        internal static int RegisteredCount { get { return _registered ? All.Count : 0; } }

        /// <summary>删掉一个自建物品（数据 + 从目录移除）。</summary>
        internal static bool Remove(string id)
        {
            try
            {
                var it = All.Find(x => x.id == id);
                if (it == null) return false;
                All.Remove(it);
                Save();
                ClearIconCache();
                try { MbfLoot.Detach(id); } catch { }
                try { _dir?.Remove(id); } catch { }
                try
                {
                    var mod = ModLoader.Mods?.Find(m => m != null && m.Manifest != null && m.Manifest.ID == ModEntry.ModId);
                    mod?.Sprites?.Remove(id);
                    _spriteSig.Remove(id);
                }
                catch { }
                MbfRegistry.Refresh();
                ModEntry.Log?.Log("[MaoBingForge] item removed: " + id);
                return true;
            }
            catch (Exception ex)
            {
                ModEntry.Log?.Warning("[MaoBingForge] remove failed: " + ex.Message);
                return false;
            }
        }

        /// <summary>摆上展示柜（原版的“上架”：客人会来看、会买）。</summary>
        internal static bool ToDisplayCase(string id)
        {
            try
            {
                var item = DirectoryMaster.Create<GameItem>(id);
                if (item == null) return false;
                ModHelper.MoveItemToDisplayCase(item);
                ModEntry.Log?.Log("[MaoBingForge] moved to display case: " + id);
                return true;
            }
            catch (Exception ex)
            {
                ModEntry.Log?.Warning("[MaoBingForge] display case failed: " + ex.Message);
                return false;
            }
        }

        /// <summary>试做一件放进背包（验证注册是否真的生效）。</summary>
        internal static bool SpawnOne(string id)
        {
            try
            {
                var item = DirectoryMaster.Create<GameItem>(id);
                if (item == null) return false;
                ModHelper.MoveItemToInventory(item);
                ModEntry.Log?.Log("[MaoBingForge] spawned one: " + id);
                return true;
            }
            catch (Exception ex)
            {
                ModEntry.Log?.Warning("[MaoBingForge] spawn failed: " + ex.Message);
                return false;
            }
        }

        internal static string ModFolder
        {
            get
            {
                try
                {
                    var mod = ModLoader.Mods?.Find(m => m != null && m.Manifest != null && m.Manifest.ID == ModEntry.ModId);
                    if (mod != null && !string.IsNullOrEmpty(mod.FolderPath)) return mod.FolderPath;
                }
                catch { }
                // 兜底：按 mod 目录约定推导（LoadedMod.FolderPath 拿不到时才走这里）
                return Path.Combine(Application.dataPath, "..", "Mods", "MaoBingForge");
            }
        }

        internal static string ItemsFolder => Path.Combine(ModFolder, "ItemImages");

        internal static string DataFile => Path.Combine(ModFolder, "Data", "custom_items.json");

        internal static void Load(bool force = false)
        {
            if (_loaded && !force) return;
            try
            {
                string path = DataFile;
                string text = File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : null;
                if (string.IsNullOrEmpty(text))
                {
                    // 读不到就**不要**标记已加载，等资源加载完再试（Init/OnEnable 阶段常读不到自己文件夹）
                    ModEntry.Log?.Log("[MaoBingForge] custom_items.json not readable yet");
                    return;
                }
                var f = JsonConvert.DeserializeObject<FileShape>(text);
                if (f?.items == null) { ModEntry.Log?.Warning("[MaoBingForge] custom_items.json has no items[]"); return; }

                All.Clear();
                foreach (var it in f.items) if (it != null && !string.IsNullOrEmpty(it.id)) All.Add(it);
                _loaded = true;
                ModEntry.Log?.Log($"[MaoBingForge] custom items loaded: {All.Count}");
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] custom items load failed: " + ex.Message); }
        }

        /// <summary>资源加载完之后补注册：万一 OnModItemDirectoryInit 已经错过。</summary>
        internal static void RegisterToExisting()
        {
            try
            {
                Load(true);
                if (All.Count == 0) { ModEntry.Log?.Log("[MaoBingForge] nothing to register"); return; }

                var dir = UnityEngine.Object.FindObjectOfType<ModItemDirectory>(true);
                if (dir == null)
                {
                    ModEntry.Log?.Warning("[MaoBingForge] ModItemDirectory not found yet");
                    return;
                }
                RegisterAll(dir);
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] RegisterToExisting failed: " + ex.Message); }
        }

        internal static void Save()
        {
            try
            {
                var f = new FileShape { items = All };
                byte[] bytes = new UTF8Encoding(false).GetBytes(JsonConvert.SerializeObject(f, Formatting.Indented));
                string dir = Path.Combine(ModFolder, "Data");
                System.IO.Directory.CreateDirectory(dir);
                File.WriteAllBytes(DataFile, bytes);
                ModEntry.Log?.Log($"[MaoBingForge] custom items saved: {All.Count} -> {DataFile}");
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] custom items save failed: " + ex.Message); }
        }

        /// <summary>挂在 ModHook.OnModItemDirectoryInit：把自建物品加进目录。</summary>
        internal static void RegisterAll(ItemDirectory dir)
        {
            try
            {
                Load();
                if (All.Count == 0) { ModEntry.Log?.Log("[MaoBingForge] RegisterAll: no custom items"); return; }
                _dir = dir;

                // 植物必须在造种子物品之前注册（InitSeedItem 会去 PlantRegistry 查）
                try { MbfPlants.RegisterDefinitions(); } catch { }

                int ok = 0;
                foreach (var it in All)
                {
                    var copy = it;
                    if (string.IsNullOrEmpty(copy.id)) continue;
                    try { if (dir.Add(copy.id, () => Build(copy, dir))) ok++; }
                    catch (Exception ex) { ModEntry.Log?.Warning($"[MaoBingForge] register {copy.id} failed: {ex.Message}"); }
                }
                _registered = ok > 0;
                ModEntry.Log?.Log($"[MaoBingForge] registered {ok}/{All.Count} custom item(s)");

                // 物品都在了，登记「水培箱里生长中」的贴图映射
                try { MbfPlants.RegisterGrowthSprites(); } catch { }
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] RegisterAll failed: " + ex.Message); }
        }

        static GameItem Build(CustomItem it, ItemDirectory dir)
        {
            GameItem item = null;

            // 特殊形态「录音机」：直接用原版工厂造一台**功能完整**的磁带播放机
            // （自带内容窗、磁带槽、上一首/播放/停止/下一首、音量），再把名字/简介/图换掉。
            if (it.kind == "recorder")
            {
                try { item = MachineCassettePlayer.CassettePlayer(); }
                catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] recorder factory failed: " + ex.Message); }
            }

            if (item == null) { try { item = dir != null ? dir.Empty() : null; } catch { } }
            if (item == null) { try { item = ItemDirectory.CreateEmptyItem(it.id); } catch { } }
            if (item == null) { try { item = ModHelper.SpawnItem("bandage_item"); } catch { } }

            try
            {
                try { item.identifier = it.id; } catch { }
                string name = MbfText.L(it.nameZh, string.IsNullOrEmpty(it.nameEn) ? it.nameZh : it.nameEn);
                if (!string.IsNullOrEmpty(name)) item.name = name;

                string desc = MbfText.L(it.descZh, string.IsNullOrEmpty(it.descEn) ? it.descZh : it.descEn);
                if (!string.IsNullOrEmpty(desc)) item.flavorText = desc;

                item.unitValue = it.price;

                string key = EnsureSprite(it);
                if (!string.IsNullOrEmpty(key))
                {
                    // 只设图，不用 SetSpriteAndShapeFromMod：那个会按 32px 切图算格子，
                    // 一张 1200x750 的图会变成 37x23 格，任何容器都放不下（所有目标都拒收）。
                    item.spriteAtlasPath = ModEntry.ModId;
                    item.spritePath = key;
                    item.useSpriteFromMod = true;
                    try { item.SetSpriteQuick(ModEntry.ModId, key); } catch { }   // spriteChanged 是 protected，用公开方法触发
                }

                // 形状：按玩家填的占格宽高造矩形（1 = 占格）
                // 录音机例外：形状/内容窗是原版工厂配好的，别覆盖
                int gw = Mathf.Clamp(it.gridW, 1, 8);
                int gh = Mathf.Clamp(it.gridH, 1, 8);
                if (it.kind != "recorder")
                {
                    try { item.SetShape(new GridShapeBuilder(gw, gh).SetDataFill(gw, gh, 1)); }
                    catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] shape failed: " + ex.Message); }
                }

                if (!string.IsNullOrEmpty(it.type))
                {
                    // 只设游戏认识的类型：假类型会让物品提示变成
                    // `[Translation Error 'type_xxx' in Mechanic]`（2026-11-29 实测）
                    if (MbfItemTypes.IsRealType(it.type)) { try { item.SetGameItemType(it.type); } catch { } }
                    else ModEntry.Log?.Warning($"[MaoBingForge] unknown type skipped: {it.type} ({it.id})");
                }
                // 附加标签（可多个；SetGameItemType 是追加语义）
                if (it.extraTags != null)
                {
                    foreach (var tag in it.extraTags)
                    {
                        if (string.IsNullOrEmpty(tag) || tag == it.type) continue;
                        if (!MbfItemTypes.IsRealType(tag))
                        {
                            ModEntry.Log?.Warning($"[MaoBingForge] unknown extra tag skipped: {tag} ({it.id})");
                            continue;
                        }
                        try { item.SetGameItemType(tag); } catch { }
                    }
                }

                // 化学线：可搅拌 / 可溶解 / 携带液体（0.46D 的浆料链路入口）
                // 果实默认可搅拌——沿用「植物 → 果实 → 搅拌」的老行为
                try
                {
                    bool blend = it.blendable || it.kind == "harvest";
                    bool hasChem = blend || it.soluble || (!string.IsNullOrEmpty(it.liquid) && it.volumeUL > 0);
                    if (hasChem)
                    {
                        ChemicalHelper.InitChemItem(item, blend, it.soluble);
                        if (!string.IsNullOrEmpty(it.liquid) && it.volumeUL > 0)
                            ChemicalHelper.SetChemContentUL(item, it.liquid, Mathf.Max(1, it.volumeUL));

                        // 污染物：主成分体积 × share，写进同一件物品 → 搅拌出来的糊里就带着
                        if (it.contaminants != null && it.contaminants.Count > 0)
                        {
                            int mainVol = Mathf.Max(1, it.volumeUL);
                            foreach (var c in it.contaminants)
                            {
                                if (c == null || string.IsNullOrEmpty(c.liquid)) continue;
                                int amt = Mathf.RoundToInt(mainVol * Mathf.Clamp(c.share, 0.001f, 10f));
                                if (amt > 0)
                                {
                                    ChemicalHelper.SetChemContentUL(item, c.liquid, amt);
                                    ModEntry.Log?.Log($"[MaoBingForge] contaminant: {it.id} +{amt}uL {c.liquid}");
                                }
                            }
                        }

                        ModEntry.Log?.Log($"[MaoBingForge] chem item: {it.id} blendable={blend} soluble={it.soluble} liquid={it.liquid ?? "-"} {it.volumeUL}mL");
                    }
                }
                catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] chem init failed: " + ex.Message); }

                // 磁带：写 CASSETTE_CONTENT 曲目 id + 磁带音效，类型 ART（跟原版 MusicCassette 一致）
                if (it.kind == "cassette")
                {
                    try
                    {
                        CassetteHelper.InitCassetteItem(item, it.track ?? "");
                        AudioHelper.InitCassette(item);
                        try { item.SetGameItemType("ART"); } catch { }
                        ModEntry.Log?.Log($"[MaoBingForge] cassette: {it.id} track={it.track}");
                    }
                    catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] cassette init failed: " + ex.Message); }
                }

                // ── 三个行为开关（2026-11-29）──
                // ① 不可出售：打 NOT_FOR_RESALE —— `StoreClient.IsClientRefusingItem` 看到它就拒收
                if (!it.sellable)
                {
                    try { item.EnableTag("NOT_FOR_RESALE"); } catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] sellable flag failed: " + ex.Message); }
                }

                // ② 可估价：走官方 AppraisalHelper（开 APPRAISAL_ITEM 标签 + 记默认估价）
                if (it.appraisable)
                {
                    try { AppraisalHelper.InitAppraisalItem(item, (int)Math.Max(1, Math.Min(it.price, 1000000))); }
                    catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] appraisable flag failed: " + ex.Message); }
                }

                // ③ 可掉落：登记进掉宝表并挂到垃圾堆组
                if (it.lootable) MbfLoot.Attach(item.identifier);

                // 植物：种子要接进原版水培系统；果实要标记已拥有 + 可搅拌
                if (it.kind == "seed") MbfPlants.InitSeed(item, it);
                else if (it.kind == "harvest") MbfPlants.InitHarvest(item, it);
            }
            catch (Exception ex) { ModEntry.Log?.Warning($"[MaoBingForge] build {it.id} failed: {ex.Message}"); }
            return item;
        }

        static float? _vanillaPpu;

        /// <summary>
        /// 原版图集 sprite 的 pixelsPerUnit —— 自制图必须跟它对齐。
        ///
        /// 踩点（0.46D 反编译）：`GameItemElement` 显示物品时是
        /// `background.image.sprite = ResolveItemSprite(); background.image.SetNativeSize();`，
        /// 而 `SetNativeSize()` 算的是 `sprite.rect.size / sprite.pixelsPerUnit`（UI 单位）。
        /// 原版格子 = `shape.width * gridSize` 个 UI 单位，字体 16 单位 ≈ 16px，
        /// 也就是说原版图集是**像素 : UI 单位 = 1:1**（ppu≈1）。
        /// 而 `Sprite.Create(..., 100f)` 的图只会显示成 1/100 大小 —— 物品在背包里变成小点。
        /// 所以这里探一次原版 sprite 的 ppu，自制图照着用；探不到就退回 100（老行为）。
        /// </summary>
        internal static float VanillaPpu
        {
            get
            {
                if (_vanillaPpu.HasValue) return _vanillaPpu.Value;
                float ppu = 100f;
                try
                {
                    var s = RenderHandler.LoadFromAtlas("Items/items_hydroponic_plant", "hydroponic");
                    if (s != null && s.pixelsPerUnit > 0f) ppu = s.pixelsPerUnit;
                }
                catch { }
                _vanillaPpu = ppu;
                ModEntry.Log?.Log($"[MaoBingForge] sprite ppu probe: vanilla={ppu:0.###} (自制图按它缩放)");
                return ppu;
            }
        }

        /// <summary>把图注册成 mod sprite，返回 key；图缺失/解码失败返回 null。</summary>
        internal static string EnsureSprite(CustomItem it)
        {
            try
            {
                var mod = ModLoader.Mods?.Find(m => m != null && m.Manifest != null && m.Manifest.ID == ModEntry.ModId);
                if (mod?.Sprites == null) return null;

                string key = it.id;
                // 参数变了就要重算（否则改完占格/位置，游戏里还是旧图）
                string sig = $"{it.gridW}x{it.gridH}|{it.imgX:0.000},{it.imgY:0.000}|{it.imgScaleW:0.000},{it.imgScaleH:0.000}|{it.image}";
                if (mod.Sprites.ContainsKey(key))
                {
                    if (_spriteSig.TryGetValue(key, out var oldSig) && oldSig == sig) return key;
                    try { mod.Sprites.Remove(key); } catch { }
                }

                string rel = string.IsNullOrEmpty(it.image) ? ("ItemImages/" + it.id + ".png") : it.image;
                string path = Path.Combine(ModFolder, rel.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(path)) return null;

                var raw = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!raw.LoadImage(File.ReadAllBytes(path))) return null;

                // 按占格 + 适配方式重采样（决定"显示成什么比例"，与形状无关）
                var tex = FitTexture(raw, it.gridW, it.gridH, it.fit, it.imgX, it.imgY,
                                     it.imgScaleW <= 0f ? 1f : it.imgScaleW,
                                     it.imgScaleH <= 0f ? 1f : it.imgScaleH);
                tex.filterMode = FilterMode.Point;
                var spr = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), VanillaPpu);
                mod.Sprites[key] = spr;
                _spriteSig[key] = sig;
                ModEntry.Log?.Log($"[MaoBingForge] sprite registered {key} ({tex.width}x{tex.height}) sig={sig}");
                return key;
            }
            catch (Exception ex)
            {
                ModEntry.Log?.Warning("[MaoBingForge] sprite load failed: " + ex.Message);
                return null;
            }
        }

        /// <summary>
        /// 把图适配到「占格 x 格子像素」的大小：
        ///   keep    —— 等比缩到框内、四周透明留白
        ///   stretch —— 直接拉伸填满（可能变形）
        ///   axis    —— 横向/纵向各自拉伸（等价 stretch，但语义清楚）
        /// </summary>
        static Texture2D FitTexture(Texture2D src, int gridW, int gridH, string fit,
                                    float nx0, float ny0, float sw0, float sh0)
        {
            try
            {
                int gridSize = 32;
                try { gridSize = Mathf.Max(8, UISettings.current.gridSize); } catch { }
                // 注意：游戏用 sprite 的像素尺寸 / gridSize 决定显示占几格，
                // 所以贴图尺寸必须严格等于「占格 × gridSize」，放大就会被当成更大的物品。
                const int Super = 1;
                int tw = Mathf.Clamp(gridW, 1, 8) * gridSize * Super;
                int th = Mathf.Clamp(gridH, 1, 8) * gridSize * Super;

                // 永远按玩家在预览里的摆放（位置 + 宽高占比）合成。
                // 之前这里还有 keep/stretch 分支，只要玩家没动过缩放（nx=ny=0, sw=sh=1），
                // 就会走 keep 把横图等比缩进框里 → 成品只剩中间一小块。
                return Compose(src, tw, th, nx0, ny0, sw0, sh0);
            }
            catch (Exception ex)
            {
                ModEntry.Log?.Warning("[MaoBingForge] fit failed: " + ex.Message);
                return src;
            }
        }

        /// <summary>把图按「中心偏移 + 宽度占比」贴到透明底上，超出部分裁掉。</summary>
        static Texture2D Compose(Texture2D src, int tw, int th, float nx, float ny, float sw, float sh)
        {
            var dst = new Texture2D(tw, th, TextureFormat.RGBA32, false);
            dst.SetPixels32(new Color32[tw * th]);

            int dw = Mathf.Max(1, Mathf.RoundToInt(Mathf.Clamp(sw, 0.05f, 4f) * tw));
            int dh = Mathf.Max(1, Mathf.RoundToInt(Mathf.Clamp(sh, 0.05f, 4f) * th));
            var scaled = Scale(src, dw, dh);
            var sp = scaled.GetPixels32();

            int ox = Mathf.RoundToInt(tw * 0.5f + nx * tw - dw * 0.5f);
            int oy = Mathf.RoundToInt(th * 0.5f + ny * th - dh * 0.5f);
            var dp = dst.GetPixels32();
            for (int y = 0; y < dh; y++)
            {
                int ty = oy + y;
                if (ty < 0 || ty >= th) continue;
                for (int x = 0; x < dw; x++)
                {
                    int tx = ox + x;
                    if (tx < 0 || tx >= tw) continue;
                    var c = sp[y * dw + x];
                    if (c.a == 0) continue;
                    dp[ty * tw + tx] = c;
                }
            }
            dst.SetPixels32(dp);
            dst.Apply();
            return dst;
        }

        // 图标缓存：key = id + 摆放签名（参数变了才重算）
        static readonly System.Collections.Generic.Dictionary<string, Sprite> _iconCache =
            new System.Collections.Generic.Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);

        /// <summary>自建物品的图标：优先取已注册到 mod 的 sprite，其次按物品数据现场合成一张（带缓存）。</summary>
        internal static Sprite IconFor(string id)
        {
            try
            {
                var it = All.Find(x => x.id == id);
                if (it == null) return null;

                // ① 已注册进 LoadedMod.Sprites
                try
                {
                    var mod = ModLoader.Mods?.Find(m => m != null && m.Manifest != null && m.Manifest.ID == ModEntry.ModId);
                    if (mod?.Sprites != null && mod.Sprites.TryGetValue(id, out var spr) && spr != null) return spr;
                }
                catch { }

                // ② 缓存：摆放参数没变就直接复用，避免每次开窗都重新合成
                string sig = $"{it.gridW}x{it.gridH}|{it.imgX:0.000},{it.imgY:0.000}|{it.imgScaleW:0.000},{it.imgScaleH:0.000}|{it.image}";
                if (_iconCache.TryGetValue(id, out var cached) && cached != null && _iconSig.TryGetValue(id, out var oldSig) && oldSig == sig)
                    return cached;

                var made = BuildPreview(it.image, it.gridW, it.gridH, it.imgX, it.imgY,
                                        it.imgScaleW <= 0f ? 1f : it.imgScaleW,
                                        it.imgScaleH <= 0f ? 1f : it.imgScaleH);
                if (made != null) { _iconCache[id] = made; _iconSig[id] = sig; }
                return made;
            }
            catch (Exception ex)
            {
                ModEntry.Log?.Warning("[MaoBingForge] icon failed for " + id + ": " + ex.Message);
                return null;
            }
        }

        static readonly System.Collections.Generic.Dictionary<string, string> _iconSig =
            new System.Collections.Generic.Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>物品改动后清掉图标缓存（保存/删除时调）。</summary>
        internal static void ClearIconCache()
        {
            try { _iconCache.Clear(); _iconSig.Clear(); } catch { }
        }

        /// <summary>表单预览：按摆放参数合成后的实际贴图（所见即所得）。</summary>
        internal static Sprite BuildPreview(string fileName, int gridW, int gridH, float nx, float ny, float sw, float sh)
        {
            try
            {
                string path = Path.Combine(ItemsFolder, fileName);
                if (!File.Exists(path)) return null;
                var raw = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!raw.LoadImage(File.ReadAllBytes(path))) return null;

                int gridSize = 32;
                try { gridSize = Mathf.Max(8, UISettings.current.gridSize); } catch { }
                int tw = Mathf.Clamp(gridW, 1, 8) * gridSize;
                int th = Mathf.Clamp(gridH, 1, 8) * gridSize;

                var tex = Compose(raw, tw, th, nx, ny, sw, sh);
                OverlayGrid(tex, gridSize);
                tex.filterMode = FilterMode.Point;
                return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
            }
            catch (Exception ex)
            {
                ModEntry.Log?.Warning("[MaoBingForge] preview compose failed: " + ex.Message);
                return null;
            }
        }

        /// <summary>在预览贴图上画格子线（只用于预览，不影响真正生成的图）。</summary>
        static void OverlayGrid(Texture2D tex, int gridSize)
        {
            try
            {
                int w = tex.width, h = tex.height;
                var px = tex.GetPixels32();
                var line = new Color32(255, 255, 255, 110);
                for (int y = 0; y < h; y++)
                {
                    bool hy = (y % gridSize == 0) || y == h - 1;
                    for (int x = 0; x < w; x++)
                    {
                        bool hx = (x % gridSize == 0) || x == w - 1;
                        if (!hx && !hy) continue;
                        int i = y * w + x;
                        var c = px[i];
                        // 半透明混合，保留底下图的颜色
                        px[i] = new Color32(
                            (byte)((c.r + line.r) / 2),
                            (byte)((c.g + line.g) / 2),
                            (byte)((c.b + line.b) / 2),
                            (byte)Mathf.Max(c.a, (byte)90));
                    }
                }
                tex.SetPixels32(px);
                tex.Apply();
            }
            catch { }
        }

        /// <summary>原版格子底纹（gridW × gridH 格，每格 32px，1px 白色网格线）。</summary>
        internal static Sprite MakeGridSprite(int gridW, int gridH)
        {
            try
            {
                int g = 32;
                try { g = Mathf.Max(8, UISettings.current.gridSize); } catch { }
                int w = Mathf.Clamp(gridW, 1, 8) * g;
                int h = Mathf.Clamp(gridH, 1, 8) * g;

                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                var px = new Color32[w * h];
                var bg = new Color32(255, 255, 255, 10);
                var line = new Color32(255, 255, 255, 60);
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        bool isLine = (x % g == 0) || (y % g == 0) || x == w - 1 || y == h - 1;
                        px[y * w + x] = isLine ? line : bg;
                    }
                tex.SetPixels32(px);
                tex.Apply();
                tex.filterMode = FilterMode.Point;
                return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
            }
            catch { return null; }
        }

        static Texture2D Scale(Texture2D src, int w, int h)
        {
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
            var prev = RenderTexture.active;
            try
            {
                Graphics.Blit(src, rt);
                RenderTexture.active = rt;
                var dst = new Texture2D(w, h, TextureFormat.RGBA32, false);
                dst.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                dst.Apply();
                return dst;
            }
            finally
            {
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        static readonly System.Collections.Generic.Dictionary<string, string> _spriteSig =
            new System.Collections.Generic.Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        static readonly System.Collections.Generic.Dictionary<string, Sprite> _previews =
            new System.Collections.Generic.Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);

        /// <summary>表单里用的缩略图（按文件名缓存）。</summary>
        internal static Sprite LoadPreview(string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return null;
            if (_previews.TryGetValue(fileName, out var cached)) return cached;

            Sprite spr = null;
            try
            {
                string path = Path.Combine(ItemsFolder, fileName);
                if (File.Exists(path))
                {
                    var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    if (tex.LoadImage(File.ReadAllBytes(path)))
                    {
                        tex.filterMode = FilterMode.Point;
                        spr = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                    }
                }
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] preview failed: " + ex.Message); }
            _previews[fileName] = spr;
            return spr;
        }

        // 「按格子数重采样的图」缓存：key = 文件名|格宽x格高|gridSize（水培生长图用）
        static readonly System.Collections.Generic.Dictionary<string, Sprite> _fitted =
            new System.Collections.Generic.Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);

        internal static void ClearFittedSprites() { try { _fitted.Clear(); } catch { } }

        /// <summary>清掉「原始文件预览」缓存（这些贴图是我们自己造的，要连纹理一起销毁）。</summary>
        internal static void ClearPreviewSprites()
        {
            try
            {
                foreach (var kv in _previews)
                {
                    var spr = kv.Value;
                    if (spr == null) continue;
                    try { if (spr.texture != null) UnityEngine.Object.Destroy(spr.texture); } catch { }
                    try { UnityEngine.Object.Destroy(spr); } catch { }
                }
                _previews.Clear();
            }
            catch { }
        }

        /// <summary>图标缓存只保留最近使用的 keep 条（超出部分连纹理销毁），避免开关窗口越攒越多。</summary>
        internal static void TrimIconCache(int keep)
        {
            try
            {
                if (_iconCache.Count <= keep) return;
                int drop = _iconCache.Count - keep;
                var keys = new List<string>(_iconCache.Keys);
                for (int i = 0; i < drop && i < keys.Count; i++)
                {
                    var spr = _iconCache[keys[i]];
                    if (spr != null)
                    {
                        try { if (spr.texture != null) UnityEngine.Object.Destroy(spr.texture); } catch { }
                        try { UnityEngine.Object.Destroy(spr); } catch { }
                    }
                    _iconCache.Remove(keys[i]);
                    _iconSig.Remove(keys[i]);
                }
            }
            catch { }
        }

        /// <summary>
        /// 把 `ItemImages/文件名` 的原图铺满 cellsW×cellsH 格（每格 gridSize 像素）并做成 Sprite。
        /// 用途：水培箱里「生长中」的图——游戏的 ItemSpriteModifier 按原始像素尺寸绘制，
        /// 原图必须自己缩到目标格数，否则一张 1200px 的图会铺满整个屏幕。
        /// </summary>
        internal static Sprite FitFromFile(string fileName, int cellsW, int cellsH)
        {
            if (string.IsNullOrEmpty(fileName)) return null;
            int g = 32;
            try { g = Mathf.Max(8, UISettings.current.gridSize); } catch { }
            int cw = Mathf.Clamp(cellsW, 1, 8);
            int ch = Mathf.Clamp(cellsH, 1, 8);
            string key = $"{fileName}|{cw}x{ch}|{g}";
            if (_fitted.TryGetValue(key, out var hit) && hit != null) return hit;

            try
            {
                string path = Path.Combine(ItemsFolder, fileName);
                if (!File.Exists(path)) return null;
                var raw = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!raw.LoadImage(File.ReadAllBytes(path))) return null;

                var tex = Compose(raw, cw * g, ch * g, 0f, 0f, 1f, 1f);
                tex.filterMode = FilterMode.Point;
                var spr = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), VanillaPpu);
                _fitted[key] = spr;
                ModEntry.Log?.Log($"[MaoBingForge] growth sprite fitted {fileName} -> {cw}x{ch} cell(s) = {tex.width}x{tex.height}px");
                return spr;
            }
            catch (Exception ex)
            {
                ModEntry.Log?.Warning("[MaoBingForge] growth sprite fit failed: " + ex.Message);
                return null;
            }
        }

        /// <summary>Items 目录里的可选图片（文件名，不含路径）。</summary>
        internal static List<string> AvailableImages()
        {
            var list = new List<string>();
            try
            {
                if (!System.IO.Directory.Exists(ItemsFolder)) System.IO.Directory.CreateDirectory(ItemsFolder);
                foreach (var f in System.IO.Directory.GetFiles(ItemsFolder))
                {
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if (ext == ".png" || ext == ".jpg" || ext == ".jpeg") list.Add(Path.GetFileName(f));
                }
                list.Sort(StringComparer.OrdinalIgnoreCase);
            }
            catch { }
            return list;
        }

        internal static bool Exists(string id)
        {
            foreach (var it in All) if (it.id == id) return true;
            return false;
        }
    }
}

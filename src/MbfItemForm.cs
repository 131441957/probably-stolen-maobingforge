using System;
using System.Collections.Generic;
using UnityEngine;

namespace MaoBingForge
{
    /// <summary>M3：新建物品表单（名称 / 署名 / 价格 / 类型 / 占格 / 图片）。</summary>
    internal static class MbfItemForm
    {
        internal const string WindowId = "maobingforge_newitem";

        static string _nameZh = "";
        static string _nameEn = "";
        static string _descZh = "";
        static string _descEn = "";
        static string _sig = "";
        static string _price = "50";
        static bool _sellable = true;     // 可出售（关掉 = NOT_FOR_RESALE）
        static bool _lootable;            // 可掉落（进垃圾堆组）
        static bool _appraisable;         // 可估价（APPRAISAL_ITEM）

        // 植物（成对：种子 ←→ 果实）
        static string _kind = "item";
        static string _harvestNameEn = "";
        static string _harvestNameZh = "";
        static string _harvestImage = "";
        static string _growthImage = "";
        static int _liquidIndex = -1;
        static List<string> _liquidIds = new List<string>();
        static List<string> _liquidLabels = new List<string>();
        static bool _blendable;
        static bool _soluble;
        static bool _returnsSeeds = true;
        static int _picTarget;   // 0=主图(种子/普通) 1=果实图 2=生长图 3=果实小图 4=果实大图
        static readonly System.Collections.Generic.List<string> _extraTags = new System.Collections.Generic.List<string>();

        // 果实的标签单独存（种子里自动建的那件果实以前写死 CHEMICAL_SUPPLIES、也不许加附加标签）
        static readonly System.Collections.Generic.List<string> _harvestExtraTags = new System.Collections.Generic.List<string>();
        static int _harvestTypeIndex = -1;

        // 重建时保住滚动位置：点一下固有基因就跳回顶部，就是重建把 scroll 归零了
        static float _scrollV = -1f;      // 现在是「像素」：内容 content.anchoredPosition.y
        static int _scrollRestoreFrames;
        static bool _scrollLogged;

        /// <summary>按形态自动选一个默认标签（种子→SEED，果实→CHEMICAL_SUPPLIES）。</summary>
        static void AutoPickTag()
        {
            try
            {
                string want = _kind == "seed" ? "SEED"
                            : _kind == "harvest" ? "CHEMICAL_SUPPLIES"
                            : _kind == "cassette" ? "ART"
                            : null;
                if (string.IsNullOrEmpty(want)) return;
                int idx = _typeTags.IndexOf(want);
                if (idx >= 0) _typeIndex = idx;
            }
            catch { }
        }
        static readonly System.Collections.Generic.Dictionary<string, int> _innateRank = new System.Collections.Generic.Dictionary<string, int>();
        static string _harvestImageSmall = "";
        static string _harvestImageLarge = "";
        static string _nutri = "250";
        static string _nutriRange = "75";
        static string _mineral = "30";
        static string _water = "100";
        static string _contam = "1.0";
        static string _hGridW = "1";
        static string _hGridH = "2";
        static string _progress = "12";
        static string _quantity = "3";
        static string _liquid = "";
        static string _volume = "4000";
        static string _gridW = "2";
        static string _gridH = "2";
        static int _typeIndex = -1;   // -1 = 还没选过，BuildTypeOptions 会给个默认值
        static int _fitIndex;   // 0 keep / 1 stretch / 2 axis
        static float _imgX, _imgY, _imgScale = 1f;
        static float _imgScaleW, _imgScaleH;   // 0 = 还没设置过 → 首次进入按「铺满」初始化
        static readonly List<string> _pickedNpcs = new List<string>();   // 让这些 NPC 来卖
        static MbfImageEditor _editor;
        static string _image = "";
        static string _msg = "";

        static List<string> _typeTags = new List<string>();
        static List<string> _typeLabels = new List<string>();
        static List<string> _images = new List<string>();

        /// <summary>表单内部的重建（下拉框/按钮之后重画）：保住滚动位置。</summary>
        internal static void Open() { Build(true); }

        /// <summary>从物品墙打开：从顶部开始，别继承上次的位置。</summary>
        internal static void OpenFresh() { Build(false); }

        static void Build(bool keepScroll)
        {
            try
            {
                var ui = CustomUIManager.Instance;
                if (ui == null) return;
                if (keepScroll) CaptureScroll();
                else { _tabKey = "basic"; _scrollV = -1f; }   // 从物品墙新开：回第一页、从顶部开始
                ui.CloseWindow(WindowId);

                if (_typeTags.Count == 0) BuildTypeOptions();
                _images = MbfItems.AvailableImages();
                if (string.IsNullOrEmpty(_sig)) _sig = DefaultSignature();

                var b = CustomUIManager.Window(WindowId, MbfText.L("新建物品", "New item"), "overlay")
                    .SetSize(940f, 700f)
                    .Center()
                    .SetDraggable(true)
                    .SetCloseOnEscape(true);

                b.AddHeader(MbfText.L("新建物品 · 小毛病工坊", "New item - MaoBingForge"));

                // ── 顶部工具条：左边实时 ID，右边保存/取消（不用滚到底才找得到）
                b.BeginRow(10f);
                b.AddLabel(MbfText.L("ID：", "ID: ") + FinalId(), "f_idpreview");
                b.Last?.SetFlexible(1f, 0f);
                b.AddButton(MbfText.L("保存", "Save"), () => Save(), "f_save");
                b.Last?.SetFixedWidth(96f);
                b.AddButton(MbfText.L("取消", "Cancel"), () => CustomUIManager.Instance?.CloseWindow(WindowId), "f_cancel");
                b.Last?.SetFixedWidth(96f);
                b.End();
                if (!string.IsNullOrEmpty(_msg)) b.AddWarning(_msg);

                // 一行摘要：形态 · 占格 · 价格 · 当前图（像 web 表单的面包屑）
                b.BeginRow(8f);
                b.AddLabel(KindSummary(), "f_summary");
                b.Last?.SetFlexible(1f, 0f);
                b.Last?.SetTextColor(new Color(0.78f, 0.80f, 0.88f, 1f));
                b.End();

                // ── 三个页签：基本 / 植物 / 外观（像 web 表单那样分页，不再一条长列表）
                b.BeginTabs(6f);
                b.BeginTab(TabTitle("basic"));
                b.BeginScroll(460f);
                b.AddHeader(MbfText.L("① 名称与身份", "① Name & identity"));
                b.AddWarning(MbfText.L("务必去「外观」页选一张图——没选图保存会被拦下（否则造出来的东西没有贴图）。",
                                       "Pick an image on the Art tab - saving is blocked without one (the item would have no sprite)."));
                b.BeginRow(8f);
                b.AddButton(MbfText.L("去选图 →", "Pick image ->"), () => { _picTarget = 0; _tabKey = "look"; Open(); }, "f_golook");
                b.End();

                b.BeginRow(8f);
                b.AddLabel(MbfText.L("中文名", "Name (zh)"));
                b.AddInput(MbfText.L("例：我的药盒", "e.g. My pillbox"), _nameZh, v => _nameZh = v ?? "", "f_namezh");
                b.End();

                b.BeginRow(8f);
                b.AddLabel(MbfText.L("简介（中文）", "Desc (zh)"));
                b.AddInput(MbfText.L("物品提示里显示的一行字", "one line in the tooltip"), _descZh, v => _descZh = v ?? "", "f_desczh");
                b.End();

                b.BeginRow(8f);
                b.AddLabel(MbfText.L("简介（英文）", "Desc (en)"));
                b.AddInput(MbfText.L("留空 = 用中文简介", "empty = use the zh one"), _descEn, v => _descEn = v ?? "", "f_descen");
                b.End();

                b.BeginRow(8f);
                b.AddLabel(MbfText.L("英文名（必填）", "Name (en, required)"));
                b.AddInput(MbfText.L("必填，用于生成 ID（如 berry）", "required - used for the id"), _nameEn, v => _nameEn = v ?? "", "f_nameen");
                b.End();

                b.BeginRow(8f);
                b.AddLabel(MbfText.L("署名（英文）", "Author (ascii)"));
                b.AddInput("mbf", _sig, v => _sig = Sanitize(v), "f_sig");
                b.AddLabel(MbfText.L("价格", "Price"));
                b.AddInput("50", _price, v => _price = v ?? "", "f_price");
                b.End();

                // 三个行为开关：可出售 / 可掉落 / 可估价
                b.BeginRow(8f);
                b.AddToggle(MbfText.L("可出售", "Sellable"), _sellable, v => _sellable = v, "f_sellable")
                    .WithTooltip(MbfText.L("关掉 = 打上「不可转售」，客人不会买它", "Off = tagged NOT_FOR_RESALE, clients refuse to buy it"));
                b.AddToggle(MbfText.L("可掉落", "Lootable"), _lootable, v => _lootable = v, "f_lootable")
                    .WithTooltip(MbfText.L("挂进原版掉宝（垃圾堆组 dumpingGroundTG），可能在垃圾堆里捡到",
                                           "Registers into the vanilla loot group dumpingGroundTG, so it can show up in trash piles"));
                b.AddToggle(MbfText.L("可估价", "Appraisable"), _appraisable, v => _appraisable = v, "f_appraisable")
                    .WithTooltip(MbfText.L("挂上原版估价标签（默认估价 = 价格）", "Adds the vanilla appraisal tag (default value = price)"));
                b.End();

                if (_kind == "seed")
                {
                    b.BeginRow(8f);
                    b.AddLabel(MbfText.L("占格  1 × 1（种子固定）", "Grid 1 x 1 (seeds are always 1 cell)"));
                    b.End();
                }
                else
                {
                    b.BeginRow(8f);
                    b.AddLabel(MbfText.L("占格 宽", "Grid W"));
                    b.AddInput("2", _gridW, v => _gridW = v ?? "", "f_gw");
                    b.AddLabel(MbfText.L("占格 高", "Grid H"));
                    b.AddInput("2", _gridH, v => _gridH = v ?? "", "f_gh");
                    b.End();
                }

                b.AddHeader(MbfText.L("② 分类与标签", "② Category & tags"));
                b.BeginRow(8f);
                b.AddLabel(MbfText.L("物品标签", "Tag"));
                int ti = Mathf.Clamp(_typeIndex, 0, Mathf.Max(0, _typeLabels.Count - 1));
                b.AddDropdown(_typeLabels, ti, idx => { _typeIndex = idx; }, "f_type");
                b.End();

                // ── 形态：普通 / 种子 / 果实（植物成对）──
                b.BeginRow(8f);
                b.AddLabel(MbfText.L("形态", "Shape kind"));
                var kindLabels = new System.Collections.Generic.List<string>
                {
                    MbfText.L("普通物品", "Plain item"),
                    MbfText.L("种子（可种植）", "Seed (plantable)"),
                    MbfText.L("果实（可收获）", "Harvest (crop)"),
                    MbfText.L("磁带（可播放音乐）", "Cassette (playable)"),
                };
                int ki = _kind == "seed" ? 1 : (_kind == "harvest" ? 2 : (_kind == "cassette" ? 3 : 0));
                b.AddDropdown(kindLabels, ki, idx =>
                {
                    _kind = idx == 1 ? "seed" : (idx == 2 ? "harvest" : (idx == 3 ? "cassette" : "item"));
                    AutoPickTag();        // 形态变了，标签自动跟着走
                    _tabKey = (_kind == "seed" || _kind == "harvest") ? "plant" : "basic";
                    Open();
                }, "f_kind");
                b.End();

                // 磁带：选曲目（原版曲目 + Music 目录里的自定义音乐）
                if (_kind == "cassette")
                {
                    if (_trackIds.Count == 0) BuildTrackOptions();
                    b.AddHeader(MbfText.L("磁带曲目", "Cassette track"));
                    b.BeginRow(8f);
                    b.AddLabel(MbfText.L("曲目", "Track"));
                    b.AddDropdown(_trackLabels, IdxOf(_trackIds, _track), idx => { _track = _trackIds[idx]; }, "f_track");
                    b.Last?.SetFixedWidth(300f);
                    b.AddButton(MbfText.L("刷新曲目", "Refresh"), () => { MbfMusic.EnsureLoaded(); _trackIds.Clear(); _trackLabels.Clear(); BuildTrackOptions(); Open(); }, "f_trackrefresh");
                    b.End();
                    b.AddLabel(MbfText.L("自定义音乐：把 .ogg / .wav 放进 Mods\\MaoBingForge\\Music，再点「刷新曲目」。",
                                         "Custom music: drop .ogg/.wav into Mods\\MaoBingForge\\Music, then Refresh (restart for files added while running)."));
                }

                // 附加标签：勾选框（以前是一排按钮，看着像控制面板；勾选也不重建窗口，滚动条不动）
                b.BeginRow(8f);
                b.AddLabel(MbfText.L("附加标签（勾选）", "Extra tags (check)"));
                b.End();
                b.BeginGrid(3, 230f, 30f, 6f);
                foreach (var tg in MbfItemTypes.ExtraTags())
                {
                    string tid = tg;
                    b.AddToggle(MbfItemTypes.TagLabel(tid), _extraTags.Contains(tid), v =>
                    {
                        if (v) { if (!_extraTags.Contains(tid)) _extraTags.Add(tid); }
                        else _extraTags.Remove(tid);
                    }, "tg_" + tid);
                }
                b.End();

                // 售卖 NPC：从原来最底下挪上来，跟分类放一起
                b.AddHeader(MbfText.L("③ 售卖", "③ Selling"));
                b.BeginRow(8f);
                b.AddLabel(MbfText.L("售卖 NPC：", "Sold by: ") + (_pickedNpcs.Count == 0 ? MbfText.L("（未指定）", "(none)") : string.Join(", ", _pickedNpcs)));
                b.Last?.SetFlexible(1f, 0f);
                b.AddButton(MbfText.L("+ 选 NPC", "+ Pick NPC"), () =>
                {
                    MbfNpcPicker.OnPicked = npcId => { if (!_pickedNpcs.Contains(npcId)) _pickedNpcs.Add(npcId); Open(); };
                    MbfNpcPicker.Open("(new item)");
                }, "pick_npc");
                b.End();

                b.End();   // scroll（基本页）
                b.End();   // page（基本）

                // ── 植物页
                b.BeginTab(TabTitle("plant"));
                b.BeginScroll(460f);
                if (_kind == "item" || _kind == "recorder")
                {
                    b.AddHeader(MbfText.L("植物", "Plant"));
                    b.AddLabel(MbfText.L("当前形态不是种子/果实，这一页用不上——把「形态」切成种子或果实再回来。",
                                         "This kind is not a seed/harvest - switch Shape kind to Seed or Harvest first."));
                }
                else if (_kind == "seed")
                {
                    // ① 种子
                    b.AddHeader(MbfText.L("① 种子（名字用上面填的，图在下面选）", "① Seed (name above, pick its image below)"));
                    b.BeginRow(8f);
                    ShowThumb(b, _image);
                    b.AddButton(MbfText.L("选种子图", "Pick seed image"), () => PickImage(0), "pick_seed");
                    b.AddLabel(string.IsNullOrEmpty(_image) ? MbfText.L("未选", "none") : _image);
                    b.End();
                    b.AddSeparator();

                    // ② 果实
                    b.AddHeader(MbfText.L("② 果实（种出来收的东西）", "② Harvest (what you reap)"));
                    b.BeginRow(8f);
                    b.AddLabel(MbfText.L("果实英文名", "Harvest en"));
                    b.AddInput(MbfText.L("留空 = 种子名 + _harvest", "empty = seed + _harvest"),
                                _harvestNameEn, v => _harvestNameEn = v ?? "", "f_h_en");
                    b.AddLabel(MbfText.L("果实中文名", "Harvest zh"));
                    b.AddInput(MbfText.L("留空 = 中文名 + 果实", "empty = zh + crop"),
                                _harvestNameZh, v => _harvestNameZh = v ?? "", "f_h_zh");
                    b.End();
                    b.BeginRow(8f);
                    ShowThumb(b, string.IsNullOrEmpty(_harvestImage) ? _image : _harvestImage);
                    b.AddButton(MbfText.L("选果实图", "Pick harvest image"), () => PickImage(1), "pick_h");
                    b.AddLabel(string.IsNullOrEmpty(_harvestImage) ? MbfText.L("（同种子图）", "(same as seed)") : _harvestImage);
                    b.End();
                    b.BeginRow(8f);
                    ShowThumb(b, _harvestImageSmall);
                    b.AddButton(MbfText.L("选小图", "Pick small"), () => PickImage(3), "pick_hs");
                    b.AddLabel(string.IsNullOrEmpty(_harvestImageSmall) ? MbfText.L("（不分档）", "(no split)") : _harvestImageSmall);
                    ShowThumb(b, _harvestImageLarge);
                    b.AddButton(MbfText.L("选大图", "Pick large"), () => PickImage(4), "pick_hl");
                    b.AddLabel(string.IsNullOrEmpty(_harvestImageLarge) ? MbfText.L("（不分档）", "(no split)") : _harvestImageLarge);
                    b.End();
                    b.BeginRow(8f);
                    b.AddLabel(MbfText.L("果实占格 宽", "Harvest W"));
                    b.AddInput("1", _hGridW, v => _hGridW = v ?? "", "f_hgw");
                    b.Last?.SetFixedWidth(70f);
                    b.AddLabel(MbfText.L("高", "H"));
                    b.AddInput("2", _hGridH, v => _hGridH = v ?? "", "f_hgh");
                    b.Last?.SetFixedWidth(70f);
                    b.AddLabel(MbfText.L("生长进度", "Progress"));
                    b.AddInput("12", _progress, v => _progress = v ?? "", "f_progress");
                    b.Last?.SetFixedWidth(80f);
                    b.AddLabel(MbfText.L("产量", "Qty"));
                    b.AddInput("3", _quantity, v => _quantity = v ?? "", "f_qty");
                    b.Last?.SetFixedWidth(60f);
                    b.End();

                    // 果实的标签：跟种子分开设（以前写死 CHEMICAL_SUPPLIES、附加标签也不给加）
                    b.BeginRow(8f);
                    b.AddLabel(MbfText.L("果实物品标签", "Harvest tag"));
                    b.AddDropdown(_typeLabels, HarvestTypeIndex(), idx => { _harvestTypeIndex = idx; }, "f_h_type");
                    b.End();
                    b.AddLabel(MbfText.L("果实附加标签（勾选）", "Harvest extra tags (check)"));
                    b.BeginGrid(3, 230f, 30f, 6f);
                    foreach (var tg in MbfItemTypes.ExtraTags())
                    {
                        string tid = tg;
                        b.AddToggle(MbfItemTypes.TagLabel(tid), _harvestExtraTags.Contains(tid), v =>
                        {
                            if (v) { if (!_harvestExtraTags.Contains(tid)) _harvestExtraTags.Add(tid); }
                            else _harvestExtraTags.Remove(tid);
                        }, "htg_" + tid);
                    }
                    b.End();

                    // ③ 水培生长图
                    b.AddHeader(MbfText.L("③ 水培箱里「生长中」的图", "③ Growing image inside the hydroponics"));
                    b.BeginRow(8f);
                    ShowThumb(b, string.IsNullOrEmpty(_growthImage) ? (string.IsNullOrEmpty(_harvestImage) ? _image : _harvestImage) : _growthImage);
                    b.AddButton(MbfText.L("选生长图", "Pick growth image"), () => PickImage(2), "pick_g");
                    b.AddLabel(string.IsNullOrEmpty(_growthImage) ? MbfText.L("（同果实图）", "(same as harvest)") : _growthImage);
                    b.End();

                    // ④ 返种子 + 基因
                    b.BeginRow(8f);
                    b.AddLabel(MbfText.L("收获返种子", "Returns seeds"));
                    var seedLabels = new System.Collections.Generic.List<string>
                    {
                        MbfText.L("是", "Yes"),
                        MbfText.L("否", "No"),
                    };
                    b.AddDropdown(seedLabels, _returnsSeeds ? 0 : 1, idx => { _returnsSeeds = idx == 0; }, "f_ret");
                    b.End();

                    // 生长参数（水培箱 tooltip 的四项）
                    b.AddHeader(MbfText.L("⑤ 生长参数", "⑤ Growth"));
                    b.BeginRow(6f);
                    b.AddLabel(MbfText.L("养分浓度", "Nutrient"));
                    b.AddInput("250", _nutri, v => _nutri = v ?? "", "f_nu");
                    b.Last?.SetFixedWidth(70f);
                    b.AddLabel(MbfText.L("容差 ±", "Range"));
                    b.AddInput("75", _nutriRange, v => _nutriRange = v ?? "", "f_nr");
                    b.Last?.SetFixedWidth(60f);
                    b.AddLabel(MbfText.L("矿物消耗", "Mineral"));
                    b.AddInput("30", _mineral, v => _mineral = v ?? "", "f_mi");
                    b.Last?.SetFixedWidth(60f);
                    b.AddLabel(MbfText.L("耗水/天", "Water"));
                    b.AddInput("100", _water, v => _water = v ?? "", "f_wa");
                    b.Last?.SetFixedWidth(60f);
                    b.AddLabel(MbfText.L("污染敏感", "Contam"));
                    b.AddInput("1.0", _contam, v => _contam = v ?? "", "f_co");
                    b.Last?.SetFixedWidth(60f);
                    b.End();

                    // 单位 / 上下限：以前只给个输入框，谁看得懂 250 是什么
                    int nLvl = ParseInt(_nutri, 250);
                    int nRng = ParseInt(_nutriRange, 75);
                    int winLo = nLvl - nRng, winHi = nLvl + nRng;
                    b.AddLabel(MbfText.L(
                        "养分浓度 0~10000，单位 0.01%（100 = 1%，10000 = 100%）；原版植物都在 100~350",
                        "Nutrient 0-10000, unit 0.01% (100 = 1%, 10000 = 100%); vanilla plants sit at 100-350"));
                    b.AddLabel(MbfText.L(
                        $"容差 ±0~10000。当前有效区间 {winLo}~{winHi}（{winLo / 100f:0.00}% ~ {winHi / 100f:0.00}%）",
                        $"Range 0-10000. Current window {winLo}-{winHi} ({winLo / 100f:0.00}% - {winHi / 100f:0.00}%)"));
                    b.AddLabel(MbfText.L(
                        "矿物消耗 25~75、耗水 20~290 是原版范围；污染敏感 1.0 = 标准，越小越不怕污染",
                        "Mineral 25-75, water 20-290 are vanilla ranges; contaminant 1.0 = normal, lower = tougher"));
                    if (winLo < 0 || winHi > 10000)
                        b.AddWarning(MbfText.L(
                            "有效区间跑到 0~10000 外面了，这株永远「养分不对」——把浓度或容差调小",
                            "Window is outside 0-10000 - this plant can never be fed right; lower nutrient or range"));

                    b.AddHeader(MbfText.L("④ 固有基因（点一下升一级，可多选）", "④ Innate traits (click to rank up)"));
                    b.BeginGrid(4, 150f, 34f, 6f);
                    foreach (var tr in MbfPlants.VanillaTraits)
                    {
                        string tid = tr.id;
                        int rank = _innateRank.TryGetValue(tid, out var rr) ? rr : 0;
                        string roman = rank == 3 ? " Ⅲ" : (rank == 2 ? " Ⅱ" : (rank == 1 ? " Ⅰ" : ""));
                        b.AddButton((rank > 0 ? "✔ " : "") + tr.zh + roman, () =>
                        {
                            int next = rank >= 3 ? 0 : rank + 1;   // 点一下：Ⅰ→Ⅱ→Ⅲ→取消
                            if (next == 0) _innateRank.Remove(tid);
                            else _innateRank[tid] = next;
                            Open();
                        }, "tr_" + tid);
                        if (rank > 0) { try { b.Last?.SetImageColor(new Color(0.55f, 0.85f, 0.55f, 1f)); } catch { } }
                    }
                    b.End();
                }
                else if (_kind == "harvest")
                {
                    b.AddLabel(MbfText.L("液体内容、可搅拌/可溶解，都在「化学」页设。", "Liquid / blendable / soluble live on the Chem tab."));
                }

                b.End();   // scroll（植物页）
                b.End();   // page（植物）

                // ── 化学页：接原版搅拌 / 加热反应链（0.46D）
                b.BeginTab(TabTitle("chem"));
                b.BeginScroll(460f);
                b.AddHeader(MbfText.L("① 这件物品的化学属性", "① This item's chemistry"));
                b.AddLabel(MbfText.L("勾「可搅拌」→ 搅拌机才吃它；勾「可溶解」→ 它能化进液体里。下面「携带液体」= 它自带什么成分。",
                                     "Blendable = the blender accepts it; soluble = it dissolves. Liquid content below = what it carries."));

                b.BeginPanel(-1f, -1f, TextAnchor.UpperLeft, 10f, 6f, "card_attr");
                var cardAttr = b.Last;

                b.BeginRow(8f);
                b.AddToggle(MbfText.L("可搅拌（能被搅拌机处理）", "Blendable"), _blendable || _kind == "harvest", v => _blendable = v, "f_blend");
                if (_kind == "harvest") b.Last?.SetInteractable(false);   // 果实造出来就是可搅拌的
                b.End();
                b.BeginRow(8f);
                b.AddToggle(MbfText.L("可溶解（能溶进液体）", "Soluble"), _soluble, v => _soluble = v, "f_soluble");
                b.End();

                if (_liquidIds.Count == 0) BuildLiquidOptions();
                b.BeginRow(8f);
                b.AddLabel(MbfText.L("携带液体", "Liquid content"));
                b.AddDropdown(_liquidLabels, LiquidIndex(), idx => { _liquidIndex = idx; }, "f_liquid");
                b.End();
                b.BeginRow(8f);
                b.AddLabel(MbfText.L("体积（毫升）", "Volume (mL)"));
                b.AddInput("4000", _volume, v => _volume = v ?? "", "f_volume");
                b.Last?.SetFixedWidth(100f);
                b.End();
                b.AddLabel(MbfText.L("液体选「（无）」= 纯物品；**只有选了液体才会真的带成分**（体积默认 4000mL）。",
                                     "Pick (none) for a plain item; liquid content only exists once a liquid is chosen (4000 mL default)."));

                // 污染物：搅拌时带进糊里（量 = 主成分体积 × 比例）
                b.AddLabel(MbfText.L("污染物（搅拌时带进糊里，量 = 体积 × 比例）", "Contaminants (carried into the pulp, amount = volume x share)"));
                if (_contams.Count == 0)
                {
                    b.AddLabel(MbfText.L("（无污染物：搅拌没有代价，提纯也就没意义）", "(none: blending is free, so purifying is pointless)"));
                }
                else
                {
                    int ci = 0;
                    foreach (var c in _contams.ToArray())
                    {
                        var cc = c; int idx = ci++;
                        b.BeginRow(6f);
                        b.AddLabel($"· {LiquidLabel(cc.liquid)}  ×{cc.share:0.###}", "ct_" + idx);
                        b.Last?.SetFlexible(1f, 0f);
                        b.AddButton(MbfText.L("删除", "Del"), () => { _contams.Remove(cc); Open(); }, "ctdel_" + idx);
                        b.End();
                    }
                }
                b.BeginRow(6f);
                b.AddDropdown(_liquidLabels, IdxOf(_liquidIds, _ctLiquid), idx => { _ctLiquid = _liquidIds[idx]; }, "f_ctliq");
                b.Last?.SetFixedWidth(200f);
                b.AddInput("0.1", _ctShare, v => _ctShare = v ?? "", "f_ctshare");
                b.Last?.SetFixedWidth(60f);
                b.AddButton(MbfText.L("＋ 加污染物", "+ Add"), () =>
                {
                    string id2 = _ctLiquid;
                    if (string.IsNullOrEmpty(id2)) { _msg = MbfText.L("先选污染物液体", "Pick a contaminant liquid"); Open(); return; }
                    _contams.Add(new MbfItems.ChemContaminant { liquid = id2, share = (float)Mathf.Clamp((float)ParseDouble(_ctShare, 0.1), 0.001f, 10f) });
                    Open();
                }, "f_ctadd");
                b.End();

                b.End();   // panel ①
                AddCardBg(cardAttr, new Color(1f, 1f, 1f, 0.035f));

                // ── ② 反应规则：产物（液体 / 物品），写进 Data/reactions_mbf.json，热重载
                b.AddSeparator();
                b.AddHeader(MbfText.L("② 反应规则（把东西放进容器、加热时才触发）", "② Reaction rules (fire when a container is heated)"));
                b.AddLabel(MbfText.L("这里配的是**容器里的反应**：某种液体 + 温度窗口 → 出液体 / 出自建物品。跟上面「这件物品带什么」是两码事。保存即生效。",
                                     "These are reactions INSIDE a heated container: a liquid + a temp window -> liquid or one of your items. Unrelated to what the item carries. Saved = active."));
                b.BeginPanel(-1f, -1f, TextAnchor.UpperLeft, 10f, 6f, "card_rules");
                var cardRules = b.Last;

                if (_liquidIds.Count == 0) BuildLiquidOptions();
                var rules = MbfChem.Rules;
                if (rules.Count == 0)
                {
                    b.AddLabel(MbfText.L("（还没有规则）", "(no rules yet)"));
                }
                else
                {
                    int ri = 0;
                    foreach (var rule in rules.ToArray())
                    {
                        var r = rule; int idx = ri++;
                        string inL = (r.inputs != null && r.inputs.Count > 0) ? LiquidLabel(r.inputs[0].liquid) : "-";
                        if (r.inputs != null && r.inputs.Count > 1 && r.inputs[1] != null)
                            inL += $" 1:{r.inputs[1].ratio:0.###}({LiquidLabel(r.inputs[1].liquid)})";
                        string outL = !string.IsNullOrEmpty(r.outLiquid) ? LiquidLabel(r.outLiquid)
                                    : (!string.IsNullOrEmpty(r.outItem) ? r.outItem : "-");
                        b.BeginRow(6f);
                        b.AddLabel($"{r.tempMin:0.#}~{r.tempMax:0.#}℃  {inL} → {outL}", "r_" + idx);
                        b.Last?.SetFlexible(1f, 0f);
                        b.AddButton(MbfText.L("删除", "Del"), () => { try { MbfChem.Rules.Remove(r); MbfChem.SaveRules(); } catch { } Open(); }, "rdel_" + idx);
                        b.End();
                    }
                }

                // 新建规则
                BuildItemPickOptions();
                b.BeginRow(6f);
                b.AddLabel(MbfText.L("输入液体", "In liquid"));
                b.AddDropdown(_liquidLabels, IdxOf(_liquidIds, _ruleIn), idx => { _ruleIn = _liquidIds[idx]; }, "f_rin");
                b.End();
                b.BeginRow(6f);
                b.AddLabel(MbfText.L("触发量 µL（0 = 不设门槛）", "Trigger uL (0 = none)"));
                b.AddInput("0", _ruleMin, v => _ruleMin = v ?? "", "f_rmin");
                b.Last?.SetFixedWidth(70f);
                b.AddLabel(MbfText.L("温度 ℃", "Temp"));
                b.AddInput("60", _ruleT1, v => _ruleT1 = v ?? "", "f_rt1");
                b.Last?.SetFixedWidth(60f);
                b.AddLabel("~");
                b.AddInput("90", _ruleT2, v => _ruleT2 = v ?? "", "f_rt2");
                b.Last?.SetFixedWidth(60f);
                b.End();

                // 次输入：原版是「按比例成对消耗」，所以这里给的是「主料的倍数」
                b.BeginRow(6f);
                b.AddLabel(MbfText.L("次输入液体", "2nd liquid"));
                b.AddDropdown(_liquidLabels, IdxOf(_liquidIds, _ruleIn2), idx => { _ruleIn2 = _liquidIds[idx]; }, "f_rin2");
                b.End();
                b.BeginRow(6f);
                b.AddLabel(MbfText.L("比例 ×主料", "Ratio x main"));
                b.AddInput("0.2", _ruleRatio, v => _ruleRatio = v ?? "", "f_rratio");
                b.Last?.SetFixedWidth(70f);
                b.AddToggle(MbfText.L("消耗", "Consume"), _ruleConsume2, v => _ruleConsume2 = v, "f_rcons2");
                b.End();
                b.AddLabel(MbfText.L("例：主料 8000µL + 酸 1600µL（0.2 倍）→ 一次吃掉 8000 主料 / 1600 酸；酸不够就按酸限量少做。",
                                     "e.g. main 8000 uL + acid 1600 uL (0.2x) -> eats 8000 / 1600; if acid is short, less is processed."));

                b.BeginRow(6f);
                b.AddLabel(MbfText.L("产物液体", "Out liquid"));
                b.AddDropdown(_liquidLabels, IdxOf(_liquidIds, _ruleOut), idx => { _ruleOut = _liquidIds[idx]; }, "f_rout");
                b.Last?.SetFixedWidth(210f);
                b.AddLabel(MbfText.L("产率", "Yield"));
                b.AddInput("0.6", _ruleYield, v => _ruleYield = v ?? "", "f_ryield");
                b.Last?.SetFixedWidth(60f);
                b.End();
                b.BeginRow(6f);
                b.AddLabel(MbfText.L("自定义物品", "Custom item"));
                if (_itemPickIds.Count <= 1)
                    b.AddLabel(MbfText.L("（没有自建物品，只能出液体）", "(no custom items - liquid only)"));
                b.AddDropdown(_itemPickLabels, IdxOf(_itemPickIds, _ruleItem), idx => { _ruleItem = _itemPickIds[idx]; }, "f_ritem");
                b.Last?.SetFixedWidth(240f);
                b.AddLabel(MbfText.L("数量", "Count"));
                b.AddInput("1", _ruleCount, v => _ruleCount = v ?? "", "f_rcount");
                b.Last?.SetFixedWidth(50f);
                b.End();
                b.BeginRow(6f);
                b.AddButton(MbfText.L("＋ 加这条规则", "+ Add rule"), () => AddRule(), "f_radd");
                b.End();

                b.End();   // panel ②
                AddCardBg(cardRules, new Color(0.55f, 0.75f, 1f, 0.05f));

                // ── ③ 自定义流体：注册后立刻出现在上面的液体下拉里
                b.AddSeparator();
                b.AddHeader(MbfText.L("③ 自定义流体（新成分，①②里都能选到）", "③ Custom liquids (usable in 1 and 2)"));
                b.AddLabel(MbfText.L("创建后立刻可用，不用重启游戏。",
                                     "Usable right after you create it - no restart needed."));
                b.AddWarning(MbfText.L("严肃声明：① id 生成后**不能改名**（写进容器/存档就固定了）；② 创建立刻对所有容器可见；③ 删除只从配置里移除，**本次游戏内它仍然存在**，要彻底消失必须**重启游戏**；④ 删之前把装着它的容器倒干净，否则那点成分会变成孤儿。",
                                       "Serious: (1) the id cannot be renamed once it lives in a container; (2) create is live immediately; (3) delete only removes it from the config - it stays in memory until you RESTART; (4) drain containers that hold it first, or that content becomes orphaned."));
                b.BeginPanel(-1f, -1f, TextAnchor.UpperLeft, 10f, 6f, "card_liquids");
                var cardLiquids = b.Last;
                var ourLiquids = MbfChem.Liquids;
                if (ourLiquids.Count == 0)
                {
                    b.AddLabel(MbfText.L("（还没有自定义流体）", "(no custom liquids yet)"));
                }
                else
                {
                    foreach (var ld in ourLiquids.ToArray())
                    {
                        var def = ld;
                        string show = string.IsNullOrEmpty(def.name) ? def.id : def.name;
                        b.BeginRow(6f);
                        b.AddLabel(MbfText.L(
                            $"· {show}（{def.id}）  致死 {def.lethality:0.##} / 愉悦 {def.euphoria:0.##} / 沸点 {def.boil:0.#}℃",
                            $"· {show} ({def.id})  lethal {def.lethality:0.##} / euph {def.euphoria:0.##} / boil {def.boil:0.#}C"), "lq_" + def.id);
                        b.Last?.SetFlexible(1f, 0f);
                        if (_liqDeleteArmed == def.id)
                            b.AddButton(MbfText.L("确认删除", "Confirm delete"), () => DoDeleteLiquid(def.id), "ldel_ok_" + def.id);
                        else
                            b.AddButton(MbfText.L("删除", "Delete"), () => { _liqDeleteArmed = def.id; _liqCreateArmed = false; Open(); }, "ldel_" + def.id);
                        b.End();
                        if (_liqDeleteArmed == def.id)
                        {
                            b.AddWarning(MbfText.L($"确认删除 {def.id}？重启游戏后它会彻底消失；引用它的容器会失去这个成分。",
                                                   $"Delete {def.id}? It is gone after RESTART; containers lose that content."));
                            b.BeginRow(6f);
                            b.AddButton(MbfText.L("取消", "Cancel"), () => { _liqDeleteArmed = null; Open(); }, "ldel_no_" + def.id);
                            b.End();
                        }
                    }
                }

                b.BeginRow(6f);
                b.AddLabel(MbfText.L("中文名", "Name zh"));
                b.AddInput(MbfText.L("例：蓝浆", "e.g. Blue pulp"), _liqNameZh, v => _liqNameZh = v ?? "", "f_lqzh");
                b.Last?.SetFixedWidth(140f);
                b.AddLabel(MbfText.L("英文名（生成 id）", "Name en (id)"));
                b.AddInput("blue_pulp", _liqNameEn, v => _liqNameEn = v ?? "", "f_lqen");
                b.Last?.SetFixedWidth(140f);
                b.End();
                b.BeginRow(6f);
                b.AddLabel(MbfText.L("颜色（点色块选，或填色号）", "Color (click a swatch or type hex)"));
                b.End();
                b.BeginGrid(8, 30f, 24f, 4f);
                foreach (var hex in PaletteHex)
                {
                    string h = hex;
                    // 关键：点色块**不重建窗口**（重建会把滚动条顶回去）。
                    // 直接把新颜色写进「色号」输入框和「当前色」那行，再把 ✓ 挪过去。
                    b.AddButton(string.Equals(h, _liqColor, StringComparison.OrdinalIgnoreCase) ? "✓" : "", () =>
                    {
                        string prev = _liqColor;
                        _liqColor = h;
                        try
                        {
                            var w = CustomUIManager.Instance?.GetWindow(WindowId);
                            w?.Get("f_lqcolor")?.SetString(h, false);
                            w?.Get("col_" + prev)?.SetText("");
                            w?.Get("col_" + h)?.SetText("✓");
                            var lab = w?.Get("lq_curcol");
                            lab?.SetText(MbfText.L("当前色 #", "Now #") + h);
                            lab?.SetTextColor(HexColor(h));
                        }
                        catch { }
                    }, "col_" + h);
                    try { b.Last?.SetImageColor(HexColor(h)); } catch { }
                }
                b.End();
                b.BeginRow(6f);
                b.AddLabel(MbfText.L("当前色 #", "Now #") + _liqColor, "lq_curcol");
                try { b.Last?.SetTextColor(HexColor(_liqColor)); } catch { }
                b.End();
                b.BeginRow(6f);
                b.AddLabel(MbfText.L("色号", "Hex"));
                b.AddInput("9b4a3d", _liqColor, v => _liqColor = v ?? "", "f_lqcolor");
                b.Last?.SetFixedWidth(80f);
                b.AddLabel(MbfText.L("致死", "Lethal"));
                b.AddInput("0", _liqLeth, v => _liqLeth = v ?? "", "f_lqleth");
                b.Last?.SetFixedWidth(50f);
                b.AddLabel(MbfText.L("愉悦", "Euph"));
                b.AddInput("0.2", _liqEuph, v => _liqEuph = v ?? "", "f_lqeuph");
                b.Last?.SetFixedWidth(50f);
                b.AddLabel(MbfText.L("沸点", "Boil"));
                b.AddInput("100", _liqBoil, v => _liqBoil = v ?? "", "f_lqboil");
                b.Last?.SetFixedWidth(50f);
                b.End();
                b.BeginRow(6f);
                if (_liqCreateArmed)
                {
                    b.AddButton(MbfText.L("确认创建 ", "Confirm create ") + PendingLiquidId(), () => AddLiquid(), "f_lqadd");
                    b.AddButton(MbfText.L("取消", "Cancel"), () => { _liqCreateArmed = false; Open(); }, "f_lqcancel");
                }
                else
                {
                    b.AddButton(MbfText.L("＋ 创建流体", "+ Create liquid"), () => { _liqCreateArmed = true; _liqDeleteArmed = null; Open(); }, "f_lqadd");
                }
                b.End();
                if (_liqCreateArmed)
                    b.AddWarning(MbfText.L("确认创建？创建即写盘、立刻对所有容器可见，id 生成后不能改。",
                                           "Create it? Written to disk and live immediately; the id cannot be changed later."));

                b.End();   // panel ③
                AddCardBg(cardLiquids, new Color(1f, 0.85f, 0.55f, 0.05f));

                // ── ④ 成型机配方：产物液体/成分 → 自建物品
                b.AddSeparator();
                b.AddHeader(MbfText.L("④ 成型机配方（液体 → 自建物品）", "④ Finisher recipes (liquid -> your item)"));
                b.AddLabel(MbfText.L("原版成型机会按成分找配方；加一条，你的产物液体就能在成型机里压成物品。",
                                     "The vanilla finisher matches by active ingredient and produces the item named by identifier."));
                b.BeginPanel(-1f, -1f, TextAnchor.UpperLeft, 10f, 6f, "card_finisher");
                var cardFin = b.Last;
                var fins = MbfChem.Finishers;
                if (fins.Count == 0)
                {
                    b.AddLabel(MbfText.L("（还没有成型机配方）", "(no finisher recipes yet)"));
                }
                else
                {
                    int fi = 0;
                    foreach (var f in fins.ToArray())
                    {
                        var ff = f; int idx = fi++;
                        b.BeginRow(6f);
                        string dryWarn = (ff.dry && LiquidEvaporative(ff.liquid))
                            ? MbfText.L(" ⚠ 易蒸发液体勾了「需要干燥」，永远出不了货", " WARN: evaporative liquid + require-dry = never outputs")
                            : "";
                        string dryMark = MbfText.L("（需干燥）", " (require dry)");
                        b.AddLabel(MbfText.L(
                            $"· {ItemLabel(ff.item)}（{ff.item}） ← {LiquidLabel(ff.liquid)}  ×{ff.volume}µL{(ff.dry ? dryMark : "")}{dryWarn}",
                            $"· {ItemLabel(ff.item)} ({ff.item}) <- {LiquidLabel(ff.liquid)}  x{ff.volume}uL{(ff.dry ? dryMark : "")}{dryWarn}"), "fin_" + idx);
                        b.Last?.SetFlexible(1f, 0f);
                        b.AddButton(MbfText.L("删除", "Del"), () => { MbfChem.RemoveFinisher(ff.item); Open(); }, "findel_" + idx);
                        b.End();
                    }
                }
                BuildItemPickOptions();
                if (_itemPickIds.Count <= 1)
                    b.AddWarning(MbfText.L("现在没有任何自定义物品，「自定义物品」只有（无）——先去「基本」页造一件，再回来配成型机配方。",
                                           "No custom items yet, so the Item dropdown only has (none). Create one on the Basics tab first."));
                b.BeginRow(6f);
                b.AddLabel(MbfText.L("自定义物品", "Custom item"));
                b.AddDropdown(_itemPickLabels, IdxOf(_itemPickIds, _finItem), idx => { _finItem = _itemPickIds[idx]; }, "f_finitem");
                b.Last?.SetFixedWidth(230f);
                b.AddLabel(MbfText.L("活性成分", "Ingredient"));
                b.AddDropdown(_liquidLabels, IdxOf(_liquidIds, _finLiquid), idx =>
                {
                    _finLiquid = _liquidIds[idx];
                    // 水/酒精这类易蒸发液体：容器里必然「湿」，勾了「需要干燥」就永远出不了货
                    _finDry = !LiquidEvaporative(_finLiquid);
                    // 不重建窗口：直接把开关拨过去，滚动条不动
                    try { CustomUIManager.Instance?.GetWindow(WindowId)?.Get("f_findry")?.SetBool(_finDry, false); } catch { }
                }, "f_finliq");
                b.Last?.SetFixedWidth(200f);
                b.End();
                b.BeginRow(6f);
                b.AddLabel(MbfText.L("体积 µL", "Volume"));
                b.AddInput("2000", _finVolume, v => _finVolume = v ?? "", "f_finvol");
                b.Last?.SetFixedWidth(70f);
                b.AddToggle(MbfText.L("需要干燥", "Require dry"), _finDry, v => _finDry = v, "f_findry");
                b.AddButton(MbfText.L("＋ 加配方", "+ Add"), () =>
                {
                    if (string.IsNullOrEmpty(_finItem) || string.IsNullOrEmpty(_finLiquid))
                    {
                        _msg = MbfText.L("自定义物品和活性成分都要选", "Pick both the item and the ingredient");
                        Open();
                        return;
                    }
                    bool ok = MbfChem.AddFinisher(_finItem, _finLiquid, Mathf.Max(1, ParseInt(_finVolume, 2000)), _finDry);
                    _msg = ok ? MbfText.L("成型机配方已加（立即生效）", "Finisher recipe added (active now)")
                              : MbfText.L("加失败：配方已存在或物品无效", "Failed: recipe exists or item invalid");
                    Open();
                }, "f_finadd");
                b.End();
                b.AddLabel(MbfText.L("注意：成分是水、酒精这类易挥发液体时，请取消「需要干燥」，否则成型机会提示「含液态原料」而无法出货。",
                                     "Note: for evaporative liquids (water, alcohol...) untick 'Require dry', or the finisher refuses with a wet-ingredient error."));

                b.End();   // panel ④
                AddCardBg(cardFin, new Color(0.55f, 1f, 0.85f, 0.05f));

                b.End();   // scroll（化学页）
                b.End();   // page（化学）

                // ── 外观页：图片选择 + 预览 + 摆放微调
                b.BeginTab(TabTitle("look"));
                b.BeginScroll(460f);
                b.AddHeader(MbfText.L("图片与摆放", "Art & placement"));

                b.BeginRow(8f);
                b.AddLabel(MbfText.L("适配方式", "Fit"));
                var fitLabels = new System.Collections.Generic.List<string>
                {
                    MbfText.L("等比留白（不变形）", "Keep ratio (letterbox)"),
                    MbfText.L("拉伸填满（可能变形）", "Stretch (may distort)"),
                    MbfText.L("横向/纵向分别拉伸", "Stretch per axis"),
                };
                b.AddDropdown(fitLabels, Mathf.Clamp(_fitIndex, 0, 2), idx => { _fitIndex = idx; }, "f_fit");
                b.End();

                b.AddSeparator();
                // 图片选择：一份列表，服务当前选的那一格（图1=主图 / 图2=果实 / 图3=生长）
                string pickName = _picTarget == 1 ? MbfText.L("果实图", "Harvest image")
                                : _picTarget == 2 ? MbfText.L("生长图", "Growth image")
                                : _picTarget == 3 ? MbfText.L("果实小图", "Harvest small")
                                : _picTarget == 4 ? MbfText.L("果实大图", "Harvest large")
                                : MbfText.L("主图（种子/普通物品）", "Main image");
                b.AddLabel(MbfText.L("正在选择：", "Picking: ") + pickName);

                // 显示玩家自己机器上的真实目录（从 LoadedMod.FolderPath 推出来，不是写死的）
                b.AddLabel(MbfText.L("图片目录：", "Image folder: ") + MbfItems.ItemsFolder);
                b.AddLabel(MbfText.L("把 PNG 放进上面这个文件夹，然后点「刷新图片列表」。", "Put a PNG there, then press Refresh images."));
                if (_images.Count == 0)
                {
                    b.AddWarning(MbfText.L("Items 文件夹里没有图片。先丢一张 PNG 进去，再回来刷新。",
                                           "No image found in Items\\. Drop a PNG there and refresh."));
                }
                else
                {
                    string cur = _picTarget == 1 ? _harvestImage
                               : _picTarget == 2 ? _growthImage
                               : _picTarget == 3 ? _harvestImageSmall
                               : _picTarget == 4 ? _harvestImageLarge
                               : _image;
                    b.BeginGrid(4, 205f, 38f, 6f);
                    foreach (var img in _images)
                    {
                        string file = img;
                        bool on = cur == file;
                        b.AddButton((on ? "▶ " : "") + file, () =>
                        {
                            if (_picTarget == 1) _harvestImage = file;
                            else if (_picTarget == 2) _growthImage = file;
                            else if (_picTarget == 3) _harvestImageSmall = file;
                            else if (_picTarget == 4) _harvestImageLarge = file;
                            else _image = file;
                            // 挑完回到刚才那一页（从「植物」页点进来挑图，挑完自动回去）
                            if (!string.IsNullOrEmpty(_returnTab)) { _tabKey = _returnTab; _returnTab = null; }
                            Open();
                        }, "img_" + file.GetHashCode());
                    }
                    b.End();
                }

                b.BeginRow(8f);
                b.AddButton(MbfText.L("刷新图片列表", "Refresh images"), () => Open(), "f_refresh");
                b.End();

                // 选中图片的预览 + 占格预览
                if (!string.IsNullOrEmpty(_image))
                {
                    int gw = 1, gh = 1;
                    int.TryParse(_gridW, out gw);
                    int.TryParse(_gridH, out gh);
                    gw = Mathf.Clamp(gw, 1, 8);
                    gh = Mathf.Clamp(gh, 1, 8);

                    b.BeginRow(10f);
                    // 所见即所得：显示按摆放参数合成后的贴图（叠在格子底纹上）
                    var previewSpr = MbfItems.BuildPreview(_image, gw, gh, _imgX, _imgY,
                                                           _imgScaleW <= 0f ? 1f : _imgScaleW,
                                                           _imgScaleH <= 0f ? 1f : _imgScaleH);
                    float boxW = 220f;
                    float boxH = boxW * gh / Mathf.Max(1, gw);
                    if (previewSpr != null) b.AddImage(previewSpr, boxW, boxH, "ed_preview");

                    b.AddLabel(MbfText.L($"占格 {gw} × {gh} = {gw * gh} 格", $"{gw} x {gh} = {gw * gh} cells"));
                    int gsz = 32;
                    try { gsz = Mathf.Max(8, UISettings.current.gridSize); } catch { }
                    b.AddLabel($"debug: sw={_imgScaleW:0.00} sh={_imgScaleH:0.00} nx={_imgX:0.00} ny={_imgY:0.00}  grid={gsz}px");
                    b.End();

                    // 微调
                    b.BeginRow(6f);
                    b.AddButton("←", () => { _imgX = Mathf.Clamp(_imgX - 0.05f, -0.5f, 0.5f); Open(); }, "mv_l");
                    b.AddButton("→", () => { _imgX = Mathf.Clamp(_imgX + 0.05f, -0.5f, 0.5f); Open(); }, "mv_r");
                    b.AddButton("↑", () => { _imgY = Mathf.Clamp(_imgY + 0.05f, -0.5f, 0.5f); Open(); }, "mv_u");
                    b.AddButton("↓", () => { _imgY = Mathf.Clamp(_imgY - 0.05f, -0.5f, 0.5f); Open(); }, "mv_d");
                    b.AddButton(MbfText.L("宽 -", "W -"), () => { _imgScaleW = Mathf.Clamp(_imgScaleW - 0.1f, 0.1f, 4f); Open(); }, "sc_wl");
                    b.AddButton(MbfText.L("宽 +", "W +"), () => { _imgScaleW = Mathf.Clamp(_imgScaleW + 0.1f, 0.1f, 4f); Open(); }, "sc_wr");
                    b.AddButton(MbfText.L("高 -", "H -"), () => { _imgScaleH = Mathf.Clamp(_imgScaleH - 0.1f, 0.1f, 4f); Open(); }, "sc_hl");
                    b.AddButton(MbfText.L("高 +", "H +"), () => { _imgScaleH = Mathf.Clamp(_imgScaleH + 0.1f, 0.1f, 4f); Open(); }, "sc_hr");
                    b.AddButton(MbfText.L("重置", "Reset"), () => { _imgX = 0f; _imgY = 0f; _imgScaleW = 1f; _imgScaleH = 1f; Open(); }, "reset_img");
                    b.End();
                }

                b.AddLabel(MbfText.L("最终 ID：", "Final ID: ") + FinalId());

                b.End();        // scroll（外观页）
                b.End();        // page（外观）
                b.EndTabs();

                b.Show();
                HookTabs();     // 页签：记住当前页、点哪个记哪个
                if (keepScroll) QueueScrollRestore();
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] item form failed: " + ex.Message); }
        }

        // ---------------- 页签（像 web 表单那样分页） ----------------

        static readonly string[] _tabOrder = { "basic", "plant", "chem", "look" };
        static string _tabKey = "basic";

        /// <summary>点「选X图」：切到外观页挑图，记住原来在哪一页，挑完自动回来。</summary>
        static void PickImage(int target)
        {
            _returnTab = string.IsNullOrEmpty(_tabKey) ? "basic" : _tabKey;
            _picTarget = target;
            _tabKey = "look";
            Open();
        }

        static string _returnTab;

        static string TabTitle(string key)
        {
            if (key == "plant") return MbfText.L("植物", "Plant");
            if (key == "chem") return MbfText.L("化学", "Chem");
            if (key == "look") return MbfText.L("外观", "Art");
            return MbfText.L("基本", "Basics");
        }

        /// <summary>工具条下面那行摘要：形态 · 占格 · 价格 · 当前图。</summary>
        static string KindSummary()
        {
            string kind = _kind == "seed" ? MbfText.L("种子", "Seed")
                        : _kind == "harvest" ? MbfText.L("果实", "Harvest")
                        : MbfText.L("普通物品", "Plain item");
            string gw = _kind == "seed" ? "1" : (_gridW ?? "1");
            string gh = _kind == "seed" ? "1" : (_gridH ?? "1");
            string img = string.IsNullOrEmpty(_image) ? MbfText.L("未选图", "no image") : _image;
            return $"{kind} · {gw}×{gh} · {_price} · {img}";
        }

        /// <summary>
        /// 页签收尾：`EndTabs()` 永远选中第一页，重建后会把玩家踢回「基本」——
        /// 这里按 `_tabKey` 把该显示的页打开、并给每个页签按钮挂一个「点了就记住」的监听。
        /// </summary>
        static void HookTabs()
        {
            try
            {
                var w = CustomUIManager.Instance?.GetWindow(WindowId);
                if (w?.Rect == null) return;
                var all = w.Rect.GetComponentsInChildren<Transform>(true);

                bool any = false;
                foreach (var key in _tabOrder)
                {
                    string title = TabTitle(key);
                    Transform page = null, tab = null;
                    foreach (var t in all)
                    {
                        if (t.name == "page_" + title) page = t;
                        else if (t.name == "tab_" + title) tab = t;
                    }
                    if (page == null && tab == null) continue;
                    any = true;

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
                        var btn2 = tab.GetComponent<UnityEngine.UI.Button>();
                        if (btn2 != null) btn2.interactable = !on;
                    }
                }
                if (!any) _tabKey = "basic";
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] tabs failed: " + ex.Message); }
        }

        // ---------------- 滚动位置：重建不跳回顶部 ----------------

        /// <summary>重建前先记住滚动位置（**像素**，不用归一化：归一化会被内容高度变化算歪）。</summary>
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
            // 布局要好几帧才算完（ForceRebuildLayoutImmediate + 帧末布局），给 10 帧
            if (_scrollV > 0f)
            {
                _scrollRestoreFrames = 10;
                _scrollLogged = false;
                ModEntry.Log?.Log($"[MaoBingForge] scroll: captured y={_scrollV:0.#}px");
            }
        }

        /// <summary>由 MbfGridPump 每帧调用：按像素把内容拨回原处。</summary>
        internal static void TickScrollRestore()
        {
            if (_scrollRestoreFrames <= 0) return;
            _scrollRestoreFrames--;
            try
            {
                UnityEngine.Canvas.ForceUpdateCanvases();
                var sr = FindScroll();
                if (sr == null || sr.content == null || sr.viewport == null) return;

                // 内容尺寸是布局算出来的：强制重建一次，别指望它自己已经算完
                try { UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(sr.content); } catch { }

                float max = Mathf.Max(0f, sr.content.rect.height - sr.viewport.rect.height);
                if (max <= 1f) return;                       // 还没算出来 → 这帧跳过，下一帧再试

                float y = Mathf.Clamp(_scrollV, 0f, max);
                var p = sr.content.anchoredPosition;
                p.y = y;
                sr.content.anchoredPosition = p;
                sr.verticalNormalizedPosition = Mathf.Clamp01(1f - y / max);

                if (!_scrollLogged)
                {
                    _scrollLogged = true;
                    ModEntry.Log?.Log($"[MaoBingForge] scroll: restored y={y:0.#}px (max={max:0.#})");
                }
            }
            catch { }
        }

        static UnityEngine.UI.ScrollRect FindScroll()
        {
            try
            {
                var w = CustomUIManager.Instance?.GetWindow(WindowId);
                if (w?.Rect == null) return null;
                // 三个页签各有一个滚动区，只认当前显示的那个
                var all = w.Rect.GetComponentsInChildren<UnityEngine.UI.ScrollRect>(true);
                foreach (var sr in all)
                    if (sr != null && sr.gameObject.activeInHierarchy) return sr;
                return all != null && all.Length > 0 ? all[0] : null;
            }
            catch { return null; }
        }

        /// <summary>
        /// 保存成功后把整个表单恢复默认。不重置的话，上一件的名字/图片/标签/化学字段会带进下一件，
        /// 连续保存就会造出一堆带着旧数据的东西（用户 2026-11-29 反馈）。
        /// </summary>
        static void ResetForm()
        {
            try
            {
                // 名称与身份
                _nameZh = ""; _nameEn = ""; _descZh = ""; _descEn = "";
                _sig = "";                 // Build() 会重新给默认署名
                _price = "50";
                _sellable = true; _lootable = false; _appraisable = false;
                _gridW = "2"; _gridH = "2";
                _typeIndex = Mathf.Max(0, _typeTags.IndexOf("MATERIAL"));   // 跟保存默认值一致，避免下拉显示和实际类型对不上
                _extraTags.Clear();

                // 形态与植物
                _kind = "item";
                _harvestNameEn = ""; _harvestNameZh = "";
                _harvestImage = ""; _growthImage = "";
                _harvestImageSmall = ""; _harvestImageLarge = "";
                _returnsSeeds = true;
                _innateRank.Clear();
                _hGridW = "1"; _hGridH = "2";
                _progress = "12"; _quantity = "3";
                _nutri = "250"; _nutriRange = "75"; _mineral = "30"; _water = "100"; _contam = "1.0";

                // 化学
                _blendable = false; _soluble = false;
                _liquid = ""; _volume = "4000"; _liquidIndex = -1;
                _contams.Clear(); _ctLiquid = ""; _ctShare = "0.1";
                _harvestExtraTags.Clear();

                // 成型机配方草稿 + 自定义流体草稿
                _finItem = ""; _finLiquid = ""; _finVolume = "2000"; _finDry = false;
                _liqNameZh = ""; _liqNameEn = ""; _liqColor = "9b4a3d";
                _liqLeth = "0"; _liqEuph = "0.2"; _liqBoil = "100";
                _liqCreateArmed = false; _liqDeleteArmed = null;

                // 磁带曲目
                _track = ""; _trackIds.Clear(); _trackLabels.Clear();

                // 反应规则草稿
                _ruleIn = ""; _ruleIn2 = ""; _ruleOut = ""; _ruleItem = "";
                _ruleMin = "0"; _ruleRatio = "0.2"; _ruleT1 = "60"; _ruleT2 = "90";
                _ruleYield = "0.6"; _ruleCount = "1"; _ruleConsume2 = true;

                // 外观
                _image = ""; _picTarget = 0; _fitIndex = 0;
                _imgX = 0f; _imgY = 0f; _imgScale = 1f; _imgScaleW = 0f; _imgScaleH = 0f;
                _images.Clear();

                // 窗口状态
                _pickedNpcs.Clear();
                _msg = "";
                _tabKey = "basic";
                _scrollV = -1f;
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] reset form failed: " + ex.Message); }
        }

        static int ParseInt(string s, int fallback)
        {
            int v;
            return int.TryParse(s, out v) ? v : fallback;
        }

        /// <summary>一个小缩略图，用来分辨「这张图属于哪个字段」。</summary>
        static void ShowThumb(CustomUIBuilder b, string fileName)
        {
            try
            {
                if (string.IsNullOrEmpty(fileName)) { b.AddLabel("  "); b.Last?.SetFixedWidth(56f); return; }
                var spr = MbfItems.LoadPreview(fileName);
                if (spr == null) { b.AddLabel("  "); b.Last?.SetFixedWidth(56f); return; }
                b.AddImage(spr, 52f, 52f);
            }
            catch { }
        }

        /// <summary>像 P 图一样摆图片：格子底纹 + 可拖动/滚轮缩放的图片层。</summary>
        static void BuildEditor(CustomUIBuilder b, int gw, int gh)
        {
            try
            {
                var preview = MbfItems.LoadPreview(_image);
                var grid = MbfItems.MakeGridSprite(gw, gh);
                if (grid == null) return;

                float boxW = 220f;
                float boxH = boxW * gh / Mathf.Max(1, gw);
                b.AddImage(grid, boxW, boxH, "ed_frame");
                var frameEl = b.Last;
                if (frameEl?.Rect == null) return;

                // 固定尺寸：被布局拉伸会让比例失真
                try
                {
                    frameEl.SetFixedWidth(boxW);
                    frameEl.SetPreferredSize(boxW, boxH);
                }
                catch { }

                // 关键：裁剪。否则图片超出框的部分会铺满整个屏幕
                try
                {
                    if (frameEl.Rect.GetComponent<UnityEngine.UI.RectMask2D>() == null)
                        frameEl.Rect.gameObject.AddComponent<UnityEngine.UI.RectMask2D>();
                }
                catch { }

                var go = new GameObject("MbfEditImage", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                var rt = go.transform as RectTransform;
                rt.SetParent(frameEl.Rect, false);
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);

                // frame 里有 LayoutGroup，不 ignore 的话图片会被当成一个子元素挤到很小
                var le = go.AddComponent<UnityEngine.UI.LayoutElement>();
                le.ignoreLayout = true;

                var img = go.GetComponent<UnityEngine.UI.Image>();
                img.sprite = preview;
                img.preserveAspect = false;   // 关掉：让 sizeDelta 就是真实显示尺寸，比例才记得准
                img.raycastTarget = true;

                var ed = go.AddComponent<MbfImageEditor>();
                ed.Setup(frameEl.Rect, rt, boxW, boxH);
                float sw0 = _imgScaleW <= 0f ? 1f : _imgScaleW;
                float sh0 = _imgScaleH <= 0f ? 1f : _imgScaleH;
                if (_imgScaleW <= 0f || _imgScaleH <= 0f)
                {
                    // 第一次：等比缩放到「铺满框」
                    var fs0 = frameEl.Rect.rect.size;
                    if (preview != null && preview.rect.width > 0f && fs0.x > 1f && fs0.y > 1f)
                    {
                        float ar = preview.rect.height / preview.rect.width;
                        sw0 = 1f;
                        sh0 = sw0 * ar * (fs0.x / fs0.y);
                        // 默认「铺满」：如果按宽度算高度不足，就把宽度放大到高度刚好填满（cover）
                        if (sh0 < 1f && sh0 > 0.0001f)
                        {
                            sh0 = 1f;
                            sw0 = sh0 / (ar * (fs0.x / fs0.y));
                        }
                    }
                }
                ed.Set(_imgX, _imgY, sw0, sh0);
                // 初始化也要写回静态字段，否则 debug 与保存都拿到 0
                _imgScaleW = sw0; _imgScaleH = sh0;
                _editor = ed;
                ed.Changed = () =>
                {
                    _imgX = ed.NormX; _imgY = ed.NormY;
                    _imgScaleW = ed.NormScaleW; _imgScaleH = ed.NormScaleH;
                    _imgScale = ed.NormScale;
                };
                _editor = ed;

                var drag = go.AddComponent<MbfImageDrag>();
                drag.Editor = ed;
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] editor build failed: " + ex.Message); }
        }

        /// <summary>液体下拉：直接读游戏的 `Liquid.Liquids`（36 种），不手写。</summary>
        static void BuildLiquidOptions()
        {
            _liquidIds = new List<string> { "" };
            _liquidLabels = new List<string> { MbfText.L("（无）", "(none)") };
            try
            {
                foreach (var l in Liquid.Liquids)
                {
                    if (l == null || string.IsNullOrEmpty(l.identifier)) continue;
                    _liquidIds.Add(l.identifier);
                    _liquidLabels.Add(string.IsNullOrEmpty(l.displayName) ? l.identifier : l.displayName);
                }
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] liquid list failed: " + ex.Message); }
            ModEntry.Log?.Log($"[MaoBingForge] liquids: {_liquidIds.Count - 1}");
        }

        static int LiquidIndex()
        {
            if (_liquidIds.Count == 0) BuildLiquidOptions();
            if (_liquidIndex < 0)
            {
                int i = 0;
                if (!string.IsNullOrEmpty(_liquid))
                {
                    int k = _liquidIds.IndexOf(_liquid);
                    if (k >= 0) i = k;
                }
                _liquidIndex = i;
            }
            return Mathf.Clamp(_liquidIndex, 0, Mathf.Max(0, _liquidIds.Count - 1));
        }

        static string LiquidId()
        {
            int i = LiquidIndex();
            return (i > 0 && i < _liquidIds.Count) ? _liquidIds[i] : "";
        }

        /// <summary>液体 id → 显示名（给规则列表用）。</summary>
        static string LiquidLabel(string id)
        {
            try
            {
                if (string.IsNullOrEmpty(id)) return "-";
                if (Liquid.LiquidDict.TryGetValue(id, out var l) && l != null && !string.IsNullOrEmpty(l.displayName)) return l.displayName;
            }
            catch { }
            return id;
        }

        /// <summary>自建物品 id → 显示名（没有就退回 id）。</summary>
        static string ItemLabel(string id)
        {
            try
            {
                var it = MbfItems.All.Find(x => x != null && x.id == id);
                if (it != null)
                {
                    if (!string.IsNullOrEmpty(it.nameZh)) return it.nameZh;
                    if (!string.IsNullOrEmpty(it.nameEn)) return it.nameEn;
                }
            }
            catch { }
            return id;
        }

        // 反应规则那几个输入（存字符串 id，避免下拉下标漂移）
        static string _ruleIn = "";
        static string _ruleIn2 = "";
        static string _ruleOut = "";
        static string _ruleItem = "";
        static string _ruleMin = "0";
        static string _ruleRatio = "0.2";
        static bool _ruleConsume2 = true;
        static string _ruleT1 = "60";
        static string _ruleT2 = "90";
        static string _ruleYield = "0.6";
        static string _ruleCount = "1";

        // 自定义流体
        static string _liqNameZh = "";
        static string _liqNameEn = "";
        static string _liqColor = "9b4a3d";
        static string _liqLeth = "0";
        static string _liqEuph = "0.2";
        static string _liqBoil = "100";
        static bool _liqCreateArmed;      // 创建要二次确认（严肃声明）
        static string _liqDeleteArmed;    // 删除要二次确认

        // 污染物草稿（保存时写进物品）
        static string _ctLiquid = "";
        static string _ctShare = "0.1";
        static readonly List<MbfItems.ChemContaminant> _contams = new List<MbfItems.ChemContaminant>();

        // 成型机配方（④）
        static string _finItem = "";
        static string _finLiquid = "";
        static string _finVolume = "2000";
        static bool _finDry;      // 默认不要求干燥（水这类易蒸发液体勾了会永远出不了货）

        // 磁带曲目
        static List<string> _trackIds = new List<string>();
        static List<string> _trackLabels = new List<string>();
        static string _track = "";

        /// <summary>曲目下拉：**默认只列自定义音乐**（★ 标记），原版曲目要勾「显示原版曲目」才出现。</summary>
        static void BuildTrackOptions()
        {
            _trackIds = new List<string>();
            _trackLabels = new List<string>();
            try
            {
                // 只列 Music 目录里的自定义曲目：原版曲目对自建磁带没意义（原版磁带游戏里已经有了）
                foreach (var id in MbfMusic.TrackIds)
                {
                    if (_trackIds.Contains(id)) continue;
                    _trackIds.Add(id);
                    _trackLabels.Add("★ " + MbfMusic.DisplayOf(id) + "（" + id + "）");
                }
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] track list failed: " + ex.Message); }

            if (_trackIds.Count == 0)
            {
                _trackIds.Add("");
                _trackLabels.Add(MbfText.L("（Music 文件夹里还没有音乐）", "(no music in the Music folder)"));
                _track = "";
                return;
            }

            // 选中项被移走（文件删了）→ 回到第一项，避免存一个不存在的 id
            if (!_trackIds.Contains(_track)) _track = _trackIds[0];
        }

        static List<string> _itemPickIds = new List<string>();
        static List<string> _itemPickLabels = new List<string>();

        /// <summary>「自定义物品」下拉：第一项「（无）」+ 全部自建物品。</summary>
        static void BuildItemPickOptions()
        {
            _itemPickIds = new List<string> { "" };
            _itemPickLabels = new List<string> { MbfText.L("（无）", "(none)") };
            try
            {
                foreach (var ci in MbfItems.All)
                {
                    if (ci == null || string.IsNullOrEmpty(ci.id)) continue;
                    _itemPickIds.Add(ci.id);
                    string show = string.IsNullOrEmpty(ci.nameZh) ? ci.id : ci.nameZh;
                    _itemPickLabels.Add($"{show} ({ci.id})");
                }
            }
            catch { }
        }

        static int IdxOf(List<string> list, string value)
        {
            if (list == null || list.Count == 0) return 0;
            int i = list.IndexOf(value ?? "");
            return i < 0 ? 0 : i;
        }

        static double ParseDouble(string s, double fallback)
        {
            double v;
            return double.TryParse(s, out v) ? v : fallback;
        }

        /// <summary>把「新建规则」那一排读成一条规则，写盘并立即生效。</summary>
        static void AddRule()
        {
            try
            {
                if (_liquidIds.Count == 0) BuildLiquidOptions();
                string inId = string.IsNullOrEmpty(_ruleIn) ? "" : _ruleIn;
                if (string.IsNullOrEmpty(inId))
                {
                    _msg = MbfText.L("先选「输入液体」", "Pick an input liquid first");
                    Open();
                    return;
                }

                double t1 = ParseDouble(_ruleT1, 60), t2 = ParseDouble(_ruleT2, 90);
                if (t2 <= t1)
                {
                    _msg = MbfText.L("温度区间反了：上限要大于下限", "Temperature window is inverted");
                    Open();
                    return;
                }

                string outL = string.IsNullOrEmpty(_ruleOut) ? "" : _ruleOut;
                string outI = string.IsNullOrEmpty(_ruleItem) ? "" : _ruleItem;
                if (string.IsNullOrEmpty(outL) && string.IsNullOrEmpty(outI))
                {
                    _msg = MbfText.L("产物得选一样：液体或物品", "Pick a product: liquid or item");
                    Open();
                    return;
                }

                var inputs = new System.Collections.Generic.List<MbfChem.ReactionInput>
                {
                    new MbfChem.ReactionInput { liquid = inId, min = Mathf.Max(0, ParseInt(_ruleMin, 0)) },
                };
                // 次输入：按「主料的倍数」消耗（原版就是成对按比例吃的）
                if (!string.IsNullOrEmpty(_ruleIn2) && _ruleIn2 != inId)
                {
                    inputs.Add(new MbfChem.ReactionInput
                    {
                        liquid = _ruleIn2,
                        min = 0,
                        ratioOf = inId,
                        ratio = Mathf.Max(0.0001f, (float)ParseDouble(_ruleRatio, 0.2)),
                        consume = _ruleConsume2,
                    });
                }

                var rule = new MbfChem.ReactionRule
                {
                    id = "mbf_user_" + DateTime.Now.ToString("HHmmss"),
                    note = "made in the item form",
                    inputs = inputs,
                    tempMin = t1,
                    tempMax = t2,
                    outLiquid = outL,
                    outYield = Mathf.Clamp((float)ParseDouble(_ruleYield, 1.0), 0f, 4f),
                    outItem = outI,
                    outItemCount = Mathf.Max(1, ParseInt(_ruleCount, 1)),
                };

                MbfChem.Rules.Add(rule);
                bool ok = MbfChem.SaveRules();
                _msg = ok ? MbfText.L("规则已保存（立即生效）", "Rule saved (active now)")
                          : MbfText.L("规则保存失败，请重试", "Saving failed - check the log");
                ModEntry.Log?.Log($"[MaoBingForge] rule added: {rule.id} {inId} {t1}~{t2} -> {outL}{(string.IsNullOrEmpty(outI) ? "" : "/" + outI)}");
                Open();
            }
            catch (Exception ex)
            {
                _msg = "add rule failed: " + ex.Message;
                ModEntry.Log?.Warning("[MaoBingForge] add rule failed: " + ex.Message);
                Open();
            }
        }

        /// <summary>尚未创建时先把 id 算出来，给「确认创建」按钮显示。</summary>
        static string PendingLiquidId()
        {
            string en = Sanitize(_liqNameEn);
            return string.IsNullOrEmpty(en) ? "mbf_?" : ("mbf_" + en);
        }

        /// <summary>确认删除一条自定义流体（只从配置移除，重启后彻底消失）。</summary>
        static void DoDeleteLiquid(string id)
        {
            try
            {
                bool ok = MbfChem.RemoveLiquid(id);
                _liqDeleteArmed = null;
                if (string.Equals(_ruleIn, id, StringComparison.OrdinalIgnoreCase)) _ruleIn = "";
                if (string.Equals(_ruleIn2, id, StringComparison.OrdinalIgnoreCase)) _ruleIn2 = "";
                if (string.Equals(_ruleOut, id, StringComparison.OrdinalIgnoreCase)) _ruleOut = "";
                _liquidIds.Clear();
                _liquidIndex = -1;
                BuildLiquidOptions();
                _msg = ok ? MbfText.L("已从配置移除；本次游戏内仍然存在，重启后彻底消失",
                                      "Removed from the config; still in memory this session, gone after restart")
                          : MbfText.L("删除失败，请重试", "Delete failed - check the log");
                Open();
            }
            catch (Exception ex)
            {
                _msg = "delete liquid failed: " + ex.Message;
                ModEntry.Log?.Warning("[MaoBingForge] delete liquid failed: " + ex.Message);
                Open();
            }
        }

        /// <summary>创建一条自定义流体：立刻注册进游戏液体表 + 写盘。</summary>
        static void AddLiquid()
        {
            try
            {
                string en = Sanitize(_liqNameEn);
                if (string.IsNullOrEmpty(en))
                {
                    _msg = MbfText.L("流体英文名必填（用来生成 id）", "English name is required (it becomes the id)");
                    Open();
                    return;
                }
                string id = "mbf_" + en;
                if (MbfChem.Liquids.Exists(x => x != null && x.id == id))
                {
                    _msg = MbfText.L("这个流体 id 已存在", "This liquid id already exists");
                    Open();
                    return;
                }

                var def = MbfChem.AddLiquid(id, _liqNameZh, _liqNameEn, _liqColor,
                                            (float)ParseDouble(_liqLeth, 0),
                                            (float)ParseDouble(_liqEuph, 0),
                                            ParseDouble(_liqBoil, 100));
                if (def == null)
                {
                    _msg = MbfText.L("创建失败，请重试", "Create failed - check the log");
                    Open();
                    return;
                }

                // 下拉缓存要丢：新流体得立刻出现在清单里
                _liquidIds.Clear();
                _liquidIndex = -1;
                BuildLiquidOptions();
                if (string.IsNullOrEmpty(_ruleOut)) _ruleOut = id;

                _msg = MbfText.L("流体已创建：" + id, "Liquid created: " + id);
                ModEntry.Log?.Log($"[MaoBingForge] liquid added by form: {id}");
                Open();
            }
            catch (Exception ex)
            {
                _msg = "add liquid failed: " + ex.Message;
                ModEntry.Log?.Warning("[MaoBingForge] add liquid failed: " + ex.Message);
                Open();
            }
        }

        /// <summary>色板（点一下就把 `_liqColor` 设成它）。</summary>
        static readonly string[] PaletteHex =
        {
            "9b4a3d", "b06ad0", "e0c060", "67aaa5", "c05050", "4a7ac0", "6ac06a", "c0b04a",
            "8a8a8a", "e8e8e8", "3a3a3a", "5a2a6a", "d07a3a", "3aa08a", "a04ac0", "202020",
        };

        static Color HexColor(string hex)
        {
            try { return MetaHelper.HexToColor(hex, 1f); }
            catch { return Color.white; }
        }

        /// <summary>这条液体是不是「易蒸发」（水/酒精…）。易蒸发的液体在容器里必然算「湿」。</summary>
        static bool LiquidEvaporative(string id)
        {
            try
            {
                if (string.IsNullOrEmpty(id)) return false;
                return Liquid.LiquidDict.TryGetValue(id, out var l) && l != null && l.isEvaporative;
            }
            catch { return false; }
        }

        /// <summary>给一块面板加淡淡的底色，让「①属性 / ②反应 / ③流体」三块看着是分开的。</summary>
        static void AddCardBg(CustomUIElement el, Color color)
        {
            try
            {
                if (el?.Rect != null) MbfWindow.AddPanelBackground(el.Rect, color);
            }
            catch { }
        }

        static void BuildTypeOptions()
        {
            _typeTags = MbfItemTypes.AllTags();
            _typeLabels = new List<string>();
            foreach (var t in _typeTags) _typeLabels.Add(MbfItemTypes.TagLabel(t));

            // 默认别落在 ACCESS_CARD 这种奇怪的类型上；优先「材料」，其次第一个
            if (_typeIndex < 0)
            {
                int i = _typeTags.IndexOf("MATERIAL");
                _typeIndex = i >= 0 ? i : 0;
            }
            _typeIndex = Mathf.Clamp(_typeIndex, 0, Mathf.Max(0, _typeTags.Count - 1));
        }

        /// <summary>果实的标签下标：玩家没动过就默认 CHEMICAL_SUPPLIES（跟以前一样）。</summary>
        static int HarvestTypeIndex()
        {
            if (_typeTags.Count == 0) BuildTypeOptions();
            if (_harvestTypeIndex < 0)
            {
                int def = _typeTags.IndexOf("CHEMICAL_SUPPLIES");
                _harvestTypeIndex = def >= 0 ? def : 0;
            }
            return Mathf.Clamp(_harvestTypeIndex, 0, Mathf.Max(0, _typeTags.Count - 1));
        }

        static string HarvestTypeTag()
        {
            int i = HarvestTypeIndex();
            return (i >= 0 && i < _typeTags.Count) ? _typeTags[i] : "CHEMICAL_SUPPLIES";
        }

        static string DefaultSignature() => "mbf";

        static string Sanitize(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            var sb = new System.Text.StringBuilder();
            foreach (char c in raw.ToLowerInvariant())
            {
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')) sb.Append(c);
            }
            return sb.Length > 0 ? sb.ToString() : "";
        }

        /// <summary>ID 只由**英文名**生成（中文名只用于显示，不能进 id）。</summary>
        static string ItemName() => Sanitize(_nameEn);

        /// <summary>
        /// 拼 ID：`mbf_&lt;署名&gt;_&lt;名字&gt;`，署名是 `mbf` 或空时不重复前缀（避免 mbf_mbf_xxx）。
        /// 种子的果实也必须走这里——以前果实是手拼 `"mbf_" + 英文名`，
        /// 于是 `mbf_berry_harvest` 被「署名过滤器」按 `mbf_&lt;署名&gt;_&lt;名字&gt;` 解析成了**署名 berry**，
        /// 也就是「果实的署名被认成种子名字」（2026-11-29 玩家 反馈）。
        /// </summary>
        static string MakeId(string sig, string name)
        {
            string s = Sanitize(sig), n = Sanitize(name);
            if (string.IsNullOrEmpty(n)) return "";
            return (string.IsNullOrEmpty(s) || s == "mbf") ? ("mbf_" + n) : ("mbf_" + s + "_" + n);
        }

        internal static string FinalId()
        {
            string id = MakeId(_sig, _nameEn);
            return string.IsNullOrEmpty(id) ? MbfText.L("（先填名字）", "(enter a name)") : id;
        }

        static void Save()
        {
            try
            {
                string id = FinalId();
                if (string.IsNullOrEmpty(Sanitize(_nameEn)))
                {
                    _msg = MbfText.L("英文名必填——ID 由它生成", "English name is required - the id comes from it");
                    Open();
                    return;
                }
                if (!id.StartsWith("mbf_", StringComparison.Ordinal) || id.Contains("（"))
                {
                    _msg = MbfText.L("名字里要有英文字母或数字", "Name needs ascii letters/digits");
                    Open();
                    return;
                }
                if (MbfItems.Exists(id))
                {
                    _msg = MbfText.L("这个 ID 已存在，换个名字", "This ID already exists");
                    Open();
                    return;
                }
                if (string.IsNullOrEmpty(_image))
                {
                    _msg = MbfText.L("先选一张图片", "Pick an image first");
                    Open();
                    return;
                }

                long price = 10;
                long.TryParse(_price, out price);
                price = Math.Max(0, Math.Min(price, 100000));
                int gw = 1, gh = 1;
                int.TryParse(_gridW, out gw);
                int.TryParse(_gridH, out gh);

                var it = new MbfItems.CustomItem
                {
                    id = id,
                    sig = string.IsNullOrEmpty(Sanitize(_sig)) ? "mbf" : Sanitize(_sig),   // 留空 = 默认署名 mbf（壁上归「未署名」）
                    nameZh = string.IsNullOrEmpty(_nameZh) ? id : _nameZh,
                    nameEn = _nameEn,
                    descZh = _descZh,
                    descEn = _descEn,
                    image = "ItemImages/" + _image,
                    gridW = _kind == "seed" ? 1 : Mathf.Clamp(gw, 1, 8),   // 种子固定 1×1
                    gridH = _kind == "seed" ? 1 : Mathf.Clamp(gh, 1, 8),
                    price = price,
                    sellable = _sellable,
                    lootable = _lootable,
                    appraisable = _appraisable,
                    type = (_typeIndex >= 0 && _typeIndex < _typeTags.Count) ? _typeTags[_typeIndex] : "MATERIAL",
                    extraTags = new System.Collections.Generic.List<string>(_extraTags),
                    fit = _fitIndex == 1 ? "stretch" : (_fitIndex == 2 ? "axis" : "keep"),
                    imgX = _imgX,
                    imgY = _imgY,
                    imgScale = _imgScale <= 0f ? 1f : _imgScale,
                    imgScaleW = _imgScaleW <= 0f ? 1f : _imgScaleW,
                    imgScaleH = _imgScaleH <= 0f ? 1f : _imgScaleH,
                    kind = _kind,
                    track = _kind == "cassette" ? (_track ?? "") : null,
                    // 化学（化学页）：可搅拌 / 可溶解 / 携带液体；果实强制可搅拌
                    blendable = _blendable || _kind == "harvest",
                    soluble = _soluble,
                    liquid = LiquidId(),
                    volumeUL = Mathf.Clamp(ParseInt(_volume, 0), 0, 100000),
                    contaminants = new System.Collections.Generic.List<MbfItems.ChemContaminant>(_contams),
                };

                // 植物字段
                if (_kind == "seed")
                {
                    int p = 12, q = 3;
                    int.TryParse(_progress, out p); int.TryParse(_quantity, out q);
                    it.growthProgress = Mathf.Clamp(p, 1, 999);
                    it.harvestQuantity = Mathf.Clamp(q, 1, 50);
                    it.returnsSeeds = _returnsSeeds;
                    it.nutriLevel = Mathf.Clamp(ParseInt(_nutri, 250), 0, 10000);
                    it.nutriRange = Mathf.Clamp(ParseInt(_nutriRange, 75), 0, 10000);
                    it.mineralUse = Mathf.Clamp(ParseInt(_mineral, 30), 1, 9999);
                    it.waterUse = Mathf.Clamp(ParseInt(_water, 100), 1, 99999);
                    it.contaminant = Mathf.Clamp(float.TryParse(_contam, out var cf) ? cf : 1f, 0.01f, 100f);
                    it.innate = new System.Collections.Generic.List<string>();
                    foreach (var kv in _innateRank) it.innate.Add(kv.Key + ":" + kv.Value);

                    // ② 自动建果实（一次性做完，按顺序）
                    string hEn = Sanitize(_harvestNameEn);
                    if (string.IsNullOrEmpty(hEn)) hEn = Sanitize(_nameEn) + "_harvest";
                    string hId = MakeId(_sig, hEn);   // 跟种子同一套「mbf_署名_名字」，署名不会被错认
                    if (string.IsNullOrEmpty(hId)) hId = "mbf_" + hEn;
                    if (MbfItems.Exists(hId)) hId = hId + "_2";

                    string hImg = string.IsNullOrEmpty(_harvestImage) ? _image : _harvestImage.Trim();
                    var harvest = new MbfItems.CustomItem
                    {
                        id = hId,
                        sig = Sanitize(_sig),
                        nameZh = string.IsNullOrEmpty(_harvestNameZh) ? ((string.IsNullOrEmpty(_nameZh) ? _nameEn : _nameZh) + "果实") : _harvestNameZh,
                        nameEn = hEn,
                        descZh = _descZh, descEn = _descEn,
                        image = "ItemImages/" + hImg,
                        gridW = Mathf.Clamp(ParseInt(_hGridW, 1), 1, 8),
                        gridH = Mathf.Clamp(ParseInt(_hGridH, 2), 1, 8),
                        price = price,
                        type = HarvestTypeTag(),
                        extraTags = new System.Collections.Generic.List<string>(_harvestExtraTags),
                        fit = "keep",
                        imgScale = 1f, imgScaleW = 1f, imgScaleH = 1f,
                        kind = "harvest",
                        blendable = true,             // 果实天生可搅拌（原版浆料链路）
                        soluble = _soluble,
                        liquid = LiquidId(),          // 携带液体：化学页里设
                        volumeUL = Mathf.Clamp(ParseInt(_volume, 0), 0, 100000),
                        contaminants = new System.Collections.Generic.List<MbfItems.ChemContaminant>(_contams),
                    };
                    MbfItems.All.Add(harvest);
                    it.harvestId = hId;
                    it.growthImage = string.IsNullOrEmpty(_growthImage) ? hImg : _growthImage.Trim();

                    // 小 / 大档（只在玩家给了图时才生成，否则不分档）
                    if (!string.IsNullOrEmpty(_harvestImageSmall))
                    {
                        string smallId = hId + "_small";
                        if (MbfItems.Exists(smallId)) smallId = smallId + "_2";
                        MbfItems.All.Add(new MbfItems.CustomItem
                        {
                            id = smallId, sig = Sanitize(_sig),
                            nameZh = harvest.nameZh + "（小型）",
                            nameEn = hEn + "_small",
                            descZh = _descZh, descEn = _descEn,
                            image = "ItemImages/" + _harvestImageSmall.Trim(),
                            gridW = 1, gridH = 1, price = price, type = HarvestTypeTag(),
                            extraTags = new System.Collections.Generic.List<string>(_harvestExtraTags),
                            fit = "keep", imgScale = 1f, imgScaleW = 1f, imgScaleH = 1f,
                            kind = "harvest",
                            blendable = true, soluble = _soluble,
                            liquid = LiquidId(), volumeUL = Mathf.Clamp(ParseInt(_volume, 0), 0, 100000),
                            contaminants = new System.Collections.Generic.List<MbfItems.ChemContaminant>(_contams),
                        });
                        it.harvestIdSmall = smallId;
                    }
                    if (!string.IsNullOrEmpty(_harvestImageLarge))
                    {
                        string largeId = hId + "_large";
                        if (MbfItems.Exists(largeId)) largeId = largeId + "_2";
                        MbfItems.All.Add(new MbfItems.CustomItem
                        {
                            id = largeId, sig = Sanitize(_sig),
                            nameZh = harvest.nameZh + "（巨大）",
                            nameEn = hEn + "_large",
                            descZh = _descZh, descEn = _descEn,
                            image = "ItemImages/" + _harvestImageLarge.Trim(),
                            gridW = 2, gridH = 2, price = price * 2, type = HarvestTypeTag(),
                            extraTags = new System.Collections.Generic.List<string>(_harvestExtraTags),
                            fit = "keep", imgScale = 1f, imgScaleW = 1f, imgScaleH = 1f,
                            kind = "harvest",
                            blendable = true, soluble = _soluble,
                            liquid = LiquidId(), volumeUL = Mathf.Clamp(ParseInt(_volume, 0), 0, 100000),
                            contaminants = new System.Collections.Generic.List<MbfItems.ChemContaminant>(_contams),
                        });
                        it.harvestIdLarge = largeId;
                    }
                }
                else if (_kind == "harvest")
                {
                    it.liquid = (_liquid ?? "").Trim();
                    int vv = 0; int.TryParse(_volume, out vv);
                    it.volumeUL = Mathf.Clamp(vv, 0, 100000);
                }

                MbfItems.All.Add(it);
                MbfItems.Save();
                // 新造的植物（种子/果实）立刻注册，不用等重启
                try { MbfPlants.RegisterDefinitions(); } catch { }
                try { MbfItems.RegisterToExisting(); } catch { }
                try { MbfPlants.RegisterGrowthSprites(); } catch { }
                foreach (var npcId in _pickedNpcs) MbfNpcSales.Bind(npcId, id);
                _pickedNpcs.Clear();
                _contams.Clear();   // 污染物草稿清掉，别带进下一件
                ModEntry.Log?.Log($"[MaoBingForge] item saved: {id}");
                // 保存成功 → 表单恢复默认：否则在化学线里连点保存会把上一次的字段带进下一件
                ResetForm();
                CustomUIManager.Instance?.CloseWindow(WindowId);
            }
            catch (Exception ex)
            {
                _msg = "save failed: " + ex.Message;
                ModEntry.Log?.Warning("[MaoBingForge] save item failed: " + ex.Message);
                Open();
            }
        }
    }
}

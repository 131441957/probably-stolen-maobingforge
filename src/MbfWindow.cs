using System;
using System.Collections.Generic;
using UnityEngine;

namespace MaoBingForge
{
    /// <summary>
    /// 物品墙：顶栏搜索 + 来源下拉，中间一次铺满（图标逐帧补），右侧详情。
    /// 点图即选中（图标压暗作提示）。
    /// </summary>
    internal static class MbfWindow
    {
        internal const string WindowId = "maobingforge_main";

        // 窗口尺寸档：0 小 / 1 中 / 2 大 / 3 自定义（拖右下角手柄后自动进入）
        static int SizeLevel
        {
            get { try { return Mathf.Clamp(PlayerPrefs.GetInt("MaoBingForge.size", 1), 0, 3); } catch { return 1; } }
            set { try { PlayerPrefs.SetInt("MaoBingForge.size", Mathf.Clamp(value, 0, 3)); PlayerPrefs.Save(); } catch { } }
        }

        internal static void StoreCustomSize(float w, float h)
        {
            try
            {
                PlayerPrefs.SetFloat("MaoBingForge.sizeW", Mathf.Clamp(w, 700f, 2200f));
                PlayerPrefs.SetFloat("MaoBingForge.sizeH", Mathf.Clamp(h, 460f, 1400f));
                PlayerPrefs.SetInt("MaoBingForge.size", 3);
                PlayerPrefs.Save();
            }
            catch { }
        }

        /// <summary>兜底：把窗口强行夹进 Canvas 可视区（分辨率/缩放异常时也不至于溢出屏幕）。</summary>
        internal static string LastLayout = "";

        /// <summary>
        /// 在窗口最底层铺一层几乎透明的 Image 并开启 raycastTarget。
        /// 否则窗口空白处的点击会穿到游戏场景（点到容器会弹原版界面）。
        /// </summary>
        /// <summary>给面板铺一层纯色背景（面板默认没有 sprite，SetImageColor 改不出任何效果）。</summary>
        internal static void AddPanelBackground(RectTransform panel, Color color)
        {
            try
            {
                if (panel == null) return;
                if (panel.Find("MbfBg") != null) return;

                var go = new GameObject("MbfBg", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                var rt = go.transform as RectTransform;
                rt.SetParent(panel, false);
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
                rt.SetAsFirstSibling();

                // 关键：不参与布局，否则会被 LayoutGroup 当成一格内容把面板撑乱
                var le = go.AddComponent<UnityEngine.UI.LayoutElement>();
                le.ignoreLayout = true;

                var img = go.GetComponent<UnityEngine.UI.Image>();
                img.color = color;
                img.raycastTarget = false;   // 不吃点击
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] panel bg failed: " + ex.Message); }
        }

        static void AddClickBlocker()
        {
            try
            {
                var w = CustomUIManager.Instance?.GetWindow(WindowId);
                if (w?.Rect == null) return;
                if (w.Rect.Find("MbfBlocker") != null) return;

                var go = new GameObject("MbfBlocker", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                var rt = go.transform as RectTransform;
                rt.SetParent(w.Rect, false);
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
                rt.SetAsFirstSibling();

                var img = go.GetComponent<UnityEngine.UI.Image>();
                img.color = new Color(0f, 0f, 0f, 0.004f);   // 肉眼看不见，但能吃掉射线
                img.raycastTarget = true;
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] click blocker failed: " + ex.Message); }
        }

        static void ApplyBarOffset()
        {
            try
            {
                float dx = BarOffset;
                if (Mathf.Approximately(dx, 0f)) return;
                var w = CustomUIManager.Instance?.GetWindow(WindowId);
                if (w?.Rect == null) return;

                foreach (var sr in w.Rect.GetComponentsInChildren<UnityEngine.UI.ScrollRect>(true))
                {
                    if (sr == null || !sr.vertical) continue;
                    var bar = sr.verticalScrollbar;
                    if (bar == null) continue;
                    var rt = bar.transform as RectTransform;
                    if (rt == null) continue;
                    var p = rt.anchoredPosition;
                    rt.anchoredPosition = new Vector2(p.x + dx, p.y);
                }
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] bar offset failed: " + ex.Message); }
        }

        static void ClampToCanvas()
        {
            try
            {
                var ui = CustomUIManager.Instance;
                var w = ui?.GetWindow(WindowId);
                if (w?.Rect == null) return;

                var units = ScreenUnits();
                float maxW = units.x - 60f;
                float maxH = units.y - 60f;
                var cur = w.Rect.rect.size;
                LastLayout = $"units={units.x:0}x{units.y:0} screen={Screen.width}x{Screen.height} win={cur.x:0}x{cur.y:0}";

                // 只记录，不改尺寸——之前这里会把窗口夹小，导致「尺寸」按钮看起来无效

                // 位置也要夹：窗口比屏幕小时，Center() 不生效会把窗推到屏幕外
                var pos = w.Rect.anchoredPosition;
                float limX = Mathf.Max(0f, units.x * 0.5f - cur.x * 0.5f - 10f);
                float limY = Mathf.Max(0f, units.y * 0.5f - cur.y * 0.5f - 10f);
                float cx = Mathf.Clamp(pos.x, -limX, limX);
                float cy = Mathf.Clamp(pos.y, -limY, limY);
                if (!Mathf.Approximately(cx, pos.x) || !Mathf.Approximately(cy, pos.y))
                {
                    w.Rect.anchoredPosition = new Vector2(cx, cy);
                    ModEntry.Log?.Log($"[MaoBingForge] window moved into view: ({pos.x:0},{pos.y:0}) -> ({cx:0},{cy:0})");
                }
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] clamp failed: " + ex.Message); }
        }

        static string SizeLabelShort()
        {
            switch (SizeLevel)
            {
                case 0: return MbfText.L("尺寸 S", "S");
                case 2: return MbfText.L("尺寸 L", "L");
                case 3: return MbfText.L("自定义", "Custom");
                default: return MbfText.L("尺寸 M", "M");
            }
        }

        static string SizeLabel()
        {
            switch (SizeLevel)
            {
                case 0: return MbfText.L("尺寸：小", "Size: S");
                case 2: return MbfText.L("尺寸：大", "Size: L");
                case 3: return MbfText.L("尺寸：自定义", "Size: Custom");
                default: return MbfText.L("尺寸：中", "Size: M");
            }
        }

        /// <summary>
        /// 可用区域：UI 的尺寸单位是 Canvas 的参考分辨率单位，不是 Screen.width 像素。
        /// 高分屏下用像素值会把窗口算成两倍大（这正是「铺满后被切掉」的原因）。
        /// </summary>
        static Vector2 ScreenUnits()
        {
            try
            {
                var canvas = OwnCanvas();
                if (canvas != null)
                {
                    // 高分辨率下 CanvasScaler 会把参考单位放大到像素；SetSize 用的是参考单位
                    var scaler = canvas.GetComponent<UnityEngine.UI.CanvasScaler>();
                    if (scaler != null)
                    {
                        var r = scaler.referenceResolution;
                        if (r.x > 1f && r.y > 1f) return r;
                    }
                    var rt = canvas.transform as RectTransform;
                    if (rt != null && rt.rect.width > 1f && rt.rect.height > 1f)
                        return new Vector2(rt.rect.width, rt.rect.height);
                }
            }
            catch { }
            return new Vector2(Screen.width, Screen.height);
        }

        /// <summary>
        /// 取"我们自己窗口所在的 Canvas"。原版容器界面有独立 Canvas，
        /// 之前用 FindObjectOfType 抓到它 → units 变得很小 → 窗口被夹成小尺寸且再也调不回来。
        /// </summary>
        static Canvas OwnCanvas()
        {
            try
            {
                var w = CustomUIManager.Instance?.GetWindow(WindowId);
                if (w?.Rect != null)
                {
                    var c = w.Rect.GetComponentInParent<Canvas>();
                    if (c != null) return c;
                }

                // 退化：在所有根 Canvas 里挑面积最大的（通常是主 UI）
                Canvas best = null;
                float bestArea = 0f;
                foreach (var c in UnityEngine.Object.FindObjectsOfType<Canvas>())
                {
                    if (c == null) continue;
                    var rt = c.transform as RectTransform;
                    if (rt == null) continue;
                    float area = rt.rect.width * rt.rect.height;
                    if (area > bestArea) { bestArea = area; best = c; }
                }
                return best;
            }
            catch { return null; }
        }

        static Vector2 WindowSize()
        {
            var units = ScreenUnits();
            Vector2 wanted;
            switch (SizeLevel)
            {
                case 0: wanted = new Vector2(1000f, 640f); break;
                case 2: wanted = new Vector2(1520f, 900f); break;
                case 3:
                    wanted = new Vector2(
                        PlayerPrefs.GetFloat("MaoBingForge.sizeW", 1240f),
                        PlayerPrefs.GetFloat("MaoBingForge.sizeH", 760f));
                    break;
                default: wanted = new Vector2(1240f, 760f); break;
            }
            // 任何档位都不许超出可用区域
            wanted.x = Mathf.Min(wanted.x, units.x - 80f);
            wanted.y = Mathf.Min(wanted.y, units.y - 80f);
            return new Vector2(Mathf.Max(640f, wanted.x), Mathf.Max(420f, wanted.y));
        }

        static string _search = "";
        static string _selectedId;
        static string _sourceFilter;          // null = 全部
        static string _typeFilter;            // 物品类型 tag，null = 全部
        static string _catFilter;             // 原版类目，null = 全部
        static string _sigFilter;             // 自建物品的署名，null = 全部
        static string _i18nMsg;               // 翻译模板导出结果（底栏显示）
        static bool _onlyBanned;              // 只看已禁用
        static float CellW = 164f, CellH = 174f;   // 格子尺寸（按窗口宽度算）
        static float IconSize = 96f;               // 图标边长（跟格子宽联动）
        static int _pageSize = 60;               // 每页格子数 = 列 × 行（按窗口算）
        const int PageSize = 60;                 // 兼容旧引用（勿直接用）
        internal static int _page;               // 当前页（0 起）

        internal static int PageCount
        {
            get
            {
                int n = Visible?.Count ?? 0;
                return Mathf.Max(1, (n + _pageSize - 1) / _pageSize);
            }
        }

        internal static float IconSizePx => IconSize;

        /// <summary>滚动条左右偏移（分辨率不同，滚动条位置要能挪）。</summary>
        internal static float BarOffset
        {
            get { try { return PlayerPrefs.GetFloat("MaoBingForge.barX", 0f); } catch { return 0f; } }
            set { try { PlayerPrefs.SetFloat("MaoBingForge.barX", Mathf.Clamp(value, -120f, 120f)); PlayerPrefs.Save(); } catch { } }
        }
        static List<string> _sourceOptions = new List<string>();
        static List<string> _typeOptions = new List<string>();
        static List<string> _typeTags = new List<string>();      // 与 _typeOptions 一一对应（index 0 = null）
        static List<string> _catTags = new List<string>();
        static List<string> _catOptions = new List<string>();
        static List<string> _sigOptions = new List<string>();
        static List<string> _sigValues = new List<string>();   // 与 _sigOptions 一一对应（index 0 = null）

        static string _visibleSig;
        static List<MbfRegistry.Entry> _visibleCache;
        internal static List<MbfRegistry.Entry> Visible = new List<MbfRegistry.Entry>();
        internal static readonly Queue<(string itemId, string elementId)> IconQueue = new Queue<(string, string)>();

        static bool PinyinOn
        {
            get { try { return PlayerPrefs.GetInt("MaoBingForge.pinyin", 1) == 1; } catch { return true; } }
            set { try { PlayerPrefs.SetInt("MaoBingForge.pinyin", value ? 1 : 0); PlayerPrefs.Save(); } catch { } }
        }

        internal static void Toggle()
        {
            try
            {
                var ui = CustomUIManager.Instance;
                if (ui == null) return;
                if (ui.IsOpen(WindowId)) { CloseWindowNow(ui); return; }
                RequestOpen();
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] toggle failed: " + ex.Message); }
        }

        /// <summary>窗口当前是否打开（prefetch 与图标队列都要看这个，关掉就别干活）。</summary>
        static bool _wasOpen;
        internal static void EdgeCheck()
        {
            try
            {
                bool now = IsOpen;
                if (_wasOpen && !now) OnClosed();
                _wasOpen = now;
            }
            catch { }
        }

        internal static bool IsOpen
        {
            get
            {
                try
                {
                    var ui = CustomUIManager.Instance;
                    return ui != null && ui.IsOpen(WindowId);
                }
                catch { return false; }
            }
        }

        /// <summary>关闭窗口：顺手把贴图缓存清掉，并把 Resources.UnloadUnusedAssets 推到下一帧之后。</summary>
        internal static void CloseWindowNow(CustomUIManager ui)
        {
            try { ui.CloseWindow(WindowId); } catch { }
            IconQueue.Clear();
            AfterClose();
        }

        /// <summary>不管窗口是被 F9、被 ✕ 还是被 ESC 关掉，最终都从这里收尾。</summary>
        internal static void OnClosed()
        {
            if (_closedOnce) return;
            _closedOnce = true;
            AfterClose();
        }

        static bool _closedOnce;

        static void AfterClose()
        {
            try { MbfItems.ClearFittedSprites(); } catch { }
            try { MbfItems.ClearPreviewSprites(); } catch { }
            try { MbfItems.TrimIconCache(160); } catch { }
            _unloadAt = Time.frameCount + 2;      // 不在 UI 回调里做重活
            DiagClose();
        }

        static int _unloadAt = -1;

        // ── 掉帧诊断（临时）：关闭后 3 秒内采样 fps / GC 堆 / 窗口对象是否还活着 ──
        static int _diagUntilFrame = -1;
        static int _diagNextFrame = -1;
        static int _diagSamples;

        internal static void DiagClose()
        {
            _diagUntilFrame = Time.frameCount + 180;
            _diagNextFrame = Time.frameCount + 10;
            _diagSamples = 0;
            string alive = "?";
            try
            {
                var ui = CustomUIManager.Instance;
                var w = ui != null ? ui.GetWindow(WindowId) : null;
                alive = w == null ? "null" : ("exists:" + w.GetType().Name);
            }
            catch (Exception ex) { alive = "err:" + ex.Message; }
            ModEntry.Log?.Log($"[MaoBingForge] diag close: window={alive} heap={GC.GetTotalMemory(false) / 1048576}MB");
        }

        static int _baseFrame0;
        internal static void DiagBaseline()
        {
            try { _baseFrame0 = Time.frameCount; _baseTime0 = Time.realtimeSinceStartup; } catch { }
        }

        static float _baseTime0;
        internal static void DiagBaseTick()
        {
            if (_baseFrame0 <= 0) return;
            int n = Time.frameCount - _baseFrame0;
            if (n < 120) return;
            float s = Mathf.Max(0.001f, Time.realtimeSinceStartup - _baseTime0);
            _baseFrame0 = 0;
            bool focused = true; try { focused = Application.isFocused; } catch { }
            ModEntry.Log?.Log($"[MaoBingForge] diag baseline: {n} frames = {n / s:0} fps | focused={focused}");
        }

        static long _diagHeap0;
        static int _diagGc0;
        static int _diagFrame0;
        static float _diagTime0;

        /// <summary>每帧调：统计 180 帧内的分配量与 GC 次数，用来区分「谁在分配」和「堆太大扫得慢」。</summary>
        internal static void DiagTick()
        {
            if (_diagUntilFrame < 0) return;

            if (_diagFrame0 == 0)
            {
                _diagFrame0 = Time.frameCount;
                _diagHeap0 = GC.GetTotalMemory(false);
                _diagGc0 = GC.CollectionCount(0);
                _diagTime0 = Time.realtimeSinceStartup;
                return;
            }

            int frames = Time.frameCount - _diagFrame0;
            if (frames < 180) return;

            float secs = Mathf.Max(0.001f, Time.realtimeSinceStartup - _diagTime0);
            long alloc = GC.GetTotalMemory(false) - _diagHeap0;
            int gc = GC.CollectionCount(0) - _diagGc0;
            _diagUntilFrame = -1;
            _diagFrame0 = 0;
            bool focused = true;
            try { focused = Application.isFocused; } catch { }
            int tgt = -1; try { tgt = Application.targetFrameRate; } catch { }
            int vs = -1; try { vs = QualitySettings.vSyncCount; } catch { }
            ModEntry.Log?.Log($"[MaoBingForge] diag summary: {frames} frame(s) in {secs:0.00}s = {frames / secs:0} fps | focused={focused} targetFrameRate={tgt} vSync={vs} | alloc {alloc / 1024}KB | GC0 x{gc} | heap={GC.GetTotalMemory(false) / 1048576}MB");
        }

        static int _pendingFrame = -1;

        /// <summary>下一帧再重建窗口：避免在按钮回调里同步销毁窗口导致点击穿透到游戏。</summary>
        internal static void RequestOpen()
        {
            _pendingFrame = Time.frameCount + 1;
        }

        /// <summary>由 MbfGridPump 每帧调用。</summary>
        internal static void TickPending()
        {
            // 关闭窗口两帧后统一释放一次未引用资源（贴图缓存已清，这时 Unload 才真的有用）
            if (_unloadAt >= 0 && Time.frameCount >= _unloadAt)
            {
                _unloadAt = -1;
                try { Resources.UnloadUnusedAssets(); } catch { }
            }

            if (_pendingFrame < 0 || Time.frameCount < _pendingFrame) return;
            _pendingFrame = -1;
            Open();
        }

        internal static void Open()
        {
            try
            {
                var ui = CustomUIManager.Instance;
                if (ui == null) { ModEntry.Log?.Warning("[MaoBingForge] CustomUIManager missing"); return; }
                ui.CloseWindow(WindowId);
                IconQueue.Clear();

                _closedOnce = false;            // 新一轮打开：允许再次收尾
                DiagBaseline();
                float _openT0 = Time.realtimeSinceStartup;
                MbfItems.TryRegisterLazy();     // 自建物品还没注册成功就再试一次

                var all = MbfRegistry.All;
                if (all.Count == 0) { MbfRegistry.Refresh(); all = MbfRegistry.All; }

                // 来源选项：None + 原版 + 各 mod
                _sourceOptions = new List<string> { MbfText.L("全部来源", "All sources") };
                var set = new HashSet<string>();
                var mods = new List<string>();
                foreach (var e in all)
                {
                    string s = string.IsNullOrEmpty(e.source) ? "原版" : e.source;
                    if (set.Add(s)) mods.Add(s);
                }
                mods.Sort((a, b) =>
                {
                    if (a == "原版") return -1;
                    if (b == "原版") return 1;
                    return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
                });
                _sourceOptions.AddRange(mods);
                if (_sourceFilter != null && !set.Contains(_sourceFilter)) _sourceFilter = null;

                // 物品类型（itemTypes tag）/ 原版类目（目录名）
                _typeOptions = new List<string> { MbfText.L("任意物品类型", "Any type") };
                _catOptions = new List<string> { MbfText.L("任意原版类目", "Any category") };
                _typeTags = new List<string> { null };
                _catTags = new List<string> { null };
                var tset = new HashSet<string>();
                var types = new List<string>();
                var cset = new HashSet<string>();
                var cats = new List<string>();
                foreach (var e in all)
                {
                    foreach (var tg in MbfRegistry.TagsOf(e)) if (tset.Add(tg)) types.Add(tg);
                    string c = string.IsNullOrEmpty(e.category) ? "?" : e.category;
                    if (cset.Add(c)) cats.Add(c);
                }
                // 先按显示名排：中文在前（拼音序），英文在后（字母序）
                var typePairs = new List<(string tag, string label)>();
                foreach (var tg in types) typePairs.Add((tg, MbfItemTypes.TagLabel(tg)));
                typePairs.Sort((x, y) => CompareLabels(x.label, y.label));
                foreach (var p in typePairs) { _typeOptions.Add(p.label); _typeTags.Add(p.tag); }

                var catPairs = new List<(string cat, string label)>();
                foreach (var c in cats) catPairs.Add((c, MbfItemTypes.CategoryLabel(c)));
                catPairs.Sort((x, y) => CompareLabels(x.label, y.label));
                foreach (var p in catPairs) { _catOptions.Add(p.label); _catTags.Add(p.cat); }
                if (_typeFilter != null && !tset.Contains(_typeFilter)) _typeFilter = null;
                if (_catFilter != null && !cset.Contains(_catFilter)) _catFilter = null;

                // 署名（只针对 mbf_<署名>_<名字> 这种自建物品）
                _sigOptions = new List<string> { MbfText.L("任意署名", "Any author") };
                _sigValues = new List<string> { null };
                var sset = new HashSet<string>();
                var sigs = new List<string>();
                foreach (var e in all)
                {
                    string sig = SignatureOf(e.id);
                    if (sig != null && sset.Add(sig)) sigs.Add(sig);
                }
                sigs.Sort(StringComparer.OrdinalIgnoreCase);
                foreach (var s in sigs)
                {
                    _sigValues.Add(s);
                    // 「mbf」是默认署名（玩家没填），显示成「未署名」更好懂
                    _sigOptions.Add(s == "mbf" ? MbfText.L("未署名（mbf）", "No author (mbf)") : s);
                }
                if (_sigFilter != null && !sset.Contains(_sigFilter)) _sigFilter = null;


                // 筛选结果缓存：翻页/重开窗口时条件没变就别重跑 2392 次 Match（Match 会懒实例化物品）
                string curSig = (_search ?? "") + "|" + _typeFilter + "|" + _catFilter + "|" +
                                _sourceFilter + "|" + _sigFilter + "|" + (_onlyBanned ? 1 : 0) + "|" + all.Count;
                if (curSig == _visibleSig && _visibleCache != null)
                {
                    Visible = _visibleCache;
                    if (_page >= PageCount) _page = Mathf.Max(0, PageCount - 1);
                }
                else
                {
                    Visible = new List<MbfRegistry.Entry>();
                    foreach (var e in all) if (Match(e)) Visible.Add(e);
                    _visibleSig = curSig;
                    _visibleCache = Visible;
                }
                var size = WindowSize();
                // 布局按窗口算：详情栏固定 300（小窗时 250），其余给图标墙
                float detailW = size.x < 1150f ? 250f : 300f;
                float wallW = Mathf.Max(320f, size.x - detailW - 60f);
                float bodyH = Mathf.Max(200f, size.y - 260f);   // 给标题栏 + 顶栏两行 + 底栏留够高度
                // 列数按可用宽度自适应：窗口越宽每行越多
                const float MinCellW = 120f;
                // 扣掉面板内边距 + 竖向滚动条占位，否则最后一列会被裁掉
                float usableW = Mathf.Max(200f, wallW - 44f);
                int cols = Mathf.Max(3, Mathf.FloorToInt((usableW + 8f) / (MinCellW + 8f)));
                CellW = Mathf.Max(110f, (usableW - 8f * (cols - 1)) / cols);
                IconSize = Mathf.Clamp(CellW - 16f, 44f, 104f);
                CellH = IconSize + 62f;
                int rows = Mathf.Max(2, Mathf.FloorToInt((bodyH - 24f) / (CellH + 8f)));
                _pageSize = Mathf.Max(6, cols * rows);
                float ctlW = Mathf.Clamp(size.x * 0.095f, 100f, 168f);  // 下拉宽度（收紧，防溢出）
                float searchW = Mathf.Clamp(size.x * 0.19f, 150f, 300f);

                var b = CustomUIManager.Window(WindowId, MbfText.L("小毛病工坊 · 物品墙", "MaoBingForge · items"), "overlay")
                    .SetSize(size.x, size.y)
                    .Center()
                    .SetDraggable(true)
                    .SetCloseOnEscape(true);

                // ── 顶栏：搜索 + 来源下拉 + 刷新 ──────────────────────────
                b.BeginRow(8f);
                b.AddInput(MbfText.L("搜索名称 / id / 拼音首字母…", "search name / id / pinyin…"),
                    _search, v => { _search = v ?? ""; RequestOpen(); }, "search");
                b.Last?.SetFixedWidth(searchW);

                int cur = 0;
                if (_sourceFilter != null)
                {
                    int i = _sourceOptions.IndexOf(_sourceFilter);
                    cur = i >= 0 ? i : 0;
                }
                int tcur = _typeFilter == null ? 0 : Math.Max(0, _typeTags.IndexOf(_typeFilter));
                b.AddDropdown(_typeOptions, tcur, idx =>
                {
                    _typeFilter = (idx <= 0 || idx >= _typeTags.Count) ? null : _typeTags[idx];
                    _page = 0; RequestOpen();
                }, "type_dd");
                b.Last?.SetFixedWidth(ctlW);

                int ccur = _catFilter == null ? 0 : Math.Max(0, _catTags.IndexOf(_catFilter));
                b.AddDropdown(_catOptions, ccur, idx =>
                {
                    _catFilter = (idx <= 0 || idx >= _catTags.Count) ? null : _catTags[idx];
                    _page = 0; RequestOpen();
                }, "cat_dd");
                b.Last?.SetFixedWidth(ctlW);

                b.AddDropdown(_sourceOptions, cur, idx =>
                {
                    _sourceFilter = idx <= 0 ? null : _sourceOptions[idx];
                    _page = 0; RequestOpen();
                }, "src_dd");
                b.Last?.SetFixedWidth(ctlW);

                int scur = _sigFilter == null ? 0 : Math.Max(0, _sigValues.IndexOf(_sigFilter));
                b.AddDropdown(_sigOptions, scur, idx =>
                {
                    _sigFilter = (idx <= 0 || idx >= _sigValues.Count) ? null : _sigValues[idx];
                    _page = 0; RequestOpen();
                }, "sig_dd");
                b.Last?.SetFixedWidth(ctlW);

                b.AddButton((_onlyBanned ? "▶ " : "") + MbfText.L("已禁用", "Banned") + $" ({MbfOverrides.BannedCount})",
                    () => { _onlyBanned = !_onlyBanned; _page = 0; RequestOpen(); }, "banned_only");

                b.End();

                b.BeginRow(8f);
                b.AddLabel(MbfText.L(
                    $"共 {all.Count} 件，筛选后 {Visible.Count} 件（第 {_page + 1}/{PageCount} 页，本页 {Mathf.Clamp(Visible.Count - _page * _pageSize, 0, _pageSize)} 格）"
                    + $"　自建 {MbfItems.All.Count} 件 / 已注册 {MbfItems.RegisteredCount} 件",
                    $"{all.Count} total, {Visible.Count} filtered (page {_page + 1}/{PageCount})"
                    + $" | custom {MbfItems.All.Count} / registered {MbfItems.RegisteredCount}"));
                b.AddFlexibleSpace();
                b.AddButton(MbfText.L("自定义 NPC", "Custom NPCs"), () => MbfNpcHub.Open(null), "npc_hub");
                b.AddButton(MbfText.L("＋ 新建物品", "+ New item"), () => MbfItemForm.OpenFresh(), "new_item");
                b.AddButton(MbfText.L("批量管理", "Manage"), () => MbfItemManager.Open(), "manage_items");

                b.AddButton(MbfText.L("刷新", "Refresh"), () => { MbfRegistry.Refresh(); RequestOpen(); }, "refresh");
                b.End();

                if (_page >= PageCount) _page = PageCount - 1;
                if (_page < 0) _page = 0;

                if (all.Count == 0)
                    b.AddWarning(MbfText.L(
                        "主界面没有物品目录：进入存档（店里）之后再按快捷键，就能看到全部物品。",
                        "Item directories only exist after loading a save. Open this again in-game."));

                // ── 主体：图标墙 + 详情 ──────────────────────────────────
                b.BeginRow(10f);

                b.BeginPanel(wallW, bodyH, padding: 6f, spacing: 4f, id: "wall");
                b.BeginScroll(bodyH - 20f);
                b.BeginGrid(cols, CellW, CellH, 8f);
                int pageStart = _page * _pageSize;
                AddCells(b, pageStart, Mathf.Clamp(Visible.Count - pageStart, 0, _pageSize));
                b.End();
                b.End();
                b.End();

                b.BeginPanel(detailW, bodyH, padding: 8f, spacing: 6f, id: "detail");
                var sel = Find(all, _selectedId);
                if (sel == null) b.AddLabel(MbfText.L("左边点图看详情。", "Click an icon to see details."));
                else
                {
                    var icon = MbfRegistry.IconCached(sel.id);
                    if (icon != null) b.AddImage(icon, 96f, 96f);
                    b.AddHeader(MbfRegistry.LabelOf(sel));
                    b.AddLabel("id: " + sel.id);
                    b.AddLabel(MbfText.L("来源：", "Source: ") + sel.source);
                    string price = sel.price > 0 ? sel.price.ToString() : MbfText.L("0（未定价）", "0 (unpriced)");
                    b.AddLabel(MbfText.L("价格：", "Value: ") + price
                        + (sel.basePrice > 0 && sel.basePrice != sel.price ? MbfText.L($"（基础 {sel.basePrice}）", $" (base {sel.basePrice})") : ""));

                    // 自建物品：显示三个行为开关的状态（普通物品没有这一行）
                    var ci = MbfItems.All.Find(x => x != null && x.id == sel.id);
                    if (ci != null)
                    {
                        var flags = new List<string>();
                        if (!ci.sellable) flags.Add(MbfText.L("不可出售", "no-trade"));
                        if (ci.lootable) flags.Add(MbfText.L("可掉落", "loot"));
                        if (ci.appraisable) flags.Add(MbfText.L("可估价", "appraisal"));
                        b.AddLabel(MbfText.L("行为：", "Flags: ")
                            + (flags.Count > 0 ? string.Join(" · ", flags.ToArray()) : MbfText.L("普通", "normal")));
                    }
                    b.AddSeparator();
                    bool banned = MbfOverrides.IsBanned(sel.id);
                    b.AddLabel(MbfText.L("禁用：", "Banned: ") + (banned ? MbfText.L("是", "yes") : MbfText.L("否", "no")));
                    b.AddButton(banned ? MbfText.L("解除禁用", "Unban") : MbfText.L("禁用这件", "Ban this"),
                        () => { MbfOverrides.SetBanned(sel.id, !banned); RequestOpen(); }, "ban");

                    // 自建物品：可以试做一件 / 删除
                    if (sel.id != null && sel.id.StartsWith("mbf_", StringComparison.Ordinal))
                    {
                        b.BeginRow(8f);
                        b.AddButton(MbfText.L("→ 背包", "To bag"), () =>
                        {
                            bool ok = MbfItems.SpawnOne(sel.id);
                            ModEntry.Log?.Log("[MaoBingForge] spawn one -> " + ok);
                        }, "spawn_one");
                        b.AddButton(MbfText.L("→ 展示柜", "To case"), () =>
                        {
                            bool ok = MbfItems.ToDisplayCase(sel.id);
                            ModEntry.Log?.Log("[MaoBingForge] to display case -> " + ok);
                        }, "to_case");
                        b.End();

                        b.BeginRow(8f);
                        b.AddButton(MbfText.L("配货给 NPC", "Stock for NPC"), () => MbfNpcPicker.Open(sel.id), "npc_sell");
                        b.AddButton(MbfText.L("导出", "Export"), () =>
                        {
                            string p = MbfPack.ExportOne(sel.id);
                            ModEntry.Log?.Log("[MaoBingForge] export -> " + (p ?? "FAILED"));
                        }, "export_item");
                        b.AddButton(MbfText.L("删除", "Delete"), () =>
                        {
                            MbfItems.Remove(sel.id);
                            _selectedId = null;
                            MbfRegistry.Refresh();
                            RequestOpen();
                        }, "delete_item");
                        b.End();
                    }
                    else
                    {
                        // 非自建物品：也能配货（把原版物品挂到某位客人身上）
                        b.BeginRow(8f);
                        b.AddButton(MbfText.L("配货给 NPC", "Stock for NPC"), () => MbfNpcPicker.Open(sel.id), "npc_sell_vanilla");
                        b.End();
                    }
                }
                b.End();

                b.End();   // row

                // ── 底栏 ────────────────────────────────────────────────
                b.BeginRow(8f);
                bool narrow = size.x < 1150f;
                b.AddButton(narrow ? "←" : MbfText.L("← 上一页", "← Prev"),
                    () => { if (_page > 0) { _page--; RequestOpen(); } }, "prev_page");
                b.AddLabel($" {_page + 1}/{PageCount} ");
                b.AddButton(narrow ? "→" : MbfText.L("下一页 →", "Next →"),
                    () => { if (_page + 1 < PageCount) { _page++; RequestOpen(); } }, "next_page");
                b.AddButton(narrow ? SizeLabelShort() : SizeLabel(), () =>
                {
                    // 0 小 -> 1 中 -> 2 大 -> 0 小（自定义档也回到小，不会卡在某一档）
                    int next = SizeLevel == 0 ? 1 : (SizeLevel == 1 ? 2 : 0);
                    SizeLevel = next;
                    try
                    {
                        var s = WindowSize();
                        ModEntry.Log?.Log($"[MaoBingForge] size -> L{next} ({s.x:0}x{s.y:0})");
                    }
                    catch { }
                    RequestOpen();     // 只让 Open() 去 SetSize，避免两次 SetSize 打架
                }, "size_cycle")
                    .WithTooltip(MbfText.L("点一下切换：小 → 中 → 大 → 小…（拖动右下角 ⤡ 可自由缩放）",
                                           "Click to cycle: S → M → L. Drag the ⤡ corner to resize freely."));
                b.AddButton((PinyinOn ? "✓" : "") + MbfText.L("拼音", "Pinyin"), () => { PinyinOn = !PinyinOn; RequestOpen(); }, "pinyin_toggle");
                b.AddButton(MbfText.L("翻译模板", "i18n template"), () =>
                {
                    string p = MbfText.ExportTemplate();
                    if (string.IsNullOrEmpty(p))
                    {
                        _i18nMsg = MbfText.L("导出失败，请重试", "Export failed - see log");
                    }
                    else
                    {
                        int cut = p.LastIndexOf('\\');
                        _i18nMsg = MbfText.L("已导出 ", "Exported ") + (cut >= 0 ? p.Substring(cut + 1) : p)
                                 + MbfText.L($"（{MbfText.SeenCount} 条）", $" ({MbfText.SeenCount} strings)");
                    }
                    RequestOpen();
                }, "i18n_export");
                if (!string.IsNullOrEmpty(_i18nMsg)) b.AddLabel(_i18nMsg, "i18n_msg");
                b.AddButton(narrow ? MbfText.L("清空", "Clear") : MbfText.L("清空禁用", "Clear bans"),
                    () => { MbfOverrides.ClearAll(); RequestOpen(); }, "clear_bans");
                b.AddFlexibleSpace();
                var handle = b.AddButton("⤡", () => { }, "resize_handle");
                b.Last?.SetPreferredSize(34f, 30f);
                try { b.Last?.Rect?.gameObject.AddComponent<MbfResizer>(); } catch { }
                b.AddButton(MbfText.L("关闭", "Close"), () => CustomUIManager.Instance?.CloseWindow(WindowId), "close");
                b.End();

                b.Show();

                // 背景必须在 Show 之后按 id 取面板（b.Last 在 BeginPanel 之后拿到的不是面板本身）
                var winRef = CustomUIManager.Instance?.GetWindow(WindowId);
                AddPanelBackground(winRef?.Get("wall")?.Rect, new Color(1f, 1f, 1f, 0.03f));
                AddPanelBackground(winRef?.Get("detail")?.Rect, new Color(0.07f, 0.06f, 0.11f, 0.94f));

                AddClickBlocker();
                ClampToCanvas();
                // 诊断：UI 单位 vs 像素 vs 实际生效尺寸（高分辨率下最容易踩的坑）
                try
                {
                    var u = ScreenUnits();
                    var w = CustomUIManager.Instance?.GetWindow(WindowId);
                    string got = (w != null && w.Rect != null) ? w.Rect.rect.size.ToString() : "?";
                    ModEntry.Log?.Log($"[MaoBingForge] layout: units={u.x}x{u.y} screen={Screen.width}x{Screen.height} want={size.x}x{size.y} got={got}");
                }
                catch { }
                ModEntry.Log?.Log($"[MaoBingForge] wall: {Visible.Count} item(s), {IconQueue.Count} icon(s) queued | open took {(Time.realtimeSinceStartup - _openT0) * 1000f:0}ms");
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] open window failed: " + ex.Message); }
        }

        static void AddCells(CustomUIBuilder b, int start, int count)
        {
            for (int n = 0; n < count; n++)
            {
                int i = start + n;
                if (i < 0 || i >= Visible.Count) break;
                var e = Visible[i];
                string id = e.id;
                bool selected = _selectedId == id;
                bool banned = MbfOverrides.IsBanned(id);

                b.BeginPanel(CellW, CellH, padding: 3f, spacing: 2f, id: "cell_" + i);
                var icon = MbfRegistry.IconCached(id);
                if (icon != null)
                {
                    b.AddIconButton(icon, IconSize, () => { _selectedId = id; RequestOpen(); }, null, "pic_" + i);
                    FitIcon(b, icon);
                    if (selected) b.Last?.SetImageColor(new Color(1f, 1f, 1f, 0.45f));
                }
                else
                {
                    b.AddButton(selected ? "●" : "…", () => { _selectedId = id; RequestOpen(); }, "pic_" + i);
                    b.Last?.SetPreferredSize(IconSize, IconSize);
                    IconQueue.Enqueue((id, "pic_" + i));
                }

                string label = MbfRegistry.LabelOf(e);
                // 按格子宽度算能放几个字（中文约 15px/字），超了就截断，并给标签限宽防止溢出
                int maxChars = Mathf.Max(4, (int)((CellW - 12f) / 15f));
                if (label.Length > maxChars) label = label.Substring(0, Mathf.Max(1, maxChars - 1)) + "…";
                b.AddLabel((selected ? "▶" : "") + (banned ? "[×]" : "") + label);
                b.Last?.SetFixedWidth(CellW - 6f);
                b.End();
            }
        }

        /// <summary>
        /// 署名：**优先用物品数据里的 sig**（保存时写进去的），拿不到才退回按 id 解析。
        /// 只按 id 解析会翻车：老果实 id 是 `mbf_&lt;英文名&gt;_harvest`，
        /// 会被解析成「署名 = 种子英文名」（2026-11-29 玩家 反馈的就是这个）。
        /// </summary>
        internal static string SignatureOf(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            try
            {
                var it = MbfItems.All.Find(x => x != null && x.id == id);
                if (it != null)
                {
                    if (!string.IsNullOrEmpty(it.sig)) return it.sig.ToLowerInvariant();
                    // 老数据 sig 是空的：默认署名就是 mbf，归到「未署名」而不是丢掉
                    if (id.StartsWith("mbf_", StringComparison.OrdinalIgnoreCase)) return "mbf";
                }
            }
            catch { }

            if (!id.StartsWith("mbf_", StringComparison.OrdinalIgnoreCase)) return null;
            string rest = id.Substring(4);
            int i = rest.IndexOf('_');
            return i > 0 ? rest.Substring(0, i).ToLowerInvariant() : null;
        }

        static string Short(string s)
        {
            if (string.IsNullOrEmpty(s)) return "原版";
            return s.Length > 10 ? s.Substring(0, 9) + "…" : s;
        }

        /// <summary>中文在前、英文在后；中文之间按拼音首字母，英文之间按字母。</summary>
        static int CompareLabels(string a, string b)
        {
            bool ca = IsChinese(a), cb = IsChinese(b);
            if (ca != cb) return ca ? -1 : 1;
            if (ca)
            {
                int r = string.Compare(MbfPinyin.Initials(a), MbfPinyin.Initials(b), StringComparison.OrdinalIgnoreCase);
                if (r != 0) return r;
            }
            return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
        }

        static bool IsChinese(string s) => !string.IsNullOrEmpty(s) && s[0] >= 0x4E00 && s[0] <= 0x9FFF;

        static void FitIcon(CustomUIBuilder b, Sprite sprite)
        {
            try
            {
                if (sprite == null) return;
                float w = sprite.rect.width, h = sprite.rect.height;
                if (w <= 0f || h <= 0f) return;
                float k = IconSize / Mathf.Max(w, h);
                b.Last?.SetPreferredSize(w * k, h * k);
            }
            catch { }
        }

        static MbfRegistry.Entry Find(IReadOnlyList<MbfRegistry.Entry> all, string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (var e in all) if (e.id == id) return e;
            return null;
        }

        static bool Match(MbfRegistry.Entry e)
        {
            if (_sourceFilter != null && (e.source ?? "原版") != _sourceFilter) return false;
            if (_catFilter != null && (e.category ?? "?") != _catFilter) return false;
            if (_sigFilter != null && SignatureOf(e.id) != _sigFilter) return false;
            if (_onlyBanned && !MbfOverrides.IsBanned(e.id)) return false;
            if (_typeFilter != null)
            {
                bool has = false;
                foreach (var tg in MbfRegistry.TagsOf(e)) if (tg == _typeFilter) { has = true; break; }
                if (!has) return false;
            }
            if (string.IsNullOrEmpty(_search)) return true;

            string q = _search.Trim();
            if (e.id.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (e.source != null && e.source.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;

            string name = MbfRegistry.LabelOf(e);
            if (name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;

            if (PinyinOn && MbfPinyin.LooksLikePinyin(q))
            {
                string py = MbfRegistry.PinyinOf(e);
                if (!string.IsNullOrEmpty(py) && py.IndexOf(q.ToLowerInvariant(), StringComparison.Ordinal) >= 0) return true;
            }
            return false;
        }
    }

    /// <summary>每帧补几个图标（实例化物品取 sprite 比较贵，不能一次做完）。</summary>
    internal class MbfGridPump : MonoBehaviour
    {
        void Update()
        {
            try
            {
                // ⓪ 执行挂起的重建（按钮点击后延一帧，避免点击穿透）
                MbfWindow.TickPending();
                MbfWindow.DiagTick();
                // 关闭边沿：UI 自带的 ✕ / ESC 不会走我们的 Toggle，这里兜住
                MbfWindow.EdgeCheck();
                MbfWindow.DiagBaseTick();
                MbfItemForm.TickScrollRestore();   // 新建物品表单重建后把滚动条拨回原处
        MbfNpcHub.TickScrollRestore();     // 自定义 NPC 面板同理
        MbfText.Tick();                     // 翻译 csv 改了就重载（不用重启）

                // ① 后台预取名字 / tag / 价格：**只在窗口打开时**做，且按 2ms 时间预算
                //    （以前固定 24 件/帧且不判窗口，2392 件物品会把关闭后的帧率一直拖住）
                if (MbfWindow.IsOpen)
                {
                    float t0 = Time.realtimeSinceStartup;
                    int guard = 0;
                    while (guard++ < 64 && !MbfRegistry.PrefetchDone)
                    {
                        MbfRegistry.PrefetchStep(1);
                        if (Time.realtimeSinceStartup - t0 >= 0.002f) break;
                    }
                }

                if (MbfWindow.IconQueue.Count == 0) return;
                var window = CustomUIManager.Instance?.GetWindow(MbfWindow.WindowId);
                if (window == null) { MbfWindow.IconQueue.Clear(); return; }

                int budget = 6;
                while (budget-- > 0 && MbfWindow.IconQueue.Count > 0)
                {
                    var (itemId, elementId) = MbfWindow.IconQueue.Dequeue();

                    var spr = MbfRegistry.IconOf(MbfRegistry.ById(itemId));
                    if (spr == null) continue;
                    try
                    {
                        var el = window.Get(elementId);
                        if (el == null) continue;
                        el.SetSprite(spr);
                        float w = spr.rect.width, h = spr.rect.height;
                        if (w > 0f && h > 0f)
                        {
                            float k = MbfWindow.IconSizePx / Mathf.Max(w, h);
                            el.SetPreferredSize(w * k, h * k);
                        }
                    }
                    catch { }
                }
            }
            catch { }
        }
    }

    /// <summary>常驻小组件：按键开关窗口。</summary>
    internal class MbfHotkeyRunner : MonoBehaviour
    {
        KeyCode _key = KeyCode.F9;
        float _timer;

        void Start()
        {
            _key = MbfConfig.Hotkey();
            ModEntry.Log?.Log($"[MaoBingForge] hotkey = {_key}");
        }

        void Update()
        {
            try
            {
                _timer += Time.unscaledDeltaTime;
                if (_timer > 2f)
                {
                    _timer = 0f;
                    var now = MbfConfig.Hotkey();
                    if (now != _key) { _key = now; ModEntry.Log?.Log($"[MaoBingForge] hotkey changed to {_key}"); }
                }

                if (Input.GetKeyDown(_key)) MbfWindow.Toggle();
            }
            catch { }
        }
    }
}
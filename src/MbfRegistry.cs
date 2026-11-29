using System;
using System.Collections.Generic;
using UnityEngine;

namespace MaoBingForge
{
    /// <summary>
    /// 全物品登记表 + 图标缓存。
    ///
    /// 枚举优先用原版 `DirectoryMaster.GetIdentifierList&lt;GameItem&gt;()` / `GetFactory&lt;GameItem&gt;(id)`，
    /// 失败再退回扫 `ItemDirectory` 实例。
    ///
    /// 图标取法：
    ///   · mod 物品（useSpriteFromMod）→ 遍历 `ModLoader.Mods` 取 `Sprites[spriteKey]`
    ///   · 原版物品 → `GameItemElement.background.image.sprite`
    /// 每个 id 只造一次，结果缓存。
    /// </summary>
    internal static class MbfRegistry
    {
        internal class Entry
        {
            public string id;
            public string source;      // "原版" 或 mod 显示名
            public Func<GameItem> factory;
            public string displayName; // 懒加载
            public bool nameTried;
            public string py;           // 拼音首字母（懒加载）
            public bool pyTried;
            public string category;     // 原版类目（Meds / Food / Misc …）；mod 物品回退第一个 tag
            public long price;          // 实际价格（GetValue）
            public long basePrice;      // 基础价（unitValue）
            public List<string> tags;   // 物品类型 tag（懒加载）
            public bool tagsTried;
        }

        static List<Entry> _all;
        static bool _loading;
        static readonly Dictionary<string, Sprite> _icons = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
        internal static string LastError { get; private set; }

        internal static IReadOnlyList<Entry> All
        {
            get
            {
                if (_all == null && !_loading) Refresh();
                return _all ?? new List<Entry>();
            }
        }

        internal static void Refresh()
        {
            _loading = true;
            var list = new List<Entry>();
            var seen = new HashSet<string>();
            try
            {
                // ① 原版目录管理器（最权威）
                bool usedMaster = false;
                try
                {
                    var ids = DirectoryMaster.GetIdentifierList<GameItem>();
                    if (ids != null)
                    {
                        foreach (var id in ids)
                        {
                            if (string.IsNullOrEmpty(id) || !seen.Add(id)) continue;
                            Func<GameItem> factory = null;
                            try { factory = DirectoryMaster.GetFactory<GameItem>(id); } catch { }
                            if (factory == null) continue;
                            list.Add(new Entry { id = id, source = SourceOf(factory), factory = factory, category = "?" });
                        }
                        usedMaster = list.Count > 0;
                    }
                }
                catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] DirectoryMaster failed: " + ex.Message); }

                // ② 退回：扫所有 ItemDirectory 实例
                if (!usedMaster)
                {
                    var dirs = UnityEngine.Object.FindObjectsOfType<ItemDirectory>(true);
                    foreach (var dir in dirs)
                    {
                        if (dir == null) continue;
                        Dictionary<string, Func<GameItem>> dict;
                        try { dict = dir.factoryDictionary; } catch { continue; }
                        if (dict == null) continue;
                        foreach (var kv in dict)
                        {
                            if (string.IsNullOrEmpty(kv.Key) || kv.Value == null) continue;
                            if (!seen.Add(kv.Key)) continue;
                            string cat = dir.GetType().Name.Replace("ItemDirectory", "");
                            list.Add(new Entry { id = kv.Key, source = SourceOf(kv.Value), factory = kv.Value, category = cat });
                        }
                    }
                }

                list.Sort((a, b) => string.Compare(a.id, b.id, StringComparison.OrdinalIgnoreCase));
                // 预先取一遍名字，避免搜索时对 699 件逐个懒加载（第一次搜索会卡很久，拼音搜索还依赖名字）
                // 名字/标签/价格改为后台分帧预取（一次性实例化 699 件会让「打开窗口」卡住）
                _prefetch = 0;
                _all = list;
                _byId.Clear();
                LastError = null;
                ModEntry.Log?.Log($"[MaoBingForge] registry: {list.Count} item(s) ({(usedMaster ? "DirectoryMaster" : "directories")})");
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                _all = list;
                ModEntry.Log?.Warning("[MaoBingForge] registry failed: " + ex.Message);
            }
            finally { _loading = false; }
        }

        static string SourceOf(Func<GameItem> factory)
        {
            try
            {
                var mod = ModSourceHelper.FindModByDelegate(factory);
                if (mod?.Manifest != null)
                {
                    // 优先用游戏的显示名（GetModLabel），拿不到再退回 manifest 的 Name / ID
                    string label = null;
                    try { label = ModSourceHelper.GetModDisplayName(mod.Manifest.ID); } catch { }
                    if (string.IsNullOrEmpty(label)) label = mod.Manifest.Name;
                    if (string.IsNullOrEmpty(label)) label = mod.Manifest.ID;
                    if (!string.IsNullOrEmpty(label)) return label;
                }
            }
            catch { }
            return "原版";
        }

        internal static readonly Dictionary<string, Entry> _byId = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        internal static Entry ById(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (_byId.Count == 0 && _all != null) foreach (var e in _all) _byId[e.id] = e;
            return _byId.TryGetValue(id, out var e2) ? e2 : null;
        }

        internal static Sprite IconCached(string id)
        {
            return !string.IsNullOrEmpty(id) && _icons.TryGetValue(id, out var s) ? s : null;
        }

        /// <summary>物品类型 tag（懒加载：实例化一次拿 itemTypes）。</summary>
        internal static List<string> TagsOf(Entry e)
        {
            if (e == null) return new List<string>();
            if (e.tagsTried) return e.tags ?? new List<string>();
            e.tagsTried = true;
            try
            {
                var item = Instantiate(e);
                if (item != null && item.itemTypes != null) e.tags = new List<string>(item.itemTypes);
            }
            catch { }
            if (e.tags == null) e.tags = new List<string>();
            return e.tags;
        }

        internal static string PinyinOf(Entry e)
        {
            if (e == null) return "";
            if (e.pyTried) return e.py ?? "";
            e.pyTried = true;
            try
            {
                e.py = MbfPinyin.Initials(LabelOf(e));
                if (!string.IsNullOrEmpty(e.py) && ModEntry.Log != null)
                    ModEntry.Log.Log($"[MaoBingForge] pinyin: {e.id} -> {e.py}");
            }
            catch { }
            return e.py ?? "";
        }

        static int _prefetch;

        /// <summary>分帧预取元数据：每帧处理 n 件（名字 / tag / 价格）。</summary>
        /// <summary>预取是否已经走完全部物品。</summary>
        internal static bool PrefetchDone
        {
            get { var all = _all; return all == null || _prefetch >= all.Count; }
        }

        internal static void PrefetchStep(int n)
        {
            var all = _all;
            if (all == null || _prefetch >= all.Count) return;
            int end = Math.Min(_prefetch + n, all.Count);
            for (; _prefetch < end; _prefetch++)
            {
                var e = all[_prefetch];
                if (e == null) continue;
                var item = Instantiate(e);
                if (item == null) continue;
                try { e.displayName = item.name; e.nameTried = true; } catch { }
                try { if (item.itemTypes != null) { e.tags = new List<string>(item.itemTypes); e.tagsTried = true; } } catch { }
                try { e.basePrice = item.unitValue; } catch { }
                try { e.price = item.GetValue(null, null, true); } catch { e.price = e.basePrice; }
                if ((string.IsNullOrEmpty(e.category) || e.category == "?") && e.tags != null && e.tags.Count > 0)
                    e.category = e.tags[0];
            }
            if (_prefetch >= all.Count)
                ModEntry.Log?.Log($"[MaoBingForge] prefetch done: {all.Count} item(s)");
        }

        internal static GameItem Instantiate(Entry e)
        {
            try { return e?.factory?.Invoke(); } catch { return null; }
        }

        internal static string NameOf(Entry e)
        {
            if (e == null) return "";
            if (e.nameTried) return e.displayName ?? "";
            e.nameTried = true;
            try
            {
                var item = Instantiate(e);
                if (item != null) e.displayName = item.name;
            }
            catch { }
            return e.displayName ?? "";
        }

        internal static string LabelOf(Entry e)
        {
            string n = NameOf(e);
            return string.IsNullOrEmpty(n) ? e.id : n;
        }

        /// <summary>图标（造一次，缓存；失败返回 null）。</summary>
        internal static Sprite IconOf(Entry e)
        {
            if (e == null) return null;
            if (_icons.TryGetValue(e.id, out var cached)) return cached;

            Sprite spr = null;
            try
            {
                var item = Instantiate(e);
                if (item != null)
                {
                    bool fromMod = false;
                    try { fromMod = item.useSpriteFromMod; } catch { }

                    if (fromMod)
                        spr = ModSprite(item.spriteAtlasPath, item.spritePath);

                    if (spr == null)
                    {
                        var elem = item as GameItemElement;
                        if (elem != null)
                        {
                            try { spr = elem.background?.image?.sprite; } catch { }
                        }
                    }
                }
            }
            catch { }

            _icons[e.id] = spr;
            return spr;
        }

        static Sprite ModSprite(string modId, string key)
        {
            try
            {
                var mods = ModLoader.Mods;
                if (mods == null || string.IsNullOrEmpty(modId) || string.IsNullOrEmpty(key)) return null;
                foreach (var m in mods)
                {
                    if (m?.Manifest == null || m.Sprites == null) continue;
                    if (!string.Equals(m.Manifest.ID, modId, StringComparison.Ordinal)) continue;
                    if (m.Sprites.TryGetValue(key, out var s)) return s;
                }
            }
            catch { }
            return null;
        }
    }
}

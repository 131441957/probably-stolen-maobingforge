using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace MaoBingForge
{
    /// <summary>
    /// 界面文案：中/英二选一 + **外部翻译覆盖**。
    ///
    /// 规则（0.46D 实测：英文环境字体没有中文字形，硬编码中文会变空白块）：
    ///   1. 游戏语言是 zh* → 直接用中文；
    ///   2. 否则查 `Mods\MaoBingForge\Localization\<语言>.csv`（第一列=中文原文，最后一列=译文），
    ///      命中就用译文；
    ///   3. 都没有 → 用英文。
    ///
    /// `L()` 会把见过的每一对 (中文, English) 记下来，`ExportTemplate()` 就能导出一张
    /// `_template.csv` 交给别人翻译 —— 翻译者只碰数据文件，不用改代码、不用重编译。
    /// </summary>
    internal static class MbfText
    {
        // 见过的 (中文 → English)。会先从已有 _template.csv 预加载，导出时只增不减。
        static readonly Dictionary<string, string> _seen = new Dictionary<string, string>(StringComparer.Ordinal);
        // 中文 → 稳定 key（只有走 K() 的调用才有；用来给 _keys.csv 与「未翻译」报告做交叉引用）
        static readonly Dictionary<string, string> _seenKeys = new Dictionary<string, string>(StringComparer.Ordinal);

        static bool _seenLoaded;
        static Dictionary<string, string> _tr;          // 当前语言的译文表
        static Dictionary<string, string> _trEn;        // en.csv（英文兜底，可选）
        static string _trLocale;
        static string _trFile;                          // 当前用到的 csv 路径（热重载用）
        static string _trEnFile;
        static float _nextCheckAt;
        static float _trMtime, _trEnMtime;
        static readonly List<string> _missing = new List<string>();   // 本次运行遇到但缺译的条目

        /// <summary>中/英二选一（老接口，约 400 处调用都用它）。</summary>
        internal static string L(string zh, string en) => K(null, zh, en);

        /// <summary>
        /// 带**稳定 key** 的版本（新代码建议用这个）：`K("hub.save", "保存", "Save")`。
        /// key 只用于导出 `_keys.csv` 与缺译报告，**不影响查找**——查找仍以中文原文为准，
        /// 所以即使 key 写错也不会让旧译文失效。
        /// </summary>
        internal static string K(string key, string zh, string en)
        {
            if (zh == null) zh = en ?? "";
            if (en == null) en = "";

            string code = "";
            try { code = LocHelper.GetCurrentLocaleCode() ?? ""; } catch { }

            EnsureSeenLoaded();
            try
            {
                if (!_seen.ContainsKey(zh)) _seen[zh] = en;
                if (!string.IsNullOrEmpty(key) && !_seenKeys.ContainsKey(zh)) _seenKeys[zh] = key;
            }
            catch { }

            if (code.StartsWith("zh", StringComparison.OrdinalIgnoreCase)) return zh;

            EnsureTranslations(code);
            if (_tr != null && _tr.TryGetValue(zh, out var t) && !string.IsNullOrEmpty(t)) return t;

            // 英文兜底：允许用 en.csv 覆盖源码里的英文（译者修正英文时不用改代码）
            if (_trEn != null && _trEn.TryGetValue(zh, out var te) && !string.IsNullOrEmpty(te)) return te;

            // 记一笔「缺译」，导出时写 _missing_<locale>.csv
            try { if (!_missing.Contains(zh)) _missing.Add(zh); } catch { }
            return en;
        }

        internal static string KF(string key, string zh, string en, params object[] args)
            => Format(K(key, zh, en), args);

        internal static string LF(string zh, string en, params object[] args)
            => Format(K(null, zh, en), args);

        /// <summary>把 `{0}` `{1}` 换成参数——让译文能自己调语序（插值串做不到这点）。</summary>
        internal static string Format(string s, object[] args)
        {
            if (string.IsNullOrEmpty(s) || args == null || args.Length == 0) return s;
            try
            {
                for (int i = 0; i < args.Length; i++)
                    s = s.Replace("{" + i + "}", args[i] == null ? "" : args[i].ToString());
                return s;
            }
            catch { return s; }
        }

        /// <summary>按当前语言懒加载；文件改了会在 `Tick()` 里自动重载（不用重启游戏）。</summary>
        static void EnsureTranslations(string code)
        {
            if (_trLocale == code) return;
            _trLocale = code;
            _tr = null; _trFile = null; _trMtime = 0f;
            _trEn = null; _trEnFile = null; _trEnMtime = 0f;
            try
            {
                if (string.IsNullOrEmpty(code)) return;
                string dir = Path.Combine(MbfItems.ModFolder, "Localization");
                if (!System.IO.Directory.Exists(dir)) return;

                string want = code.ToLowerInvariant();
                string lang = want.Split('-')[0];
                foreach (var file in System.IO.Directory.GetFiles(dir, "*.csv"))
                {
                    string name = Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
                    if (name.StartsWith("_")) continue;                        // 模板/报告/草稿
                    if (name == "en") continue;                                 // en 单独当兜底
                    bool match = name == want || name == lang
                              || want.StartsWith(name + "-") || name.StartsWith(lang + "-");
                    if (!match) continue;

                    _tr = ParseCsv(file);
                    _trFile = file;
                    _trMtime = Mtime(file);
                    ModEntry.Log?.Log($"[MaoBingForge] i18n: {name}.csv loaded ({_tr.Count} entries)");
                    break;
                }

                string en = Path.Combine(dir, "en.csv");
                if (File.Exists(en))
                {
                    _trEn = ParseCsv(en);
                    _trEnFile = en;
                    _trEnMtime = Mtime(en);
                    ModEntry.Log?.Log($"[MaoBingForge] i18n: en.csv fallback ({_trEn.Count} entries)");
                }
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] i18n load failed: " + ex.Message); }
        }

        static float Mtime(string path)
        {
            try { return (float)new DateTimeOffset(File.GetLastWriteTimeUtc(path)).ToUnixTimeSeconds(); }
            catch { return 0f; }
        }

        /// <summary>由 `MbfGridPump` 每帧调：每 ~1.5 秒看一次 csv 有没有改，改了就重载（免重启）。</summary>
        internal static void Tick()
        {
            float now = Time.unscaledTime;
            if (now < _nextCheckAt) return;
            _nextCheckAt = now + 1.5f;
            try
            {
                if (_trFile != null && Mtime(_trFile) != _trMtime)
                {
                    _tr = ParseCsv(_trFile);
                    _trMtime = Mtime(_trFile);
                    ModEntry.Log?.Log($"[MaoBingForge] i18n reloaded: {Path.GetFileName(_trFile)} ({_tr?.Count ?? 0} entries)");
                }
                if (_trEnFile != null && Mtime(_trEnFile) != _trEnMtime)
                {
                    _trEn = ParseCsv(_trEnFile);
                    _trEnMtime = Mtime(_trEnFile);
                    ModEntry.Log?.Log($"[MaoBingForge] i18n reloaded: en.csv ({_trEn?.Count ?? 0} entries)");
                }
            }
            catch { }
        }

        /// <summary>
        /// 两列/三列都吃：`中文,译文` 或 `中文,English,译文`。
        /// **取第一列当键、最后一个非空列当译文**——这样三列表里译文留空时会退回英文列，不会变成空字符串。
        /// </summary>
        static Dictionary<string, string> ParseCsv(string path)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                string line = raw;
                if (string.IsNullOrWhiteSpace(line) || line.TrimStart().StartsWith("#")) continue;
                if (line.TrimStart().StartsWith("source_zh")) continue;

                var cols = SplitCsv(line);
                if (cols.Count < 2) continue;
                string key = Unquote(cols[0]);

                string val = null;
                for (int i = cols.Count - 1; i >= 1; i--)
                {
                    string c = Unquote(cols[i]);
                    if (!string.IsNullOrEmpty(c)) { val = c; break; }
                }
                if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(val)) continue;
                map[key] = val;
            }
            return map;
        }

        static List<string> SplitCsv(string line)
        {
            var list = new List<string>();
            var sb = new StringBuilder();
            bool quoted = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (c == '"')
                {
                    if (quoted && i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                    else quoted = !quoted;
                }
                else if (c == ',' && !quoted) { list.Add(sb.ToString()); sb.Length = 0; }
                else sb.Append(c);
            }
            list.Add(sb.ToString());
            return list;
        }

        static string Unquote(string s) => (s ?? "").Trim().Trim('"').Trim();

        static string Csv(string s)
        {
            s = (s ?? "").Replace("\r", " ").Replace("\n", " ");
            return s.IndexOf(',') >= 0 || s.IndexOf('"') >= 0
                 ? "\"" + s.Replace("\"", "\"\"") + "\""
                 : s;
        }

        /// <summary>把已有模板并进 `_seen`（只补不覆盖）。</summary>
        static void EnsureSeenLoaded()
        {
            if (_seenLoaded) return;
            _seenLoaded = true;
            try
            {
                string path = Path.Combine(MbfItems.ModFolder, "Localization", "_template.csv");
                if (!File.Exists(path)) return;
                foreach (var kv in ParseCsv(path))
                    if (!_seen.ContainsKey(kv.Key)) _seen[kv.Key] = kv.Value;
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] i18n seed load failed: " + ex.Message); }
        }

        /// <summary>
        /// 导出三份文件到 `Localization\`：
        ///   `_template.csv`  —— 中文原文 / 英文参考 / 空的译文列（给译者）
        ///   `_keys.csv`      —— 中文原文 → 稳定 key（给工具/脚本对号）
        ///   `_missing_<lang>.csv` —— 当前语言里**还没翻**的条目（有非中文语言时才写）
        /// 条目 = 「已有模板」∪「本次运行见过的」，只增不减。
        /// </summary>
        internal static string ExportTemplate()
        {
            try
            {
                string dir = Path.Combine(MbfItems.ModFolder, "Localization");
                System.IO.Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, "_template.csv");

                EnsureSeenLoaded();
                var keys = new List<string>(_seen.Keys);
                keys.Sort(StringComparer.Ordinal);

                var header = new StringBuilder();
                header.AppendLine("# MaoBingForge 翻译模板 / translation template");
                header.AppendLine("# 第一列 source_zh = 界面上的中文原文；第二列 english = 英文参考；第三列 translation = 填你的译文。");
                header.AppendLine("# 用法：复制成 <语言代码>.csv（ja.csv / ko.csv / ru.csv …），填第三列，放进本文件夹。");
                header.AppendLine("# 改完不用重启游戏：程序每 1.5 秒检查一次文件时间，改了会自动重载。");
                header.AppendLine("# 注意：只翻译第三列；第一列一个字都不能改（它是查表的键）。");
                header.AppendLine("source_zh,english,translation");

                var sb = new StringBuilder();
                sb.Append(header);
                foreach (var k in keys)
                    sb.AppendLine(Csv(k) + "," + Csv(_seen[k]) + ",");

                File.WriteAllBytes(path, new UTF8Encoding(false).GetBytes(sb.ToString()));
                ModEntry.Log?.Log($"[MaoBingForge] i18n template exported: {keys.Count} string(s) -> {path}");

                // ② key 对照表（只有走过 K() 的条目才有）
                try
                {
                    var kb = new StringBuilder();
                    kb.AppendLine("source_zh,key");
                    foreach (var k in keys)
                    {
                        string key;
                        if (_seenKeys.TryGetValue(k, out key) && !string.IsNullOrEmpty(key))
                            kb.AppendLine(Csv(k) + "," + Csv(key));
                    }
                    File.WriteAllBytes(Path.Combine(dir, "_keys.csv"), new UTF8Encoding(false).GetBytes(kb.ToString()));
                }
                catch { }

                // ③ 缺译报告（当前语言非中文时）
                try
                {
                    string code = "";
                    try { code = LocHelper.GetCurrentLocaleCode() ?? ""; } catch { }
                    if (!string.IsNullOrEmpty(code) && !code.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
                    {
                        var mb = new StringBuilder();
                        mb.AppendLine("source_zh,english");
                        int n = 0;
                        foreach (var k in keys)
                        {
                            if (_tr != null && _tr.ContainsKey(k)) continue;
                            mb.AppendLine(Csv(k) + "," + Csv(_seen[k]));
                            n++;
                        }
                        File.WriteAllBytes(Path.Combine(dir, "_missing_" + code.ToLowerInvariant() + ".csv"),
                                           new UTF8Encoding(false).GetBytes(mb.ToString()));
                        if (n > 0) ModEntry.Log?.Log($"[MaoBingForge] i18n missing for {code}: {n}");
                    }
                }
                catch { }

                return path;
            }
            catch (Exception ex)
            {
                ModEntry.Log?.Warning("[MaoBingForge] i18n export failed: " + ex.Message);
                return null;
            }
        }

        internal static int SeenCount { get { return _seen.Count; } }
    }

    /// <summary>
    /// 快捷键设置：走原版 ModConfig（设置菜单里改）。
    ///
    /// 原版没有 keybind 类型，所以用「带候选列表的 string」：
    ///   · 设置里是一个下拉框（点选）；
    ///   · 设置窗口底部还有一个由本模组注入的「按一下设置按键」按钮（捕获任意候选键）。
    /// 「恢复默认设置」走原版 `ResetToDefaults`，会把这一项恢复成 F9。
    /// </summary>
    internal static class MbfConfig
    {
        public const string Section = "Interface";
        public const string HotkeyKey = "open.hotkey";
        public const string DefaultHotkey = "F9";

        static bool _installed;
        static List<string> _choices;

        internal static void Install()
        {
            if (_installed) return;
            try
            {
                var cfg = ModConfig.For(ModEntry.ModId);
                if (cfg == null) return;

                if (cfg.Get("open.now") == null)
                {
                    var entry = cfg.Define("open.now", false, Section,
                        () => MbfText.L("打开创作器", "Open the forge"),
                        tooltip: () => MbfText.L("勾一下就会打开创作器窗口，开关自己弹回去。", "Tick to open the forge window; the toggle resets itself."));
                    entry.OnChanged += v =>
                    {
                        try { if (v) { entry.Set(false); MbfWindow.Open(); } }
                        catch { }
                    };
                }

                if (cfg.Get(HotkeyKey) == null)
                {
                    cfg.Define(HotkeyKey, DefaultHotkey, Section,
                        () => MbfText.L("打开创作器的按键", "Hotkey"),
                        Choices().ToArray(),
                        () => MbfText.L("从下拉里选，或点窗口底部的「按一下设置按键」。默认 F9。",
                                        "Pick from the list, or use the button at the bottom. Default F9."));
                }

                _installed = true;
                ModEntry.Log?.Log("[MaoBingForge] config installed");
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] config install failed: " + ex.Message); }
        }

        internal static List<string> Choices()
        {
            if (_choices != null) return _choices;
            var list = new List<string>();
            for (int i = 1; i <= 12; i++) list.Add("F" + i);
            list.AddRange(new[]
            {
                "Home", "End", "Insert", "Delete", "PageUp", "PageDown", "Tab", "BackQuote",
                "LeftShift", "RightShift", "LeftControl", "RightControl", "LeftAlt", "RightAlt",
            });
            _choices = list;
            return list;
        }

        internal static bool IsChoice(KeyCode key) => Choices().Contains(key.ToString());

        internal static KeyCode Hotkey()
        {
            string name = null;
            try
            {
                var cfg = ModConfig.Find(ModEntry.ModId);
                var entry = cfg?.Get(HotkeyKey) as ConfigEntry<string>;
                if (entry != null) name = entry.Value;
            }
            catch { }
            if (string.IsNullOrEmpty(name)) name = DefaultHotkey;
            try
            {
                if (Enum.TryParse<KeyCode>(name, true, out var k) && k != KeyCode.None) return k;
            }
            catch { }
            return KeyCode.F9;
        }

        internal static string HotkeyName() => Hotkey().ToString();

        /// <summary>写回配置项（原版「恢复默认」能把它重置回 F9）。</summary>
        internal static bool SetHotkey(KeyCode key)
        {
            try
            {
                if (!IsChoice(key))
                {
                    ModEntry.Log?.Warning($"[MaoBingForge] {key} 不在候选列表里，忽略");
                    return false;
                }
                var cfg = ModConfig.Find(ModEntry.ModId);
                var entry = cfg?.Get(HotkeyKey) as ConfigEntry<string>;
                if (entry == null) return false;
                entry.Set(key.ToString());
                cfg.Save();
                ModEntry.Log?.Log($"[MaoBingForge] hotkey set to {key}");
                return true;
            }
            catch (Exception ex)
            {
                ModEntry.Log?.Warning("[MaoBingForge] set hotkey failed: " + ex.Message);
                return false;
            }
        }
    }

    /// <summary>按键捕获：进入捕获后吞掉下一个按下的候选键，Esc 取消。</summary>
    internal static class MbfCapture
    {
        internal static bool Capturing { get; private set; }
        internal static string LastError { get; private set; }

        internal static void Begin()
        {
            Capturing = true;
            LastError = null;
            ModEntry.Log?.Log("[MaoBingForge] waiting for a key…");
        }

        internal static void Cancel() { Capturing = false; }

        internal static void SetError(string msg) { LastError = msg; }

        static readonly KeyCode[] Candidates =
        {
            KeyCode.F1, KeyCode.F2, KeyCode.F3, KeyCode.F4, KeyCode.F5, KeyCode.F6,
            KeyCode.F7, KeyCode.F8, KeyCode.F9, KeyCode.F10, KeyCode.F11, KeyCode.F12,
            KeyCode.Home, KeyCode.End, KeyCode.Insert, KeyCode.Delete,
            KeyCode.PageUp, KeyCode.PageDown, KeyCode.Tab, KeyCode.BackQuote,
            KeyCode.LeftShift, KeyCode.RightShift, KeyCode.LeftControl, KeyCode.RightControl,
            KeyCode.LeftAlt, KeyCode.RightAlt,
        };

        /// <summary>捕获到一个候选键就返回 true。</summary>
        internal static bool TryCatch(out KeyCode key)
        {
            key = KeyCode.None;
            foreach (var k in Candidates)
            {
                if (Input.GetKeyDown(k)) { key = k; Capturing = false; return true; }
            }
            return false;
        }
    }
}

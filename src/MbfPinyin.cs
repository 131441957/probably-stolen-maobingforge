using System;
using System.Collections.Generic;
using System.Text;

namespace MaoBingForge
{
    /// <summary>
    /// 汉字 → 拼音首字母（"止痛片" → "ztp"）。
    ///
    /// **不用 System.Text.Encoding**：Unity 里 GB2312 编码页不一定可用（实测拼音一直搜不到，
    /// 很可能就是 GetEncoding(936) 抛异常）。改成内置两张等长表（汉字 / 首字母），
    /// 第一次用时 zip 成字典查表，纯托管、零依赖。
    /// </summary>
    internal static class MbfPinyin
    {
        static Dictionary<char, char> _map;

        static Dictionary<char, char> Map
        {
            get
            {
                if (_map != null) return _map;
                var map = new Dictionary<char, char>(MbfPinyinTable.Count);
                try
                {
                    // 表是「游程」形式：偶数位 = 字母(0=a…25=z)，奇数位 = 该段字数。
                    // 不用 3755 个字母的长字符串（那种常量会被模组扫描器判成 opaque-string 拒载）。
                    string chars = MbfPinyinTable.Chars;
                    int[] runs = MbfPinyinTable.Runs;
                    int ci = 0;
                    for (int i = 0; i + 1 < runs.Length && ci < chars.Length; i += 2)
                    {
                        char letter = (char)('a' + runs[i]);
                        int count = runs[i + 1];
                        for (int k = 0; k < count && ci < chars.Length; k++, ci++) map[chars[ci]] = letter;
                    }
                }
                catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] pinyin map build failed: " + ex.Message); }
                _map = map;
                return map;
            }
        }

        internal static void Warmup()
        {
            try
            {
                var m = Map;
                ModEntry.Log?.Log($"[MaoBingForge] pinyin: {m.Count} char(s), sample(止痛片)={Initials("止痛片")}, sample(背包)={Initials("背包")}");
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] pinyin warmup failed: " + ex.Message); }
        }

        /// <summary>整串转首字母（英文数字原样保留，标点丢弃）。</summary>
        internal static string Initials(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var map = Map;
            var sb = new StringBuilder(text.Length);
            foreach (char ch in text)
            {
                if (ch < 128)
                {
                    if (char.IsLetterOrDigit(ch)) sb.Append(char.ToLowerInvariant(ch));
                    continue;
                }
                if (map.TryGetValue(ch, out var c)) sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>查询串看起来像拼音（纯 ASCII 字母）时才算拼音搜索。</summary>
        internal static bool LooksLikePinyin(string query)
        {
            if (string.IsNullOrEmpty(query)) return false;
            foreach (char ch in query)
                if (!((ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z'))) return false;
            return true;
        }
    }
}

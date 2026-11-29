using System;
using System.Collections.Generic;

namespace MaoBingForge
{
    /// <summary>
    /// 势力**只读**工具（2026-11-29 玩家 纠正：本模组是「创造工具」，不该自建势力，只该复用别人的）。
    ///
    /// 为什么不自己注册一个 `FACTION_*`：
    ///   · 注册势力要往运行时 `storeReputations` 里塞条目、还要给四档 perk、
    ///     再接管 `rep_perk_<id>_*` 的本地化——这是「内容模组」的活，不是创作器的活；
    ///   · 玩家要的是「把我造的 NPC 挂到已有势力上」（原版的治安/教会/黑市…，或 ChemLab 的「药渣」），
    ///     不是凭空多出一个跟谁都没关系的势力。
    ///
    /// 于是这里只保留一件事：**从当前存档读出所有能挂的势力**。
    /// 依据（0.46D 反编译）：`StoreReputation.IsFactionValid` / `GetFactionNameByID` 都只查
    /// `PlayerStore.Instance.storeReputations`，没有硬编码白名单 → 表里有的就是真能用的。
    /// </summary>
    internal static class MbfNpcFaction
    {
        /// <summary>当前存档里的所有势力（原版 + 别的 mod 注册的），按显示名排序。</summary>
        internal static List<KeyValuePair<string, string>> ListAll()
        {
            var list = new List<KeyValuePair<string, string>>();
            try
            {
                var store = PlayerStore.Instance;
                if (store?.storeReputations == null) return list;

                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (var r in store.storeReputations)
                {
                    if (r == null || string.IsNullOrEmpty(r.factionId)) continue;
                    if (!seen.Add(r.factionId)) continue;
                    string disp = string.IsNullOrEmpty(r.factionDisplay) ? r.factionId : r.factionDisplay;
                    list.Add(new KeyValuePair<string, string>(r.factionId, disp));
                }
                list.Sort((a, b) => string.Compare(a.Value, b.Value, StringComparison.Ordinal));
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] faction list failed: " + ex.Message); }
            return list;
        }

        /// <summary>这个 id 现在有效吗（填错/别的 mod 被卸载时用来兜底）。</summary>
        internal static bool IsValid(string factionId)
        {
            if (string.IsNullOrEmpty(factionId)) return false;
            try
            {
                foreach (var kv in ListAll())
                    if (kv.Key == factionId) return true;
            }
            catch { }
            return false;
        }
    }
}

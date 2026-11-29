using System;
using System.Collections.Generic;
using HarmonyLib;

namespace MaoBingForge
{
    /// <summary>
    /// 客人「对话走完/介绍完毕」时上柜 —— 这是 ChemLab 种子贩子的原生做法：
    ///   `dlg.SetEndAction(() => { PlayerStore.Instance.AddDirectSellingItemToTable(...); c.OnIntroduced(); })`
    /// 所以我们也挂在 `StoreClient.OnIntroduced()`，与它同一时刻、同一路径，
    /// 对所有客人（原版 / mod）都成立，也不会碰入场动画。
    ///
    /// 同一时刻还做一件事：扫一遍柜台里「不属于玩家」的货，记成这位 NPC 自带的货，
    /// 这样 NPC 库存界面能看到「这个 NPC 到底卖什么」（原版客人也一样能记到）。
    /// </summary>
    [HarmonyPatch(typeof(StoreClient), nameof(StoreClient.OnIntroduced))]
    internal static class MbfNpcIntroducedHook
    {
        [HarmonyPostfix]
        private static void Postfix(StoreClient __instance)
        {
            try
            {
                if (__instance == null || string.IsNullOrEmpty(__instance.identifier)) return;

                // ① 记下该 NPC（以及刚摆上的）自带的货
                RecordCounterStock(__instance.identifier);

                // ② 如果这个 NPC 签了我们的售卖规则，再补上我们的自建物品
                if (MbfNpcSales.RulesFor(__instance.identifier).Count > 0)
                    MbfNpcSales.StockFor(__instance.identifier, "on introduced");
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] introduced hook failed: " + ex.Message); }
        }

        /// <summary>柜台里「不属于玩家」的物品 = 这位客人带来的货。</summary>
        static void RecordCounterStock(string npcId)
        {
            try
            {
                var front = EmporiumEntry.Instance?.frontInvinvElement;
                if (front?.childItems == null) return;

                var ids = new List<string>();
                foreach (var it in front.childItems)
                {
                    if (it == null || string.IsNullOrEmpty(it.identifier)) continue;
                    try { if (GeneralHelper.IsItemOwned(it)) continue; } catch { }
                    if (!ids.Contains(it.identifier)) ids.Add(it.identifier);
                }
                if (ids.Count == 0) return;

                MbfNpcSales.RecordNativeStock(npcId, ids);
                ModEntry.Log?.Log($"[MaoBingForge] stock seen: {npcId} brings {ids.Count} kind(s)");
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] record counter stock failed: " + ex.Message); }
        }
    }
}

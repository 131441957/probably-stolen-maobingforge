using System;
using HarmonyLib;

namespace MaoBingForge
{
    /// <summary>
    /// 抓所有客人的最可靠挂点：`StoreClientManager.AddClient(StoreClient)`。
    ///
    /// 原版客人从池子里取，mod 客人（如 ChemLab 的种子贩子）是
    /// `manager.AddClient(client)` 塞进队列的——两条路都经过这里，
    /// 而且此刻 identifier / displayName / sourceModId 都已经赋值完毕。
    ///
    /// （PortraitStudio 走的是另一条：patch StoreClient 构造 + 从 IL 里抓
    ///   GetLocalizedClientName 的参数来建角色表；我们只需要「谁是客人」，用 AddClient 就够。）
    /// </summary>
    [HarmonyPatch(typeof(StoreClientManager), nameof(StoreClientManager.AddClient))]
    internal static class MbfNpcHook
    {
        [HarmonyPostfix]
        private static void Postfix(StoreClient storeClient)
        {
            try
            {
                if (storeClient == null || string.IsNullOrEmpty(storeClient.identifier)) return;


                MbfNpcSales.RememberFromHook(storeClient);

                // 具体上柜改由 MbfNpcIntroducedHook（对话结束那刻，与 ChemLab 同一路径）负责。
                // 这里只做记录，避免在入队阶段动库存把客人挤出队列。
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] npc hook failed: " + ex.Message); }
        }
    }
}

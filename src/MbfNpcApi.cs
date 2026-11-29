using System;
using System.Collections.Generic;

namespace MaoBingForge
{
    /// <summary>
    /// 给外部/后续功能用的 NPC 库存 API。
    ///
    /// 例：
    ///   MbfNpcApi.RegisterStock("wio.chem_lab.inventor", "mbf_mb3", 2);
    ///   MbfNpcApi.NoteNpc("my_mod.my_trader", "我的商人");
    ///   var list = MbfNpcApi.GetStock("wio.chem_lab.inventor");
    ///
    /// 数据落在 `Data/npc_sales.json`（与界面共用同一份，改了立刻生效）。
    /// </summary>
    public static class MbfNpcApi
    {
        /// <summary>让某个 NPC 携带某物品来卖（count = 一次带几件）。</summary>
        public static bool RegisterStock(string npcId, string itemId, int count = 1)
        {
            if (string.IsNullOrEmpty(npcId) || string.IsNullOrEmpty(itemId)) return false;
            try { MbfNpcSales.Bind(npcId, itemId, count); return true; }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge][api] RegisterStock failed: " + ex.Message); return false; }
        }

        /// <summary>取消某个 NPC 携带该物品。</summary>
        public static bool UnregisterStock(string npcId, string itemId)
        {
            if (string.IsNullOrEmpty(npcId) || string.IsNullOrEmpty(itemId)) return false;
            try { MbfNpcSales.Unbind(npcId, itemId); return true; }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge][api] UnregisterStock failed: " + ex.Message); return false; }
        }

        /// <summary>这个 NPC 现在带哪些物品（itemId 列表）。</summary>
        public static List<string> GetStock(string npcId)
        {
            var list = new List<string>();
            try
            {
                MbfNpcSales.Load();
                foreach (var r in MbfNpcSales.Rules)
                    if (r.npcId == npcId && !string.IsNullOrEmpty(r.itemId)) list.Add(r.itemId);
            }
            catch { }
            return list;
        }

        /// <summary>已记录的 NPC id 列表。</summary>
        public static List<string> KnownNpcs()
        {
            var list = new List<string>();
            try
            {
                MbfNpcSales.Load();
                foreach (var n in MbfNpcSales.Known) if (n != null && !string.IsNullOrEmpty(n.id)) list.Add(n.id);
            }
            catch { }
            return list;
        }

        /// <summary>手动登记一个 NPC（不想等它真的出现时用，比如 mod 自己的商人）。</summary>
        public static bool NoteNpc(string npcId, string displayName = null)
        {
            if (string.IsNullOrEmpty(npcId)) return false;
            try { MbfNpcSales.NoteManual(npcId, displayName); return true; }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge][api] NoteNpc failed: " + ex.Message); return false; }
        }

        /// <summary>某个 NPC 是否会在生成时携带某物品。</summary>
        public static bool HasStock(string npcId, string itemId) => MbfNpcSales.IsBound(npcId, itemId);
    }
}

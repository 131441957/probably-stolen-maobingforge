using System;

namespace MaoBingForge
{
    /// <summary>
    /// 把自建物品挂进**原版掉宝系统**（0.46D 官方 mod 接口）。
    ///
    /// 机制（反编译核实）：
    ///   · `LootRegistry` 是「操作记录」模型——`RegisterTable/AddEntry/AddGroupEntry` 都只是往
    ///     `modId + id + weight` 的记录表里写一条，之后 `RebuildIfDirty()` 统一合并；
    ///   · 表（table）里装的是**物品 id + 权重**，组（group）里装的是**表 id + 权重**；
    ///   · 垃圾堆走的是 `LootRegistry.RollGroup("dumpingGroundTG")`（见 `DebrisHelper`）。
    ///
    /// 所以「可掉落」= 给自己建一张只含本物品的小表，再把这张表挂到 `dumpingGroundTG` 组上。
    /// 不去改别人的表，删物品时也只需清掉自己这两条记录。
    /// </summary>
    internal static class MbfLoot
    {
        /// <summary>垃圾堆组（`DebrisHelper.RollGroup` 用的就是这个 id）。</summary>
        internal const string Group = "dumpingGroundTG";

        /// <summary>物品出现在垃圾堆里的相对权重（原版一个表动辄上千，所以给个小数）。</summary>
        internal const float GroupWeight = 0.2f;

        internal static string TableOf(string itemId) => "mbf_loot_" + itemId;

        /// <summary>把物品挂进掉宝（可重复调用：重复注册同一张表是幂等的）。</summary>
        internal static void Attach(string itemId)
        {
            if (string.IsNullOrEmpty(itemId)) return;
            string table = TableOf(itemId);
            try
            {
                LootRegistry.RegisterTable(ModEntry.ModId, table, new[] { new LootEntry(itemId, 1f, ModEntry.ModId) });

                bool hasGroup = LootRegistry.HasGroup(Group);
                if (hasGroup) LootRegistry.AddGroupEntry(ModEntry.ModId, Group, table, GroupWeight);

                ModEntry.Log?.Log($"[MaoBingForge] loot: {itemId} -> {table}, group {Group}{(hasGroup ? "" : " (MISSING, 只登记了表)")}");
            }
            catch (Exception ex)
            {
                ModEntry.Log?.Warning("[MaoBingForge] loot attach failed (" + itemId + "): " + ex.Message);
            }
        }

        /// <summary>删物品时把自己那两条记录清掉，避免掉出「不存在的 id」。</summary>
        internal static void Detach(string itemId)
        {
            if (string.IsNullOrEmpty(itemId)) return;
            string table = TableOf(itemId);
            try
            {
                if (LootRegistry.HasGroup(Group)) LootRegistry.RemoveGroupEntry(ModEntry.ModId, Group, table);
                LootRegistry.ClearTable(ModEntry.ModId, table);
                ModEntry.Log?.Log("[MaoBingForge] loot cleared: " + itemId);
            }
            catch (Exception ex)
            {
                ModEntry.Log?.Warning("[MaoBingForge] loot detach failed (" + itemId + "): " + ex.Message);
            }
        }
    }
}

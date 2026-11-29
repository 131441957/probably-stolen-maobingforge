using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace MaoBingForge
{
    /// <summary>
    /// 让原版水培箱显示我们植物的「生长中」贴图。
    ///
    /// 为什么需要（0.46D）：`MachineHydroponic.Hydroponic()` 里是
    ///   `RenderHandler.LoadFromAtlas("Items/items_hydroponic_plant", harvestItemId + "_p")`
    /// —— 去**原版图集**按「收获物 id + _p」取图。我们的植物不在图集里 → 机器上空白。
    ///
    /// 做法（与 ChemLab / 工坊模组一致）：Postfix 包装 `getItemSpriteModifierForItemFunc`，
    /// 自己从 mod 贴图取，只在机器 STATE_WORKING 时显示；其他植物仍走原版分支。
    /// </summary>
    [HarmonyPatch(typeof(MachineHydroponic), "Hydroponic")]
    internal static class MbfGrowthSpritePatch
    {
        [HarmonyPostfix]
        private static void Postfix(GameItem __result)
        {
            try
            {
                if (__result == null) return;
                var native = __result.getItemSpriteModifierForItemFunc;

                __result.getItemSpriteModifierForItemFunc = item =>
                {
                    try
                    {
                        var slot = MachineHydroponic.GetInputSlot(item);
                        string seedId = slot?.childItem?.identifier;

                        if (MachineProgressHelper.GetMachineState(item) != "STATE_WORKING")
                            return native != null ? native(item) : new List<ItemSpriteModifier>();

                        int cw, ch;
                        CellsOf(item, out cw, out ch);
                        var sprite = MbfPlants.GrowthSpriteFor(seedId, cw, ch);
                        if (sprite == null)
                        {
                            WarnOnce(seedId);
                            return native != null ? native(item) : new List<ItemSpriteModifier>();
                        }

                        var list = new List<ItemSpriteModifier>();
                        list.Add(new ItemSpriteModifier(sprite, Vector2.zero, 0, false, 0, false, Color.white));
                        return list;
                    }
                    catch { return native != null ? native(item) : new List<ItemSpriteModifier>(); }
                };
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] growth sprite patch failed: " + ex.Message); }
        }

        /// <summary>机器自己占几格（形状由 Items/items_hydroponic_plant 的图决定，本机是 2x3）。</summary>
        static void CellsOf(GameItem machine, out int w, out int h)
        {
            w = 2; h = 3;
            try
            {
                var shape = machine?.modifiedShape;
                if (shape != null && shape.width > 0 && shape.height > 0) { w = shape.width; h = shape.height; }
            }
            catch { }
        }

        static readonly HashSet<string> _warned = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>同一个种子只抱怨一次，别每帧刷屏。</summary>
        static void WarnOnce(string seedId)
        {
            try
            {
                if (string.IsNullOrEmpty(seedId) || !_warned.Add(seedId)) return;
                ModEntry.Log?.Warning("[MaoBingForge] growth sprite missing for seed: " + seedId);
            }
            catch { }
        }
    }
}

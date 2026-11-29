using System;
using System.Collections.Generic;

namespace MaoBingForge
{
    /// <summary>
    /// 物品类型 tag / 原版类目 → 中英显示名。
    /// 游戏里的 tag 是全大写常量（ALCOHOL / ACCESS_CARD…），直接显示出来很丑；
    /// 这里给常见项配中英名，没配到的回退成「下划线换空格 + 首字母大写」。
    /// </summary>
    internal static class MbfItemTypes
    {
        // tag → (中文, English)
        static readonly Dictionary<string, (string zh, string en)> Tags =
            new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase)
            {
                { "WEAPON",            ("武器",   "Weapon") },
                { "GUN",               ("枪械",   "Gun") },
                { "MELEE",             ("近战武器", "Melee") },
                { "AMMUNITION",        ("弹药",   "Ammunition") },
                { "AMMO",              ("弹药",   "Ammo") },
                { "GUN_MOD",           ("枪械模组", "Gun mod") },
                { "MODIFIABLE",        ("可改装", "Modifiable") },
                { "MILITARY",          ("军需品", "Military") },
                { "ARMOR",             ("护甲",   "Armor") },
                { "CLOTHING",          ("衣物",   "Clothing") },
                { "ALCOHOL",           ("酒精",   "Alcohol") },
                { "BREVAGE",           ("饮料",   "Beverage") },
                { "DRINK",             ("饮品",   "Drink") },
                { "FOOD",              ("食物",   "Food") },
                { "MEDICAL",           ("医疗",   "Medical") },
                { "DRUG",              ("药品",   "Drug") },
                { "CHEMICAL",          ("化学品", "Chemical") },
                { "CHEMICAL_SUPPLIES", ("化学用品", "Chemical supplies") },
                { "BASIC_MATERIAL",    ("基础材料", "Basic material") },
                { "MATERIAL",          ("材料",   "Material") },
                { "CONTAINER",         ("容器",   "Container") },
                { "FURNITURE",         ("家具",   "Furniture") },
                { "EXPLOSIVE",         ("爆炸物", "Explosive") },
                { "TOOL",              ("工具",   "Tool") },
                { "ELECTRONICS",       ("电子件", "Electronics") },
                { "ALARM_MODULE",      ("警报模块", "Alarm module") },
                { "ACCESS_CARD",       ("门禁卡", "Access card") },
                { "KEY",               ("钥匙",   "Key") },
                { "ART",               ("艺术品", "Art") },
                { "VALUABLE",          ("贵重品", "Valuable") },
                { "SEED",              ("种子",   "Seed") },
                { "PLANT",             ("植物",   "Plant") },
                { "PAPER",             ("纸品",   "Paper") },
                { "TOBACCO",           ("烟草",   "Tobacco") },
                { "MONEY",             ("货币",   "Money") },
                { "JUNK",              ("废料",   "Junk") },
                { "LIQUID",            ("液体",   "Liquid") },
                { "CONTRABAND",        ("违禁品", "Contraband") },
                { "NARCOTIC",          ("麻醉品", "Narcotic") },
                { "POISON",            ("毒物",   "Poison") },
                { "RESTRICTED_1",      ("管制 1 级", "Restricted 1") },
                // ── 2026-11-29 补：这些才是 `TypeHelper` 里真实存在的类型 ──
                // 起因：物品提示里出现 `[Translation Error 'type_drug' in Mechanic]`——
                // 我们以前那张手写表混进了 DRUG/CHEMICAL/GUN 这类**游戏里不存在**的类型，
                // 游戏拿它去查 `type_<小写>` 的本地化就会报这个错。
                { "MELEE_WEAPON",      ("近战武器", "Melee weapon") },
                { "FIREARM",           ("枪械",   "Firearm") },
                { "MODDABLE",          ("可改装", "Moddable") },
                { "MUNITION",          ("军需品", "Munition") },
                { "SUBSTANCE",         ("物质",   "Substance") },
                { "HOUSEHOLD_GOOD",    ("日用品", "Household good") },
                { "DOCUMENT",          ("文件",   "Document") },
                { "STORAGE",           ("储物",   "Storage") },
                { "WATER",             ("水",     "Water") },
                { "WATER_RATION",      ("配给水", "Water ration") },
                { "WATER_PURIFICATION_SUPPLY", ("净水耗材", "Water purification supply") },
                { "OXYGEN_SUPPLY",     ("供氧耗材", "Oxygen supply") },
                { "PROCESSED_FOOD",    ("加工食品", "Processed food") },
                { "REFINED_MATERIAL",  ("精炼材料", "Refined material") },
                { "MODIFIED_SEED",     ("改良种子", "Modified seed") },
                { "MODULE",            ("模块",   "Module") },
                { "NODE",              ("节点",   "Node") },
                { "MACHINE",           ("机器",   "Machine") },
                { "ORGAN",             ("器官",   "Organ") },
                { "FILTER",            ("滤芯",   "Filter") },
                { "LOTTERY",           ("抽奖券", "Lottery") },
                { "SUPPLY_CRATE",      ("补给箱", "Supply crate") },
                { "MEDICAL_TOOL",      ("医疗工具", "Medical tool") },
                { "MAKESHIFT",         ("粗制",   "Makeshift") },
                { "LOWTECH",           ("低端",   "Low-tech") },
                { "MIDLINE",           ("中端",   "Mid-line") },
                { "HIGHEND",           ("高端",   "High-end") },
                { "RARE",              ("稀有",   "Rare") },
            };

        // 原版目录类目 → (中文, English)
        static readonly Dictionary<string, (string zh, string en)> Categories =
            new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase)
            {
                { "Meds",          ("药品",   "Meds") },
                { "Food",          ("食物",   "Food") },
                { "Misc",          ("杂物",   "Misc") },
                { "Guns",          ("枪械",   "Guns") },
                { "MeleeWeapon",   ("近战武器", "Melee") },
                { "Explosive",     ("爆炸物", "Explosives") },
                { "Container",     ("容器",   "Containers") },
                { "Furniture",     ("家具",   "Furniture") },
                { "Construction",  ("建材",   "Construction") },
                { "Armor",         ("护甲",   "Armor") },
                { "Amenities",     ("设施",   "Amenities") },
                { "Key",           ("钥匙",   "Keys") },
                { "Material",      ("材料",   "Materials") },
                { "Hydroponic",    ("水培",   "Hydroponics") },
                { "Husbandry",     ("畜牧",   "Husbandry") },
                { "Equipment",     ("装备",   "Equipment") },
                { "GunMod",        ("枪械模组", "Gun mods") },
                { "PlayerAbility", ("能力",   "Abilities") },
                { "Ship",          ("飞船",   "Ship") },
                { "NpcCharacter",  ("NPC",    "NPC") },
                { "PlayerCharacter",("角色",  "Character") },
                { "Character",     ("角色",   "Character") },
                { "Mod",           ("模组物品", "Mod items") },
                { "?",             ("未分类", "Uncategorized") },
            };

        internal static string TagLabel(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return "";
            if (Tags.TryGetValue(tag, out var v)) return MbfText.L(v.zh, v.en);
            return Pretty(tag);
        }

        internal static string CategoryLabel(string cat)
        {
            if (string.IsNullOrEmpty(cat)) return "";
            if (Categories.TryGetValue(cat, out var v)) return MbfText.L(v.zh, v.en);
            return Pretty(cat);
        }

        /// <summary>没配到的名字：下划线换空格、每词首字母大写。</summary>
        static string Pretty(string raw)
        {
            try
            {
                string s = raw.Replace('_', ' ').Trim();
                if (s.Length == 0) return raw;
                var parts = s.Split(' ');
                for (int i = 0; i < parts.Length; i++)
                {
                    if (parts[i].Length == 0) continue;
                    parts[i] = char.ToUpperInvariant(parts[i][0]) + parts[i].Substring(1).ToLowerInvariant();
                }
                return string.Join(" ", parts);
            }
            catch { return raw; }
        }

        static List<string> _realTags;

        /// <summary>
        /// 游戏里真实存在的物品类型（59 个）：来自 `TypeHelper` 的 63 个常量，
        /// 去掉 4 个查询元标签（`TYPE_TAG` / `ALL_TYPE` / `ALL_TYPE_EXCEPT_CONTRABAND` / `NOT_FOR_RESALE`）。
        ///
        /// 为什么**写死**而不是 `typeof(TypeHelper).GetFields(...)` 反射扫：
        /// 0.46D 扫描器把运行时反射记为 `reflection-external`，该能力 **2026-12-10 起硬拒**
        /// （现在只是 Retiring）。写死能把这个能力从本模组彻底摘掉；以后游戏加类型，
        /// 这里补一行即可。同时避免了「手写表混进 DRUG/CHEMICAL 这种不存在类型」的老坑
        /// （那会让物品提示变成 `[Translation Error 'type_drug' in Mechanic]`）。
        /// </summary>
        static readonly string[] RealTypes =
        {
            "FOOD", "MEDICAL", "MATERIAL", "HOUSEHOLD_GOOD", "SUBSTANCE", "WEAPON",
            "SUPPLY_CRATE", "TOOL", "MEDICAL_TOOL", "CONTRABAND",
            "RESTRICTED_1", "RESTRICTED_2", "RESTRICTED_3",
            "MAKESHIFT", "LOWTECH", "MIDLINE", "HIGHEND",
            "JUNK", "RARE", "LUXURY_ITEM", "ART",
            "WATER", "WATER_RATION", "FARMING_SUPPLIES", "CHEMICAL_SUPPLIES",
            "FRESH_FOOD", "PROCESSED_FOOD", "TREAT", "BREVAGE",
            "DOCUMENT", "ACCESS_CARD", "SEED", "MODIFIED_SEED",
            "BASIC_MATERIAL", "REFINED_MATERIAL", "ENERGY_CELL",
            "NARCOTIC", "POISON", "STORAGE",
            "WATER_PURIFICATION_SUPPLY", "OXYGEN_SUPPLY", "ALCOHOL",
            "MELEE_WEAPON", "FIREARM", "MODDABLE", "AMMUNITION", "MUNITION", "GUN_MOD",
            "MODULE", "NODE", "HYDROPONIC_MODULE", "ALARM_MODULE", "PRINTER_MODULE", "EVAPORATOR_MODULE",
            "MACHINE", "ORGAN", "ARMOR", "FILTER", "LOTTERY",
        };

        internal static List<string> AllTags()
        {
            if (_realTags != null) return _realTags;
            var list = new List<string>(RealTypes);
            list.Sort(StringComparer.OrdinalIgnoreCase);
            _realTags = list;
            ModEntry.Log?.Log($"[MaoBingForge] item types: {list.Count} (built-in list, no reflection)");
            return list;
        }

        /// <summary>是不是游戏认识的真实类型（存档/导入包里被塞了假类型时，用来挡住 SetGameItemType）。</summary>
        internal static bool IsRealType(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return false;
            foreach (var t in AllTags())
                if (string.Equals(t, tag, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>「附加标签」可选项：常被拿来叠加的分类（含违禁品）。</summary>
        static readonly string[] Extra =
        {
            "CONTRABAND", "NARCOTIC", "POISON", "ALCOHOL", "RESTRICTED_1",
            "JUNK", "RARE", "LUXURY_ITEM", "ACCESS_CARD", "FARMING_SUPPLIES",
            "FRESH_FOOD", "TREAT", "ENERGY_CELL", "BASIC_MATERIAL", "TOOL",
        };

        internal static List<string> ExtraTags() => new List<string>(Extra);
    }
}

using System;

namespace ShanHai.Core.World
{
    /// <summary>
    /// 《山海遗梦》6+1 中国风生态群落枚举。
    /// 对应《英灵神殿》的同心圆探索阶梯，并完全映射为上古山海志怪地貌。
    /// </summary>
    public enum BiomeType : byte
    {
        /// <summary>东海沧溟（深海与近海海域）</summary>
        Ocean = 0,

        /// <summary>T1 桃源翠野（新手出生圈：竹林、桃花、溪流缓坡）</summary>
        TaoYuan = 1,

        /// <summary>T2 幽篁古林（古松丘陵、铜锡矿脉、青铜古冢）</summary>
        YouHuang = 2,

        /// <summary>T3 云梦瘴泽（低洼泥潭、枯柳鬼火、玄铁沉庙）</summary>
        YunMeng = 3,

        /// <summary>T4 昆仑雪岭（高海拔冰峰峭壁、暴风雪、寒铁矿脉）</summary>
        KunLun = 4,

        /// <summary>T5 大漠丹霞（赤红丹霞岩柱、胡杨戈壁、乌金山匪寨）</summary>
        DaMo = 5,

        /// <summary>T6 云海仙嶂（喀斯特孤峰林立、浓厚仙瘴云海、灵石古宗）</summary>
        XianZhang = 6
    }

    /// <summary>
    /// 生态群落静态元数据配置（名称、难度阶位、视觉基准色）。
    /// </summary>
    public readonly struct BiomeInfo
    {
        public readonly BiomeType Type;
        public readonly string DisplayName;
        public readonly int Tier;
        public readonly byte ColorR;
        public readonly byte ColorG;
        public readonly byte ColorB;

        public BiomeInfo(BiomeType type, string displayName, int tier, byte r, byte g, byte b)
        {
            Type = type;
            DisplayName = displayName;
            Tier = tier;
            ColorR = r;
            ColorG = g;
            ColorB = b;
        }
    }

    /// <summary>
    /// 生态群落基础属性查询表。
    /// </summary>
    public static class BiomeCatalog
    {
        public static BiomeInfo GetInfo(BiomeType biome)
        {
            switch (biome)
            {
                case BiomeType.TaoYuan:
                    return new BiomeInfo(biome, "桃源翠野", 1, 114, 176, 98);
                case BiomeType.YouHuang:
                    return new BiomeInfo(biome, "幽篁古林", 2, 46, 99, 76);
                case BiomeType.YunMeng:
                    return new BiomeInfo(biome, "云梦瘴泽", 3, 88, 97, 74);
                case BiomeType.KunLun:
                    return new BiomeInfo(biome, "昆仑雪岭", 4, 224, 234, 242);
                case BiomeType.DaMo:
                    return new BiomeInfo(biome, "大漠丹霞", 5, 196, 134, 78);
                case BiomeType.XianZhang:
                    return new BiomeInfo(biome, "云海仙嶂", 6, 112, 104, 152);
                case BiomeType.Ocean:
                default:
                    return new BiomeInfo(BiomeType.Ocean, "东海沧溟", 0, 32, 82, 114);
            }
        }
    }
}

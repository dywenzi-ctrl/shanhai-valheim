using System;

namespace ShanHai.Core.Gameplay
{
    /// <summary>
    /// 伤害抗性档位（精确对标 Valheim 5 档倍率体系）。
    /// </summary>
    public enum DamageModifier : byte
    {
        Normal = 0,
        Resistant = 1,
        Weak = 2,
        Immune = 3,
        VeryWeak = 4
    }

    /// <summary>
    /// 统一伤害类型集合：将战斗伤害（钝/斩/刺/元素）与采集伤害（伐木/采矿）合为单一管道。
    /// </summary>
    public struct DamageTypes
    {
        public float Blunt;
        public float Slash;
        public float Pierce;
        public float Chop;
        public float Pickaxe;
        public float Fire;
        public float Frost;
        public float Lightning;
        public float Poison;
        public float Spirit;

        public float TotalCombatDamage =>
            Blunt + Slash + Pierce + Fire + Frost + Lightning + Poison + Spirit;

        public float TotalAll => TotalCombatDamage + Chop + Pickaxe;

        public DamageTypes Scale(float multiplier)
        {
            return new DamageTypes
            {
                Blunt = Blunt * multiplier,
                Slash = Slash * multiplier,
                Pierce = Pierce * multiplier,
                Chop = Chop * multiplier,
                Pickaxe = Pickaxe * multiplier,
                Fire = Fire * multiplier,
                Frost = Frost * multiplier,
                Lightning = Lightning * multiplier,
                Poison = Poison * multiplier,
                Spirit = Spirit * multiplier
            };
        }
    }

    /// <summary>
    /// 实体抗性配置表（例如：古冢尸傀弱钝击与正气、免疫瘴毒；雪岭冰兽抗寒弱火）。
    /// </summary>
    public struct DamageResistances
    {
        public DamageModifier Blunt;
        public DamageModifier Slash;
        public DamageModifier Pierce;
        public DamageModifier Fire;
        public DamageModifier Frost;
        public DamageModifier Lightning;
        public DamageModifier Poison;
        public DamageModifier Spirit;

        public static float ToMultiplier(DamageModifier modifier)
        {
            switch (modifier)
            {
                case DamageModifier.VeryWeak: return 2.0f;
                case DamageModifier.Weak: return 1.5f;
                case DamageModifier.Resistant: return 0.5f;
                case DamageModifier.Immune: return 0.0f;
                case DamageModifier.Normal:
                default: return 1.0f;
            }
        }
    }

    /// <summary>
    /// 统一伤害数据包（对应 Valheim HitData）。
    /// 无论是玩家挥剑、妖兽扑击、砍伐竹木、敲碎青石还是环境坠落，全部经由此结构结算。
    /// </summary>
    public struct HitData
    {
        public DamageTypes Damage;
        public int ToolTier;
        public float PushForce;
        public float StaggerMultiplier;
        public WorldFaction AttackerFaction;
        public float DirX;
        public float DirY;
        public float DirZ;

        public static HitData CreateMeleeSlash(float slashDamage, WorldFaction faction, float pushForce = 4f)
        {
            return new HitData
            {
                Damage = new DamageTypes { Slash = slashDamage },
                ToolTier = 1,
                PushForce = pushForce,
                StaggerMultiplier = 1f,
                AttackerFaction = faction
            };
        }

        public static HitData CreateChop(float chopDamage, int toolTier = 0)
        {
            return new HitData
            {
                Damage = new DamageTypes { Chop = chopDamage },
                ToolTier = toolTier,
                StaggerMultiplier = 0f,
                AttackerFaction = WorldFaction.Player
            };
        }

        public static HitData CreatePickaxe(float pickaxeDamage, int toolTier = 0)
        {
            return new HitData
            {
                Damage = new DamageTypes { Pickaxe = pickaxeDamage },
                ToolTier = toolTier,
                StaggerMultiplier = 0f,
                AttackerFaction = WorldFaction.Player
            };
        }
    }

    /// <summary>
    /// 伤害管线最终结算结果。
    /// </summary>
    public struct HitResolution
    {
        public float RawAfterResistance;
        public float FinalHealthLoss;
        public float StaminaCost;
        public bool Parried;
        public bool TargetStaggered;
        public bool AttackerStaggered;
    }

    /// <summary>
    /// Valheim 风格统一战斗伤害管线解算器：
    /// 1. 抗性倍率修正（2.0x / 1.5x / 1.0x / 0.5x / 0x）；
    /// 2. 失衡态 2.0x 易伤加成；
    /// 3. 格挡与 0.25s 精准弹反（免伤、零耗耐、反震攻击者失衡）；
    /// 4. Valheim 经典非线性护甲衰减公式；
    /// 5. 40% 最大气血失衡判定。
    /// </summary>
    public static class HitResolver
    {
        /// <summary>
        /// 计算 Valheim 经典非线性护甲减伤后伤害。
        /// - Armor &lt; raw / 2 : raw - Armor
        /// - Armor &gt;= raw / 2 : (raw / (Armor * 4)) * raw
        /// </summary>
        public static float ApplyArmor(float rawDamage, float armor)
        {
            if (rawDamage <= 0f) return 0f;
            if (armor <= 0f) return rawDamage;

            if (armor < rawDamage * 0.5f)
            {
                return rawDamage - armor;
            }
            return (rawDamage / (armor * 4f)) * rawDamage;
        }

        /// <summary>
        /// 按目标抗性表修正各项战斗伤害并汇总原始总伤害。
        /// </summary>
        public static float ComputeModifiedCombatDamage(in DamageTypes dmg, in DamageResistances res)
        {
            float sum = 0f;
            sum += dmg.Blunt * DamageResistances.ToMultiplier(res.Blunt);
            sum += dmg.Slash * DamageResistances.ToMultiplier(res.Slash);
            sum += dmg.Pierce * DamageResistances.ToMultiplier(res.Pierce);
            sum += dmg.Fire * DamageResistances.ToMultiplier(res.Fire);
            sum += dmg.Frost * DamageResistances.ToMultiplier(res.Frost);
            sum += dmg.Lightning * DamageResistances.ToMultiplier(res.Lightning);
            sum += dmg.Poison * DamageResistances.ToMultiplier(res.Poison);
            sum += dmg.Spirit * DamageResistances.ToMultiplier(res.Spirit);
            return sum;
        }

        /// <summary>
        /// 执行完整的一击战斗结算。
        /// </summary>
        public static HitResolution ResolveCombatHit(
            in HitData hit,
            in DamageResistances resistances,
            float targetArmor,
            float targetMaxHealth,
            bool targetCurrentlyStaggered,
            bool targetBlocking,
            float blockPower,
            float parryBonusMultiplier,
            float blockElapsedSeconds)
        {
            var res = new HitResolution();

            float modified = ComputeModifiedCombatDamage(in hit.Damage, in resistances);
            if (targetCurrentlyStaggered)
            {
                modified *= CombatRules.StaggerDamageMultiplier;
            }
            res.RawAfterResistance = modified;

            if (modified <= 0f)
            {
                return res;
            }

            float postBlock = modified;
            if (targetBlocking && !targetCurrentlyStaggered)
            {
                CombatRules.ResolveBlockOrParry(
                    modified,
                    blockPower,
                    parryBonusMultiplier,
                    blockElapsedSeconds,
                    out postBlock,
                    out bool parried,
                    out float staminaCost);

                res.Parried = parried;
                res.StaminaCost = staminaCost;
                if (parried)
                {
                    res.AttackerStaggered = true;
                    res.FinalHealthLoss = 0f;
                    return res;
                }
            }

            float finalDamage = ApplyArmor(postBlock, targetArmor);
            res.FinalHealthLoss = finalDamage;

            float staggerAmount = finalDamage * (hit.StaggerMultiplier > 0f ? hit.StaggerMultiplier : 1f);
            res.TargetStaggered = !targetCurrentlyStaggered &&
                                  CombatRules.ShouldStaggerPlayer(staggerAmount, targetMaxHealth);
            return res;
        }
    }
}

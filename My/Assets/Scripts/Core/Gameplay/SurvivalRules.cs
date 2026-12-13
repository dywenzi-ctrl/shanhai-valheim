using System;
using System.Collections.Generic;
using ShanHai.Core.Math;

namespace ShanHai.Core.Gameplay
{
    /// <summary>
    /// 中式膳食类型（红=气血、黄=体力、白=药膳均衡）。
    /// </summary>
    public enum FoodCategory : byte
    {
        HealthFocused = 0,
        StaminaFocused = 1,
        Balanced = 2
    }

    /// <summary>
    /// 膳食静态配置。
    /// </summary>
    public readonly struct FoodRecipe
    {
        public readonly string Id;
        public readonly string Name;
        public readonly FoodCategory Category;
        public readonly float MaxHealthBonus;
        public readonly float MaxStaminaBonus;
        public readonly float HealthRegenPerTick;
        public readonly float DurationSeconds;

        public FoodRecipe(string id, string name, FoodCategory category, float maxHp, float maxStamina, float regen, float durationSec)
        {
            Id = id;
            Name = name;
            Category = category;
            MaxHealthBonus = maxHp;
            MaxStaminaBonus = maxStamina;
            HealthRegenPerTick = regen;
            DurationSeconds = durationSec;
        }
    }

    /// <summary>
    /// 运行时激活的膳食槽位（遵循 Valheim 平滑时间衰减规则，绝不饿死，仅降上限）。
    /// </summary>
    public struct ActiveFoodSlot
    {
        public FoodRecipe Recipe;
        public float RemainingSeconds;

        /// <summary>
        /// Valheim 经典衰减曲线：随着剩余时间缩短，提供的血量/耐力增益平滑衰减（采用 sqrt 曲线让前半段保持饱满）。
        /// </summary>
        public float CurrentEffectiveness =>
            Recipe.DurationSeconds > 0f
                ? (float)System.Math.Sqrt(FastNoise.Clamp01(RemainingSeconds / Recipe.DurationSeconds))
                : 0f;
    }

    /// <summary>
    /// 三槽中式膳食管理器（不可同时吃两份相同菜肴，鼓励多元搭配）。
    /// </summary>
    public sealed class FoodStatusManager
    {
        public const float BaseMaxHealth = 25f;
        public const float BaseMaxStamina = 75f;
        public const int MaxFoodSlots = 3;

        private readonly List<ActiveFoodSlot> _slots = new List<ActiveFoodSlot>(MaxFoodSlots);

        public IReadOnlyList<ActiveFoodSlot> ActiveSlots => _slots;

        public bool TryEat(FoodRecipe recipe)
        {
            for (int i = 0; i < _slots.Count; i++)
            {
                if (_slots[i].Recipe.Id == recipe.Id)
                {
                    // 允许在剩余时间低于一半时“补吃刷新”
                    if (_slots[i].RemainingSeconds < recipe.DurationSeconds * 0.5f)
                    {
                        var updated = _slots[i];
                        updated.RemainingSeconds = recipe.DurationSeconds;
                        _slots[i] = updated;
                        return true;
                    }
                    return false;
                }
            }

            if (_slots.Count >= MaxFoodSlots)
            {
                return false;
            }

            _slots.Add(new ActiveFoodSlot
            {
                Recipe = recipe,
                RemainingSeconds = recipe.DurationSeconds
            });
            return true;
        }

        // 加载存档时不触发补吃刷新，也不让一份膳食占用多个槽位。
        internal void Restore(FoodRecipe recipe, float remaining)
        {
            if (!(remaining > 0 && remaining <= recipe.DurationSeconds) || _slots.Count >= MaxFoodSlots) return;
            foreach (var slot in _slots)
                if (slot.Recipe.Id == recipe.Id) return;
            _slots.Add(new ActiveFoodSlot { Recipe = recipe, RemainingSeconds = remaining });
        }

        public void Tick(float deltaSeconds)
        {
            for (int i = _slots.Count - 1; i >= 0; i--)
            {
                var slot = _slots[i];
                slot.RemainingSeconds -= deltaSeconds;
                if (slot.RemainingSeconds <= 0f)
                {
                    _slots.RemoveAt(i);
                }
                else
                {
                    _slots[i] = slot;
                }
            }
        }

        public float ComputeMaxHealth()
        {
            float total = BaseMaxHealth;
            for (int i = 0; i < _slots.Count; i++)
            {
                total += _slots[i].Recipe.MaxHealthBonus * _slots[i].CurrentEffectiveness;
            }
            return total;
        }

        public float ComputeMaxStamina()
        {
            float total = BaseMaxStamina;
            for (int i = 0; i < _slots.Count; i++)
            {
                total += _slots[i].Recipe.MaxStaminaBonus * _slots[i].CurrentEffectiveness;
            }
            return total;
        }
    }

    /// <summary>
    /// 战斗格挡、0.25s 精准弹反与失衡判定规则（精确复刻 Valheim 战斗手感核心数值）。
    /// </summary>
    public static class CombatRules
    {
        public const float ParryWindowSeconds = 0.25f;
        public const float StaggerDamageMultiplier = 2.0f;
        public const float PlayerStaggerHealthRatio = 0.40f;

        /// <summary>
        /// 计算格挡/弹反结算结果。
        /// </summary>
        public static void ResolveBlockOrParry(
            float incomingDamage,
            float baseBlockPower,
            float parryBonusMultiplier,
            float blockElapsedSeconds,
            out float damageTaken,
            out bool parrySucceeded,
            out float staminaCost)
        {
            bool inParryWindow = blockElapsedSeconds >= 0f && blockElapsedSeconds <= ParryWindowSeconds;
            float effectivePower = inParryWindow
                ? baseBlockPower * parryBonusMultiplier
                : baseBlockPower;

            if (inParryWindow && incomingDamage <= effectivePower)
            {
                // 精准弹反成功：完全免伤、零耐力消耗、立刻震晕攻击者触发 2x 失衡易伤
                damageTaken = 0f;
                parrySucceeded = true;
                staminaCost = 0f;
                return;
            }

            parrySucceeded = false;
            damageTaken = incomingDamage > effectivePower ? incomingDamage - effectivePower : 0f;
            staminaCost = 10f + (incomingDamage * 0.2f);
        }

        /// <summary>
        /// 判断角色是否因单次或短时累计未减免伤害达到最大生命的 40% 而进入失衡状态。
        /// </summary>
        public static bool ShouldStaggerPlayer(float accumulatedUnmitigatedDamage, float currentMaxHealth)
        {
            return currentMaxHealth > 0f && accumulatedUnmitigatedDamage >= currentMaxHealth * PlayerStaggerHealthRatio;
        }

        /// <summary>
        /// 计算安居度对应的“静养（Rested）”Buff 时长（单位：秒）。
        /// 公式：(7 + 安居度) 分钟。
        /// </summary>
        public static float ComputeRestedDurationSeconds(int comfortLevel)
        {
            int clamped = comfortLevel < 0 ? 0 : comfortLevel;
            return (7 + clamped) * 60f;
        }
    }

    /// <summary>
    /// 世界生态多派系定义（驱动非玩家介入的自发领地内斗与涌现玩法）。
    /// </summary>
    public enum WorldFaction : byte
    {
        Player = 0,
        WildlifePeaceful = 1,   // 野鹿、玄鹤等温顺野兽
        ForestSpirits = 2,      // 桃源/古林山精、竹妖
        TombUndead = 3,         // 青铜古冢尸傀、云梦水煞
        Bandits = 4,            // 荒原山匪、沙匪
        KunLunBeasts = 5,       // 昆仑雪狼、寒冰异兽
        Boss = 6                // 镇守妖王
    }

    /// <summary>
    /// 生态派系关系矩阵：决定两类生物在野外偶遇时是否自动爆发派系冲突。
    /// </summary>
    public static class FactionMatrix
    {
        public static bool IsHostile(WorldFaction a, WorldFaction b)
        {
            if (a == b)
            {
                return false;
            }

            // 温顺野生动物只会被捕食者攻击，不主动挑衅
            if (a == WorldFaction.WildlifePeaceful)
            {
                return false;
            }

            // 玩家与所有敌对派系互相敌对（温顺动物除外）
            if (a == WorldFaction.Player || b == WorldFaction.Player)
            {
                return a != WorldFaction.WildlifePeaceful && b != WorldFaction.WildlifePeaceful;
            }

            // 妖王与古冢亡灵不互打，但山精/亡灵/山匪/昆仑异兽之间跨生态相遇自动开战（涌现内斗！）
            if (a == WorldFaction.Boss || b == WorldFaction.Boss)
            {
                return false;
            }

            return true;
        }
    }
}

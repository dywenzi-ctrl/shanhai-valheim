using System;
using System.Collections.Generic;
using ShanHai.Core.Math;

namespace ShanHai.Core.World
{
    /// <summary>
    /// 30 分钟昼夜节律与全局风场时钟（对应 Valheim EnvMan 核心时间与风场模型）。
    /// - 单日总长 1800 秒：前 21 分钟（70%）为白昼，后 9 分钟（30%）为黑夜；
    /// - 确定性全局风向矢量同时供植被摇曳、烟雨倾斜与后续东海帆船航行共享。
    /// </summary>
    public readonly struct EnvStateSnapshot
    {
        public readonly int DayNumber;
        /// <summary>当天归一化时刻 [0, 1)，0.0=日出，0.35=正午，0.70=日落，0.85=午夜。</summary>
        public readonly float DayFraction;
        public readonly bool IsNight;
        /// <summary>太阳俯仰角（度），白昼 [6°, 62°]，夜间低于地平线 [-35°, 0°]。</summary>
        public readonly float SunElevationDeg;
        /// <summary>太阳方位角（度），自东向西连续运转。</summary>
        public readonly float SunAzimuthDeg;
        /// <summary>光照强度系数 [0.12, 1.0]。</summary>
        public readonly float DaylightFactor;
        public readonly float WindDirX;
        public readonly float WindDirZ;
        public readonly float WindStrength;

        public EnvStateSnapshot(
            int dayNumber, float dayFraction, bool isNight,
            float sunElevationDeg, float sunAzimuthDeg, float daylightFactor,
            float windDirX, float windDirZ, float windStrength)
        {
            DayNumber = dayNumber;
            DayFraction = dayFraction;
            IsNight = isNight;
            SunElevationDeg = sunElevationDeg;
            SunAzimuthDeg = sunAzimuthDeg;
            DaylightFactor = daylightFactor;
            WindDirX = windDirX;
            WindDirZ = windDirZ;
            WindStrength = windStrength;
        }
    }

    public static class EnvClock
    {
        public const double FullDaySeconds = 1800.0; // 30 分钟一昼夜
        public const float DaytimeShare = 0.70f;     // 21 分钟白昼 / 9 分钟黑夜

        public static EnvStateSnapshot Evaluate(double elapsedWorldSeconds, int worldSeed)
        {
            double clamped = elapsedWorldSeconds < 0 ? 0 : elapsedWorldSeconds;
            int day = (int)(clamped / FullDaySeconds) + 1;
            float frac = (float)((clamped % FullDaySeconds) / FullDaySeconds);

            bool isNight = frac >= DaytimeShare;
            float elevation;
            float azimuth;
            float daylight;

            if (!isNight)
            {
                float dayT = frac / DaytimeShare; // 0(晨) -> 0.5(午) -> 1(暮)
                float arc = (float)System.Math.Sin(dayT * System.Math.PI);
                elevation = FastNoise.Lerp(8f, 62f, arc);
                azimuth = FastNoise.Lerp(-85f, 95f, dayT);
                daylight = FastNoise.Clamp(0.28f + arc * 0.72f, 0.25f, 1.0f);
            }
            else
            {
                float nightT = (frac - DaytimeShare) / (1f - DaytimeShare);
                float dip = (float)System.Math.Sin(nightT * System.Math.PI);
                elevation = FastNoise.Lerp(-4f, -34f, dip);
                azimuth = FastNoise.Lerp(95f, 275f, nightT);
                daylight = FastNoise.Lerp(0.24f, 0.12f, dip);
            }

            // 确定性平滑风场（每 2 分钟缓变，供东海抢风与竹林摇曳使用）
            float wt = (float)(clamped * 0.0045);
            float windAngle = FastNoise.Perlin2D(wt, 1.37f, worldSeed + 7001) * (float)(System.Math.PI * 2.0);
            float windStrength = FastNoise.Clamp(0.45f + FastNoise.Perlin2D(wt * 0.7f, 7.11f, worldSeed + 7009) * 0.55f, 0.1f, 1.0f);

            return new EnvStateSnapshot(
                day, frac, isNight,
                elevation, azimuth, daylight,
                (float)System.Math.Cos(windAngle),
                (float)System.Math.Sin(windAngle),
                windStrength);
        }
    }

    /// <summary>
    /// 建筑基础设施防刷怪抑制圈（对应 Valheim 工作台/篝火/床铺 20m 抑怪机制）。
    /// </summary>
    public readonly struct SpawnSuppressionZone
    {
        public readonly float X;
        public readonly float Z;
        public readonly float Radius;

        public SpawnSuppressionZone(float x, float z, float radius = 20f)
        {
            X = x;
            Z = z;
            Radius = radius;
        }
    }

    /// <summary>
    /// 数据驱动刷怪配置表项（对应 Valheim SpawnSystem.SpawnData）。
    /// </summary>
    public sealed class SpawnRule
    {
        public string CreatureId;
        public string DisplayName;
        public BiomeType Biome;
        public bool SpawnDay = true;
        public bool SpawnNight = true;
        public float MinAltitude = 1.5f;
        public float MaxAltitude = 90f;
        public int MaxActiveNearPlayer = 3;
        public string RequiredGlobalKey;
        public string ForbiddenGlobalKey;
    }

    /// <summary>
    /// 动态生物刷怪决策器（对应 Valheim SpawnSystem 核心筛选与 20m 抑怪逻辑）。
    /// </summary>
    public static class SpawnPlanner
    {
        public const float DefaultSuppressionRadius = 20f;
        public const float DefaultMinRingDistance = 24f;
        public const float DefaultMaxRingDistance = 56f;

        /// <summary>
        /// 判定某坐标是否落入任意玩家基础设施的抑怪安全圈内。
        /// </summary>
        public static bool IsSuppressed(float x, float z, IReadOnlyList<SpawnSuppressionZone> zones)
        {
            if (zones == null) return false;
            for (int i = 0; i < zones.Count; i++)
            {
                float dx = x - zones[i].X;
                float dz = z - zones[i].Z;
                float r = zones[i].Radius;
                if (dx * dx + dz * dz <= r * r)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 校验一条刷怪规则在当前生态、昼夜、海拔与全局进度旗标下是否允许生效。
        /// </summary>
        public static bool CanSpawnRuleApply(
            SpawnRule rule,
            BiomeType biome,
            float altitude,
            bool isNight,
            ISet<string> globalKeys)
        {
            if (rule == null || rule.Biome != biome) return false;
            if (isNight && !rule.SpawnNight) return false;
            if (!isNight && !rule.SpawnDay) return false;
            if (altitude < rule.MinAltitude || altitude > rule.MaxAltitude) return false;

            if (!string.IsNullOrEmpty(rule.RequiredGlobalKey) &&
                (globalKeys == null || !globalKeys.Contains(rule.RequiredGlobalKey)))
            {
                return false;
            }

            if (!string.IsNullOrEmpty(rule.ForbiddenGlobalKey) &&
                globalKeys != null && globalKeys.Contains(rule.ForbiddenGlobalKey))
            {
                return false;
            }

            return true;
        }

        /// <summary>
        /// 在玩家周围环形区域 [minDist, maxDist] 尝试寻找一个合法的野外刷新点（自动避开海洋、陡坡与 20m 抑怪圈）。
        /// </summary>
        public static bool TryFindSpawnPoint(
            WorldGenerator generator,
            SpawnRule rule,
            float playerX,
            float playerZ,
            bool isNight,
            ISet<string> globalKeys,
            IReadOnlyList<SpawnSuppressionZone> suppressionZones,
            Random rng,
            out float spawnX,
            out float spawnY,
            out float spawnZ,
            float minDist = DefaultMinRingDistance,
            float maxDist = DefaultMaxRingDistance,
            int maxAttempts = 16)
        {
            spawnX = spawnY = spawnZ = 0f;
            if (generator == null || rule == null || rng == null) return false;

            for (int i = 0; i < maxAttempts; i++)
            {
                float angle = (float)(rng.NextDouble() * System.Math.PI * 2.0);
                float dist = minDist + (float)rng.NextDouble() * (maxDist - minDist);
                float cx = playerX + (float)System.Math.Cos(angle) * dist;
                float cz = playerZ + (float)System.Math.Sin(angle) * dist;

                if (IsSuppressed(cx, cz, suppressionZones))
                {
                    continue;
                }

                float cy = generator.GetHeightAndBiome(cx, cz, out BiomeType biome);
                if (!CanSpawnRuleApply(rule, biome, cy, isNight, globalKeys))
                {
                    continue;
                }

                if (generator.EstimateSlope(cx, cz, 2f) > 0.65f)
                {
                    continue;
                }

                spawnX = cx;
                spawnY = cy;
                spawnZ = cz;
                return true;
            }

            return false;
        }
    }

    /// <summary>
    /// 袭击事件定义（对应 Valheim RandEventSystem）。
    /// 严格受 GlobalKeys 进度门槛控制，避免新手期被高阶妖兽袭击拆家。
    /// </summary>
    public sealed class RaidEventDefinition
    {
        public string Id;
        public string WarningBanner;
        public string RequiredGlobalKey;
        public string ForbiddenGlobalKey;
        public float DurationSeconds = 90f;
        public BiomeType AllowedBiome = BiomeType.TaoYuan;
    }

    public static class RaidPlanner
    {
        /// <summary>Valheim 默认袭击检定间隔（46 分钟 = 2760 秒）。</summary>
        public const double DefaultCheckIntervalSeconds = 2760.0;
        /// <summary>默认单次检定触发概率（20%）。</summary>
        public const double DefaultTriggerChance = 0.20;

        public static List<RaidEventDefinition> GetEligibleRaids(
            IReadOnlyList<RaidEventDefinition> catalog,
            BiomeType playerBiome,
            ISet<string> globalKeys)
        {
            var list = new List<RaidEventDefinition>();
            if (catalog == null) return list;

            for (int i = 0; i < catalog.Count; i++)
            {
                var evt = catalog[i];
                if (evt.AllowedBiome != playerBiome) continue;
                if (!string.IsNullOrEmpty(evt.RequiredGlobalKey) &&
                    (globalKeys == null || !globalKeys.Contains(evt.RequiredGlobalKey)))
                {
                    continue;
                }
                if (!string.IsNullOrEmpty(evt.ForbiddenGlobalKey) &&
                    globalKeys != null && globalKeys.Contains(evt.ForbiddenGlobalKey))
                {
                    continue;
                }
                list.Add(evt);
            }
            return list;
        }

        public static bool TryRollRaid(
            IReadOnlyList<RaidEventDefinition> catalog,
            BiomeType playerBiome,
            ISet<string> globalKeys,
            double secondsSinceLastCheck,
            Random rng,
            out RaidEventDefinition triggered)
        {
            triggered = null;
            if (secondsSinceLastCheck < DefaultCheckIntervalSeconds) return false;
            if (rng.NextDouble() >= DefaultTriggerChance) return false;

            var eligible = GetEligibleRaids(catalog, playerBiome, globalKeys);
            if (eligible.Count == 0) return false;

            triggered = eligible[rng.Next(eligible.Count)];
            return true;
        }
    }
}

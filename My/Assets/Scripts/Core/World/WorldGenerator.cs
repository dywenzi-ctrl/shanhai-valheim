using System;
using System.Collections.Generic;
using ShanHai.Core.Math;

namespace ShanHai.Core.World
{
    /// <summary>
    /// 2D 整数区块坐标（对应 64m × 64m 的 Zone）。
    /// </summary>
    public readonly struct ZoneCoord : IEquatable<ZoneCoord>
    {
        public readonly int X;
        public readonly int Z;

        public ZoneCoord(int x, int z)
        {
            X = x;
            Z = z;
        }

        public bool Equals(ZoneCoord other) => X == other.X && Z == other.Z;
        public override bool Equals(object obj) => obj is ZoneCoord other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                return (X * 397) ^ Z;
            }
        }

        public override string ToString() => $"({X}, {Z})";
    }

    /// <summary>
    /// 河流控制线段（用于运行时快速计算点到河道的距离并下切河床）。
    /// </summary>
    public readonly struct RiverSegment
    {
        public readonly float Ax;
        public readonly float Az;
        public readonly float Bx;
        public readonly float Bz;
        public readonly float Width;

        public RiverSegment(float ax, float az, float bx, float bz, float width)
        {
            Ax = ax;
            Az = az;
            Bx = bx;
            Bz = bz;
            Width = width;
        }
    }

    /// <summary>
    /// 世界大型兴趣点（Location）类型枚举：每个 64m 区块最多放置 1 个。
    /// </summary>
    public enum LocationType : byte
    {
        /// <summary>建木中心出生祭坛（固定于世界原点）</summary>
        JianMuAltar = 0,
        /// <summary>T1 妖王祭坛：赤角山君</summary>
        BossAltar_T1 = 1,
        /// <summary>T2 妖王祭坛：百年古槐妖</summary>
        BossAltar_T2 = 2,
        /// <summary>T3 妖王祭坛：腐骨水煞</summary>
        BossAltar_T3 = 3,
        /// <summary>T4 妖王祭坛：玄冰应龙</summary>
        BossAltar_T4 = 4,
        /// <summary>T5 妖王祭坛：赤焰石傀王</summary>
        BossAltar_T5 = 5,
        /// <summary>T6 妖王祭坛：上古剑傀</summary>
        BossAltar_T6 = 6,
        /// <summary>T2 高空地宫入口：青铜古冢</summary>
        Dungeon_BronzeTomb = 10,
        /// <summary>T3 高空地宫入口：沉没古刹</summary>
        Dungeon_SunkenTemple = 11,
        /// <summary>山野遗迹：废弃竹舍 / 荒村</summary>
        Ruin_Village = 20,
        /// <summary>行脚货郎营地</summary>
        MerchantCamp = 30
    }

    /// <summary>
    /// 已生成的世界兴趣点实例记录（仅存极轻量坐标元数据，踏入区块再实例化模型）。
    /// </summary>
    public readonly struct WorldLocation
    {
        public readonly LocationType Type;
        public readonly ZoneCoord Zone;
        public readonly float X;
        public readonly float Y;
        public readonly float Z;
        public readonly BiomeType Biome;

        public WorldLocation(LocationType type, ZoneCoord zone, float x, float y, float z, BiomeType biome)
        {
            Type = type;
            Zone = zone;
            X = x;
            Y = y;
            Z = z;
            Biome = biome;
        }
    }

    /// <summary>
    /// 顶点四通道地表生态混合权重（直接对应 Shader 顶点色 RGBA）。
    /// R: 草地/青绿苔原, G: 泥土/瘴泽, B: 岩石/丹霞/雪地, A: 沙滩/河床。
    /// </summary>
    public readonly struct SurfaceWeights
    {
        public readonly float R;
        public readonly float G;
        public readonly float B;
        public readonly float A;

        public SurfaceWeights(float r, float g, float b, float a)
        {
            float sum = r + g + b + a;
            if (sum > 1e-5f)
            {
                float inv = 1f / sum;
                R = r * inv;
                G = g * inv;
                B = b * inv;
                A = a * inv;
            }
            else
            {
                R = 1f;
                G = 0f;
                B = 0f;
                A = 0f;
            }
        }
    }

    /// <summary>
    /// 《山海遗梦》纯数学确定性大世界生成器（对应 Valheim WorldGenerator）。
    /// - 世界为半径 10,000m（直径 20km）的圆形岛屿群，边缘 10,500m 跌落为归墟瀑布；
    /// - 任意坐标 (x, z) 的海拔 GetHeight 与生态 GetBiome 均为线程安全的纯函数；
    /// - 初始化阶段仅在内存生成轻量河流网络与 Location 坐标清单，零 3D 资产开销。
    /// </summary>
    public sealed class WorldGenerator
    {
        public const float WorldRadius = 10000f;
        public const float EdgeFalloffStart = 9400f;
        public const float EdgeVoidRadius = 10500f;
        public const float SeaLevel = 0f;
        public const float ZoneSize = 64f;
        public const int RiverGridCellSize = 256;

        public string SeedName { get; }
        public int Seed { get; }

        // 派生种子偏移（隔离不同噪声通道的相关性）
        private readonly float _offsetBaseX;
        private readonly float _offsetBaseZ;
        private readonly float _offsetBiomeX;
        private readonly float _offsetBiomeZ;
        private readonly float _offsetMountainX;
        private readonly float _offsetMountainZ;
        private readonly float _offsetDetailX;
        private readonly float _offsetDetailZ;

        private readonly List<RiverSegment> _rivers = new List<RiverSegment>();
        private readonly Dictionary<long, List<int>> _riverSpatialGrid = new Dictionary<long, List<int>>();
        private readonly List<WorldLocation> _locations = new List<WorldLocation>();
        private readonly Dictionary<ZoneCoord, WorldLocation> _locationByZone = new Dictionary<ZoneCoord, WorldLocation>();

        public IReadOnlyList<RiverSegment> Rivers => _rivers;
        public IReadOnlyList<WorldLocation> Locations => _locations;

        /// <summary>
        /// 使用指定种子字符串构建确定性世界生成器。
        /// </summary>
        /// <param name="seedName">世界种子字符串（如 "ShanHai"）</param>
        /// <param name="generateLocations">是否在构造时执行大型遗迹与 Boss 祭坛撒点</param>
        public WorldGenerator(string seedName, bool generateLocations = true)
        {
            SeedName = string.IsNullOrEmpty(seedName) ? "ShanHai" : seedName;
            Seed = FastNoise.HashStringToSeed(SeedName);

            var rng = new Random(Seed);
            _offsetBaseX = (float)(rng.NextDouble() * 20000.0 - 10000.0);
            _offsetBaseZ = (float)(rng.NextDouble() * 20000.0 - 10000.0);
            _offsetBiomeX = (float)(rng.NextDouble() * 20000.0 - 10000.0);
            _offsetBiomeZ = (float)(rng.NextDouble() * 20000.0 - 10000.0);
            _offsetMountainX = (float)(rng.NextDouble() * 20000.0 - 10000.0);
            _offsetMountainZ = (float)(rng.NextDouble() * 20000.0 - 10000.0);
            _offsetDetailX = (float)(rng.NextDouble() * 20000.0 - 10000.0);
            _offsetDetailZ = (float)(rng.NextDouble() * 20000.0 - 10000.0);

            BuildRiverNetwork(rng);

            if (generateLocations)
            {
                PlaceLocations(rng);
            }
        }

        /// <summary>
        /// 将世界坐标转换为 64m × 64m 区块整数索引。
        /// </summary>
        public static ZoneCoord WorldToZone(float x, float z)
        {
            int zx = (int)System.Math.Floor(x / ZoneSize);
            int zz = (int)System.Math.Floor(z / ZoneSize);
            return new ZoneCoord(zx, zz);
        }

        /// <summary>
        /// 计算指定世界坐标 (x, z) 处的基础高度（不含河床切割，供生态和河流生成内部使用）。
        /// </summary>
        public float GetBaseContinentHeight(float x, float z)
        {
            float dist = (float)System.Math.Sqrt(x * x + z * z);
            if (dist >= EdgeVoidRadius)
            {
                return -180f;
            }

            // 1. 宏观岛屿与海洋分布（中大尺度岛群，保证海域与水道畅通）
            float continent = FastNoise.Fbm2D(
                (x + _offsetBaseX) * 0.00042f,
                (z + _offsetBaseZ) * 0.00042f,
                Seed + 11,
                octaves: 5,
                lacunarity: 2.05f,
                gain: 0.48f);

            // 2. 次级岛链与海湾细节
            float archipelago = FastNoise.Fbm2D(
                (x + _offsetBaseX * 0.5f) * 0.00115f,
                (z + _offsetBaseZ * 0.5f) * 0.00115f,
                Seed + 23,
                octaves: 4,
                lacunarity: 2.0f,
                gain: 0.5f);

            float rawHeight = (continent * 0.72f + archipelago * 0.28f);

            // 轻微偏向海洋（约 45% 陆地、55% 海洋，保留浓郁的岛屿航海探索需求）
            rawHeight -= 0.05f;

            // 3. 中心新手大岛保护：确保 (0, 0) 附近一定为宽阔安全的陆地
            if (dist < 1300f)
            {
                float centerBoost = (1f - FastNoise.SmoothStep(220f, 1300f, dist)) * 0.42f;
                rawHeight += centerBoost;
            }

            // 4. 抬升为米制高度（陆地基础 0 ~ 85m，海床最深 -55m）
            float heightMeters = rawHeight >= 0f
                ? (float)System.Math.Pow(rawHeight, 1.15f) * 145f
                : rawHeight * 95f;

            // 5. 山脉脊状抬升（距原点 1300m 外在大型岛屿腹地形成气势磅礴的昆仑雪岭脉络）
            if (heightMeters > 8f && dist > 1300f)
            {
                float mountainMask = FastNoise.SmoothStep(1300f, 2200f, dist);
                float mountainRegion = FastNoise.Fbm2D(
                    (x + _offsetMountainX) * 0.00052f,
                    (z + _offsetMountainZ) * 0.00052f,
                    Seed + 37,
                    octaves: 3);

                if (mountainRegion > 0.04f)
                {
                    float ridge = FastNoise.Ridged2D(
                        (x + _offsetMountainX) * 0.0011f,
                        (z + _offsetMountainZ) * 0.0011f,
                        Seed + 41,
                        octaves: 4);
                    float regionStrength = FastNoise.SmoothStep(0.04f, 0.36f, mountainRegion);
                    float inlandBoost = FastNoise.SmoothStep(8f, 30f, heightMeters);
                    heightMeters += ridge * regionStrength * mountainMask * inlandBoost * 185f;
                }
            }

            // 6. 世界边缘归墟瀑布衰减
            if (dist > EdgeFalloffStart)
            {
                float edgeT = FastNoise.SmoothStep(EdgeFalloffStart, EdgeVoidRadius, dist);
                heightMeters = FastNoise.Lerp(heightMeters, -180f, edgeT * edgeT);
            }

            return heightMeters;
        }

        /// <summary>
        /// 获取指定世界坐标 (x, z) 所属的生态群落（纯函数，线程安全）。
        /// 遵循同心圆探索阶梯 + 噪声自然扰动 + 高海拔昆仑雪岭覆盖。
        /// </summary>
        public BiomeType GetBiome(float x, float z)
        {
            float baseH = GetBaseContinentHeight(x, z);
            if (baseH < -2.5f)
            {
                return BiomeType.Ocean;
            }

            float dist = (float)System.Math.Sqrt(x * x + z * z);

            // 高海拔强制转为 T4 昆仑雪岭（岛屿腹地耸立的白色雪山脉）
            if (baseH >= 58f && dist > 1400f)
            {
                return BiomeType.KunLun;
            }

            // 两个独立生态噪声轴 + 半径自然扭曲（消除生硬的几何同心圆切割感）
            float n1 = FastNoise.Fbm2D((x + _offsetBiomeX) * 0.00046f, (z + _offsetBiomeZ) * 0.00046f, Seed + 101, 3);
            float n2 = FastNoise.Fbm2D((x - _offsetBiomeZ) * 0.00050f, (z + _offsetBiomeX) * 0.00050f, Seed + 211, 3);
            float warpedDist = dist + n1 * 920f;

            // 中心新手安全圈强制为 T1 桃源翠野
            if (dist < 620f)
            {
                return BiomeType.TaoYuan;
            }

            // 外环 T6 云海仙嶂（扭曲半径 >= 6300m 且灵气轴偏高，与丹霞/雪岭交错分布）
            if (warpedDist >= 6300f && n2 > -0.02f)
            {
                return BiomeType.XianZhang;
            }

            // 中外环 T5 大漠丹霞（扭曲半径 >= 3400m）
            if (warpedDist >= 3400f && n2 < 0.12f && n1 > -0.18f)
            {
                return BiomeType.DaMo;
            }

            // 中环 T3 云梦瘴泽（距原点 >= 2000m 且地势低洼）
            if (warpedDist >= 2000f && baseH < 30f && n1 < -0.02f)
            {
                return BiomeType.YunMeng;
            }

            // 内中环 T2 幽篁古林（距原点 >= 620m）
            if (warpedDist >= 1550f || n1 > 0.04f)
            {
                return BiomeType.YouHuang;
            }

            return BiomeType.TaoYuan;
        }

        /// <summary>
        /// 获取指定坐标 (x, z) 最终精确地表海拔高度（含生态地貌精雕、细部起伏与河道切割）。
        /// </summary>
        public float GetHeight(float x, float z)
        {
            return GetHeightAndBiome(x, z, out _);
        }

        /// <summary>
        /// 同时获取最终海拔高度与生态类型，供区块网格构建与预览工具高频调用。
        /// </summary>
        public float GetHeightAndBiome(float x, float z, out BiomeType biome)
        {
            float h = GetBaseContinentHeight(x, z);
            biome = GetBiome(x, z);

            if (biome == BiomeType.Ocean)
            {
                // 海底细微起伏
                float seaBedDetail = FastNoise.Perlin2D((x + _offsetDetailX) * 0.02f, (z + _offsetDetailZ) * 0.02f, Seed + 307) * 2.5f;
                return h + seaBedDetail;
            }

            // 高频自然微地形细节
            float micro = FastNoise.Fbm2D((x + _offsetDetailX) * 0.014f, (z + _offsetDetailZ) * 0.014f, Seed + 409, 3);

            // 按生态类型执行特色地貌精雕
            switch (biome)
            {
                case BiomeType.TaoYuan:
                    // 桃源翠野：温和宜居丘陵，平滑不陡峭
                    h = h * 0.72f + micro * 3.5f;
                    break;

                case BiomeType.YouHuang:
                    // 幽篁古林：深邃林地起伏与岩石坡度
                    h = h * 0.92f + micro * 7.5f;
                    break;

                case BiomeType.YunMeng:
                    // 云梦瘴泽：低洼泥潭与浅滩水泽，保持海岸轮廓连贯不碎裂
                    float swampBase = FastNoise.Clamp(1.4f + h * 0.14f, 0.8f, 6.8f);
                    float puddles = FastNoise.Perlin2D(x * 0.015f, z * 0.015f, Seed + 503) * 1.15f;
                    h = swampBase + puddles;
                    break;

                case BiomeType.KunLun:
                    // 昆仑雪岭：强化陡峻冰峰与雪脊
                    float crags = FastNoise.Ridged2D(x * 0.0065f, z * 0.0065f, Seed + 601, 3) * 32f;
                    h += crags + micro * 4f;
                    break;

                case BiomeType.DaMo:
                    // 大漠丹霞：平坦戈壁 + 阶梯状赤红丹霞岩柱（Terracing）
                    float mesaNoise = FastNoise.Perlin2D((x + _offsetMountainX) * 0.0045f, (z + _offsetMountainZ) * 0.0045f, Seed + 701);
                    float mesaStep = mesaNoise > 0.28f ? FastNoise.SmoothStep(0.28f, 0.40f, mesaNoise) * 36f : 0f;
                    h = h * 0.58f + mesaStep + micro * 2.8f;
                    break;

                case BiomeType.XianZhang:
                    // 云海仙嶂：舒展险峻的喀斯特山峰与深涧云谷
                    float karst = FastNoise.Ridged2D((x + _offsetDetailX) * 0.0032f, (z + _offsetDetailZ) * 0.0032f, Seed + 809, 3);
                    float spire = (float)System.Math.Pow(karst, 2.0f) * 82f;
                    h = h * 0.55f + spire + micro * 4.5f;
                    break;
            }

            // 中心建木祭坛平台平整（半径 28m 内压成圆坛，半径 55m 内自然过渡）
            float originDist = (float)System.Math.Sqrt(x * x + z * z);
            if (originDist < 55f)
            {
                float altarT = 1f - FastNoise.SmoothStep(24f, 55f, originDist);
                h = FastNoise.Lerp(h, 16f, altarT);
            }

            // 河流样条切割：在陆地上刻出贯通的通航河道（雪山极高处不切割）
            if (h > -4f && h < 85f)
            {
                float riverCarve = EvaluateRiverCarve(x, z);
                if (riverCarve > 0f)
                {
                    // 将河道中心压至海平面以下 -3.8m（足以让乌篷船和福船通航）
                    h = FastNoise.Lerp(h, -3.8f, riverCarve);
                    if (h < -2.2f)
                    {
                        biome = BiomeType.Ocean;
                    }
                }
            }

            return h;
        }

        /// <summary>
        /// 计算某点的地表坡度近似值（单位：法线偏移梯度，0 为完全水平，越大越陡峭）。
        /// </summary>
        public float EstimateSlope(float x, float z, float sampleStep = 2f)
        {
            float hx1 = GetHeight(x + sampleStep, z);
            float hx0 = GetHeight(x - sampleStep, z);
            float hz1 = GetHeight(x, z + sampleStep);
            float hz0 = GetHeight(x, z - sampleStep);
            float dx = (hx1 - hx0) / (2f * sampleStep);
            float dz = (hz1 - hz0) / (2f * sampleStep);
            return (float)System.Math.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>
        /// 根据坐标高度、坡度与生态计算四通道地表材质混合权重（用于写入地形顶点色 RGBA）。
        /// </summary>
        public SurfaceWeights ComputeSurfaceWeights(float x, float z, float height, float slope, BiomeType biome)
        {
            float grass = 0f;
            float dirt = 0f;
            float rock = 0f;
            float sand = 0f;

            // 近岸沙滩与水下河床
            if (height < 2.2f)
            {
                sand = FastNoise.SmoothStep(2.2f, -0.5f, height);
            }

            // 陡峭悬崖自动显露岩石层
            float cliffFactor = FastNoise.SmoothStep(0.55f, 1.25f, slope);
            rock += cliffFactor * 1.4f;

            switch (biome)
            {
                case BiomeType.TaoYuan:
                    grass += 1.0f;
                    break;
                case BiomeType.YouHuang:
                    grass += 0.65f;
                    dirt += 0.45f;
                    break;
                case BiomeType.YunMeng:
                    dirt += 0.85f;
                    sand += 0.35f;
                    break;
                case BiomeType.KunLun:
                    rock += 0.95f;
                    break;
                case BiomeType.DaMo:
                    sand += 0.75f;
                    rock += 0.45f;
                    break;
                case BiomeType.XianZhang:
                    grass += 0.35f;
                    rock += 0.85f;
                    break;
                case BiomeType.Ocean:
                    sand += 1.0f;
                    break;
            }

            return new SurfaceWeights(grass, dirt, rock, sand);
        }

        /// <summary>
        /// 查询指定 64m 区块内是否规划了大型兴趣点（Location）。
        /// </summary>
        public bool TryGetLocation(ZoneCoord zone, out WorldLocation location)
        {
            return _locationByZone.TryGetValue(zone, out location);
        }

        /// <summary>
        /// 预生成贯通陆地的河流样条网络，并注册至空间哈希格（构造阶段几毫秒完成）。
        /// </summary>
        private void BuildRiverNetwork(Random rng)
        {
            const int riverCount = 36;
            for (int i = 0; i < riverCount; i++)
            {
                // 从中内陆随机寻找高地起点
                float angle = (float)(rng.NextDouble() * System.Math.PI * 2.0);
                float radius = 900f + (float)rng.NextDouble() * 6800f;
                float cx = (float)System.Math.Cos(angle) * radius;
                float cz = (float)System.Math.Sin(angle) * radius;

                float startH = GetBaseContinentHeight(cx, cz);
                if (startH < 10f || startH > 80f)
                {
                    continue;
                }

                // 沿大致向外海/随机偏转方向步进，形成蜿蜒河道直至入海
                float dirAngle = angle + (float)(rng.NextDouble() * 1.6 - 0.8);
                float width = 16f + (float)rng.NextDouble() * 18f;

                for (int step = 0; step < 36; step++)
                {
                    float stepLen = 85f;
                    // 用低频噪声控制自然弯道
                    float bend = FastNoise.Perlin2D(cx * 0.0012f, cz * 0.0012f, Seed + 907 + i) * 0.65f;
                    dirAngle += bend * 0.45f;

                    float nx = cx + (float)System.Math.Cos(dirAngle) * stepLen;
                    float nz = cz + (float)System.Math.Sin(dirAngle) * stepLen;

                    var seg = new RiverSegment(cx, cz, nx, nz, width);
                    int segIndex = _rivers.Count;
                    _rivers.Add(seg);
                    IndexRiverSegment(segIndex, seg);

                    cx = nx;
                    cz = nz;

                    float h = GetBaseContinentHeight(cx, cz);
                    if (h < -6f || cx * cx + cz * cz > EdgeFalloffStart * EdgeFalloffStart)
                    {
                        break;
                    }
                }
            }
        }

        private void IndexRiverSegment(int segIndex, RiverSegment seg)
        {
            float pad = seg.Width * 1.6f;
            int minX = (int)System.Math.Floor((System.Math.Min(seg.Ax, seg.Bx) - pad) / RiverGridCellSize);
            int maxX = (int)System.Math.Floor((System.Math.Max(seg.Ax, seg.Bx) + pad) / RiverGridCellSize);
            int minZ = (int)System.Math.Floor((System.Math.Min(seg.Az, seg.Bz) - pad) / RiverGridCellSize);
            int maxZ = (int)System.Math.Floor((System.Math.Max(seg.Az, seg.Bz) + pad) / RiverGridCellSize);

            for (int gx = minX; gx <= maxX; gx++)
            {
                for (int gz = minZ; gz <= maxZ; gz++)
                {
                    long key = PackCellKey(gx, gz);
                    if (!_riverSpatialGrid.TryGetValue(key, out var list))
                    {
                        list = new List<int>(4);
                        _riverSpatialGrid[key] = list;
                    }
                    list.Add(segIndex);
                }
            }
        }

        private float EvaluateRiverCarve(float x, float z)
        {
            int gx = (int)System.Math.Floor(x / RiverGridCellSize);
            int gz = (int)System.Math.Floor(z / RiverGridCellSize);
            long key = PackCellKey(gx, gz);

            if (!_riverSpatialGrid.TryGetValue(key, out var segIndices))
            {
                return 0f;
            }

            float maxCarve = 0f;
            for (int i = 0; i < segIndices.Count; i++)
            {
                RiverSegment seg = _rivers[segIndices[i]];
                float d = DistancePointToSegment(x, z, seg.Ax, seg.Az, seg.Bx, seg.Bz);
                float outer = seg.Width * 1.45f;
                if (d < outer)
                {
                    float carve = 1f - FastNoise.SmoothStep(seg.Width * 0.45f, outer, d);
                    if (carve > maxCarve)
                    {
                        maxCarve = carve;
                    }
                }
            }
            return maxCarve;
        }

        private static float DistancePointToSegment(float px, float pz, float ax, float az, float bx, float bz)
        {
            float abx = bx - ax;
            float abz = bz - az;
            float lenSq = abx * abx + abz * abz;
            if (lenSq < 1e-5f)
            {
                float dx = px - ax;
                float dz = pz - az;
                return (float)System.Math.Sqrt(dx * dx + dz * dz);
            }

            float t = FastNoise.Clamp01(((px - ax) * abx + (pz - az) * abz) / lenSq);
            float cx = ax + abx * t;
            float cz = az + abz * t;
            float rx = px - cx;
            float rz = pz - cz;
            return (float)System.Math.Sqrt(rx * rx + rz * rz);
        }

        private static long PackCellKey(int gx, int gz)
        {
            return ((long)gx << 32) ^ (uint)gz;
        }

        /// <summary>
        /// 在建图初始化阶段执行轻量坐标探测，放置建木祭坛、6 阶妖王祭坛、高空地宫入口与山野遗迹。
        /// 严格遵守 Valheim 规范：每个 64m 区块至多 1 个 Location，校验生态、海拔与坡度。
        /// </summary>
        private void PlaceLocations(Random rng)
        {
            // 1. 世界原点固定放置建木中心祭坛
            float originY = GetHeight(0f, 0f);
            RegisterLocation(new WorldLocation(
                LocationType.JianMuAltar,
                WorldToZone(0f, 0f),
                0f, originY, 0f,
                BiomeType.TaoYuan));

            // 2. 放置 6 大生态镇守妖王祭坛（每种放 2~3 座备选，确保不同方向探索都能遇到）
            PlaceLocationBatch(rng, LocationType.BossAltar_T1, BiomeType.TaoYuan, count: 3, minDist: 280f, maxDist: 1600f, minAlt: 4f, maxAlt: 65f, maxSlope: 0.42f, minSpacing: 500f);
            PlaceLocationBatch(rng, LocationType.BossAltar_T2, BiomeType.YouHuang, count: 3, minDist: 900f, maxDist: 4200f, minAlt: 5f, maxAlt: 75f, maxSlope: 0.48f, minSpacing: 1200f);
            PlaceLocationBatch(rng, LocationType.BossAltar_T3, BiomeType.YunMeng, count: 3, minDist: 2000f, maxDist: 6500f, minAlt: 0.5f, maxAlt: 15f, maxSlope: 0.35f, minSpacing: 1500f);
            PlaceLocationBatch(rng, LocationType.BossAltar_T4, BiomeType.KunLun, count: 3, minDist: 1800f, maxDist: 8000f, minAlt: 95f, maxAlt: 230f, maxSlope: 0.65f, minSpacing: 1500f);
            PlaceLocationBatch(rng, LocationType.BossAltar_T5, BiomeType.DaMo, count: 3, minDist: 3500f, maxDist: 8500f, minAlt: 4f, maxAlt: 75f, maxSlope: 0.42f, minSpacing: 1600f);
            PlaceLocationBatch(rng, LocationType.BossAltar_T6, BiomeType.XianZhang, count: 3, minDist: 5800f, maxDist: 9200f, minAlt: 8f, maxAlt: 110f, maxSlope: 0.60f, minSpacing: 1800f);

            // 3. 放置高空副本入口（青铜古冢 / 沉没古刹）与山野村落遗迹、货郎营地
            PlaceLocationBatch(rng, LocationType.Dungeon_BronzeTomb, BiomeType.YouHuang, count: 35, minDist: 700f, maxDist: 5500f, minAlt: 4f, maxAlt: 80f, maxSlope: 0.55f, minSpacing: 260f);
            PlaceLocationBatch(rng, LocationType.Dungeon_SunkenTemple, BiomeType.YunMeng, count: 28, minDist: 2000f, maxDist: 7500f, minAlt: 0.3f, maxAlt: 16f, maxSlope: 0.40f, minSpacing: 260f);
            PlaceLocationBatch(rng, LocationType.Ruin_Village, BiomeType.TaoYuan, count: 30, minDist: 180f, maxDist: 2800f, minAlt: 3f, maxAlt: 65f, maxSlope: 0.38f, minSpacing: 220f);
            PlaceLocationBatch(rng, LocationType.MerchantCamp, BiomeType.YouHuang, count: 4, minDist: 1100f, maxDist: 4500f, minAlt: 5f, maxAlt: 70f, maxSlope: 0.38f, minSpacing: 1500f);
        }

        private void PlaceLocationBatch(
            Random rng,
            LocationType type,
            BiomeType targetBiome,
            int count,
            float minDist,
            float maxDist,
            float minAlt,
            float maxAlt,
            float maxSlope,
            float minSpacing)
        {
            int placed = 0;
            int maxAttempts = count * 1200;
            float minSpacingSq = minSpacing * minSpacing;
            var sameTypeCoords = new List<(float x, float z)>(count);

            for (int attempt = 0; attempt < maxAttempts && placed < count; attempt++)
            {
                float angle = (float)(rng.NextDouble() * System.Math.PI * 2.0);
                // 面积均匀采样（sqrt(u)）
                float u = (float)rng.NextDouble();
                float r = (float)System.Math.Sqrt(minDist * minDist + u * (maxDist * maxDist - minDist * minDist));
                float x = (float)System.Math.Cos(angle) * r;
                float z = (float)System.Math.Sin(angle) * r;

                ZoneCoord zone = WorldToZone(x, z);
                if (_locationByZone.ContainsKey(zone))
                {
                    continue;
                }

                float y = GetHeightAndBiome(x, z, out BiomeType biome);
                if (biome != targetBiome || y < minAlt || y > maxAlt)
                {
                    continue;
                }

                if (EstimateSlope(x, z, 3f) > maxSlope)
                {
                    continue;
                }

                bool tooClose = false;
                for (int j = 0; j < sameTypeCoords.Count; j++)
                {
                    float dx = x - sameTypeCoords[j].x;
                    float dz = z - sameTypeCoords[j].z;
                    if (dx * dx + dz * dz < minSpacingSq)
                    {
                        tooClose = true;
                        break;
                    }
                }
                if (tooClose)
                {
                    continue;
                }

                // 放置在区块中心附近保证边缘不跨区撕裂
                float snappedX = (zone.X + 0.5f) * ZoneSize;
                float snappedZ = (zone.Z + 0.5f) * ZoneSize;
                float snappedY = GetHeight(snappedX, snappedZ);

                RegisterLocation(new WorldLocation(type, zone, snappedX, snappedY, snappedZ, biome));
                sameTypeCoords.Add((snappedX, snappedZ));
                placed++;
            }
        }

        private void RegisterLocation(WorldLocation loc)
        {
            _locations.Add(loc);
            _locationByZone[loc.Zone] = loc;
        }
    }
}

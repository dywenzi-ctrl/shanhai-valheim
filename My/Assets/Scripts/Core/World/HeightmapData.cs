using System;
using System.IO;
using ShanHai.Core.Math;

namespace ShanHai.Core.World
{
    /// <summary>
    /// 单个 64m × 64m 区块的地形增量修改数据（对应 Valheim optterrain / TerrainComp）。
    /// - 严格采用 65×65 = 4,225 顶点位移阵列，彻底避免旧版“单次挖坑生成独立节点”导致的卡顿；
    /// - 硬性限制相对原始高度修改范围在 [-8m, +8m]，防止网格撕裂与物理穿模；
    /// - 未被玩家改造过的区块不实例化此对象，占 0 字节存档。
    /// </summary>
    public sealed class TerrainDelta
    {
        public const int GridWidth = 64;
        public const int VertsPerSide = GridWidth + 1; // 65
        public const int TotalVertices = VertsPerSide * VertsPerSide; // 4,225
        public const float MaxHeightDelta = 8.0f;

        /// <summary>地表涂色类型枚举（用于铺青石板、耕地、黄土路）。</summary>
        public enum PaintType : byte
        {
            None = 0,
            DirtRoad = 1,
            StonePaved = 2,
            Cultivated = 3
        }

        public ZoneCoord Zone { get; }
        public bool IsDirty { get; private set; }

        private readonly float[] _heightDeltas = new float[TotalVertices];
        private readonly byte[] _paintMask = new byte[TotalVertices];

        public TerrainDelta(ZoneCoord zone)
        {
            Zone = zone;
        }

        public static int ToIndex(int vx, int vz) => vz * VertsPerSide + vx;

        public float GetHeightDelta(int vx, int vz) => _heightDeltas[ToIndex(vx, vz)];

        public PaintType GetPaint(int vx, int vz) => (PaintType)_paintMask[ToIndex(vx, vz)];

        /// <summary>
        /// 在区块局部空间执行圆形笔刷高度修改（挖坑 / 垫高），自动钳制在 [-8m, +8m]。
        /// </summary>
        public bool ApplyRaiseOrLower(float localX, float localZ, float radius, float deltaAmount)
        {
            int minX = System.Math.Max(0, (int)System.Math.Floor(localX - radius));
            int maxX = System.Math.Min(GridWidth, (int)System.Math.Ceiling(localX + radius));
            int minZ = System.Math.Max(0, (int)System.Math.Floor(localZ - radius));
            int maxZ = System.Math.Min(GridWidth, (int)System.Math.Ceiling(localZ + radius));

            bool changed = false;
            for (int vz = minZ; vz <= maxZ; vz++)
            {
                for (int vx = minX; vx <= maxX; vx++)
                {
                    float dx = vx - localX;
                    float dz = vz - localZ;
                    float dist = (float)System.Math.Sqrt(dx * dx + dz * dz);
                    if (dist > radius)
                    {
                        continue;
                    }

                    float falloff = 1f - FastNoise.SmoothStep(0f, radius, dist);
                    int idx = ToIndex(vx, vz);
                    float next = FastNoise.Clamp(_heightDeltas[idx] + deltaAmount * falloff, -MaxHeightDelta, MaxHeightDelta);
                    if (System.Math.Abs(next - _heightDeltas[idx]) > 1e-4f)
                    {
                        _heightDeltas[idx] = next;
                        changed = true;
                    }
                }
            }

            if (changed)
            {
                IsDirty = true;
            }
            return changed;
        }

        /// <summary>
        /// 锄头平地操作：将笔刷范围内的高度向目标基准高度平滑拉齐（受 ±8m 限制）。
        /// </summary>
        public bool ApplyLevel(float localX, float localZ, float radius, float targetWorldHeight, float[] baseHeights, float strength = 0.85f)
        {
            int minX = System.Math.Max(0, (int)System.Math.Floor(localX - radius));
            int maxX = System.Math.Min(GridWidth, (int)System.Math.Ceiling(localX + radius));
            int minZ = System.Math.Max(0, (int)System.Math.Floor(localZ - radius));
            int maxZ = System.Math.Min(GridWidth, (int)System.Math.Ceiling(localZ + radius));

            bool changed = false;
            for (int vz = minZ; vz <= maxZ; vz++)
            {
                for (int vx = minX; vx <= maxX; vx++)
                {
                    float dx = vx - localX;
                    float dz = vz - localZ;
                    float dist = (float)System.Math.Sqrt(dx * dx + dz * dz);
                    if (dist > radius)
                    {
                        continue;
                    }

                    float falloff = 1f - FastNoise.SmoothStep(0f, radius, dist);
                    int idx = ToIndex(vx, vz);
                    float desiredDelta = FastNoise.Clamp(targetWorldHeight - baseHeights[idx], -MaxHeightDelta, MaxHeightDelta);
                    float next = FastNoise.Lerp(_heightDeltas[idx], desiredDelta, falloff * strength);
                    if (System.Math.Abs(next - _heightDeltas[idx]) > 1e-4f)
                    {
                        _heightDeltas[idx] = next;
                        changed = true;
                    }
                }
            }

            if (changed)
            {
                IsDirty = true;
            }
            return changed;
        }

        /// <summary>
        /// 地表涂刷（铺设青石板路、夯土路或开垦农田）。
        /// </summary>
        public bool ApplyPaint(float localX, float localZ, float radius, PaintType paint)
        {
            int minX = System.Math.Max(0, (int)System.Math.Floor(localX - radius));
            int maxX = System.Math.Min(GridWidth, (int)System.Math.Ceiling(localX + radius));
            int minZ = System.Math.Max(0, (int)System.Math.Floor(localZ - radius));
            int maxZ = System.Math.Min(GridWidth, (int)System.Math.Ceiling(localZ + radius));

            bool changed = false;
            byte pByte = (byte)paint;
            for (int vz = minZ; vz <= maxZ; vz++)
            {
                for (int vx = minX; vx <= maxX; vx++)
                {
                    float dx = vx - localX;
                    float dz = vz - localZ;
                    if (dx * dx + dz * dz <= radius * radius)
                    {
                        int idx = ToIndex(vx, vz);
                        if (_paintMask[idx] != pByte)
                        {
                            _paintMask[idx] = pByte;
                            changed = true;
                        }
                    }
                }
            }

            if (changed)
            {
                IsDirty = true;
            }
            return changed;
        }

        /// <summary>
        /// 稀疏二进制序列化：仅写入非零的修改顶点（大幅缩小存档体积）。
        /// </summary>
        public void Serialize(BinaryWriter writer)
        {
            writer.Write(Zone.X);
            writer.Write(Zone.Z);

            // 稀疏写入高度差（ushort 索引 + short 毫米级定点数，精度 1mm，单顶点仅占 4 字节）
            int modifiedHeightCount = 0;
            for (int i = 0; i < TotalVertices; i++)
            {
                if (System.Math.Abs(_heightDeltas[i]) > 0.001f)
                {
                    modifiedHeightCount++;
                }
            }

            writer.Write((ushort)modifiedHeightCount);
            for (int i = 0; i < TotalVertices; i++)
            {
                if (System.Math.Abs(_heightDeltas[i]) > 0.001f)
                {
                    writer.Write((ushort)i);
                    short mm = (short)System.Math.Round(_heightDeltas[i] * 1000f);
                    writer.Write(mm);
                }
            }

            // 稀疏写入涂色掩码
            int modifiedPaintCount = 0;
            for (int i = 0; i < TotalVertices; i++)
            {
                if (_paintMask[i] != 0)
                {
                    modifiedPaintCount++;
                }
            }

            writer.Write((ushort)modifiedPaintCount);
            for (int i = 0; i < TotalVertices; i++)
            {
                if (_paintMask[i] != 0)
                {
                    writer.Write((ushort)i);
                    writer.Write(_paintMask[i]);
                }
            }
        }

        /// <summary>
        /// 从稀疏二进制流反序列化地形增量修改数据。
        /// </summary>
        public static TerrainDelta Deserialize(BinaryReader reader)
        {
            int zx = reader.ReadInt32();
            int zz = reader.ReadInt32();
            var delta = new TerrainDelta(new ZoneCoord(zx, zz));

            int hCount = reader.ReadUInt16();
            for (int i = 0; i < hCount; i++)
            {
                ushort idx = reader.ReadUInt16();
                short mm = reader.ReadInt16();
                if (idx < TotalVertices)
                {
                    delta._heightDeltas[idx] = FastNoise.Clamp(mm / 1000f, -MaxHeightDelta, MaxHeightDelta);
                }
            }

            int pCount = reader.ReadUInt16();
            for (int i = 0; i < pCount; i++)
            {
                ushort idx = reader.ReadUInt16();
                byte paint = reader.ReadByte();
                if (idx < TotalVertices)
                {
                    delta._paintMask[idx] = paint;
                }
            }

            delta.IsDirty = (hCount > 0 || pCount > 0);
            return delta;
        }
    }

    /// <summary>
    /// 64m × 64m 区块完整高度图数据（65×65 = 4,225 顶点），支持在后台线程无锁构建。
    /// </summary>
    public sealed class HeightmapData
    {
        public ZoneCoord Zone { get; }
        public float OriginX { get; }
        public float OriginZ { get; }

        public float[] BaseHeights { get; } = new float[TerrainDelta.TotalVertices];
        public float[] FinalHeights { get; } = new float[TerrainDelta.TotalVertices];
        public BiomeType[] Biomes { get; } = new BiomeType[TerrainDelta.TotalVertices];
        public SurfaceWeights[] Weights { get; } = new SurfaceWeights[TerrainDelta.TotalVertices];

        public HeightmapData(ZoneCoord zone)
        {
            Zone = zone;
            OriginX = zone.X * WorldGenerator.ZoneSize;
            OriginZ = zone.Z * WorldGenerator.ZoneSize;
        }

        /// <summary>
        /// 结合纯数学 WorldGenerator 与可选的 TerrainDelta，在后台线程安全构建全部 4,225 个顶点数据。
        /// 边缘顶点坐标与邻块精确重合（第 0 顶点与上一块第 64 顶点共享世界坐标），天然无缝拼接。
        /// </summary>
        public void Build(WorldGenerator generator, TerrainDelta delta)
        {
            for (int vz = 0; vz < TerrainDelta.VertsPerSide; vz++)
            {
                float wz = OriginZ + vz;
                for (int vx = 0; vx < TerrainDelta.VertsPerSide; vx++)
                {
                    float wx = OriginX + vx;
                    int idx = TerrainDelta.ToIndex(vx, vz);
                    float baseH = generator.GetHeightAndBiome(wx, wz, out BiomeType biome);
                    BaseHeights[idx] = baseH;
                    Biomes[idx] = biome;

                    float finalH = baseH + (delta != null ? delta.GetHeightDelta(vx, vz) : 0f);
                    FinalHeights[idx] = finalH;
                }
            }

            // 第二遍计算精确中心差分坡度与地表四通道混合权重
            for (int vz = 0; vz < TerrainDelta.VertsPerSide; vz++)
            {
                float wz = OriginZ + vz;
                for (int vx = 0; vx < TerrainDelta.VertsPerSide; vx++)
                {
                    float wx = OriginX + vx;
                    int idx = TerrainDelta.ToIndex(vx, vz);

                    int lx = vx > 0 ? vx - 1 : vx;
                    int rx = vx < TerrainDelta.GridWidth ? vx + 1 : vx;
                    int dz = vz > 0 ? vz - 1 : vz;
                    int uz = vz < TerrainDelta.GridWidth ? vz + 1 : vz;

                    float dhx = (FinalHeights[TerrainDelta.ToIndex(rx, vz)] - FinalHeights[TerrainDelta.ToIndex(lx, vz)]) / System.Math.Max(1, rx - lx);
                    float dhz = (FinalHeights[TerrainDelta.ToIndex(vx, uz)] - FinalHeights[TerrainDelta.ToIndex(vx, dz)]) / System.Math.Max(1, uz - dz);
                    float slope = (float)System.Math.Sqrt(dhx * dhx + dhz * dhz);

                    SurfaceWeights w = generator.ComputeSurfaceWeights(wx, wz, FinalHeights[idx], slope, Biomes[idx]);

                    // 若玩家铺了青石板路/黄土路，覆盖地表材质通道
                    if (delta != null)
                    {
                        var paint = delta.GetPaint(vx, vz);
                        if (paint == TerrainDelta.PaintType.DirtRoad || paint == TerrainDelta.PaintType.Cultivated)
                        {
                            w = new SurfaceWeights(0.05f, 0.90f, 0.05f, 0f);
                        }
                        else if (paint == TerrainDelta.PaintType.StonePaved)
                        {
                            w = new SurfaceWeights(0f, 0.10f, 0.90f, 0f);
                        }
                    }

                    Weights[idx] = w;
                }
            }
        }
    }
}

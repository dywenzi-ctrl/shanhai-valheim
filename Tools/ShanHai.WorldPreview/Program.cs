using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using ShanHai.Core.Math;
using ShanHai.Core.World;

namespace ShanHai.WorldPreview
{
    /// <summary>
    /// 《山海遗梦》20km 程序化世界高清青绿山水地图预览生成器。
    /// 零外部依赖，直接基于 ShanHai.Core.World.WorldGenerator 输出带山体光照、水深渐变、
    /// 同心圆参考线与建木/妖王/古冢兴趣点标记的 1024×1024 PNG 地图。
    /// </summary>
    internal static class Program
    {
        private static void Main(string[] args)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            string outDir = args.Length > 0
                ? args[0]
                : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "docs", "previews"));
            Directory.CreateDirectory(outDir);

            string[] seeds = { "ShanHai", "KunLun", "TaoYuan" };
            foreach (string seed in seeds)
            {
                var sw = Stopwatch.StartNew();
                var gen = new WorldGenerator(seed);
                string outPath = Path.Combine(outDir, $"world_{seed}.png");
                RenderWorldMap(gen, 1024, outPath);
                sw.Stop();
                Console.WriteLine($"已生成 20km 世界预览图：{outPath} (Seed={seed}, Locations={gen.Locations.Count}, 耗时 {sw.ElapsedMilliseconds} ms)");
            }
        }

        private static void RenderWorldMap(WorldGenerator gen, int size, string outputPath)
        {
            byte[] rgb = new byte[size * size * 3];
            float extent = WorldGenerator.EdgeVoidRadius; // ±10,500m
            float metersPerPixel = (extent * 2f) / size;

            // 先并行采样全图高度与生态，便于计算精细山体坡度打光（Hillshade）
            float[] heights = new float[size * size];
            BiomeType[] biomes = new BiomeType[size * size];

            Parallel.For(0, size, py =>
            {
                float wz = extent - (py + 0.5f) * metersPerPixel; // 北上南下
                int row = py * size;
                for (int px = 0; px < size; px++)
                {
                    float wx = -extent + (px + 0.5f) * metersPerPixel;
                    heights[row + px] = gen.GetHeightAndBiome(wx, wz, out BiomeType b);
                    biomes[row + px] = b;
                }
            });

            // 东北方向斜照阳光（青绿山水画卷立体感）
            const float lightX = -0.55f;
            const float lightY = 0.65f;
            const float lightZ = 0.52f;

            Parallel.For(0, size, py =>
            {
                float wz = extent - (py + 0.5f) * metersPerPixel;
                int row = py * size;
                for (int px = 0; px < size; px++)
                {
                    float wx = -extent + (px + 0.5f) * metersPerPixel;
                    float dist = (float)System.Math.Sqrt(wx * wx + wz * wz);
                    int idx = row + px;
                    int p3 = idx * 3;

                    // 归墟外圈留古卷宣纸暗边
                    if (dist > WorldGenerator.EdgeVoidRadius)
                    {
                        rgb[p3] = 22;
                        rgb[p3 + 1] = 26;
                        rgb[p3 + 2] = 32;
                        continue;
                    }

                    float h = heights[idx];
                    BiomeType b = biomes[idx];

                    float r, g, bl;
                    if (h <= 0f)
                    {
                        // 东海沧溟：近岸碧绿浅海 → 远海苍茫墨蓝
                        float depthT = FastNoise.Clamp01(-h / 45f);
                        r = FastNoise.Lerp(62f, 18f, depthT);
                        g = FastNoise.Lerp(138f, 48f, depthT);
                        bl = FastNoise.Lerp(148f, 82f, depthT);

                        // 海岸浪花线
                        if (h > -1.4f)
                        {
                            r = FastNoise.Lerp(r, 205f, 0.45f);
                            g = FastNoise.Lerp(g, 224f, 0.45f);
                            bl = FastNoise.Lerp(bl, 218f, 0.45f);
                        }
                    }
                    else
                    {
                        BiomeInfo info = BiomeCatalog.GetInfo(b);
                        r = info.ColorR;
                        g = info.ColorG;
                        bl = info.ColorB;

                        // 近岸细沙过渡
                        if (h < 2.2f && b != BiomeType.YunMeng)
                        {
                            float sandT = 1f - FastNoise.Clamp01(h / 2.2f);
                            r = FastNoise.Lerp(r, 206f, sandT * 0.65f);
                            g = FastNoise.Lerp(g, 190f, sandT * 0.65f);
                            bl = FastNoise.Lerp(bl, 146f, sandT * 0.65f);
                        }

                        // 中心差分法线与山体光照阴影
                        int lx = px > 0 ? px - 1 : px;
                        int rx = px < size - 1 ? px + 1 : px;
                        int uy = py > 0 ? py - 1 : py;
                        int dy = py < size - 1 ? py + 1 : py;

                        float dhdx = (heights[row + rx] - heights[row + lx]) / (2f * metersPerPixel);
                        float dhdz = (heights[uy * size + px] - heights[dy * size + px]) / (2f * metersPerPixel);

                        // 夸张一点垂直法线对比度让山脊更立体
                        float nx = -dhdx * 2.2f;
                        float ny = 1.0f;
                        float nz = -dhdz * 2.2f;
                        float invLen = 1f / (float)System.Math.Sqrt(nx * nx + ny * ny + nz * nz);
                        nx *= invLen; ny *= invLen; nz *= invLen;

                        float ndotl = FastNoise.Clamp(nx * lightX + ny * lightY + nz * lightZ, 0.25f, 1.35f);
                        float elevLift = 0.88f + FastNoise.Clamp01(h / 180f) * 0.30f;

                        r *= ndotl * elevLift;
                        g *= ndotl * elevLift;
                        bl *= ndotl * elevLift;
                    }

                    // 淡淡的同心环探索参考线（2km / 4km / 6km / 10km）
                    if (IsOnRing(dist, 2000f, 18f) || IsOnRing(dist, 4000f, 18f) || IsOnRing(dist, 6000f, 18f))
                    {
                        r = FastNoise.Lerp(r, 235f, 0.22f);
                        g = FastNoise.Lerp(g, 224f, 0.22f);
                        bl = FastNoise.Lerp(bl, 190f, 0.22f);
                    }
                    if (IsOnRing(dist, 10000f, 24f))
                    {
                        r = FastNoise.Lerp(r, 170f, 0.45f);
                        g = FastNoise.Lerp(g, 215f, 0.45f);
                        bl = FastNoise.Lerp(bl, 235f, 0.45f);
                    }

                    rgb[p3] = ClampByte(r);
                    rgb[p3 + 1] = ClampByte(g);
                    rgb[p3 + 2] = ClampByte(bl);
                }
            });

            // 在地图上绘制建木祭坛、妖王祭坛、古冢地宫与货郎营地标记
            foreach (var loc in gen.Locations)
            {
                int cx = (int)((loc.X + extent) / (extent * 2f) * size);
                int cy = (int)((extent - loc.Z) / (extent * 2f) * size);

                if (loc.Type == LocationType.JianMuAltar)
                {
                    DrawMarker(rgb, size, cx, cy, 8, 255, 235, 110, 40, 28, 12); // 金色建木原点
                }
                else if (loc.Type >= LocationType.BossAltar_T1 && loc.Type <= LocationType.BossAltar_T6)
                {
                    DrawMarker(rgb, size, cx, cy, 6, 235, 62, 54, 28, 10, 10); // 朱红妖王祭坛
                }
                else if (loc.Type == LocationType.MerchantCamp)
                {
                    DrawMarker(rgb, size, cx, cy, 5, 90, 235, 255, 16, 36, 48); // 青蓝货郎营地
                }
                else if (loc.Type == LocationType.Dungeon_BronzeTomb || loc.Type == LocationType.Dungeon_SunkenTemple)
                {
                    DrawMarker(rgb, size, cx, cy, 3, 210, 145, 255, 25, 16, 36); // 紫金高空地宫入口
                }
            }

            WritePng24(outputPath, size, size, rgb);
        }

        private static bool IsOnRing(float dist, float target, float halfWidth)
            => System.Math.Abs(dist - target) < halfWidth;

        private static void DrawMarker(byte[] rgb, int size, int cx, int cy, int radius, byte fr, byte fg, byte fb, byte br, byte bg, byte bb)
        {
            int outer = radius + 2;
            for (int dy = -outer; dy <= outer; dy++)
            {
                int py = cy + dy;
                if (py < 0 || py >= size) continue;
                for (int dx = -outer; dx <= outer; dx++)
                {
                    int px = cx + dx;
                    if (px < 0 || px >= size) continue;
                    int d2 = dx * dx + dy * dy;
                    if (d2 > outer * outer) continue;
                    int p3 = (py * size + px) * 3;
                    if (d2 <= radius * radius)
                    {
                        rgb[p3] = fr; rgb[p3 + 1] = fg; rgb[p3 + 2] = fb;
                    }
                    else
                    {
                        rgb[p3] = br; rgb[p3 + 1] = bg; rgb[p3 + 2] = bb;
                    }
                }
            }
        }

        private static byte ClampByte(float v)
        {
            if (v <= 0f) return 0;
            if (v >= 255f) return 255;
            return (byte)v;
        }

        /// <summary>
        /// 零外部依赖的标准 24-bit RGB PNG 编码器（使用 .NET 内置 ZLibStream + CRC32）。
        /// </summary>
        private static void WritePng24(string path, int width, int height, byte[] rgb)
        {
            using var fs = File.Create(path);
            // PNG Signature
            fs.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });

            // IHDR
            using (var ihdr = new MemoryStream())
            {
                WriteBE(ihdr, (uint)width);
                WriteBE(ihdr, (uint)height);
                ihdr.WriteByte(8); // bit depth
                ihdr.WriteByte(2); // color type: Truecolor RGB
                ihdr.WriteByte(0); // compression
                ihdr.WriteByte(0); // filter
                ihdr.WriteByte(0); // interlace
                WriteChunk(fs, "IHDR", ihdr.ToArray());
            }

            // IDAT
            byte[] compressed;
            using (var ms = new MemoryStream())
            {
                using (var zlib = new ZLibStream(ms, CompressionLevel.Fastest, leaveOpen: true))
                {
                    int stride = width * 3;
                    byte[] rowBuf = new byte[stride + 1];
                    for (int y = 0; y < height; y++)
                    {
                        rowBuf[0] = 0; // Filter None
                        Buffer.BlockCopy(rgb, y * stride, rowBuf, 1, stride);
                        zlib.Write(rowBuf, 0, rowBuf.Length);
                    }
                }
                compressed = ms.ToArray();
            }
            WriteChunk(fs, "IDAT", compressed);

            // IEND
            WriteChunk(fs, "IEND", Array.Empty<byte>());
        }

        private static void WriteChunk(Stream s, string type, byte[] data)
        {
            WriteBE(s, (uint)data.Length);
            byte[] typeBytes = System.Text.Encoding.ASCII.GetBytes(type);
            s.Write(typeBytes, 0, 4);
            if (data.Length > 0) s.Write(data, 0, data.Length);
            uint crc = ComputeCrc32(typeBytes, data);
            WriteBE(s, crc);
        }

        private static void WriteBE(Stream s, uint val)
        {
            s.WriteByte((byte)((val >> 24) & 0xFF));
            s.WriteByte((byte)((val >> 16) & 0xFF));
            s.WriteByte((byte)((val >> 8) & 0xFF));
            s.WriteByte((byte)(val & 0xFF));
        }

        private static uint ComputeCrc32(byte[] a, byte[] b)
        {
            uint crc = 0xFFFFFFFFu;
            crc = UpdateCrc(crc, a);
            crc = UpdateCrc(crc, b);
            return crc ^ 0xFFFFFFFFu;
        }

        private static uint UpdateCrc(uint crc, byte[] buf)
        {
            for (int i = 0; i < buf.Length; i++)
            {
                crc ^= buf[i];
                for (int k = 0; k < 8; k++)
                {
                    crc = (crc & 1u) != 0 ? (crc >> 1) ^ 0xEDB88320u : (crc >> 1);
                }
            }
            return crc;
        }
    }
}

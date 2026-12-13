using System;

namespace ShanHai.Core.Math
{
    /// <summary>
    /// 确定性快速 2D 噪声与分形布朗运动（fBm）计算器。
    /// 零外部依赖，确保跨平台、跨线程在相同种子下输出完全一致的浮点结果。
    /// </summary>
    public static class FastNoise
    {
        // 标准梯度表（8 方向单位化近似向量）
        private static readonly float[] GradX = { 1f, -1f, 1f, -1f, 1f, -1f, 0f, 0f };
        private static readonly float[] GradY = { 1f, 1f, -1f, -1f, 0f, 0f, 1f, -1f };

        /// <summary>
        /// 将任意字符串种子转换为确定性 32 位整型哈希（FNV-1a 算法，跨 .NET 版本与平台恒定不变）。
        /// </summary>
        public static int HashStringToSeed(string seedText)
        {
            if (string.IsNullOrEmpty(seedText))
            {
                seedText = "ShanHai";
            }

            unchecked
            {
                uint hash = 2166136261u;
                for (int i = 0; i < seedText.Length; i++)
                {
                    hash ^= seedText[i];
                    hash *= 16777619u;
                }
                return (int)hash;
            }
        }

        /// <summary>
        /// 确定性整型坐标哈希，返回 [0, 1) 之间的伪随机浮点数。
        /// 用于区块撒点、Clutter 本地确定性分布等场景。
        /// </summary>
        public static float Hash2D01(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)seed;
                h ^= (uint)x * 374761393u;
                h ^= (uint)y * 668265263u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= (h >> 16);
                return (h & 0x00FFFFFFu) / 16777216f;
            }
        }

        /// <summary>
        /// 确定性 2D 梯度柏林噪声（Perlin Noise），返回值范围约 [-1, 1]。
        /// </summary>
        public static float Perlin2D(float x, float y, int seed)
        {
            int x0 = FastFloor(x);
            int y0 = FastFloor(y);
            int x1 = x0 + 1;
            int y1 = y0 + 1;

            float dx0 = x - x0;
            float dy0 = y - y0;
            float dx1 = dx0 - 1f;
            float dy1 = dy0 - 1f;

            float u = Fade(dx0);
            float v = Fade(dy0);

            float n00 = GradDot(x0, y0, seed, dx0, dy0);
            float n10 = GradDot(x1, y0, seed, dx1, dy0);
            float n01 = GradDot(x0, y1, seed, dx0, dy1);
            float n11 = GradDot(x1, y1, seed, dx1, dy1);

            float nx0 = Lerp(n00, n10, u);
            float nx1 = Lerp(n01, n11, u);
            return Lerp(nx0, nx1, v);
        }

        /// <summary>
        /// 多倍频分形布朗运动（fBm），用于生成自然起伏的山脉、岛屿轮廓与生态权重。
        /// 返回值归一化到约 [-1, 1]。
        /// </summary>
        public static float Fbm2D(
            float x,
            float y,
            int seed,
            int octaves = 5,
            float lacunarity = 2.0f,
            float gain = 0.5f)
        {
            float sum = 0f;
            float amplitude = 1f;
            float frequency = 1f;
            float maxAmp = 0f;

            for (int i = 0; i < octaves; i++)
            {
                sum += Perlin2D(x * frequency, y * frequency, seed + i * 1013) * amplitude;
                maxAmp += amplitude;
                amplitude *= gain;
                frequency *= lacunarity;
            }

            return maxAmp > 0f ? sum / maxAmp : 0f;
        }

        /// <summary>
        /// 脊状噪声（Ridged Multifractal），专门用于雕刻昆仑雪岭与喀斯特孤峰的山脊线。
        /// 返回值范围约 [0, 1]。
        /// </summary>
        public static float Ridged2D(
            float x,
            float y,
            int seed,
            int octaves = 4,
            float lacunarity = 2.1f,
            float gain = 0.5f)
        {
            float sum = 0f;
            float amplitude = 1f;
            float frequency = 1f;
            float maxAmp = 0f;

            for (int i = 0; i < octaves; i++)
            {
                float n = 1f - System.Math.Abs(Perlin2D(x * frequency, y * frequency, seed + i * 2027));
                n *= n; // 锐化山脊峰顶
                sum += n * amplitude;
                maxAmp += amplitude;
                amplitude *= gain;
                frequency *= lacunarity;
            }

            return maxAmp > 0f ? sum / maxAmp : 0f;
        }

        /// <summary>
        /// 平滑步进插值函数（SmoothStep）。
        /// </summary>
        public static float SmoothStep(float edge0, float edge1, float x)
        {
            if (System.Math.Abs(edge1 - edge0) < 1e-6f)
            {
                return x >= edge1 ? 1f : 0f;
            }
            float t = Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        /// <summary>
        /// 线性插值。
        /// </summary>
        public static float Lerp(float a, float b, float t) => a + (b - a) * t;

        /// <summary>
        /// 将数值钳制到 [0, 1]。
        /// </summary>
        public static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);

        /// <summary>
        /// 将数值钳制到 [min, max]。
        /// </summary>
        public static float Clamp(float v, float min, float max) => v < min ? min : (v > max ? max : v);

        private static int FastFloor(float x)
        {
            int xi = (int)x;
            return x < xi ? xi - 1 : xi;
        }

        private static float Fade(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);

        private static float GradDot(int ix, int iy, int seed, float dx, float dy)
        {
            unchecked
            {
                uint h = (uint)seed;
                h ^= (uint)ix * 374761393u;
                h ^= (uint)iy * 668265263u;
                h = (h ^ (h >> 13)) * 1274126177u;
                int idx = (int)(h & 7u);
                return GradX[idx] * dx + GradY[idx] * dy;
            }
        }
    }
}

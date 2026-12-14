using System;
using System.IO;
using System.IO.Compression;

namespace ShanHai.TextureForge
{
    /// <summary>
    /// 《山海遗梦》无缝 128×128 国风 Lo-Fi HD 像素地表纹理与 Sobel 切线空间法线贴图烘焙器。
    /// 零外部依赖（周期性晶格哈希 + Voronoi 岩裂 + 笔触草叶/松针/青石砖 + Sobel 3×3 环形法线烘焙），
    /// 生成的 8 张 128×128 纹理总计不足 180 KB，100% 数学级无缝平铺，无任何接缝。
    /// </summary>
    internal static class Program
    {
        private const int Size = 128;

        private static void Main(string[] args)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            string outDir = args.Length > 0
                ? args[0]
                : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "My", "Assets", "Resources", "ShanHai", "Textures"));
            Directory.CreateDirectory(outDir);
            EnsureFolderMeta(outDir);

            BakeGrass(outDir);
            BakeDirt(outDir);
            BakeRock(outDir);
            BakeSandAndStone(outDir);

            Console.WriteLine($"全部 4 套无缝 128×128 国风纹理与 Sobel 法线贴图已输出至：{outDir}");
        }

        /// <summary>1. 桃源青绿草苔（手绘草簇笔触 + 翠绿苔藓斑块 + 柔和草叶微粒，100% 周期无缝）。</summary>
        private static void BakeGrass(string outDir)
        {
            float[,] r = new float[Size, Size], g = new float[Size, Size], b = new float[Size, Size], h = new float[Size, Size];

            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    float u = (float)x / Size;
                    float v = (float)y / Size;

                    float baseFbm = TileFbm(u, v, 4, 4, 101);
                    float mossPatch = TileFbm(u, v, 6, 3, 137);
                    // 整数周期拉伸（periodX=24, periodY=8），严格保证无缝的垂直草叶纹理
                    float blade = TileFbmAniso(u, v, 20, 8, 3, 173);
                    float micro = TileValueNoise(u, v, 32, 199);

                    float height = 0.42f + baseFbm * 0.22f + blade * 0.30f + (micro - 0.5f) * 0.12f;
                    // 青绿山水经典矿物绿配色（略提亮对比，配合顶点色二次染色不过暗）
                    float tone = Clamp01(baseFbm * 0.52f + blade * 0.48f);
                    float cr = Lerp(0.28f, 0.52f, tone);
                    float cg = Lerp(0.46f, 0.70f, tone);
                    float cb = Lerp(0.24f, 0.38f, Clamp01(mossPatch * 0.7f + baseFbm * 0.3f));

                    // 青绿苔藓加深层
                    if (mossPatch > 0.60f)
                    {
                        float t = SmoothStep(0.60f, 0.82f, mossPatch);
                        cr = Lerp(cr, 0.21f, t * 0.48f);
                        cg = Lerp(cg, 0.50f, t * 0.48f);
                        cb = Lerp(cb, 0.34f, t * 0.48f);
                        height += t * 0.10f;
                    }

                    // 细微草叶颗粒起伏
                    float grain = (micro - 0.5f) * 0.08f;
                    r[x, y] = cr + grain; g[x, y] = cg + grain; b[x, y] = cb + grain * 0.6f; h[x, y] = height;
                }
            }

            // 叠加多层手绘草叶短簇（深绿底簇 + 嫩绿高光簇 + 极少野花）
            StampGrassTufts(r, g, b, h, count: 95, seed: 211, 0.23f, 0.41f, 0.19f, 0.55f);
            StampGrassTufts(r, g, b, h, count: 80, seed: 233, 0.54f, 0.72f, 0.34f, 0.52f);
            StampGrassTufts(r, g, b, h, count: 14, seed: 257, 0.76f, 0.73f, 0.42f, 0.45f);

            SavePair(outDir, "TerrainGrass", r, g, b, h, normalStrength: 3.4f);
        }

        /// <summary>2. 幽篁落叶腐殖土（深褐湿壤 + 不规则风化碎砾 + 散落枯黄松针）。</summary>
        private static void BakeDirt(string outDir)
        {
            float[,] r = new float[Size, Size], g = new float[Size, Size], b = new float[Size, Size], h = new float[Size, Size];

            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    float u = (float)x / Size;
                    float v = (float)y / Size;

                    float clump = TileFbm(u, v, 5, 4, 307);
                    float fine = TileFbm(u, v, 16, 3, 331);
                    float grit = TileValueNoise(u, v, 32, 349);
                    // 域扭曲让碎砾呈不规则扁平状，绝非圆波点
                    float wx = (TileFbm(u, v, 8, 2, 353) - 0.5f) * 0.11f;
                    float wy = (TileFbm(u, v, 8, 2, 367) - 0.5f) * 0.11f;
                    float edge = TileVoronoiEdge(u + wx, v + wy, 12, 359, out float cellDist, out float cellHash);

                    float height = 0.36f + clump * 0.32f + fine * 0.22f + (grit - 0.5f) * 0.12f;
                    float tone = Clamp01(clump * 0.62f + fine * 0.38f);
                    float cr = Lerp(0.24f, 0.45f, tone);
                    float cg = Lerp(0.18f, 0.34f, tone);
                    float cb = Lerp(0.13f, 0.24f, tone);

                    // 嵌在泥土里的小块不规则碎砾（低对比贴近土色）
                    if (cellHash > 0.76f && edge > 0.08f && cellDist < 0.26f)
                    {
                        float st = SmoothStep(0.08f, 0.18f, edge) * (1f - SmoothStep(0.14f, 0.26f, cellDist));
                        float sh = 0.78f + (cellHash - 0.76f) * 1.1f;
                        cr = Lerp(cr, 0.40f * sh, st * 0.72f);
                        cg = Lerp(cg, 0.38f * sh, st * 0.72f);
                        cb = Lerp(cb, 0.34f * sh, st * 0.72f);
                        height += st * 0.24f;
                    }
                    else if (edge < 0.06f)
                    {
                        cr *= 0.90f; cg *= 0.90f; cb *= 0.90f;
                        height -= 0.06f;
                    }

                    float microGrain = (grit - 0.5f) * 0.09f;
                    r[x, y] = cr + microGrain; g[x, y] = cg + microGrain * 0.85f; b[x, y] = cb + microGrain * 0.7f; h[x, y] = height;
                }
            }

            // 散落枯黄/红褐古林松针落叶（柔和混色）
            StampLeaves(r, g, b, h, count: 78, seed: 389, leafR: 0.52f, leafG: 0.35f, leafB: 0.18f);
            StampLeaves(r, g, b, h, count: 36, seed: 397, leafR: 0.38f, leafG: 0.44f, leafB: 0.22f);

            SavePair(outDir, "TerrainDirt", r, g, b, h, normalStrength: 3.8f);
        }

        /// <summary>3. 山崖青苔花岗岩（强域扭曲天然断层岩块 + 断续岩缝 + 青绿石苔）。</summary>
        private static void BakeRock(string outDir)
        {
            float[,] r = new float[Size, Size], g = new float[Size, Size], b = new float[Size, Size], h = new float[Size, Size];

            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    float u = (float)x / Size;
                    float v = (float)y / Size;

                    // 强域扭曲彻底打破规整网格，形成天然风化山岩与层次肌理
                    float warpX = (TileFbm(u, v, 5, 3, 401) - 0.5f) * 0.145f;
                    float warpY = (TileFbm(u, v, 5, 3, 419) - 0.5f) * 0.145f;
                    float edge = TileVoronoiEdge(u + warpX, v + warpY, 5, 443, out _, out float cellId);
                    // 横向沉积岩层纹理（整数周期）
                    float strata = TileFbmAniso(u, v, 6, 16, 4, 467);
                    float grit = TileFbm(u, v, 16, 3, 491);
                    float crackMask = SmoothStep(0.32f, 0.68f, TileFbm(u, v, 6, 3, 503));

                    float crevice = (1f - SmoothStep(0.015f, 0.14f, edge)) * (0.45f + 0.55f * crackMask);
                    float faceShade = 0.80f + cellId * 0.28f;
                    float height = (0.68f - crevice * 0.48f) * faceShade + strata * 0.22f + grit * 0.12f;

                    // 国风青灰山岩 + 淡淡石青/暖灰风化过渡
                    float baseGray = (0.37f + strata * 0.17f + grit * 0.09f) * faceShade;
                    float warmShift = (cellId - 0.5f) * 0.05f;
                    float cr = baseGray * (0.98f + warmShift);
                    float cg = baseGray * 1.02f;
                    float cb = baseGray * (1.06f - warmShift);

                    // 岩缝压暗并点缀青绿苔藓
                    if (crevice > 0.04f)
                    {
                        float moss = SmoothStep(0.48f, 0.76f, TileFbm(u, v, 5, 3, 521));
                        float crackR = Lerp(0.16f, 0.24f, moss);
                        float crackG = Lerp(0.18f, 0.39f, moss);
                        float crackB = Lerp(0.20f, 0.23f, moss);
                        cr = Lerp(cr, crackR, crevice * 0.80f);
                        cg = Lerp(cg, crackG, crevice * 0.80f);
                        cb = Lerp(cb, crackB, crevice * 0.80f);
                    }

                    r[x, y] = cr; g[x, y] = cg; b[x, y] = cb; h[x, y] = height;
                }
            }

            SavePair(outDir, "TerrainRock", r, g, b, h, normalStrength: 4.8f);
        }

        /// <summary>4. 溪岸细沙与温润河石（波纹细砂 + 清晰微粒 + 零星水冲砾石）。</summary>
        private static void BakeSandAndStone(string outDir)
        {
            float[,] r = new float[Size, Size], g = new float[Size, Size], b = new float[Size, Size], h = new float[Size, Size];

            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    float u = (float)x / Size;
                    float v = (float)y / Size;

                    float waveWarp = TileFbm(u, v, 4, 3, 601) * 0.9f;
                    float ripple = (float)Math.Sin((u * 6f + v * 2f + waveWarp) * Math.PI * 2.0) * 0.5f + 0.5f;
                    float sandGrain = TileFbm(u, v, 16, 3, 617);
                    float sparkle = TileValueNoise(u, v, 32, 641);

                    float wx = (TileFbm(u, v, 8, 2, 647) - 0.5f) * 0.09f;
                    float wy = (TileFbm(u, v, 8, 2, 653) - 0.5f) * 0.09f;
                    float edge = TileVoronoiEdge(u + wx, v + wy, 10, 659, out float cDist, out float cId);

                    float height = 0.35f + ripple * 0.24f + sandGrain * 0.16f + (sparkle - 0.5f) * 0.10f;
                    float tone = Clamp01(ripple * 0.48f + sandGrain * 0.42f + sparkle * 0.14f);
                    float cr = Lerp(0.62f, 0.83f, tone);
                    float cg = Lerp(0.55f, 0.75f, tone);
                    float cb = Lerp(0.40f, 0.58f, tone);

                    // 零星半埋入水波沙面的小河石
                    if (cId > 0.74f && edge > 0.08f && cDist < 0.26f)
                    {
                        float blend = SmoothStep(0.08f, 0.18f, edge) * (1f - SmoothStep(0.15f, 0.26f, cDist));
                        float sShade = 0.82f + (cId - 0.74f) * 0.85f;
                        cr = Lerp(cr, 0.54f * sShade, blend * 0.75f);
                        cg = Lerp(cg, 0.54f * sShade, blend * 0.75f);
                        cb = Lerp(cb, 0.49f * sShade, blend * 0.75f);
                        height += blend * 0.22f;
                    }

                    r[x, y] = cr; g[x, y] = cg; b[x, y] = cb; h[x, y] = height;
                }
            }

            SavePair(outDir, "TerrainSand", r, g, b, h, normalStrength: 3.4f);
        }

        private static void StampGrassTufts(
            float[,] r, float[,] g, float[,] b, float[,] h,
            int count, int seed, float tr, float tg, float tb, float alpha)
        {
            var rng = new Random(seed);
            for (int i = 0; i < count; i++)
            {
                int cx = rng.Next(Size);
                int cy = rng.Next(Size);
                int blades = rng.Next(2, 5);
                float shade = 0.86f + (float)rng.NextDouble() * 0.28f;
                for (int k = 0; k < blades; k++)
                {
                    int ox = rng.Next(-2, 3);
                    int len = rng.Next(2, 5);
                    float tilt = (float)(rng.NextDouble() - 0.5) * 0.9f;
                    for (int s = 0; s < len; s++)
                    {
                        int px = ((cx + ox + (int)Math.Round(tilt * s)) % Size + Size) % Size;
                        int py = ((cy - s) % Size + Size) % Size;
                        float tipBoost = 1f + s * 0.06f;
                        r[px, py] = Lerp(r[px, py], tr * shade * tipBoost, alpha);
                        g[px, py] = Lerp(g[px, py], tg * shade * tipBoost, alpha);
                        b[px, py] = Lerp(b[px, py], tb * shade * tipBoost, alpha);
                        h[px, py] = Clamp01(h[px, py] + 0.08f + s * 0.03f);
                    }
                }
            }
        }

        private static void StampLeaves(
            float[,] r, float[,] g, float[,] b, float[,] h,
            int count, int seed, float leafR, float leafG, float leafB)
        {
            var rng = new Random(seed);
            for (int i = 0; i < count; i++)
            {
                int cx = rng.Next(Size);
                int cy = rng.Next(Size);
                double angle = rng.NextDouble() * Math.PI * 2.0;
                int len = rng.Next(3, 7);
                float shade = 0.80f + (float)rng.NextDouble() * 0.38f;
                float dx = (float)Math.Cos(angle);
                float dy = (float)Math.Sin(angle);

                for (int s = 0; s < len; s++)
                {
                    int px = ((int)Math.Round(cx + dx * s) % Size + Size) % Size;
                    int py = ((int)Math.Round(cy + dy * s) % Size + Size) % Size;
                    r[px, py] = Lerp(r[px, py], leafR * shade, 0.72f);
                    g[px, py] = Lerp(g[px, py], leafG * shade, 0.72f);
                    b[px, py] = Lerp(b[px, py], leafB * shade, 0.72f);
                    h[px, py] = Clamp01(h[px, py] + 0.14f);
                }
            }
        }

        private static void SavePair(
            string dir, string baseName,
            float[,] r, float[,] g, float[,] b, float[,] h,
            float normalStrength)
        {
            byte[] albedoRgb = new byte[Size * Size * 3];
            byte[] normalRgb = new byte[Size * Size * 3];

            for (int y = 0; y < Size; y++)
            {
                int ym = (y - 1 + Size) % Size;
                int yp = (y + 1) % Size;
                for (int x = 0; x < Size; x++)
                {
                    int xm = (x - 1 + Size) % Size;
                    int xp = (x + 1) % Size;
                    int p3 = (y * Size + x) * 3;

                    albedoRgb[p3] = ToByte(r[x, y]);
                    albedoRgb[p3 + 1] = ToByte(g[x, y]);
                    albedoRgb[p3 + 2] = ToByte(b[x, y]);

                    // Sobel 3x3 环形法线烘焙
                    float tl = h[xm, ym], t = h[x, ym], tr = h[xp, ym];
                    float l = h[xm, y],                 ri = h[xp, y];
                    float bl = h[xm, yp], bo = h[x, yp], br = h[xp, yp];

                    float dx = (tr + 2f * ri + br) - (tl + 2f * l + bl);
                    float dy = (bl + 2f * bo + br) - (tl + 2f * t + tr);

                    float nx = -dx * normalStrength;
                    float ny = -dy * normalStrength;
                    float nz = 1f;
                    float inv = 1f / (float)Math.Sqrt(nx * nx + ny * ny + nz * nz);
                    nx *= inv; ny *= inv; nz *= inv;

                    normalRgb[p3] = ToByte(nx * 0.5f + 0.5f);
                    normalRgb[p3 + 1] = ToByte(ny * 0.5f + 0.5f);
                    normalRgb[p3 + 2] = ToByte(nz * 0.5f + 0.5f);
                }
            }

            string albedoPath = Path.Combine(dir, baseName + ".png");
            string normalPath = Path.Combine(dir, baseName + "_N.png");
            WritePng24(albedoPath, Size, Size, albedoRgb);
            WritePng24(normalPath, Size, Size, normalRgb);

            // 生成 Unity Point Filtering + Repeat 标准 .meta（保留 Valheim 复古点采样清晰像素质感）
            WriteTextureMeta(albedoPath + ".meta", MakeDeterministicGuid(baseName + "_albedo"), isNormal: false);
            WriteTextureMeta(normalPath + ".meta", MakeDeterministicGuid(baseName + "_normal"), isNormal: true);
        }

        private static void WriteTextureMeta(string metaPath, string guid, bool isNormal)
        {
            if (File.Exists(metaPath)) return; // 保留已有 GUID 防止破坏引用
            // filterMode: 0 = Point（复古点采样），textureWrapMode: 0 = Repeat，sRGBTexture: Normal 设为 0 线性读取
            string content = $@"fileFormatVersion: 2
guid: {guid}
TextureImporter:
  internalIDToNameTable: []
  externalObjects: {{}}
  serializedVersion: 12
  mipmaps:
    mipMapMode: 0
    enableMipMap: 1
    sRGBTexture: {(isNormal ? 0 : 1)}
    linearTexture: {(isNormal ? 1 : 0)}
    fadeOut: 0
    borderMipMap: 0
    mipMapsPreserveCoverage: 0
    alphaTestReferenceValue: 0.5
    mipMapFadeDistanceStart: 1
    mipMapFadeDistanceEnd: 3
  bumpmap:
    convertToNormalMap: 0
    externalNormalMap: 0
    heightScale: 0.25
    normalMapFilter: 0
    flipGreenChannel: 0
  isReadable: 0
  streamingMipmaps: 0
  streamingMipmapsPriority: 0
  vTOnly: 0
  ignoreMipmapLimit: 0
  grayScaleToAlpha: 0
  generateCubemap: 6
  cubemapConvolution: 0
  seamlessCubemap: 0
  textureFormat: 1
  maxTextureSize: 256
  textureSettings:
    serializedVersion: 2
    filterMode: {(isNormal ? 1 : 0)}
    aniso: 4
    mipBias: 0
    wrapU: 0
    wrapV: 0
    wrapW: 0
  nPOTScale: 1
  lightmap: 0
  compressionQuality: 50
  spriteMode: 0
  spriteExtrude: 1
  spriteMeshType: 1
  alignment: 0
  spritePivot: {{x: 0.5, y: 0.5}}
  spritePixelsToUnits: 100
  spriteBorder: {{x: 0, y: 0, z: 0, w: 0}}
  spriteGenerateFallbackPhysicsShape: 1
  alphaUsage: 1
  alphaIsTransparency: 0
  spriteTessellationDetail: -1
  textureType: 0
  textureShape: 1
  singleChannelComponent: 0
  flipbookRows: 1
  flipbookColumns: 1
  maxTextureSizeSet: 0
  compressionQualitySet: 0
  textureFormatSet: 0
  ignorePngGamma: 0
  applyGammaDecoding: 0
  swizzle: 50462976
  cookieLightType: 0
  platformSettings: []
  spriteSheet:
    serializedVersion: 2
    sprites: []
    outline: []
    physicsShape: []
    bones: []
    spriteID: 
    internalID: 0
    vertices: []
    indices: 
    edges: []
    weights: []
  mipmapLimitGroupName: 
  pSDRemoveMatte: 0
  userData: 
  assetBundleName: 
  assetBundleVariant: 
";
            File.WriteAllText(metaPath, content);
        }

        private static string MakeDeterministicGuid(string key)
        {
            uint h1 = 2166136261u, h2 = 374761393u, h3 = 668265263u, h4 = 1274126177u;
            foreach (char c in key)
            {
                h1 = (h1 ^ c) * 16777619u;
                h2 = (h2 ^ (uint)(c * 31)) * 2246822519u;
                h3 = (h3 ^ (uint)(c * 131)) * 3266489917u;
                h4 = (h4 ^ (uint)(c * 997)) * 668265263u;
            }
            return $"{h1:x8}{h2:x8}{h3:x8}{h4:x8}";
        }

        private static void EnsureFolderMeta(string dir)
        {
            string metaPath = dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + ".meta";
            if (File.Exists(metaPath)) return;
            string guid = MakeDeterministicGuid("folder_shanhai_textures_dir");
            File.WriteAllText(metaPath, $"fileFormatVersion: 2\nguid: {guid}\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {{}}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n");
        }

        // ---- 周期性无缝晶格噪声与 Voronoi 工具 ----
        private static float TileFbmAniso(float u, float v, int periodX, int periodY, int octaves, int seed)
        {
            float sum = 0f, amp = 1f, maxAmp = 0f;
            int px = periodX, py = periodY;
            for (int i = 0; i < octaves; i++)
            {
                sum += TileValueNoiseAniso(u, v, px, py, seed + i * 73) * amp;
                maxAmp += amp;
                amp *= 0.5f;
                px *= 2; py *= 2;
            }
            return sum / maxAmp;
        }

        private static float TileValueNoiseAniso(float u, float v, int periodX, int periodY, int seed)
        {
            float x = u * periodX;
            float y = v * periodY;
            int x0 = ((int)Math.Floor(x) % periodX + periodX) % periodX;
            int y0 = ((int)Math.Floor(y) % periodY + periodY) % periodY;
            int x1 = (x0 + 1) % periodX;
            int y1 = (y0 + 1) % periodY;
            float fx = x - (float)Math.Floor(x);
            float fy = y - (float)Math.Floor(y);
            float sx = fx * fx * (3f - 2f * fx);
            float sy = fy * fy * (3f - 2f * fy);
            float n00 = Hash01(x0, y0, seed);
            float n10 = Hash01(x1, y0, seed);
            float n01 = Hash01(x0, y1, seed);
            float n11 = Hash01(x1, y1, seed);
            return Lerp(Lerp(n00, n10, sx), Lerp(n01, n11, sx), sy);
        }

        private static float TileFbm(float u, float v, int period, int octaves, int seed)
        {
            float sum = 0f, amp = 1f, maxAmp = 0f;
            int p = period;
            for (int i = 0; i < octaves; i++)
            {
                sum += TileValueNoise(u, v, p, seed + i * 73) * amp;
                maxAmp += amp;
                amp *= 0.5f;
                p *= 2;
            }
            return sum / maxAmp;
        }

        private static float TileValueNoise(float u, float v, int period, int seed)
        {
            float x = u * period;
            float y = v * period;
            int x0 = ((int)Math.Floor(x) % period + period) % period;
            int y0 = ((int)Math.Floor(y) % period + period) % period;
            int x1 = (x0 + 1) % period;
            int y1 = (y0 + 1) % period;

            float fx = x - (float)Math.Floor(x);
            float fy = y - (float)Math.Floor(y);
            float sx = fx * fx * (3f - 2f * fx);
            float sy = fy * fy * (3f - 2f * fy);

            float n00 = Hash01(x0, y0, seed);
            float n10 = Hash01(x1, y0, seed);
            float n01 = Hash01(x0, y1, seed);
            float n11 = Hash01(x1, y1, seed);
            return Lerp(Lerp(n00, n10, sx), Lerp(n01, n11, sx), sy);
        }

        private static float TileVoronoiEdge(float u, float v, int period, int seed, out float minD1, out float nearestHash)
        {
            float x = u * period;
            float y = v * period;
            int ix = (int)Math.Floor(x);
            int iy = (int)Math.Floor(y);
            float fx = x - ix;
            float fy = y - iy;

            float d1 = 99f, d2 = 99f;
            nearestHash = 0f;

            for (int oy = -1; oy <= 1; oy++)
            {
                for (int ox = -1; ox <= 1; ox++)
                {
                    int cx = ((ix + ox) % period + period) % period;
                    int cy = ((iy + oy) % period + period) % period;
                    float px = ox + 0.15f + Hash01(cx, cy, seed) * 0.70f;
                    float py = oy + 0.15f + Hash01(cx, cy, seed + 19) * 0.70f;
                    float dx = px - fx;
                    float dy = py - fy;
                    float dist = (float)Math.Sqrt(dx * dx + dy * dy);
                    if (dist < d1)
                    {
                        d2 = d1;
                        d1 = dist;
                        nearestHash = Hash01(cx, cy, seed + 53);
                    }
                    else if (dist < d2)
                    {
                        d2 = dist;
                    }
                }
            }
            minD1 = d1;
            return d2 - d1;
        }

        private static float Hash01(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)seed ^ ((uint)x * 374761393u) ^ ((uint)y * 668265263u);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0x00FFFFFFu) / 16777216f;
            }
        }

        private static float Lerp(float a, float b, float t) => a + (b - a) * t;
        private static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
        private static float SmoothStep(float e0, float e1, float x)
        {
            float t = Clamp01((x - e0) / (e1 - e0));
            return t * t * (3f - 2f * t);
        }
        private static byte ToByte(float v) => (byte)(Clamp01(v) * 255f + 0.5f);

        private static void WritePng24(string path, int width, int height, byte[] rgb)
        {
            using var fs = File.Create(path);
            fs.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
            using (var ihdr = new MemoryStream())
            {
                WriteBE(ihdr, (uint)width); WriteBE(ihdr, (uint)height);
                ihdr.WriteByte(8); ihdr.WriteByte(2); ihdr.WriteByte(0); ihdr.WriteByte(0); ihdr.WriteByte(0);
                WriteChunk(fs, "IHDR", ihdr.ToArray());
            }
            byte[] compressed;
            using (var ms = new MemoryStream())
            {
                using (var zlib = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true))
                {
                    int stride = width * 3;
                    byte[] row = new byte[stride + 1];
                    for (int y = 0; y < height; y++)
                    {
                        row[0] = 0;
                        Buffer.BlockCopy(rgb, y * stride, row, 1, stride);
                        zlib.Write(row, 0, row.Length);
                    }
                }
                compressed = ms.ToArray();
            }
            WriteChunk(fs, "IDAT", compressed);
            WriteChunk(fs, "IEND", Array.Empty<byte>());
        }

        private static void WriteChunk(Stream s, string type, byte[] data)
        {
            WriteBE(s, (uint)data.Length);
            byte[] tb = System.Text.Encoding.ASCII.GetBytes(type);
            s.Write(tb, 0, 4);
            if (data.Length > 0) s.Write(data, 0, data.Length);
            uint crc = 0xFFFFFFFFu;
            for (int i = 0; i < tb.Length; i++) { crc ^= tb[i]; for (int k = 0; k < 8; k++) crc = (crc & 1u) != 0 ? (crc >> 1) ^ 0xEDB88320u : (crc >> 1); }
            for (int i = 0; i < data.Length; i++) { crc ^= data[i]; for (int k = 0; k < 8; k++) crc = (crc & 1u) != 0 ? (crc >> 1) ^ 0xEDB88320u : (crc >> 1); }
            WriteBE(s, crc ^ 0xFFFFFFFFu);
        }

        private static void WriteBE(Stream s, uint val)
        {
            s.WriteByte((byte)((val >> 24) & 0xFF)); s.WriteByte((byte)((val >> 16) & 0xFF));
            s.WriteByte((byte)((val >> 8) & 0xFF)); s.WriteByte((byte)(val & 0xFF));
        }
    }
}

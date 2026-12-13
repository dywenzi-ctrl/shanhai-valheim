using ShanHai.Core.World;
using UnityEngine;

namespace ShanHai.UnityRuntime
{
    /// <summary>
    /// 20km 远景低模山海大网格（对应 Valheim DistantTerrain）。
    /// - 仅用于绘制几公里外的远山、雪峰与海岛轮廓，不挂载任何 MeshCollider，无植被；
    /// - 轻微下沉 -0.6m 以避免与活跃 64m 区块产生 Z-Fighting 深度闪烁。
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class DistantTerrainMesh : MonoBehaviour
    {
        public int GridResolution = 160; // 161×161 顶点覆盖 20km，仅 ~2.5 万顶点即可展现全域山海天际线

        public void Build(WorldGenerator generator, Material terrainMaterial)
        {
            var mf = GetComponent<MeshFilter>();
            var mr = GetComponent<MeshRenderer>();
            if (terrainMaterial != null)
            {
                mr.sharedMaterial = terrainMaterial;
                // 5×5 区块至少覆盖玩家周围 128 米，给追踪镜头与区块切换留出余量。
                var properties = new MaterialPropertyBlock();
                properties.SetFloat("_NearCutoff", 100f);
                mr.SetPropertyBlock(properties);
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            int side = GridResolution + 1;
            int total = side * side;
            var verts = new Vector3[total];
            var colors = new Color[total];
            var tris = new int[GridResolution * GridResolution * 6];

            float extent = WorldGenerator.WorldRadius;
            float step = (extent * 2f) / GridResolution;

            for (int z = 0; z < side; z++)
            {
                float wz = -extent + z * step;
                for (int x = 0; x < side; x++)
                {
                    float wx = -extent + x * step;
                    int idx = z * side + x;
                    float h = generator.GetHeightAndBiome(wx, wz, out BiomeType biome);
                    float slope = generator.EstimateSlope(wx, wz, step * 0.5f);
                    SurfaceWeights w = generator.ComputeSurfaceWeights(wx, wz, h, slope, biome);

                    // 下沉 0.8m 防止与高精度 64m 活跃区块叠加闪烁
                    verts[idx] = new Vector3(wx, h - 0.8f, wz);
                    colors[idx] = new Color(w.R, w.G, w.B, w.A);
                }
            }

            int t = 0;
            for (int z = 0; z < GridResolution; z++)
            {
                for (int x = 0; x < GridResolution; x++)
                {
                    int i00 = z * side + x;
                    int i10 = i00 + 1;
                    int i01 = i00 + side;
                    int i11 = i01 + 1;

                    tris[t++] = i00; tris[t++] = i01; tris[t++] = i11;
                    tris[t++] = i00; tris[t++] = i11; tris[t++] = i10;
                }
            }

            var mesh = new Mesh
            {
                name = "DistantWorld20kmMesh",
                indexFormat = UnityEngine.Rendering.IndexFormat.UInt32
            };
            mesh.vertices = verts;
            mesh.colors = colors;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mf.sharedMesh = mesh;
        }
    }
}

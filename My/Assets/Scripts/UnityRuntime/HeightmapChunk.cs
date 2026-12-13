using ShanHai.Core.World;
using UnityEngine;

namespace ShanHai.UnityRuntime
{
    /// <summary>
    /// 单个 64m × 64m 地形区块运行时组件（严格对应 Valheim Heightmap）。
    /// - 拥有 65×65 = 4,225 个顶点网格与同步 MeshCollider；
    /// - 共享静态三角形索引缓冲，零 GC 快速切换与池化复用；
    /// - 支持玩家锄地平地、镐子挖坑、铺青石板后毫秒级局部重建。
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider))]
    public sealed class HeightmapChunk : MonoBehaviour
    {
        private static int[] _sharedTriangles;

        private MeshFilter _meshFilter;
        private MeshRenderer _meshRenderer;
        private MeshCollider _meshCollider;
        private Mesh _mesh;
        private Meadow _meadow;
        private bool _grassDirty;

        private readonly Vector3[] _vertices = new Vector3[TerrainDelta.TotalVertices];
        private readonly Color[] _colors = new Color[TerrainDelta.TotalVertices];
        private readonly Vector2[] _uvs = new Vector2[TerrainDelta.TotalVertices];

        public ZoneCoord Zone { get; private set; }
        public HeightmapData Data { get; private set; }

        private void Awake()
        {
            gameObject.layer = ShanHaiLayers.Terrain;
            _meshFilter = GetComponent<MeshFilter>();
            _meshRenderer = GetComponent<MeshRenderer>();
            _meshCollider = GetComponent<MeshCollider>();

            EnsureSharedTriangles();

            _mesh = new Mesh
            {
                name = "HeightmapChunkMesh",
                indexFormat = UnityEngine.Rendering.IndexFormat.UInt16
            };
            _mesh.MarkDynamic();
            _meshFilter.sharedMesh = _mesh;

            // 初始化固定 UV（每米 1 单位，与 Shader 像素密度对齐）
            for (int vz = 0; vz < TerrainDelta.VertsPerSide; vz++)
            {
                for (int vx = 0; vx < TerrainDelta.VertsPerSide; vx++)
                {
                    _uvs[TerrainDelta.ToIndex(vx, vz)] = new Vector2(vx, vz);
                }
            }
        }

        public void SetMaterial(Material terrainMaterial)
        {
            if (_meshRenderer != null && terrainMaterial != null)
            {
                _meshRenderer.sharedMaterial = terrainMaterial;
            }
        }

        /// <summary>
        /// 将后台线程算好的 HeightmapData 应用到 Unity Mesh 与 MeshCollider。
        /// </summary>
        public void ApplyData(HeightmapData data)
        {
            Data = data;
            Zone = data.Zone;
            transform.position = new Vector3(data.OriginX, 0f, data.OriginZ);
            gameObject.name = $"Zone_{Zone.X}_{Zone.Z}";

            for (int vz = 0; vz < TerrainDelta.VertsPerSide; vz++)
            {
                for (int vx = 0; vx < TerrainDelta.VertsPerSide; vx++)
                {
                    int idx = TerrainDelta.ToIndex(vx, vz);
                    _vertices[idx] = new Vector3(vx, data.FinalHeights[idx], vz);

                    SurfaceWeights w = data.Weights[idx];
                    _colors[idx] = new Color(w.R, w.G, w.B, w.A);
                }
            }

            _mesh.Clear();
            _mesh.vertices = _vertices;
            _mesh.colors = _colors;
            _mesh.uv = _uvs;
            _mesh.triangles = _sharedTriangles;
            _mesh.RecalculateNormals();
            _mesh.RecalculateBounds();

            // 刷新物理碰撞（重新赋值以通知 PhysX 更新）
            _meshCollider.sharedMesh = null;
            _meshCollider.sharedMesh = _mesh;
            _grassDirty = true;
        }

        // 着色器在镜头 38 米外收起草叶，额外预留肩后相机距离。远处区块无需生成草网格。
        internal void UpdateMeadow(Vector3 eye, System.Func<Vector3,bool> keepClear)
        {
            float x = Mathf.Max(0,Mathf.Abs(eye.x-Data.OriginX-32)-32);
            float z = Mathf.Max(0,Mathf.Abs(eye.z-Data.OriginZ-32)-32);
            if (x*x+z*z > 48*48)
            {
                if (_meadow != null && _meadow.gameObject.activeSelf) _meadow.gameObject.SetActive(false);
                return;
            }
            if (_meadow == null)
            {
                var grass = new GameObject("草甸");
                grass.transform.SetParent(transform, false);
                _meadow = grass.AddComponent<Meadow>();
            }
            if (!_meadow.gameObject.activeSelf) _meadow.gameObject.SetActive(true);
            if (!_grassDirty) return;
            _meadow.Plant(Data,keepClear);
            _grassDirty = false;
        }

        private static void EnsureSharedTriangles()
        {
            if (_sharedTriangles != null)
            {
                return;
            }

            const int w = TerrainDelta.GridWidth;
            _sharedTriangles = new int[w * w * 6];
            int t = 0;

            for (int vz = 0; vz < w; vz++)
            {
                for (int vx = 0; vx < w; vx++)
                {
                    int i00 = TerrainDelta.ToIndex(vx, vz);
                    int i10 = TerrainDelta.ToIndex(vx + 1, vz);
                    int i01 = TerrainDelta.ToIndex(vx, vz + 1);
                    int i11 = TerrainDelta.ToIndex(vx + 1, vz + 1);

                    // Unity 左手坐标系顺时针正面朝上
                    _sharedTriangles[t++] = i00;
                    _sharedTriangles[t++] = i01;
                    _sharedTriangles[t++] = i11;

                    _sharedTriangles[t++] = i00;
                    _sharedTriangles[t++] = i11;
                    _sharedTriangles[t++] = i10;
                }
            }
        }
    }
}

using System.Collections.Generic;
using ShanHai.Core.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShanHai.UnityRuntime
{
    /// <summary>区块内合批草叶。三角插值与地形三角形的对角线一致，锄地和铺路同时更新。</summary>
    internal sealed class Meadow : MonoBehaviour
    {
        private Mesh _mesh;
        private Material _material;
        // 主线程逐块上传，复用构建缓冲，避免为每个池化区块保留一套列表。
        private static readonly List<Vector3> _vertices = new List<Vector3>();
        private static readonly List<Color32> _colors = new List<Color32>();
        private static readonly List<Vector2> _uv = new List<Vector2>();
        private static readonly List<int> _indices = new List<int>();

        private void Awake()
        {
            _mesh = new Mesh { name = "桃源草木" };
            gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var renderer = gameObject.AddComponent<MeshRenderer>();
            _material = new Material(Resources.Load<Shader>("ShanHai/Meadow"));
            renderer.sharedMaterial = _material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        private void Triangle(Vector3 a, Vector3 b, Vector3 c, Color32 baseColor, Color32 tip, float height, float seed = 0)
        {
            int index = _vertices.Count;
            _vertices.Add(a);
            _vertices.Add(b);
            _vertices.Add(c);
            _uv.Add(new Vector2(0,seed));
            _uv.Add(new Vector2(0,seed));
            _uv.Add(new Vector2(height,seed));
            _colors.Add(baseColor);
            _colors.Add(baseColor);
            _colors.Add(tip);
            _indices.Add(index);
            _indices.Add(index+1);
            _indices.Add(index+2);
        }

        public void Plant(HeightmapData data, System.Func<Vector3,bool> keepClear)
        {
            var random = new System.Random(unchecked(data.Zone.X * 91223 ^ data.Zone.Z * 19333 ^ 871));
            for (int z = 0; z < TerrainDelta.GridWidth; z++)
            for (int x = 0; x < TerrainDelta.GridWidth; x++)
            {
                int i = TerrainDelta.ToIndex(x,z);
                float u = (float)random.NextDouble();
                float v = (float)random.NextDouble();
                if (data.Weights[i].R < .52f || data.FinalHeights[i] < 1.3f) continue;
                float h00 = data.FinalHeights[i];
                float h11 = data.FinalHeights[i + TerrainDelta.VertsPerSide + 1];
                float y = u > v ? h00*(1-u) + h11*v + data.FinalHeights[i+1]*(u-v)
                    : h00*(1-v) + h11*u + data.FinalHeights[i+TerrainDelta.VertsPerSide]*(v-u);
                Vector3 root = new Vector3(x+u,y-.026f,z+v);
                if (keepClear != null && keepClear(new Vector3(data.OriginX+root.x,y,data.OriginZ+root.z))) continue;
                float variation = Mathf.PerlinNoise((data.OriginX+x)*.2f,(data.OriginZ+z)*.2f);
                float length = Mathf.Lerp(.075f,.32f,variation) * (.62f+v*.6f);
                for (int k = 0; k < 5; k++)
                {
                    float angle = u*6.28f + k*2.4f;
                    Vector3 dir = new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
                    Vector3 origin = root + dir*.064f;
                    Vector3 edge = new Vector3(-dir.z,0,dir.x)*.034f;
                    float height = length * (1-.112f*k);
                    var tip = variation > .54f ? new Color32(121,153,41,255) : new Color32(69,126,56,255);
                    Triangle(origin-edge,origin+edge,origin+Vector3.up*height+dir*.093f,
                        new Color32(20,48,23,255),tip,height);
                }
            }
            Upload();
        }

        public void Petals()
        {
            var random = new System.Random(384);
            for (int i=0; i<120; i++)
            {
                Vector3 p = new Vector3((float)random.NextDouble()*16-8,0,(float)random.NextDouble()*6-4);
                Color32 color = new Color32(255,143,126,255);
                Triangle(p, p + new Vector3(.039f,.013f,.016f), p+new Vector3(.021f,.052f,-.038f),
                    color, new Color32(255,211,184,255),0,(i+1)/121f);
            }
            Upload();
            _mesh.bounds = new Bounds(new Vector3(0,2.5f,0),new Vector3(21,7,13));
        }

        private void Upload()
        {
            _mesh.Clear();
            _mesh.SetVertices(_vertices);
            _mesh.SetColors(_colors);
            _mesh.SetUVs(0,_uv);
            _mesh.SetTriangles(_indices,0);
            _vertices.Clear();
            _colors.Clear();
            _uv.Clear();
            _indices.Clear();
        }

        private void OnDestroy()
        {
            Destroy(_mesh);
            Destroy(_material);
        }
    }
}

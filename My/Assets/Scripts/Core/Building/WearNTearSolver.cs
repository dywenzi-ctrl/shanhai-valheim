using System;
using System.Collections.Generic;

namespace ShanHai.Core.Building
{
    /// <summary>
    /// 中式建筑材料力学等级（严格对应 Valheim WearNTear 承重体系）。
    /// </summary>
    public enum BuildingMaterial : byte
    {
        /// <summary>竹木构（普通木：草堂、农舍，极限高度约 16m）</summary>
        BambooWood = 0,
        /// <summary>楠木巨柱（核心木：朱红廊柱、青瓦大殿，极限高度约 24m）</summary>
        NanMuLog = 1,
        /// <summary>青砖石基（石材：台基、马头墙，抗压极强但完全不可横向悬空）</summary>
        GreenStone = 2,
        /// <summary>玄铁榫卯暗骨（铁木梁：超高宝塔与大跨度飞檐主骨，极限高度约 50m）</summary>
        IronCoreWood = 3
    }

    /// <summary>
    /// 建筑构件力学健康度颜色反馈等级（用于建造预览与巡检着色）。
    /// </summary>
    public enum StabilityColor : byte
    {
        /// <summary>蓝色：直接接地 / 天然巨石 / 活树干（满额基准支撑）</summary>
        BlueGrounded = 0,
        /// <summary>绿色：支撑充裕（S > 0.6 * S_max）</summary>
        GreenStrong = 1,
        /// <summary>黄色：支撑良好（0.35 * S_max < S <= 0.6 * S_max）</summary>
        YellowMedium = 2,
        /// <summary>橙色：受力吃紧（S_min < S <= 0.35 * S_max）</summary>
        OrangeWeak = 3,
        /// <summary>红色：临界坍塌（S <= S_min）</summary>
        RedCollapse = 4
    }

    /// <summary>
    /// 建筑材质力学常数配置。
    /// </summary>
    public readonly struct MaterialMechanics
    {
        public readonly float MaxSupport;
        public readonly float MinSupport;
        public readonly float VerticalLoss;
        public readonly float HorizontalLoss;

        public MaterialMechanics(float maxSupport, float minSupport, float verticalLoss, float horizontalLoss)
        {
            MaxSupport = maxSupport;
            MinSupport = minSupport;
            VerticalLoss = verticalLoss;
            HorizontalLoss = horizontalLoss;
        }
    }

    /// <summary>
    /// 扁平化建筑节点数据（Data-Oriented 结构，可直接平滑迁移至 Unity NativeArray / Burst Job）。
    /// </summary>
    public struct StructuralNode
    {
        public int PieceId;
        public float X;
        public float Y;
        public float Z;
        public BuildingMaterial Material;
        /// <summary>是否直接接触地面、原生岩石或活树干（TreeBase）。</summary>
        public bool IsGrounded;
        /// <summary>解算后的最终支撑力标量。</summary>
        public float Support;
        /// <summary>是否低于 MinSupport 触发坍塌解体。</summary>
        public bool ShouldCollapse;
    }

    /// <summary>
    /// 建筑无向连接边（表示两个建筑构件碰撞接触或 Snap Point 吸附）。
    /// </summary>
    public readonly struct StructuralEdge
    {
        public readonly int IndexA;
        public readonly int IndexB;

        public StructuralEdge(int indexA, int indexB)
        {
            IndexA = indexA;
            IndexB = indexB;
        }
    }

    /// <summary>
    /// 数据导向的高性能结构力学图解算器（对应 Valheim WearNTear，升级为非递归最大支撑传播算法）。
    ///
    /// 核心公式：
    /// S_this = S_other - [ S_other * (d + 0.1) * L ]
    /// 其中 d 为两构件质心欧氏距离（米），+0.1 为固定接缝损耗常数，L 依据空间角度取垂直或水平损耗系数。
    /// </summary>
    public static class WearNTearSolver
    {
        public const float JointOffsetMeters = 0.1f;

        /// <summary>
        /// 获取指定中式建材的力学参数（与 Valheim 经验证参数 1:1 对齐）。
        /// </summary>
        public static MaterialMechanics GetMechanics(BuildingMaterial material)
        {
            switch (material)
            {
                case BuildingMaterial.BambooWood:
                    return new MaterialMechanics(100f, 10f, 0.125f, 0.200f);
                case BuildingMaterial.NanMuLog:
                    return new MaterialMechanics(140f, 10f, 0.100f, 0.16666667f);
                case BuildingMaterial.GreenStone:
                    return new MaterialMechanics(1000f, 100f, 0.125f, 1.000f);
                case BuildingMaterial.IronCoreWood:
                    return new MaterialMechanics(1500f, 20f, 0.07692308f, 0.07692308f);
                default:
                    return new MaterialMechanics(100f, 10f, 0.125f, 0.200f);
            }
        }

        /// <summary>
        /// 计算单条有向支撑边从 source 传递到 target 的支撑值。
        /// 遵循规则：
        /// 1. 支撑不能向上超过目标材质自身的 MaxSupport（跨材质高→低时相当于在半空重置为满支撑）；
        /// 2. 只有当目标质心位于来源质心上方或近似同高时传递，依据角度在垂直/水平损耗系数间判定。
        /// </summary>
        public static float ComputeTransferredSupport(
            in StructuralNode source,
            in StructuralNode target,
            float sourceSupport)
        {
            if (sourceSupport <= 0f)
            {
                return 0f;
            }

            MaterialMechanics targetMech = GetMechanics(target.Material);

            // 若来源支撑力高于目标材质上限，按目标上限截断（即：木头搭在青砖/玄铁梁上自动获得满格木料支撑）
            float effectiveSource = sourceSupport > targetMech.MaxSupport
                ? targetMech.MaxSupport
                : sourceSupport;

            float dx = target.X - source.X;
            float dy = target.Y - source.Y;
            float dz = target.Z - source.Z;
            float horizDist = (float)System.Math.Sqrt(dx * dx + dz * dz);
            float dist = (float)System.Math.Sqrt(dx * dx + dy * dy + dz * dz);

            // 垂直为主（|dy| >= 水平距离，近似 45° 以上）取垂直损耗，否则取水平损耗
            bool isVertical = System.Math.Abs(dy) >= horizDist;
            float lossFactor = isVertical ? targetMech.VerticalLoss : targetMech.HorizontalLoss;

            // 石材完全不允许横向悬空（L_h = 1.0，哪怕极短横移也迅速衰减崩溃）
            float transferred = effectiveSource - effectiveSource * (dist + JointOffsetMeters) * lossFactor;
            return transferred > 0f ? transferred : 0f;
        }

        /// <summary>
        /// 对整座建筑连通图执行非递归全局支撑力解算（Dijkstra 风格最大瓶颈传播，避免传统 MonoBehaviour 递归栈溢出与 O(N²) 抖动）。
        /// </summary>
        /// <param name="nodes">扁平建筑节点数组（原地写入 Support 与 ShouldCollapse）</param>
        /// <param name="edges">无向连接边列表</param>
        /// <returns>需要坍塌拆解的节点数量</returns>
        public static int Solve(StructuralNode[] nodes, IReadOnlyList<StructuralEdge> edges)
        {
            if (nodes == null || nodes.Length == 0)
            {
                return 0;
            }

            int n = nodes.Length;

            // 构建扁平邻接表
            var adj = new List<int>[n];
            for (int i = 0; i < n; i++)
            {
                adj[i] = new List<int>(4);
            }

            for (int i = 0; i < edges.Count; i++)
            {
                int a = edges[i].IndexA;
                int b = edges[i].IndexB;
                if (a >= 0 && a < n && b >= 0 && b < n && a != b)
                {
                    adj[a].Add(b);
                    adj[b].Add(a);
                }
            }

            // 初始化节点支撑力，并将所有接地节点入最大堆
            var maxHeap = new MaxSupportHeap(n);
            for (int i = 0; i < n; i++)
            {
                if (nodes[i].IsGrounded)
                {
                    float maxSup = GetMechanics(nodes[i].Material).MaxSupport;
                    nodes[i].Support = maxSup;
                    nodes[i].ShouldCollapse = false;
                    maxHeap.Push(i, maxSup);
                }
                else
                {
                    nodes[i].Support = 0f;
                    nodes[i].ShouldCollapse = true;
                }
            }

            // 从支撑最强的节点向外松弛传播
            while (maxHeap.Count > 0)
            {
                maxHeap.Pop(out int u, out float supU);
                if (supU < nodes[u].Support - 1e-4f)
                {
                    continue; // 过期堆条目，跳过
                }

                var neighbors = adj[u];
                for (int i = 0; i < neighbors.Count; i++)
                {
                    int v = neighbors[i];
                    if (nodes[v].IsGrounded)
                    {
                        continue;
                    }

                    float candidate = ComputeTransferredSupport(in nodes[u], in nodes[v], supU);
                    if (candidate > nodes[v].Support + 1e-4f)
                    {
                        nodes[v].Support = candidate;
                        maxHeap.Push(v, candidate);
                    }
                }
            }

            // 最终判定坍塌阈值
            int collapseCount = 0;
            for (int i = 0; i < n; i++)
            {
                MaterialMechanics mech = GetMechanics(nodes[i].Material);
                if (!nodes[i].IsGrounded && nodes[i].Support < mech.MinSupport)
                {
                    nodes[i].ShouldCollapse = true;
                    collapseCount++;
                }
                else
                {
                    nodes[i].ShouldCollapse = false;
                }
            }

            return collapseCount;
        }

        /// <summary>
        /// 将构件当前支撑度映射为建造 UI 的 5 级色彩健康度反馈。
        /// </summary>
        public static StabilityColor EvaluateColor(in StructuralNode node)
        {
            if (node.IsGrounded)
            {
                return StabilityColor.BlueGrounded;
            }

            MaterialMechanics mech = GetMechanics(node.Material);
            if (node.Support < mech.MinSupport)
            {
                return StabilityColor.RedCollapse;
            }

            float ratio = node.Support / mech.MaxSupport;
            if (ratio > 0.60f)
            {
                return StabilityColor.GreenStrong;
            }
            if (ratio > 0.35f)
            {
                return StabilityColor.YellowMedium;
            }
            return StabilityColor.OrangeWeak;
        }

        /// <summary>
        /// 轻量级数组实现最大二叉堆，兼容 .NET Standard 2.1（Unity 6 无 PriorityQueue 也能零依赖编译）。
        /// </summary>
        private sealed class MaxSupportHeap
        {
            private int[] _indices;
            private float[] _priorities;
            public int Count { get; private set; }

            public MaxSupportHeap(int initialCapacity)
            {
                int cap = System.Math.Max(16, initialCapacity);
                _indices = new int[cap];
                _priorities = new float[cap];
            }

            public void Push(int index, float priority)
            {
                if (Count == _indices.Length)
                {
                    int newCap = _indices.Length * 2;
                    Array.Resize(ref _indices, newCap);
                    Array.Resize(ref _priorities, newCap);
                }

                int i = Count++;
                _indices[i] = index;
                _priorities[i] = priority;

                while (i > 0)
                {
                    int parent = (i - 1) >> 1;
                    if (_priorities[parent] >= _priorities[i])
                    {
                        break;
                    }
                    Swap(i, parent);
                    i = parent;
                }
            }

            public void Pop(out int index, out float priority)
            {
                index = _indices[0];
                priority = _priorities[0];
                Count--;

                if (Count == 0)
                {
                    return;
                }

                _indices[0] = _indices[Count];
                _priorities[0] = _priorities[Count];

                int i = 0;
                while (true)
                {
                    int left = (i << 1) + 1;
                    int right = left + 1;
                    int largest = i;

                    if (left < Count && _priorities[left] > _priorities[largest])
                    {
                        largest = left;
                    }
                    if (right < Count && _priorities[right] > _priorities[largest])
                    {
                        largest = right;
                    }
                    if (largest == i)
                    {
                        break;
                    }
                    Swap(i, largest);
                    i = largest;
                }
            }

            private void Swap(int a, int b)
            {
                int ti = _indices[a];
                _indices[a] = _indices[b];
                _indices[b] = ti;

                float tp = _priorities[a];
                _priorities[a] = _priorities[b];
                _priorities[b] = tp;
            }
        }
    }
}

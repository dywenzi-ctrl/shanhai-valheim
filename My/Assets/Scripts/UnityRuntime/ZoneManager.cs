using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;
using ShanHai.Core.Math;
using ShanHai.Core.Inventory;
using ShanHai.Core.Persistence;
using ShanHai.Core.World;
using UnityEngine;

namespace ShanHai.UnityRuntime
{
    /// <summary>
    /// 64m × 64m 区块流式加载管理器（对应 Valheim ZoneSystem）。
    /// - 以玩家所在 Zone 为中心维持 (2*ActiveRadius+1)^2 活跃区块圈（默认 5×5 = 25 块）；
    /// - 全部 65×65 高度计算交由后台线程池异步执行，主线程每帧至多提交 2 块 Mesh，彻底消除跨区块卡顿；
    /// - 远离的区块自动卸载回对象池，零额外内存泄漏。
    /// </summary>
    public sealed class ZoneManager : MonoBehaviour
    {
        [Header("流式加载配置")]
        public int ActiveRadius = 2; // 2 => 5×5 = 25 个 64m 区块（半径 160m 活跃区）
        public int MaxMeshUploadsPerFrame = 2;

        [Header("引用")]
        public Transform PlayerTarget;
        public Material TerrainMaterial;
        public Material BambooPropMaterial;
        public Material RockPropMaterial;
        public System.Action<GameObject, bool> DecorateTree;
        public System.Action<GameObject> DecorateRock;
        public System.Func<Vector3,bool> KeepClearOfGrass;
        public System.Action<ItemAmount, Vector3> OnHarvest;
        public System.Action<Vector3, float> OnGroundChanged;

        public WorldGenerator Generator { get; private set; }
        public WorldSaveState SaveState { get; private set; }

        private readonly Dictionary<ZoneCoord, HeightmapChunk> _activeChunks = new Dictionary<ZoneCoord, HeightmapChunk>();
        private readonly Dictionary<ZoneCoord, GameObject> _activeVegRoots = new Dictionary<ZoneCoord, GameObject>();
        private readonly HashSet<ZoneCoord> _pendingZones = new HashSet<ZoneCoord>();
        private readonly ConcurrentQueue<HeightmapData> _completedBuilds = new ConcurrentQueue<HeightmapData>();
        private readonly Stack<HeightmapChunk> _chunkPool = new Stack<HeightmapChunk>();

        private ZoneCoord _lastCenterZone = new ZoneCoord(int.MinValue, int.MinValue);

        public void Initialize(WorldGenerator generator, WorldSaveState saveState, Transform playerTarget, Material terrainMat)
        {
            Generator = generator;
            SaveState = saveState;
            PlayerTarget = playerTarget;
            TerrainMaterial = terrainMat;

            // 首帧立即同步生成玩家脚下及相邻区块，防止开局物理碰撞未就绪导致角色掉穿
            if (PlayerTarget != null)
            {
                ZoneCoord center = WorldGenerator.WorldToZone(PlayerTarget.position.x, PlayerTarget.position.z);
                for (int dz = -1; dz <= 0; dz++)
                {
                    for (int dx = -1; dx <= 0; dx++)
                    {
                        BuildZoneImmediately(new ZoneCoord(center.X + dx, center.Z + dz));
                    }
                }
            }

            ForceRefreshAroundPlayer();
        }

        /// <summary>
        /// 在主线程同步立即生成单个 64m 区块及碰撞体（仅用于开局出生点首帧防掉穿）。
        /// </summary>
        public void BuildZoneImmediately(ZoneCoord coord)
        {
            if (Generator == null || _activeChunks.ContainsKey(coord)) return;

            TerrainDelta delta = null;
            if (SaveState != null)
            {
                SaveState.TerrainDeltas.TryGetValue(coord, out delta);
                SaveState.GeneratedZones.Add(coord);
            }

            var data = new HeightmapData(coord);
            data.Build(Generator, delta);
            HeightmapChunk chunk = AcquireChunk();
            chunk.ApplyData(data);
            _activeChunks[coord] = chunk;
            SpawnZoneVegetation(data);
        }

        private void Update()
        {
            if (Generator == null || PlayerTarget == null)
            {
                return;
            }

            ZoneCoord currentZone = WorldGenerator.WorldToZone(PlayerTarget.position.x, PlayerTarget.position.z);
            if (!currentZone.Equals(_lastCenterZone))
            {
                _lastCenterZone = currentZone;
                UpdateActiveWindow(currentZone);
            }

            // 分帧提交后台算好的高度图到主线程 Mesh，平滑帧时间
            int uploaded = 0;
            while (uploaded < MaxMeshUploadsPerFrame && _completedBuilds.TryDequeue(out HeightmapData data))
            {
                _pendingZones.Remove(data.Zone);
                if (_activeChunks.ContainsKey(data.Zone)) continue;

                // 如果玩家已经跑远则直接丢弃
                if (System.Math.Abs(data.Zone.X - _lastCenterZone.X) > ActiveRadius ||
                    System.Math.Abs(data.Zone.Z - _lastCenterZone.Z) > ActiveRadius)
                {
                    continue;
                }

                HeightmapChunk chunk = AcquireChunk();
                chunk.ApplyData(data);
                _activeChunks[data.Zone] = chunk;

                SpawnZoneVegetation(data);
                uploaded++;
            }
            Vector3 eye = PlayerTarget.position;
            foreach (var pair in _activeChunks)
                pair.Value.UpdateMeadow(eye, KeepClearOfGrass);
        }

        public void ForceRefreshAroundPlayer()
        {
            if (PlayerTarget == null || Generator == null) return;
            _lastCenterZone = WorldGenerator.WorldToZone(PlayerTarget.position.x, PlayerTarget.position.z);
            UpdateActiveWindow(_lastCenterZone);
        }

        /// <summary>
        /// 在世界坐标处执行实时地形修改（挖坑 / 垫高 / 铺青石板），并同步刷新相邻跨边区块无缝衔接。
        /// </summary>
        public void ModifyTerrainAt(Vector3 worldPos, float radius, float heightDelta, TerrainDelta.PaintType? paint = null)
        {
            if (Generator == null || SaveState == null) return;

            int minZx = Mathf.FloorToInt((worldPos.x - radius) / WorldGenerator.ZoneSize);
            int maxZx = Mathf.FloorToInt((worldPos.x + radius) / WorldGenerator.ZoneSize);
            int minZz = Mathf.FloorToInt((worldPos.z - radius) / WorldGenerator.ZoneSize);
            int maxZz = Mathf.FloorToInt((worldPos.z + radius) / WorldGenerator.ZoneSize);

            for (int zz = minZz; zz <= maxZz; zz++)
            {
                for (int zx = minZx; zx <= maxZx; zx++)
                {
                    var coord = new ZoneCoord(zx, zz);
                    TerrainDelta td = SaveState.GetOrCreateTerrainDelta(coord);
                    float localX = worldPos.x - zx * WorldGenerator.ZoneSize;
                    float localZ = worldPos.z - zz * WorldGenerator.ZoneSize;

                    bool dirty = false;
                    if (Mathf.Abs(heightDelta) > 0.001f)
                    {
                        dirty |= td.ApplyRaiseOrLower(localX, localZ, radius, heightDelta);
                    }
                    if (paint.HasValue)
                    {
                        dirty |= td.ApplyPaint(localX, localZ, radius, paint.Value);
                    }

                    if (dirty && _activeChunks.TryGetValue(coord, out HeightmapChunk chunk))
                    {
                        var rebuilt = new HeightmapData(coord);
                        rebuilt.Build(Generator, td);
                        chunk.ApplyData(rebuilt);
                    }
                }
            }
            if (Mathf.Abs(heightDelta) > .001f)
            {
                Physics.SyncTransforms();
                OnGroundChanged?.Invoke(worldPos, radius + 4f);
            }
        }

        private void UpdateActiveWindow(ZoneCoord center)
        {
            // 1. 卸载离开活跃圈的区块
            var toUnload = new List<ZoneCoord>();
            foreach (var kv in _activeChunks)
            {
                if (System.Math.Abs(kv.Key.X - center.X) > ActiveRadius ||
                    System.Math.Abs(kv.Key.Z - center.Z) > ActiveRadius)
                {
                    toUnload.Add(kv.Key);
                }
            }

            for (int i = 0; i < toUnload.Count; i++)
            {
                ZoneCoord z = toUnload[i];
                ReleaseChunk(_activeChunks[z]);
                _activeChunks.Remove(z);

                if (_activeVegRoots.TryGetValue(z, out GameObject vegRoot))
                {
                    Destroy(vegRoot);
                    _activeVegRoots.Remove(z);
                }
            }

            // 2. 异步请求新进入活跃圈的区块
            for (int dz = -ActiveRadius; dz <= ActiveRadius; dz++)
            {
                for (int dx = -ActiveRadius; dx <= ActiveRadius; dx++)
                {
                    var coord = new ZoneCoord(center.X + dx, center.Z + dz);
                    if (_activeChunks.ContainsKey(coord) || _pendingZones.Contains(coord))
                    {
                        continue;
                    }

                    _pendingZones.Add(coord);
                    TerrainDelta delta = null;
                    if (SaveState != null)
                    {
                        SaveState.TerrainDeltas.TryGetValue(coord, out delta);
                        SaveState.GeneratedZones.Add(coord);
                    }

                    WorldGenerator genRef = Generator;
                    Task.Run(() =>
                    {
                        var hm = new HeightmapData(coord);
                        hm.Build(genRef, delta);
                        _completedBuilds.Enqueue(hm);
                    });
                }
            }
        }

        /// <summary>
        /// 按区块确定性子种子在陆地上撒出可砍伐竹木与山石（原型期使用轻量原语，后期直接替换为低模 Prefab）。
        /// </summary>
        private void SpawnZoneVegetation(HeightmapData data)
        {
            var root = new GameObject($"Veg_{data.Zone.X}_{data.Zone.Z}");
            root.transform.SetParent(transform, false);
            _activeVegRoots[data.Zone] = root;

            int zoneSeed = Generator.Seed ^ (data.Zone.X * 73856093) ^ (data.Zone.Z * 19349663);

            // 每 64m 区块尝试放置最多 14 棵竹木/古树与 4 块山石
            for (int i = 0; i < 18; i++)
            {
                float rx = FastNoise.Hash2D01(i, 1, zoneSeed) * 60f + 2f;
                float rz = FastNoise.Hash2D01(i, 2, zoneSeed) * 60f + 2f;
                int vx = Mathf.Clamp(Mathf.RoundToInt(rx), 0, TerrainDelta.GridWidth);
                int vz = Mathf.Clamp(Mathf.RoundToInt(rz), 0, TerrainDelta.GridWidth);
                int idx = TerrainDelta.ToIndex(vx, vz);

                float wy = data.FinalHeights[idx];
                BiomeType biome = data.Biomes[idx];
                if (wy < 1.8f || biome == BiomeType.Ocean) continue;

                float wx = data.OriginX + rx;
                float wz = data.OriginZ + rz;

                // 避开原点建木祭坛广场
                if (wx * wx + wz * wz < 26f * 26f) continue;

                string harvestKey = $"m2.harvest.{data.Zone.X}.{data.Zone.Z}.{i}";
                if (SaveState?.Meta.GlobalKeys.Contains(harvestKey) == true) continue;
                Vector3 ground = new Vector3(wx, wy, wz);
                if (KeepClearOfGrass?.Invoke(ground)==true) continue;

                if (i < 14 && biome != BiomeType.KunLun)
                {
                    var tree = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    bool bamboo = biome == BiomeType.TaoYuan && i % 4 != 0;
                    tree.name = bamboo ? "BambooTree" : "AncientPine";
                    tree.transform.SetParent(root.transform, false);
                    float height = bamboo ? 5.5f : 7.5f;
                    float radius = bamboo ? 0.28f : 0.55f;
                    tree.transform.position = new Vector3(wx, wy + height * 0.5f - 0.3f, wz);
                    tree.transform.localScale = new Vector3(radius, height * 0.5f, radius);
                    if (BambooPropMaterial != null) tree.GetComponent<Renderer>().sharedMaterial = BambooPropMaterial;
                    DecorateTree?.Invoke(tree, bamboo);
                    tree.AddComponent<TreeBase>().OnFelled = () => Harvest(harvestKey,
                        new ItemAmount(bamboo ? ItemId.Bamboo : ItemId.Timber, 6), ground);
                }
                else if (i >= 14)
                {
                    var rock = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    ItemId ore = biome == BiomeType.YunMeng ? ItemId.IronOre : ItemId.CopperOre;
                    bool hasOre = i % 2 == 1 && (biome == BiomeType.YouHuang || biome == BiomeType.YunMeng);
                    rock.name = hasOre ? Backpack.Name(ore) : "MountainRock";
                    rock.transform.SetParent(root.transform, false);
                    float s = 1.4f + FastNoise.Hash2D01(i, 3, zoneSeed) * 2.2f;
                    rock.transform.position = new Vector3(wx, wy + s * 0.25f, wz);
                    rock.transform.localScale = new Vector3(s * 1.2f, s * 0.75f, s);
                    if (RockPropMaterial != null) rock.GetComponent<Renderer>().sharedMaterial = RockPropMaterial;
                    DecorateRock?.Invoke(rock);
                    rock.AddComponent<MineableRock>().OnDepleted = () =>
                    {
                        Harvest(harvestKey, new ItemAmount(ItemId.Stone, 5), ground);
                        if (hasOre) OnHarvest?.Invoke(new ItemAmount(ore, 3), ground + Vector3.right * .6f);
                    };
                }
            }
        }

        private void Harvest(string key, ItemAmount amount, Vector3 position)
        {
            SaveState?.Meta.GlobalKeys.Add(key);
            OnHarvest?.Invoke(amount, position + Vector3.up * .5f);
            OnGroundChanged?.Invoke(position, 4f);
        }

        private HeightmapChunk AcquireChunk()
        {
            if (_chunkPool.Count > 0)
            {
                HeightmapChunk pooled = _chunkPool.Pop();
                pooled.gameObject.SetActive(true);
                return pooled;
            }

            var go = new GameObject("HeightmapChunk");
            go.transform.SetParent(transform, false);
            var chunk = go.AddComponent<HeightmapChunk>();
            chunk.SetMaterial(TerrainMaterial);
            return chunk;
        }

        private void ReleaseChunk(HeightmapChunk chunk)
        {
            chunk.gameObject.SetActive(false);
            _chunkPool.Push(chunk);
        }
    }
}

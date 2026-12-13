using System;
using System.Collections.Generic;

namespace ShanHai.Core.World
{
    /// <summary>
    /// 房间门洞局部连接点（Socket）：采用 90° 离散朝向（0=+Z, 1=+X, 2=-Z, 3=-X）。
    /// </summary>
    public readonly struct RoomSocket
    {
        public readonly float LocalX;
        public readonly float LocalZ;
        public readonly int Facing; // 0=北(+Z), 1=东(+X), 2=南(-Z), 3=西(-X)

        public RoomSocket(float localX, float localZ, int facing)
        {
            LocalX = localX;
            LocalZ = localZ;
            Facing = ((facing % 4) + 4) % 4;
        }
    }

    /// <summary>
    /// 模块化地宫房间模板（对应 Valheim DungeonGenerator Room Prefab）。
    /// </summary>
    public sealed class DungeonRoomTemplate
    {
        public string Id;
        public float SizeX;
        public float SizeY;
        public float SizeZ;
        public bool IsEntrance;
        public bool IsObjectiveRoom;
        public bool IsEndCap;
        public RoomSocket[] Sockets;
    }

    /// <summary>
    /// 已放置的地宫房间布局结果（所有地宫统一悬置于 y = 5000m 高空，绝不破坏地表高度图）。
    /// </summary>
    public readonly struct PlacedDungeonRoom
    {
        public readonly string TemplateId;
        public readonly float CenterX;
        public readonly float CenterY;
        public readonly float CenterZ;
        public readonly float HalfX;
        public readonly float HalfY;
        public readonly float HalfZ;
        public readonly int RotationSteps; // 0, 1, 2, 3（每次顺时针 90°）
        public readonly bool IsObjectiveRoom;
        public readonly bool IsEndCap;

        public PlacedDungeonRoom(
            string templateId, float cx, float cy, float cz,
            float halfX, float halfY, float halfZ,
            int rotationSteps, bool isObjectiveRoom, bool isEndCap)
        {
            TemplateId = templateId;
            CenterX = cx;
            CenterY = cy;
            CenterZ = cz;
            HalfX = halfX;
            HalfY = halfY;
            HalfZ = halfZ;
            RotationSteps = rotationSteps;
            IsObjectiveRoom = isObjectiveRoom;
            IsEndCap = isEndCap;
        }
    }

    /// <summary>
    /// 地宫生成最终结果（含传送入口坐标与全部无穿模房间列表）。
    /// </summary>
    public sealed class DungeonLayout
    {
        public int FinalSeed { get; }
        public float EntranceWorldX { get; }
        public float EntranceWorldY { get; }
        public float EntranceWorldZ { get; }
        public List<PlacedDungeonRoom> Rooms { get; } = new List<PlacedDungeonRoom>();

        public DungeonLayout(int finalSeed, float x, float y, float z)
        {
            FinalSeed = finalSeed;
            EntranceWorldX = x;
            EntranceWorldY = y;
            EntranceWorldZ = z;
        }
    }

    /// <summary>
    /// 高空模块化随机地宫拼图生成器（对应 Valheim DungeonGenerator）。
    /// - 全部地宫生成于对应地表正上方 y = 5000m 高空独立空间；
    /// - 基于 Socket 门洞图向外扩张，每步执行严格 AABB 防重叠检测；
    /// - 强制满足最小/最大房间数与必刷核心密室约束，死胡同时自动整体回滚重随种子。
    /// </summary>
    public static class DungeonGenerator
    {
        public const float SkyDungeonAltitudeY = 5000f;
        private const float OverlapEpsilon = 0.20f;

        private readonly struct OpenSocket
        {
            public readonly float WorldX;
            public readonly float WorldZ;
            public readonly int WorldFacing;

            public OpenSocket(float wx, float wz, int wf)
            {
                WorldX = wx;
                WorldZ = wz;
                WorldFacing = wf;
            }
        }

        /// <summary>
        /// 内置 T2「青铜古冢」标准模块化房间主题池。
        /// </summary>
        public static DungeonRoomTemplate[] CreateBronzeTombTheme()
        {
            return new[]
            {
                new DungeonRoomTemplate
                {
                    Id = "tomb_entrance",
                    SizeX = 6f, SizeY = 4f, SizeZ = 6f,
                    IsEntrance = true,
                    Sockets = new[] { new RoomSocket(0f, 3f, 0) }
                },
                new DungeonRoomTemplate
                {
                    Id = "tomb_corridor",
                    SizeX = 4f, SizeY = 4f, SizeZ = 6f,
                    Sockets = new[] { new RoomSocket(0f, -3f, 2), new RoomSocket(0f, 3f, 0) }
                },
                new DungeonRoomTemplate
                {
                    Id = "tomb_corner",
                    SizeX = 6f, SizeY = 4f, SizeZ = 6f,
                    Sockets = new[] { new RoomSocket(0f, -3f, 2), new RoomSocket(3f, 0f, 1) }
                },
                new DungeonRoomTemplate
                {
                    Id = "tomb_cross",
                    SizeX = 6f, SizeY = 4f, SizeZ = 6f,
                    Sockets = new[]
                    {
                        new RoomSocket(0f, -3f, 2),
                        new RoomSocket(0f, 3f, 0),
                        new RoomSocket(3f, 0f, 1),
                        new RoomSocket(-3f, 0f, 3)
                    }
                },
                new DungeonRoomTemplate
                {
                    Id = "tomb_vault_objective",
                    SizeX = 8f, SizeY = 5f, SizeZ = 8f,
                    IsObjectiveRoom = true,
                    Sockets = new[] { new RoomSocket(0f, -4f, 2) }
                },
                new DungeonRoomTemplate
                {
                    Id = "tomb_endcap",
                    SizeX = 4f, SizeY = 4f, SizeZ = 2f,
                    IsEndCap = true,
                    Sockets = new[] { new RoomSocket(0f, -1f, 2) }
                }
            };
        }

        /// <summary>
        /// 按给定种子和地表入口位置，在高空 y = 5000m 生成满足全部约束的无穿模地宫。
        /// </summary>
        public static DungeonLayout Generate(
            int baseSeed,
            float surfaceX,
            float surfaceZ,
            DungeonRoomTemplate[] theme,
            int minRooms = 8,
            int maxRooms = 18,
            int maxSeedRetries = 24)
        {
            DungeonRoomTemplate entrance = null;
            DungeonRoomTemplate endCap = null;
            var bodyPool = new List<DungeonRoomTemplate>();
            var objectivePool = new List<DungeonRoomTemplate>();

            for (int i = 0; i < theme.Length; i++)
            {
                var r = theme[i];
                if (r.IsEntrance) entrance = r;
                else if (r.IsEndCap) endCap = r;
                else if (r.IsObjectiveRoom) objectivePool.Add(r);
                else bodyPool.Add(r);
            }

            if (entrance == null || bodyPool.Count == 0)
            {
                throw new ArgumentException("地宫主题池必须至少包含入口房间与普通连接房间。");
            }

            for (int retry = 0; retry < maxSeedRetries; retry++)
            {
                int seed = baseSeed + retry * 7919;
                if (TryBuildOnce(seed, surfaceX, surfaceZ, entrance, endCap, bodyPool, objectivePool, minRooms, maxRooms, out DungeonLayout layout))
                {
                    return layout;
                }
            }

            // 兜底：返回最后一次不强制最小数量的合法无重叠布局
            TryBuildOnce(baseSeed + 99991, surfaceX, surfaceZ, entrance, endCap, bodyPool, objectivePool, 2, maxRooms, out DungeonLayout fallback);
            return fallback;
        }

        private static bool TryBuildOnce(
            int seed,
            float originX,
            float originZ,
            DungeonRoomTemplate entrance,
            DungeonRoomTemplate endCap,
            List<DungeonRoomTemplate> bodyPool,
            List<DungeonRoomTemplate> objectivePool,
            int minRooms,
            int maxRooms,
            out DungeonLayout layout)
        {
            var rng = new Random(seed);
            layout = new DungeonLayout(seed, originX, SkyDungeonAltitudeY, originZ);
            var openSockets = new List<OpenSocket>();

            PlaceRoom(layout, openSockets, entrance, originX, originZ, 0, -1);

            bool hasObjective = false;
            int coreRoomCount = 1;

            while (openSockets.Count > 0 && coreRoomCount < maxRooms)
            {
                int pickIdx = rng.Next(openSockets.Count);
                OpenSocket target = openSockets[pickIdx];
                openSockets.RemoveAt(pickIdx);

                // 仅当主路已有足够房间，且不会把唯一出路提前堵死时才优先放置单口核心秘宝房
                bool canCloseBranch = openSockets.Count > 0 || coreRoomCount >= minRooms - 1;
                bool tryObjectiveFirst = !hasObjective && objectivePool.Count > 0 &&
                                         coreRoomCount >= System.Math.Max(3, minRooms / 2) &&
                                         canCloseBranch;

                bool placed = false;
                if (tryObjectiveFirst)
                {
                    placed = TryAttachFromPool(layout, openSockets, target, objectivePool, rng);
                    if (placed)
                    {
                        hasObjective = true;
                        coreRoomCount++;
                        continue;
                    }
                }

                // 优先放置普通多通道房间扩张图结构
                placed = TryAttachFromPool(layout, openSockets, target, bodyPool, rng);
                if (placed)
                {
                    coreRoomCount++;
                    continue;
                }

                // 若空间受限则尝试放置核心房或封堵墙
                if (!hasObjective && objectivePool.Count > 0 &&
                    TryAttachFromPool(layout, openSockets, target, objectivePool, rng))
                {
                    hasObjective = true;
                    coreRoomCount++;
                    continue;
                }

                if (endCap != null)
                {
                    TryAttachSingleTemplate(layout, openSockets, target, endCap, rng);
                }
            }

            // 达到最大房间数后，用封堵墙封闭所有剩余开放门洞（避免通往虚空）
            if (endCap != null)
            {
                for (int i = 0; i < openSockets.Count; i++)
                {
                    TryAttachSingleTemplate(layout, null, openSockets[i], endCap, rng);
                }
            }

            bool objectiveSatisfied = objectivePool.Count == 0 || hasObjective;
            return coreRoomCount >= minRooms && objectiveSatisfied;
        }

        private static bool TryAttachFromPool(
            DungeonLayout layout,
            List<OpenSocket> openSockets,
            OpenSocket target,
            List<DungeonRoomTemplate> pool,
            Random rng)
        {
            // 随机打乱尝试顺序
            int count = pool.Count;
            int start = rng.Next(count);
            for (int i = 0; i < count; i++)
            {
                var template = pool[(start + i) % count];
                if (TryAttachSingleTemplate(layout, openSockets, target, template, rng))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool TryAttachSingleTemplate(
            DungeonLayout layout,
            List<OpenSocket> openSockets,
            OpenSocket target,
            DungeonRoomTemplate template,
            Random rng)
        {
            if (template.Sockets == null || template.Sockets.Length == 0) return false;

            int desiredIncomingFacing = (target.WorldFacing + 2) % 4; // 门洞必须面对面
            int sockCount = template.Sockets.Length;
            int start = rng.Next(sockCount);

            for (int s = 0; s < sockCount; s++)
            {
                int sockIndex = (start + s) % sockCount;
                RoomSocket sock = template.Sockets[sockIndex];
                int rotSteps = ((desiredIncomingFacing - sock.Facing) % 4 + 4) % 4;

                RotateOffset(sock.LocalX, sock.LocalZ, rotSteps, out float rx, out float rz);
                float centerX = target.WorldX - rx;
                float centerZ = target.WorldZ - rz;

                float halfX = (rotSteps % 2 == 0 ? template.SizeX : template.SizeZ) * 0.5f;
                float halfY = template.SizeY * 0.5f;
                float halfZ = (rotSteps % 2 == 0 ? template.SizeZ : template.SizeX) * 0.5f;

                if (OverlapsAny(layout.Rooms, centerX, centerZ, halfX, halfZ))
                {
                    continue;
                }

                PlaceRoom(layout, openSockets, template, centerX, centerZ, rotSteps, sockIndex);
                return true;
            }

            return false;
        }

        private static void PlaceRoom(
            DungeonLayout layout,
            List<OpenSocket> openSockets,
            DungeonRoomTemplate template,
            float centerX,
            float centerZ,
            int rotSteps,
            int usedSocketIndex)
        {
            float halfX = (rotSteps % 2 == 0 ? template.SizeX : template.SizeZ) * 0.5f;
            float halfY = template.SizeY * 0.5f;
            float halfZ = (rotSteps % 2 == 0 ? template.SizeZ : template.SizeX) * 0.5f;

            layout.Rooms.Add(new PlacedDungeonRoom(
                template.Id,
                centerX, SkyDungeonAltitudeY, centerZ,
                halfX, halfY, halfZ,
                rotSteps,
                template.IsObjectiveRoom,
                template.IsEndCap));

            if (openSockets == null || template.Sockets == null) return;

            for (int i = 0; i < template.Sockets.Length; i++)
            {
                if (i == usedSocketIndex) continue;
                RoomSocket s = template.Sockets[i];
                RotateOffset(s.LocalX, s.LocalZ, rotSteps, out float rx, out float rz);
                int worldFacing = (s.Facing + rotSteps) % 4;
                openSockets.Add(new OpenSocket(centerX + rx, centerZ + rz, worldFacing));
            }
        }

        public static bool OverlapsAny(IReadOnlyList<PlacedDungeonRoom> existing, float cx, float cz, float hx, float hz)
        {
            for (int i = 0; i < existing.Count; i++)
            {
                var r = existing[i];
                float dx = System.Math.Abs(cx - r.CenterX);
                float dz = System.Math.Abs(cz - r.CenterZ);
                if (dx < (hx + r.HalfX - OverlapEpsilon) && dz < (hz + r.HalfZ - OverlapEpsilon))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 顺时针 90° 步进旋转（与 Unity Y 轴正角度一致：0=原样, 1=顺时针90°(x,z)->(z,-x)）。
        /// </summary>
        private static void RotateOffset(float x, float z, int rotSteps, out float outX, out float outZ)
        {
            switch (rotSteps & 3)
            {
                case 1: outX = z; outZ = -x; break;
                case 2: outX = -x; outZ = -z; break;
                case 3: outX = -z; outZ = x; break;
                default: outX = x; outZ = z; break;
            }
        }
    }
}

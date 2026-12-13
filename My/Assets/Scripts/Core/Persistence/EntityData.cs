using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using ShanHai.Core.Math;
using ShanHai.Core.World;

namespace ShanHai.Core.Persistence
{
    /// <summary>
    /// 单机轻量化通用实体数据包（对应 Valheim ZDO 架构）。
    /// 所有需要持久化的对象（建筑件、砍剩的树、箱子、掉落物、妖王状态）统一抽象为此结构，
    /// 既保证了存档体积极小，也为未来扩展多人网络同步预留了天然的数据层接口。
    /// </summary>
    public sealed class EntityData
    {
        public ulong EntityId { get; }
        public int PrefabHash { get; }

        public float PosX { get; set; }
        public float PosY { get; set; }
        public float PosZ { get; set; }

        public float RotX { get; set; }
        public float RotY { get; set; }
        public float RotZ { get; set; }
        public float RotW { get; set; }

        /// <summary>是否属于野外可自动清理的临时掉落物。</summary>
        public bool IsDroppedItem { get; set; }

        /// <summary>实体创建时的世界时间（秒），用于 2 个游戏日野外自动清理判定。</summary>
        public double CreatedWorldTime { get; set; }

        public Dictionary<int, int> Ints { get; } = new Dictionary<int, int>();
        public Dictionary<int, float> Floats { get; } = new Dictionary<int, float>();
        public Dictionary<int, string> Strings { get; } = new Dictionary<int, string>();
        public Dictionary<int, byte[]> Blobs { get; } = new Dictionary<int, byte[]>();

        public EntityData(ulong entityId, int prefabHash)
        {
            EntityId = entityId;
            PrefabHash = prefabHash;
            RotW = 1f;
        }

        public ZoneCoord GetZone() => WorldGenerator.WorldToZone(PosX, PosZ);

        public void SetInt(string key, int value) => Ints[FastNoise.HashStringToSeed(key)] = value;
        public int GetInt(string key, int defaultValue = 0)
            => Ints.TryGetValue(FastNoise.HashStringToSeed(key), out int v) ? v : defaultValue;

        public void SetFloat(string key, float value) => Floats[FastNoise.HashStringToSeed(key)] = value;
        public float GetFloat(string key, float defaultValue = 0f)
            => Floats.TryGetValue(FastNoise.HashStringToSeed(key), out float v) ? v : defaultValue;

        public void SetString(string key, string value) => Strings[FastNoise.HashStringToSeed(key)] = value ?? string.Empty;
        public string GetString(string key, string defaultValue = "")
            => Strings.TryGetValue(FastNoise.HashStringToSeed(key), out string v) ? v : defaultValue;
    }

    /// <summary>
    /// 领地保护信标（篝火、工作台等，半径内的掉落物免于自动清理）。
    /// </summary>
    public readonly struct BaseProtectionZone
    {
        public readonly float X;
        public readonly float Z;
        public readonly float Radius;

        public BaseProtectionZone(float x, float z, float radius)
        {
            X = x;
            Z = z;
            Radius = radius;
        }
    }

    /// <summary>
    /// 世界元数据（对应 Valheim .fwl 文件，仅几百字节）。
    /// </summary>
    public sealed class WorldMeta
    {
        public const int CurrentFormatVersion = 1;
        public string WorldName { get; set; } = "山海初境";
        public string SeedName { get; set; } = "ShanHai";
        public double ElapsedWorldSeconds { get; set; }
        public HashSet<string> GlobalKeys { get; } = new HashSet<string>();
    }

    /// <summary>
    /// 增量世界状态管理器与压缩二进制存档系统（对应 ZDOMan + .db 增量持久化）。
    /// 未踏足区块 0 字节、未修改地形 0 字节，长局几十小时存档仍保持在几 MB 级别。
    /// </summary>
    public sealed class WorldSaveState
    {
        /// <summary>单个游戏日时长（秒，Valheim 约为 30 分钟 = 1800 秒）。</summary>
        public const double GameDaySeconds = 1800.0;
        /// <summary>野外/深水掉落物自动销毁时长（2 个游戏日）。</summary>
        public const double DroppedItemExpireSeconds = GameDaySeconds * 2.0;
        /// <summary>深水判定阈值（低于海平面 2.0m 视为沉底不可搜寻）。</summary>
        public const float DeepWaterThresholdY = -2.0f;

        private ulong _nextEntityId = 1;

        public WorldMeta Meta { get; }
        public HashSet<ZoneCoord> GeneratedZones { get; } = new HashSet<ZoneCoord>();
        public Dictionary<ZoneCoord, TerrainDelta> TerrainDeltas { get; } = new Dictionary<ZoneCoord, TerrainDelta>();
        public Dictionary<ulong, EntityData> Entities { get; } = new Dictionary<ulong, EntityData>();

        public WorldSaveState(WorldMeta meta)
        {
            Meta = meta ?? new WorldMeta();
        }

        public EntityData CreateEntity(string prefabName, float x, float y, float z, bool isDroppedItem = false)
        {
            int prefabHash = FastNoise.HashStringToSeed(prefabName);
            var entity = new EntityData(_nextEntityId++, prefabHash)
            {
                PosX = x,
                PosY = y,
                PosZ = z,
                IsDroppedItem = isDroppedItem,
                CreatedWorldTime = Meta.ElapsedWorldSeconds
            };
            Entities[entity.EntityId] = entity;
            return entity;
        }

        public TerrainDelta GetOrCreateTerrainDelta(ZoneCoord zone)
        {
            if (!TerrainDeltas.TryGetValue(zone, out TerrainDelta delta))
            {
                delta = new TerrainDelta(zone);
                TerrainDeltas[zone] = delta;
            }
            return delta;
        }

        /// <summary>
        /// 查询某个 64m 区块内的全部持久化实体（供 ZoneManager 激活区块时加载）。
        /// </summary>
        public List<EntityData> GetEntitiesInZone(ZoneCoord zone)
        {
            var result = new List<EntityData>();
            foreach (var kv in Entities)
            {
                if (kv.Value.GetZone().Equals(zone))
                {
                    result.Add(kv.Value);
                }
            }
            return result;
        }

        /// <summary>
        /// 执行环境垃圾回收：清理领地保护圈外或沉入深水超过 2 个游戏日的废弃掉落物。
        /// </summary>
        public int CleanupExpiredDrops(IReadOnlyList<BaseProtectionZone> protectionZones)
        {
            var toRemove = new List<ulong>();

            foreach (var kv in Entities)
            {
                EntityData e = kv.Value;
                if (!e.IsDroppedItem)
                {
                    continue;
                }

                double age = Meta.ElapsedWorldSeconds - e.CreatedWorldTime;
                if (age < DroppedItemExpireSeconds)
                {
                    continue;
                }

                // 沉入深水区无论是否在领地边缘均清理
                if (e.PosY <= DeepWaterThresholdY)
                {
                    toRemove.Add(e.EntityId);
                    continue;
                }

                bool protectedByBase = false;
                if (protectionZones != null)
                {
                    for (int i = 0; i < protectionZones.Count; i++)
                    {
                        float dx = e.PosX - protectionZones[i].X;
                        float dz = e.PosZ - protectionZones[i].Z;
                        float r = protectionZones[i].Radius;
                        if (dx * dx + dz * dz <= r * r)
                        {
                            protectedByBase = true;
                            break;
                        }
                    }
                }

                if (!protectedByBase)
                {
                    toRemove.Add(e.EntityId);
                }
            }

            for (int i = 0; i < toRemove.Count; i++)
            {
                Entities.Remove(toRemove[i]);
            }

            return toRemove.Count;
        }

        /// <summary>
        /// 将世界状态序列化为经过 GZip 压缩的紧凑二进制字节数组。
        /// </summary>
        public byte[] SaveToCompressedBytes()
        {
            using (var ms = new MemoryStream())
            {
                using (var gzip = new GZipStream(ms, CompressionLevel.Optimal, leaveOpen: true))
                using (var writer = new BinaryWriter(gzip))
                {
                    writer.Write(0x53485744); // Magic: "SHWD" (ShanHai World Data)
                    writer.Write(WorldMeta.CurrentFormatVersion);
                    writer.Write(Meta.WorldName);
                    writer.Write(Meta.SeedName);
                    writer.Write(Meta.ElapsedWorldSeconds);
                    writer.Write(_nextEntityId);

                    writer.Write(Meta.GlobalKeys.Count);
                    foreach (string key in Meta.GlobalKeys)
                    {
                        writer.Write(key);
                    }

                    writer.Write(GeneratedZones.Count);
                    foreach (ZoneCoord z in GeneratedZones)
                    {
                        writer.Write(z.X);
                        writer.Write(z.Z);
                    }

                    // 仅写入实际发生过修改的 TerrainDelta
                    int dirtyTerrains = 0;
                    foreach (var kv in TerrainDeltas)
                    {
                        if (kv.Value.IsDirty) dirtyTerrains++;
                    }
                    writer.Write(dirtyTerrains);
                    foreach (var kv in TerrainDeltas)
                    {
                        if (kv.Value.IsDirty)
                        {
                            kv.Value.Serialize(writer);
                        }
                    }

                    writer.Write(Entities.Count);
                    foreach (var kv in Entities)
                    {
                        EntityData e = kv.Value;
                        writer.Write(e.EntityId);
                        writer.Write(e.PrefabHash);
                        writer.Write(e.PosX);
                        writer.Write(e.PosY);
                        writer.Write(e.PosZ);
                        writer.Write(e.RotX);
                        writer.Write(e.RotY);
                        writer.Write(e.RotZ);
                        writer.Write(e.RotW);
                        writer.Write(e.IsDroppedItem);
                        writer.Write(e.CreatedWorldTime);

                        writer.Write(e.Ints.Count);
                        foreach (var ikv in e.Ints) { writer.Write(ikv.Key); writer.Write(ikv.Value); }

                        writer.Write(e.Floats.Count);
                        foreach (var fkv in e.Floats) { writer.Write(fkv.Key); writer.Write(fkv.Value); }

                        writer.Write(e.Strings.Count);
                        foreach (var skv in e.Strings) { writer.Write(skv.Key); writer.Write(skv.Value); }

                        writer.Write(e.Blobs.Count);
                        foreach (var bkv in e.Blobs)
                        {
                            writer.Write(bkv.Key);
                            writer.Write(bkv.Value.Length);
                            writer.Write(bkv.Value);
                        }
                    }
                }
                return ms.ToArray();
            }
        }

        /// <summary>
        /// 从 GZip 压缩字节流完整恢复世界状态。
        /// </summary>
        public static WorldSaveState LoadFromCompressedBytes(byte[] compressedBytes)
        {
            using (var ms = new MemoryStream(compressedBytes))
            using (var gzip = new GZipStream(ms, CompressionMode.Decompress))
            using (var reader = new BinaryReader(gzip))
            {
                int magic = reader.ReadInt32();
                if (magic != 0x53485744)
                {
                    throw new InvalidDataException("无效的山海遗梦存档文件头。");
                }

                int version = reader.ReadInt32();
                if (version != WorldMeta.CurrentFormatVersion)
                {
                    throw new InvalidDataException($"不支持的存档版本号：{version}");
                }

                var meta = new WorldMeta
                {
                    WorldName = reader.ReadString(),
                    SeedName = reader.ReadString(),
                    ElapsedWorldSeconds = reader.ReadDouble()
                };

                var state = new WorldSaveState(meta);
                state._nextEntityId = reader.ReadUInt64();

                int keyCount = reader.ReadInt32();
                for (int i = 0; i < keyCount; i++)
                {
                    meta.GlobalKeys.Add(reader.ReadString());
                }

                int zoneCount = reader.ReadInt32();
                for (int i = 0; i < zoneCount; i++)
                {
                    state.GeneratedZones.Add(new ZoneCoord(reader.ReadInt32(), reader.ReadInt32()));
                }

                int terrainCount = reader.ReadInt32();
                for (int i = 0; i < terrainCount; i++)
                {
                    TerrainDelta td = TerrainDelta.Deserialize(reader);
                    state.TerrainDeltas[td.Zone] = td;
                }

                int entityCount = reader.ReadInt32();
                for (int i = 0; i < entityCount; i++)
                {
                    ulong id = reader.ReadUInt64();
                    int prefabHash = reader.ReadInt32();
                    var e = new EntityData(id, prefabHash)
                    {
                        PosX = reader.ReadSingle(),
                        PosY = reader.ReadSingle(),
                        PosZ = reader.ReadSingle(),
                        RotX = reader.ReadSingle(),
                        RotY = reader.ReadSingle(),
                        RotZ = reader.ReadSingle(),
                        RotW = reader.ReadSingle(),
                        IsDroppedItem = reader.ReadBoolean(),
                        CreatedWorldTime = reader.ReadDouble()
                    };

                    int intCount = reader.ReadInt32();
                    for (int k = 0; k < intCount; k++) e.Ints[reader.ReadInt32()] = reader.ReadInt32();

                    int floatCount = reader.ReadInt32();
                    for (int k = 0; k < floatCount; k++) e.Floats[reader.ReadInt32()] = reader.ReadSingle();

                    int strCount = reader.ReadInt32();
                    for (int k = 0; k < strCount; k++) e.Strings[reader.ReadInt32()] = reader.ReadString();

                    int blobCount = reader.ReadInt32();
                    for (int k = 0; k < blobCount; k++)
                    {
                        int bk = reader.ReadInt32();
                        int len = reader.ReadInt32();
                        e.Blobs[bk] = reader.ReadBytes(len);
                    }

                    state.Entities[e.EntityId] = e;
                }

                return state;
            }
        }
    }
}

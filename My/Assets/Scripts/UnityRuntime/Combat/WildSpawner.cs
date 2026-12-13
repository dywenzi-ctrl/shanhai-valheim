using System;
using System.Collections.Generic;
using ShanHai.Core.Gameplay;
using ShanHai.Core.Inventory;
using ShanHai.Core.Persistence;
using ShanHai.Core.World;
using UnityEngine;

namespace ShanHai.UnityRuntime
{
    /// <summary>
    /// 野外生态动态刷怪器（对应 Valheim SpawnSystem + 20m 基础设施抑怪保护圈）。
    /// - 自动把归巢驿与玩家自建工作台注册为 20m 安全抑怪圈，家园内部绝不凭空刷怪；
    /// - 在圈外 24~52m 环形地带按昼夜节律动态刷新桃源野鹿（温顺）与幽林山精（敌对可弹反）。
    /// </summary>
    public sealed class WildSpawner : MonoBehaviour
    {
        public static CombatActor PlayerActor { get; private set; }

        private WorldGenerator _generator;
        private WorldSaveState _save;
        private Transform _player;
        private Action<ItemAmount, Vector3> _onDropLoot;
        private Action<string> _onNotify;
        private Material _deerMat;
        private Material _spiritMat;

        private readonly List<SpawnSuppressionZone> _suppressionBuffer = new List<SpawnSuppressionZone>(16);
        private readonly System.Random _rng = new System.Random();
        private float _tickTimer = 2.5f;

        private static readonly SpawnRule DeerRule = new SpawnRule
        {
            CreatureId = "taoyuan_deer",
            DisplayName = "桃源野鹿",
            Biome = BiomeType.TaoYuan,
            SpawnDay = true,
            SpawnNight = false,
            MinAltitude = 1.5f,
            MaxAltitude = 80f,
            MaxActiveNearPlayer = 3
        };

        private static readonly SpawnRule SpiritRule = new SpawnRule
        {
            CreatureId = "forest_spirit",
            DisplayName = "幽林山精",
            Biome = BiomeType.TaoYuan,
            SpawnDay = true,
            SpawnNight = true,
            MinAltitude = 1.5f,
            MaxAltitude = 85f,
            MaxActiveNearPlayer = 2
        };

        public void Initialize(
            WorldGenerator generator,
            WorldSaveState save,
            Transform player,
            CombatActor playerActor,
            Action<ItemAmount, Vector3> onDropLoot,
            Action<string> onNotify)
        {
            _generator = generator;
            _save = save;
            _player = player;
            PlayerActor = playerActor;
            _onDropLoot = onDropLoot;
            _onNotify = onNotify;

            Shader propShader = Shader.Find("ShanHai/ChinaLoFiProp") ?? Shader.Find("Standard");
            _deerMat = new Material(propShader);
            if (_deerMat.HasProperty("_BaseColor")) _deerMat.SetColor("_BaseColor", new Color(0.76f, 0.56f, 0.34f));
            _spiritMat = new Material(propShader);
            if (_spiritMat.HasProperty("_BaseColor")) _spiritMat.SetColor("_BaseColor", new Color(0.28f, 0.42f, 0.32f));
        }

        private void Update()
        {
            if (_generator == null || _save == null || _player == null) return;

            _tickTimer -= Time.deltaTime;
            if (_tickTimer > 0f) return;
            _tickTimer = 4.5f;

            DespawnFarCreatures();
            RebuildSuppressionZones();

            EnvStateSnapshot env = EnvClock.Evaluate(_save.Meta.ElapsedWorldSeconds, _generator.Seed);
            int deerCount = 0;
            int spiritCount = 0;
            for (int i = 0; i < WildCreatureAI.ActiveCreatures.Count; i++)
            {
                if (WildCreatureAI.ActiveCreatures[i].Kind == WildCreatureAI.BehaviorKind.PeacefulWildlife) deerCount++;
                else spiritCount++;
            }

            // 夜间山精上限略高，白天以温顺野鹿为主
            int spiritCap = env.IsNight ? 3 : 1;
            if (deerCount < DeerRule.MaxActiveNearPlayer)
            {
                TrySpawnOne(DeerRule, env.IsNight, isHostile: false);
            }
            if (spiritCount < spiritCap)
            {
                TrySpawnOne(SpiritRule, env.IsNight, isHostile: true);
            }
        }

        private void RebuildSuppressionZones()
        {
            _suppressionBuffer.Clear();
            // 1. 中心建木祭坛与归巢驿保护圈
            _suppressionBuffer.Add(new SpawnSuppressionZone(0f, 0f, 22f));
            _suppressionBuffer.Add(new SpawnSuppressionZone(0f, -18f, 22f));

            // 2. 所有玩家自建建筑（工作台/篝火等）自动提供 20m 抑怪圈
            foreach (var kv in _save.Entities)
            {
                EntityData e = kv.Value;
                if (e.GetString("m2.kind") == BuildingSystem.RecordKind)
                {
                    _suppressionBuffer.Add(new SpawnSuppressionZone(e.PosX, e.PosZ, SpawnPlanner.DefaultSuppressionRadius));
                }
            }
        }

        private void TrySpawnOne(SpawnRule rule, bool isNight, bool isHostile)
        {
            if (!SpawnPlanner.TryFindSpawnPoint(
                _generator, rule, _player.position.x, _player.position.z,
                isNight, _save.Meta.GlobalKeys, _suppressionBuffer, _rng,
                out float sx, out float sy, out float sz,
                minDist: 24f, maxDist: 52f))
            {
                return;
            }

            var root = new GameObject(rule.DisplayName);
            root.transform.SetParent(transform, false);
            root.transform.position = new Vector3(sx, sy + 0.75f, sz);

            // 轻量低模拼装体型（野鹿修长 / 山精敦实带双角）
            GameObject body = GameObject.CreatePrimitive(isHostile ? PrimitiveType.Capsule : PrimitiveType.Cube);
            body.transform.SetParent(root.transform, false);
            body.transform.localScale = isHostile ? new Vector3(0.75f, 0.85f, 0.75f) : new Vector3(0.55f, 0.65f, 1.15f);
            body.GetComponent<Renderer>().sharedMaterial = isHostile ? _spiritMat : _deerMat;
            Destroy(body.GetComponent<Collider>());

            GameObject head = GameObject.CreatePrimitive(PrimitiveType.Cube);
            head.transform.SetParent(root.transform, false);
            head.transform.localPosition = isHostile ? new Vector3(0f, 0.85f, 0.15f) : new Vector3(0f, 0.55f, 0.65f);
            head.transform.localScale = isHostile ? new Vector3(0.42f, 0.42f, 0.42f) : new Vector3(0.32f, 0.35f, 0.45f);
            head.GetComponent<Renderer>().sharedMaterial = isHostile ? _spiritMat : _deerMat;
            Destroy(head.GetComponent<Collider>());

            var col = root.AddComponent<CapsuleCollider>();
            col.radius = 0.55f;
            col.height = 1.6f;

            ShanHaiLayers.SetRecursively(root, ShanHaiLayers.Character);

            var actor = root.AddComponent<CombatActor>();
            actor.DisplayName = rule.DisplayName;
            actor.Faction = isHostile ? WorldFaction.ForestSpirits : WorldFaction.WildlifePeaceful;
            actor.MaxHealth = isHostile ? 55f : 30f;
            actor.Health = actor.MaxHealth;
            actor.Armor = isHostile ? 6f : 0f;
            if (isHostile)
            {
                actor.Resistances = new DamageResistances { Fire = DamageModifier.Weak };
            }

            actor.OnDied += _ =>
            {
                _onDropLoot?.Invoke(new ItemAmount(isHostile ? ItemId.Timber : ItemId.Bamboo, 2), root.transform.position);
                _onNotify?.Invoke($"击败{rule.DisplayName}，散落山林灵材");
            };

            var ai = root.AddComponent<WildCreatureAI>();
            ai.Initialize(_generator, isHostile ? WildCreatureAI.BehaviorKind.HostileMonster : WildCreatureAI.BehaviorKind.PeacefulWildlife);
        }

        private void DespawnFarCreatures()
        {
            const float maxDistSq = 95f * 95f;
            for (int i = WildCreatureAI.ActiveCreatures.Count - 1; i >= 0; i--)
            {
                WildCreatureAI c = WildCreatureAI.ActiveCreatures[i];
                if (c == null) continue;
                if ((c.transform.position - _player.position).sqrMagnitude > maxDistSq)
                {
                    Destroy(c.gameObject);
                }
            }
        }

        private void OnDestroy()
        {
            if (_deerMat != null) Destroy(_deerMat);
            if (_spiritMat != null) Destroy(_spiritMat);
        }
    }
}

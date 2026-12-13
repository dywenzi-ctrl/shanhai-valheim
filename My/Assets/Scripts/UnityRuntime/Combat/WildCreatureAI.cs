using System.Collections.Generic;
using ShanHai.Core.Gameplay;
using ShanHai.Core.World;
using UnityEngine;

namespace ShanHai.UnityRuntime
{
    /// <summary>
    /// 野生生物与怪物 AI 控制器（严格复刻 Valheim BaseAI -> AnimalAI / MonsterAI 工程架构）。
    /// - 核心铁律：AI 不消耗耐力池，通过攻击冷却、清晰红光蓄力前摇与战术绕圈游走驱动，保证玩家可稳定打出 0.25s 弹反；
    /// - 听觉感知：砍树/敲矿产生的声波会惊动桃源野鹿逃跑或吸引幽林山精警戒；
    /// - 多派系自发内斗：通过 FactionMatrix 自动索敌跨派系生物。
    /// </summary>
    [RequireComponent(typeof(CombatActor))]
    public sealed class WildCreatureAI : MonoBehaviour
    {
        public static readonly List<WildCreatureAI> ActiveCreatures = new List<WildCreatureAI>(32);

        public enum BehaviorKind : byte
        {
            PeacefulWildlife = 0, // 对应 AnimalAI（桃源野鹿：受惊逃离）
            HostileMonster = 1    // 对应 MonsterAI（幽林山精：追击、绕圈、蓄力扑击）
        }

        public BehaviorKind Kind = BehaviorKind.HostileMonster;
        public float SightRange = 16f;
        public float HearRange = 22f;
        public float MoveSpeed = 3.6f;
        public float FleeSpeed = 6.2f;
        public float AttackRange = 2.4f;
        public float AttackDamage = 18f;
        public float AttackWindupSeconds = 0.45f;
        public float AttackCooldownSeconds = 2.4f;

        private CombatActor _actor;
        private WorldGenerator _generator;
        private CombatActor _target;
        private Vector3 _patrolPoint;
        private Vector3 _fleeOrigin;
        private float _fleeUntil;
        private float _cooldownRemaining;
        private float _windupRemaining;
        private float _circleSign = 1f;
        private float _retargetTimer;
        private bool _windingUp;

        public void Initialize(WorldGenerator generator, BehaviorKind kind)
        {
            _generator = generator;
            Kind = kind;
            _actor = GetComponent<CombatActor>();
            _patrolPoint = transform.position;
            _circleSign = Random.value > 0.5f ? 1f : -1f;
            _actor.OnDied += HandleDied;
        }

        private void OnEnable()
        {
            ActiveCreatures.Add(this);
        }

        private void OnDisable()
        {
            ActiveCreatures.Remove(this);
        }

        /// <summary>
        /// 广播环境声波（如砍竹伐木、敲矿破岩），惊动听觉范围内的野生动物或吸引山精。
        /// </summary>
        public static void BroadcastNoise(Vector3 origin, float noiseRadius, CombatActor sourceActor)
        {
            for (int i = 0; i < ActiveCreatures.Count; i++)
            {
                WildCreatureAI ai = ActiveCreatures[i];
                if (ai == null || ai._actor == null || ai._actor.IsDead) continue;

                float effectiveRange = Mathf.Max(ai.HearRange, noiseRadius);
                if ((ai.transform.position - origin).sqrMagnitude > effectiveRange * effectiveRange) continue;

                if (ai.Kind == BehaviorKind.PeacefulWildlife)
                {
                    ai._fleeOrigin = origin;
                    ai._fleeUntil = Time.time + 5.5f;
                }
                else if (sourceActor != null && FactionMatrix.IsHostile(ai._actor.Faction, sourceActor.Faction))
                {
                    ai._target = sourceActor;
                }
            }
        }

        private SurvivalDemo _expedition;
        private TravellerModels.Figure _body;
        private Vector3 _previous;
        internal void Bind(SurvivalDemo expedition,TravellerModels.Figure body)
        {
            _expedition=expedition;
            _body=body;
            _previous=transform.position;
        }

        private void LateUpdate()
        {
            if (_body==null || _expedition.PauseWildlife) return;
            float speed=(transform.position-_previous).magnitude/Mathf.Max(Time.deltaTime,.001f);
            _body.Roam(Time.time,Mathf.Clamp01(speed/3),_windingUp ? .77f : 0);
            _previous=transform.position;
        }

        private void Update()
        {
            if (_actor == null || _actor.IsDead || (_expedition!=null && _expedition.PauseWildlife)) return;

            float dt = Time.deltaTime;
            if (_cooldownRemaining > 0f) _cooldownRemaining -= dt;

            // 失衡态期间完全硬直，允许玩家趁机打出 2x 暴击
            if (_actor.IsStaggered)
            {
                _windingUp = false;
                return;
            }

            if (Kind == BehaviorKind.PeacefulWildlife)
            {
                TickPeaceful(dt);
            }
            else
            {
                TickMonster(dt);
            }
        }

        private void TickPeaceful(float dt)
        {
            if (Time.time < _fleeUntil)
            {
                Vector3 away = transform.position - _fleeOrigin;
                away.y = 0f;
                if (away.sqrMagnitude < 0.01f) away = transform.forward;
                MoveAlongGround(away.normalized, FleeSpeed, dt);
                return;
            }

            // 玩家靠近 8m 自动受惊逃跑
            CombatActor player = FindNearestPlayer();
            if (player != null && (player.transform.position - transform.position).sqrMagnitude < 64f)
            {
                _fleeOrigin = player.transform.position;
                _fleeUntil = Time.time + 4.5f;
                return;
            }

            TickPatrol(dt);
        }

        private void TickMonster(float dt)
        {
            // 正在蓄力前摇（给玩家清晰的 0.45s 视觉准备时间按 V 弹反）
            if (_windingUp)
            {
                _windupRemaining -= dt;
                transform.localScale = Vector3.Lerp(transform.localScale, new Vector3(1.12f, 0.92f, 1.12f), dt * 10f);
                if (_windupRemaining <= 0f)
                {
                    _windingUp = false;
                    transform.localScale = Vector3.one;
                    ExecuteMeleeStrike();
                }
                return;
            }

            _retargetTimer -= dt;
            if (_target == null || _target.IsDead || _retargetTimer <= 0f)
            {
                _retargetTimer = 0.8f;
                _target = AcquireHostileTarget();
            }

            if (_target == null)
            {
                TickPatrol(dt);
                return;
            }

            Vector3 toTarget = _target.transform.position - transform.position;
            toTarget.y = 0f;
            float dist = toTarget.magnitude;

            if (dist > SightRange * 1.8f)
            {
                _target = null;
                return;
            }

            if (dist > AttackRange)
            {
                MoveAlongGround(toTarget.normalized, MoveSpeed, dt);
            }
            else if (_cooldownRemaining <= 0f)
            {
                // 进入 0.45s 蓄力前摇并闪红警示
                _windingUp = true;
                _windupRemaining = AttackWindupSeconds;
                _cooldownRemaining = AttackCooldownSeconds;
                if (toTarget.sqrMagnitude > 0.01f)
                {
                    transform.rotation = Quaternion.LookRotation(toTarget.normalized, Vector3.up);
                }
            }
            else
            {
                // 冷却期间按 Valheim MonsterAI 经典战术绕圈游走（circulateWhileCharging）
                Vector3 tangent = Vector3.Cross(Vector3.up, toTarget.normalized) * _circleSign;
                MoveAlongGround(tangent, MoveSpeed * 0.55f, dt);
                if (toTarget.sqrMagnitude > 0.01f)
                {
                    transform.rotation = Quaternion.LookRotation(toTarget.normalized, Vector3.up);
                }
            }
        }

        private void ExecuteMeleeStrike()
        {
            if (_target == null || _target.IsDead) return;
            float dist = Vector3.Distance(transform.position, _target.transform.position);
            if (dist > AttackRange + 0.9f) return;

            var hit = new HitData
            {
                Damage = new DamageTypes { Blunt = AttackDamage },
                AttackerFaction = _actor.Faction,
                StaggerMultiplier = 1f,
                PushForce = 3f
            };
            _target.ReceiveHit(in hit, _actor);
        }

        private void TickPatrol(float dt)
        {
            Vector3 toPatrol = _patrolPoint - transform.position;
            toPatrol.y = 0f;
            if (toPatrol.magnitude < 1.5f)
            {
                Vector2 offset = Random.insideUnitCircle * 10f;
                _patrolPoint = transform.position + new Vector3(offset.x, 0f, offset.y);
                return;
            }
            MoveAlongGround(toPatrol.normalized, MoveSpeed * 0.45f, dt);
        }

        private void MoveAlongGround(Vector3 dir, float speed, float dt)
        {
            if (dir.sqrMagnitude < 0.001f) return;
            Vector3 next = transform.position + dir * (speed * dt);
            if (_generator != null)
            {
                float groundY = _generator.GetHeight(next.x, next.z);
                if (groundY < 0.4f) return; // 避开深水
                next.y = groundY + 0.75f;
            }
            transform.position = next;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir, Vector3.up), dt * 8f);
        }

        private CombatActor AcquireHostileTarget()
        {
            CombatActor best = null;
            float bestDistSq = SightRange * SightRange;

            CombatActor player = FindNearestPlayer();
            if (player != null && !player.IsDead && FactionMatrix.IsHostile(_actor.Faction, player.Faction))
            {
                float dSq = (player.transform.position - transform.position).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    best = player;
                }
            }

            // 同时扫描跨派系生物触发生态内斗
            for (int i = 0; i < ActiveCreatures.Count; i++)
            {
                WildCreatureAI other = ActiveCreatures[i];
                if (other == null || other == this || other._actor == null || other._actor.IsDead) continue;
                if (!FactionMatrix.IsHostile(_actor.Faction, other._actor.Faction)) continue;

                float dSq = (other.transform.position - transform.position).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    best = other._actor;
                }
            }

            return best;
        }

        private static CombatActor FindNearestPlayer()
        {
            return WildSpawner.PlayerActor;
        }

        private void HandleDied(CombatActor killer)
        {
            Destroy(gameObject);
        }
    }
}

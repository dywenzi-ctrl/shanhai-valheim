using System;
using ShanHai.Core.Gameplay;
using UnityEngine;

namespace ShanHai.UnityRuntime
{
    /// <summary>
    /// 统一战斗角色底盘组件（对应 Valheim Character / Humanoid）。
    /// 玩家与所有野生生物/山精/妖王均通过此组件接入统一 HitData 伤害管线、非线性护甲、0.25s 弹反与失衡硬直。
    /// </summary>
    public sealed class CombatActor : MonoBehaviour
    {
        public string DisplayName = "行脚匠";
        public WorldFaction Faction = WorldFaction.Player;
        public float MaxHealth = 80f;
        public float Health = 80f;
        public float Armor = 10f;
        public float BlockPower = 35f;
        public float ParryMultiplier = 1.5f;
        public DamageResistances Resistances;

        public bool IsDead => Health <= 0f;
        public bool IsStaggered => _staggerRemaining > 0f;
        public bool IsBlocking { get; private set; }
        public float BlockElapsed { get; private set; }
        public float StaggerRemaining => _staggerRemaining;

        public event Action<HitResolution, CombatActor> OnHitReceived;
        public event Action<CombatActor> OnDied;

        private float _staggerRemaining;
        private float _flashRemaining;
        private Color _flashColor;
        private MaterialPropertyBlock _mpb;

        private void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            Health = Mathf.Clamp(Health, 1f, MaxHealth);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_staggerRemaining > 0f)
            {
                _staggerRemaining = Mathf.Max(0f, _staggerRemaining - dt);
            }

            if (IsBlocking)
            {
                BlockElapsed += dt;
            }

            if (_flashRemaining > 0f)
            {
                _flashRemaining -= dt;
                if (_flashRemaining <= 0f)
                {
                    ApplyTint(Color.clear);
                }
            }
        }

        /// <summary>
        /// 切换举盾格挡状态；开始举盾瞬间重置计时器以开启 0.25s 精准弹反窗口。
        /// </summary>
        public void SetBlocking(bool blocking)
        {
            if (blocking && !IsBlocking)
            {
                BlockElapsed = 0f;
            }
            IsBlocking = blocking && !IsStaggered && !IsDead;
        }

        /// <summary>
        /// 同步外部系统（如三槽中式膳食）计算出的动态最大气血上限。
        /// </summary>
        public void SyncMaxHealth(float newMaxHealth, float regenPerSecond = 0f)
        {
            if (IsDead) return;
            MaxHealth = Mathf.Max(FoodStatusManager.BaseMaxHealth, newMaxHealth);
            if (Health > MaxHealth) Health = MaxHealth;
            if (regenPerSecond > 0f && Health < MaxHealth)
            {
                Health = Mathf.Min(MaxHealth, Health + regenPerSecond * Time.deltaTime);
            }
        }

        /// <summary>
        /// 强制进入失衡状态（被弹反震晕或单次受重创超过 40% 气血触发）。
        /// </summary>
        public void TriggerStagger(float durationSeconds = 2.0f)
        {
            if (IsDead) return;
            _staggerRemaining = Mathf.Max(_staggerRemaining, durationSeconds);
            IsBlocking = false;
            Flash(new Color(1.0f, 0.85f, 0.25f, 0.55f), durationSeconds);
        }

        /// <summary>
        /// 统一受伤入口：经由 HitResolver 计算抗性、失衡 2x 易伤、0.25s 弹反与 Valheim 非线性护甲。
        /// </summary>
        public HitResolution ReceiveHit(in HitData hit, CombatActor attacker = null)
        {
            if (IsDead) return default;

            HitResolution res = HitResolver.ResolveCombatHit(
                in hit,
                in Resistances,
                Armor,
                MaxHealth,
                IsStaggered,
                IsBlocking,
                BlockPower,
                ParryMultiplier,
                BlockElapsed);

            if (res.Parried)
            {
                Flash(new Color(0.35f, 0.85f, 1.0f, 0.65f), 0.35f);
                if (attacker != null)
                {
                    attacker.TriggerStagger(2.4f);
                }
            }
            else if (res.FinalHealthLoss > 0f)
            {
                Health = Mathf.Max(0f, Health - res.FinalHealthLoss);
                Flash(new Color(0.95f, 0.25f, 0.22f, 0.55f), 0.22f);
                if (res.TargetStaggered && Health > 0f)
                {
                    TriggerStagger(1.8f);
                }
            }

            OnHitReceived?.Invoke(res, attacker);

            if (Health <= 0f)
            {
                OnDied?.Invoke(attacker);
            }

            return res;
        }

        public void ReviveFull()
        {
            Health = MaxHealth;
            _staggerRemaining = 0f;
            IsBlocking = false;
        }

        private void Flash(Color tint, float duration)
        {
            _flashColor = tint;
            _flashRemaining = Mathf.Max(_flashRemaining, duration);
            ApplyTint(_flashColor);
        }

        private void ApplyTint(Color tint)
        {
            if (_mpb == null) return;
            var renderers = GetComponentsInChildren<Renderer>();
            for (int i = 0; i < renderers.Length; i++)
            {
                if (tint.a <= 0.001f)
                {
                    renderers[i].SetPropertyBlock(null);
                }
                else
                {
                    _mpb.SetColor("_StabilityTint", tint);
                    _mpb.SetFloat("_Glow",1.7f);
                    renderers[i].SetPropertyBlock(_mpb);
                }
            }
        }
    }
}

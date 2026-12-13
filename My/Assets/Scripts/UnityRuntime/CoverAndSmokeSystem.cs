using System.Collections.Generic;
using UnityEngine;

namespace ShanHai.UnityRuntime
{
    /// <summary>
    /// 建筑庇护检测系统（复刻 Valheim Cover.GetCoverForPoint 17 射线算法，并修复原版“贴墙 0.5m 起点穿墙外”Bug）。
    /// - 17 条固定方向射线：1 正上 + 8 水平八方位 + 8 条 45° 斜向上，长度 30m；
    /// - 角色/床铺需 >= 80% 且有屋顶；工作台/灶台需 >= 70% 且有屋顶；蜂箱需 < 60%。
    /// </summary>
    public static class CoverSystem
    {
        public const float MaxRayDistance = 30f;
        public const float RoofRayDistance = 100f;

        private static readonly Vector3[] SeventeenDirections = BuildDirections();

        private static Vector3[] BuildDirections()
        {
            var dirs = new Vector3[17];
            dirs[0] = Vector3.up;

            for (int i = 0; i < 8; i++)
            {
                float rad = i * Mathf.PI * 0.25f;
                float cx = Mathf.Cos(rad);
                float cz = Mathf.Sin(rad);
                // 8 条水平射线
                dirs[1 + i] = new Vector3(cx, 0f, cz).normalized;
                // 8 条 45° 斜向上射线
                dirs[9 + i] = new Vector3(cx, 1f, cz).normalized;
            }
            return dirs;
        }

        /// <summary>
        /// 计算空间某点的庇护覆盖率与屋顶遮挡状态。
        /// </summary>
        /// <param name="origin">检测中心点（无需外偏 0.5m，通过忽略自身碰撞体根治贴墙误判）</param>
        /// <param name="solidMask">遮挡物图层掩码（建筑/地形）</param>
        /// <param name="roofTag">判定为不漏雨屋顶的 Tag（如 "Roof"）</param>
        /// <param name="selfRoot">需要忽略的自身物体根节点</param>
        public static void EvaluateCover(
            Vector3 origin,
            LayerMask solidMask,
            string roofTag,
            Transform selfRoot,
            out float coverRatio,
            out bool underRoof)
        {
            int hits = 0;
            for (int i = 0; i < SeventeenDirections.Length; i++)
            {
                if (RaycastIgnoringSelf(origin, SeventeenDirections[i], MaxRayDistance, solidMask, selfRoot, out _))
                {
                    hits++;
                }
            }
            coverRatio = hits / 17f;

            underRoof = false;
            if (RaycastIgnoringSelf(origin, Vector3.up, RoofRayDistance, solidMask, selfRoot, out RaycastHit roofHit))
            {
                underRoof = string.IsNullOrEmpty(roofTag) || roofHit.collider.CompareTag(roofTag);
            }
        }

        private static bool RaycastIgnoringSelf(
            Vector3 origin,
            Vector3 dir,
            float maxDist,
            LayerMask mask,
            Transform selfRoot,
            out RaycastHit nearestHit)
        {
            nearestHit = default;
            RaycastHit[] all = Physics.RaycastAll(origin, dir, maxDist, mask, QueryTriggerInteraction.Ignore);
            float bestDist = float.MaxValue;
            bool found = false;

            for (int i = 0; i < all.Length; i++)
            {
                if (selfRoot != null && all[i].transform.IsChildOf(selfRoot))
                {
                    continue;
                }
                if (all[i].distance < bestDist)
                {
                    bestDist = all[i].distance;
                    nearestHit = all[i];
                    found = true;
                }
            }
            return found;
        }
    }

    /// <summary>
    /// 轻量化物理探路烟雾系统（对应 Valheim Smoke，无昂贵 3D 流体网格）。
    /// - 室内灶台/火塘定时喷出轻质烟雾球；
    /// - 烟雾球受浮力上升，遇屋顶沿斜坡滑移寻找烟囱/天井；
    /// - 角色头部半径 0.5m 球体检测到活跃烟雾即触发“呛烟”扣血。
    /// </summary>
    public sealed class SmokePuff : MonoBehaviour
    {
        public static readonly List<SmokePuff> ActivePuffs = new List<SmokePuff>(128);

        public float Lifetime = 60f;
        public float RiseSpeed = 0.85f;
        public float SlideSpeed = 0.75f;
        public float ProbeRadius = 0.45f;
        public LayerMask ObstacleMask = ShanHaiLayers.SolidWorldMask;

        private float _age;
        private Vector3 _horizontalDrift;

        private void OnEnable()
        {
            gameObject.layer = ShanHaiLayers.Smoke;
            _age = 0f;
            _horizontalDrift = new Vector3(Random.Range(-0.4f, 0.4f), 0f, Random.Range(-0.4f, 0.4f));
            ActivePuffs.Add(this);
        }

        private void OnDisable()
        {
            ActivePuffs.Remove(this);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _age += dt;
            if (_age >= Lifetime)
            {
                Destroy(gameObject);
                return;
            }

            Vector3 pos = transform.position;
            // 优先尝试向上浮升
            if (!Physics.SphereCast(pos, ProbeRadius, Vector3.up, out RaycastHit hit, RiseSpeed * dt + 0.1f, ObstacleMask, QueryTriggerInteraction.Ignore))
            {
                transform.position = pos + (Vector3.up * RiseSpeed + _horizontalDrift * 0.25f) * dt;
            }
            else
            {
                // 遇屋顶或天花板阻挡：沿屋面切线向上滑行寻找排烟口/天井
                Vector3 slideDir = Vector3.ProjectOnPlane(Vector3.up + _horizontalDrift, hit.normal).normalized;
                if (slideDir.sqrMagnitude < 0.01f)
                {
                    slideDir = _horizontalDrift.normalized;
                }
                if (!Physics.SphereCast(pos, ProbeRadius, slideDir, out _, SlideSpeed * dt + 0.1f, ObstacleMask, QueryTriggerInteraction.Ignore))
                {
                    transform.position = pos + slideDir * (SlideSpeed * dt);
                }
            }
        }

        /// <summary>
        /// 精确复刻 Valheim 头部 0.5m 呛烟检测。
        /// </summary>
        public static bool IsHeadInSmoke(Vector3 playerHeadPos, float headRadius = 0.5f)
        {
            float thresholdSq = (headRadius + 0.45f) * (headRadius + 0.45f);
            for (int i = 0; i < ActivePuffs.Count; i++)
            {
                if ((ActivePuffs[i].transform.position - playerHeadPos).sqrMagnitude <= thresholdSq)
                {
                    return true;
                }
            }
            return false;
        }
    }
}

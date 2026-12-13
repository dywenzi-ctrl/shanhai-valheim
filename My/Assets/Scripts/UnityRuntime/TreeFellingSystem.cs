using UnityEngine;

namespace ShanHai.UnityRuntime
{
    /// <summary>
    /// 静态立树组件（对应 Valheim TreeBase）。
    /// - 平时无 Rigidbody，CPU 开销接近零；可作为树屋的无限稳定锚点；
    /// - 血量归零瞬间销毁并原位切换为带 Rigidbody 的 TreeLog，引发标志性的多米诺连锁倒树。
    /// </summary>
    public sealed class TreeBase : MonoBehaviour
    {
        public float Health = 60f;
        public float MassWhenFalling = 180f;
        public System.Action OnFelled;

        /// <summary>
        /// 对立树造成砍伐或撞击伤害；若归零则立即切换为倒塌刚体木桩。
        /// </summary>
        public void ApplyDamage(float damage, Vector3 hitDirection)
        {
            if (Health <= 0f) return;

            Health -= damage;
            if (Health <= 0f)
            {
                FellTree(hitDirection);
            }
        }

        private void FellTree(Vector3 fallDirection)
        {
            Vector3 pos = transform.position;
            Quaternion rot = transform.rotation;
            Vector3 scale = transform.localScale;

            var logObj = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            logObj.name = $"{gameObject.name}_FallingLog";
            logObj.transform.position = pos + Vector3.up * 0.2f;
            logObj.transform.rotation = rot;
            logObj.transform.localScale = scale;

            var srcRenderer = GetComponent<Renderer>();
            var dstRenderer = logObj.GetComponent<Renderer>();
            if (srcRenderer != null && dstRenderer != null)
            {
                dstRenderer.sharedMaterial = srcRenderer.sharedMaterial;
            }

            var rb = logObj.AddComponent<Rigidbody>();
            rb.mass = MassWhenFalling;
            rb.interpolation = RigidbodyInterpolation.Interpolate;

            Vector3 push = fallDirection.sqrMagnitude > 0.01f
                ? new Vector3(fallDirection.x, 0f, fallDirection.z).normalized
                : Random.insideUnitSphere;
            push.y = 0f;

            // 在树梢施加倾倒推力，形成真实压迫感倒塌
            rb.AddForceAtPosition(push * MassWhenFalling * 4.5f, pos + Vector3.up * (scale.y * 1.4f), ForceMode.Impulse);

            logObj.AddComponent<TreeLog>();
            gameObject.SetActive(false);
            OnFelled?.Invoke();
            Destroy(gameObject);
        }
    }

    /// <summary>
    /// 倒塌中的原木物理刚体（对应 Valheim TreeLog）。
    /// 撞击其他立树时按冲击速度递归扣血，产生山坡连锁伐木奇观。
    /// </summary>
    public sealed class TreeLog : MonoBehaviour
    {
        public float MinImpactSpeed = 2.8f;
        public float DamagePerSpeedUnit = 14f;

        private void OnCollisionEnter(Collision collision)
        {
            float speed = collision.relativeVelocity.magnitude;
            if (speed < MinImpactSpeed) return;

            var otherTree = collision.collider.GetComponent<TreeBase>();
            if (otherTree != null)
            {
                otherTree.ApplyDamage(speed * DamagePerSpeedUnit, collision.relativeVelocity);
            }
        }
    }
}

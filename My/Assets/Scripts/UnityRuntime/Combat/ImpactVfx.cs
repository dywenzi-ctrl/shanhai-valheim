using UnityEngine;

namespace ShanHai.UnityRuntime
{
    /// <summary>
    /// 零贴图依赖的 Lo-Fi 国风瞬态粒子特效工厂（Built-in 管线原生支持，零粉红风险）。
    /// 提供砍竹木碎屑、敲岩火星、剑击命中/失衡暴击、完美弹反青金冲击环与挖填尘土反馈。
    /// </summary>
    public static class ImpactVfx
    {
        private static Material _sharedParticleMat;

        private static Material GetParticleMaterial()
        {
            if (_sharedParticleMat != null) return _sharedParticleMat;
            Shader s = Shader.Find("Particles/Standard Unlit")
                ?? Shader.Find("Legacy Shaders/Particles/Alpha Blended")
                ?? Shader.Find("Sprites/Default");
            _sharedParticleMat = new Material(s) { name = "ShanHai_LoFiParticleMat" };
            if (_sharedParticleMat.HasProperty("_Color"))
                _sharedParticleMat.SetColor("_Color", Color.white);
            return _sharedParticleMat;
        }

        /// <summary>砍竹木飞溅翠绿与原木色方片碎屑。</summary>
        public static void SpawnWoodChips(Vector3 pos, Vector3 normal)
        {
            SpawnBurst(
                pos,
                normal,
                count: 14,
                minSpeed: 2.2f,
                maxSpeed: 5.4f,
                minSize: 0.08f,
                maxSize: 0.16f,
                lifetime: 0.55f,
                gravity: 1.35f,
                colorA: new Color(0.76f, 0.58f, 0.34f, 1f),
                colorB: new Color(0.32f, 0.58f, 0.25f, 1f));
        }

        /// <summary>开山敲石飞溅青灰石屑与灼热火星。</summary>
        public static void SpawnRockSparks(Vector3 pos, Vector3 normal)
        {
            SpawnBurst(
                pos,
                normal,
                count: 14,
                minSpeed: 2.5f,
                maxSpeed: 6.2f,
                minSize: 0.07f,
                maxSize: 0.14f,
                lifetime: 0.48f,
                gravity: 1.5f,
                colorA: new Color(0.56f, 0.58f, 0.62f, 1f),
                colorB: new Color(0.98f, 0.72f, 0.28f, 1f));
        }

        /// <summary>刀剑命中敌人：普通命中爆金红火花，失衡 2x 暴击爆炽金光雨。</summary>
        public static void SpawnHitSparks(Vector3 pos, Vector3 normal, bool isCrit)
        {
            SpawnBurst(
                pos,
                normal,
                count: isCrit ? 26 : 15,
                minSpeed: isCrit ? 3.8f : 2.6f,
                maxSpeed: isCrit ? 8.5f : 6.0f,
                minSize: isCrit ? 0.10f : 0.07f,
                maxSize: isCrit ? 0.22f : 0.14f,
                lifetime: isCrit ? 0.50f : 0.36f,
                gravity: 0.65f,
                colorA: isCrit ? new Color(1.0f, 0.90f, 0.42f, 1f) : new Color(0.96f, 0.42f, 0.24f, 1f),
                colorB: isCrit ? new Color(1.0f, 0.55f, 0.18f, 1f) : new Color(1.0f, 0.84f, 0.48f, 1f));
        }

        /// <summary>完美弹反：青玉与金芒交织的环形爆发。</summary>
        public static void SpawnParryRing(Vector3 pos)
        {
            SpawnBurst(
                pos + Vector3.up * 0.9f,
                Vector3.up,
                count: 32,
                minSpeed: 4.5f,
                maxSpeed: 7.8f,
                minSize: 0.11f,
                maxSize: 0.21f,
                lifetime: 0.42f,
                gravity: 0.08f,
                colorA: new Color(0.38f, 0.95f, 0.86f, 1f),
                colorB: new Color(1.0f, 0.88f, 0.42f, 1f),
                ringShape: true);
        }

        /// <summary>锄地、挖土或铺青石板时的轻盈尘土扬起。</summary>
        public static void SpawnDustPuff(Vector3 pos)
        {
            SpawnBurst(
                pos + Vector3.up * 0.15f,
                Vector3.up,
                count: 12,
                minSpeed: 1.2f,
                maxSpeed: 2.8f,
                minSize: 0.18f,
                maxSize: 0.34f,
                lifetime: 0.65f,
                gravity: 0.25f,
                colorA: new Color(0.62f, 0.56f, 0.45f, 0.75f),
                colorB: new Color(0.46f, 0.44f, 0.38f, 0.55f));
        }

        private static void SpawnBurst(
            Vector3 pos,
            Vector3 normal,
            int count,
            float minSpeed,
            float maxSpeed,
            float minSize,
            float maxSize,
            float lifetime,
            float gravity,
            Color colorA,
            Color colorB,
            bool ringShape = false)
        {
            var go = new GameObject("ShanHai_ImpactVfx");
            go.transform.position = pos;
            Vector3 dir = normal.sqrMagnitude > 0.001f ? normal.normalized : Vector3.up;
            go.transform.rotation = Quaternion.LookRotation(dir);

            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.duration = lifetime;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.65f, lifetime);
            main.startSpeed = new ParticleSystem.MinMaxCurve(minSpeed, maxSpeed);
            main.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
            main.startColor = new ParticleSystem.MinMaxGradient(colorA, colorB);
            main.gravityModifier = gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = count + 4;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });

            var shape = ps.shape;
            shape.enabled = true;
            if (ringShape)
            {
                shape.shapeType = ParticleSystemShapeType.Circle;
                shape.radius = 0.22f;
                shape.arc = 360f;
            }
            else
            {
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.angle = 48f;
                shape.radius = 0.08f;
            }

            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            var curve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.75f, 0.72f), new Keyframe(1f, 0f));
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, curve);

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = GetParticleMaterial();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            ps.Play();
            Object.Destroy(go, lifetime + 0.25f);
        }
    }
}

using ShanHai.Core.World;
using UnityEngine;

namespace ShanHai.UnityRuntime
{
    // Built-in 的相机后处理。只对场景运行，行囊及 HUD 保留原有色值。
    [RequireComponent(typeof(Camera))]
    internal sealed class ShanHaiAtmosphere : MonoBehaviour
    {
        private enum Weather { Natural, Rain, Clear }
        private Camera _camera;
        private Light _sun;
        private Material _post;
        private Weather _weather;
        private bool _effects = true;
        private float _wetness;
        private float _rain;
        private float _streaks;
        private Color _grade = Color.white;
        private Color _clearFog;
        private float _clearDensity;
        private float _sunIntensity;
        private bool _first = true;
        private static readonly int Rain = Shader.PropertyToID("_RainIntensity");
        private static readonly int Wetness = Shader.PropertyToID("_RainWetness");
        private static readonly int GlobalWind = Shader.PropertyToID("_GlobalWind");
        private Color _clearSunColor;

        public void Initialize(Light sun)
        {
            _camera = GetComponent<Camera>();
            _sun = sun;
            _sunIntensity = sun.intensity;
            _clearSunColor = sun.color;
            _clearFog = RenderSettings.fogColor;
            _clearDensity = RenderSettings.fogDensity;
            Shader shader = Resources.Load<Shader>("ShanHai/Atmosphere");
            if (shader == null || !shader.isSupported || !SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.Depth))
            {
                Debug.LogWarning("当前设备不支持山海后处理，使用基础光照。");
                return;
            }
            _post = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            _camera.allowHDR = true;
            _camera.depthTextureMode |= DepthTextureMode.Depth;
        }

        public string ToggleEffects()
        {
            if (_post == null) return "当前设备使用基础光照";
            _effects = !_effects;
            return _effects ? "山海光影已开启" : "已关闭屏幕后处理";
        }

        public string CycleWeather()
        {
            _weather = (Weather)(((int)_weather + 1) % 3);
            return _weather switch
            {
                Weather.Rain => "试景 · 烟雨",
                Weather.Clear => "试景 · 放晴",
                _ => "天气随山川时序变化"
            };
        }

        private static Color Tone(BiomeType biome) => biome switch
        {
            BiomeType.TaoYuan => new Color(1.05f,1.04f,.94f),
            BiomeType.YouHuang => new Color(.81f,1.02f,.94f),
            BiomeType.YunMeng => new Color(.86f,.97f,1.02f),
            BiomeType.KunLun => new Color(.97f,1.01f,1.14f),
            BiomeType.DaMo => new Color(1.16f,.97f,.78f),
            BiomeType.XianZhang => new Color(.95f,1.04f,1.12f),
            _ => new Color(.84f,1.02f,1.09f)
        };

        public void Advance(BiomeType biome, double seconds, Vector3 player, int worldSeed = 0)
        {
            float dt = Time.deltaTime;
            // 接入 EnvClock 30 分钟昼夜节律（开局偏移 220 秒落在清晨，保留飞檐晨光视角）
            EnvStateSnapshot env = EnvClock.Evaluate(seconds + 220.0, worldSeed);
            if (_sun != null)
            {
                float pitch = env.IsNight ? Mathf.Abs(env.SunElevationDeg) : env.SunElevationDeg;
                _sun.transform.rotation = Quaternion.Euler(Mathf.Clamp(pitch, 8f, 65f), env.SunAzimuthDeg, 0f);
                _sun.color = env.IsNight ? new Color(0.56f, 0.68f, 0.92f) : _clearSunColor;
            }
            Shader.SetGlobalVector(GlobalWind, new Vector4(env.WindDirX, 0f, env.WindDirZ, env.WindStrength));

            _grade = Color.Lerp(_grade,Tone(biome),_first ? 1 : 1-Mathf.Exp(-dt*.66f));
            float phase = (float)(seconds % 360);
            float target = Mathf.SmoothStep(0,1,Mathf.InverseLerp(120,144,phase)) *
                           (1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(209,232,phase)));
            if (biome == BiomeType.YunMeng) target = Mathf.Max(.56f,target);
            if (biome == BiomeType.DaMo || biome == BiomeType.KunLun) target = 0;
            if (_weather != Weather.Natural) target = _weather == Weather.Rain ? 1 : 0;
            _rain = _first ? target : Mathf.MoveTowards(_rain,target,dt*.32f);
            _wetness = _first ? target : Mathf.MoveTowards(_wetness,_rain,dt*(_rain>_wetness ? .19f : .052f));
            _first = false;
            bool sheltered = _rain > 0 && Physics.Raycast(player,Vector3.up,30,
                ShanHaiLayers.SolidWorldMask,QueryTriggerInteraction.Ignore);
            _streaks = Mathf.MoveTowards(_streaks,sheltered ? 0 : _rain,dt*2);
            Shader.SetGlobalVector("_MorningSun",-_sun.transform.forward);
            Shader.SetGlobalFloat(Rain,_rain);
            Shader.SetGlobalFloat(Wetness,_wetness);
            RenderSettings.fogDensity = _clearDensity * (1+_rain*.67f);
            Color baseFog = env.IsNight ? new Color(.14f, .19f, .27f) : _clearFog;
            RenderSettings.fogColor = Color.Lerp(baseFog,new Color(.42f,.52f,.56f),_rain);
            _sun.intensity = _sunIntensity * env.DaylightFactor * (1-.54f*_rain);
        }

        private static RenderTexture Buffer(int width, int height, RenderTextureFormat format)
        {
            var rt = RenderTexture.GetTemporary(Mathf.Max(1,width),Mathf.Max(1,height),0,format);
            rt.filterMode = FilterMode.Bilinear;
            rt.wrapMode = TextureWrapMode.Clamp;
            return rt;
        }

        private void OnRenderImage(RenderTexture source, RenderTexture destination)
        {
            if (!_effects || _post == null || _sun == null)
            {
                Graphics.Blit(source,destination);
                return;
            }
            Vector3 sun = _camera.WorldToViewportPoint(transform.position - _sun.transform.forward * 500);
            float edge = Mathf.Max(Mathf.Abs(sun.x-.5f),Mathf.Abs(sun.y-.5f));
            float rays = sun.z > 0 ? Mathf.Clamp01((.64f-edge)*7) * (1-_rain) : 0;
            _post.SetVector("_SunUV",new Vector4(sun.x,sun.y,rays,_camera.aspect));
            _post.SetColor("_Grade",_grade);
            _post.SetFloat("_Streaks",_streaks);
            _post.SetFloat("_Focal",.5f*_camera.projectionMatrix.m11);
            int w = source.width/4, h = source.height/4;
            RenderTexture glow = null, scratch = null, lighting = null;
            try
            {
                // A 通道保存天空遮罩，不能使用可能省略 alpha 的默认 HDR 格式。
                var format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf)
                    ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGB32;
                glow = Buffer(w,h,format);
                scratch = Buffer(w,h,format);
                lighting = Buffer(source.width/2,source.height/2,RenderTextureFormat.ARGB32);
                Graphics.Blit(source,glow,_post,0);
                _post.SetVector("_Direction",Vector2.right);
                Graphics.Blit(glow,scratch,_post,1);
                _post.SetVector("_Direction",Vector2.up);
                Graphics.Blit(scratch,glow,_post,1);
                _post.SetTexture("_GlowTex",glow);
                Graphics.Blit(source,lighting,_post,2);
                _post.SetTexture("_LightTex",lighting);
                Graphics.Blit(source,destination,_post,3);
            }
            finally
            {
                _post.SetTexture("_GlowTex",null);
                _post.SetTexture("_LightTex",null);
                if (glow != null) RenderTexture.ReleaseTemporary(glow);
                if (scratch != null) RenderTexture.ReleaseTemporary(scratch);
                if (lighting != null) RenderTexture.ReleaseTemporary(lighting);
            }
        }

        private void OnDisable()
        {
            Shader.SetGlobalFloat(Rain,0);
            Shader.SetGlobalFloat(Wetness,0);
            if (_sun == null) return;
            _sun.intensity = _sunIntensity;
            RenderSettings.fogDensity = _clearDensity;
            RenderSettings.fogColor = _clearFog;
        }

        private void OnDestroy()
        {
            if (_post != null) Destroy(_post);
        }
    }
}

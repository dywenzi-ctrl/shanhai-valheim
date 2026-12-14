Shader "ShanHai/ChinaLoFiWater"
{
    Properties
    {
        _ShallowColor ("近岸碧绿水色", Color) = (0.16, 0.54, 0.56, 0.78)
        _DeepColor    ("东海墨蓝水色", Color) = (0.05, 0.19, 0.30, 0.96)
        _FoamColor    ("海岸浪花白沫", Color) = (0.88, 0.94, 0.95, 0.92)
        _WaveScale    ("波纹像素尺度", Float) = 1.65
        _WaveSpeed    ("海浪流速", Float) = 0.95
        _WaveAmp      ("3D海浪波幅 (m)", Float) = 0.24
        _FoamDepth    ("岸边浪花水深阈值 (m)", Float) = 1.45
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off

        Pass
        {
            Tags { "LightMode"="ForwardBase" }

            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            #include "UnityCG.cginc"
            #include "Lighting.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
            };

            struct v2f
            {
                float4 pos       : SV_POSITION;
                float3 worldPos  : TEXCOORD0;
                float3 waveNorm  : TEXCOORD1;
                float  crest     : TEXCOORD2;
                float4 screenPos : TEXCOORD3;
                UNITY_FOG_COORDS(4)
            };

            sampler2D _CameraDepthTexture;
            fixed4 _ShallowColor;
            fixed4 _DeepColor;
            fixed4 _FoamColor;
            float _WaveScale;
            float _WaveSpeed;
            float _WaveAmp;
            float _FoamDepth;

            // 三组叠加 3D 方向海浪：返回高度与解析梯度
            float EvalWaves(float2 xz, float t, out float2 grad)
            {
                float p1 = dot(xz, float2(0.17, 0.11)) + t * 1.15;
                float p2 = dot(xz, float2(-0.13, 0.21)) - t * 0.92;
                float p3 = dot(xz, float2(0.28, -0.19)) + t * 1.55;

                float a1 = _WaveAmp * 0.55;
                float a2 = _WaveAmp * 0.30;
                float a3 = _WaveAmp * 0.15;

                float h = sin(p1) * a1 + sin(p2) * a2 + sin(p3) * a3;
                float c1 = cos(p1) * a1;
                float c2 = cos(p2) * a2;
                float c3 = cos(p3) * a3;

                grad = float2(
                    c1 * 0.17 - c2 * 0.13 + c3 * 0.28,
                    c1 * 0.11 + c2 * 0.21 - c3 * 0.19
                );
                return h;
            }

            v2f vert(appdata v)
            {
                v2f o;
                float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz;

                // 距相机 150m~240m 平滑衰减波幅至 0，使近景高细分海面与远景 22km 海面无缝衔接
                float camDist = length(wp.xz - _WorldSpaceCameraPos.xz);
                float distFade = 1.0 - smoothstep(145.0, 235.0, camDist);

                float2 grad;
                float h = EvalWaves(wp.xz, _Time.y * _WaveSpeed, grad) * distFade;
                wp.y += h;

                float4 localPos = mul(unity_WorldToObject, float4(wp, 1.0));
                o.pos = UnityObjectToClipPos(localPos);
                o.worldPos = wp;
                o.waveNorm = normalize(float3(-grad.x * distFade * 2.2, 1.0, -grad.y * distFade * 2.2));
                o.crest = saturate(h / max(_WaveAmp, 0.01) * 0.5 + 0.5);
                o.screenPos = ComputeScreenPos(o.pos);
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // 1. 深度纹理计算真实水深，呈现浅滩透底 + 拍岸动态白沫浪线
                float rawDepth = SAMPLE_DEPTH_TEXTURE_PROJ(_CameraDepthTexture, UNITY_PROJ_COORD(i.screenPos));
                float sceneEyeZ = LinearEyeDepth(rawDepth);
                float waterEyeZ = i.screenPos.w;
                float waterDepth = max(0.0, sceneEyeZ - waterEyeZ);

                // 2. Lo-Fi 复古像素微波纹法线叠加在 3D 海浪法线上
                float2 wp = floor(i.worldPos.xz * _WaveScale) / _WaveScale;
                float t = _Time.y * _WaveSpeed;
                float w1 = sin(wp.x * 0.38 + t * 1.1) * cos(wp.y * 0.31 - t * 0.75);
                float w2 = sin((wp.x + wp.y) * 0.25 - t * 1.25);
                float microWave = (w1 + w2) * 0.5;

                float3 N = normalize(i.waveNorm + float3(microWave * 0.14, 0.0, (w1 - w2) * 0.14));
                float3 L = normalize(_WorldSpaceLightPos0.xyz);
                float3 V = normalize(_WorldSpaceCameraPos.xyz - i.worldPos);
                float3 H = normalize(L + V);

                float fresnel = pow(1.0 - saturate(dot(N, V)), 3.2);
                half spec = pow(saturate(dot(N, H)), 72.0) * 0.85;

                // 3. 浅滩碧绿 → 深海墨蓝渐变
                float depthT = saturate(waterDepth * 0.16);
                fixed4 baseCol = lerp(_ShallowColor, _DeepColor, saturate(depthT * 0.72 + fresnel * 0.55));
                half3 ambient = ShadeSH9(half4(N, 1.0h)) * baseCol.rgb * 0.55;
                half3 lit = ambient + baseCol.rgb * (0.62 + 0.38 * saturate(dot(N, L))) + _LightColor0.rgb * spec;

                // 4. 拍岸浪花（随水深与时间拍打的复古像素泡沫纹）
                float shoreMask = 1.0 - saturate(waterDepth / max(_FoamDepth, 0.05));
                float shorePulse = sin(waterDepth * 7.5 - t * 2.8 + microWave * 2.4);
                float shoreFoam = smoothstep(0.18, 0.62, shoreMask * (0.65 + 0.55 * shorePulse)) * shoreMask;
                // 紧贴水陆交界的一道细白边
                float edgeLine = (1.0 - smoothstep(0.0, 0.22, waterDepth)) * 0.75;
                // 深海波峰泛白碎浪
                float crestFoam = smoothstep(0.76, 0.98, i.crest + microWave * 0.18) * 0.32;
                float totalFoam = saturate(shoreFoam + edgeLine + crestFoam);

                lit = lerp(lit, _FoamColor.rgb * (0.72 + 0.28 * _LightColor0.rgb), totalFoam);

                // 极浅岸边柔和过渡透明，消除水陆生硬切边
                float alpha = lerp(0.32, baseCol.a, saturate(waterDepth * 0.55));
                alpha = saturate(max(alpha, totalFoam * _FoamColor.a));

                fixed4 col = fixed4(lit, alpha);
                UNITY_APPLY_FOG(i.fogCoord, col);
                return col;
            }
            ENDCG
        }
    }
}

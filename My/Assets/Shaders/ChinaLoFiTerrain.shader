Shader "ShanHai/ChinaLoFiTerrain"
{
    Properties
    {
        [HideInInspector] _NearCutoff ("近景留空半径", Float) = 0
        _GrassColor ("R - 青绿草苔主色", Color) = (0.41, 0.57, 0.275, 1)
        _DirtColor  ("G - 幽林泥壤主色", Color) = (0.36, 0.29, 0.21, 1)
        _RockColor  ("B - 丹石雪岩主色", Color) = (0.44, 0.45, 0.48, 1)
        _SandColor  ("A - 溪岸细沙主色", Color) = (0.76, 0.70, 0.52, 1)
        _SnowHeight ("昆仑积雪起始海拔 (m)", Float) = 60.0
        _SnowColor  ("昆仑白雪主色", Color) = (0.89, 0.93, 0.96, 1)
        _TexelScale ("Lo-Fi 像素块密度 (每米像素格)", Float) = 4.0
        _NormalNoiseStrength ("高频像素法线扰动强度", Range(0, 0.6)) = 0.115
        _Smoothness ("湿润高光平滑度", Range(0.05, 0.85)) = 0.28
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 200

        Pass
        {
            Name "ForwardBase"
            Tags { "LightMode"="ForwardBase" }

            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase
            #pragma multi_compile_fog

            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float4 color  : COLOR;
            };

            struct v2f
            {
                float4 pos       : SV_POSITION;
                float3 worldPos  : TEXCOORD0;
                float3 worldNorm : TEXCOORD1;
                float4 color     : TEXCOORD2;
                SHADOW_COORDS(3)
                UNITY_FOG_COORDS(4)
            };

            float _NearCutoff;
            fixed4 _GrassColor;
            fixed4 _DirtColor;
            fixed4 _RockColor;
            fixed4 _SandColor;
            fixed4 _SnowColor;
            float _SnowHeight;
            float _TexelScale;
            float _NormalNoiseStrength;
            half _Smoothness, _RainWetness;

            // 确定性点采样像素格哈希（零贴图复刻 Lo-Fi 复古像素颗粒感）
            float Hash31(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.worldNorm = UnityObjectToWorldNormal(v.normal);
                o.color = v.color;
                TRANSFER_SHADOW(o);
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // 粗网格可能跨过低洼宅地，仅在细网格覆盖的中心圈外显示。
                float2 cameraOffset = i.worldPos.xz - _WorldSpaceCameraPos.xz;
                clip(dot(cameraOffset, cameraOffset) - _NearCutoff * _NearCutoff);

                // 1. 三平面像素化坐标（自动防止喀斯特/丹霞峭壁拉伸）
                float3 snappedWS = floor(i.worldPos * _TexelScale);
                float pixelGrain = Hash31(snappedWS);
                float microGrain = Hash31(floor(i.worldPos * (_TexelScale * 2.0)));

                // 2. 顶点色 RGBA 混合四大国风地表 + 昆仑白雪过渡
                half4 w = i.color;
                half sumW = max(w.r + w.g + w.b + w.a, 0.0001h);
                w /= sumW;

                float2 cell = i.worldPos.xz * .27;
                float2 t = smoothstep(0, 1, frac(cell));
                float3 lattice = float3(floor(cell), 0);
                float patchTone = lerp(
                    lerp(Hash31(lattice), Hash31(lattice + float3(1,0,0)), t.x),
                    lerp(Hash31(lattice+float3(0,1,0)), Hash31(lattice+float3(1,1,0)), t.x), t.y);
                half3 moss = _GrassColor.rgb * lerp(half3(.57,.77,.83),half3(1.55,1.23,.82),patchTone);
                half3 albedo = moss * w.r
                             + _DirtColor.rgb  * w.g
                             + _RockColor.rgb  * w.b
                             + _SandColor.rgb  * w.a;

                float snowT = smoothstep(_SnowHeight - 6.0, _SnowHeight + 12.0, i.worldPos.y + (pixelGrain - 0.5) * 4.0);
                albedo = lerp(albedo, _SnowColor.rgb, (half)snowT);

                // 手绘像素色块起伏
                albedo *= (half)(0.88 + pixelGrain * 0.20 + (microGrain - 0.5) * 0.06);

                // 3. 高频像素噪声法线扰动（Lo-Fi HD 灵魂高光）
                float3 noiseGrad = float3(
                    Hash31(snappedWS + float3(1, 0, 0)) - pixelGrain,
                    0.0,
                    Hash31(snappedWS + float3(0, 0, 1)) - pixelGrain
                );
                float3 N = normalize(i.worldNorm + noiseGrad * _NormalNoiseStrength);
                float3 L = normalize(_WorldSpaceLightPos0.xyz);
                float3 V = normalize(_WorldSpaceCameraPos.xyz - i.worldPos);

                half NdotL = saturate(dot(N, L));
                fixed shadow = SHADOW_ATTENUATION(i);

                float3 H = normalize(L + V);
                half spec = pow(saturate(dot(N, H)), lerp(8.0h, 48.0h, _Smoothness)) * _Smoothness * 0.35h;

                half wet = _RainWetness * saturate(N.y) * (1-snowT);
                albedo *= 1-.28*wet;
                spec += wet * pow(saturate(dot(N,H)),58) * .46;

                half3 ambient = ShadeSH9(half4(N, 1.0h)) * albedo;
                half3 lit = ambient + (albedo * NdotL + spec) * _LightColor0.rgb * shadow;

                fixed4 col = fixed4(lit, 1.0);
                UNITY_APPLY_FOG(i.fogCoord, col);
                return col;
            }
            ENDCG
        }

        // 标准 Built-in 阴影投射 Pass
        UsePass "Legacy Shaders/VertexLit/SHADOWCASTER"
    }
    FallBack "Diffuse"
}

Shader "ShanHai/ChinaLoFiProp"
{
    Properties
    {
        _BaseColor ("主材质颜色", Color) = (0.62, 0.44, 0.28, 1)
        _StabilityTint ("承重健康度叠加色 (Alpha=0时不叠加)", Color) = (0.2, 0.6, 1.0, 0.0)
        _TexelScale ("像素颗粒密度", Float) = 6.0
        _NormalNoiseStrength ("高频噪声法线扰动", Range(0, 0.5)) = 0.18
        _WindStrength ("全局风场摇曳强度 (建筑=0, 植被>0)", Range(0, 0.6)) = 0.0
        _WindSpeed ("风速", Float) = 1.8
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
            #pragma multi_compile_instancing
            #pragma multi_compile_fwdbase
            #pragma multi_compile_fog

            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos       : SV_POSITION;
                float3 worldPos  : TEXCOORD0;
                float3 worldNorm : TEXCOORD1;
                SHADOW_COORDS(2)
                UNITY_FOG_COORDS(3)
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            fixed4 _BaseColor;
            fixed4 _StabilityTint;
            float _TexelScale;
            float _NormalNoiseStrength;
            float _WindStrength;
            float _WindSpeed;
            half _RainWetness;

            float Hash31(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);

                float4 localPos = v.vertex;
                if (_WindStrength > 0.001)
                {
                    float3 worldPivot = mul(unity_ObjectToWorld, float4(0, 0, 0, 1)).xyz;
                    float phase = _Time.y * _WindSpeed + worldPivot.x * 0.25 + worldPivot.z * 0.25;
                    float sway = (sin(phase) + .21*sin(phase*2.35 + localPos.y)) * _WindStrength * saturate(localPos.y * 0.35 + 0.5);
                    localPos.x += sway;
                    localPos.z += sway * 0.5;
                }

                o.pos = UnityObjectToClipPos(localPos);
                o.worldPos = mul(unity_ObjectToWorld, localPos).xyz;
                o.worldNorm = UnityObjectToWorldNormal(v.normal);
                TRANSFER_SHADOW(o);
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);

                float3 snapped = floor(i.worldPos * _TexelScale);
                float grain = Hash31(snapped);

                half3 albedo = _BaseColor.rgb * (half)(0.86 + grain * 0.24);
                albedo = lerp(albedo, _StabilityTint.rgb, _StabilityTint.a);

                float3 noiseGrad = float3(
                    Hash31(snapped + float3(1, 0, 0)) - grain,
                    0.0,
                    Hash31(snapped + float3(0, 0, 1)) - grain
                );
                float3 N = normalize(i.worldNorm + noiseGrad * _NormalNoiseStrength);
                float3 L = normalize(_WorldSpaceLightPos0.xyz);

                half NdotL = saturate(dot(N, L));
                fixed shadow = SHADOW_ATTENUATION(i);

                half wet = _RainWetness*saturate(.24+.76*N.y);
                albedo *= 1-.24*wet;
                float3 V = normalize(_WorldSpaceCameraPos.xyz-i.worldPos);
                half spec = .36*wet*pow(saturate(dot(N,normalize(V+L))),48);
                half3 lit = ShadeSH9(half4(N, 1.0h)) * albedo + (albedo*NdotL+spec)*_LightColor0.rgb*shadow;
                fixed4 col = fixed4(lit, 1.0);
                UNITY_APPLY_FOG(i.fogCoord, col);
                return col;
            }
            ENDCG
        }

        UsePass "Legacy Shaders/VertexLit/SHADOWCASTER"
    }
    FallBack "Diffuse"
}

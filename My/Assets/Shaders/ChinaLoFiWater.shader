Shader "ShanHai/ChinaLoFiWater"
{
    Properties
    {
        _ShallowColor ("近岸碧绿水色", Color) = (0.18, 0.48, 0.52, 0.88)
        _DeepColor    ("东海墨蓝水色", Color) = (0.07, 0.20, 0.30, 0.96)
        _WaveScale    ("波纹像素尺度", Float) = 1.6
        _WaveSpeed    ("海浪流速", Float) = 0.85
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off

        Pass
        {
            Tags { "LightMode"="ForwardBase" }

            CGPROGRAM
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
                float4 pos      : SV_POSITION;
                float3 worldPos : TEXCOORD0;
                UNITY_FOG_COORDS(1)
            };

            fixed4 _ShallowColor;
            fixed4 _DeepColor;
            float _WaveScale;
            float _WaveSpeed;

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // 像素化海浪法线与波光闪烁
                float2 wp = floor(i.worldPos.xz * _WaveScale) / _WaveScale;
                float t = _Time.y * _WaveSpeed;
                float w1 = sin(wp.x * 0.35 + t) * cos(wp.y * 0.28 - t * 0.7);
                float w2 = sin((wp.x + wp.y) * 0.22 - t * 1.15);
                float wave = (w1 + w2) * 0.5;

                float3 N = normalize(float3(wave * 0.18, 1.0, (w1 - w2) * 0.18));
                float3 L = normalize(_WorldSpaceLightPos0.xyz);
                float3 V = normalize(_WorldSpaceCameraPos.xyz - i.worldPos);
                float3 H = normalize(L + V);

                float fresnel = pow(1.0 - saturate(dot(N, V)), 3.0);
                half spec = pow(saturate(dot(N, H)), 64.0) * 0.75;

                fixed4 baseCol = lerp(_ShallowColor, _DeepColor, saturate(fresnel * 1.3 + 0.35));
                half3 lit = baseCol.rgb * (0.75 + 0.25 * saturate(dot(N, L))) + _LightColor0.rgb * spec;
                // 波峰轻微泛白浪纹
                lit += saturate(wave - 0.55) * 0.25;

                fixed4 col = fixed4(lit, baseCol.a);
                UNITY_APPLY_FOG(i.fogCoord, col);
                return col;
            }
            ENDCG
        }
    }
}

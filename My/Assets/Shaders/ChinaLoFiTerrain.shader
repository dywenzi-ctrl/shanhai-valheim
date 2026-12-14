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
        _NormalNoiseStrength ("高频像素法线扰动强度", Range(0, 0.6)) = 0.085
        _Smoothness ("湿润高光平滑度", Range(0.05, 0.85)) = 0.28

        // 无缝 128x128 国风像素纹理与 Sobel 切线法线贴图槽
        _UseTextures    ("启用手绘纹理与法线", Float) = 0
        _TileScale      ("地表平铺缩放 (每米重复)", Float) = 0.26
        _NormalStrength ("贴图法线凹凸强度", Range(0, 1.5)) = 0.65
        _GrassTex  ("草苔纹理", 2D) = "white" {}
        _GrassNorm ("草苔法线", 2D) = "bump" {}
        _DirtTex   ("泥壤纹理", 2D) = "white" {}
        _DirtNorm  ("泥壤法线", 2D) = "bump" {}
        _RockTex   ("山岩纹理", 2D) = "white" {}
        _RockNorm  ("山岩法线", 2D) = "bump" {}
        _SandTex   ("细沙纹理", 2D) = "white" {}
        _SandNorm  ("细沙法线", 2D) = "bump" {}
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

            float _UseTextures;
            float _TileScale;
            float _NormalStrength;
            sampler2D _GrassTex, _GrassNorm;
            sampler2D _DirtTex, _DirtNorm;
            sampler2D _RockTex, _RockNorm;
            sampler2D _SandTex, _SandNorm;

            // 确定性点采样像素格哈希（零贴图复刻 Lo-Fi 复古像素颗粒感）
            float Hash31(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            // 解码线性 RGB 切线法线（兼容 TextureForge 烘焙的 0..1 线性法线图）
            float3 DecodeLinearNormal(sampler2D normTex, float2 uv)
            {
                return tex2D(normTex, uv).xyz * 2.0 - 1.0;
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

                float3 baseN = normalize(i.worldNorm);

                // 1. 宏观像素噪声与大尺度青绿草地明暗色块（消除任何平铺重复感）
                float3 snappedWS = floor(i.worldPos * _TexelScale);
                float pixelGrain = Hash31(snappedWS);
                float microGrain = Hash31(floor(i.worldPos * (_TexelScale * 2.0)));

                half4 w = i.color;
                half sumW = max(w.r + w.g + w.b + w.a, 0.0001h);
                w /= sumW;

                float2 cell = i.worldPos.xz * 0.27;
                float2 t = smoothstep(0.0, 1.0, frac(cell));
                float3 lattice = float3(floor(cell), 0.0);
                float patchTone = lerp(
                    lerp(Hash31(lattice), Hash31(lattice + float3(1.0, 0.0, 0.0)), t.x),
                    lerp(Hash31(lattice + float3(0.0, 1.0, 0.0)), Hash31(lattice + float3(1.0, 1.0, 0.0)), t.x), t.y);
                half3 mossTint = lerp(half3(0.76, 0.88, 0.90), half3(1.24, 1.12, 0.86), (half)patchTone);

                half3 albedo;
                float3 texNormalOffset = float3(0.0, 0.0, 0.0);

                if (_UseTextures > 0.5)
                {
                    float2 uvXZ = i.worldPos.xz * _TileScale;
                    float2 uvXY = i.worldPos.xy * (_TileScale * 0.85);
                    float2 uvZY = i.worldPos.zy * (_TileScale * 0.85);

                    // 三平面权重（防陡坡峭壁贴图拉伸）
                    float3 triW = pow(abs(baseN), 4.0);
                    triW /= max(triW.x + triW.y + triW.z, 0.0001);

                    // 草、泥、沙顶面采样 + 山岩三平面防拉伸采样
                    half3 cGrass = tex2D(_GrassTex, uvXZ).rgb * mossTint;
                    half3 cDirt  = tex2D(_DirtTex,  uvXZ).rgb;
                    half3 cSand  = tex2D(_SandTex,  uvXZ).rgb;
                    half3 cRock  = tex2D(_RockTex,  uvXZ).rgb * triW.y
                                 + tex2D(_RockTex,  uvXY).rgb * triW.z
                                 + tex2D(_RockTex,  uvZY).rgb * triW.x;

                    // 陡坡自动增强岩壁比例（丹霞/喀斯特石崖质感）
                    half cliffFactor = saturate((0.76h - (half)baseN.y) * 3.2h);
                    half3 groundCol = cGrass * w.r + cDirt * w.g + cRock * w.b + cSand * w.a;
                    albedo = lerp(groundCol, cRock, cliffFactor * 0.72h);

                    // 混合切线空间法线并映射到世界空间扰动
                    float3 nGrass = DecodeLinearNormal(_GrassNorm, uvXZ);
                    float3 nDirt  = DecodeLinearNormal(_DirtNorm,  uvXZ);
                    float3 nSand  = DecodeLinearNormal(_SandNorm,  uvXZ);
                    float3 nRockXZ = DecodeLinearNormal(_RockNorm, uvXZ);
                    float3 nRockXY = DecodeLinearNormal(_RockNorm, uvXY);
                    float3 nRockZY = DecodeLinearNormal(_RockNorm, uvZY);

                    float3 nTop = nGrass * w.r + nDirt * w.g + nRockXZ * w.b + nSand * w.a;
                    float3 wNormTop  = float3(nTop.x, 0.0, nTop.y);
                    float3 wNormRock = float3(nRockXZ.x, 0.0, nRockXZ.y) * triW.y
                                     + float3(nRockXY.x, nRockXY.y, 0.0) * triW.z
                                     + float3(0.0, nRockZY.y, nRockZY.x) * triW.x;
                    texNormalOffset = lerp(wNormTop, wNormRock, saturate(w.b + cliffFactor * 0.75)) * _NormalStrength;

                    // 柔和融合复古像素颗粒
                    albedo *= (half)(0.94 + pixelGrain * 0.10 + (microGrain - 0.5) * 0.04);
                }
                else
                {
                    half3 moss = _GrassColor.rgb * lerp(half3(0.57, 0.77, 0.83), half3(1.55, 1.23, 0.82), (half)patchTone);
                    albedo = moss * w.r
                           + _DirtColor.rgb * w.g
                           + _RockColor.rgb * w.b
                           + _SandColor.rgb * w.a;
                    albedo *= (half)(0.88 + pixelGrain * 0.20 + (microGrain - 0.5) * 0.06);
                }

                // 2. 昆仑高海拔积雪过渡
                float snowT = smoothstep(_SnowHeight - 6.0, _SnowHeight + 12.0, i.worldPos.y + (pixelGrain - 0.5) * 4.0);
                albedo = lerp(albedo, _SnowColor.rgb, (half)snowT);

                // 3. 高频像素噪声 + 切线法线图双层扰动（Lo-Fi HD 灵魂立体高光）
                float3 noiseGrad = float3(
                    Hash31(snappedWS + float3(1.0, 0.0, 0.0)) - pixelGrain,
                    0.0,
                    Hash31(snappedWS + float3(0.0, 0.0, 1.0)) - pixelGrain
                );
                float3 N = normalize(baseN + texNormalOffset * (1.0 - snowT * 0.65) + noiseGrad * _NormalNoiseStrength);
                float3 L = normalize(_WorldSpaceLightPos0.xyz);
                float3 V = normalize(_WorldSpaceCameraPos.xyz - i.worldPos);

                half NdotL = saturate(dot(N, L));
                fixed shadow = SHADOW_ATTENUATION(i);

                float3 H = normalize(L + V);
                half spec = pow(saturate(dot(N, H)), lerp(8.0h, 48.0h, _Smoothness)) * _Smoothness * 0.36h;

                // 烟雨湿润压暗与水膜镜面高光
                half wet = _RainWetness * saturate(N.y) * (1.0h - (half)snowT);
                albedo *= 1.0h - 0.28h * wet;
                spec += wet * pow(saturate(dot(N, H)), 58.0h) * 0.46h;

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

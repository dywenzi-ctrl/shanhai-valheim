Shader "ShanHai/LodgePigment"
{
    Properties
    {
        _DetailTex ("木石釉纹", 2D) = "gray" {}
        _Glow ("灯火", Range(0, 1)) = 0
        _Inspection ("结构巡检", Color) = (0,0,0,0)
        _Wind ("枝叶随风", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Cull Off
        CGPROGRAM
        #pragma surface surf BlinnPhong vertex:vert addshadow
        #pragma target 3.0
        struct Input
        {
            float4 color : COLOR;
            float2 uv_DetailTex;
            float3 viewDir;
            float3 worldNormal;
        };
        sampler2D _DetailTex;
        half _Glow, _Wind;
        fixed4 _Inspection;
        void vert(inout appdata_full v)
        {
            float3 p = mul(unity_ObjectToWorld,v.vertex).xyz;
            half leaf = saturate((v.color.g-v.color.r)*6) + saturate((v.color.r-.65)*4);
            float gust = sin(p.z*.63+p.x*.85+_Time.y*1.6)+.34*sin(_Time.y*3.12+p.x*2.45);
            p.x += _Wind * leaf * gust * .048;
            v.vertex = mul(unity_WorldToObject,float4(p,1));
        }
        void surf(Input IN, inout SurfaceOutput o)
        {
            fixed3 pigment = IN.color.rgb;
            #ifndef UNITY_COLORSPACE_GAMMA
            pigment = GammaToLinearSpace(pigment);
            #endif
            // RGB 三种材质共用一张可平铺的灰度图，木梁、墙板与柱各自顺着长边展开。
            half3 pattern = tex2D(_DetailTex, IN.uv_DetailTex).rgb;
            #ifdef UNITY_COLORSPACE_GAMMA
            pattern = GammaToLinearSpace(pattern);
            #endif
            half kind = IN.color.a;
            half glaze = step(.5h,kind) * (1-step(.84h,kind));
            half grain = kind < .17h ? pattern.r : kind < .5h ? pattern.g :
                         kind < .84h ? pattern.b : lerp(.5h,pattern.g,.23h);
            half variation = grain - .5h;
            pigment *= 1 + variation * half3(1.73,1.55,1.23);
            pigment += glaze * max(0,variation) * half3(.012,.068,.061);
            o.Specular = lerp(.13h,.38h,glaze);
            o.Gloss = lerp(.025h,.32h*grain,glaze);
            half rim = pow(1-saturate(abs(dot(normalize(IN.viewDir),IN.worldNormal))),3);
            half3 baseColor = lerp(pigment, _Inspection.rgb, _Inspection.a*.9);
            o.Albedo = baseColor;
            o.Emission = baseColor * (.134h + _Glow + rim*.15h) + half3(.016,.033,.042)*rim;
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}

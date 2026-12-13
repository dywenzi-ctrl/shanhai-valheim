Shader "ShanHai/LodgePigment"
{
    Properties { _Glow ("灯火", Range(0, 1)) = 0 }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Cull Off
        CGPROGRAM
        #pragma surface surf Lambert addshadow
        #pragma target 3.0
        struct Input { float4 color : COLOR; };
        half _Glow;
        void surf(Input IN, inout SurfaceOutput o)
        {
            fixed3 pigment = IN.color.rgb;
            #ifndef UNITY_COLORSPACE_GAMMA
            pigment = GammaToLinearSpace(pigment);
            #endif
            o.Albedo = pigment;
            o.Emission = pigment * (0.12h + _Glow);
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}

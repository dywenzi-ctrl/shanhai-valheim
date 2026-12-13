Shader "Hidden/ShanHai/Atmosphere"
{
    Properties
    {
        [HideInInspector] _MainTex ("画面", 2D) = "white" {}
    }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        CGINCLUDE
        #include "UnityCG.cginc"
        sampler2D _MainTex, _GlowTex, _LightTex;
        UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
        float4 _MainTex_TexelSize, _Direction, _SunUV;
        float _Streaks, _Focal;
        half4 _Grade;

        // 多重采样平台的相机颜色可能相对深度倒置。只翻转深度采样坐标。
        float2 depthUV(float2 uv)
        {
            #if UNITY_UV_STARTS_AT_TOP
            if (_MainTex_TexelSize.y < 0) uv.y = 1-uv.y;
            #endif
            return uv;
        }
        float depthAt(float2 uv)
        {
            return LinearEyeDepth(SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture,saturate(uv)));
        }
        half4 bright(v2f_img i) : SV_Target
        {
            half3 c = tex2D(_MainTex,i.uv).rgb;
            half peak = max(c.r,max(c.g,c.b));
            half sky = step(.998*_ProjectionParams.z,depthAt(depthUV(i.uv)));
            return half4(c*saturate((peak-.89)*1.15),sky);
        }
        half4 blur(v2f_img i) : SV_Target
        {
            float2 d = _MainTex_TexelSize.xy*_Direction.xy;
            half4 c = tex2D(_MainTex,i.uv)*.227027;
            c += .316216*(tex2D(_MainTex,i.uv+d*1.384615)+tex2D(_MainTex,i.uv-d*1.384615));
            c += .070270*(tex2D(_MainTex,i.uv+d*3.230769)+tex2D(_MainTex,i.uv-d*3.230769));
            return c;
        }
        // 相对方向成对采样。斜坡两侧的深度梯度互相抵消，远离表面的遮挡不计入。
        float contact(float2 uv, float2 offset, float center)
        {
            float2 dz = center - float2(depthAt(depthUV(uv+offset)),depthAt(depthUV(uv-offset)));
            float2 weight = 1-smoothstep(.3,.88,abs(dz));
            return saturate(dot(clamp((dz-.025)*4,-1,1),weight));
        }
        half4 atmosphere(v2f_img i) : SV_Target
        {
            float2 uv = i.uv;
            float center = depthAt(depthUV(uv));
            float ao = 0;
            if (center < 45)
            {
                float2 r = min(.067,.43*_Focal/max(.25,center))*float2(1/_SunUV.w,1);
                ao = contact(uv,r*float2(.6,0),center) + contact(uv,r*float2(0,.6),center)
                   + contact(uv,r*.707,center) + contact(uv,r*float2(-.707,.707),center);
                ao *= .102*(1-smoothstep(24,45,center));
            }
            float rays = 0;
            if (_SunUV.z > 0)
            {
                float2 delta = _SunUV.xy-uv;
                float falloff = saturate(1-length(delta*float2(_SunUV.w,1))/.83);
                // 从片元向太阳积分可见天空，枝叶、屋檐和地形都会截断光路。
                [unroll] for (int j=0;j<12;j++)
                {
                    float t = (j+.5)/12;
                    float2 p = uv+delta*t*.83;
                    rays += tex2D(_GlowTex,p).a * (1-.65*t);
                }
                rays *= _SunUV.z*falloff*falloff*smoothstep(1,6,center)/8.1;
            }
            return half4(ao,rays,0,1);
        }
        float drizzle(float2 uv, float scale, float speed)
        {
            float2 p = float2(uv.x*_SunUV.w+.14*uv.y,uv.y+_Time.y*speed)*float2(123,13)*scale;
            float2 tile = floor(p);
            float seed = frac(52.982*frac(dot(tile,float2(.06711,.005837))));
            float2 d = abs(frac(p)-float2(.17+.66*seed,.5));
            return step(.91,seed)*saturate(1-d.x*10)*saturate(1-d.y*4);
        }
        half4 compose(v2f_img i) : SV_Target
        {
            float2 uv = i.uv;
            half4 scene = tex2D(_MainTex,uv);
            half2 light = tex2D(_LightTex,uv).rg;
            half3 c = scene.rgb*(1-light.r) + tex2D(_GlowTex,uv).rgb*.32;
            c += half3(1,.73,.39)*light.g*.46;
            if (_Streaks>0)
                c += half3(.59,.75,.84)*_Streaks*.28*(drizzle(uv,1,1.42)+drizzle(uv,1.62,1.17));
            c = max(0,c*_Grade.rgb*.77);
            // ACES 近似曲线，压缩灯芯峰值，保留暗部颜色。
            c = saturate((c*(2.51*c+.03))/(c*(2.43*c+.59)+.14));
            return half4(c,scene.a);
        }
        ENDCG
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert_img
            #pragma fragment bright
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert_img
            #pragma fragment blur
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert_img
            #pragma fragment atmosphere
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert_img
            #pragma fragment compose
            ENDCG
        }
    }
    Fallback Off
}

Shader "ShanHai/MorningSky"
{
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            float3 _MorningSun;
            half _RainIntensity;
            struct Sky { float4 position : SV_POSITION; float3 direction : TEXCOORD0; };
            Sky vert(float4 vertex : POSITION)
            {
                Sky o;
                o.position = UnityObjectToClipPos(vertex);
                o.direction = vertex.xyz;
                return o;
            }
            float hash(float2 p)
            {
                float3 v = frac(p.xyx * float3(.1031,.11369,.13787));
                v += dot(v, v.yzx + 19.19);
                return frac((v.x + v.y) * v.z);
            }
            float valueNoise(float2 p)
            {
                float2 cell = floor(p);
                float2 t = frac(p);
                t = t*t*(3-2*t);
                return lerp(lerp(hash(cell),hash(cell+float2(1,0)),t.x),
                            lerp(hash(cell+float2(0,1)),hash(cell+1),t.x),t.y);
            }
            float ridge(float2 p)
            {
                return .53*valueNoise(p) + .29*valueNoise(p*2.3) + .13*valueNoise(p*5.4) + .05*valueNoise(p*14.8);
            }
            fixed4 frag(Sky i) : SV_Target
            {
                float3 d = normalize(i.direction);
                float3 mist = float3(.492,.67,.65);
                float3 sky = lerp(float3(1,.836,.565),float3(.12,.46,.63),smoothstep(.02,.7,d.y));
                float2 p = d.xz / max(.08,d.y+.13);
                float clouds = ridge(p*float2(1.55,3.1)+_Time.y*float2(.009,0));
                sky = lerp(sky, float3(1,.96,.838), smoothstep(.49,.8,clouds)*smoothstep(0,.2,d.y)*.84);
                float r = length(d-normalize(_MorningSun));
                sky += float3(.64,.34,.125) * exp(-6*r);
                sky = lerp(sky,float3(1,.97,.77),1-smoothstep(.042,.045,r));
                // 沿水平视线连续取样，山根逐层隐入与地形同色的雾。
                float2 azimuth = normalize(d.xz + .00001);
                float peak = .108+.32*ridge(azimuth*4.2+8.7);
                float nearPeak = .031+.292*ridge(azimuth*6.7-3.6);
                sky = lerp(sky,float3(.36,.559,.585),1-smoothstep(peak-.003,peak,d.y));
                sky = lerp(sky,float3(.178,.403,.426),1-smoothstep(nearPeak-.003,nearPeak,d.y));
                float3 horizon = lerp(mist,sky,smoothstep(.008,.284,d.y));
                float3 rainSky = lerp(float3(.244,.38,.42),float3(.33,.43,.52),clouds);
                return fixed4(lerp(horizon,rainSky,_RainIntensity*.87),1);
            }
            ENDCG
        }
    }
}

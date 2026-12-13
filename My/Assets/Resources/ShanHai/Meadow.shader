Shader "ShanHai/Meadow"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Cull Off
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_fwdbase
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"
            struct Blade
            {
                float4 pos : SV_POSITION;
                half3 color : COLOR;
                SHADOW_COORDS(0)
                UNITY_FOG_COORDS(1)
            };
            Blade vert(appdata_full v)
            {
                Blade o;
                float3 world = mul(unity_ObjectToWorld, v.vertex).xyz;
                float sway = sin(world.x*1.2+world.z*.73+_Time.y*2.5);
                if (v.texcoord.y > 0)
                {
                    float life = frac(_Time.y*.14 + v.texcoord.y);
                    v.vertex.y += 5*(1-life);
                    v.vertex.x += sin(life*6.28+v.texcoord.y*47)*.65+life*.78;
                    v.vertex.z += sway*.42;
                }
                else
                {
                    v.vertex.x += v.texcoord.x * (.28 * sway + .15);
                    v.vertex.y -= v.texcoord.x * smoothstep(22,38,distance(_WorldSpaceCameraPos,world));
                }
                o.pos = UnityObjectToClipPos(v.vertex);
                o.color = v.color.rgb;
                TRANSFER_SHADOW(o);
                UNITY_TRANSFER_FOG(o,o.pos);
                return o;
            }
            fixed4 frag(Blade i) : SV_Target
            {
                half light = SHADOW_ATTENUATION(i);
                fixed4 color = fixed4(i.color * (half3(.37,.48,.56)+.75*_LightColor0.rgb*light),1);
                UNITY_APPLY_FOG(i.fogCoord,color);
                return color;
            }
            ENDCG
        }
    }
}

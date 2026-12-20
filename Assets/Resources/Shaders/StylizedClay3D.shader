Shader "BYOA/StylizedClay3D"
{
    Properties
    {
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _WrapAmount ("Soft Light Wrap", Range(0.0, 1.0)) = 0.58
        _AmbientStrength ("Ambient Fill", Range(0.0, 1.0)) = 0.44
        _KeyStrength ("Key Light Strength", Range(0.0, 1.5)) = 0.62
        _RimColor ("Rim Color", Color) = (1.0, 0.96, 0.98, 1.0)
        _RimStrength ("Rim Strength", Range(0.0, 0.6)) = 0.14
        _RimPower ("Rim Power", Range(1.0, 6.0)) = 2.6
        _SpecStrength ("Specular Strength", Range(0.0, 1.0)) = 0.04
        _SpecPower ("Specular Shininess", Range(4.0, 96.0)) = 28.0
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 200
        Cull Back
        ZWrite On

        Pass
        {
            Name "FORWARD"
            Tags { "LightMode"="ForwardBase" }

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase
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
                float4 pos      : SV_POSITION;
                float3 worldN   : TEXCOORD0;
                float3 worldPos : TEXCOORD1;
                SHADOW_COORDS(2)
                float4 color    : COLOR;
            };

            fixed4 _Color;
            float _WrapAmount;
            float _AmbientStrength;
            float _KeyStrength;
            fixed4 _RimColor;
            float _RimStrength;
            float _RimPower;
            float _SpecStrength;
            float _SpecPower;

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldN = UnityObjectToWorldNormal(v.normal);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.color = v.color;
                TRANSFER_SHADOW(o);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 N = normalize(i.worldN);
                float3 V = normalize(_WorldSpaceCameraPos - i.worldPos);

                // Combine scene directional light (if present) with a reliable studio key so the clay aesthetic
                // always reads bright, soft, and dimensional from any facing angle.
                float3 sceneL = normalize(_WorldSpaceLightPos0.xyz + float3(0.0, 0.0001, 0.0));
                float3 studioL = normalize(float3(-0.32, 0.72, -0.62));
                float3 fillL = normalize(float3(0.62, 0.30, -0.45));

                float wrapScene = saturate((dot(N, sceneL) + _WrapAmount) / (1.0 + _WrapAmount));
                float wrapStudio = saturate((dot(N, studioL) + _WrapAmount) / (1.0 + _WrapAmount));
                float wrapFill = saturate((dot(N, fillL) + 0.45) / 1.45);

                // Soft real-time self-shadow attenuation (keeps warm clay feel instead of harsh black shadows)
                float rawShadow = SHADOW_ATTENUATION(i);
                float softShadow = lerp(0.72, 1.0, rawShadow);

                float keyFactor = lerp(wrapStudio, wrapScene, 0.45) * softShadow;
                float hemi = saturate(N.y * 0.5 + 0.5);
                float3 hemiCol = lerp(float3(0.84, 0.83, 0.92), float3(1.0, 0.99, 0.97), hemi);

                float3 albedo = i.color.rgb * _Color.rgb;
                float3 diffuse = albedo * (_AmbientStrength * hemiCol + _KeyStrength * keyFactor + 0.16 * wrapFill);

                // Soft clay fresnel rim
                float ndotv = saturate(dot(N, V));
                float rim = pow(1.0 - ndotv, _RimPower) * _RimStrength;

                // Optional smooth specular (low for clay, crisp for eyes/glasses/gold)
                float3 H = normalize(studioL + V);
                float spec = pow(saturate(dot(N, H)), _SpecPower) * _SpecStrength;

                float3 finalRgb = diffuse + rim * _RimColor.rgb + spec.xxx;
                // Output opaque alpha = 1.0 for clean Spout transparent-background compositing
                return fixed4(saturate(finalRgb), 1.0);
            }
            ENDCG
        }

        // Shadow caster pass so the 3D avatar casts soft ground shadows cleanly
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }

            CGPROGRAM
            #pragma vertex vertShadow
            #pragma fragment fragShadow
            #pragma multi_compile_shadowcaster
            #include "UnityCG.cginc"

            struct v2fShadow
            {
                V2F_SHADOW_CASTER;
            };

            v2fShadow vertShadow(appdata_base v)
            {
                v2fShadow o;
                TRANSFER_SHADOW_CASTER_NORMALOFFSET(o)
                return o;
            }

            float4 fragShadow(v2fShadow i) : SV_Target
            {
                SHADOW_CASTER_FRAGMENT(i)
            }
            ENDCG
        }
    }

    Fallback "Diffuse"
}

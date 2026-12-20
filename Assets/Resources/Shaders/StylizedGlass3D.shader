Shader "BYOA/StylizedGlass3D"
{
    Properties
    {
        _Color ("Lens Tint", Color) = (0.86, 0.94, 1.0, 0.18)
        _SpecStrength ("Glint Strength", Range(0.0, 1.5)) = 0.55
        _SpecPower ("Glint Sharpness", Range(4.0, 64.0)) = 18.0
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "IgnoreProjector"="True" }
        LOD 100
        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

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
                float4 color    : COLOR;
            };

            fixed4 _Color;
            float _SpecStrength;
            float _SpecPower;

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldN = UnityObjectToWorldNormal(v.normal);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.color = v.color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 N = normalize(i.worldN);
                float3 V = normalize(_WorldSpaceCameraPos - i.worldPos);
                float3 L = normalize(float3(-0.35, 0.70, -0.60));
                float3 H = normalize(L + V);

                float spec = pow(saturate(abs(dot(N, H))), _SpecPower) * _SpecStrength;
                float fresnel = pow(1.0 - saturate(abs(dot(N, V))), 2.5) * 0.25;

                float3 rgb = saturate(i.color.rgb * _Color.rgb + spec.xxx + fresnel.xxx);
                float alpha = saturate(_Color.a + spec * 0.45 + fresnel * 0.35);
                return fixed4(rgb, alpha);
            }
            ENDCG
        }
    }
}

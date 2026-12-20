Shader "BYOA/AvatarGroundShadow"
{
    Properties
    {
        _ShadowColor ("Shadow Color", Color) = (0.12, 0.21, 0.35, 1.0)
        _Intensity ("Shadow Intensity", Range(0.0, 1.0)) = 1.0
        _ContactStrength ("Contact Shadow Strength", Range(0.0, 1.0)) = 0.44
        _CastStrength ("Directional Cast Strength", Range(0.0, 1.0)) = 0.25
    }

    SubShader
    {
        // Renders after ReferenceBackground (3000) so it is visible on the snow in Editor test mode,
        // while still testing ZTest LEqual against avatar boots and the HouseCutoutMask (1990).
        // Separate alpha blend preserves true shadow opacity over transparent (0,0,0,0) Spout output.
        Tags { "Queue"="Transparent+15" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off
        ZWrite Off
        ZTest LEqual
        Lighting Off
        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            fixed4 _ShadowColor;
            float _Intensity;
            float _ContactStrength;
            float _CastStrength;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv     : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv  : TEXCOORD0;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // Map UV [0,1] -> [-1,1]
                float2 p = i.uv * 2.0 - 1.0;

                // 1. Tight ambient-occlusion contact ellipse directly under the boots
                float2 pContact = (p - float2(-0.10, -0.08)) / float2(0.46, 0.36);
                float dContact = length(pContact);
                float contact = (1.0 - smoothstep(0.18, 1.0, dContact));
                contact = contact * contact * _ContactStrength;

                // 2. Soft directional cast ellipse stretched slightly back-right (away from upper-left sun)
                float2 pCast = (p - float2(0.18, 0.14)) / float2(0.76, 0.52);
                float dCast = length(pCast);
                float castSh = (1.0 - smoothstep(0.10, 1.0, dCast));
                castSh = castSh * castSh * _CastStrength;

                // Smooth union of contact + cast shadow with clean zero fade before quad border
                float alpha = 1.0 - (1.0 - contact) * (1.0 - castSh);
                alpha *= saturate(_Intensity);

                // Guarantee strictly zero alpha at quad edges (no faint box boundary in Spout)
                float edge = 1.0 - smoothstep(0.88, 1.0, max(abs(p.x), abs(p.y)));
                alpha *= edge;

                return fixed4(_ShadowColor.rgb, saturate(alpha));
            }
            ENDCG
        }
    }
}

Shader "BYOA/AvatarFootprint"
{
    Properties
    {
        _Color ("Footprint Tint", Color) = (0.24, 0.38, 0.55, 1.0)
        _Alpha ("Opacity", Range(0.0, 1.0)) = 0.42
    }

    SubShader
    {
        // Renders after ReferenceBackground (3000) and just beneath AvatarGroundShadow (3015).
        // ZTest LEqual keeps prints under boots and cleanly clipped by HouseCutoutMask.
        // Separate alpha blend preserves true opacity over transparent Spout builds.
        Tags { "Queue"="Transparent+12" "RenderType"="Transparent" "IgnoreProjector"="True" }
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

            fixed4 _Color;
            float _Alpha;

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
                // Map UV [0,1] -> [-1,1]; +Y is toe/forward, -Y is heel/back
                float2 p = i.uv * 2.0 - 1.0;

                // Cute rounded winter boot sole: wider toe lobe + slightly narrower heel lobe
                float2 pToe = (p - float2(0.0, 0.28)) / float2(0.56, 0.48);
                float2 pHeel = (p - float2(0.0, -0.36)) / float2(0.45, 0.40);
                float2 pArch = (p - float2(0.0, -0.04)) / float2(0.36, 0.32);

                float d = min(length(pToe), min(length(pHeel), length(pArch)));

                // Soft anti-aliased snow indent edge
                float mask = 1.0 - smoothstep(0.68, 1.02, d);

                // Slightly deeper shadow inside the boot rim for a subtle pressed-in-snow feel
                float depthShade = lerp(0.82, 1.0, smoothstep(0.0, 0.72, d));
                float a = mask * depthShade * saturate(_Alpha);

                // Strictly zero alpha at quad borders
                float edge = 1.0 - smoothstep(0.90, 1.0, max(abs(p.x), abs(p.y)));
                a *= edge;

                return fixed4(_Color.rgb, saturate(a));
            }
            ENDCG
        }
    }
}

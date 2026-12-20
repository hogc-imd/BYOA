Shader "BYOA/HouseCutoutMaskPreview"
{
    Properties
    {
        _MainTex ("Reference Background", 2D) = "white" {}
    }

    SubShader
    {
        // Editor test-mode variant: writes depth at the house doorway plane AND draws the exact
        // matching house pixels from the reference background texture so avatars clip smoothly
        // behind the house in the Editor Game View without leaving a dark hole in ReferenceBackground.
        Tags { "Queue"="Geometry-10" "RenderType"="Opaque" "IgnoreProjector"="True" }
        Cull Off
        ZWrite On
        ZTest LEqual
        Lighting Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;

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
                fixed4 col = tex2D(_MainTex, i.uv);
                return fixed4(col.rgb, 1.0);
            }
            ENDCG
        }
    }
}

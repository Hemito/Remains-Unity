Shader "Remains/Gas"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off Lighting Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct v2f { float4 vertex : SV_POSITION; fixed4 tint : COLOR; float2 uv : TEXCOORD0; };
            v2f vert(float4 vertex : POSITION, fixed4 color : COLOR, float2 uv : TEXCOORD0)
            {
                v2f o;
                o.vertex=UnityObjectToClipPos(vertex);
                o.uv=2*uv-1;
                o.tint=color;
                return o;
            }
            fixed4 frag(v2f input) : SV_Target
            {
                float a=saturate(1-dot(input.uv,input.uv));
                return fixed4(input.tint.rgb,input.tint.a*a*a);
            }
            ENDCG
        }
    }
}

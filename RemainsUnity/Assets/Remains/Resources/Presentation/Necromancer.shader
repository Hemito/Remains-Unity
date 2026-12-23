Shader "Remains/Necromancer"
{
    Properties
    {
        [PerRendererData] _MainTex ("Атлас", 2D) = "white" {}
        _Color ("Цвет", Color) = (1,1,1,1)
        [HideInInspector] _RendererColor ("Цвет спрайта", Color) = (1,1,1,1)
        [HideInInspector] _Flip ("Поворот", Vector) = (1,1,1,1)
        [HideInInspector] _DstBlend ("Смешивание", Float) = 10
        [HideInInspector] _Ghost ("Призрак", Float) = 0
        [HideInInspector] _Cell ("Границы кадра", Vector) = (0,0,1,1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Cull Off ZWrite Off Lighting Off
        Blend One [_DstBlend], One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex SpriteVert
            #pragma fragment Frag
            #include "UnitySprites.cginc"
            float4 _MainTex_TexelSize, _Cell;
            float _Ghost;
            float4 Frag(v2f input) : SV_Target
            {
                float2 uv=input.texcoord;
                float2 stepUV=_MainTex_TexelSize.xy*lerp(1,2.25,_Ghost);
                float soft=0;
                // Weighted alpha in this frame only, including the border between atlas rows.
                [unroll] for(int y=-2;y<=2;y++)
                [unroll] for(int x=-2;x<=2;x++)
                {
                    float2 tap=uv+float2(x,y)*stepUV;
                    float a=tex2D(_MainTex,clamp(tap,_Cell.xy,_Cell.zw)).a;
                    soft+=a*(3-abs(x))*(3-abs(y))/81.0;
                }
                if(_Ghost<0.5)return float4(0,0,0,soft*0.5);
                float4 body=SampleSpriteTexture(uv)*input.color;
                float glow=saturate(soft*2)*(1-body.a);
                return float4(body.rgb*body.a+float3(.6,.6,1)*glow,body.a+glow);
            }
            ENDCG
        }
    }
}

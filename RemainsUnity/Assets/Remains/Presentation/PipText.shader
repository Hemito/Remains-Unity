Shader "Remains/UI/PipText"
{
    Properties
    {
        [PerRendererData] _MainTex ("Шрифт", 2D) = "white" {}
        [HideInInspector] _StencilComp ("Stencil comparison", Float) = 8
        [HideInInspector] _Stencil ("Stencil", Float) = 0
        [HideInInspector] _StencilOp ("Stencil operation", Float) = 0
        [HideInInspector] _StencilWriteMask ("Write mask", Float) = 255
        [HideInInspector] _StencilReadMask ("Read mask", Float) = 255
        [HideInInspector] _ColorMask ("Color mask", Float) = 15
        [HideInInspector] _UseUIAlphaClip ("Alpha clip", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }
        Cull Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]
        Pass
        {
            CGPROGRAM
            #pragma vertex vertex
            #pragma fragment fragment
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            sampler2D _MainTex;
            float4 _ClipRect;
            struct Glyph
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 local : TEXCOORD1;
                half4 color : COLOR;
            };
            Glyph vertex(appdata_full input)
            {
                Glyph glyph;
                glyph.position=UnityObjectToClipPos(input.vertex);
                glyph.uv=input.texcoord.xy;
                glyph.local=input.vertex.xy;
                glyph.color=input.color;
                return glyph;
            }
            half4 fragment(Glyph glyph) : SV_Target
            {
                half coverage=tex2D(_MainTex,glyph.uv).a;
                // Keep the bright-on-black glyph edge at its authored intensity in linear rendering.
                #ifndef UNITY_COLORSPACE_GAMMA
                    // Dark rank digits are printed over the luminous strip.
                    if (glyph.color.g > .1h) coverage=GammaToLinearSpaceExact(coverage);
                #endif
                half4 result=glyph.color;
                result.a*=coverage;
                #ifdef UNITY_UI_CLIP_RECT
                    result.a*=UnityGet2DClipping(glyph.local,_ClipRect);
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                    clip(result.a-.001h);
                #endif
                return result;
            }
            ENDCG
        }
    }
}

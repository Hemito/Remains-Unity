Shader "Remains/WorldLit"
{
    Properties
    {
        [PerRendererData] _MainTex ("Texture", 2D) = "white" {}
        [HideInInspector] _UpdatedTex ("Обновлённое оформление", 2D) = "white" {}
        [HideInInspector] _UpdatedUV ("Область оформления", Vector) = (1,1,0,0)
        [HideInInspector] _UpdatedBounds ("Границы рисунка", Vector) = (0,0,1,1)
        [HideInInspector] _PreserveOutside ("Сохранить окружение рисунка", Float) = 0
        _Color ("Tint", Color) = (1,1,1,1)
        [HideInInspector] _RendererColor ("Renderer", Color) = (1,1,1,1)
        [HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)
        _Emission ("Self illumination", Range(0,1)) = 0
        [Toggle] _BackgroundLighting ("Освещение фоновой декорации", Float) = 0
        [HideInInspector] _ArtworkVisibility ("Сохранённая маска оформления", 2D) = "white" {}
        [HideInInspector] _ArtworkVisibilityEnabled ("Маска оформления включена", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "CanUseSpriteAtlas"="True" }
        Cull Off ZWrite Off Lighting Off
        Blend One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_local _ REMAINS_SKY
            #ifdef REMAINS_SKY
            float4 _SkyBounds;
            #endif
            #pragma multi_compile_local _ REMAINS_UPDATED
            #ifdef REMAINS_UPDATED
            sampler2D _UpdatedTex;
            float4 _UpdatedUV,_UpdatedBounds;
                float _PreserveOutside;
            #endif
            #pragma multi_compile_local _ REMAINS_PUPIL
            #ifdef REMAINS_PUPIL
            sampler2D _EyeMask;
            float4 _EyeU, _EyeV;
            #endif
            #pragma multi_compile_instancing
            #include "UnitySprites.cginc"
            #include "WorldLighting.cginc"
            float _BackgroundLighting;
            float _Emission;
            sampler2D _ArtworkVisibility;
            float _ArtworkVisibilityEnabled;
            struct lit_appdata
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 texcoord : TEXCOORD0;
                float2 maskUV : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct lit_v2f
            {
                float4 vertex : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 lightUV : TEXCOORD1;
                float2 maskUV : TEXCOORD2;
                float2 radianceUV : TEXCOORD3;
                #ifdef REMAINS_SKY
                float2 skyPosition : TEXCOORD4;
                #endif
                fixed4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            lit_v2f Vert(lit_appdata input)
            {
                lit_v2f output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float4 local=UnityFlipSprite(input.vertex,_Flip);
                output.vertex=UnityObjectToClipPos(local);
                float2 world=mul(unity_ObjectToWorld,local).xy;
                #ifdef REMAINS_SKY
                output.skyPosition=world;
                #endif
                output.lightUV=RemainsWorldLightUV(world);
                output.radianceUV=RemainsRadianceUV(world);
                output.uv=input.texcoord;
                output.maskUV=input.maskUV;
                output.color=input.color*_Color*_RendererColor;
                return output;
            }
            fixed4 Frag(lit_v2f input) : SV_Target
            {
                #ifdef REMAINS_SKY
                clip(float4(input.skyPosition-_SkyBounds.xy,_SkyBounds.zw-input.skyPosition));
                #endif
                #ifdef REMAINS_PUPIL
                float3 localUV=float3(input.uv,1);
                float2 pupilUV=float2(dot(_EyeU.xyz,localUV),dot(_EyeV.xyz,localUV));
                fixed4 color=SampleSpriteTexture(saturate(pupilUV))*input.color;
                color.a*=tex2D(_EyeMask,input.uv).a*all(abs(pupilUV-.5)<=.5);
                #else
                #ifdef REMAINS_UPDATED
                float2 uv=input.uv*_UpdatedUV.xy+_UpdatedUV.zw;
                fixed4 color=tex2D(_UpdatedTex,uv)*input.color;
                if(any(uv<_UpdatedBounds.xy) || any(uv>_UpdatedBounds.zw))
                    color=_PreserveOutside>0.5?SampleSpriteTexture(input.uv)*input.color:fixed4(0,0,0,0);
                #else
                fixed4 color=SampleSpriteTexture(input.uv)*input.color;
                #endif
                #endif
                color.a*=lerp(1,tex2D(_ArtworkVisibility,input.maskUV).r,_ArtworkVisibilityEnabled);
                color.rgb*=RemainsWorldLight(input.lightUV,input.radianceUV,_BackgroundLighting,_Emission)*color.a;
                return color;
            }
            ENDCG
        }
    }
}

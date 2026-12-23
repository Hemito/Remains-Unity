Shader "Remains/Passage"
{
    Properties
    {
        [PerRendererData] _MainTex ("Спрайт", 2D) = "white" {}
        _Sheet ("Обрамление и полотно", 2D) = "white" {}
        _Region ("Область на листе", Vector) = (1,1,0,0)
        _Opening ("Доля открытия", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Cull Off ZWrite Off ZTest Off
        Pass
        {
            Tags { "LightMode"="Universal2D" }
            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/ShapeLightShared.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/LightingUtility.hlsl"
            #if USE_SHAPE_LIGHT_TYPE_0
            SHAPE_LIGHT(0)
            #endif
            #if USE_SHAPE_LIGHT_TYPE_1
            SHAPE_LIGHT(1)
            #endif
            #if USE_SHAPE_LIGHT_TYPE_2
            SHAPE_LIGHT(2)
            #endif
            #if USE_SHAPE_LIGHT_TYPE_3
            SHAPE_LIGHT(3)
            #endif
            #include "../RemainsLight2D.hlsl"
            TEXTURE2D(_Sheet); SAMPLER(sampler_Sheet);
            CBUFFER_START(UnityPerMaterial)
                float4 _Region;
                float _Opening;
            CBUFFER_END
            struct Vertex { float3 pos:POSITION; float2 uv:TEXCOORD0; half4 color:COLOR; };
            struct Varyings
            {
                float4 pos:SV_POSITION;
                float2 uv:TEXCOORD0;
                float2 lightingUV:TEXCOORD1;
                float2 world:TEXCOORD2;
                half4 color:COLOR;
            };
            Varyings Vert(Vertex input)
            {
                Varyings o;
                o.pos=TransformObjectToHClip(input.pos);
                o.world=TransformObjectToWorld(input.pos).xy;
                o.lightingUV=ComputeScreenPos(o.pos/o.pos.w).xy;
                o.uv=input.uv*_Region.xy+_Region.zw;
                o.color=input.color;
                return o;
            }
            half4 Frag(Varyings i):SV_Target
            {
                // Front projection of the two recessed leaves. 8 units stay exposed at full travel.
                float x=(i.uv.x-.5)*80;
                bool track=abs(x)<30 && i.uv.y<102./120.;
                float advance=22*_Opening;
                float2 uv=i.uv;
                if(track) uv.x-=sign(x)*advance/80;
                half4 c=SAMPLE_TEXTURE2D(_Sheet,sampler_Sheet,uv);
                if(track)
                {
                    if(abs(x)<advance)c=half4(.001,.001,.0015,1);
                    else c.rgb*=1-.7*saturate((abs(x)-15.6)/14.4);
                }
                c*=i.color;
                half4 lamp=RemainsLampsAvailable()?RemainsSampleLamp(i.world):0;
                return RemainsCombineLight(c.rgb,c.a,i.lightingUV,lamp);
            }
            ENDHLSL
        }
    }
}

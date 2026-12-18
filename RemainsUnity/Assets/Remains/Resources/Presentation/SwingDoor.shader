Shader "Remains/SwingDoor"
{
    Properties
    {
        _MainTex ("Полотно", 2D) = "white" {}
        _EdgeTex ("Торец", 2D) = "white" {}
        _Glazed ("Стекло", Float) = 0
        _Turn ("Поворот вокруг петель", Vector) = (1,0,0,0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "DisableBatching"="True" }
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
            #include "RemainsLight2D.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            TEXTURE2D(_EdgeTex); SAMPLER(sampler_EdgeTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _Turn;
                half _Glazed;
            CBUFFER_END
            struct Vertex { float3 positionOS:POSITION; float3 uv:TEXCOORD0; half4 color:COLOR; };
            struct Varyings
            {
                float4 positionCS:SV_POSITION;
                float3 uv:TEXCOORD0;
                half3 tint:COLOR;
                float2 lightingUV:TEXCOORD1;
                float2 world:TEXCOORD2;
            };
            Varyings Vert(Vertex v)
            {
                Varyings o;
                float3 p=v.positionOS;
                if(v.color.a>.5)
                {
                    // Offset pin clears both the jamb and the front corner of the slab.
                    const float2 pin=float2(-.561,.002);
                    float2 r=p.xz-pin;
                    p.xz=pin+float2(_Turn.x*r.x-_Turn.y*r.y,_Turn.y*r.x+_Turn.x*r.y);
                    p.y-=max(0,p.z)*.065;
                }
                // Place the orthographic projection on the original 2D sorting plane.
                float3 world=TransformObjectToWorld(float3(p.xy,0));
                o.positionCS=TransformWorldToHClip(world);
                o.world=world.xy;o.uv=v.uv;o.tint=v.color.rgb;
                o.lightingUV=ComputeScreenPos(o.positionCS/o.positionCS.w).xy;
                return o;
            }
            half4 Frag(Varyings i):SV_Target
            {
                float2 uv=i.uv.xy;
                half4 col=half4(i.tint,1);
                if(i.uv.z>2.5)
                {
                    // The doorway is a shallow unlit recess, never a new room or light source.
                    float reveal=smoothstep(.0,.13,min(uv.x,min(1-uv.x,1-uv.y)));
                    col.rgb=half3(.019,.017,.013)*(.35+reveal*.65);
                }
                else if(i.uv.z>1.5)
                {
                    col.rgb*=SAMPLE_TEXTURE2D(_EdgeTex,sampler_EdgeTex,uv).rgb;
                }
                else if(i.uv.z>.5)
                {
                    col=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,uv);
                    col.rgb*=.96-.3*_Turn.y;
                    if(_Glazed>.5)
                    {
                        float x=uv.x,y=1-uv.y;
                        bool pane=(x>.101 && x<.353 || x>.378 && x<.628 || x>.655 && x<.891)
                               && (y>.053 && y<.213 || y>.23 && y<.384 || y>.403 && y<.558);
                        if(pane)
                        {
                            float glint=saturate(1-abs(x+y*.3-.15-.65*_Turn.y)*7);
                            col.rgb+=half3(.13,.16,.18)*glint;
                            col.a=.42;
                        }
                    }
                }
                half4 lamp=RemainsLampsAvailable()?RemainsSampleLamp(i.world):0;
                return RemainsCombineLight(col.rgb,col.a,i.lightingUV,lamp);
            }
            ENDHLSL
        }
    }
}

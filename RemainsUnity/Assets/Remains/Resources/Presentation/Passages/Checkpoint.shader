Shader "Remains/Checkpoint"
{
    Properties
    {
        [PerRendererData] _MainTex ("Спрайт", 2D) = "white" {}
        _Panel ("Панель", 2D) = "black" {}
        _Left ("Левая створка", 2D) = "black" {}
        _Right ("Правая створка", 2D) = "black" {}
        _Rail ("Направляющая", 2D) = "black" {}
        _Lock ("Механический замок", 2D) = "black" {}
        [PerRendererData] _Locked ("Заперто", Float) = 0
        _Motion ("Створки, яркость, свечение", Vector) = (-16.5,16.5,.308594,0)
        _Star ("Положение и масштаб звезды", Vector) = (0,0,0,0)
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
            TEXTURE2D(_Panel); SAMPLER(sampler_Panel);
            TEXTURE2D(_Left); TEXTURE2D(_Right); TEXTURE2D(_Rail); TEXTURE2D(_Lock);
            CBUFFER_START(UnityPerMaterial)
                float4 _Motion;
                float4 _Star;
                float _Locked;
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
                o.uv=input.uv;
                o.color=input.color;
                return o;
            }
            half4 Frag(Varyings i):SV_Target
            {
                float2 p=(i.uv-.5)*float2(80,-120);
                half4 c=SAMPLE_TEXTURE2D(_Panel,sampler_Panel,i.uv);
                c.rgb*=_Motion.z;
                // Six identical sectors of the mark in the original panel.
                if(_Star.z>0 && abs(p.x)<21 && abs(p.y+24)<21)
                {
                    float2 q=abs((p-_Star.xy)/_Star.zw);
                    if(q.y<q.x*1.73205)q=abs(float2(.5*q.x-.8660254*q.y,.8660254*q.x+.5*q.y));
                    float2 v=float2(1.95,-11.65);
                    q-=float2(0,15.05);
                    float dist=length(q-v*saturate(dot(q,v)/dot(v,v)));
                    c.rgb+=half3(1,.54,.97)*(.9*(1-smoothstep(.15,.55,dist))+.29*_Motion.w*exp(-dist*.48));
                }
                float2 u=(p.x-_Motion.xy)/47+.5;
                half4 left=SAMPLE_TEXTURE2D(_Left,sampler_Panel,float2(u.x,i.uv.y));
                half4 right=SAMPLE_TEXTURE2D(_Right,sampler_Panel,float2(u.y,i.uv.y));
                c=lerp(c,left,left.a*step(abs(u.x-.5),.5));
                c=lerp(c,right,right.a*step(abs(u.y-.5),.5));
                half4 rail=SAMPLE_TEXTURE2D(_Rail,sampler_Panel,float2((40-abs(p.x))/12,i.uv.y));
                c=lerp(c,rail,rail.a*step(28,abs(p.x)));
                if(_Locked>0)
                {
                    float2 keyUV=(p+float2(17,16))/34;
                    half4 latch=SAMPLE_TEXTURE2D(_Lock,sampler_Panel,float2(keyUV.x,1-keyUV.y));
                    if(all(keyUV>=0) && all(keyUV<=1))c.rgb=lerp(c.rgb,latch.rgb,latch.a);
                }
                c.a=1;
                c*=i.color;
                half4 lamp=RemainsLampsAvailable()?RemainsSampleLamp(i.world):0;
                return RemainsCombineLight(c.rgb,c.a,i.lightingUV,lamp);
            }
            ENDHLSL
        }
    }
}

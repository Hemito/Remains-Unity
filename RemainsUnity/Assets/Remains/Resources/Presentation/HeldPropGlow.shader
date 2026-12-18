Shader "Remains/HeldPropGlow"
{
    Properties
    {
        _MainTex ("Изображение", 2D) = "white" {}
        [HideInInspector] _UpdatedTex ("Обновлённое оформление", 2D) = "white" {}
        [HideInInspector] _UpdatedUV ("Область оформления", Vector) = (1,1,0,0)
        [HideInInspector] _UpdatedBounds ("Границы рисунка", Vector) = (0,0,1,1)
        [HideInInspector] _PreserveOutside ("Сохранить окружение рисунка", Float) = 0
        _Color ("Цвет магии", Color) = (0.1,1,0.15,0.7)
        _SpriteRect ("Область спрайта", Vector) = (0,0,1,1)
        _Radius ("Радиус", Vector) = (.05,.05,0,0)
        _Border ("Расширение геометрии", Float) = .08
    }
    SubShader
    {
        // Expand the quad in local metres before applying the artwork transform.
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "DisableBatching"="True" }
        Cull Off ZWrite Off Lighting Off
        Blend One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ REMAINS_UPDATED
            #ifdef REMAINS_UPDATED
            sampler2D _UpdatedTex;
            float4 _UpdatedUV,_UpdatedBounds;
                float _PreserveOutside;
            #endif
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _SpriteRect,_Radius,_Color,_MainTex_TexelSize;
            float _Border;
            struct inputData {float4 vertex:POSITION;float2 uv:TEXCOORD0;};
            struct outputData {float4 vertex:SV_POSITION;float2 uv:TEXCOORD0;};
            outputData vert(inputData v)
            {
                outputData o;float2 uv=(v.uv-_SpriteRect.xy)/_SpriteRect.zw;
                float2 direction=uv*2-1;v.vertex.xy+=direction*_Border;
                o.vertex=UnityObjectToClipPos(v.vertex);o.uv=uv+direction*_Radius.xy;return o;
            }
            float alphaAt(float2 uv)
            {
                float2 edge=min(uv,1-uv);
                float2 feather=_MainTex_TexelSize.xy/_SpriteRect.zw;
                float2 coverage=smoothstep(-feather,feather,edge);
                float inside=coverage.x*coverage.y;
                float2 texel=.5*_MainTex_TexelSize.xy;
                float2 sampleUV=clamp(_SpriteRect.xy+saturate(uv)*_SpriteRect.zw,
                    _SpriteRect.xy+texel,_SpriteRect.xy+_SpriteRect.zw-texel);
                #ifdef REMAINS_UPDATED
                float2 updated=sampleUV*_UpdatedUV.xy+_UpdatedUV.zw;
                float alpha=tex2D(_UpdatedTex,updated).a;
                if(any(updated<_UpdatedBounds.xy) || any(updated>_UpdatedBounds.zw))
                    alpha=_PreserveOutside>0.5?tex2D(_MainTex,sampleUV).a:0;
                return alpha*inside;
                #else
                return tex2D(_MainTex,sampleUV).a*inside;
                #endif
            }
            float4 frag(outputData i):SV_Target
            {
                float glow=0,weight=0;
                for(int y=-4;y<=4;y++) for(int x=-4;x<=4;x++)
                {
                    float w=exp(-float(x*x+y*y)/8);
                    glow+=alphaAt(i.uv+float2(x,y)*_Radius.xy*.25)*w;weight+=w;
                }
                float a=saturate(glow/weight)*_Color.a;
                // Weak inner tint plus a stronger halo, independent of scene darkness.
                a*=lerp(1,.22,alphaAt(i.uv));
                return float4(_Color.rgb*a,a);
            }
            ENDCG
        }
    }
}

Shader "Remains/Experiments/Courtyard"
{
    Properties
    {
        [PerRendererData] _MainTex ("Фон", 2D) = "white" {}
        [NoScaleOffset] _Flame ("Рисунок огня", 2D) = "black" {}
        [NoScaleOffset] _Ponies ("Пони у костра", 2D) = "black" {}
        [Toggle] _ShowPonies ("Показывать пони", Float) = 1
        [NoScaleOffset] _Pot ("Котелок", 2D) = "black" {}
        [Toggle] _ShowPot ("Показывать котелок", Float) = 1
        [Toggle] _Rain ("Дождь", Float) = 1
        [Toggle] _Lightning ("Молния", Float) = 1
        _Source ("Свет (UV, высота)", Vector) = (0.365,0.25,34,0)
        _Ambient ("Освещение двора", Range(0,1)) = 0.045
        _Power ("Сила света", Range(0,3)) = 1.25
        [Toggle] _Shadows ("Тени", Float) = 1
        [Toggle] _Original ("Исходный фон", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            sampler2D _Flame;
            float4 _Flame_TexelSize;
            float4 _Source;
            float4 _Motion;
            float _Ambient, _Power, _Shadows, _Original;
            #include "CampWeather.cginc"
            struct Varyings { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings vert(appdata_base input)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(input.vertex);
                o.uv = input.texcoord.xy;
                return o;
            }

            // Камни на плоскости земли. XY и радиус заданы в масштабе рисунка.
            static const float3 stones[10] = {
                float3(-80, -8,12), float3(-62,-31,12), float3(-37,-43,12),
                float3(-10,-52,14), float3(21,-47,13), float3(52,-36,13),
                float3(78,-16,12), float3(72,20,12), float3(46,45,11), float3(-63,25,11)
            };
            float visibility(float3 ground, float3 ray)
            {
                float visible = 1;
                float invLengthSq = rcp(max(dot(ray,ray),0.01));
                [unroll] for (int i=0;i<10;i++)
                {
                    float3 rock = stones[i];
                    float3 delta = float3(rock.xy,rock.z*0.68) - ground;
                    float t = saturate(dot(delta,ray)*invLengthSq);
                    float gap = length(delta-t*ray)-rock.z;
                    float blur = 2.0+21*t;
                    float occlusion = 1-smoothstep(-blur,blur,gap);
                    // Не затемнять нарисованную поверхность самого камня.
                    visible = min(visible,1-occlusion*smoothstep(rock.z,rock.z+5,length(delta.xy)));
                }
                return visible;
            }
            #include "CampPonies.cginc"
            // Силуэт переднего полена в пикселях рисунка относительно центра кострища.
            float logMask(float2 p, float2 start, float2 axis)
            {
                float t = saturate(dot(p-start,axis)/dot(axis,axis));
                return smoothstep(5,7,length(p-start-t*axis));
            }
            // Ближняя струя поднимается от углей с задержкой по высоте.
            float frontTongue(float2 p, float phase, float side, float height)
            {
                float h = (p.y+10)/height;
                float age = phase-h*1.6;
                float pulse = smoothstep(-.18,.92,sin(age));
                float x = side*(1-.38*h)+h*(6*sin(2*age+side)+3*sin(3*age));
                float radius = (8+2*sin(age+side))*pulse*saturate(1-h);
                float d = abs(p.x-x);
                return smoothstep(0,.15,h)*(1-smoothstep(.76,1,h))
                    *pulse*(1-smoothstep(radius*.2,radius+1.6,d));
            }
            float3 fire(float3 lit, float2 p)
            {
                // Кадры идут слева направо, начиная с верхнего ряда атласа.
                float2 tile = float2(160,224);
                float2 pixel = p*float2(1,1.15) + float2(80,12);
                pixel.x -= 4*_Motion.y*smoothstep(12,134,pixel.y);
                pixel.y /= 1+.06*_Motion.z;
                float2 offset = float2(_Motion.x,11-_Motion.w)*tile;
                float2 uv = (offset+clamp(pixel,.5,tile-.5))*_Flame_TexelSize.xy;
                float4 flame = tex2Dlod(_Flame,float4(uv,0,0));
                float mask = logMask(p,float2(0,27),float2(23,-30))
                           * logMask(p,float2(-37,-6),float2(31,21));
                float3 ember = float3(.46,.065,.002)*saturate(1-length((p-float2(0,5))/float2(53,26)));
                lit += ember*saturate(_Power)*(.95+.05*_Motion.z)*lerp(.18,1,mask);
                float power = saturate(_Power*2);
                float3 back = lerp(lit,flame.rgb,flame.a*mask*power);
                float phase = (_Motion.x+12*_Motion.w)*(6.2831853/144);
                float front = max(frontTongue(p,4*phase+.3,-23,41),
                                  frontTongue(p,3*phase+3.1,16,48));
                front = max(front,frontTongue(p,2*phase-1,-9,34));
                float3 hot = lerp(float3(1,.17,.002),float3(1,.87,.13),front);
                float3 result = lerp(back,hot,power*saturate(front*1.5));
                return result*(1+.18*_Motion.z*max(flame.a*mask,front)*power);
            }
            float4 frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                float3 base = tex2D(_MainTex,uv).rgb;
                if (_Original > .5) return float4(base,1);
                float2 scale = float2(1672,941*2.35);
                float2 pixels = (uv-float2(.365,.25))*float2(1672,941);
                float3 ground = float3(pixels*float2(1,2.35),0);
                float3 ray = float3((_Source.xy-uv)*scale,max(_Source.z,1));
                ray.x += 18*_Motion.y;
                ray.y += 6*_Motion.z;
                ray.z *= 1+.34*_Motion.z;
                float3 source = ground+ray;
                float power = _Power*(1+.55*_Motion.z);
                float3 surface = campSurface(pixels);
                float3 toLight = source-surface;
                float light = power*pow(saturate(1-length(toLight)/790),3);
                float rim = 138+.21*abs(pixels.x+110)+.18*max(0,pixels.x-140);
                light *= 1-smoothstep(rim-42,rim,pixels.y);
                if (_Shadows>.5 && light>.001)
                    light *= visibility(surface,toLight)*campVisibility(surface,source,true);
                float sky = smoothstep(.34,.63,uv.y)*smoothstep(.085,.29,uv.x)*(1-smoothstep(.56,.74,uv.x));
                float logoShade = (1-smoothstep(.22,.40,uv.x))*smoothstep(.65,.85,uv.y);
                float ambient = lerp(_Ambient,.78,sky)*(1-.88*logoShade);
                float edge = smoothstep(.28,.72,length(uv-.5));
                float3 lit = base*(ambient*float3(1,.89,.82)+light*float3(2.2,.86,.24));
                float flash = _Weather.y*_Lightning;
                float3 distant = float3(_Weather.z-610,1100,1250);
                [branch] if (flash>0)
                {
                    float shadow = campVisibility(surface,distant,false);
                    if (_Shadows>.5) shadow *= visibility(surface,distant-surface);
                    lit += base*float3(.35,.58,1)*flash*(.15+.56*shadow)*(1-sky);
                }
                lit = storm(lit,pixels,flash)*(1-.85*edge);
                lit = drawCamp(lit,pixels,source,power,flash,distant);
                lit = drawPot(lit,pixels,source,power,flash);
                [branch] if (_Power>0 && abs(pixels.x)<87 && pixels.y>-13 && pixels.y<213)
                    lit = fire(lit,pixels);
                return float4(lit,1);
            }
            ENDCG
        }
    }
}

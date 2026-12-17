sampler2D _Ponies;
float4 _Ponies_TexelSize;
float _ShowPonies;
sampler2D _Pot;
float _ShowPot;
static const float2 potFoot = float2(83,-39);
static const float potSize = 96;
static const float potRadius = potSize*.235;
// Нижний край CampPot.png находится на 11,6% высоты, перед центром опоры.
static const float2 potPivot = float2(.5,.116+potRadius/(2.35*potSize));
float _SkipCaster; // Только для изолированной проверки каждого силуэта в Editor.

// XY — опора относительно костра, Z — масштаб, W — глубина хвоста под опорой.
static const float4 seats[4] = {
    float4(-119,43,.258,36), float4(132,36,.268,26),
    float4(-211,-87,.35,92), float4(283,-122,.382,86)
};
// Центр по X, нижняя граница, ширина и высота в пикселях атласа от верхнего края.
static const float4 crops[4] = {
    float4(317,474,634,346), float4(961,466,586,348),
    float4(320,1224,620,554), float4(946,1218,576,548)
};

float4 ponySample(int index, float2 local, float lod)
{
    float4 crop = crops[index];
    float2 pos = local/seats[index].z + float2(0,seats[index].w);
    if (abs(pos.x) >= crop.z*.5 || pos.y < 0 || pos.y >= crop.w) return 0;
    float2 uv = (float2(crop.x,_Ponies_TexelSize.w-crop.y)+pos)*_Ponies_TexelSize.xy;
    float4 c = tex2Dlod(_Ponies,float4(uv,0,lod));
    float border = min(crop.z*.5-abs(pos.x),min(pos.y,crop.w-pos.y));
    c *= smoothstep(0,exp2(lod)*.65,border);
    return c;
}

// Линии опоры в пикселях атласа относительно опоры спрайта, слева направо.
// Две внутренние точки отделяют хвост, корпус и вытянутые копыта.
static const float4 supportX[4] = {
    float4(-317,-111,97,317), float4(-293,-110,96,293),
    float4(-310,86,143,310), float4(-288,-183,-52,288)
};
static const float4 supportY[4] = {
    float4(-6,3,19,14), float4(14,8,8,38),
    float4(-29,-43,97,197), float4(68,-29,-45,0)
};

void scaledSupport(int i, out float4 xs, out float4 ys)
{
    xs = supportX[i]*seats[i].z;
    ys = supportY[i]*seats[i].z;
}

float supportHeight(int i, float x)
{
    float4 xs, ys;
    scaledSupport(i,xs,ys);
    float3 u = saturate((x-xs.xyz)/(xs.yzw-xs.xyz));
    return ys.x+dot(u,ys.yzw-ys.xyz);
}

// Каждый участок задаёт вертикальную плоскость. Координата X сохраняется
// при проекции на экран, высота луча отсчитывается от линии опоры.
float casterRay(int i, float3 receiver, float3 source, float filterWidth)
{
    float2 start = receiver.xy/float2(1,2.35)-seats[i].xy;
    float3 ray = source-receiver;
    float4 xs, ys;
    scaledSupport(i,xs,ys);
    float3 slope = (ys.yzw-ys.xyz)/(xs.yzw-xs.xyz);
    float3 denom = ray.y/2.35-slope*ray.x;
    float3 t = (ys.xyz-start.y+slope*(start.x-xs.xyz))*sign(denom)/max(abs(denom),.0001);
    float3 x = start.x+ray.x*t;
    float visible = 1;
    [unroll] for (int j=0;j<3;j++)
    {
        [branch] if (t[j]>0 && t[j]<1 && x[j]>=xs[j] && x[j]<xs[j+1])
        {
            float y = receiver.z+ray.z*t[j]+ys[j]+slope[j]*(x[j]-xs[j]);
            float lod = log2(2+filterWidth*t[j]/seats[i].z);
            float opacity = ponySample(i,float2(x[j],y),lod).a;
            visible = min(visible,1-opacity);
        }
    }
    return visible;
}

// Поперечный срез пламени. У опоры лучи сходятся, вдали видна полутень.
float fireVisibility(int i, float3 receiver, float3 source, float2 tangent)
{
    const float radius = 52;
    float4 xs, ys;
    scaledSupport(i,xs,ys);
    float2 low = (seats[i].xy+float2(xs.x,min(min(ys.x,ys.y),min(ys.z,ys.w))))*float2(1,2.35);
    float2 high = (seats[i].xy+float2(xs.w,max(max(ys.x,ys.y),max(ys.z,ys.w))))*float2(1,2.35);
    float2 span = abs(tangent)*radius;
    [branch] if (any(max(receiver.xy,source.xy+span)<low) ||
                 any(min(receiver.xy,source.xy-span)>high)) return 1;

    float sum = 0;
    [loop] for (int k=-3;k<=3;k++)
    {
        float u = k/3.0;
        float3 samplePos = source+float3(tangent*(radius*u),0);
        sum += (4-abs(k))*casterRay(i,receiver,samplePos,42);
    }
    return sum/16;
}

// Низ цилиндра уходит под землю, все точки приёма находятся на грунте или выше.
float potVisibility(float3 receiver, float3 source)
{
    float3 ray = source-receiver;
    float2 offset = receiver.xy-potFoot*float2(1,2.35);
    float height = potSize*.46;
    float slope = max(dot(ray.xy,ray.xy),.001);
    float axis = -dot(offset,ray.xy)/slope;
    float t = saturate(axis);
    // Учитываем полутень над крышкой. Из двух концов хорды берём нижний,
    // чтобы на почти горизонтальном луче тень мягко сходила с мордочки.
    float side = length(offset+t*ray.xy)-potRadius;
    float2 closest = offset+axis*ray.xy;
    float halfChord = sqrt(max(0,potRadius*potRadius-dot(closest,closest))/slope);
    float low = saturate(axis-sign(ray.z)*halfChord);
    float gap = max(side,receiver.z+low*ray.z-height);
    float softness = 1.5+18*t;
    return smoothstep(-softness,softness,gap);
}

float3 campSurface(float2 p)
{
    // Задний ряд лежит на земле перед стеной, включая дальние копыта.
    float wall = 101-.00011*min(p.x*p.x,490000);
    return float3(p.x,min(p.y,wall)*2.35,max(0,p.y-wall));
}

float campVisibility(float3 receiver, float3 source, bool fireLight)
{
    if (_Shadows<.5) return 1;
    float visible = 1;
    if (_ShowPot>.5 && _SkipCaster!=5)
        visible = potVisibility(receiver,source);
    if (_ShowPonies<.5) return visible;
    float2 ray = source.xy-receiver.xy;
    float2 tangent = float2(-ray.y,ray.x)*rsqrt(max(dot(ray,ray),.001));
    [unroll] for (int i=0;i<4;i++)
        if (_SkipCaster != i+1)
            visible *= fireLight ? fireVisibility(i,receiver,source,tangent)
                                 : casterRay(i,receiver,source,12);
    return visible;
}

float3 drawPot(float3 color,float2 p,float3 source,float power,float flash)
{
    float2 local = p-potFoot;
    float2 uv = local/potSize+potPivot;
    if (_ShowPot<.5 || any(uv<0) || any(uv>1)) return color;
    float4 pot = tex2Dlod(_Pot,float4(uv,0,2.65));
    float2 contact = local*float2(1,2.35)/potRadius;
    color *= .2+.8*smoothstep(.82,1.42,length(contact));
    float3 delta = source-float3(p.x,potFoot.y*2.35,local.y);
    float heat = power*pow(saturate(1-length(delta)/620),2);
    float glint = saturate(.5+local.x*sign(delta.x)/56);
    float3 metal = pot.rgb*(.17+heat*(.64+glint)*float3(1.6,1,.48));
    metal += flash*float3(.35,.58,1)*(.08+pot.rgb)*smoothstep(.15,.74,uv.y);
    return lerp(color,metal,pot.a);
}

// Нижний контур атласа даёт плотную тень у копыт и мягкую по краям.
float ponyContact(int i, float2 local, float elevation)
{
    float band = 1-smoothstep(16,25,elevation);
    float nearEdge = ponySample(i,local+float2(0,2.2),3.1).a;
    float softEdge = ponySample(i,local+float2(0,6),4.6).a;
    return band*(.62*nearEdge+.32*softEdge);
}

float propVisibility(float3 pointOnPony, float3 source)
{
    float light = visibility(pointOnPony,source-pointOnPony);
    if (_ShowPot>.5 && _SkipCaster!=5) light *= potVisibility(pointOnPony,source);
    return light;
}

float3 drawCamp(float3 color, float2 p, float3 source, float power, float flash, float3 distant)
{
    float pixelSize = max(length(ddx(p)),length(ddy(p)));
    if (_ShowPonies<.5) return color;
    [unroll] for (int i=0;i<4;i++)
    {
        float2 local = p-seats[i].xy;
        float halfWidth = crops[i].z*.5*seats[i].z;
        float bottom = -seats[i].w*seats[i].z;
        if (abs(local.x)>halfWidth+8 || local.y < bottom-12 || local.y > crops[i].w*seats[i].z) continue;
        float elevation = local.y-supportHeight(i,local.x);
        float2 footprint = float2(local.x,elevation)/float2(halfWidth*.66,47*seats[i].z);
        color *= 1-.74*exp2(-2*dot(footprint,footprint));
        if (elevation<25) color *= 1-ponyContact(i,local,elevation);
        float lod = max(0,log2(pixelSize/seats[i].z)-1.35);
        float d = pixelSize*.235;
        float4 pony = .25*(ponySample(i,local+float2(-d,-d),lod)
                         + ponySample(i,local+float2( d,-d),lod)
                         + ponySample(i,local+float2(-d, d),lod)
                         + ponySample(i,local+float2( d, d),lod));
        [branch] if (pony.a<=0) continue;
        // Ниже опоры хвост лежит на земле. Выше неё луч поднимается по силуэту.
        float3 receiver = float3(p.x,(p.y-max(0,elevation))*2.35,max(0,elevation));
        float3 delta = source-receiver;
        float incidence = saturate(.48+local.x*sign(source.x-seats[i].x)/(halfWidth*1.65));
        float direct = power*pow(saturate(1-length(delta)/620),2)*(.23+1.12*incidence);
        float skyLight = flash;
        [branch] if (_Shadows>.5)
        {
            direct *= propVisibility(receiver,source);
            if (flash>0) skyLight *= propVisibility(receiver,distant);
        }
        float3 fill = float3(.16,.155,.18)+.14*smoothstep(100,200,local.y);
        float3 lit = pony.rgb*(fill+direct*float3(1.7,.92,.43));
        lit += skyLight*float3(.36,.57,1)*(.08*pony.a+pony.rgb)*smoothstep(5,178,local.y);
        color = color*(1-pony.a)+lit;
    }
    return color;
}

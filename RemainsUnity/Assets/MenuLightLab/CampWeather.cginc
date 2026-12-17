float4 _Weather; // Доля цикла дождя, свет, координата разряда, яркость канала.
float _Rain, _Lightning;

float hashDrop(float2 id)
{
    float3 h = frac(id.xyx*float3(.1031,.103,.0973));
    h += dot(h,h.yzx+33.33);
    return frac((h.x+h.y)*h.z);
}

float rainLayer(float2 p, float2 cell, float rows, float slope)
{
    p.x -= slope*p.y;
    float2 grid = p/cell + float2(0,_Weather.x*rows);
    float2 id = floor(grid);
    id.y -= rows*floor(id.y/rows);
    float seed = hashDrop(id);
    float2 offset = float2(.09+.82*seed,.22+.56*hashDrop(id+3.41));
    float2 d = abs(frac(grid)-offset);
    return (1-smoothstep(.15,1.35,d.x*cell.x))*(1-smoothstep(0,.21,d.y))*seed;
}

float arcNoise(float y,float seed)
{
    return lerp(hashDrop(float2(floor(y),seed)),hashDrop(float2(floor(y)+1,seed)),frac(y))-.5;
}

float bolt(float2 d)
{
    float y = d.y;
    float channel = d.x+.17*y+65*arcNoise(y/76,3)+23*arcNoise(y/21,2)+9*arcNoise(y/6,1);
    float branch = abs(channel-.68*(y-135)-12*arcNoise((y-135)/12,5));
    float fork = (1-smoothstep(.3,1.4,branch))*smoothstep(135,148,y)*(1-smoothstep(176,216,y));
    return (exp2(-abs(channel)*.095)*.34+exp2(-abs(channel)*1.45)*2.1+.63*fork)
           *smoothstep(0,40,y)*(1-smoothstep(252,302,y));
}

float3 storm(float3 lit, float2 p, float flash)
{
    // Координаты пролома в исходной иллюстрации от левого верхнего угла.
    float2 q = float2(p.x+610.28,705.75-p.y);
    float sill = min(566-.41*max(0,465-q.x),551-.45*max(0,q.x-680));
    float aperture = smoothstep(max(83,315-q.y*.79),max(83,315-q.y*.79)+24,q.x)
                   * (1-smoothstep(1140,1192,q.x))*(1-smoothstep(sill-85,sill,q.y));
    if (aperture<=0) return lit;
    float2 d = float2(q.x-_Weather.z,q.y);
    float3 skyLight = float3(.46,.69,1);
    float cloud = exp2(-dot(d,d)*.000010);
    float rain = rainLayer(p,float2(33,62),51,.18)+.46*rainLayer(p+42,float2(18,44),46,.13);
    float arc = 0;
    [branch] if (_Lightning*_Weather.w>0) arc = bolt(d)*_Weather.w;
    float glow = (.025+.38*cloud)*(1-smoothstep(165,440,q.y));
    return lit+aperture*skyLight*(flash*glow+arc+rain*_Rain*(.048+.12*flash));
}
